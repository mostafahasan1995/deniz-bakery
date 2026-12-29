using System.Net;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client.Sample;

/// <summary>
/// Accounting (A1) on the sample, the goods side: suppliers and purchase bills, warehouses and stock documents, what
/// others owe us, item costs, refunds, the section profit and the month close.
/// </summary>
public sealed partial class SampleGymApi
{
    private readonly List<SupplierRow> suppliers = [];
    private readonly List<PurchaseRow> purchases = [];
    private readonly List<WarehouseDto> warehouses = [];
    private readonly List<StockDocumentDto> stockDocuments = [];
    private readonly List<PersonDto> people = [];
    private readonly List<DebtRow> debts = [];
    private readonly List<RefundDto> refunds = [];
    private readonly List<MonthCloseDto> monthCloses = [];
    private readonly Dictionary<int, decimal> productCosts = [];
    private readonly Dictionary<(int Year, int Month, int StaffId), decimal> payrollDebts = [];

    // Suppliers

    public Task<IReadOnlyList<SupplierDto>> GetSuppliersAsync(bool includeInactive = false, CancellationToken ct = default) =>
        ListOf(suppliers.Where(s => includeInactive || s.IsActive).OrderBy(s => s.Name, StringComparer.Ordinal).Select(ToDto));

    public Task<SupplierDto> CreateSupplierAsync(SaveSupplierRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = new SupplierRow { Id = NextId() };
        Fill(supplier, request);
        suppliers.Add(supplier);
        return Task.FromResult(ToDto(supplier));
    }

    public Task<SupplierDto> UpdateSupplierAsync(int id, SaveSupplierRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = Supplier(id);
        Fill(supplier, request);
        return Task.FromResult(ToDto(supplier));
    }

