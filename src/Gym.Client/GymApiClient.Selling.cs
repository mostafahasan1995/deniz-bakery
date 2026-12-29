using Gym.Contracts;

namespace Gym.Client;

public sealed partial class GymApiClient
{
    public Task<IReadOnlyList<int>> GetBestSellersAsync(CancellationToken ct = default) => GetAsync<IReadOnlyList<int>>("api/sales/best-sellers", ct);

    public Task<IReadOnlyList<CakeOrderDto>> GetCakeOrdersAsync(bool closed = false, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CakeOrderDto>>("api/cake-orders" + Query(("closed", closed ? "true" : null), ("from", from), ("to", to)), ct);

    public Task<CakeOrderDto> CreateCakeOrderAsync(SaveCakeOrderRequest request, CancellationToken ct = default) => PostAsync<CakeOrderDto>("api/cake-orders", request, ct);

    public Task<CakeOrderDto> UpdateCakeOrderAsync(int id, SaveCakeOrderRequest request, CancellationToken ct = default) =>
        SendAsync<CakeOrderDto>(HttpMethod.Put, FormattableString.Invariant($"api/cake-orders/{id}"), request, ct);

    public Task<CakeOrderDto> SetCakeOrderReadyAsync(int id, bool ready = true, CancellationToken ct = default) =>
        PostAsync<CakeOrderDto>(FormattableString.Invariant($"api/cake-orders/{id}/ready") + Query(("ready", ready ? "true" : "false")), null, ct);

    public Task<CakeOrderDto> DeliverCakeOrderAsync(int id, DeliverCakeOrderRequest request, CancellationToken ct = default) =>
        PostAsync<CakeOrderDto>(FormattableString.Invariant($"api/cake-orders/{id}/deliver"), request, ct);

    public Task<CakeOrderDto> CancelCakeOrderAsync(int id, CancelCakeOrderRequest request, CancellationToken ct = default) =>
        PostAsync<CakeOrderDto>(FormattableString.Invariant($"api/cake-orders/{id}/cancel"), request, ct);

    public Task<SaleInvoiceDto> GetSaleInvoiceAsync(long id, CancellationToken ct = default) => GetAsync<SaleInvoiceDto>($"api/sales/{id}/invoice", ct);

    public Task<IReadOnlyList<UnrecordedSaleDto>> GetUnrecordedSalesAsync(DateOnly from, DateOnly to, int? cashierId = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<UnrecordedSaleDto>>("api/sales/unrecorded" + Query(("from", from), ("to", to), ("cashierId", cashierId)), ct);
}
