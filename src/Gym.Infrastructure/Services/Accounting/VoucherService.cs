namespace Gym.Infrastructure.Services;

/// <summary>
/// Receipt and payment vouchers (A1), each kind with its own numbers: the money moves in the chosen box, and the purpose
/// says what else changes (a supplier's or a person's debt, an expense). A withdrawal, an advance and a supplier payment
/// are not expenses. A mistake is cancelled with a reason: reversing rows, both kept. Server only.
/// </summary>
public sealed class VoucherService(GymDbContext db, GymClock clock)
{
    private readonly CashBook book = new(db, clock);

    /// <summary>The vouchers of these days; a <paramref name="viewerId"/> that is no accountant (a cashier) gets only what he made himself.</summary>
    public async Task<IReadOnlyList<VoucherDto>> ListAsync(
        DateOnly from, DateOnly to, VoucherKind? kind, VoucherPurpose? purpose, int? cashBoxId, int? viewerId = null, CancellationToken ct = default)
    {
        var madeBy = viewerId is { } viewer && !await book.HasAccountingAsync(viewer, ct) ? viewerId : null;
        return await ToDtosAsync(
            db.Vouchers.AsNoTracking()
                .Where(v => madeBy == null || v.CreatedById == madeBy)
                .Where(v => v.Date >= from && v.Date <= to && (kind == null || v.Kind == kind) && (purpose == null || v.Purpose == purpose || (purpose == VoucherPurpose.ManagementWithdrawal && v.Purpose == VoucherPurpose.OtherPayment))
                            && (cashBoxId == null || v.CashBoxId == cashBoxId))
                .OrderByDescending(v => v.Date).ThenByDescending(v => v.Id)
                .Take(5000),
            ct);
    }

    /// <summary>One voucher for a login: a cashier's own, or one that paid a bill (the bill he may open shows it).</summary>
    public async Task<VoucherDto> OpenAsync(int id, int viewerId, CancellationToken ct = default) =>
        await book.HasAccountingAsync(viewerId, ct)
        || await db.Vouchers.AsNoTracking().AnyAsync(v => v.Id == id && (v.CreatedById == viewerId || v.BillId != null), ct)
            ? await GetAsync(id, ct)
            : throw NotFound(id);

