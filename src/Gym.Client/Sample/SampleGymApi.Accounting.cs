using System.Net;
using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client.Sample;

/// <summary>
/// Accounting (A1) on the sample, with the server's rules: sections, cash boxes and their movements, transfers, vouchers,
/// shifts per box and handovers. The data is in <c>SampleGymApi.AccountingSeed.cs</c>.
/// </summary>
public sealed partial class SampleGymApi
{
    private readonly List<SectionDto> sections = [];
    private readonly List<BoxRow> boxes = [];
    private readonly List<CashMovementDto> cash = [];
    private readonly List<CashTransferDto> cashTransfers = [];
    private readonly List<VoucherDto> vouchers = [];
    private readonly Dictionary<Guid, object> firstResults = [];

    /// <summary>The same request id again returns the first result (nothing is recorded twice).</summary>
    private T Once<T>(Guid? requestId, Func<T> make)
        where T : notnull
    {
        if (requestId is not { } id)
        {
            return make();
        }

        if (firstResults.GetValueOrDefault(id) is T first)
        {
            return first;
        }

        var result = make();
        firstResults[id] = result;
        return result;
    }

    // Sections and boxes

    public Task<IReadOnlyList<SectionDto>> GetSectionsAsync(bool includeInactive = false, CancellationToken ct = default) =>
        ListOf(sections.Where(s => includeInactive || s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Id));

