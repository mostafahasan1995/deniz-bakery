namespace Gym.Infrastructure.Services;

/// <summary>
/// What others owe us (A1): staff members and other people. A sale on account and an advance raise it; a receipt voucher, a
/// refund and the payroll lower it. Per currency, never one converted into the other. The people list is also read on the
/// cafeteria PCs. Never for members.
/// </summary>
public sealed class DebtService(GymDbContext db, GymClock clock)
{
    public async Task<IReadOnlyList<PersonDto>> PeopleAsync(bool includeInactive, CancellationToken ct = default) =>
        (await db.People.AsNoTracking().Where(p => includeInactive || p.IsActive).OrderBy(p => p.Name).ThenBy(p => p.Id).ToListAsync(ct))
            .Select(ToDto)
            .ToList();

    public async Task<PersonDto> CreatePersonAsync(SavePersonRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var person = new Person();
        Apply(person, request);
        db.People.Add(person);
        await db.SaveChangesOrConflictAsync(ct);
        return ToDto(person);
    }

    public async Task<PersonDto> UpdatePersonAsync(int id, SavePersonRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var person = await db.People.FindAsync([id], ct) ?? throw PersonNotFound(id);
        Apply(person, request);
        await db.SaveChangesOrConflictAsync(ct);
        return ToDto(person);
    }

