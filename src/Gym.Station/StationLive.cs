using System.Collections.Concurrent;

namespace Gym.Station;

/// <summary>
/// The live events for a local-first station's pages. A server event starts a pull, and the pages get the event after the
/// change is in this PC's database (so a page that reloads on it sees the new data). A reconnect starts a pull too. The
/// changes made on this PC are announced at once (the server's echo of this station's own check-ins is dropped, the page
/// already shows them; it is known by the station's database id, not its name).
/// </summary>
internal sealed class StationLive : ILiveConnection
{
    private readonly SyncEngine engine;
    private readonly ConcurrentQueue<Action> held = new();
    private ILiveConnection server;
    private bool connecting;

    public StationLive(ILiveConnection server, SyncEngine engine)
    {
        this.server = server;
        this.engine = engine;
        engine.Applied += (_, _) => Release();
        Attach(server);
    }

    /// <summary>
    /// H2: the server was found at another address: the pages keep this object (and their subscriptions); the connection
    /// to the old address is closed and one to the new address takes its place (connected at once if it was).
    /// </summary>
    public void ChangeServer(ILiveConnection next)
    {
        ArgumentNullException.ThrowIfNull(next);
        var old = server;
        server = next;
        Attach(next);
        if (connecting)
        {
            next.Connect();
        }

        _ = CloseQuietlyAsync(old);
    }

    /// <summary>
    /// A1: this PC's own stock levels of the products given (its section's warehouse); the server's event has the stock of
    /// all warehouses together. Null: the server's levels are shown as they are.
    /// </summary>
    public Func<IReadOnlyCollection<int>, Task<IReadOnlyList<StockLevelDto>>>? OwnLevels { get; init; }

    private async Task RaiseStockAsync(StockChangedEvent e)
    {
        if (OwnLevels is { } read)
        {
            try
            {
                e = new StockChangedEvent(await read(e.Products.Select(p => p.ProductId).ToList()).ConfigureAwait(false));
            }
#pragma warning disable CA1031 // The database may just be closing: the page reloads at the next change.
            catch (Exception)
#pragma warning restore CA1031
            {
                return;
            }
        }

        StockChanged?.Invoke(e);
    }

    private static async Task CloseQuietlyAsync(ILiveConnection old)
    {
        try
        {
            await old.StopAsync();
            await old.DisposeAsync();
        }
#pragma warning disable CA1031 // The old connection is gone anyway.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private void Attach(ILiveConnection source)
    {
        // Events of a connection that was replaced are dropped.
        bool Current() => ReferenceEquals(source, server);
        source.CheckInRecorded += e =>
        {
            if (!Current())
            {
                return;
            }

            // This PC's own check-in (by its database id: two PCs may have the same name) is already on its screen.
            if (!string.IsNullOrEmpty(e.StationId) && string.Equals(e.StationId, engine.Store.StationId, StringComparison.Ordinal))
            {
                engine.RequestSync();
            }
            else
            {
                Hold(() => CheckInRecorded?.Invoke(e));
            }
        };
        source.MemberChanged += e => HoldIf(Current(), () => MemberChanged?.Invoke(e));
        source.StockChanged += e => HoldIf(Current(), () => _ = RaiseStockAsync(e));
        source.ProductChanged += e => HoldIf(Current(), () => ProductChanged?.Invoke(e));
        source.SaleCompleted += e => HoldIf(Current(), () => SaleCompleted?.Invoke(e));
        source.SettingsChanged += e => HoldIf(Current(), () => SettingsChanged?.Invoke(e));
        source.ExchangeRateChanged += e => HoldIf(Current(), () => ExchangeRateChanged?.Invoke(e));
        source.StaffPunched += e =>
        {
            if (!Current())
            {
                return;
            }

            // Like a check-in: this PC's own punch is already on its screen.
            if (!string.IsNullOrEmpty(e.StationId) && string.Equals(e.StationId, engine.Store.StationId, StringComparison.Ordinal))
            {
                engine.RequestSync();
            }
            else
            {
                Hold(() => StaffPunched?.Invoke(e));
            }
        };
        source.PermissionsChanged += e => HoldIf(Current(), () => PermissionsChanged?.Invoke(e));
        source.UpdateStarting += e =>
        {
            // Nothing to pull first: the server goes away in a moment.
            if (Current())
            {
                UpdateStarting?.Invoke(e);
            }
        };
        source.UpdateDownload += e =>
        {
            if (Current())
            {
                UpdateDownload?.Invoke(e);
            }
        };
        source.SyncChanged += e =>
        {
            if (!Current())
            {
                return;
            }

            engine.RequestSync();
            SyncChanged?.Invoke(e);
        };
        source.StatusChanged += status =>
        {
            if (!Current())
            {
                return;
            }

            if (status == LiveStatus.Connected)
            {
                engine.RequestSync();
            }
            else if (status is LiveStatus.Reconnecting or LiveStatus.Offline)
            {
                // The server went away: the next change is saved here at once instead of waiting for a timeout.
                engine.MarkOffline();
            }

            StatusChanged?.Invoke(status);
        };
    }

    public event Action<CheckInResultDto>? CheckInRecorded;

    public event Action<MemberChangedEvent>? MemberChanged;

    public event Action<StockChangedEvent>? StockChanged;

    public event Action<ProductChangedEvent>? ProductChanged;

    public event Action<SaleCompletedEvent>? SaleCompleted;

    public event Action<SettingsDto>? SettingsChanged;

    public event Action<ExchangeRateStatusDto>? ExchangeRateChanged;

    public event Action<SyncChangedEvent>? SyncChanged;

    public event Action<PunchDto>? StaffPunched;

    public event Action<PermissionsChangedEvent>? PermissionsChanged;

    public event Action<UpdateStartingEvent>? UpdateStarting;

    public event Action<UpdateDownloadEvent>? UpdateDownload;

    public event Action<LiveStatus>? StatusChanged;

    public LiveStatus Status => server.Status;

    public void Connect()
    {
        connecting = true;
        server.Connect();
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        connecting = false;
        return server.StopAsync(cancellationToken);
    }

    public ValueTask DisposeAsync() => server.DisposeAsync();

    // The changes made on this PC.

    public void PublishCheckIn(CheckInResultDto checkIn) => CheckInRecorded?.Invoke(checkIn);

    public void PublishPunch(PunchDto punch) => StaffPunched?.Invoke(punch);

    public void PublishMemberChanged(Guid memberId, MemberChangeKind kind) => MemberChanged?.Invoke(new MemberChangedEvent(memberId, kind));

    public void PublishSale(ReceiptDto receipt) =>
        SaleCompleted?.Invoke(new SaleCompletedEvent(receipt.Id, receipt.Number, receipt.Station, receipt.Total, receipt.At));

    public void PublishStock(IReadOnlyList<StockLevelDto> levels)
    {
        if (levels.Count > 0)
        {
            StockChanged?.Invoke(new StockChangedEvent(levels));
        }
    }

    private void HoldIf(bool current, Action raise)
    {
        if (current)
        {
            Hold(raise);
        }
    }

    private void Hold(Action raise)
    {
        held.Enqueue(raise);
        engine.RequestSync();
    }

    private void Release()
    {
        while (held.TryDequeue(out var raise))
        {
            raise();
        }
    }
}
