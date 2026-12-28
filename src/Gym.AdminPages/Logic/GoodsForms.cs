using System.Globalization;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>A line of a bill or a stock document as typed.</summary>
public sealed record GoodsLineInput(int ProductId, string? Quantity, string? UnitCost = null);

/// <summary>What is wrong with a line (null: nothing).</summary>
public sealed record GoodsLineErrors(LocalText? Quantity, LocalText? UnitCost)
{
    public bool IsValid => Quantity is null && UnitCost is null;
}

/// <summary>A purchase bill or a return as typed.</summary>
public sealed record PurchaseInput(
    int? SupplierId,
    Currency Currency,
    int? WarehouseId,
    IReadOnlyList<GoodsLineInput> Lines,
    DateOnly? Date,
    int? SectionId = null,
    string? SupplierBillNo = null,
    string? Discount = null,
    string? Note = null,
    bool PayNow = false,
    int? CashBoxId = null,
    Currency PaidCurrency = Currency.Syp,
    string? Paid = null,
    int? BillId = null);

/// <summary>The forms with goods (A1): purchase bills, returns, transfers between warehouses, goods used or thrown away.</summary>
public static class GoodsForms
{
    /// <summary>A quantity above 0 with up to 3 decimals ("2.5", "٢٫٥").</summary>
    public static (decimal? Value, LocalText? Error) Quantity(string? text) =>
        Number(text, QuantityRules.Decimals) is { } value && value > 0 && value <= QuantityRules.Max ? (value, null) : (null, AccountingErrors.InvalidQuantity);

    /// <summary>The price of one unit, 0 or more, up to 4 decimals (a gram costs less than a cent).</summary>
    public static (decimal? Value, LocalText? Error) UnitCost(string? text, Currency currency) =>
        string.IsNullOrWhiteSpace(text) ? (null, AdminText.Required)
        : Number(text, 4) is { } value && value <= CurrencyRules.MaxAmount(currency) ? (value, null)
        : (null, currency == Currency.Syp ? AdminText.AmountInvalidSyp : AdminText.AmountInvalid);

    /// <summary>A typed number of 0 or more, or null.</summary>
    public static decimal? Number(string? text, int decimals) =>
        decimal.TryParse(NumberText.Plain(text), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) && decimal.Round(value, decimals) == value
            ? value
            : null;

    /// <summary>
    /// Reads the lines. <paramref name="currency"/> null: without a cost. <paramref name="skipEmpty"/>: a line without a
    /// quantity is left out (a return of some of a bill's items).
    /// </summary>
    public static (IReadOnlyList<PurchaseLineRequest> Lines, IReadOnlyList<GoodsLineErrors> Errors) Lines(
        IReadOnlyList<GoodsLineInput> lines, Currency? currency, bool skipEmpty = false)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var read = new List<PurchaseLineRequest>();
        var errors = new List<GoodsLineErrors>();
        foreach (var line in lines)
        {
            if (skipEmpty && (string.IsNullOrWhiteSpace(line.Quantity) || Number(line.Quantity, QuantityRules.Decimals) == 0))
            {
                errors.Add(new GoodsLineErrors(null, null));
                continue;
            }

            var (quantity, quantityError) = Quantity(line.Quantity);
            var (cost, costError) = currency is { } c ? UnitCost(line.UnitCost, c) : (0m, null);
            errors.Add(new GoodsLineErrors(quantityError, costError));
            if (quantity is { } q && cost is { } u)
            {
                read.Add(new PurchaseLineRequest(line.ProductId, q, u));
            }
        }