    /// <summary>Everyone with a debt or a credit (<paramref name="includeSettled"/>: also those who paid everything), by name.</summary>
    public async Task<IReadOnlyList<DebtorDto>> DebtorsAsync(bool includeSettled, CancellationToken ct = default)
    {
        var rows = await db.DebtMovements.AsNoTracking().Select(d => new { d.StaffId, d.PersonId, d.Currency, d.Amount, d.At }).ToListAsync(ct);
        var staff = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => (s.FullName, s.Phone), ct);
        var people = await db.People.AsNoTracking().ToDictionaryAsync(p => p.Id, p => (p.Name, p.Phone), ct);
        return rows
            .GroupBy(d => (d.StaffId, d.PersonId))
            .Select(g =>
            {
                var (name, phone) = g.Key.StaffId is { } s ? staff[s] : people[g.Key.PersonId!.Value];
                return new DebtorDto(g.Key.StaffId, g.Key.PersonId, name, phone, CurrencyAmounts.Sum(g.Select(d => (d.Currency, d.Amount))), g.Max(d => d.At));
            })
            .Where(d => includeSettled || !d.Balance.IsZero)
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<DebtorStatementDto> StatementAsync(int? staffId, int? personId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        HrService.CheckRange(from, to, CashBoxService.MaxReportDays);
        if (staffId is null == personId is null)
        {
            throw new DomainException("debtor_required", "Choose a person.");
        }

        var (name, phone) = staffId is { } s
            ? await db.Staff.AsNoTracking().Where(x => x.Id == s).Select(x => new { x.FullName, x.Phone }).FirstOrDefaultAsync(ct) is { } member
                ? (member.FullName, member.Phone)
                : throw new NotFoundException("staff_not_found", $"Staff member {s} does not exist.")
            : await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == personId, ct) is { } person
                ? (person.Name, person.Phone)
                : throw PersonNotFound(personId!.Value);
        var rows = await db.DebtMovements.AsNoTracking().Where(d => d.StaffId == staffId && d.PersonId == personId).OrderBy(d => d.Id).ToListAsync(ct);
        var payrolls = rows.Where(d => d.PayrollRunId is not null).ToDictionary(d => d.Id, d => d.PayrollRunId);
        var saleIds = rows.Where(d => d.Kind == AccountEntryKind.SaleOnAccount && d.SaleId is not null).Select(d => d.SaleId!.Value).Distinct().ToList();
        var items = (await SalesService.SoldLinesAsync(db.SaleLines.Where(l => saleIds.Contains(l.SaleId)), ct))
            .GroupBy(l => l.SaleId)
            .ToDictionary(g => g.Key, g => CashLogRules.Items(g.Select(l => (l.Line.NameEn, l.Line.NameAr, l.Line.Quantity))));
        (string? En, string? Ar) ItemsOf(DebtMovement d) => d.Kind == AccountEntryKind.SaleOnAccount && d.SaleId is { } id ? items.GetValueOrDefault(id) : default;
        var (opening, closing, entries) = AccountStatementRules.Build(
            rows.Select(d => new AccountEntryDto(
                d.Date, d.At, d.Kind, d.Currency, d.Amount, 0,
                d.Kind switch
                {
                    AccountEntryKind.SaleOnAccount => d.SaleId,
                    AccountEntryKind.Refund => d.RefundId,
                    AccountEntryKind.PayrollDeduction or AccountEntryKind.PayrollCarriedOver => d.PayrollRunId ?? payrolls.GetValueOrDefault(d.ReversesId ?? 0),
                    _ => d.VoucherId,
                },
                d.Number, d.Note, ItemsOf(d).En, ItemsOf(d).Ar)),
            from, to);
        var debtor = new DebtorDto(
            staffId, personId, name, phone, CurrencyAmounts.Sum(rows.Select(d => (d.Currency, d.Amount))), rows.Count == 0 ? null : rows.Max(d => d.At));
        return new DebtorStatementDto(debtor, from, to, opening, closing, entries);
    }

    /// <summary>What each staff member owes now, per currency (those who owe nothing are left out).</summary>
    internal static async Task<Dictionary<int, CurrencyAmounts>> StaffBalancesAsync(GymDbContext db, CancellationToken ct) =>
        (await db.DebtMovements.AsNoTracking()
            .Where(d => d.StaffId != null)
            .GroupBy(d => new { d.StaffId, d.Currency })
            .Select(g => new { g.Key.StaffId, g.Key.Currency, Amount = g.Sum(d => d.Amount) })
            .ToListAsync(ct))
        .GroupBy(d => d.StaffId!.Value)
        .Select(g => (StaffId: g.Key, Balance: CurrencyAmounts.Sum(g.Select(d => (d.Currency, d.Amount)))))
        .Where(d => !d.Balance.IsZero)
        .ToDictionary(d => d.StaffId, d => d.Balance);

    /// <summary>
    /// A paid payroll takes part of a debt (<paramref name="amount"/> in the payroll's currency): the balance in that
    /// currency first, then the other one at the day's rate. The database takes a debt once per payroll, person and currency.
    /// </summary>
    internal void SettleByPayroll(int staffId, CurrencyAmounts balance, decimal amount, PayrollRun run, DateOnly day, decimal? rate)
    {
        var left = amount;
        foreach (var currency in new[] { run.Currency, run.Currency == Currency.Usd ? Currency.Syp : Currency.Usd })
        {
            var owed = balance.In(currency);
            if (left <= 0 || owed <= 0)
            {
                continue;
            }

            var worth = WorthOf(owed, currency, run.Currency, rate);
            var part = Math.Min(left, worth);
            var settled = part <= 0 ? 0 : part == worth ? owed : Math.Min(owed, VoucherService.Settled(part, run.Currency, currency, rate));
            if (settled == 0)
            {
                continue; // worth less than the smallest unit of the debt's currency
            }

            db.DebtMovements.Add(new DebtMovement
            {
                StaffId = staffId,
                Date = day,
                At = clock.UtcNow,
                Kind = AccountEntryKind.PayrollDeduction,
                Currency = currency,
                Amount = -settled,
                PayrollRunId = run.Id,
                Note = FormattableString.Invariant($"{run.Month:D2}/{run.Year}"),
            });
            left -= part;
        }
    }

    /// <summary>More was deducted than earned: he owes the rest, in the payroll's currency (debtor against salaries); the next payroll takes it.</summary>
    internal void CarryOver(int staffId, decimal amount, PayrollRun run) => db.DebtMovements.Add(new DebtMovement
    {
        StaffId = staffId,
        Date = run.PaidOn,
        At = clock.UtcNow,
        Kind = AccountEntryKind.PayrollCarriedOver,
        Currency = run.Currency,
        Amount = amount,
        PayrollRunId = run.Id,
        Note = FormattableString.Invariant($"{run.Month:D2}/{run.Year}"),
    });

    /// <summary>
    /// A cancelled payroll gives back what it took of the debts and takes back what it carried over, today. The new rows name what
    /// they reverse, not the payroll: a payroll takes a debt once per person and currency (<c>ux_debt_movements_payroll</c>).
    /// </summary>
    internal async Task ReversePayrollAsync(int runId, string reason, CancellationToken ct)
    {
        foreach (var debt in await db.DebtMovements.AsNoTracking().Where(d => d.PayrollRunId == runId).OrderBy(d => d.Id).ToListAsync(ct))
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
                Number = debt.Number,
                Note = reason,
                ReversesId = debt.Id,
            });
        }
    }

    /// <summary>A debt's worth in the payroll's currency (0 without a rate for the other currency: nothing is proposed).</summary>
    internal static decimal WorthOf(decimal owed, Currency currency, Currency target, decimal? rate) =>
        currency == target ? owed
        : rate is not { } value ? 0
        : target == Currency.Syp ? CurrencyRules.ToSyp(owed, value) : CurrencyRules.ToUsd(owed, value);

    private static void Apply(Person person, SavePersonRequest request)
    {
        person.Name = Guard.Required(request.Name, "Name", Person.NameMaxLength);
        person.Phone = Guard.Optional(PhoneNumber.Normalize(request.Phone), "Phone", Person.PhoneMaxLength);
        person.Note = Guard.Optional(request.Note, "Note", Person.NoteMaxLength);
        person.IsActive = request.IsActive;
        person.IsTrader = request.IsTrader ?? person.IsTrader;
    }

    private static PersonDto ToDto(Person p) => new(p.Id, p.Name, p.Phone, p.Note, p.IsActive, p.IsTrader);

    internal static NotFoundException PersonNotFound(int id) => new("person_not_found", $"Person {id} does not exist.");
}
