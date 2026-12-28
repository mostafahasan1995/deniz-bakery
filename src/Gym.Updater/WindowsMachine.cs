using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.ServiceProcess;
using Gym.Updates;
using Microsoft.Win32;

namespace Gym.Updater;

/// <summary>The real PC behind <see cref="UpdateWorker"/>.</summary>
internal sealed class WindowsMachine(ProductInfo product, UpdateFolders folders, UpdateLog log) : IUpdateMachine, IDisposable
{
    private const long NeededFreeBytes = 1500L * 1024 * 1024;
    private const int KeepDatabaseCopies = 3;
    private static readonly TimeSpan SetupTimeout = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(90);

    private readonly HttpClient http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
    private readonly SetupProduct setup = product.Setup(folders.Role);

    public void Dispose() => http.Dispose();

    public void Log(string message) => log.Write(message);

    public void SaveJob(UpdateJob job) => JsonFile.Write(folders.Job, job, UpdateJson.Default.UpdateJob);

    public void SaveResult(UpdateResult result) => JsonFile.Write(folders.Result, result, UpdateJson.Default.UpdateResult);

    /// <summary>The version in the setup's uninstall entry.</summary>
    public static ReleaseVersion? InstalledVersion(SetupProduct setup)
    {
        using var machineKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machineKey.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{setup.AppId}_is1");
        return ReleaseVersion.TryParseProgram(key?.GetValue("DisplayVersion") as string, out var version) ? version : null;
    }

    public void CheckSetup(UpdateJob job)
    {
        var to = ReleaseVersion.Parse(job.To);
        var installed = InstalledVersion(setup) ?? throw new UpdateException(UpdateErrors.Failed, "The installed version is unknown.");
        if (to <= installed || installed.ToString() != job.From)
        {
            throw new UpdateException(UpdateErrors.NotNewer, $"{to} is not newer than the installed version {installed}.");
        }

        using (OpenChecked(to))
        {
            Log($"The setup of {to} is signed for this product and complete.");
        }

        var free = new DriveInfo(Path.GetPathRoot(folders.App)!).AvailableFreeSpace;
        if (free < NeededFreeBytes)
        {
            throw new UpdateException(UpdateErrors.DiskFull, $"Only {free / 1024 / 1024} MB are free on the disk; an update needs {NeededFreeBytes / 1024 / 1024} MB.");
        }
    }

    public void KeepPreviousSetup(UpdateJob job)
    {
        if (!File.Exists(folders.InstalledSetup)
            || FileVersionInfo.GetVersionInfo(folders.InstalledSetup) is not { } info
            || new ReleaseVersion(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart).ToString() != job.From)
        {
            throw new UpdateException(UpdateErrors.NoPreviousSetup, $"The setup of the installed version {job.From} is not on this PC: a failed update could not go back.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(folders.PreviousSetup)!);
        File.Copy(folders.InstalledSetup, folders.PreviousSetup, overwrite: true);
        using var copy = new FileStream(folders.PreviousSetup, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        copy.Flush(flushToDisk: true);
    }

    public void RememberApps(UpdateJob job)
    {
        if (RunningApps.Remember(folders.App, setup.Apps, job.Apps))
        {
            SaveJob(job);
        }
    }

    public bool ServerIsHeld => File.Exists(folders.Hold);

    public void HoldServer() => File.WriteAllText(folders.Hold, "An update runs: the server answers only /health.");

    public void ReleaseServer()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Delete(folders.Hold);
                return;
            }
            catch (IOException) when (attempt < 20)
            {
                Thread.Sleep(250);
            }
        }
    }

    public void StopServer()
    {
        Log($"Stopping {setup.Service}.");
        WaitForService(ServiceControllerStatus.Stopped, service =>
        {
            if (service.CanStop)
            {
                service.Stop();
            }
        });
    }

    public void StartServer()
    {
        Log($"Starting {setup.Service}.");
        WaitForService(ServiceControllerStatus.Running, service => service.Start());
    }

    public string CopyDatabase(UpdateJob job)
    {
        var admin = DatabaseAdmin.Load(product.ProgramData);
        WaitForDatabase(admin);
        var folder = Path.Combine(product.ProgramData, "backups");
        var prefix = $"{product.Server.Database}-before-update-";
        var file = Path.Combine(folder, string.Create(
            CultureInfo.InvariantCulture, $"{prefix}{job.CreatedAt:yyyyMMdd-HHmmss}-{job.From}-to-{job.To}.dump"));
        RunPg(admin, "pg_dump", "--format=custom", $"--dbname={product.Server.Database}", $"--file={file}.part");
        RunPg(admin, "pg_restore", "--list", $"{file}.part");
        File.Move(file + ".part", file, overwrite: true);
        Log($"Database copied to {file} ({new FileInfo(file).Length / 1024:N0} KB).");

        foreach (var old in Directory.EnumerateFiles(folder, prefix + "*").Where(f => f != file)
                     .OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepDatabaseCopies - 1))
        {
            File.Delete(old);
        }