        return (read, errors);
    }

    /// <summary>The value of one line as the server rounds it.</summary>
    public static decimal LineTotal(decimal quantity, decimal unitCost, Currency currency) => CurrencyRules.Round(quantity * unitCost, currency);

    /// <summary>The bill's total so far: the complete lines minus the discount (never below 0 on screen).</summary>
    public static decimal Total(IReadOnlyList<GoodsLineInput> lines, string? discount, Currency currency)
    {
        var sum = Lines(lines, currency).Lines.Sum(l => LineTotal(l.Quantity, l.UnitCost, currency));
        return Math.Max(0, sum - (AccountingForms.OrZero(discount, currency).Value ?? 0));
    }

    /// <summary>What a return of <paramref name="bill"/> takes off: the goods less their share of the bill's discount (null: no bill).</summary>
    public static decimal ReturnTotal(IReadOnlyList<GoodsLineInput> lines, PurchaseBillDto? bill, Currency currency)
    {
        var read = Lines(lines, currency, skipEmpty: true).Lines.Select(l => (Line: l, Total: LineTotal(l.Quantity, l.UnitCost, currency))).ToList();
        var goods = read.Sum(l => l.Total);
        if (bill is null)
        {
            return goods;
        }

        var atItsCost = read.Where(l => bill.Lines.Any(b => b.ProductId == l.Line.ProductId && b.UnitCost == l.Line.UnitCost)).Sum(l => l.Total);
        return goods - PurchaseMath.DiscountOf(atItsCost, bill.Subtotal, bill.Discount, currency);
    }

    public sealed record BillResult(
        CreatePurchaseBillRequest? Request,
        LocalText? SupplierError,
        LocalText? WarehouseError,
        LocalText? DateError,
        LocalText? LinesError,
        LocalText? DiscountError,
        LocalText? BoxError,
        LocalText? PaidError,
        IReadOnlyList<GoodsLineErrors> LineErrors);

    /// <summary>A purchase bill: the supplier, at least one complete line, and the box and amount when something is paid now.</summary>
    public static BillResult Bill(PurchaseInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (lines, lineErrors) = Lines(input.Lines, input.Currency);
        var (discount, discountError) = AccountingForms.OrZero(input.Discount, input.Currency);
        if (discountError is null && lineErrors.All(e => e.IsValid) && discount > lines.Sum(l => LineTotal(l.Quantity, l.UnitCost, input.Currency)))
        {
            discountError = Pages.PurchasesText.DiscountTooBig;
        }

        var (paid, paidError) = input.PayNow ? FinanceForms.PositiveAmount(input.Paid, input.PaidCurrency) : (null, null);
        var result = new BillResult(
            null,
            input.SupplierId is null ? AccountingErrors.SupplierRequired : null,
            input.WarehouseId is null ? AdminText.Required : null,
            input.Date is null ? AdminText.Required : null,
            input.Lines.Count == 0 ? AccountingErrors.EmptyBill : null,
            discountError,
            input.PayNow && input.CashBoxId is null ? AdminText.Required : null,
            paidError,
            lineErrors);
        var valid = result is { SupplierError: null, WarehouseError: null, DateError: null, LinesError: null, DiscountError: null, BoxError: null, PaidError: null }
                    && lineErrors.All(e => e.IsValid);
        return valid
            ? result with
            {
                Request = new CreatePurchaseBillRequest(
                    input.SupplierId!.Value, input.Currency, input.WarehouseId!.Value, lines, input.Date, input.SectionId, FormChecks.Optional(input.SupplierBillNo),
                    discount ?? 0, FormChecks.Optional(input.Note),
                    input.PayNow ? new PurchasePaymentRequest(input.CashBoxId!.Value, input.PaidCurrency, paid!.Value) : null),
            }
            : result;
    }

    public sealed record ReturnResult(
        CreatePurchaseReturnRequest? Request, LocalText? SupplierError, LocalText? WarehouseError, LocalText? DateError, LocalText? LinesError, IReadOnlyList<GoodsLineErrors> LineErrors);

    /// <summary>Goods sent back: of a bill (only the lines with a quantity) or without one.</summary>
    public static ReturnResult Return(PurchaseInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (lines, lineErrors) = Lines(input.Lines, input.Currency, skipEmpty: input.BillId is not null);
        LocalText? linesError = lines.Count == 0 && lineErrors.All(e => e.IsValid) ? AccountingErrors.EmptyDocument : null;
        LocalText? supplierError = input.SupplierId is null ? AccountingErrors.SupplierRequired : null;
        LocalText? warehouseError = input.WarehouseId is null ? AdminText.Required : null;
        LocalText? dateError = input.Date is null ? AdminText.Required : null;
        var valid = linesError is null && supplierError is null && warehouseError is null && dateError is null && lineErrors.All(e => e.IsValid);
        return new ReturnResult(
            valid
                ? new CreatePurchaseReturnRequest(
                    input.SupplierId!.Value, input.Currency, input.WarehouseId!.Value, lines, input.BillId, input.Date, input.SectionId, FormChecks.Optional(input.Note))
                : null,
            supplierError, warehouseError, dateError, linesError, lineErrors);
    }

    public sealed record StockResult<T>(T? Request, LocalText? FromError, LocalText? ToError, LocalText? DateError, LocalText? ReasonError, LocalText? LinesError, IReadOnlyList<GoodsLineErrors> LineErrors)
        where T : class;

    /// <summary>Goods moved from one warehouse to another.</summary>
    public static StockResult<CreateStockTransferRequest> Transfer(
        int? from, int? to, IReadOnlyList<GoodsLineInput> typed, DateOnly? date, int? givenBy, int? receivedBy, string? note)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var (lines, errors) = Lines(typed, null);
        LocalText? fromError = from is null ? AdminText.Required : null;
        LocalText? toError = to is null ? AdminText.Required : to == from ? AccountingErrors.SameWarehouse : null;
        LocalText? dateError = date is null ? AdminText.Required : null;
        LocalText? linesError = typed.Count == 0 ? AccountingErrors.EmptyDocument : null;
        var valid = fromError is null && toError is null && dateError is null && linesError is null && errors.All(e => e.IsValid);
        return new StockResult<CreateStockTransferRequest>(
            valid ? new CreateStockTransferRequest(from!.Value, to!.Value, Stock(lines), givenBy, receivedBy, date, FormChecks.Optional(note)) : null,
            fromError, toError, dateError, null, linesError, errors);
    }

    /// <summary>Goods used in the kitchen or thrown away, with a reason.</summary>
    public static StockResult<CreateStockIssueRequest> Issue(StockDocumentKind kind, int? from, IReadOnlyList<GoodsLineInput> typed, DateOnly? date, string? reason)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var (lines, errors) = Lines(typed, null);
        LocalText? fromError = from is null ? AdminText.Required : null;
        LocalText? dateError = date is null ? AdminText.Required : null;
        var (text, reasonError) = FormChecks.Required(reason);
        LocalText? linesError = typed.Count == 0 ? AccountingErrors.EmptyDocument : null;
        var valid = fromError is null && dateError is null && reasonError is null && linesError is null && errors.All(e => e.IsValid);
        return new StockResult<CreateStockIssueRequest>(
            valid ? new CreateStockIssueRequest(kind, from!.Value, Stock(lines), text!, date) : null, fromError, null, dateError, reasonError, linesError, errors);
    }

    private static List<StockLineRequest> Stock(IReadOnlyList<PurchaseLineRequest> lines) => lines.Select(l => new StockLineRequest(l.ProductId, l.Quantity)).ToList();
}