    public async Task<VoucherDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync(db.Vouchers.AsNoTracking().Where(v => v.Id == id), ct)).SingleOrDefault() ?? throw NotFound(id);

    /// <summary>What the management took for itself on these days (the old "other payments" too): beside the profit, never in it.</summary>
    internal static async Task<decimal> WithdrawalsAsync(GymDbContext db, DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct) =>
        (await db.Vouchers.AsNoTracking()
            .Where(v => v.Date >= from && v.Date <= to && v.CancelledAt == null
                        && (v.Purpose == VoucherPurpose.ManagementWithdrawal || v.Purpose == VoucherPurpose.OtherPayment))
            .Select(v => new { v.Currency, v.Amount, v.ExchangeRate, v.Date, v.At })
            .ToListAsync(ct))
        .Sum(v => money.Amount(v.Currency, v.Amount, v.ExchangeRate, v.Date, v.At));

    /// <summary>The vouchers that paid a bill (cancelled ones too), oldest first.</summary>
    internal async Task<IReadOnlyList<VoucherDto>> OfBillAsync(int billId, CancellationToken ct) =>
        await ToDtosAsync(db.Vouchers.AsNoTracking().Where(v => v.BillId == billId).OrderBy(v => v.Id), ct);

    public async Task<AccountingResult<VoucherDto>> CreateAsync(CreateVoucherRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var voucher = await Requests.FirstAsync<Voucher>(db, request.RequestId, ct) is { } first
            ? await db.Vouchers.AsNoTracking().SingleAsync(v => v.Id == first, ct)
            : await AddOwnAsync();
        await transaction.CommitAsync(ct);

        var warnings = new List<AccountingWarningDto>();
        if (voucher.Kind == VoucherKind.Payment)
        {
            warnings.AddRange(await book.WarningsAsync(voucher.CashBoxId, voucher.Currency, ct));
        }

        if (await OverpaidAsync(voucher, ct) is { } overpaid)
        {
            warnings.Add(overpaid);
        }

        return new AccountingResult<VoucherDto>(await GetAsync(voucher.Id, ct), warnings);

        async Task<Voucher> AddOwnAsync()
        {
            if (VoucherRules.KindOf(Guard.Defined(request.Purpose, "Purpose")) == VoucherKind.Payment)
            {
                await book.EnsureMayPayAsync(request.CashBoxId, staffId, ct);
            }

            return await AddAsync(request, staffId, ct);
        }
    }

    /// <summary>
    /// Saves a voucher with everything it changes, inside the caller's transaction. <paramref name="withSale"/>: what was paid at
    /// a sale is accepted whenever the sale is (one a station sent late may be in a closed month).
    /// </summary>
    internal async Task<Voucher> AddAsync(CreateVoucherRequest request, int staffId, CancellationToken ct, bool withSale = false)
    {
        var purpose = Guard.Defined(request.Purpose, "Purpose");
        var kind = VoucherRules.KindOf(purpose);
        var box = await book.FindBoxAsync(request.CashBoxId, ct);
        var amount = CashBook.CheckPositive(request.Amount, request.Currency, "Amount");
        var day = request.Date ?? clock.Today;
        if (!withSale)
        {
            await MonthGuard.EnsureOpenAsync(db, ct, day);
        }

        // A link that does not belong to the purpose is left out: an advance never pays a bill.
        if (purpose is not (VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund))
        {
            request = request with { SupplierId = null, BillId = null };
        }

        if (purpose != VoucherPurpose.DebtPayment)
        {
            request = request with { SaleId = null };
        }

        var bill = request.BillId is { } billId
            ? await db.Purchases.AsNoTracking().FirstOrDefaultAsync(p => p.Id == billId, ct) ?? throw PurchaseService.PurchaseNotFound(billId)
            : null;
        var sale = request.SaleId is { } saleId
            ? await db.Sales.AsNoTracking().Where(s => s.Id == saleId).Select(s => new { s.Id, s.Currency, s.DebtorStaffId, s.DebtorPersonId }).FirstOrDefaultAsync(ct)
              ?? throw new NotFoundException("sale_not_found", $"Sale {saleId} does not exist.")
            : null;
        var supplierId = bill?.SupplierId ?? request.SupplierId;
        var debtorStaffId = sale is null ? request.StaffId : sale.DebtorStaffId;
        var debtorPersonId = sale is null ? request.StaffId is null ? request.PersonId : null : sale.DebtorPersonId;
        var party = supplierId is { } supplier
            ? await db.Suppliers.AsNoTracking().Where(s => s.Id == supplier).Select(s => s.Name).FirstOrDefaultAsync(ct) ?? throw PurchaseService.SupplierNotFound(supplier)
            : debtorStaffId is { } debtorStaff
                ? await db.Staff.AsNoTracking().Where(s => s.Id == debtorStaff).Select(s => s.FullName).FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("staff_not_found", $"Staff member {debtorStaff} does not exist.")
                : debtorPersonId is { } debtorPerson
                    ? await db.People.AsNoTracking().Where(p => p.Id == debtorPerson).Select(p => p.Name).FirstOrDefaultAsync(ct) ?? throw DebtService.PersonNotFound(debtorPerson)
                    : Guard.Optional(request.PartyName, "Name", Voucher.PartyMaxLength);
        switch (purpose)
        {
            case VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund when supplierId is null:
                throw new DomainException("supplier_required", "Choose the supplier.");
            case VoucherPurpose.StaffAdvance when debtorStaffId is null:
                throw new DomainException("staff_required", "Choose the staff member.");
            case VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback when debtorStaffId is null && debtorPersonId is null:
                throw new DomainException("debtor_required", "Choose the person.");
            case VoucherPurpose.Expense when request.ExpenseCategoryId is null:
                throw new DomainException("expense_category_required", "Choose the expense category.");
        }

        // The debt stays in its own currency; what is paid in the other one is converted at the day's rate, both kept.
        var settles = purpose is VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund or VoucherPurpose.StaffAdvance or VoucherPurpose.DebtPayment
            or VoucherPurpose.CreditPayback;
        var debtCurrency = bill?.Currency ?? sale?.Currency ?? (request.SettleCurrency is { } wanted ? Guard.Defined(wanted, "Currency") : request.Currency);
        var rate = await book.RateOnAsync(day, ct);
        var settled = settles ? Settled(amount, request.Currency, debtCurrency, rate) : 0;
        if (settles && settled == 0)
        {
            throw new DomainException("invalid_amount", "The amount is worth less than the smallest unit of the debt's currency.");
        }

        if (settles && request.Currency == Currency.Usd && debtCurrency == Currency.Syp
            && await OwedAsync(purpose, bill?.Id, supplierId, debtorStaffId, debtorPersonId, ct) is { } owed
            && owed > 0 && Math.Abs(owed - settled) < rate / 100)
        {
            settled = owed; // dollars have no smaller coin: a rest under one cent is paid
        }

        var voucher = new Voucher
        {
            RequestId = request.RequestId,
            Kind = kind,
            Number = await DocumentNumbers.NextAsync(
                db, kind == VoucherKind.Receipt ? DocumentNumbers.ReceiptVouchers : DocumentNumbers.PaymentVouchers,
                db.Vouchers.Where(v => v.Kind == kind).Select(v => v.Number), ct),
            Purpose = purpose,
            Date = day,
            At = clock.UtcNow,
            CashBoxId = box.Id,
            Currency = request.Currency,
            Amount = amount,
            ExchangeRate = rate,
            PartyName = party ?? "",
            Reason = Guard.Optional(request.Reason, "Reason", Voucher.ReasonMaxLength),
            SupplierId = supplierId,
            BillId = bill?.Id,
            StaffId = debtorStaffId,
            PersonId = debtorPersonId,
            SaleId = sale?.Id,
            SettledCurrency = settles ? debtCurrency : null,
            SettledAmount = settles ? settled : null,
            CreatedById = staffId,
        };
        db.Vouchers.Add(voucher);
        await db.SaveChangesOrConflictAsync(ct);

        if (purpose == VoucherPurpose.Expense)
        {
            var expense = await NewExpenseAsync(request, voucher, ct);
            db.Expenses.Add(expense);
            await db.SaveChangesOrConflictAsync(ct);
            voucher.ExpenseId = expense.Id;
        }

        var type = purpose switch
        {
            VoucherPurpose.SupplierPayment => CashMovementType.SupplierPayment,
            VoucherPurpose.Expense => CashMovementType.Expense,
            _ => kind == VoucherKind.Receipt ? CashMovementType.ReceiptVoucher : CashMovementType.PaymentVoucher,
        };
        var note = string.IsNullOrEmpty(voucher.Reason) ? voucher.PartyName : voucher.Reason;
        var movement = await book.AddAsync(
            box.Id, type, request.Currency, kind == VoucherKind.Receipt ? amount : -amount, staffId, day, rate, string.IsNullOrEmpty(note) ? null : note, ct: ct);
        movement.VoucherId = voucher.Id;
        movement.Number = voucher.Number;
        movement.ExpenseId = voucher.ExpenseId;

        if (purpose is VoucherPurpose.StaffAdvance or VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback)
        {
            var advance = purpose == VoucherPurpose.StaffAdvance;
            db.DebtMovements.Add(new DebtMovement
            {
                StaffId = debtorStaffId,
                PersonId = debtorPersonId,
                Date = day,
                At = voucher.At,
                Kind = advance ? AccountEntryKind.Advance : AccountEntryKind.Payment,
                Currency = debtCurrency,
                Amount = purpose == VoucherPurpose.DebtPayment ? -settled : settled,
                VoucherId = voucher.Id,
                SaleId = sale?.Id,
                Number = voucher.Number,
                Note = voucher.Reason,
            });
        }

        await db.SaveChangesOrConflictAsync(ct);
        return voucher;
    }

    /// <summary>Cancels a voucher: the money and the debt are taken back by new rows; its expense goes.</summary>
    public async Task<VoucherDto> CancelAsync(int id, CancelRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var voucher = await db.Vouchers.FindAsync([id], ct) ?? throw NotFound(id);
        await MonthGuard.EnsureOpenAsync(db, ct, voucher.Date, clock.Today);
        CancelRules.Cancel(voucher, request.Reason, staffId, clock.UtcNow);
        await book.ReverseAsync(db.CashMovements.Where(m => m.VoucherId == id), staffId, voucher.CancelReason!, ct: ct);
        foreach (var debt in await db.DebtMovements.AsNoTracking().Where(d => d.VoucherId == id && d.ReversesId == null).ToListAsync(ct))
        {
            db.DebtMovements.Add(new DebtMovement
            {
                StaffId = debt.StaffId,
                PersonId = debt.PersonId,
                Date = clock.Today,
                At = clock.UtcNow,
                Kind = debt.Kind,
                Currency = debt.Currency,
                Amount = -debt.Amount,
                VoucherId = id,
                SaleId = debt.SaleId,
                Number = debt.Number,
                Note = voucher.CancelReason,
                ReversesId = debt.Id,
            });
        }

        if (voucher.ExpenseId is { } expenseId && await db.Expenses.FindAsync([expenseId], ct) is { } expense)
        {
            db.Expenses.Remove(expense);
            voucher.ExpenseId = null;
        }

        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>What is open in pounds before a payment: of the bill, else of the supplier, else of the person (null: not a payment of a debt).</summary>
    private async Task<decimal?> OwedAsync(VoucherPurpose purpose, int? billId, int? supplierId, int? staffId, int? personId, CancellationToken ct) => purpose switch
    {
        VoucherPurpose.SupplierPayment when billId is { } bill => (await new PurchaseService(db, clock).GetAsync(bill, ct)).Remaining,
        VoucherPurpose.SupplierPayment when supplierId is { } supplier => await new PurchaseService(db, clock).OwedAsync(supplier, Currency.Syp, ct),
        VoucherPurpose.DebtPayment => await db.DebtMovements.AsNoTracking()
            .Where(d => d.StaffId == staffId && d.PersonId == personId && d.Currency == Currency.Syp)
            .SumAsync(d => d.Amount, ct),
        _ => null,
    };

    /// <summary>What an amount takes off a debt in another currency, at the day's rate (<c>no_exchange_rate</c> without one).</summary>
    internal static decimal Settled(decimal amount, Currency currency, Currency debtCurrency, decimal? rate) =>
        currency == debtCurrency ? amount
        : rate is not { } value ? throw new DomainException("no_exchange_rate", "Enter an exchange rate first.")
        : debtCurrency == Currency.Syp ? CurrencyRules.ToSyp(amount, value) : CurrencyRules.ToUsd(amount, value);

    private async Task<Expense> NewExpenseAsync(CreateVoucherRequest request, Voucher voucher, CancellationToken ct)
    {
        var category = request.ExpenseCategoryId!.Value;
        if (!await db.ExpenseCategories.AnyAsync(c => c.Id == category, ct))
        {
            throw new NotFoundException("expense_category_not_found", $"Expense category {category} does not exist.");
        }

        if (request.SectionId is { } section && !await db.Sections.AnyAsync(s => s.Id == section, ct))
        {
            throw CashBoxService.SectionNotFound(section);
        }

        return new Expense
        {
            CategoryId = category,
            Date = voucher.Date,
            Amount = voucher.Amount,
            Currency = voucher.Currency,
            Note = voucher.Reason ?? (voucher.PartyName.Length == 0 ? null : voucher.PartyName),
            ExchangeRate = voucher.ExchangeRate,
            CreatedById = voucher.CreatedById,
            CreatedAt = voucher.At,
            SectionId = request.SectionId,
            CashBoxId = voucher.CashBoxId,
            VoucherId = voucher.Id,
        };
    }

    /// <summary>More was paid than owed: the rest is a credit (a warning only).</summary>
    private async Task<AccountingWarningDto?> OverpaidAsync(Voucher voucher, CancellationToken ct)
    {
        if (voucher.Purpose == VoucherPurpose.SupplierPayment && voucher.BillId is { } billId)
        {
            var bill = await new PurchaseService(db, clock).GetAsync(billId, ct);
            return bill.Remaining < 0
                ? new(AccountingWarningKind.Overpaid, bill.Summary.SupplierName, bill.Summary.SupplierName, -bill.Remaining, bill.Summary.Currency, bill.Id)
                : null;
        }

        if (voucher.Purpose == VoucherPurpose.DebtPayment && voucher.SettledCurrency is { } currency)
        {
            var balance = await db.DebtMovements.AsNoTracking()
                .Where(d => d.StaffId == voucher.StaffId && d.PersonId == voucher.PersonId && d.Currency == currency)
                .SumAsync(d => d.Amount, ct);
            return balance < 0 ? new(AccountingWarningKind.Overpaid, voucher.PartyName, voucher.PartyName, -balance, currency, voucher.StaffId ?? voucher.PersonId) : null;
        }

        return null;
    }

    private async Task<List<VoucherDto>> ToDtosAsync(IQueryable<Voucher> query, CancellationToken ct)
    {
        var rows = await query.ToListAsync(ct);
        var names = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        var boxes = await db.CashBoxes.AsNoTracking().ToDictionaryAsync(b => b.Id, ct);
        var billIds = rows.Where(v => v.BillId is not null).Select(v => v.BillId!.Value).Distinct().ToList();
        var bills = await db.Purchases.AsNoTracking().Where(p => billIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Number, ct);
        return rows
            .Select(v => new VoucherDto(
                v.Id, v.Kind, v.Number, v.Purpose, v.Date, v.At, v.CashBoxId, boxes[v.CashBoxId].NameEn, boxes[v.CashBoxId].NameAr, v.Currency, v.Amount, v.ExchangeRate,
                v.PartyName, v.Reason, names.GetValueOrDefault(v.CreatedById, ""), v.SupplierId, v.BillId, v.BillId is { } bill ? bills.GetValueOrDefault(bill) : null, v.StaffId,
                v.PersonId, v.SaleId, v.ExpenseId, v.SettledCurrency, v.SettledAmount, CashBoxService.Cancelled(v, names)))
            .ToList();
    }

    private static NotFoundException NotFound(int id) => new("voucher_not_found", $"Voucher {id} does not exist.");
}
