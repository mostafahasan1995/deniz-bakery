using System.Diagnostics;
using Gym.Api.Live;
using Gym.Infrastructure.Storage;
using Gym.Updates;
using Microsoft.Extensions.Options;

namespace Gym.Api.Updates;

/// <summary>
/// The server's side of the one-press update (docs/PLAN.md "One-press update"): asks the owner's switches, looks for a signed
/// newer release, downloads and checks both setups, hands the server's own update to the updater, and gives the stations
/// their setup. A failure is only a line in the status: normal work never depends on it. The addresses stay on this PC: the
/// apps never get them, and the log says "address 1".
/// </summary>
internal sealed class UpdateCenter : IDisposable
{
    private readonly UpdateOptions options;
    private readonly TimeProvider clock;
    private readonly LiveUpdates live;
    private readonly IHostApplicationLifetime lifetime;
    private readonly ILogger<UpdateCenter> logger;
    private readonly string dataFolder;
    private readonly ReleaseVersion current;
    private readonly ProductInfo? product;
    private readonly UpdateFolders folders;
    private readonly HttpClient http;
    private readonly PackageStore? store;
    private readonly UpdateLauncher? launcher;
    private readonly SemaphoreSlim checking = new(1, 1);
    private int starting;

    // The running download; written only by the look, read by the status.
    private volatile UpdateDownloadDto? download;
    private long downloadShownAt;
    private Task downloadShown = Task.CompletedTask;

    public UpdateCenter(
        IOptions<UpdateOptions> options, IOptions<StorageOptions> storage, IUpdateTask task, TimeProvider clock, LiveUpdates live,
        IHostApplicationLifetime lifetime, ILogger<UpdateCenter> logger)
    {
        this.options = options.Value;
        this.clock = clock;
        this.live = live;
        this.lifetime = lifetime;
        this.logger = logger;
        dataFolder = storage.Value.ResolvedDataPath;
        folders = new UpdateFolders(this.options.ResolvedAppPath, SetupRole.Server);
        http = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(20), PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = Timeout.InfiniteTimeSpan, // PackageStore gives up when nothing arrives any more
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Gym-Updater/1.0");
        ReleaseVersion.TryParseProgram(string.IsNullOrWhiteSpace(this.options.Version) ? AppVersion.Current : this.options.Version, out current);
        try
        {
            product = ProductInfo.TryLoadInstalled(folders.App);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            logger.LogError(ex, "Setup\\product.json cannot be read: updates are off.");
        }

        if (product is not null)
        {
            store = new PackageStore(http, product, folders, Log);
            launcher = new UpdateLauncher(product, folders, task, clock, Log);
        }
    }

    /// <summary>False: a development copy, or a build without the owner's key.</summary>
    public bool IsOn => product is { PublicKeys.Count: > 0 };

    public void Dispose()
    {
        http.Dispose();
        checking.Dispose();
    }

    public UpdateStatusDto GetStatus()
    {
        var check = ReadCheck();
        var result = launcher?.LastResult;
        var here = Newer()?.Version;
        var seen = ReleaseVersion.TryParse(check.NotApproved, out var version) && version > current ? version : here;
        return new UpdateStatusDto(
            current.ToString(),
            check.DownloadAllowed ? here?.ToString() : null,
            IsOn,
            checking.CurrentCount == 0,
            IsInstalling,
            check.LastTryAt?.UtcDateTime,
            check.LastGoodAt?.UtcDateTime,
            check.Error,
            result is null ? null : new UpdateResultDto(result.From, result.To, (UpdateOutcomeKind)(int)result.Outcome, result.At.UtcDateTime, result.Error, result.Message),
            check.DownloadAllowed ? null : seen?.ToString(),
            download,
            ReleaseVersion.TryParse(check.Unfinished, out var unfinished) && unfinished > current && unfinished != here ? unfinished.ToString() : null,
            IsOn ? CheckSchedule.Next(clock.GetLocalNow(), UpdateSettings.Load(dataFolder).LookTimes, check).UtcDateTime : null);
    }

