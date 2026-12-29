namespace Gym.Station;

/// <summary>The bakery's selling (docs/PLAN.md "Selling (Deniz)"): the best sellers from this PC's copy, the rest on the server.</summary>
public sealed partial class LocalFirstGymApi
{
    public Task<IReadOnlyList<int>> GetBestSellersAsync(CancellationToken ct = default) => ReadAsync((db, clock) => Sales(db, clock).BestSellersAsync(ct), ct);

    public Task<IReadOnlyList<CakeOrderDto>> GetCakeOrdersAsync(bool closed = false, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCakeOrdersAsync(closed, from, to, c), ct);

    /// <summary>The money of an order goes into (and out of) this PC's own box.</summary>
    public async Task<CakeOrderDto> CreateCakeOrderAsync(SaveCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request = request with { CashBoxId = request.CashBoxId ?? await OwnBoxAsync(ct) };
        return await OnlineThenSync(c => remote.CreateCakeOrderAsync(request, c), ct);
    }

    public Task<CakeOrderDto> UpdateCakeOrderAsync(int id, SaveCakeOrderRequest request, CancellationToken ct = default) => OnlineThenSync(c => remote.UpdateCakeOrderAsync(id, request, c), ct);

    public Task<CakeOrderDto> SetCakeOrderReadyAsync(int id, bool ready = true, CancellationToken ct = default) => engine.OnlineAsync(c => remote.SetCakeOrderReadyAsync(id, ready, c), ct);

    public async Task<CakeOrderDto> DeliverCakeOrderAsync(int id, DeliverCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request = request with { CashBoxId = request.CashBoxId ?? await OwnBoxAsync(ct) };
        return await OnlineThenSync(c => remote.DeliverCakeOrderAsync(id, request, c), ct);
    }

    public async Task<CakeOrderDto> CancelCakeOrderAsync(int id, CancelCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request = request with { CashBoxId = request.CashBoxId ?? await OwnBoxAsync(ct) };
        return await OnlineThenSync(c => remote.CancelCakeOrderAsync(id, request, c), ct);
    }

    public Task<SaleInvoiceDto> GetSaleInvoiceAsync(long id, CancellationToken ct = default) => engine.OnlineAsync(c => remote.GetSaleInvoiceAsync(id, c), ct);

    public Task<IReadOnlyList<UnrecordedSaleDto>> GetUnrecordedSalesAsync(DateOnly from, DateOnly to, int? cashierId = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetUnrecordedSalesAsync(from, to, cashierId, c), ct);
}
