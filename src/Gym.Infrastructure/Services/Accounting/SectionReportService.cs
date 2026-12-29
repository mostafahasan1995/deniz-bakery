using System.Globalization;

namespace Gym.Infrastructure.Services;

/// <summary>The profit of each section (A1) and the month close. Server only.</summary>
public sealed class SectionReportService(GymDbContext db, GymClock clock, SettingsService settings, CurrencyService currencies)
{
    /// <summary>
    /// Each section's revenue less its purchases, the goods it got from other sections (A2: less what it gave), the salaries of
    /// its staff and its expenses, with the cash differences of its boxes; what belongs to no section is General. The rows add up to the gym's profit report of the same days.
    /// </summary>
    public async Task<SectionProfitReportDto> ProfitAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        HrService.CheckRange(from, to, FinanceService.MaxReportDays);
        var money = await currencies.ConverterAsync(await settings.GetInputCurrencyAsync(ct), ct);
        var (start, end) = clock.UtcRange(from, to);
        var payments = (await db.Subscriptions.AsNoTracking()
                .Where(s => s.CreatedAt >= start && s.CreatedAt < end)
                .Select(s => new { s.Kind, s.PricePaid, s.PriceCurrency, s.Currency, s.PaidAmount, s.ExchangeRate, s.CreatedAt })
                .ToListAsync(ct))
            .ToLookup(s => s.Kind, s => money.Payment(s.PriceCurrency, s.PricePaid, s.Currency, s.PaidAmount, s.ExchangeRate, s.CreatedAt));
        var sales = (await db.Sales.AsNoTracking()
                .Where(s => s.At >= start && s.At < end)
                .Select(s => new { s.SectionId, s.Total, s.PriceCurrency, s.Currency, s.PaidAmount, s.ExchangeRate, s.At })
                .ToListAsync(ct))
            .ToLookup(s => s.SectionId ?? AccountingIds.CafeteriaSection, s => money.Payment(s.PriceCurrency, s.Total, s.Currency, s.PaidAmount, s.ExchangeRate, s.At));
        var refunds = await RefundService.ValuesAsync(db, from, to, money, ct);
        var purchases = await PurchaseService.CostsAsync(db, from, to, money, ct);
        var goods = await WarehouseService.GoodsMovedAsync(db, from, to, money, ct);
        var differences = await CashDifferences.ValuesAsync(db, clock, from, to, money, ct);
        var expenses = await db.Expenses.AsNoTracking().Where(x => x.Date >= from && x.Date <= to).ToListAsync(ct);
        var spent = expenses.Where(x => x.PayrollRunId is null).Select(x => (x.SectionId, Value: money.Amount(x.Currency, x.Amount, x.ExchangeRate, x.Date, x.CreatedAt))).ToList();
        var salaries = await SalariesAsync(expenses.Where(x => x.PayrollRunId is not null).ToList(), money, ct);

        SectionProfitDto Row(int? id, string nameEn, string nameAr)
        {
            decimal Back(SubscriptionKind? kind) => refunds.Where(r => r.SectionId == id && r.Kind == kind).Sum(r => r.Value);
            var reception = id == AccountingIds.ReceptionSection;
            return new SectionProfitDto(
                id, nameEn, nameAr,
                reception ? payments[SubscriptionKind.Membership].Sum() - Back(SubscriptionKind.Membership) : 0,
                reception ? payments[SubscriptionKind.PrivateTraining].Sum() - Back(SubscriptionKind.PrivateTraining) : 0,
                id is { } section ? sales[section].Sum() - Back(null) : 0,
                purchases.Where(p => p.SectionId == id).Sum(p => p.Value),
                salaries.Where(s => s.SectionId == id).Sum(s => s.Value),
                spent.Where(x => x.SectionId == id).Sum(x => x.Value),
                refunds.Where(r => r.SectionId == id).Sum(r => r.Value),
                goods.Where(g => g.SectionId == id).Sum(g => g.Value),
                differences.Where(d => d.SectionId == id).Sum(d => d.Value));
        }

