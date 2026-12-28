using System.Diagnostics;
using System.Security;
using System.Text;

namespace Gym.Updates;

/// <summary>The Windows scheduled task that runs the updater as SYSTEM.</summary>
public interface IUpdateTask
{
    bool Exists(string name);

    void CreateAndRun(string name, string exe, string arguments, string workFolder);
}

/// <summary>
/// Starts an update: writes the job, copies the updater out of the way of the setup and hands over to a SYSTEM task. The
/// server service cannot do it itself (the setup stops it), and the task also starts at every boot and every 5 minutes
/// until the update is over, so a power cut or a killed updater never leaves the PC half way.
/// </summary>
public sealed class UpdateLauncher(ProductInfo product, UpdateFolders folders, IUpdateTask task, TimeProvider clock, Action<string> log)
{
    /// <summary>The update that is not over yet.</summary>
    public UpdateJob? Current => ReadJob(folders) is { Phase: not UpdatePhase.Finished } job ? job : null;

    public UpdateResult? LastResult => JsonFile.Read(folders.Result, UpdateJson.Default.UpdateResult);

    public static UpdateJob? ReadJob(UpdateFolders folders) => JsonFile.Read(folders.Job, UpdateJson.Default.UpdateJob);

    public void Start(ReleaseVersion from, ReleaseVersion to)
    {
        folders.Create();
        folders.RequireAdminOnly();
        if (Current is not null)
        {
            Resume();
            return;
        }

        CopyUpdater();
        var job = new UpdateJob
        {
            Id = Guid.NewGuid().ToString("N"),
            Role = folders.Role,
            From = from.ToString(),
            To = to.ToString(),
            CreatedAt = clock.GetLocalNow(),
        };
        JsonFile.Write(folders.Job, job, UpdateJson.Default.UpdateJob);
        try
        {
            RunTask();
        }
        catch
        {
            File.Delete(folders.Job);
            throw;
        }

        log($"Update {from} -> {to} handed over to the task \"{product.TaskName(folders.Role)}\".");
    }

    /// <summary>An update that is not over but lost its task gets it back.</summary>
    public void Resume()
    {
        if (Current is null || task.Exists(product.TaskName(folders.Role)))
        {
            return;
        }

        log("An update is not over, but its task is gone: starting it again.");
        CopyUpdater();
        RunTask();
    }

    private void RunTask() =>
        task.CreateAndRun(
            product.TaskName(folders.Role), folders.RunningUpdater,
            $"run --role {(folders.Role == SetupRole.Server ? "server" : "station")}", folders.RunFolder);

    private void CopyUpdater()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Copy(folders.InstalledUpdater, folders.RunningUpdater, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 20 && (ex is IOException or UnauthorizedAccessException) && File.Exists(folders.InstalledUpdater))
            {
                Thread.Sleep(250); // the updater of the last update is just ending
            }
        }
    }
}

/// <summary><see cref="IUpdateTask"/> with schtasks.exe.</summary>
public sealed class WindowsUpdateTask : IUpdateTask
{
    public bool Exists(string name) => Run("/Query", "/TN", name) == 0;

    public void CreateAndRun(string name, string exe, string arguments, string workFolder)
    {
        var file = Path.Combine(workFolder, "task.xml");
        File.WriteAllText(file, Definition(exe, arguments), Encoding.Unicode);
        Require(Run("/Create", "/TN", name, "/XML", file, "/F"), "created");
        Require(Run("/Run", "/TN", name), "started");
    }

    /// <summary>The program that is running goes on; the task does not start it again.</summary>
    public static void Delete(string name) => Run("/Delete", "/TN", name, "/F");

    internal static string Definition(string exe, string arguments) =>
        $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Description>Runs one update of this program and removes itself when it is over.</Description>
          </RegistrationInfo>
          <Triggers>
            <BootTrigger><Enabled>true</Enabled></BootTrigger>
            <TimeTrigger>
              <Repetition><Interval>PT5M</Interval></Repetition>
              <StartBoundary>2020-01-01T00:00:00</StartBoundary>
              <Enabled>true</Enabled>
            </TimeTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <StartWhenAvailable>true</StartWhenAvailable>
            <Enabled>true</Enabled>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>5</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{SecurityElement.Escape(exe)}</Command>
              <Arguments>{SecurityElement.Escape(arguments)}</Arguments>
            </Exec>
          </Actions>
        </Task>
        """;

    private static void Require(int exitCode, string what)
    {
        if (exitCode != 0)
        {
            throw new UpdateException(UpdateErrors.Failed, $"The update task could not be {what} (schtasks exit code {exitCode}).");
        }
    }

    private static int Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start)!;
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        return process.ExitCode;
    }
}
