using Gym.Contracts;

namespace Gym.Client;

/// <summary>The bakery's selling (docs/PLAN.md "Selling (Deniz)").</summary>
public partial interface IGymApi
{
    /// <summary>The ids of the items sold in the last 30 days, the most sold first (on a station from its own copy).</summary>
    Task<IReadOnlyList<int>> GetBestSellersAsync(CancellationToken ct = default);

    /// <summary>A sale as a full-page invoice, with the buyer's account before and after it (needs the server).</summary>
    Task<SaleInvoiceDto> GetSaleInvoiceAsync(long id, CancellationToken ct = default);

    /// <summary>
    /// The open cake orders, the next one first; <paramref name="closed"/>: those delivered or cancelled in the days. The cake
    /// orders need the server.
    /// </summary>
    Task<IReadOnlyList<CakeOrderDto>> GetCakeOrdersAsync(bool closed = false, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default);

    Task<CakeOrderDto> CreateCakeOrderAsync(SaveCakeOrderRequest request, CancellationToken ct = default);

    Task<CakeOrderDto> UpdateCakeOrderAsync(int id, SaveCakeOrderRequest request, CancellationToken ct = default);

    Task<CakeOrderDto> SetCakeOrderReadyAsync(int id, bool ready = true, CancellationToken ct = default);

    /// <summary>A sale on the customer's account with the rest paid. <c>order_closed</c> when it was delivered or cancelled before.</summary>
    Task<CakeOrderDto> DeliverCakeOrderAsync(int id, DeliverCakeOrderRequest request, CancellationToken ct = default);

    /// <summary>The deposit is given back or kept (<c>cafeteria.orders-cancel</c>).</summary>
    Task<CakeOrderDto> CancelCakeOrderAsync(int id, CancelCakeOrderRequest request, CancellationToken ct = default);

    /// <summary>What was sold above the recorded stock in the days, newest first (<c>cafeteria.all-sales</c>; needs the server).</summary>
    Task<IReadOnlyList<UnrecordedSaleDto>> GetUnrecordedSalesAsync(DateOnly from, DateOnly to, int? cashierId = null, CancellationToken ct = default);
}
