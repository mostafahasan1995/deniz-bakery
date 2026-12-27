namespace Gym.Infrastructure.Services;

/// <summary>
/// Emptying the boxes (A2, "تفريغ الصناديق"): management counts the chosen boxes and takes what it wants into one box, all as
/// one record with its own number. A line with a typed count is a count of its box, with the rules of every count
/// (<see cref="CashBook"/>): counted − balance is a visible difference (the opening balance the first time ever), and a
/// movement made before it that arrives later does not change what was counted. Without a typed count nobody knows what is
/// in the drawer: no difference, and such a movement still changes the balance. What is taken is a transfer. An open shift stays open. Server only.
/// </summary>
public sealed class CashCollectionService(GymDbContext db, GymClock clock)
{
    private readonly CashBook book = new(db, clock);

    public async Task<IReadOnlyList<CashCollectionDto>> ListAsync(DateOnly from, DateOnly to, int? cashBoxId, CancellationToken ct = default) =>
        await ToDtosAsync(
            db.CashCollections.AsNoTracking()
                .Where(c => c.Date >= from && c.Date <= to && (cashBoxId == null || c.ToBoxId == cashBoxId || c.Lines.Any(l => l.CashBoxId == cashBoxId)))
                .OrderByDescending(c => c.Id)
                .Take(2000),
            ct);

    public async Task<CashCollectionDto> GetAsync(int id, CancellationToken ct = default) =>
        (await ToDtosAsync(db.CashCollections.AsNoTracking().Where(c => c.Id == id), ct)).SingleOrDefault() ?? throw CollectionNotFound(id);

    public async Task<AccountingResult<CashCollectionDto>> CreateAsync(CreateCashCollectionRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Lines is null || request.Lines.Count == 0 || request.Lines.Any(l => l is null))
        {
            throw new DomainException("empty_collection", "Choose at least one box.");
        }