    public UpdateSettingsDto GetSettings()
    {
        var (first, second) = UpdateSettings.Load(dataFolder).LookTimes;
        return new UpdateSettingsDto(first, second);
    }

    public UpdateSettingsDto SaveSettings(SaveUpdateSettingsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        UpdateSettings.SaveTimes(dataFolder, request.Time, request.SecondTime);
        return GetSettings();
    }

    /// <summary>At the daily time, and at the second one when that look did not work (<see cref="CheckSchedule"/>).</summary>
    public async Task CheckIfDueAsync(CancellationToken cancellationToken)
    {
        if (!IsOn || IsInstalling)
        {
            return;
        }

        if (CheckSchedule.IsDue(clock.GetLocalNow(), UpdateSettings.Load(dataFolder).LookTimes, ReadCheck()))
        {
            await CheckAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Asks the addresses in their order, each for its own switch first. The first clear answer decides: off means that nothing
    /// is downloaded, from no address; on means that its release is downloaded. The next address is only for an address that
    /// cannot be reached, or whose download did not work.
    /// </summary>
    public async Task<UpdateStatusDto> CheckAsync(CancellationToken cancellationToken)
    {
        if (!IsOn)
        {
            throw new DomainException(UpdateErrors.NoKey, "This installation cannot look for updates.");
        }

        if (IsInstalling || !await checking.WaitAsync(0, cancellationToken))
        {
            return GetStatus();
        }

        UpdateDownloadDto? ended;
        try
        {
            var started = clock.GetLocalNow();
            var settings = UpdateSettings.Load(dataFolder);
            if (settings.IsDamaged)
            {
                logger.LogWarning("{File} cannot be read: the default times and addresses are used.", UpdateSettings.FileName);
            }

            var look = await LookAsync(settings.AddressesFor(product!), cancellationToken);
            var before = ReadCheck();
            var now = clock.GetLocalNow();
            var allowed = look.Allowed ?? before.DownloadAllowed; // nobody answered: what was approved stays
            Save(new CheckState
            {
                StartedAt = started, LastTryAt = now, LastGoodAt = look.Error is null ? now : before.LastGoodAt, Error = look.Error,
                DownloadAllowed = allowed, NotApproved = look.Allowed is null ? before.NotApproved : look.NotApproved,
                Unfinished = allowed && look.Error is not null ? before.Unfinished : null,
            });
        }
        finally
        {
            ended = download;
            download = null;
            checking.Release();
        }

        if (ended is not null)
        {
            await downloadShown; // so that no older event comes after the last one
            await live.UpdateDownloadAsync(new UpdateDownloadEvent(ended.Version, ended.Received, ended.Total, true));
        }

        return GetStatus();
    }

    /// <summary>
    /// "Update to x.y.z": tells the apps, then hands over to the updater. The updater checks the signature and the files
    /// again; this only makes sure the press was for the release that waits and is still approved.
    /// </summary>
    public UpdateStatusDto Start(StartUpdateRequest request, int staffId)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsOn)
        {
            throw new DomainException(UpdateErrors.NoKey, "This installation cannot be updated with the button.");
        }

        if (launcher!.Current is not null || Interlocked.CompareExchange(ref starting, 1, 0) != 0)
        {
            throw new ConflictException("update_running", "An update is running already.");
        }

        var version = Newer()?.Version;
        if (version is not null && !ReadCheck().DownloadAllowed)
        {
            Volatile.Write(ref starting, 0);
            throw new ConflictException(UpdateErrors.NotApproved, $"The release {version} is not approved any more.");
        }

        if (version is null || version.Value.ToString() != request.Version)
        {
            Volatile.Write(ref starting, 0);
            throw new ConflictException("update_changed", version is null ? "There is no newer release on the server." : $"The release that waits is {version}.");
        }

        logger.LogWarning("Update {From} -> {To} started by staff member {StaffId}.", current, version, staffId);
        _ = StartLaterAsync(version.Value);
        return GetStatus();
    }

