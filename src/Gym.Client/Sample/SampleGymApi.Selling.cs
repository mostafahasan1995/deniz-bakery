using System.Net;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client.Sample;

/// <summary>The bakery's selling (docs/PLAN.md "Selling (Deniz)") on the sample data, with the server's rules.</summary>
public sealed partial class SampleGymApi
{
    public Task<IReadOnlyList<int>> GetBestSellersAsync(CancellationToken ct = default) =>
        ListOf(sales.Where(s => s.Id >= firstBakerySale).SelectMany(s => s.Lines).GroupBy(l => l.ProductId).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key));

    public Task<IReadOnlyList<UnrecordedSaleDto>> GetUnrecordedSalesAsync(DateOnly from, DateOnly to, int? cashierId = null, CancellationToken ct = default) =>
        ListOf(sales
            .Where(s => InRange(s.At, from, to) && (cashierId is null || s.CashierId == cashierId))
            .OrderByDescending(s => s.At)
            .SelectMany(s => s.Lines.Where(l => l.Unrecorded > 0).Select(l => new UnrecordedSaleDto(
                s.Id, s.Number, s.At, s.CashierId, s.CashierName, l.ProductId, l.NameEn, l.NameAr, l.Unrecorded, l.Unit))));

    public Task<SaleInvoiceDto> GetSaleInvoiceAsync(long id, CancellationToken ct = default)
    {
        var sale = sales.FirstOrDefault(s => s.Id == id) ?? throw NotFound("sale_not_found", "No such sale.");
        if (!sale.IsOnAccount)
        {
            return Task.FromResult(new SaleInvoiceDto(sale, null, sale.PaidAmount));
        }

        var account = debts.Where(d => d.StaffId == sale.DebtorStaffId && d.PersonId == sale.DebtorPersonId).Select(d => d.Entry).ToList();
        var own = account.First(e => e.Kind == AccountEntryKind.SaleOnAccount && e.DocumentId == id);
        var before = CurrencyAmounts.Sum(account.Where(e => e.At < own.At).Select(e => (e.Currency, e.Amount)));
        var paid = sale.PaidNow ?? 0;
        return Task.FromResult(new SaleInvoiceDto(
            sale, sale.DebtorPersonId is { } person ? Person(person).Phone : null, paid, before, before.Plus(CurrencyAmounts.Of(sale.Currency, sale.PaidAmount - paid))));
    }

    private readonly List<CakeOrderDto> cakeOrders = [];

    /// <summary>With the bakery's shelf only its own sales count for the best sellers.</summary>
    private long firstBakerySale;

    public Task<IReadOnlyList<CakeOrderDto>> GetCakeOrdersAsync(bool closed = false, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        ListOf(closed
            ? cakeOrders.Where(o => o.ClosedAt is { } at && InRange(at, from ?? Today, to ?? from ?? Today)).OrderByDescending(o => o.ClosedAt)
            : cakeOrders.Where(o => o.IsOpen).OrderBy(o => o.DueAt).ThenBy(o => o.Id));

    public Task<CakeOrderDto> CreateCakeOrderAsync(SaveCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () =>
        {
            var person = DebtorFor(new OnAccountRequest(PersonId: request.PersonId, PersonName: request.CustomerName, PersonPhone: request.Phone)).PersonId!.Value;
            var order = Applied(
                new CakeOrderDto(
                    NextId(), cakeOrders.Count + 1, person, "", null, request.ProductId, "", "", null, null, null, null, null, request.DueAt, 0, settings.InputCurrency,
                    request.Deposit, CakeOrderState.Ordered, DateTime.UtcNow, Me.FullName),
                request);
            if (request.Deposit != 0)
            {
                AddVoucher(new CreateVoucherRequest(VoucherPurpose.DebtPayment, OrderBox(request.CashBoxId), order.PriceCurrency, request.Deposit, PersonId: person), DateTime.UtcNow, Me);
            }

            cakeOrders.Add(order);
            return order;
        }));
    }

    public Task<CakeOrderDto> UpdateCakeOrderAsync(int id, SaveCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Changed(id, order => Applied(order, request)));
    }

    public Task<CakeOrderDto> SetCakeOrderReadyAsync(int id, bool ready = true, CancellationToken ct = default) =>
        Task.FromResult(Changed(id, order => order with { State = ready ? CakeOrderState.Ready : CakeOrderState.Ordered }));

    public Task<CakeOrderDto> DeliverCakeOrderAsync(int id, DeliverCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Changed(id, order =>
        {
            var sale = SellOrder(order, order.Price, order.OptionId, order.OptionName, request.PaidNow ?? Math.Max(0, order.Rest), request.Station, request.CashBoxId, request.PaymentMethodId);
            return Finished(order, CakeOrderState.Delivered) with { SaleId = sale.Id, SaleNumber = sale.Number };
        }));
    }

    public Task<CakeOrderDto> CancelCakeOrderAsync(int id, CancelCakeOrderRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Changed(id, order =>
        {
            var done = Finished(order, CakeOrderState.Cancelled) with { CancelReason = Clean(request.Reason) ?? throw Bad("validation", "Reason is required.") };
            if (order.Deposit == 0)
            {
                return done;
            }

            if (request.KeepDeposit)
            {
                var sale = SellOrder(order, order.Deposit, null, FormattableString.Invariant($"عربون طلبية ملغاة رقم {order.Number}"), 0, request.Station, request.CashBoxId, null);
                return done with { SaleId = sale.Id, SaleNumber = sale.Number, DepositKept = true };
            }

            AddVoucher(new CreateVoucherRequest(VoucherPurpose.CreditPayback, OrderBox(request.CashBoxId), order.PriceCurrency, order.Deposit, PersonId: order.PersonId), DateTime.UtcNow, Me);
            return done;
        }));
    }

    private int OrderBox(int? wanted) => wanted ?? BoxOf(SectionOf(AccountingCodes.Cafeteria).Id).Id;

    private CakeOrderDto Changed(int id, Func<CakeOrderDto, CakeOrderDto> change)
    {
        var index = cakeOrders.FindIndex(o => o.Id == id);
        var order = index < 0 ? throw NotFound("order_not_found", "No such order.") : cakeOrders[index];
        return order.IsOpen
            ? cakeOrders[index] = change(order)
            : throw new GymApiException(HttpStatusCode.Conflict, "order_closed", "The order is already delivered or cancelled.");
    }

    private CakeOrderDto Finished(CakeOrderDto order, CakeOrderState state) => order with { State = state, ClosedAt = DateTime.UtcNow, ClosedBy = Me.FullName };

    private CakeOrderDto Applied(CakeOrderDto order, SaveCakeOrderRequest request)
    {
        var product = Product(request.ProductId);
        var option = request.OptionId is { } wanted ? product.Options.FirstOrDefault(o => o.Id == wanted) ?? throw NotFound("option_not_found", "The item is not sold this way.") : null;
        return order with
        {
            CustomerName = Clean(request.CustomerName) ?? throw Bad("validation", "Name is required."), Phone = Clean(request.Phone), ProductId = product.Id,
            ProductNameEn = product.NameEn, ProductNameAr = product.NameAr, Icon = product.Icon, OptionId = option?.Id, OptionName = Clean(request.OptionName) ?? option?.NameAr,
            People = request.People, CakeText = Clean(request.CakeText), Note = Clean(request.Note), DueAt = request.DueAt, Price = request.Price,
        };
    }

    /// <summary>The order's sale on the customer's account, at the order's price.</summary>
    private ReceiptDto SellOrder(CakeOrderDto order, decimal price, int? optionId, string? name, decimal paidNow, string station, int? cashBoxId, int? paymentMethodId) =>
        CreateSaleAsync(new CreateSaleRequest(
            string.IsNullOrWhiteSpace(station) ? "Admin" : station, [new SaleLineRequest(order.ProductId, 1, optionId, Text: name, UnitPrice: price)],
            Payment: new PaymentRequest(order.PriceCurrency, PaymentMethodId: paymentMethodId, CashBoxId: cashBoxId),
            OnAccount: new OnAccountRequest(PersonId: order.PersonId), PaidNow: paidNow > 0 ? paidNow : null)).GetAwaiter().GetResult();

    /// <summary>An item that ever had a quantity: not only sales and their returns.</summary>
    private bool WasEntered(int productId) => movements.Any(m => m.ProductId == productId && m.SaleId is null);

    /// <summary>The lines with what each took above the recorded stock (<see cref="StockRules.Unrecorded"/>), in their order.</summary>
    private List<ReceiptLineDto> MarkUnrecorded(IEnumerable<ReceiptLineDto> lines)
    {
        var left = new Dictionary<int, decimal>();
        return lines.Select(line =>
        {
            if (!Product(line.ProductId).TracksStock || !WasEntered(line.ProductId))
            {
                return line;
            }

            var stock = left.TryGetValue(line.ProductId, out var known) ? known : StockOf(line.ProductId);
            var goods = line.Quantity * line.PackQuantity;
            left[line.ProductId] = stock - goods;
            return line with { Unrecorded = StockRules.Unrecorded(stock, goods) };
        }).ToList();
    }
}
