using Gym.Api.Live;
using Gym.Infrastructure.Storage;
using Gym.Updates;
using Microsoft.Extensions.Options;

namespace Gym.Api.Updates;

/// <summary>
/// The server's side of the one-press update (docs/PLAN.md "One-press update"): looks for a signed newer release, downloads
/// and checks both setups, hands the server's own update to the updater, and gives the stations their setup. A failure is
/// only a line in the status: normal work never depends on it.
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
        var check = JsonFile.Read(folders.Check, UpdateJson.Default.CheckState) ?? new CheckState();
        var result = launcher?.LastResult;
        var (hours, time) = Hours();
        return new UpdateStatusDto(
            current.ToString(),
            Available()?.Version.ToString(),
            IsOn,
            checking.CurrentCount == 0,
            IsInstalling,
            check.LastTryAt?.UtcDateTime,
            check.LastGoodAt?.UtcDateTime,
            check.Error,
            result is null ? null : new UpdateResultDto(result.From, result.To, (UpdateOutcomeKind)(int)result.Outcome, result.At.UtcDateTime, result.Error, result.Message),
            !hours.Contains(time),
            hours.UntilChange(time) is { } change ? (int)Math.Ceiling(change.TotalSeconds) : null);
    }

    public UpdateSettingsDto GetSettings()
    {
        var settings = UpdateSettings.Load(dataFolder);
        var defaults = product?.UpdateAddresses ?? [];
        var hours = settings.ButtonHours;
        return new UpdateSettingsDto(settings.DailyTime, settings.Addresses is { Count: > 0 } own ? own : defaults, defaults, hours.From, hours.Until);
    }

    public UpdateSettingsDto SaveSettings(SaveUpdateSettingsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var addresses = new List<string>();
        foreach (var text in (request.Addresses ?? []).Where(a => !string.IsNullOrWhiteSpace(a)))
        {
            if (!UpdateSettings.TryNormalizeAddress(text, out var address))
            {
                throw new DomainException("update_address_invalid", $"'{text.Trim()}' is not an address like https://example.com/titanfit/.");
            }

            if (!addresses.Contains(address.AbsoluteUri))
            {
                addresses.Add(address.AbsoluteUri);
            }
        }

        if (addresses.Count > UpdateSettings.MaxAddresses)
        {
            throw new DomainException("update_address_invalid", $"At most {UpdateSettings.MaxAddresses} addresses.");
        }

        // The default list is not stored, so a later version can bring another one.
        var isDefault = addresses.Count == 0 || addresses.SequenceEqual(product?.UpdateAddresses ?? []);
        var before = UpdateSettings.Load(dataFolder);
        new UpdateSettings
        {
            Time = UpdateSettings.FormatTime(request.Time),
            Addresses = isDefault ? null : addresses,
            ButtonFrom = request.ButtonFrom is { } from ? UpdateSettings.FormatTime(from) : before.ButtonFrom,
            ButtonUntil = request.ButtonUntil is { } until ? UpdateSettings.FormatTime(until) : before.ButtonUntil,
        }.Save(dataFolder);
        return GetSettings();
    }

    /// <summary>At the daily time, or at the start when the PC was off at that time; after a failure every 30 minutes.</summary>
    public async Task CheckIfDueAsync(CancellationToken cancellationToken)
    {
        if (!IsOn || IsInstalling)
        {
            return;
        }

        var now = clock.GetLocalNow();
        var state = JsonFile.Read(folders.Check, UpdateJson.Default.CheckState) ?? new CheckState();
        if (CheckSchedule.IsDue(now, UpdateSettings.Load(dataFolder).DailyTime, state))
        {
            await CheckAsync(cancellationToken);
        }
    }

    /// <summary>Tries the addresses in order; the first one with a signed list decides.</summary>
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

        try
        {
            string? error = null;
            foreach (var address in UpdateSettings.Load(dataFolder).AddressesFor(product!))
            {
                try
                {
                    await CheckAsync(address, cancellationToken);
                    var now = clock.GetLocalNow();
                    Save(new CheckState { LastTryAt = now, LastGoodAt = now });
                    return GetStatus();
                }
                catch (Exception ex) when (ex is UpdateException or UnauthorizedAccessException || PackageStore.IsConnectionProblem(ex, cancellationToken))
                {
                    logger.LogWarning("Looking for an update at {Address}: {Problem}", address, ex.Message);
                    var code = ex is UpdateException update ? update.Code : IsDiskFull(ex) ? UpdateErrors.DiskFull : UpdateErrors.NoConnection;
                    error = error is null or UpdateErrors.NoConnection ? code : error;
                }
            }

            var before = JsonFile.Read(folders.Check, UpdateJson.Default.CheckState);
            Save(new CheckState { LastTryAt = clock.GetLocalNow(), LastGoodAt = before?.LastGoodAt, Error = error ?? UpdateErrors.NoConnection });
            return GetStatus();
        }
        finally
        {
            checking.Release();
        }
    }

    /// <summary>
    /// "Update to x.y.z": tells the apps, then hands over to the updater. The updater checks the signature and the files
    /// again; this only makes sure the press was for the release that waits, and in the hours of the button.
    /// </summary>
    /// <param name="atAnyHour">The manager's button in the settings: its endpoint asks for the permission settings too.</param>
    public UpdateStatusDto Start(StartUpdateRequest request, int staffId, bool atAnyHour)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsOn)
        {
            throw new DomainException(UpdateErrors.NoKey, "This installation cannot be updated with the button.");
        }

        var (hours, time) = Hours();
        if (!atAnyHour && !IsInstalling && !hours.Contains(time))
        {
            throw new ConflictException(
                UpdateErrors.OutsideHours,
                $"The update button works from {UpdateSettings.FormatTime(hours.From)} to {UpdateSettings.FormatTime(hours.Until)}, the server's time.");
        }

        if (launcher!.Current is not null || Interlocked.CompareExchange(ref starting, 1, 0) != 0)
        {
            throw new ConflictException("update_running", "An update is running already.");
        }

        var version = Available()?.Version;
        if (version is null || version.Value.ToString() != request.Version)
        {
            Volatile.Write(ref starting, 0);
            throw new ConflictException("update_changed", version is null ? "There is no newer release on the server." : $"The release that waits is {version}.");
        }

        logger.LogWarning(
            "Update {From} -> {To} started by staff member {StaffId} with the {Button}.",
            current, version, staffId, atAnyHour ? "manager's button (any hour)" : "update button");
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

    /// <summary>The hours of the button and the time now, both of this PC.</summary>
    private (ButtonHours Hours, TimeOnly Now) Hours() =>
        (UpdateSettings.Load(dataFolder).ButtonHours, TimeOnly.FromDateTime(clock.GetLocalNow().DateTime));

    private static bool IsDiskFull(Exception ex) => (ex.HResult & 0xFFFF) is 112 or 39;

    private VerifiedManifest? Available() => IsOn ? store!.FindNewer(current, SetupRole.Server, SetupRole.Station) : null;

    private void Save(CheckState state) => JsonFile.Write(folders.Check, state, UpdateJson.Default.CheckState);

    private async Task CheckAsync(Uri address, CancellationToken cancellationToken)
    {
        folders.Create();
        folders.RequireAdminOnly();
        var manifest = await store!.GetManifestAsync(address, cancellationToken);
        if (manifest.Version < current)
        {
            Log($"{address.Host} has {manifest.Version}, older than the installed {current}: nothing to do.");
            return;
        }

        if (manifest.Version > current)
        {
            await store.DownloadAsync(address, manifest, SetupRole.Server, cancellationToken);
        }

        // Also for the version that runs already (its setup was run by hand): the stations take theirs from here.
        await store.DownloadAsync(address, manifest, SetupRole.Station, cancellationToken);
        if (manifest.Version > current)
        {
            store.DeleteOlderThan(manifest.Version, keep: current); // the stations still take the running version's
            Log($"Version {manifest.Version} is ready to install.");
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
