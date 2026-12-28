using System.Globalization;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.ServiceProcess;
using Gym.Updater;
using Gym.Updates;

[assembly: SupportedOSPlatform("windows")]

// The program that runs the setups (docs/PLAN.md "One-press update"). Always as SYSTEM:
//   Gym.Updater.exe service               the Windows service of a station PC (StationService)
//   Gym.Updater.exe run --role server     one update, from the task UpdateLauncher made (UpdateWorker)
//   Gym.Updater.exe run --role station
//   Gym.Updater.exe --self-test           checks that the program starts and can check a signature
switch (args)
{
    case ["service"]:
        ServiceBase.Run(new StationService());
        return 0;

    case ["run", "--role", "server"]:
        return RunUpdate(SetupRole.Server);

    case ["run", "--role", "station"]:
        return RunUpdate(SetupRole.Station);

    case ["--self-test"]:
        return SelfTest();

    default:
        Console.Error.WriteLine("Gym.Updater.exe service | run --role server|station | --self-test");
        return 2;
}

static int RunUpdate(SetupRole role)
{
    // {app}\Updates\<role>\run\Gym.Updater.exe
    var appFolder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
    var folders = new UpdateFolders(appFolder, role);
    var log = new UpdateLog(Path.Combine(folders.Logs, "update.log"));
    try
    {
        folders.RequireAdminOnly();
        var product = ProductInfo.TryLoadInstalled(appFolder) ?? throw new FileNotFoundException("Setup\\product.json is missing.");
        using var one = OneAtATime(appFolder, log);
        if (UpdateLauncher.ReadJob(folders) is not { } job || job.Role != role)
        {
            log.Write("No update to run.");
            WindowsUpdateTask.Delete(product.TaskName(role));
            return 0;
        }

        using var machine = new WindowsMachine(product, folders, log);
        new UpdateWorker(machine, TimeProvider.System).Run(job);
        return 0;
    }
    catch (Exception ex)
    {
        // The task starts it again in 5 minutes.
        log.Write($"The updater stopped: {ex}");
        return 1;
    }
}

// The Server and the Station setup of one PC share files: never both at once.
static FileStream OneAtATime(string appFolder, UpdateLog log)
{
    var file = Path.Combine(appFolder, "Updates", "lock");
    for (var second = 0; ; second++)
    {
        try
        {
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) when (second < 3600)
        {
            if (second == 0)
            {
                log.Write("Another update runs on this PC: waiting for it.");
            }

            Thread.Sleep(1000);
        }
    }
}

static int SelfTest()
{
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    byte[] data = [1, 2, 3];
    var signature = key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    using var check = ECDsa.Create();
    check.ImportSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), out _);
    var works = check.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    var version = typeof(StationService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Gym.Updater {version}: {(works ? "OK" : "signature check FAILED")}"));
    return works ? 0 : 1;
}