        var boxIds = request.Lines.Select(l => l.CashBoxId).ToList();
        if (boxIds.Distinct().Count() != boxIds.Count)
        {
            throw new DomainException("validation", "A box is in the list twice.");
        }

        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<CashCollection>(db, request.RequestId, ct) is { } first)
        {
            return new AccountingResult<CashCollectionDto>(await GetAsync(first, ct), []);
        }

        var target = await book.FindBoxAsync(request.ToBoxId ?? AccountingIds.MainBox, ct);
        var taker = request.TakenById ?? staffId;
        if (!await db.Staff.AnyAsync(s => s.Id == taker, ct))
        {
            throw new NotFoundException("staff_not_found", $"Staff member {taker} does not exist.");
        }

        foreach (var id in boxIds)
        {
            await book.FindBoxAsync(id, ct);
        }

        var number = await DocumentNumbers.NextAsync(db, DocumentNumbers.CashCollections, db.CashCollections.Select(c => c.Number), ct);

        // Counts of a box run one after the other and wait for the movements being saved; always in the same order.
        foreach (var id in boxIds.Append(target.Id).Distinct().Order())
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM cash_boxes WHERE id = {id} FOR NO KEY UPDATE", ct);
        }

        var today = clock.Today;
        await MonthGuard.EnsureOpenAsync(db, ct, today);
        var collection = new CashCollection
        {
            RequestId = request.RequestId,
            Number = number,
            Date = today,
            At = clock.UtcNow,
            ToBoxId = target.Id,
            TakenById = taker,
            Note = Guard.Optional(request.Note, "Note", CashMovement.NoteMaxLength),
            CreatedById = staffId,
        };
        var movements = new List<(int BoxId, CashMovementType Type, Currency Currency, decimal Amount)>();
        foreach (var line in request.Lines)
        {
            var balance = await book.BalanceAsync(line.CashBoxId, ct);
            var counted = line.Counted is { } typed ? CashBook.Check(typed, "The counted cash") : balance;
            var taken = line.Taken is { } wanted ? CashBook.Check(wanted, "The amount taken")
                : line.CashBoxId == target.Id ? CurrencyAmounts.Zero
                : new CurrencyAmounts(Math.Max(0, counted.Usd), Math.Max(0, counted.Syp));
            if (line.CashBoxId == target.Id && !taken.IsZero)
            {
                throw new DomainException("same_cash_box", "Nothing can be taken from the box that receives.");
            }

            var shift = await db.Shifts.AsNoTracking()
                .Where(s => s.CashBoxId == line.CashBoxId)
                .OrderByDescending(s => s.ClosedAt == null).ThenByDescending(s => s.ClosedAt).ThenByDescending(s => s.OpenedAt)
                .Select(s => new { s.Id, s.CashierId, s.ClosedAt })
                .FirstOrDefaultAsync(ct);
            collection.Lines.Add(new CashCollectionLine
            {
                CashBoxId = line.CashBoxId,
                BalanceUsd = balance.Usd,
                BalanceSyp = balance.Syp,
                WasCounted = line.Counted is not null,
                CountedUsd = counted.Usd,
                CountedSyp = counted.Syp,
                TakenUsd = taken.Usd,
                TakenSyp = taken.Syp,
                StaffId = shift?.CashierId,
                ShiftId = shift is { ClosedAt: null } ? shift.Id : null,
            });
            var difference = counted.Minus(balance);
            foreach (var currency in CashBook.Currencies)
            {
                if (difference.In(currency) != 0)
                {
                    // Like every count: the first one ever says what the box had from the beginning.
                    var type = await book.WasCountedAsync(line.CashBoxId, currency, ct: ct) ? CashMovementType.CountDifference : CashMovementType.OpeningBalance;
                    movements.Add((line.CashBoxId, type, currency, difference.In(currency)));
                }

                if (taken.In(currency) != 0)
                {
                    movements.Add((line.CashBoxId, CashMovementType.TransferOut, currency, -taken.In(currency)));
                    movements.Add((target.Id, CashMovementType.TransferIn, currency, taken.In(currency)));
                }
            }
        }

        db.CashCollections.Add(collection);
        await db.SaveChangesOrConflictAsync(ct);
        foreach (var (boxId, type, currency, amount) in movements)
        {
            var movement = await book.AddAsync(boxId, type, currency, amount, staffId, today, note: collection.Note, at: collection.At, ct: ct);
            movement.CollectionId = collection.Id;
            movement.Number = collection.Number;
            await db.SaveChangesOrConflictAsync(ct); // one by one: the two sides of an amount keep their order
        }

        await transaction.CommitAsync(ct);
        var warnings = new List<AccountingWarningDto>();
        foreach (var (boxId, type, currency, _) in movements)
        {
            if (type == CashMovementType.TransferOut)
            {
                warnings.AddRange(await book.WarningsAsync(boxId, currency, ct));
            }
        }

        return new AccountingResult<CashCollectionDto>(await GetAsync(collection.Id, ct), warnings);
    }

    /// <summary>Takes everything back: the differences and what was taken. The boxes were then not counted at that time.</summary>
    public async Task<CashCollectionDto> CancelAsync(int id, CancelRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var collection = await db.CashCollections.FindAsync([id], ct) ?? throw CollectionNotFound(id);
        await MonthGuard.EnsureOpenAsync(db, ct, collection.Date, clock.Today);
        CancelRules.Cancel(collection, request.Reason, staffId, clock.UtcNow);
        await book.ReverseAsync(db.CashMovements.Where(m => m.CollectionId == id), staffId, collection.CancelReason!, ct: ct);
        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<List<CashCollectionDto>> ToDtosAsync(IQueryable<CashCollection> query, CancellationToken ct)
    {
        var rows = await query.Include(c => c.Lines).ToListAsync(ct);
        var names = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        var boxes = await db.CashBoxes.AsNoTracking().ToDictionaryAsync(b => b.Id, ct);
        return rows
            .Select(c => new CashCollectionDto(
                c.Id, c.Number, c.Date, c.At, c.ToBoxId, boxes[c.ToBoxId].NameEn, boxes[c.ToBoxId].NameAr, c.TakenById, names.GetValueOrDefault(c.TakenById, ""), c.Note,
                names.GetValueOrDefault(c.CreatedById, ""),
                c.Lines.OrderBy(l => l.Id)
                    .Select(l => new CashCollectionLineDto(
                        l.CashBoxId, boxes[l.CashBoxId].NameEn, boxes[l.CashBoxId].NameAr, new CurrencyAmounts(l.BalanceUsd, l.BalanceSyp),
                        new CurrencyAmounts(l.CountedUsd, l.CountedSyp), new CurrencyAmounts(l.TakenUsd, l.TakenSyp), l.StaffId,
                        l.StaffId is { } person ? names.GetValueOrDefault(person) : null, l.ShiftId, l.WasCounted))
                    .ToList(),
                CashBoxService.Cancelled(c, names)))
            .ToList();
    }

    private static NotFoundException CollectionNotFound(int id) => new("cash_collection_not_found", $"Collection {id} does not exist.");
}