        var rows = (await db.Sections.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync(ct)).Select(s => Row(s.Id, s.NameEn, s.NameAr)).ToList();
        rows.Add(Row(null, "General", "عام"));
        return new SectionProfitReportDto(
            from, to, money.Target, rows, await new WarehouseService(db, clock).StockValueAsync(money, ct), await RawMaterialsAsync(db, from, to, money, ct),
            await VoucherService.WithdrawalsAsync(db, from, to, money, ct));
    }

    /// <summary>What was entered as an expense of the old "raw materials" category: the same goods must not be a purchase too.</summary>
    internal static async Task<decimal> RawMaterialsAsync(GymDbContext db, DateOnly from, DateOnly to, MoneyConverter money, CancellationToken ct) =>
        (await db.Expenses.AsNoTracking()
            .Where(x => x.Date >= from && x.Date <= to && x.Category!.Code == ExpenseCategoryCodes.RawMaterials)
            .Select(x => new { x.Currency, x.Amount, x.ExchangeRate, x.Date, x.CreatedAt })
            .ToListAsync(ct))
        .Sum(x => money.Amount(x.Currency, x.Amount, x.ExchangeRate, x.Date, x.CreatedAt));

    /// <summary>
    /// A paid payroll's expense, split by the section each employee had when it was paid. The last part takes the
    /// rounding, so the sections always add up to the expense.
    /// </summary>
    private async Task<List<(int? SectionId, decimal Value)>> SalariesAsync(List<Expense> paid, MoneyConverter money, CancellationToken ct)
    {
        var result = new List<(int? SectionId, decimal Value)>();
        foreach (var expense in paid)
        {
            var lines = await db.PayrollLines.AsNoTracking().Where(l => l.RunId == expense.PayrollRunId).ToListAsync(ct);
            var left = money.Amount(expense.Currency, expense.Cost, expense.ExchangeRate, expense.Date, expense.CreatedAt);
            foreach (var group in lines.Where(l => l.SectionId is not null).GroupBy(l => l.SectionId).OrderBy(g => g.Key))
            {
                var value = money.Amount(expense.Currency, group.Sum(PayrollService.CostOf), expense.ExchangeRate, expense.Date, expense.CreatedAt);
                result.Add((group.Key, value));
                left -= value;
            }

            result.Add((null, left));
        }

        return result;
    }

    // Month close

    public async Task<IReadOnlyList<MonthCloseDto>> MonthsAsync(CancellationToken ct = default)
    {
        var names = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        return (await db.MonthCloses.AsNoTracking().OrderByDescending(m => m.Year).ThenByDescending(m => m.Month).ToListAsync(ct)).Select(m => ToDto(m, names)).ToList();
    }

    public async Task<MonthCloseDto> CloseAsync(int year, int month, MonthCloseRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (PayrollRules.Month(year, month).To >= clock.Today)
        {
            throw new DomainException("month_not_finished", "Only a finished month can be closed.");
        }

        var row = await db.MonthCloses.FirstOrDefaultAsync(m => m.Year == year && m.Month == month, ct);
        if (row?.IsClosed == true)
        {
            throw new ConflictException("month_already_closed", "This month is already closed.");
        }

        if (row is null)
        {
            row = new MonthClose { Year = year, Month = month };
            db.MonthCloses.Add(row);
        }

        row.IsClosed = true;
        row.ClosedAt = clock.UtcNow;
        row.ClosedById = staffId;
        row.Note = Guard.Optional(request.Note, "Note", MonthClose.NoteMaxLength);
        row.ReopenedAt = null;
        row.ReopenedById = null;
        return await SaveAsync(row, AuditActions.MonthClosed, staffId, ct);
    }

    public async Task<MonthCloseDto> ReopenAsync(int year, int month, MonthCloseRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var row = await db.MonthCloses.FirstOrDefaultAsync(m => m.Year == year && m.Month == month && m.IsClosed, ct)
            ?? throw new ConflictException("month_not_closed", "This month is not closed.");
        row.IsClosed = false;
        row.ReopenedAt = clock.UtcNow;
        row.ReopenedById = staffId;
        row.Note = Guard.Optional(request.Note, "Note", MonthClose.NoteMaxLength) ?? row.Note;
        return await SaveAsync(row, AuditActions.MonthReopened, staffId, ct);
    }

    private async Task<MonthCloseDto> SaveAsync(MonthClose row, string action, int staffId, CancellationToken ct)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{row.Year}-{row.Month:D2}");
        AuditService.Add(db, clock.UtcNow, staffId, action, AuditEntities.Month, key, null, row.Note, null);
        await db.SaveChangesOrConflictAsync(ct);
        return ToDto(row, await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct));
    }

    private static MonthCloseDto ToDto(MonthClose m, Dictionary<int, string> names) => new(
        m.Year, m.Month, m.IsClosed, m.ClosedAt, names.GetValueOrDefault(m.ClosedById, ""), m.Note, m.ReopenedAt, m.ReopenedById is { } by ? names.GetValueOrDefault(by) : null);
}