    /// <summary>A file of the station setup the gym runs: the signed list, its signature or the setup itself. Null: nothing for the stations.</summary>
    public string? FindStationFile(string name)
    {
        var manifest = store?.Find(current, SetupRole.Station);
        if (manifest is null)
        {
            return null;
        }

        var known = new[] { UpdateManifest.FileName, UpdateManifest.SignatureFileName, manifest.File(SetupRole.Station).Name };
        return known.Contains(name, StringComparer.Ordinal) ? Path.Combine(folders.Package(current), name) : null;
    }

    /// <summary>At the start: gives an unfinished update its task back and deletes what is no longer needed.</summary>
    public void TidyUp()
    {
        if (launcher is null)
        {
            return;
        }

        if (launcher.Current is not null)
        {
            launcher.Resume();
            return;
        }

        store!.DeleteOlderThan(current);

        // The server setup of the running version is kept in "installed"; the stations need only theirs.
        if (store.Find(current, SetupRole.Server) is { } package)
        {
            File.Delete(Path.Combine(folders.Package(current), package.File(SetupRole.Server).Name));
        }
    }

    private bool IsInstalling => Volatile.Read(ref starting) != 0 || launcher?.Current is not null;

    private static bool IsDiskFull(Exception ex) => (ex.HResult & 0xFFFF) is 112 or 39;

    private CheckState ReadCheck() => JsonFile.Read(folders.Check, UpdateJson.Default.CheckState) ?? new CheckState();

    /// <summary>The newer release that is completely here; offered only while the switch allows it.</summary>
    private VerifiedManifest? Newer() => IsOn ? store!.FindNewer(current, SetupRole.Server, SetupRole.Station) : null;

    private void Save(CheckState state) => JsonFile.Write(folders.Check, state, UpdateJson.Default.CheckState);

    /// <param name="Allowed">What the first switch that answered said; null: no address could be reached.</param>
    /// <param name="Error">Null after a clear answer: off, nothing new, or the release is here.</param>
    /// <param name="NotApproved">The newer version at the address whose switch is off.</param>
    private sealed record LookResult(bool? Allowed, string? Error, string? NotApproved = null);

    private async Task<LookResult> LookAsync(IReadOnlyList<Uri> addresses, CancellationToken cancellationToken)
    {
        string? failed = null; // why the download from an approved address did not work
        var approved = false;
        for (var i = 0; i < addresses.Count; i++)
        {
            var (address, number) = (addresses[i], i + 1);
            try
            {
                if (!await store!.IsDownloadAllowedAsync(address, cancellationToken))
                {
                    Log($"The switch at address {number} is off: nothing is downloaded.");
                    return approved ? new LookResult(true, failed) : new LookResult(false, null, await FindNotApprovedAsync(address, number, cancellationToken));
                }
            }
            catch (UpdateException ex)
            {
                logger.LogWarning("The switch at address {Number} gives no clear answer, nothing is downloaded: {Problem}", number, ex.Message);
                return approved ? new LookResult(true, failed) : new LookResult(false, ex.Code);
            }
            catch (Exception ex) when (IsProblem(ex, cancellationToken))
            {
                logger.LogWarning("Address {Number} cannot be reached: {Problem}", number, PackageStore.Describe(ex));
                continue;
            }

            Log($"The switch at address {number} is on.");
            approved = true;
            try
            {
                // An address that has nothing new does not make up for a download that broke before it.
                if (await DownloadAsync(address, number, cancellationToken) || failed is null)
                {
                    return new LookResult(true, null);
                }
            }
            catch (Exception ex) when (IsProblem(ex, cancellationToken))
            {
                logger.LogWarning("The update from address {Number} did not work: {Problem}", number, PackageStore.Describe(ex));
                failed = failed is null or UpdateErrors.NoConnection ? CodeOf(ex) : failed;
            }
        }

        return approved ? new LookResult(true, failed) : new LookResult(null, UpdateErrors.NoConnection);
    }