        return file;
    }

    /// <summary>
    /// Restores next to the current database and then swaps the names, so a problem (or a power cut) in between never
    /// leaves the PC without a database. Unlike a restored backup the database keeps its identity for the stations: they
    /// have seen nothing of the failed version.
    /// </summary>
    public void RestoreDatabase(UpdateJob job)
    {
        var admin = DatabaseAdmin.Load(product.ProgramData);
        WaitForDatabase(admin);
        var name = product.Server.Database;
        var restored = name + "_update_restore";
        var failed = name + "_update_failed";

        // A swap that was cut off between its two renames: the restored database is complete, finish the swap.
        if (!DatabaseExists(admin, name) && DatabaseExists(admin, restored))
        {
            Sql(admin, $"ALTER DATABASE {restored} RENAME TO {name}");
            Sql(admin, $"DROP DATABASE IF EXISTS {failed} WITH (FORCE)");
            return;
        }

        Log($"Restoring the database from {job.DatabaseCopy}.");
        Sql(admin, $"DROP DATABASE IF EXISTS {restored} WITH (FORCE)");
        Sql(admin, $"CREATE DATABASE {restored} OWNER {product.Server.DatabaseOwner}");
        RunPg(admin, "pg_restore", $"--dbname={restored}", "--no-owner", $"--role={product.Server.DatabaseOwner}", "--exit-on-error", job.DatabaseCopy!);
        Sql(admin, $"DROP DATABASE IF EXISTS {failed} WITH (FORCE)");
        Sql(admin, $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname IN ('{name}', '{restored}') AND pid <> pg_backend_pid()");
        Sql(admin, $"ALTER DATABASE {name} RENAME TO {failed}");
        Sql(admin, $"ALTER DATABASE {restored} RENAME TO {name}");
        Sql(admin, $"DROP DATABASE IF EXISTS {failed} WITH (FORCE)");
        Log("The database is as it was before the update.");
    }

    public int RunNewSetup(UpdateJob job)
    {
        // Held open (nobody can write to it) from its check until it has ended.
        using var file = OpenChecked(ReleaseVersion.Parse(job.To));
        return RunSetup(file.Name, job, $"setup-{job.To}.log", "");
    }

    public int RunPreviousSetup(UpdateJob job)
    {
        using var file = new FileStream(folders.PreviousSetup, FileMode.Open, FileAccess.Read, FileShare.Read);
        return RunSetup(file.Name, job, $"rollback-{job.From}.log", folders.Role == SetupRole.Server ? " /NOSTART=1" : "");
    }

    public bool IsWorking(ReleaseVersion version, SetupRole role)
    {
        var installed = InstalledVersion(setup);
        if (installed != version)
        {
            Log($"Windows says version {installed} is installed, not {version}.");
            return false;
        }

        if (role == SetupRole.Server)
        {
            return AnswersHealth(version);
        }

        // On a PC with both setups the Admin app may be the Server setup's, with its version.
        IReadOnlyList<string> shared = InstalledVersion(product.Server) is null ? [] : product.Server.Apps;
        var other = setup.Apps.Except(shared).Select(app => Path.Combine(folders.App, app))
            .FirstOrDefault(path => File.Exists(path) && FileVersionOf(path) != version);
        if (other is not null)
        {
            Log($"{other} is not version {version}.");
        }

        return other is null;
    }

    public void OpenApps(UpdateJob job) => RunningApps.Open(folders.App, job.Apps, setup.Apps.ToList(), Log);

    public void CleanUp(UpdateJob job)
    {
        WindowsUpdateTask.Delete(product.TaskName(folders.Role));
        foreach (var path in new[] { Path.GetDirectoryName(folders.PreviousSetup)!, folders.Temp })
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log($"{path} could not be deleted: {ex.Message}");
            }
        }

        // Last: without the task and with a finished job nothing starts again.
        File.Delete(folders.Job);
        Log("Done.");
    }

    private static ReleaseVersion FileVersionOf(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        return new ReleaseVersion(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    /// <summary>
    /// The setup of this release, opened so that nobody can change it, with its signature, product and SHA-256 checked on
    /// that open file. The caller runs it before closing it.
    /// </summary>
    private FileStream OpenChecked(ReleaseVersion version)
    {
        folders.RequireAdminOnly();
        var package = folders.Package(version);
        var manifest = VerifiedManifest.Verify(
            File.ReadAllBytes(Path.Combine(package, UpdateManifest.FileName)),
            File.ReadAllText(Path.Combine(package, UpdateManifest.SignatureFileName)),
            product);
        if (manifest.Version != version)
        {
            throw new UpdateException(UpdateErrors.BadManifest, $"The list in the folder {version} is for {manifest.Version}.");
        }

        var expected = manifest.File(folders.Role);
        var file = new FileStream(Path.Combine(package, expected.Name), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        if (file.Length != expected.Size || Convert.ToHexStringLower(SHA256.HashData(file)) != expected.Sha256)
        {
            file.Dispose();
            throw new UpdateException(UpdateErrors.BadFile, $"{expected.Name} is not the file in the signed list.");
        }

        return file;
    }

    private int RunSetup(string path, UpdateJob job, string logName, string extra)
    {
        if (ServerIsHeld)
        {
            File.SetLastWriteTimeUtc(folders.Hold, DateTime.UtcNow);
        }

        Directory.CreateDirectory(folders.Temp);
        var start = new ProcessStartInfo(path)
        {
            Arguments = $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /LOG=\"{Path.Combine(folders.Logs, logName)}\"{extra}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = folders.RunFolder,
        };
        start.Environment["TEMP"] = folders.Temp;
        start.Environment["TMP"] = folders.Temp;
        Log($"Running {Path.GetFileName(path)} {start.Arguments}");

        using var group = new Native.ProcessGroup();
        using var process = Process.Start(start)!;
        group.Add(process);
        var clock = Stopwatch.StartNew();
        while (!process.WaitForExit(1000))
        {
            // An app opened while the setup runs closes again (it says why): open it afterwards too.
            RememberApps(job);
            if (clock.Elapsed > SetupTimeout)
            {
                Log($"The setup did not end within {SetupTimeout.TotalMinutes} minutes: stopping it.");
                return -1;
            }
        }

        Log($"The setup ended with code {process.ExitCode} after {clock.Elapsed.TotalSeconds:N0} s.");
        return process.ExitCode;
    }

    private bool AnswersHealth(ReleaseVersion version)
    {
        var clock = Stopwatch.StartNew();
        var last = "no answer";
        while (clock.Elapsed < HealthTimeout)
        {
            try
            {
                var answer = http.GetFromJsonAsync(product.Server.HealthUrl, UpdateJson.Default.HealthAnswer).GetAwaiter().GetResult();
                if (answer?.Status == "ok" && ReleaseVersion.TryParseProgram(answer.Version, out var running) && running == version)
                {
                    Log($"The server answers with version {answer.Version}.");
                    return true;
                }

                last = $"{answer?.Status} {answer?.Version}";
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                last = ex.Message;
            }

            Thread.Sleep(1000);
        }

        Log($"The server does not answer /health with version {version}: {last}");
        return false;
    }

    private void WaitForService(ServiceControllerStatus wanted, Action<ServiceController> act)
    {
        using var service = new ServiceController(setup.Service);
        var clock = Stopwatch.StartNew();
        string? problem = null;
        while (true)
        {
            service.Refresh();
            var status = service.Status;
            if (status == wanted)
            {
                return;
            }

            if (clock.Elapsed > ServiceTimeout)
            {
                throw new UpdateException(UpdateErrors.Failed, $"The service {setup.Service} is {status}, not {wanted}. {problem}");
            }

            if (status is ServiceControllerStatus.Running or ServiceControllerStatus.Stopped or ServiceControllerStatus.Paused)
            {
                try
                {
                    act(service);
                }
                catch (InvalidOperationException ex)
                {
                    problem = ex.InnerException?.Message ?? ex.Message; // e.g. it is just starting: look again
                }
            }

            Thread.Sleep(500);
        }
    }

    private void WaitForDatabase(DatabaseAdmin admin)
    {
        var clock = Stopwatch.StartNew();
        using var service = new ServiceController(product.Server.DatabaseService);
        while (true)
        {
            try
            {
                service.Refresh();
                if (service.Status == ServiceControllerStatus.Stopped)
                {
                    service.Start();
                }

                Sql(admin, "SELECT 1");
                return;
            }
            catch (Exception ex) when (clock.Elapsed < ServiceTimeout && ex is (InvalidOperationException or UpdateException))
            {
                Thread.Sleep(2000);
            }
        }
    }

    private bool DatabaseExists(DatabaseAdmin admin, string name) =>
        Sql(admin, $"SELECT count(*) FROM pg_database WHERE datname = '{name}'").Trim() == "1";

    private string Sql(DatabaseAdmin admin, string sql) =>
        RunPg(admin, "psql", "-X", "-q", "-A", "-t", "-v", "ON_ERROR_STOP=1", "-d", "postgres", "-c", sql);

    /// <summary>Runs a tool of the installed PostgreSQL; its output. The password goes in the environment, never in a log.</summary>
    private string RunPg(DatabaseAdmin admin, string tool, params string[] arguments)
    {
        List<string> all = ["-h", admin.Host, "-p", admin.Port.ToString(CultureInfo.InvariantCulture), "-U", admin.Username, "--no-password", .. arguments];
        var start = new ProcessStartInfo(Path.Combine(folders.App, "pgsql", "bin", tool + ".exe"), all)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var name in start.Environment.Keys.Where(key => key.StartsWith("PG", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(name);
        }

        start.Environment["PGPASSWORD"] = admin.Password;
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0
            ? output
            : throw new UpdateException(UpdateErrors.Failed, $"{tool} failed with code {process.ExitCode}: {errors.GetAwaiter().GetResult().Trim()}");
    }
}