    public Task<SectionDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNames(request.NameEn, request.NameAr);
        var section = new SectionDto(NextId(), null, request.NameEn.Trim(), request.NameAr.Trim(), request.WarehouseId, request.SortOrder, request.IsActive);
        sections.Add(section);
        return Task.FromResult(section);
    }

    public Task<SectionDto> UpdateSectionAsync(int id, SaveSectionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNames(request.NameEn, request.NameAr);
        var old = Section(id);
        var section = old with
        {
            NameEn = request.NameEn.Trim(), NameAr = request.NameAr.Trim(), WarehouseId = request.WarehouseId, SortOrder = request.SortOrder, IsActive = request.IsActive,
        };
        sections[sections.IndexOf(old)] = section;
        return Task.FromResult(section);
    }

    public Task<WorkplaceDto> GetWorkplaceAsync(int? sectionId = null, CancellationToken ct = default)
    {
        var section = sectionId is { } id ? Section(id) : SectionOf(current?.Role == StaffRole.Reception ? AccountingCodes.Reception : AccountingCodes.Cafeteria);
        var box = ToDto(BoxOf(section.Id));
        return Task.FromResult(new WorkplaceDto(
            section, box, warehouses.FirstOrDefault(w => w.Id == section.WarehouseId),
            IsFirstCount: box.LastCount is null && !cash.Any(m => m.CashBoxId == box.Id && m.Type == CashMovementType.OpeningBalance)));
    }

    public async Task<IReadOnlyList<StaffNameDto>> GetColleaguesAsync(CancellationToken ct = default) =>
        (await GetStaffAsync(null, includeInactive: false, ct).ConfigureAwait(false)).Select(s => new StaffNameDto(s.Id, s.FullName)).OrderBy(s => s.FullName, StringComparer.Ordinal).ToList();

    public Task<IReadOnlyList<CashBoxDto>> GetCashBoxesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        ListOf(boxes.Where(b => includeInactive || b.IsActive).OrderBy(b => b.Id).Select(ToDto)
            .Select(b => IsOwnBox(b.Id) ? b : b with { Balance = CurrencyAmounts.Zero, LastCount = null, BalanceHidden = true }));

    /// <summary>True for every box when the login keeps accounts; else his section's, the one he holds and his open shift's (as on the server).</summary>
    private bool IsOwnBox(int id) =>
        PermissionRules.KeepsAccounts(AccessFor(Me))
        || boxes.Any(b => b.Id == id && ((b.SectionId is { } section && section == Me.SectionId) || b.HolderId == Me.Id))
        || shifts.Any(s => s.CashBoxId == id && s.CashierId == Me.Id && s.ClosedAt is null);

    private void CheckMayPay(int boxId)
    {
        if (!IsOwnBox(boxId))
        {
            throw new GymApiException(HttpStatusCode.Forbidden, "not_own_box", "A payment leaves only your own box: the one of your open shift.");
        }
    }

    public Task<CashBoxDto> CreateCashBoxAsync(SaveCashBoxRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNames(request.NameEn, request.NameAr);
        var box = new BoxRow { Id = NextId() };
        Fill(box, request);
        boxes.Add(box);
        return Task.FromResult(ToDto(box));
    }

    public Task<CashBoxDto> UpdateCashBoxAsync(int id, SaveCashBoxRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNames(request.NameEn, request.NameAr);
        var box = Box(id);
        Fill(box, request);
        return Task.FromResult(ToDto(box));
    }

    public Task<CashBoxDto> SetOpeningBalanceAsync(int id, SetOpeningBalanceRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var box = Box(id);
        var day = request.Date ?? Today;
        CheckMonthOpen(day);
        foreach (var old in cash.Where(m => m.CashBoxId == id && m.Type == CashMovementType.OpeningBalance && m.ReversesId is null && !IsReversed(m)).ToList())
        {
            Reverse(old, "New opening balance", Me, old.Day);
        }

        foreach (var currency in new[] { Currency.Usd, Currency.Syp })
        {
            if (request.Amount.In(currency) != 0)
            {
                Move(id, day, DateTime.UtcNow, CashMovementType.OpeningBalance, currency, request.Amount.In(currency), request.Note, Me);
            }
        }

        return Task.FromResult(ToDto(box));
    }

    public Task<CashBoxStatementDto> GetCashBoxStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var box = Box(id);
        var rows = cash.Where(m => m.CashBoxId == id).OrderBy(m => m.Day).ThenBy(m => m.At).ThenBy(m => m.Id).ToList();
        var opening = CurrencyAmounts.Sum(rows.Where(m => m.Day < from).Select(m => (m.Currency, m.Amount)));
        var period = rows.Where(m => m.Day >= from && m.Day <= to).ToList();
        var into = CurrencyAmounts.Sum(period.Where(m => m.Amount > 0).Select(m => (m.Currency, m.Amount)));
        var outOf = CurrencyAmounts.Sum(period.Where(m => m.Amount < 0).Select(m => (m.Currency, -m.Amount)));
        return Task.FromResult(new CashBoxStatementDto(
            ToDto(box), from, to, opening, into, outOf, opening.Plus(into).Minus(outOf), period.Select(WithDetail).ToList(), CashLogRules.Kinds(period)));
    }

    // Transfers

    public Task<IReadOnlyList<CashTransferDto>> GetCashTransfersAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        ListOf(cashTransfers
            .Where(t => t.Date >= from && t.Date <= to && (cashBoxId is null || t.FromBoxId == cashBoxId || t.ToBoxId == cashBoxId))
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id));

    public Task<AccountingResult<CashTransferDto>> CreateCashTransferAsync(CreateCashTransferRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () =>
        {
            var transfer = Transfer(request, DateTime.UtcNow, Me);
            return new AccountingResult<CashTransferDto>(transfer, BoxWarnings(request.FromBoxId, request.Currency));
        }));
    }

    public Task<CashTransferDto> CancelCashTransferAsync(int id, CancelRequest request, CancellationToken ct = default)
    {
        var index = cashTransfers.FindIndex(t => t.Id == id);
        if (index < 0)
        {
            throw NotFound("cash_transfer_not_found", "No such transfer.");
        }

        CheckMonthOpen(cashTransfers[index].Date);
        var cancelled = Cancelled(request, cashTransfers[index].Cancelled);
        ReverseAll(m => m.TransferId == id, cancelled.Reason);
        cashTransfers[index] = cashTransfers[index] with { Cancelled = cancelled };
        return Task.FromResult(cashTransfers[index]);
    }

    // Vouchers

    public Task<IReadOnlyList<VoucherDto>> GetVouchersAsync(
        DateOnly from, DateOnly to, VoucherKind? kind = null, VoucherPurpose? purpose = null, int? cashBoxId = null, CancellationToken ct = default) =>
        ListOf(vouchers
            .Where(v => PermissionRules.KeepsAccounts(AccessFor(Me)) || v.CreatedBy == Me.FullName)
            .Where(v => v.Date >= from && v.Date <= to && (kind is null || v.Kind == kind)
                        && (purpose is null || v.Purpose == purpose || (purpose == VoucherPurpose.ManagementWithdrawal && VoucherRules.IsWithdrawal(v.Purpose)))
                        && (cashBoxId is null || v.CashBoxId == cashBoxId))
            .OrderByDescending(v => v.Date).ThenByDescending(v => v.Id));

    public Task<VoucherDto> GetVoucherAsync(int id, CancellationToken ct = default) => Task.FromResult(Voucher(id));

    public Task<AccountingResult<VoucherDto>> CreateVoucherAsync(CreateVoucherRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Once(request.RequestId, () => CreateVoucher(request)));
    }

    private AccountingResult<VoucherDto> CreateVoucher(CreateVoucherRequest request)
    {
        if (VoucherRules.KindOf(request.Purpose) == VoucherKind.Payment)
        {
            CheckMayPay(request.CashBoxId);
        }

        var voucher = AddVoucher(request, DateTime.UtcNow, Me);
        var warnings = voucher.Kind == VoucherKind.Payment ? BoxWarnings(voucher.CashBoxId, voucher.Currency) : [];
        if (voucher.BillId is { } billId && Purchase(billId) is { } bill && ToSummary(bill).Remaining < 0)
        {
            warnings = [.. warnings, new(AccountingWarningKind.Overpaid, bill.Supplier.Name, bill.Supplier.Name, -ToSummary(bill).Remaining, bill.Currency, bill.Id)];
        }

        return new AccountingResult<VoucherDto>(voucher, warnings);
    }

    public Task<VoucherDto> CancelVoucherAsync(int id, CancelRequest request, CancellationToken ct = default)
    {
        var voucher = Voucher(id);
        CheckMonthOpen(voucher.Date);
        var cancelled = Cancelled(request, voucher.Cancelled);
        ReverseAll(m => m.VoucherId == id, cancelled.Reason);
        debts.RemoveAll(d => d.VoucherId == id);
        if (voucher.ExpenseId is { } expenseId)
        {
            expenses.RemoveAll(x => x.Id == expenseId);
        }

        var result = voucher with { Cancelled = cancelled };
        vouchers[vouchers.IndexOf(voucher)] = result;
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<HandoverDto>> GetHandoversAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        ListOf(shifts
            .Where(s => s.HandedToId is not null && s.ClosedAt is { } at && InRange(at, from, to) && (cashBoxId is null || s.CashBoxId == cashBoxId))
            .OrderByDescending(s => s.ClosedAt)
            .Select(s =>
            {
                var box = Box(s.CashBoxId!.Value);
                var summary = Summary(s).Cash!;
                return new HandoverDto(
                    s.Id, s.ClosedAt!.Value, s.Station, box.Id, box.NameEn, box.NameAr, s.CashierId, s.CashierName, s.HandedToId!.Value, s.HandedTo!,
                    summary.Expected, summary.Counted, summary.Difference, s.StockCountId, s.Note);
            }));

    // The rules

    private SectionDto Section(int id) => sections.FirstOrDefault(s => s.Id == id) ?? throw NotFound("section_not_found", "No such section.");

    private SectionDto SectionOf(string code) => sections.First(s => s.Code == code);

    private BoxRow Box(int id) => boxes.FirstOrDefault(b => b.Id == id) ?? throw NotFound("cash_box_not_found", "No such cash box.");

    private BoxRow BoxCalled(string code) => boxes.First(b => b.Code == code);

    /// <summary>The cash box of a section (its first active one), else the main box.</summary>
    private BoxRow BoxOf(int sectionId) =>
        boxes.FirstOrDefault(b => b.SectionId == sectionId && b.IsActive && b.Kind == CashBoxKind.Cash) ?? BoxCalled(AccountingCodes.Main);

    /// <summary>Cash goes to the PC's box, anything else to the bank box of the method.</summary>
    private int BoxForPayment(int? methodId, int cashBoxId)
    {
        var method = paymentMethods.FirstOrDefault(m => m.Id == methodId);
        return method is null || method.IsCash ? cashBoxId : method.CashBoxId ?? BoxCalled(AccountingCodes.Bank).Id;
    }

    private static void Fill(BoxRow box, SaveCashBoxRequest request)
    {
        box.NameEn = request.NameEn.Trim();
        box.NameAr = request.NameAr.Trim();
        box.Kind = request.Kind;
        box.SectionId = request.SectionId;
        box.HolderId = request.HolderId;
        box.IsActive = request.IsActive;
    }

    private CurrencyAmounts BalanceOf(int boxId) => CurrencyAmounts.Sum(cash.Where(m => m.CashBoxId == boxId).Select(m => (m.Currency, m.Amount)));

    private CashBoxDto ToDto(BoxRow box)
    {
        var open = shifts.LastOrDefault(s => s.CashBoxId == box.Id && s.ClosedAt is null);
        var last = shifts.Where(s => s.CashBoxId == box.Id && s.ClosedAt is not null && s.Counted is not null)
            .Select(s => new CashBoxCountDto(s.ClosedAt!.Value, s.CashierName, s.Counted!))
            .Concat(cashCollections.Where(c => c.Cancelled is null)
                .SelectMany(c => c.Lines.Where(l => l.CashBoxId == box.Id).Select(l => new CashBoxCountDto(c.At, c.TakenBy, l.Remaining))))
            .MaxBy(c => c.At);
        return new CashBoxDto(
            box.Id, box.Code, box.NameEn, box.NameAr, box.Kind, box.SectionId, box.HolderId, box.HolderId is { } holder ? StaffName(holder) : null, box.IsActive,
            BalanceOf(box.Id), open?.Id, open?.CashierName, last);
    }

    /// <summary>Records one movement; in a box with an open shift it belongs to that shift (the person's own first).</summary>
    private CashMovementDto Move(int boxId, DateOnly day, DateTime at, CashMovementType type, Currency currency, decimal amount, string? note, StaffDto by, int? shiftId = null)
    {
        shiftId ??= shifts
            .Where(s => s.CashBoxId == boxId && s.OpenedAt <= at && (s.ClosedAt is null || s.ClosedAt >= at))
            .OrderByDescending(s => s.CashierId == by.Id).ThenByDescending(s => s.OpenedAt).FirstOrDefault()?.Id;
        var movement = new CashMovementDto(NextId(), boxId, day, at, type, currency, amount, RateOn(day), by.FullName, note, ShiftId: shiftId, StaffId: by.Id);
        cash.Add(movement);
        return movement;
    }

    /// <summary>Links the last movement to its source.</summary>
    private void Link(CashMovementDto movement, Func<CashMovementDto, CashMovementDto> link) => cash[cash.IndexOf(movement)] = link(movement);

    private bool IsReversed(CashMovementDto movement) => cash.Any(m => m.ReversesId == movement.Id);

    private void Reverse(CashMovementDto movement, string reason, StaffDto by, DateOnly? day = null)
    {
        var reversal = Move(movement.CashBoxId, day ?? Today, DateTime.UtcNow, movement.Type, movement.Currency, -movement.Amount, reason, by);
        Link(reversal, m => m with
        {
            ReversesId = movement.Id, Number = movement.Number, SaleId = movement.SaleId, SubscriptionId = movement.SubscriptionId, VoucherId = movement.VoucherId,
            TransferId = movement.TransferId, ExpenseId = movement.ExpenseId, PayrollRunId = movement.PayrollRunId, RefundId = movement.RefundId, CollectionId = movement.CollectionId,
        });
    }

    /// <param name="onItsDay">A correction: the reversal counts on the movement's own day, so no old statement shows both.</param>
    private void ReverseAll(Func<CashMovementDto, bool> which, string reason, bool onItsDay = false)
    {
        foreach (var movement in cash.Where(m => m.ReversesId is null && which(m) && !IsReversed(m)).ToList())
        {
            Reverse(movement, reason, Me, onItsDay ? movement.Day : null);
        }
    }

    private CancelledDto Cancelled(CancelRequest request, CancelledDto? already)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (already is not null)
        {
            throw new GymApiException(HttpStatusCode.Conflict, "already_cancelled", "This was already cancelled.");
        }

        return string.IsNullOrWhiteSpace(request.Reason)
            ? throw Bad("reason_required", "Write why it is cancelled.")
            : new CancelledDto(DateTime.UtcNow, Me.FullName, request.Reason.Trim());
    }

    private IReadOnlyList<AccountingWarningDto> BoxWarnings(int boxId, Currency currency)
    {
        var box = Box(boxId);
        var balance = BalanceOf(boxId).In(currency);
        return balance < 0 ? [new(AccountingWarningKind.BoxBelowZero, box.NameEn, box.NameAr, balance, currency, box.Id)] : [];
    }

    private static decimal PositiveAmount(decimal amount, Currency currency)
    {
        var rounded = CurrencyRules.Round(amount, currency);
        return rounded > 0 ? rounded : throw Bad("invalid_amount", "The amount must be above 0.");
    }

    private CashTransferDto Transfer(CreateCashTransferRequest request, DateTime at, StaffDto by)
    {
        var (source, target) = (Box(request.FromBoxId), Box(request.ToBoxId));
        if (source.Id == target.Id)
        {
            throw Bad("same_cash_box", "Choose two different boxes.");
        }

        var amount = PositiveAmount(request.Amount, request.Currency);
        var day = request.Date ?? LocalDay(at);
        CheckMonthOpen(day);
        var transfer = new CashTransferDto(
            NextId(), cashTransfers.Count + 1, day, at, source.Id, source.NameEn, source.NameAr, target.Id, target.NameEn, target.NameAr, request.Currency, amount,
            Clean(request.Note), by.FullName);
        cashTransfers.Add(transfer);
        Link(Move(source.Id, day, at, CashMovementType.TransferOut, request.Currency, -amount, transfer.Note, by), m => m with { TransferId = transfer.Id, Number = transfer.Number });
        Link(Move(target.Id, day, at, CashMovementType.TransferIn, request.Currency, amount, transfer.Note, by), m => m with { TransferId = transfer.Id, Number = transfer.Number });
        return transfer;
    }

    private VoucherDto Voucher(int id) => vouchers.FirstOrDefault(v => v.Id == id) ?? throw NotFound("voucher_not_found", "No such voucher.");

    private VoucherDto AddVoucher(CreateVoucherRequest request, DateTime at, StaffDto by)
    {
        var kind = VoucherRules.KindOf(request.Purpose);
        var box = Box(request.CashBoxId);
        var amount = PositiveAmount(request.Amount, request.Currency);
        var day = request.Date ?? LocalDay(at);
        CheckMonthOpen(day);

        // A link that does not belong to the purpose is left out.
        if (request.Purpose is not (VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund))
        {
            request = request with { SupplierId = null, BillId = null };
        }

        if (request.Purpose != VoucherPurpose.DebtPayment)
        {
            request = request with { SaleId = null };
        }

        var bill = request.BillId is { } billId ? Purchase(billId) : null;
        var sale = request.SaleId is { } saleId ? sales.FirstOrDefault(s => s.Id == saleId) ?? throw NotFound("sale_not_found", "No such sale.") : null;
        var supplier = bill?.Supplier ?? (request.SupplierId is { } supplierId ? Supplier(supplierId) : null);
        var (staffId, personId) = (request.StaffId ?? sale?.DebtorStaffId, request.PersonId ?? sale?.DebtorPersonId);
        var party = supplier?.Name ?? (staffId is { } s ? StaffName(s) : personId is { } p ? Person(p).Name : Clean(request.PartyName));
        switch (request.Purpose)
        {
            case VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund when supplier is null:
                throw Bad("supplier_required", "Choose the supplier.");
            case VoucherPurpose.StaffAdvance when staffId is null:
                throw Bad("staff_required", "Choose the staff member.");
            case VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback when staffId is null && personId is null:
                throw Bad("debtor_required", "Choose who pays.");
            case VoucherPurpose.Expense when request.ExpenseCategoryId is null:
                throw Bad("expense_category_required", "Choose the expense category.");
        }

        var settles = request.Purpose is VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund or VoucherPurpose.StaffAdvance or VoucherPurpose.DebtPayment
            or VoucherPurpose.CreditPayback;
        var debtCurrency = bill?.Currency ?? sale?.Currency ?? request.SettleCurrency ?? request.Currency;
        var rate = RateOn(day) ?? NewestRate()?.SypPerUsd;
        var settled = settles ? Settled(amount, request.Currency, debtCurrency, rate) : 0;
        if (settles && settled == 0)
        {
            throw Bad("invalid_amount", "The amount is worth less than the smallest unit of the debt's currency.");
        }

        long? expenseId = null;
        if (request.Purpose == VoucherPurpose.Expense)
        {
            var category = ExpenseCategory(request.ExpenseCategoryId!.Value);
            expenseId = NextId();
            expenses.Add(new ExpenseDto(
                expenseId.Value, category.Id, category.NameEn, category.NameAr, day, amount, request.Currency, Clean(request.Reason), by.FullName, at,
                SectionId: request.SectionId, CashBoxId: box.Id, ExchangeRate: rate));
        }

        var voucher = new VoucherDto(
            NextId(), kind, vouchers.Count(v => v.Kind == kind) + 1, request.Purpose, day, at, box.Id, box.NameEn, box.NameAr, request.Currency, amount, rate, party ?? "",
            Clean(request.Reason), by.FullName, supplier?.Id, bill?.Id, bill?.Number, staffId, personId, sale?.Id, expenseId, settles ? debtCurrency : null,
            settles ? settled : null);
        vouchers.Add(voucher);
        if (expenseId is not null)
        {
            var index = expenses.FindIndex(x => x.Id == expenseId);
            expenses[index] = expenses[index] with { VoucherId = voucher.Id };
        }

        var type = request.Purpose switch
        {
            VoucherPurpose.SupplierPayment => CashMovementType.SupplierPayment,
            VoucherPurpose.Expense => CashMovementType.Expense,
            _ => kind == VoucherKind.Receipt ? CashMovementType.ReceiptVoucher : CashMovementType.PaymentVoucher,
        };
        Link(
            Move(box.Id, day, at, type, request.Currency, kind == VoucherKind.Receipt ? amount : -amount, voucher.Reason ?? voucher.PartyName, by),
            m => m with { VoucherId = voucher.Id, Number = voucher.Number, ExpenseId = expenseId });
        if (request.Purpose is VoucherPurpose.StaffAdvance or VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback)
        {
            var advance = request.Purpose == VoucherPurpose.StaffAdvance;
            debts.Add(new DebtRow(staffId, personId, new AccountEntryDto(
                day, at, advance ? AccountEntryKind.Advance : AccountEntryKind.Payment, debtCurrency, request.Purpose == VoucherPurpose.DebtPayment ? -settled : settled, 0, voucher.Id, voucher.Number, voucher.Reason),
                VoucherId: voucher.Id));
        }

        return voucher;
    }

    /// <summary>What an amount takes off a debt in another currency, at the day's rate.</summary>
    private static decimal Settled(decimal amount, Currency currency, Currency debtCurrency, decimal? rate) =>
        currency == debtCurrency ? amount
        : rate is not { } value ? throw Bad("no_exchange_rate", "Enter an exchange rate first.")
        : debtCurrency == Currency.Syp ? CurrencyRules.ToSyp(amount, value) : CurrencyRules.ToUsd(amount, value);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The money of a sale into its box (nothing for a sale on account).</summary>
    private void RecordCash(ReceiptDto sale, StaffDto by)
    {
        if (sale.IsOnAccount || sale.CashBoxId is not { } boxId || sale.PaidAmount == 0)
        {
            return;
        }

        Link(
            Move(boxId, LocalDay(sale.At), sale.At, CashMovementType.Sale, sale.Currency, sale.PaidAmount, null, by, sale.ShiftId),
            m => m with { SaleId = sale.Id, Number = sale.Number, ExchangeRate = sale.ExchangeRate });
    }

    private void RecordCash(SubscriptionDto payment, StaffDto by, int? cashBoxId = null)
    {
        if (payment.PaidAmount == 0)
        {
            return;
        }

        var boxId = BoxForPayment(payment.PaymentMethodId, cashBoxId ?? BoxOf(SectionOf(AccountingCodes.Reception).Id).Id);
        var type = payment.Kind == SubscriptionKind.PrivateTraining ? CashMovementType.PrivateTraining : CashMovementType.Subscription;
        Link(
            Move(boxId, LocalDay(payment.CreatedAt), payment.CreatedAt, type, payment.Currency, payment.PaidAmount, members.FirstOrDefault(m => m.Id == payment.MemberId)?.FullName, by,
                shifts.FirstOrDefault(s => s.ClosedAt is null && s.CashierId == by.Id && s.CashBoxId == boxId)?.Id),
            m => m with { SubscriptionId = payment.Id, ExchangeRate = payment.ExchangeRate });
    }

    /// <summary>A sale on account: the amount due is what the person owes.</summary>
    private void RecordDebt(ReceiptDto sale) =>
        debts.Add(new DebtRow(sale.DebtorStaffId, sale.DebtorPersonId, new AccountEntryDto(
            LocalDay(sale.At), sale.At, AccountEntryKind.SaleOnAccount, sale.Currency, sale.PaidAmount, 0, sale.Id, sale.Number,
            ItemsEn: CashLogRules.Items(sale.Lines.Select(l => (l.NameEn, l.NameAr, l.Quantity))).En, ItemsAr: CashLogRules.Items(sale.Lines.Select(l => (l.NameEn, l.NameAr, l.Quantity))).Ar)));

    /// <summary>Both currencies as one amount in the input currency.</summary>
    private decimal WorthOf(CurrencyAmounts amounts) =>
        In(settings.InputCurrency, amounts.Usd, Currency.Usd, DateTime.UtcNow) + In(settings.InputCurrency, amounts.Syp, Currency.Syp, DateTime.UtcNow);

    /// <summary>The opening of a shift was counted per currency: the box's balance follows the count, also with another shift open on it.</summary>
    private void AlignBox(ShiftDto shift, CurrencyAmounts counted, StaffDto by)
    {
        if (shift.CashBoxId is not { } boxId)
        {
            return;
        }

        var difference = counted.Minus(BalanceOf(boxId));
        foreach (var currency in new[] { Currency.Usd, Currency.Syp })
        {
            if (difference.In(currency) != 0)
            {
                var first = !cash.Any(m => m.CashBoxId == boxId && m.Currency == currency && m.Type == CashMovementType.OpeningBalance);
                Move(boxId, LocalDay(shift.OpenedAt), shift.OpenedAt, first ? CashMovementType.OpeningBalance : CashMovementType.CountDifference, currency,
                    difference.In(currency), null, by, shift.Id);
            }
        }
    }

    private sealed class BoxRow
    {
        public int Id { get; init; }

        public string? Code { get; init; }

        public string NameEn { get; set; } = "";

        public string NameAr { get; set; } = "";

        public CashBoxKind Kind { get; set; }

        public int? SectionId { get; set; }

        public int? HolderId { get; set; }

        public bool IsActive { get; set; } = true;
    }

    /// <summary>One entry of what a staff member or a person owes.</summary>
    private sealed record DebtRow(int? StaffId, int? PersonId, AccountEntryDto Entry, int? VoucherId = null);
}
