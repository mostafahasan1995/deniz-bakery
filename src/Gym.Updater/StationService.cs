using System.ServiceProcess;
using Gym.Updates;

namespace Gym.Updater;

/// <summary>
/// The Windows service of a station PC. Asks the gym's server every 30 seconds which release the gym runs; a newer one is
/// taken from the server (no internet), checked, offered to the open apps (two minutes, Now / Later) and installed. It
/// never asks the internet: only the server decides when the gym moves to a new release.
/// </summary>
internal sealed class StationService : ServiceBase
{
    private static readonly TimeSpan PollServer = TimeSpan.FromSeconds(30);
    private readonly CancellationTokenSource stopping = new();
    private Task? work;

    public StationService()
    {
        CanShutdown = true;
        AutoLog = false;
        ServiceName = ProductInfo.TryLoadInstalled(Path.Combine(AppContext.BaseDirectory, ".."))?.Station.Service ?? "Updater";
    }

    protected override void OnStart(string[] args) => work = Task.Run(() => RunAsync(stopping.Token));

    protected override void OnShutdown() => OnStop();

    protected override void OnStop()
    {
        stopping.Cancel();
        work?.Wait(TimeSpan.FromSeconds(20));
    }

    private static async Task RunAsync(CancellationToken cancellationToken)
    {
        // {app}\Updater\Gym.Updater.exe
        var appFolder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var folders = new UpdateFolders(appFolder, SetupRole.Station);
        var log = new UpdateLog(Path.Combine(folders.Logs, "station.log"));
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await new Watch(appFolder, folders, log).RunAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Never let go of the station: say why and start over.
                log.Write($"PROBLEM: {ex}");
                await Task.Delay(TimeSpan.FromMinutes(1), CancellationToken.None).WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private sealed class Watch(string appFolder, UpdateFolders folders, UpdateLog log)
    {
        private readonly ProductInfo product = ProductInfo.TryLoadInstalled(appFolder)
            ?? throw new FileNotFoundException("Setup\\product.json is missing.");

        private string lastProblem = "";
        private StationStatus offer = new();

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            folders.Create();
            folders.RequireAdminOnly();
            var clock = TimeProvider.System;
            var files = new StationFiles(folders, Path.Combine(product.ProgramData, StationFiles.AnswersFolderName));
            var launcher = new UpdateLauncher(product, folders, new WindowsUpdateTask(), clock, log.Write);
            using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
            var store = new PackageStore(http, product, folders, log.Write) { ReadTimeout = TimeSpan.FromSeconds(30) };
            var installed = WindowsMachine.InstalledVersion(product.Station)
                ?? throw new InvalidOperationException("The installed version of the station is unknown.");
            log.Write($"Station updater started: version {installed} is installed.");
            files.WriteStatus(offer);
            var cleaned = false;
            var nextPoll = DateTimeOffset.MinValue;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (launcher.Current is not null)
                {
                    launcher.Resume();
                    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                    continue;
                }

                if (!cleaned)
                {
                    // The installed version's own package is no longer needed either: its setup is in "installed".
                    store.DeleteOlderThan(installed with { Patch = installed.Patch + 1 });
                    cleaned = true;
                }

                var now = clock.GetLocalNow();
                if (now >= nextPoll)
                {
                    await PollAsync(store, launcher, installed, now, cancellationToken);
                    files.WriteStatus(offer);
                    nextPoll = clock.GetLocalNow() + PollServer;
                }

                if (offer.Version is { } version)
                {
                    var apps = RunningApps.Find(appFolder, product.Station.Apps);
                    if (StationGate.MayInstall(clock.GetLocalNow(), offer, apps.Select(app => (app.ProcessId, app.StartedAt)), files.ReadAnswers(apps.Select(app => app.ProcessId))))
                    {
                        log.Write($"Installing {version} ({apps.Count} app(s) open).");
                        launcher.Start(installed, ReleaseVersion.Parse(version));
                        offer = new StationStatus();
                        files.WriteStatus(offer);
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(offer.Version is null ? 5 : 1), cancellationToken);
            }
        }

        private async Task PollAsync(PackageStore store, UpdateLauncher launcher, ReleaseVersion installed, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var station = JsonFile.Read(Path.Combine(product.ProgramData, "station.json"), UpdateJson.Default.StationAddress);
            if (product.PublicKeys.Count == 0 || !UpdateSettings.TryNormalizeAddress(station?.ServerUrl, out var server))
            {
                return;
            }

            try
            {
                var address = new Uri(server, "api/updates/station/");
                var manifest = await store.GetManifestAsync(address, cancellationToken);
                if (manifest.Version <= installed || !StationGate.MayTry(now, manifest.Version, launcher.LastResult))
                {
                    offer = new StationStatus();
                }
                else if (offer.Version != manifest.Version.ToString())
                {
                    log.Write($"The server runs {manifest.Version}: taking its station setup.");
                    await store.DownloadAsync(address, manifest, SetupRole.Station, cancellationToken);
                    offer = new StationStatus
                    {
                        Version = manifest.Version.ToString(),
                        OfferId = Guid.NewGuid().ToString("N"),
                        OfferedAt = DateTimeOffset.Now,
                    };
                }

                lastProblem = "";
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // The server has nothing for the stations (installed by hand, or older than this feature).
                offer = new StationStatus();
            }
            catch (Exception ex) when (ex is UpdateException || PackageStore.IsConnectionProblem(ex, cancellationToken))
            {
                // The server is off or busy: an offer that was already downloaded stays.
                if (ex.Message != lastProblem)
                {
                    lastProblem = ex.Message;
                    log.Write($"No answer about updates from the server: {ex.Message}");
                }
            }
        }
    }
}