    public Task<SupplierStatementDto> GetSupplierStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var supplier = Supplier(id);
        var (opening, closing, entries) = AccountStatementRules.Build(EntriesOf(supplier), from, to);
        return Task.FromResult(new SupplierStatementDto(ToDto(supplier), from, to, opening, closing, entries));
    }

    // Purchases

    public Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        DateOnly? from = null, DateOnly? to = null, int? supplierId = null, bool unpaidOnly = false, CancellationToken ct = default) =>
        ListOf(purchases
            .Where(p => (from is null || p.Date >= from) && (to is null || p.Date <= to) && (supplierId is null || p.Supplier.Id == supplierId))
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
            .Select(ToSummary)
            .Where(p => !unpaidOnly || p.Remaining > 0));

    public Task<PurchaseBillDto> GetPurchaseAsync(int id, CancellationToken ct = default) => Task.FromResult(ToDto(Purchase(id)));

    public Task<AccountingResult<PurchaseBillDto>> CreatePurchaseBillAsync(CreatePurchaseBillRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () => CreateBill(request)));
    }

    private AccountingResult<PurchaseBillDto> CreateBill(CreatePurchaseBillRequest request)
    {
        if (request.Payment is { Amount: > 0 } paid)
        {
            CheckMayPay(paid.CashBoxId);
        }

        var bill = AddPurchase(
            PurchaseKind.Bill, request.SupplierId, request.Currency, request.WarehouseId, request.Lines, request.Date, request.SectionId, request.SupplierBillNo,
            request.Discount, request.Note, null, DateTime.UtcNow, Me);
        IReadOnlyList<AccountingWarningDto> warnings = [];
        if (request.Payment is { Amount: > 0 } payment)
        {
            AddVoucher(new CreateVoucherRequest(VoucherPurpose.SupplierPayment, payment.CashBoxId, payment.Currency, payment.Amount, bill.Date, BillId: bill.Id), DateTime.UtcNow, Me);
            warnings = BoxWarnings(payment.CashBoxId, payment.Currency);
        }

        PublishStock(bill.Lines.Select(l => l.ProductId));
        return new AccountingResult<PurchaseBillDto>(ToDto(bill), warnings);
    }

    public Task<AccountingResult<PurchaseBillDto>> CreatePurchaseReturnAsync(CreatePurchaseReturnRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () => CreateReturn(request)));
    }

    private AccountingResult<PurchaseBillDto> CreateReturn(CreatePurchaseReturnRequest request)
    {
        var of = request.BillId is { } billId ? Purchase(billId) : null;
        if (of?.Cancelled is not null)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "purchase_cancelled", "This bill is cancelled: its goods already went back.");
        }

        var back = AddPurchase(
            PurchaseKind.Return, of?.Supplier.Id ?? request.SupplierId, of?.Currency ?? request.Currency, request.WarehouseId, request.Lines, request.Date,
            of is null ? request.SectionId : of.SectionId, null, 0, request.Note, of?.Id, DateTime.UtcNow, Me);
        PublishStock(back.Lines.Select(l => l.ProductId));
        return new AccountingResult<PurchaseBillDto>(
            ToDto(back), [.. StockWarnings(back.WarehouseId, back.Lines.Select(l => l.ProductId)), .. of is null ? [] : ReturnWarnings(of, back)]);
    }

    private IEnumerable<PurchaseRow> ReturnsOf(PurchaseRow bill) => purchases.Where(p => p.ReturnOfId == bill.Id && p.Cancelled is null);

    /// <summary>The items of a return that now went back in a larger quantity than the bill has.</summary>
    private IEnumerable<AccountingWarningDto> ReturnWarnings(PurchaseRow bill, PurchaseRow back) =>
        back.Lines.Select(l => l.ProductId).Distinct()
            .Select(id => (Product: Product(id), Extra: ReturnsOf(bill).SelectMany(r => r.Lines).Where(l => l.ProductId == id).Sum(l => l.Quantity)
                                                        - bill.Lines.Where(l => l.ProductId == id).Sum(l => l.Quantity)))
            .Where(x => x.Extra > 0)
            .Select(x => new AccountingWarningDto(AccountingWarningKind.ReturnAboveBought, x.Product.NameEn, x.Product.NameAr, QuantityRules.Trim(x.Extra), Id: x.Product.Id));

    public Task<AccountingResult<PurchaseBillDto>> CancelPurchaseAsync(int id, CancelRequest request, CancellationToken ct = default)
    {
        var bill = Purchase(id);
        var cancelled = new List<PurchaseRow> { bill };
        if (bill.Kind == PurchaseKind.Bill && bill.Cancelled is null)
        {
            cancelled.AddRange(ReturnsOf(bill)); // a cancelled bill takes its returns with it
        }

        cancelled.ForEach(p => CheckMonthOpen(p.Date));
        foreach (var purchase in cancelled)
        {
            purchase.Cancelled = Cancelled(request, purchase.Cancelled);
            foreach (var line in purchase.Lines)
            {
                AddMovement(Product(line.ProductId), purchase.Kind == PurchaseKind.Bill ? -line.Quantity : line.Quantity,
                    purchase.Kind == PurchaseKind.Bill ? StockMovementType.Purchase : StockMovementType.PurchaseReturn, null, purchase.Cancelled.Reason, DateTime.UtcNow,
                    warehouseId: purchase.WarehouseId);
            }
        }

        return Task.FromResult(new AccountingResult<PurchaseBillDto>(ToDto(bill), StockWarnings(bill.WarehouseId, bill.Lines.Select(l => l.ProductId))));
    }

    public Task<PurchasesReportDto> GetPurchasesReportAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var rows = purchases.Where(p => p.Cancelled is null && p.Date >= from && p.Date <= to).ToList();
        decimal Value(PurchaseRow p, decimal amount) => In(settings.InputCurrency, p.Kind == PurchaseKind.Return ? -amount : amount, p.Currency, p.CreatedAt);
        return Task.FromResult(new PurchasesReportDto(
            from, to, settings.InputCurrency, rows.Count(p => p.Kind == PurchaseKind.Bill), rows.Sum(p => Value(p, p.Total)),
            rows.GroupBy(p => p.Supplier).Select(g => new PurchaseTotalDto(g.Key.Id, g.Key.Name, g.Key.Name, g.Sum(p => Value(p, p.Total)))).OrderByDescending(t => t.Total).ToList(),
            rows.GroupBy(p => p.SectionId)
                .Select(g => new PurchaseTotalDto(g.Key, g.Key is { } s ? Section(s).NameEn : "No section", g.Key is { } a ? Section(a).NameAr : "بلا قسم", g.Sum(p => Value(p, p.Total))))
                .OrderByDescending(t => t.Total).ToList(),
            rows.SelectMany(p => p.Lines.Zip(PurchaseMath.NetLines(p.Lines.Select(l => l.LineTotal).ToList(), p.Discount, p.Currency), (l, net) => (Purchase: p, Line: l, Net: net)))
                .GroupBy(x => x.Line.ProductId)
                .Select(g =>
                {
                    var product = Product(g.Key);
                    return new PurchaseItemTotalDto(
                        product.Id, product.NameEn, product.NameAr, product.Unit, g.Sum(x => x.Purchase.Kind == PurchaseKind.Return ? -x.Line.Quantity : x.Line.Quantity),
                        g.Sum(x => Value(x.Purchase, x.Net)));
                })
                .OrderByDescending(t => t.Total).ToList()));
    }

    // What others owe us

    public Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(bool includeSettled = false, CancellationToken ct = default) =>
        ListOf(debts
            .Select(d => (d.StaffId, d.PersonId)).Distinct()
            .Select(d => DebtorOf(d.StaffId, d.PersonId))
            .Where(d => includeSettled || !d.Balance.IsZero)
            .OrderBy(d => d.Name, StringComparer.Ordinal));

    public Task<DebtorStatementDto> GetDebtorStatementAsync(int? staffId, int? personId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var debtor = DebtorOf(staffId, personId);
        var (opening, closing, entries) = AccountStatementRules.Build(debts.Where(d => d.StaffId == staffId && d.PersonId == personId).Select(d => d.Entry), from, to);
        return Task.FromResult(new DebtorStatementDto(debtor, from, to, opening, closing, entries));
    }

    public Task<IReadOnlyList<PersonDto>> GetPeopleAsync(bool includeInactive = false, CancellationToken ct = default) =>
        ListOf(people.Where(p => includeInactive || p.IsActive).OrderBy(p => p.Name, StringComparer.Ordinal));

    public Task<PersonDto> CreatePersonAsync(SavePersonRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var person = new PersonDto(NextId(), Name(request.Name), Clean(request.Phone), Clean(request.Note), request.IsActive, request.IsTrader ?? false);
        people.Add(person);
        return Task.FromResult(person);
    }

    public Task<PersonDto> UpdatePersonAsync(int id, SavePersonRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var old = Person(id);
        var person = new PersonDto(id, Name(request.Name), Clean(request.Phone), Clean(request.Note), request.IsActive, request.IsTrader ?? old.IsTrader);
        people[people.IndexOf(old)] = person;
        return Task.FromResult(person);
    }

    public Task<PayrollDto> SetPayrollDebtAsync(int year, int month, int staffId, SetPayrollDebtRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (paidPayrolls.ContainsKey((year, month)))
        {
            throw new GymApiException(HttpStatusCode.Conflict, "payroll_paid", "This month's payroll is paid: it does not change any more.");
        }

        if (request.Amount is < 0)
        {
            throw Bad("invalid_amount", "The amount cannot be negative.");
        }

        _ = Staff(staffId);
        if (request.Amount is { } amount)
        {
            payrollDebts[(year, month, staffId)] = CurrencyRules.Round(amount, settings.InputCurrency);
        }
        else
        {
            payrollDebts.Remove((year, month, staffId));
        }

        return Task.FromResult(Payroll(year, month));
    }

    // Warehouses

    public Task<IReadOnlyList<WarehouseDto>> GetWarehousesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        ListOf(warehouses.Where(w => includeInactive || w.IsActive).OrderBy(w => w.SortOrder).ThenBy(w => w.Id));

    public Task<WarehouseDto> CreateWarehouseAsync(SaveWarehouseRequest request, CancellationToken ct = default) => Task.FromResult(SaveWarehouse(null, request));

    public Task<WarehouseDto> UpdateWarehouseAsync(int id, SaveWarehouseRequest request, CancellationToken ct = default) => Task.FromResult(SaveWarehouse(Warehouse(id), request));

    public Task<WarehouseStockReportDto> GetWarehouseStockAsync(CancellationToken ct = default) => Task.FromResult(new WarehouseStockReportDto(
        settings.InputCurrency,
        warehouses.Where(w => w.IsActive).OrderBy(w => w.SortOrder).ToList(),
        products.Where(p => p.TracksStock && (p.IsActive || StockOf(p.Id) != 0))
            .OrderBy(p => Category(p.CategoryId).SortOrder).ThenBy(p => p.NameEn, StringComparer.OrdinalIgnoreCase)
            .Select(p => new WarehouseStockRowDto(
                p.Id, p.NameEn, p.NameAr, p.CategoryId, p.Unit, p.IsForSale, p.MinStock,
                warehouses.Select(w => new WarehouseQuantityDto(w.Id, StockIn(p.Id, w.Id))).Where(q => q.Quantity != 0).ToList(), UnitCostOf(p.Id), ValueOfStock(p.Id)))
            .ToList()));

    public Task<IReadOnlyList<StockDocumentDto>> GetStockDocumentsAsync(
        DateOnly from, DateOnly to, StockDocumentKind? kind = null, int? warehouseId = null, CancellationToken ct = default) =>
        ListOf(stockDocuments
            .Where(d => d.Date >= from && d.Date <= to && (kind is null || d.Kind == kind)
                        && (warehouseId is null || d.FromWarehouseId == warehouseId || d.ToWarehouseId == warehouseId))
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id));

    public Task<StockDocumentDto> GetStockDocumentAsync(int id, CancellationToken ct = default) => Task.FromResult(StockDocument(id));

    public Task<AccountingResult<StockDocumentDto>> CreateStockTransferAsync(CreateStockTransferRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.FromWarehouseId == request.ToWarehouseId)
        {
            throw Bad("same_warehouse", "Choose two different warehouses.");
        }

        return Task.FromResult(Once(request.RequestId, () =>
        {
            var document = AddStockDocument(
                StockDocumentKind.Transfer, request.FromWarehouseId, request.ToWarehouseId, request.Lines, request.Date, request.Note, request.GivenById, request.ReceivedById,
                DateTime.UtcNow, Me);
            return new AccountingResult<StockDocumentDto>(document,
            [
                .. StockWarnings(document.FromWarehouseId, document.Lines.Select(l => l.ProductId)),
                .. document.Lines.Where(l => l.Cost is null).Select(l => new AccountingWarningDto(AccountingWarningKind.CostUnknown, l.NameEn, l.NameAr, l.Quantity, Id: l.ProductId)),
            ]);
        }));
    }

    public Task<AccountingResult<StockDocumentDto>> CreateStockIssueAsync(CreateStockIssueRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind == StockDocumentKind.Transfer)
        {
            throw Bad("validation", "Choose issue or waste.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw Bad("reason_required", "Write the reason.");
        }

        return Task.FromResult(Once(request.RequestId, () =>
        {
            var document = AddStockDocument(request.Kind, request.WarehouseId, null, request.Lines, request.Date, request.Reason, null, null, DateTime.UtcNow, Me);
            return new AccountingResult<StockDocumentDto>(document, StockWarnings(document.FromWarehouseId, document.Lines.Select(l => l.ProductId)));
        }));
    }

    public Task<AccountingResult<StockDocumentDto>> CancelStockDocumentAsync(int id, CancelRequest request, CancellationToken ct = default)
    {
        var old = StockDocument(id);
        CheckMonthOpen(old.Date);
        var document = old with { Cancelled = Cancelled(request, old.Cancelled) };
        stockDocuments[stockDocuments.IndexOf(old)] = document;
        MoveGoods(document, back: true, DateTime.UtcNow, Me);
        return Task.FromResult(new AccountingResult<StockDocumentDto>(
            document, document.ToWarehouseId is { } to ? StockWarnings(to, document.Lines.Select(l => l.ProductId)) : []));
    }

    public Task<IReadOnlyList<ProductCostDto>> GetProductCostsAsync(CancellationToken ct = default) =>
        ListOf(products.Where(p => p.IsActive).OrderBy(p => p.NameEn, StringComparer.OrdinalIgnoreCase).Select(ToCost));

    public Task<ProductCostDto> SetProductCostAsync(int productId, SetProductCostRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var product = Product(productId);
        if (request.Cost is { } cost)
        {
            productCosts[productId] = cost >= 0 ? CurrencyRules.Round(cost, settings.InputCurrency) : throw Bad("invalid_amount", "The cost cannot be negative.");
        }
        else
        {
            productCosts.Remove(productId);
        }

        return Task.FromResult(ToCost(product));
    }

    // Refunds

    public Task<IReadOnlyList<RefundDto>> GetRefundsAsync(DateOnly from, DateOnly to, RefundKind? kind = null, CancellationToken ct = default) =>
        ListOf(refunds.Where(r => r.Date >= from && r.Date <= to && (kind is null || r.Kind == kind)).OrderByDescending(r => r.Id));

    public Task<IReadOnlyList<RefundDto>> GetSaleRefundsAsync(long saleId, CancellationToken ct = default) =>
        ListOf(refunds.Where(r => r.SaleId == saleId).OrderBy(r => r.Id));

    public Task<AccountingResult<RefundDto>> RefundSaleAsync(long saleId, RefundSaleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () =>
        {
            var refund = AddSaleRefund(saleId, request.AtTill ? request with { CashBoxId = TillBox(saleId, request.CashBoxId) } : request, DateTime.UtcNow, Me);
            PublishStock(refund.Lines!.Select(l => l.ProductId));
            return new AccountingResult<RefundDto>(refund, refund.CashBoxId is { } box ? BoxWarnings(box, refund.Currency) : []);
        }));
    }

    public Task<AccountingResult<RefundDto>> RefundSubscriptionAsync(int subscriptionId, RefundSubscriptionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () =>
        {
            var refund = AddSubscriptionRefund(subscriptionId, request, DateTime.UtcNow, Me);
            return new AccountingResult<RefundDto>(refund, BoxWarnings(request.CashBoxId, refund.Currency));
        }));
    }

    // Section profit and month close

    public Task<StaffDto> SetStaffSectionAsync(int staffId, SetStaffSectionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SectionId is { } section)
        {
            _ = Section(section);
        }

        var old = Staff(staffId);
        return Task.FromResult(Replace(old, old with { SectionId = request.SectionId }));
    }

    public Task<SectionProfitReportDto> GetSectionProfitAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var target = settings.InputCurrency;
        var money = Converter(target);
        var paid = subscriptions.Where(s => InRange(s.CreatedAt, from, to)).ToList();
        var sold = sales.Where(s => InRange(s.At, from, to)).ToList();
        var spent = expenses.Where(x => x.Date >= from && x.Date <= to).ToList();
        var given = refunds.Where(r => r.Date >= from && r.Date <= to).ToList();
        var reception = SectionOf(AccountingCodes.Reception).Id;
        int? SaleSection(long? saleId) => sales.FirstOrDefault(s => s.Id == saleId)?.SectionId;
        decimal RefundOf(int? section, Func<RefundDto, bool> which) =>
            given.Where(which).Where(r => (r.Kind == RefundKind.Sale ? SaleSection(r.SaleId) : reception) == section).Sum(RefundValue);
        SubscriptionKind? KindOf(RefundDto r) => subscriptions.FirstOrDefault(s => s.Id == r.SubscriptionId)?.Kind;
        decimal SalaryOf(ExpenseDto x, int? section)
        {
            var payroll = paidPayrolls.Values.First(p => p.ExpenseId == x.Id);
            return money.Amount(x.Currency, payroll.Lines.Where(l => l.SectionId == section).Sum(l => l.Cost), x.ExchangeRate, x.CreatedAt);
        }

        SectionProfitDto Row(int? id, string nameEn, string nameAr)
        {
            var refundSale = RefundOf(id, r => r.Kind == RefundKind.Sale);
            var refundMembership = RefundOf(id, r => KindOf(r) == SubscriptionKind.Membership);
            var refundPrivate = RefundOf(id, r => KindOf(r) == SubscriptionKind.PrivateTraining);
            return new SectionProfitDto(
                id, nameEn, nameAr,
                id == reception ? paid.Where(s => s.Kind == SubscriptionKind.Membership).Sum(s => ValueOf(s, money)) - refundMembership : 0,
                id == reception ? paid.Where(s => s.Kind == SubscriptionKind.PrivateTraining).Sum(s => ValueOf(s, money)) - refundPrivate : 0,
                sold.Where(s => s.SectionId == id).Sum(s => ValueOf(s, money)) - refundSale,
                PurchasesIn(from, to, p => p.SectionId == id),
                spent.Where(x => x.IsFromPayroll).Sum(x => SalaryOf(x, id)),
                spent.Where(x => !x.IsFromPayroll && x.SectionId == id).Sum(x => money.Amount(x.Currency, x.Amount, x.ExchangeRate, x.CreatedAt)),
                refundSale + refundMembership + refundPrivate,
                GoodsMovedTo(id, from, to),
                CashDifferencesIn(from, to, box => box.SectionId == id));
        }

        var rows = sections.OrderBy(s => s.SortOrder).Select(s => Row(s.Id, s.NameEn, s.NameAr)).ToList();
        rows.Add(Row(null, "General", "عام"));
        return Task.FromResult(new SectionProfitReportDto(from, to, target, rows, StockValue(), RawMaterials(from, to), WithdrawalsIn(from, to)));
    }

    public Task<IReadOnlyList<MonthCloseDto>> GetMonthClosesAsync(CancellationToken ct = default) =>
        ListOf(monthCloses.OrderByDescending(m => m.Year).ThenByDescending(m => m.Month));

    public Task<MonthCloseDto> CloseMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (monthCloses.Any(m => m.Year == year && m.Month == month && m.IsClosed))
        {
            throw new GymApiException(HttpStatusCode.Conflict, "month_already_closed", "This month is already closed.");
        }

        if (new DateOnly(year, month, 1).AddMonths(1) > Today)
        {
            throw Bad("month_not_finished", "Only a finished month can be closed.");
        }

        monthCloses.RemoveAll(m => m.Year == year && m.Month == month);
        var closed = new MonthCloseDto(year, month, true, DateTime.UtcNow, Me.FullName, Clean(request.Note));
        monthCloses.Add(closed);
        return Task.FromResult(closed);
    }

    public Task<MonthCloseDto> ReopenMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var index = monthCloses.FindIndex(m => m.Year == year && m.Month == month && m.IsClosed);
        if (index < 0)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "month_not_closed", "This month is not closed.");
        }

        monthCloses[index] = monthCloses[index] with { IsClosed = false, ReopenedAt = DateTime.UtcNow, ReopenedBy = Me.FullName, Note = Clean(request.Note) ?? monthCloses[index].Note };
        return Task.FromResult(monthCloses[index]);
    }

    // The rules

    private void CheckMonthOpen(DateOnly day)
    {
        if (monthCloses.Any(m => m.IsClosed && m.Year == day.Year && m.Month == day.Month))
        {
            throw new GymApiException(HttpStatusCode.Conflict, "month_closed", "This month is closed: use a day of an open month, or open it again.");
        }
    }

    private SupplierRow Supplier(int id) => suppliers.FirstOrDefault(s => s.Id == id) ?? throw NotFound("supplier_not_found", "No such supplier.");

    private PurchaseRow Purchase(int id) => purchases.FirstOrDefault(p => p.Id == id) ?? throw NotFound("purchase_not_found", "No such bill.");

    private PersonDto Person(int id) => people.FirstOrDefault(p => p.Id == id) ?? throw NotFound("person_not_found", "No such person.");

    private WarehouseDto Warehouse(int id) => warehouses.FirstOrDefault(w => w.Id == id) ?? throw NotFound("warehouse_not_found", "No such warehouse.");

    private WarehouseDto WarehouseCalled(string code) => warehouses.First(w => w.Code == code);

    private StockDocumentDto StockDocument(int id) => stockDocuments.FirstOrDefault(d => d.Id == id) ?? throw NotFound("stock_document_not_found", "No such document.");

    private static void Fill(SupplierRow supplier, SaveSupplierRequest request)
    {
        supplier.Name = Name(request.Name);
        supplier.Phone = Clean(request.Phone);
        supplier.Note = Clean(request.Note);
        supplier.IsActive = request.IsActive;
        supplier.Opening = request.OpeningBalance ?? supplier.Opening;
    }

    private IEnumerable<AccountEntryDto> EntriesOf(SupplierRow supplier)
    {
        foreach (var currency in new[] { Currency.Usd, Currency.Syp })
        {
            if (supplier.Opening.In(currency) != 0)
            {
                yield return new AccountEntryDto(LocalDay(supplier.CreatedAt), supplier.CreatedAt, AccountEntryKind.OpeningBalance, currency, supplier.Opening.In(currency), 0);
            }
        }

        foreach (var p in purchases.Where(p => p.Supplier == supplier && p.Cancelled is null))
        {
            var bought = p.Kind == PurchaseKind.Bill;
            yield return new AccountEntryDto(
                p.Date, p.CreatedAt, bought ? AccountEntryKind.PurchaseBill : AccountEntryKind.PurchaseReturn, p.Currency, bought ? p.Total : -p.Total, 0, p.Id, p.Number, p.Note);
        }

        foreach (var v in vouchers.Where(v => v.SupplierId == supplier.Id && v.Cancelled is null))
        {
            var payment = v.Kind == VoucherKind.Payment;
            yield return new AccountEntryDto(
                v.Date, v.At, payment ? AccountEntryKind.Payment : AccountEntryKind.Refund, v.SettledCurrency!.Value, payment ? -v.SettledAmount!.Value : v.SettledAmount!.Value, 0,
                v.Id, v.Number, v.Reason);
        }
    }

    private SupplierDto ToDto(SupplierRow s) => new(
        s.Id, s.Name, s.Phone, s.Note, s.IsActive, s.Opening, CurrencyAmounts.Sum(EntriesOf(s).Select(e => (e.Currency, e.Amount))),
        purchases.Count(p => p.Supplier == s && ToSummary(p).Remaining > 0));

    private PurchaseSummaryDto ToSummary(PurchaseRow p) => new(
        p.Id, p.Kind, p.Number, p.Supplier.Id, p.Supplier.Name, p.SupplierBillNo, p.Date, p.Currency, p.WarehouseId, p.SectionId, p.Lines.Count, p.Total,
        vouchers.Where(v => v.BillId == p.Id && v.Cancelled is null).Sum(v => v.Kind == VoucherKind.Payment ? v.SettledAmount ?? 0 : -(v.SettledAmount ?? 0)),
        purchases.Where(r => r.ReturnOfId == p.Id && r.Cancelled is null).Sum(r => r.Total), p.Cancelled);

    private PurchaseBillDto ToDto(PurchaseRow p) => new(
        ToSummary(p), p.Lines, p.Lines.Sum(l => l.LineTotal), p.Discount, p.Note, p.CreatedBy, p.CreatedAt, vouchers.Where(v => v.BillId == p.Id).OrderBy(v => v.Id).ToList(),
        p.ReturnOfId, RateOn(p.Date));

    private PurchaseRow AddPurchase(
        PurchaseKind kind, int supplierId, Currency currency, int warehouseId, IReadOnlyList<PurchaseLineRequest> lines, DateOnly? date, int? sectionId, string? supplierBillNo,
        decimal discount, string? note, int? returnOfId, DateTime at, StaffDto by)
    {
        if (lines.Count == 0)
        {
            throw Bad("empty_bill", "The bill has no items.");
        }

        var day = date ?? LocalDay(at);
        CheckMonthOpen(day);
        _ = Warehouse(warehouseId);
        var bill = new PurchaseRow
        {
            Id = NextId(), Kind = kind, Number = purchases.Count(p => p.Kind == kind) + 1, Supplier = Supplier(supplierId), SupplierBillNo = Clean(supplierBillNo), Date = day,
            Currency = currency, WarehouseId = warehouseId, SectionId = sectionId, Discount = CurrencyRules.Round(discount, currency), Note = Clean(note), ReturnOfId = returnOfId,
            CreatedAt = at, CreatedBy = by.FullName,
        };
        var of = purchases.FirstOrDefault(p => p.Id == returnOfId);
        foreach (var l in lines)
        {
            var product = Product(l.ProductId);
            var quantity = Quantity(l.Quantity);
            bool Same(PurchaseLineDto x) => x.ProductId == l.ProductId && x.UnitCost == l.UnitCost;
            var bought = of?.Lines.Where(Same).ToList() ?? [];
            var earlier = of is null ? [] : ReturnsOf(of).SelectMany(r => r.Lines).Concat(bill.Lines).Where(Same).ToList();
            bill.Lines.Add(new PurchaseLineDto(
                product.Id, product.NameEn, product.NameAr, product.Unit, quantity, l.UnitCost,
                PurchaseMath.ReturnLine(
                    bought.Sum(x => x.Quantity), bought.Sum(x => x.LineTotal), earlier.Sum(x => x.Quantity), earlier.Sum(x => x.LineTotal), quantity, l.UnitCost, currency)));
        }

        if (of is not null)
        {
            // The goods go back for what they cost after the bill's discount; at another typed cost, for that one.
            var subtotal = of.Lines.Sum(l => l.LineTotal);
            var before = ReturnsOf(of).ToList();
            var costs = of.Lines.Select(l => (l.ProductId, l.UnitCost)).ToHashSet();
            var atItsCost = before.Append(bill).SelectMany(r => r.Lines).Where(l => costs.Contains((l.ProductId, l.UnitCost))).Sum(l => l.LineTotal);
            var share = PurchaseMath.DiscountOf(atItsCost, subtotal, of.Discount, currency);
            bill.Discount = Math.Clamp(share - before.Sum(r => r.Discount), 0, bill.Lines.Sum(l => l.LineTotal));
        }

        if (bill.Discount < 0 || bill.Total < 0)
        {
            throw Bad("invalid_amount", "The discount cannot be negative or more than the bill.");
        }

        purchases.Add(bill);
        foreach (var line in bill.Lines)
        {
            AddMovement(
                Product(line.ProductId), kind == PurchaseKind.Bill ? line.Quantity : -line.Quantity,
                kind == PurchaseKind.Bill ? StockMovementType.Purchase : StockMovementType.PurchaseReturn, null, bill.Supplier.Name, at, by, warehouseId);
        }

        return bill;
    }

    private static decimal Quantity(decimal quantity)
    {
        try
        {
            return QuantityRules.CheckPositive(quantity);
        }
        catch (DomainException ex)
        {
            throw Bad(ex.Code, ex.Message);
        }
    }

    private decimal PurchasesIn(DateOnly from, DateOnly to, Func<PurchaseRow, bool>? which = null) =>
        purchases.Where(p => p.Cancelled is null && p.Date >= from && p.Date <= to && (which is null || which(p)))
            .Sum(p => In(settings.InputCurrency, p.Kind == PurchaseKind.Return ? -p.Total : p.Total, p.Currency, p.CreatedAt));

    private decimal RawMaterials(DateOnly from, DateOnly to) =>
        expenses.Where(x => x.Date >= from && x.Date <= to && ExpenseCategory(x.CategoryId).Code == ExpenseCategoryCodes.RawMaterials)
            .Sum(ExpenseValue);

    /// <summary>What the counts of the boxes found more (+) or less (−), on the day of the count.</summary>
    private decimal CashDifferencesIn(DateOnly from, DateOnly to, Func<BoxRow, bool>? which = null)
    {
        var money = Converter(settings.InputCurrency);
        return cash.Where(m => m.Type == CashMovementType.CountDifference && m.Day >= from && m.Day <= to && (which is null || which(Box(m.CashBoxId))))
            .Sum(m => money.Amount(m.Currency, m.Amount, m.ExchangeRate, m.At));
    }

    /// <summary>What the management took for itself (the old "other payments" too): shown under the profit, never in it.</summary>
    private decimal WithdrawalsIn(DateOnly from, DateOnly to)
    {
        var money = Converter(settings.InputCurrency);
        return vouchers.Where(v => VoucherRules.IsWithdrawal(v.Purpose) && v.Cancelled is null && v.Date >= from && v.Date <= to)
            .Sum(v => money.Amount(v.Currency, v.Amount, v.ExchangeRate, v.At));
    }

    /// <summary>An expense in the reports' currency, at the rate of its own day.</summary>
    private decimal ExpenseValue(ExpenseDto x) => Converter(settings.InputCurrency).Amount(x.Currency, x.Amount, x.ExchangeRate, x.CreatedAt);

    private DebtorDto DebtorOf(int? staffId, int? personId)
    {
        var own = debts.Where(d => d.StaffId == staffId && d.PersonId == personId).Select(d => d.Entry).ToList();
        var (name, phone) = staffId is { } s ? (Staff(s).FullName, Staff(s).Phone) : personId is { } p ? (Person(p).Name, Person(p).Phone) : throw Bad("debtor_required", "Choose a person.");
        return new DebtorDto(staffId, personId, name, phone, CurrencyAmounts.Sum(own.Select(e => (e.Currency, e.Amount))), own.Count == 0 ? null : own.Max(e => e.At));
    }

    /// <summary>The staff member or person a sale is put on account of (a new person by name and phone).</summary>
    private (int? StaffId, int? PersonId, string Name) DebtorFor(OnAccountRequest request)
    {
        if (request.StaffId is { } staffId)
        {
            return (staffId, null, Staff(staffId).FullName);
        }

        if (request.PersonId is { } personId)
        {
            return (null, personId, Person(personId).Name);
        }

        if (Clean(request.PersonName) is not { } name)
        {
            throw Bad("debtor_required", "Choose who pays later.");
        }

        var person = people.FirstOrDefault(p => p.Name == name && p.Phone == Clean(request.PersonPhone));
        if (person is null)
        {
            person = new PersonDto(NextId(), name, Clean(request.PersonPhone), null, true);
            people.Add(person);
        }

        return (null, person.Id, person.Name);
    }

    /// <summary>
    /// What a draft payroll takes of the staff member's debt: the manager's amount, else all of it up to the net. A net below 0
    /// is carried over: he gets 0 and owes it.
    /// </summary>
    private PayrollLineDto WithDebt(PayrollLineDto line, int year, int month, Currency currency)
    {
        var debt = DebtorBalance(line.StaffId);
        var worth = In(currency, debt.Usd, Currency.Usd, DateTime.UtcNow) + In(currency, debt.Syp, Currency.Syp, DateTime.UtcNow);
        var most = Math.Max(0, Math.Min(line.Net, worth)); // never more than the net, so nobody's pay goes below zero
        var taken = payrollDebts.TryGetValue((year, month, line.StaffId), out var typed) ? Math.Min(typed, most) : most;
        return line with
        {
            Debt = debt.IsZero ? null : debt, DebtDeduction = CurrencyRules.Round(taken, currency), SectionId = Staff(line.StaffId).SectionId,
            CarriedOver = Math.Max(0, -line.Net),
        };
    }

    private CurrencyAmounts DebtorBalance(int staffId) => CurrencyAmounts.Sum(debts.Where(d => d.StaffId == staffId).Select(d => (d.Entry.Currency, d.Entry.Amount)));

    /// <summary>
    /// Paying the payroll settles that part of each debt: the pay currency's balance first, then the other one. What is carried
    /// over is a new debt of the next payroll.
    /// </summary>
    private void SettleDebts(PayrollDto payroll, DateOnly day, DateTime at)
    {
        foreach (var line in payroll.Lines.Where(l => l.CarriedOver > 0))
        {
            debts.Add(new DebtRow(line.StaffId, null, new AccountEntryDto(
                day, at, AccountEntryKind.PayrollCarriedOver, payroll.Currency, line.CarriedOver, 0, payroll.ExpenseId, null, FormattableString.Invariant($"{payroll.Month:D2}/{payroll.Year}"))));
        }

        foreach (var line in payroll.Lines.Where(l => l.DebtDeduction > 0))
        {
            var left = line.DebtDeduction;
            var balance = DebtorBalance(line.StaffId);
            foreach (var currency in new[] { payroll.Currency, payroll.Currency == Currency.Usd ? Currency.Syp : Currency.Usd })
            {
                var owed = balance.In(currency);
                if (left <= 0 || owed <= 0)
                {
                    continue;
                }

                var worth = In(payroll.Currency, owed, currency, at);
                var part = Math.Min(left, worth);
                var amount = part == worth ? owed : Settled(part, payroll.Currency, currency, NewestRate()?.SypPerUsd);
                debts.Add(new DebtRow(line.StaffId, null, new AccountEntryDto(
                    day, at, AccountEntryKind.PayrollDeduction, currency, -amount, 0, payroll.ExpenseId, null, FormattableString.Invariant($"{payroll.Month:D2}/{payroll.Year}"))));
                left -= part;
            }
        }
    }

    private WarehouseDto SaveWarehouse(WarehouseDto? old, SaveWarehouseRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNames(request.NameEn, request.NameAr);
        if (request.IsMain)
        {
            for (var i = 0; i < warehouses.Count; i++)
            {
                warehouses[i] = warehouses[i] with { IsMain = false };
            }
        }

        var warehouse = new WarehouseDto(
            old?.Id ?? NextId(), old?.Code, request.NameEn.Trim(), request.NameAr.Trim(), request.IsMain || old?.IsMain == true, request.SortOrder, request.IsActive);
        var index = warehouses.FindIndex(w => w.Id == warehouse.Id);
        if (index < 0)
        {
            warehouses.Add(warehouse);
        }
        else
        {
            warehouses[index] = warehouse;
        }

        return warehouse;
    }

    private decimal StockIn(int productId, int warehouseId) =>
        QuantityRules.Trim(movements.Where(m => m.ProductId == productId && m.WarehouseId == warehouseId).Sum(m => m.Quantity));

    private IReadOnlyList<AccountingWarningDto> StockWarnings(int warehouseId, IEnumerable<int> productIds) =>
        productIds.Distinct().Select(Product)
            .Select(p => (Product: p, Stock: StockIn(p.Id, warehouseId)))
            .Where(x => x.Stock < 0)
            .Select(x => new AccountingWarningDto(AccountingWarningKind.StockBelowZero, x.Product.NameEn, x.Product.NameAr, x.Stock, Id: x.Product.Id))
            .ToList();

    private void PublishStock(IEnumerable<int> productIds) =>
        Live.PublishStockChanged(new StockChangedEvent(productIds.Distinct().Select(id => ToLevel(Product(id))).ToList()));

    private StockDocumentDto AddStockDocument(
        StockDocumentKind kind, int fromId, int? toId, IReadOnlyList<StockLineRequest> lines, DateOnly? date, string? note, int? givenById, int? receivedById, DateTime at, StaffDto by)
    {
        if (lines.Count == 0)
        {
            throw Bad("empty_document", "Add at least one item.");
        }

        var day = date ?? LocalDay(at);
        CheckMonthOpen(day);
        var from = Warehouse(fromId);
        var to = toId is { } target ? Warehouse(target) : null;
        var document = new StockDocumentDto(
            NextId(), kind, stockDocuments.Count(d => d.Kind == kind) + 1, day, at, from.Id, from.NameEn, from.NameAr, to?.Id, to?.NameEn, to?.NameAr,
            lines.Select(l =>
            {
                var product = Product(l.ProductId);
                var line = new StockLineDto(product.Id, product.NameEn, product.NameAr, product.Unit, Quantity(l.Quantity));
                return to is null ? line : WithCost(line, from.Id, to.Id, day);
            }).ToList(),
            by.FullName, givenById, givenById is { } giver ? StaffName(giver) : null, receivedById, receivedById is { } receiver ? StaffName(receiver) : null, Clean(note));
        stockDocuments.Add(document);
        MoveGoods(document, back: false, at, by);
        return document;
    }

    private void MoveGoods(StockDocumentDto document, bool back, DateTime at, StaffDto by)
    {
        var sign = back ? -1 : 1;
        var (outType, inType) = document.Kind switch
        {
            StockDocumentKind.Transfer => (StockMovementType.TransferOut, StockMovementType.TransferIn),
            StockDocumentKind.Waste => (StockMovementType.Waste, StockMovementType.Waste),
            _ => (StockMovementType.Issue, StockMovementType.Issue),
        };
        foreach (var line in document.Lines)
        {
            AddMovement(Product(line.ProductId), -sign * line.Quantity, outType, null, document.Note, at, by, document.FromWarehouseId);
            if (document.ToWarehouseId is { } to)
            {
                AddMovement(Product(line.ProductId), sign * line.Quantity, inType, null, document.Note, at, by, to);
            }
        }
    }

    private (PurchaseRow Bill, PurchaseLineDto Line)? LastPurchase(int productId) =>
        purchases.Where(p => p.Kind == PurchaseKind.Bill && p.Cancelled is null)
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
            .SelectMany(p => p.Lines.Where(l => l.ProductId == productId).Select(l => ((PurchaseRow, PurchaseLineDto)?)(p, l)))
            .FirstOrDefault();

    /// <summary>The last purchase cost (after the bill's discount), else the typed estimate.</summary>
    private decimal? UnitCostOf(int productId) =>
        LastPurchase(productId) is { } last
            ? Converter(settings.InputCurrency).UnitAmount(last.Bill.Currency, NetUnitCost(last.Bill, last.Line), null, null, last.Bill.CreatedAt)
            : productCosts.TryGetValue(productId, out var cost) ? cost : null;

    /// <summary>What an item's whole stock cost: multiplied first, converted and rounded once at the end.</summary>
    private decimal? ValueOfStock(int productId) =>
        LastPurchase(productId) is { } last
            ? CurrencyRules.Round(In(settings.InputCurrency, StockOf(productId) * NetUnitCost(last.Bill, last.Line), last.Bill.Currency, last.Bill.CreatedAt), settings.InputCurrency)
            : productCosts.TryGetValue(productId, out var cost) ? CurrencyRules.Round(StockOf(productId) * cost, settings.InputCurrency) : null;

    private static decimal NetUnitCost(PurchaseRow bill, PurchaseLineDto line)
    {
        var subtotal = bill.Lines.Sum(l => l.LineTotal);
        return subtotal == 0 ? line.UnitCost : Math.Round(line.UnitCost * (subtotal - bill.Discount) / subtotal, 4, MidpointRounding.AwayFromZero);
    }

    private decimal StockValue() => products.Where(p => p.TracksStock).Sum(p => ValueOfStock(p.Id) ?? 0);

    private ProductCostDto ToCost(ProductRow p)
    {
        var last = LastPurchase(p.Id);
        return new ProductCostDto(
            p.Id, p.NameEn, p.NameAr, p.Unit, p.Price, p.PriceCurrency, productCosts.TryGetValue(p.Id, out var cost) ? cost : null, last is { } bought ? NetUnitCost(bought.Bill, bought.Line) : null, last?.Bill.Currency,
            last?.Bill.Date);
    }

    /// <summary>A refund's value in the reports' currency.</summary>
    private decimal RefundValue(RefundDto refund) => In(settings.InputCurrency, refund.Amount, refund.Currency, refund.At);

    private decimal RefundsIn(DateOnly from, DateOnly to, Func<RefundDto, bool> which) =>
        refunds.Where(r => r.Date >= from && r.Date <= to && which(r)).Sum(RefundValue);

    private bool IsRefundOf(RefundDto refund, SubscriptionKind kind) => subscriptions.FirstOrDefault(s => s.Id == refund.SubscriptionId)?.Kind == kind;

    private RefundDto AddSaleRefund(long saleId, RefundSaleRequest request, DateTime at, StaffDto by)
    {
        var sale = sales.FirstOrDefault(s => s.Id == saleId) ?? throw NotFound("sale_not_found", "No such sale.");
        var reason = Clean(request.Reason) ?? throw Bad("reason_required", "Write why it is refunded.");
        CheckMonthOpen(LocalDay(at));
        var sold = sale.Lines.ToDictionary(l => l.LineId);
        var ordered = sale.Lines.Select(l => (l.LineId, l.ProductId, l.Quantity)).ToList();
        var open = SaleLineRefunds.Left(ordered, refunds.Where(r => r.SaleId == saleId).SelectMany(r => r.Lines!).Select(l => (l.LineId, l.ProductId, l.Quantity)));
        var wanted = SaleLineRefunds.Wanted(
                         ordered, open,
                         request.Lines ?? sale.Lines.Where(l => open[l.LineId] > 0).Select(l => new RefundSaleLineRequest(l.ProductId, open[l.LineId], request.Waste, l.LineId)).ToList())
                     ?? throw Bad("invalid_refund", "Refund at least one item, and no more than was sold and not refunded yet.");

        // The last pieces take what is left of the amount paid, so a full refund gives back exactly what was paid.
        var share = sale.Total == 0 ? 0 : sale.PaidAmount / sale.Total;
        var lines = wanted.Select(l =>
        {
            var line = sold[l.LineId];
            return new RefundLineDto(line.ProductId, line.NameEn, line.NameAr, l.Quantity, CurrencyRules.Round(line.UnitPrice * l.Quantity * share, sale.Currency), l.Waste, l.LineId);
        }).ToList();
        var all = open.All(l => l.Value == wanted.Where(w => w.LineId == l.Key).Sum(w => w.Quantity));
        var amount = all ? sale.PaidAmount - refunds.Where(r => r.SaleId == saleId).Sum(r => r.Amount) : lines.Sum(l => l.Amount);
        var boxId = sale.IsOnAccount ? (int?)null : request.CashBoxId ?? sale.CashBoxId ?? BoxCalled(AccountingCodes.Cafeteria).Id;
        var refund = new RefundDto(
            NextId(), refunds.Count + 1, RefundKind.Sale, LocalDay(at), at, sale.Currency, amount, sale.ExchangeRate, reason, by.FullName, boxId, sale.IsOnAccount, sale.Id,
            sale.Number, lines);
        refunds.Add(refund);
        foreach (var line in lines)
        {
            var product = Product(line.ProductId);
            var goods = line.Quantity * sold[line.LineId!.Value].PackQuantity;
            if (!product.TracksStock || goods == 0)
            {
                continue;
            }

            AddMovement(product, goods, StockMovementType.SaleReturn, sale.Id, reason, at, by, sale.WarehouseId);
            if (line.Waste)
            {
                AddMovement(product, -goods, StockMovementType.Waste, sale.Id, reason, at, by, sale.WarehouseId);
            }
        }

        if (boxId is { } box)
        {
            Link(
                Move(box, refund.Date, at, CashMovementType.Refund, sale.Currency, -amount, reason, by),
                m => m with { RefundId = refund.Id, SaleId = sale.Id, Number = refund.Number });
        }
        else
        {
            debts.Add(new DebtRow(sale.DebtorStaffId, sale.DebtorPersonId, new AccountEntryDto(
                refund.Date, at, AccountEntryKind.Refund, sale.Currency, -amount, 0, refund.Id, refund.Number, reason)));
        }

        return refund;
    }

    private RefundDto AddSubscriptionRefund(int subscriptionId, RefundSubscriptionRequest request, DateTime at, StaffDto by)
    {
        var index = subscriptions.FindIndex(s => s.Id == subscriptionId);
        if (index < 0)
        {
            throw NotFound("subscription_not_found", "No such subscription.");
        }

        var reason = Clean(request.Reason) ?? throw Bad("reason_required", "Write why it is refunded.");
        var amount = PositiveAmount(request.Amount, request.Currency);
        var day = LocalDay(at);
        CheckMonthOpen(day);
        var subscription = subscriptions[index];
        var refund = new RefundDto(
            NextId(), refunds.Count + 1, RefundKind.Subscription, day, at, request.Currency, amount, RateOn(day), reason, by.FullName, Box(request.CashBoxId).Id,
            SubscriptionId: subscriptionId, MemberId: subscription.MemberId, MemberName: Member(subscription.MemberId).FullName, EndedOn: request.EndNow ? day : null);
        refunds.Add(refund);
        if (request.EndNow && subscription.EndDate > day)
        {
            subscriptions[index] = subscription with { EndDate = day < subscription.StartDate ? subscription.StartDate : day };
        }

        Link(
            Move(request.CashBoxId, day, at, CashMovementType.Refund, request.Currency, -amount, reason, by),
            m => m with { RefundId = refund.Id, SubscriptionId = subscriptionId, Number = refund.Number });
        return refund;
    }

    private sealed class SupplierRow
    {
        public int Id { get; init; }

        public string Name { get; set; } = "";

        public string? Phone { get; set; }

        public string? Note { get; set; }

        public bool IsActive { get; set; } = true;

        public CurrencyAmounts Opening { get; set; } = CurrencyAmounts.Zero;

        public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    }

    private sealed class PurchaseRow
    {
        public int Id { get; init; }

        public PurchaseKind Kind { get; init; }

        public long Number { get; init; }

        public SupplierRow Supplier { get; init; } = null!;

        public string? SupplierBillNo { get; init; }

        public DateOnly Date { get; init; }

        public Currency Currency { get; init; }

        public int WarehouseId { get; init; }

        public int? SectionId { get; init; }

        public decimal Discount { get; set; }

        public string? Note { get; init; }

        public int? ReturnOfId { get; init; }

        public DateTime CreatedAt { get; init; }

        public string CreatedBy { get; init; } = "";

        public CancelledDto? Cancelled { get; set; }

        public List<PurchaseLineDto> Lines { get; } = [];

        public decimal Total => Lines.Sum(l => l.LineTotal) - Discount;
    }
}