    /// <summary>The newer version at an address whose switch is off, from its signed list only; null: none, or not known.</summary>
    private async Task<string?> FindNotApprovedAsync(Uri address, int number, CancellationToken cancellationToken)
    {
        try
        {
            var manifest = await store!.GetManifestAsync(address, cancellationToken);
            return manifest.Version > current ? manifest.Version.ToString() : null;
        }
        catch (Exception ex) when (IsProblem(ex, cancellationToken))
        {
            logger.LogInformation("The release at address {Number} is not known: {Problem}", number, PackageStore.Describe(ex));
            return null;
        }
    }

    private static bool IsProblem(Exception ex, CancellationToken cancellationToken) =>
        ex is UpdateException or UnauthorizedAccessException || PackageStore.IsConnectionProblem(ex, cancellationToken);

    private static string CodeOf(Exception ex) =>
        ex is UpdateException update ? update.Code : IsDiskFull(ex) ? UpdateErrors.DiskFull : UpdateErrors.NoConnection;

    /// <summary>True: a newer release is here now, complete. False: this address has nothing new.</summary>
    private async Task<bool> DownloadAsync(Uri address, int number, CancellationToken cancellationToken)
    {
        folders.Create();
        folders.RequireAdminOnly();
        var manifest = await store!.GetManifestAsync(address, cancellationToken);
        if (manifest.Version < current)
        {
            Log($"Address {number} has {manifest.Version}, older than the installed {current}: nothing to do.");
            return false;
        }

        if (manifest.Version == current)
        {
            // The version that runs already (its setup was run by hand): the stations take theirs from here. No update, no notice.
            await store.DownloadAsync(address, manifest, SetupRole.Station, cancellationToken);
            return false;
        }

        foreach (var (role, other) in new[] { (SetupRole.Server, SetupRole.Station), (SetupRole.Station, SetupRole.Server) })
        {
            var rest = store.Received(manifest, other);
            await store.DownloadAsync(address, manifest, role, cancellationToken, received => ShowDownload(manifest, received + rest));
        }

        store.DeleteOlderThan(manifest.Version, keep: current); // the stations still take the running version's
        Log($"Version {manifest.Version} from address {number} is ready to install.");
        return true;
    }

    /// <summary>For the status and, at most once a second, for the open apps.</summary>
    private void ShowDownload(VerifiedManifest manifest, long received)
    {
        var version = manifest.Version.ToString();
        var isNew = download?.Version != version;
        var now = new UpdateDownloadDto(version, received, manifest.File(SetupRole.Server).Size + manifest.File(SetupRole.Station).Size);
        download = now;
        if (isNew)
        {
            Save(ReadCheck() with { Unfinished = version });
        }

        if (isNew || (downloadShown.IsCompleted && Stopwatch.GetElapsedTime(downloadShownAt) >= TimeSpan.FromSeconds(1)))
        {
            downloadShownAt = Stopwatch.GetTimestamp();
            downloadShown = live.UpdateDownloadAsync(new UpdateDownloadEvent(version, received, now.Total, false));
        }
    }

    private async Task StartLaterAsync(ReleaseVersion version)
    {
        try
        {
            await live.UpdateStartingAsync(version.ToString(), options.StartDelaySeconds);
            await Task.Delay(TimeSpan.FromSeconds(options.StartDelaySeconds), lifetime.ApplicationStopping);
            launcher!.Start(current, version);
        }
        catch (OperationCanceledException)
        {
            // The server stops anyway (PC shut down): the button is there again at the next start.
        }
#pragma warning disable CA1031 // Nobody waits for this task: the reason goes to the status and the log.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "The update could not be started.");
            JsonFile.Write(
                folders.Result,
                new UpdateResult
                {
                    From = current.ToString(), To = version.ToString(), Outcome = UpdateOutcome.Cancelled, At = clock.GetLocalNow(),
                    Error = (ex as UpdateException)?.Code ?? UpdateErrors.Failed, Message = ex.Message,
                },
                UpdateJson.Default.UpdateResult);
        }
        finally
        {
            Volatile.Write(ref starting, 0);
        }
    }

    private void Log(string message) => logger.LogInformation("Update: {Message}", message);
}
