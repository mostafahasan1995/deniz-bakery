namespace Gym.Infrastructure.Services;

/// <summary>
/// The sections and cash boxes (A1): the lists, what each box holds (the sum of its movements per currency), its statement,
/// the transfers between boxes and the handovers. A station reads the lists and its workplace from its own copy; there a
/// box's balance is what the shifts say (the last count and what moved since).
/// </summary>
public sealed class CashBoxService(GymDbContext db, GymClock clock)
{
    public const int MaxReportDays = 3700;

    private readonly CashBook book = new(db, clock);

    // Sections

    public async Task<IReadOnlyList<SectionDto>> SectionsAsync(bool includeInactive, CancellationToken ct = default) =>
        (await db.Sections.AsNoTracking().Where(s => includeInactive || s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync(ct))
            .Select(ToDto)
            .ToList();

    public async Task<SectionDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var section = new Section();
        await ApplyAsync(section, request, ct);
        db.Sections.Add(section);
        await db.SaveChangesOrConflictAsync(ct);
        return ToDto(section);
    }

    public async Task<SectionDto> UpdateSectionAsync(int id, SaveSectionRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var section = await db.Sections.FindAsync([id], ct) ?? throw SectionNotFound(id);
        await ApplyAsync(section, request, ct);
        await db.SaveChangesOrConflictAsync(ct);
        return ToDto(section);
    }

    /// <summary>The section, box and warehouse of a PC; without a section the app's own (<paramref name="defaultSectionId"/>).</summary>
    /// <param name="viewerId">The login that asks: without any accounting permission it sees only its own box's balance.</param>
    public async Task<WorkplaceDto> WorkplaceAsync(int? sectionId, int defaultSectionId, int? viewerId = null, CancellationToken ct = default)
    {
        var id = sectionId ?? defaultSectionId;
        var section = await db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? Section.Defaults().FirstOrDefault(s => s.Id == id) // a station that was just updated
            ?? throw SectionNotFound(id);
        var boxId = await book.BoxOfSectionAsync(id, ct);
        var box = await db.CashBoxes.AsNoTracking().FirstOrDefaultAsync(b => b.Id == boxId, ct) ?? CashBox.Defaults().First(b => b.Id == boxId);
        WarehouseDto? warehouse = null;
        if (section.WarehouseId is { } warehouseId && db.Scope != ModelScope.Reception)
        {
            warehouse = (await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == warehouseId, ct)
                         ?? Warehouse.Defaults().FirstOrDefault(w => w.Id == warehouseId)) is { } found
                ? WarehouseService.ToDto(found)
                : null;
        }

        return new WorkplaceDto(
            ToDto(section), (await ToDtosAsync([box], ct, viewerId, defaultSectionId))[0], warehouse,
            IsFirstCount: !await book.WasCountedAsync(boxId, Currency.Usd, ct: ct) && !await book.WasCountedAsync(boxId, Currency.Syp, ct: ct));
    }

    /// <summary>The active staff by name, for whoever works on a box (the handover, a sale on account).</summary>
    public async Task<IReadOnlyList<StaffNameDto>> ColleaguesAsync(CancellationToken ct = default) =>
        await db.Staff.AsNoTracking().Where(s => s.IsActive && s.DeletedAt == null).OrderBy(s => s.FullName).Select(s => new StaffNameDto(s.Id, s.FullName)).ToListAsync(ct);

    // Boxes

    /// <summary>The boxes; <paramref name="viewerId"/> without any accounting permission (who pays expenses or salaries) sees no other's balance.</summary>
    public async Task<IReadOnlyList<CashBoxDto>> BoxesAsync(bool includeInactive, int? viewerId = null, CancellationToken ct = default) =>
        await ToDtosAsync(await db.CashBoxes.AsNoTracking().Where(b => includeInactive || b.IsActive).OrderBy(b => b.Id).ToListAsync(ct), ct, viewerId);

    public async Task<CashBoxDto> CreateBoxAsync(SaveCashBoxRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var box = new CashBox();
        await ApplyAsync(box, request, ct);
        db.CashBoxes.Add(box);
        await db.SaveChangesOrConflictAsync(ct);
        return await GetBoxAsync(box.Id, ct);
    }

    public async Task<CashBoxDto> UpdateBoxAsync(int id, SaveCashBoxRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var box = await db.CashBoxes.FindAsync([id], ct) ?? throw BoxNotFound(id);
        var before = (box.SectionId, box.Kind);
        await ApplyAsync(box, request, ct);
        await db.SaveChangesOrConflictAsync(ct);
        if (before != (box.SectionId, box.Kind))
        {
            // The stations get what moves in a section's drawer also between shifts: the older rows get a new change version.
            await db.Database.ExecuteSqlAsync($"UPDATE cash_movements SET amount = amount WHERE cash_box_id = {id} AND shift_id IS NULL", ct);
        }

        await transaction.CommitAsync(ct);
        return await GetBoxAsync(id, ct);
    }

    /// <summary>
    /// What the box had before its first movement; typed again, the earlier opening balance is taken back. A count made since
    /// then stays what it is: the correction changes the difference it found, not what the box holds.
    /// </summary>
    public async Task<CashBoxDto> SetOpeningBalanceAsync(int id, SetOpeningBalanceRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var amounts = CashBook.Check(request.Amount, "Opening balance");
        var day = request.Date ?? clock.Today;
        await using var transaction = await Transactions.BeginAsync(db, ct);
        await book.FindBoxAsync(id, ct);
        var before = await db.CashMovements.AsNoTracking()
            .Where(m => m.CashBoxId == id && m.Type == CashMovementType.OpeningBalance && m.ReversesId == null && !db.CashMovements.Any(r => r.ReversesId == m.Id))
            .Select(m => new { m.Day, m.Currency, m.At })
            .ToListAsync(ct);
        await MonthGuard.EnsureOpenAsync(db, ct, [day, .. before.Select(m => m.Day)]);
        var firstCount = await book.NextCountAsync(id, DateTime.UnixEpoch, ct: ct);
        await book.ReverseAsync(db.CashMovements.Where(m => m.CashBoxId == id && m.Type == CashMovementType.OpeningBalance), staffId, "New opening balance", onItsDay: true, ct);
        foreach (var currency in CashBook.Currencies.Where(c => amounts.In(c) != 0))
        {
            var since = before.Where(m => m.Currency == currency).Select(m => (DateTime?)m.At).Max() ?? firstCount?.At ?? clock.UtcNow;
            await book.AddOpeningAsync(id, currency, amounts.In(currency), staffId, day, Guard.Optional(request.Note, "Note", CashMovement.NoteMaxLength), since, ct);
        }

        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetBoxAsync(id, ct);
    }

    /// <summary>The box over local days (both included): opening + in − out = closing, with every movement, oldest first.</summary>
    public async Task<CashBoxStatementDto> StatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        HrService.CheckRange(from, to, MaxReportDays);
        var box = await GetBoxAsync(id, ct);
        var opening = CurrencyAmounts.Sum((await db.CashMovements.AsNoTracking()
                .Where(m => m.CashBoxId == id && m.Day < from)
                .GroupBy(m => m.Currency)
                .Select(g => new { Currency = g.Key, Amount = g.Sum(m => m.Amount) })
                .ToListAsync(ct))
            .Select(b => (b.Currency, b.Amount)));
        var rows = await db.CashMovements.AsNoTracking()
            .Where(m => m.CashBoxId == id && m.Day >= from && m.Day <= to)
            .OrderBy(m => m.Day).ThenBy(m => m.At).ThenBy(m => m.Id)
            .ToListAsync(ct);
        var movements = await new CashLogService(db, clock).ToDtosAsync(rows, ct);
        var into = CurrencyAmounts.Sum(rows.Where(m => m.Amount > 0).Select(m => (m.Currency, m.Amount)));
        var outOf = CurrencyAmounts.Sum(rows.Where(m => m.Amount < 0).Select(m => (m.Currency, -m.Amount)));
        return new CashBoxStatementDto(box, from, to, opening, into, outOf, opening.Plus(into).Minus(outOf), movements, CashLogRules.Kinds(movements));
    }

    // Transfers

    public async Task<IReadOnlyList<CashTransferDto>> TransfersAsync(DateOnly from, DateOnly to, int? cashBoxId, CancellationToken ct = default) =>
        await ToDtosAsync(
            db.CashTransfers.AsNoTracking()
                .Where(t => t.Date >= from && t.Date <= to && (cashBoxId == null || t.FromBoxId == cashBoxId || t.ToBoxId == cashBoxId))
                .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id),
            ct);

    /// <summary>Money from one box to another: two movements. Never automatic, never blocked for the balance (a warning).</summary>
    public async Task<AccountingResult<CashTransferDto>> TransferAsync(CreateCashTransferRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        if (await Requests.FirstAsync<CashTransfer>(db, request.RequestId, ct) is { } first)
        {
            var made = await GetTransferAsync(first, ct);
            return new AccountingResult<CashTransferDto>(made, await book.WarningsAsync(made.FromBoxId, made.Currency, ct));
        }

        var source = await book.FindBoxAsync(request.FromBoxId, ct);
        var target = await book.FindBoxAsync(request.ToBoxId, ct);
        if (source.Id == target.Id)
        {
            throw new DomainException("same_cash_box", "Choose two different boxes.");
        }

        var amount = CashBook.CheckPositive(request.Amount, request.Currency, "Amount");
        var day = request.Date ?? clock.Today;
        await MonthGuard.EnsureOpenAsync(db, ct, day);
        var transfer = new CashTransfer
        {
            RequestId = request.RequestId,
            Number = await DocumentNumbers.NextAsync(db, DocumentNumbers.CashTransfers, db.CashTransfers.Select(t => t.Number), ct),
            Date = day,
            At = clock.UtcNow,
            FromBoxId = source.Id,
            ToBoxId = target.Id,
            Currency = request.Currency,
            Amount = amount,
            Note = Guard.Optional(request.Note, "Note", CashMovement.NoteMaxLength),
            CreatedById = staffId,
        };
        db.CashTransfers.Add(transfer);
        await db.SaveChangesOrConflictAsync(ct);
        foreach (var (box, type, signed) in new[] { (source.Id, CashMovementType.TransferOut, -amount), (target.Id, CashMovementType.TransferIn, amount) })
        {
            var movement = await book.AddAsync(box, type, request.Currency, signed, staffId, day, note: transfer.Note, ct: ct);
            movement.TransferId = transfer.Id;
            movement.Number = transfer.Number;
        }

        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return new AccountingResult<CashTransferDto>(await GetTransferAsync(transfer.Id, ct), await book.WarningsAsync(source.Id, request.Currency, ct));
    }

    public async Task<CashTransferDto> CancelTransferAsync(int id, CancelRequest request, int staffId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await Transactions.BeginAsync(db, ct);
        var transfer = await db.CashTransfers.FindAsync([id], ct) ?? throw new NotFoundException("cash_transfer_not_found", $"Transfer {id} does not exist.");
        await MonthGuard.EnsureOpenAsync(db, ct, transfer.Date, clock.Today);
        CancelRules.Cancel(transfer, request.Reason, staffId, clock.UtcNow);
        await book.ReverseAsync(db.CashMovements.Where(m => m.TransferId == id), staffId, transfer.CancelReason!, ct: ct);
        await db.SaveChangesOrConflictAsync(ct);
        await transaction.CommitAsync(ct);
        return await GetTransferAsync(id, ct);
    }

    // Handovers

    /// <summary>The shifts closed in the days that gave the box to someone else, newest first, with their count.</summary>
    public async Task<IReadOnlyList<HandoverDto>> HandoversAsync(DateOnly from, DateOnly to, int? cashBoxId, ShiftService shifts, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(shifts);
        var (start, end) = clock.UtcRange(from, to);
        var ids = await db.Shifts.AsNoTracking()
            .Where(s => s.HandedToId != null && s.CashBoxId != null && s.ClosedAt >= start && s.ClosedAt < end && (cashBoxId == null || s.CashBoxId == cashBoxId))
            .OrderByDescending(s => s.ClosedAt).ThenByDescending(s => s.Id)
            .Take(1000)
            .Select(s => s.Id)
            .ToListAsync(ct);
        var boxes = await db.CashBoxes.AsNoTracking().ToDictionaryAsync(b => b.Id, ct);
        var result = new List<HandoverDto>(ids.Count);
        foreach (var id in ids)
        {
            var summary = await shifts.GetSummaryAsync(id, 0, isAdmin: true, ct);
            var shift = summary.Shift;
            var box = boxes[shift.CashBoxId!.Value];
            result.Add(new HandoverDto(
                id, shift.ClosedAt!.Value, shift.Station, box.Id, box.NameEn, box.NameAr, shift.CashierId, shift.CashierName, shift.HandedToId!.Value, shift.HandedTo ?? "",
                summary.Cash!.Expected, summary.Cash.Counted, summary.Cash.Difference, shift.StockCountId, shift.Note));
        }

        return result;
    }

    // Plumbing

    public async Task<CashBoxDto> GetBoxAsync(int id, CancellationToken ct = default) => (await ToDtosAsync([await book.FindBoxAsync(id, ct)], ct))[0];

    private async Task<List<CashBoxDto>> ToDtosAsync(IReadOnlyList<CashBox> boxes, CancellationToken ct, int? viewerId = null, int? viewerSectionId = null)
    {
        var limited = viewerId is { } login && !await book.HasAccountingAsync(login, ct);
        var ownSection = limited ? await db.Staff.AsNoTracking().Where(s => s.Id == viewerId).Select(s => s.SectionId).FirstOrDefaultAsync(ct) : null;
        var working = limited
            ? await db.Shifts.AsNoTracking().Where(s => s.CashierId == viewerId && s.ClosedAt == null).Select(s => s.CashBoxId).ToListAsync(ct)
            : [];
        bool Hidden(CashBox box) =>
            limited && !(box.SectionId is { } section && (section == viewerSectionId || section == ownSection)) && box.HolderId != viewerId && !working.Contains(box.Id);
        var names = await StaffNamesAsync(ct);
        var open = (await db.Shifts.AsNoTracking()
                .Where(s => s.ClosedAt == null && s.CashBoxId != null)
                .OrderByDescending(s => s.OpenedAt)
                .ToListAsync(ct))
            .GroupBy(s => s.CashBoxId!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        var balances = db.Scope != ModelScope.Server
            ? new Dictionary<int, CurrencyAmounts>()
            : (await db.CashMovements.AsNoTracking()
                .GroupBy(m => new { m.CashBoxId, m.Currency })
                .Select(g => new { g.Key.CashBoxId, g.Key.Currency, Amount = g.Sum(m => m.Amount) })
                .ToListAsync(ct))
            .GroupBy(b => b.CashBoxId)
            .ToDictionary(g => g.Key, g => CurrencyAmounts.Sum(g.Select(b => (b.Currency, b.Amount))));
        var result = new List<CashBoxDto>(boxes.Count);
        foreach (var box in boxes)
        {
            var shift = open.GetValueOrDefault(box.Id);
            var hidden = Hidden(box);
            var last = hidden ? null : await LastCountAsync(box.Id, names, ct);
            var balance = hidden ? CurrencyAmounts.Zero
                : db.Scope == ModelScope.Server ? balances.GetValueOrDefault(box.Id, CurrencyAmounts.Zero)
                : await book.BalanceAtAsync(box.Id, clock.UtcNow, ct: ct);
            result.Add(new CashBoxDto(
                box.Id, box.Code, box.NameEn, box.NameAr, box.Kind, box.SectionId, box.HolderId, box.HolderId is { } holder ? names.GetValueOrDefault(holder) : null, box.IsActive,
                balance, shift?.Id, shift is null ? null : names.GetValueOrDefault(shift.CashierId), last, hidden));
        }

        return result;
    }

    /// <summary>The newer one of the last counted close and the last time the box was counted and emptied (then: what stayed in it).</summary>
    private async Task<CashBoxCountDto?> LastCountAsync(int boxId, IReadOnlyDictionary<int, string> names, CancellationToken ct)
    {
        var closed = await book.LastCountAsync(boxId, ct);
        return await book.LastCollectionAsync(boxId, ct) is { } emptied && !(closed?.ClosedAt > emptied.At)
            ? new CashBoxCountDto(emptied.At, names.GetValueOrDefault(emptied.StaffId, ""), emptied.Left)
            : closed is null ? null
            : new CashBoxCountDto(closed.ClosedAt!.Value, names.GetValueOrDefault(closed.CashierId, ""), CashBook.Counted(closed)!);
    }

    private async Task<CashTransferDto> GetTransferAsync(int id, CancellationToken ct) =>
        (await ToDtosAsync(db.CashTransfers.AsNoTracking().Where(t => t.Id == id), ct)).Single();

    private async Task<List<CashTransferDto>> ToDtosAsync(IQueryable<CashTransfer> query, CancellationToken ct)
    {
        var rows = await query.Take(2000).ToListAsync(ct);
        var names = await StaffNamesAsync(ct);
        var boxes = await db.CashBoxes.AsNoTracking().ToDictionaryAsync(b => b.Id, ct);
        return rows
            .Select(t => new CashTransferDto(
                t.Id, t.Number, t.Date, t.At, t.FromBoxId, boxes[t.FromBoxId].NameEn, boxes[t.FromBoxId].NameAr, t.ToBoxId, boxes[t.ToBoxId].NameEn, boxes[t.ToBoxId].NameAr,
                t.Currency, t.Amount, t.Note, names.GetValueOrDefault(t.CreatedById, ""), Cancelled(t, names)))
            .ToList();
    }

    internal static CancelledDto? Cancelled(ICancellable record, IReadOnlyDictionary<int, string> names) =>
        record.CancelledAt is { } at ? new CancelledDto(at, names.GetValueOrDefault(record.CancelledById ?? 0, ""), record.CancelReason ?? "") : null;

    private Task<Dictionary<int, string>> StaffNamesAsync(CancellationToken ct) => db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);

    private async Task ApplyAsync(Section section, SaveSectionRequest request, CancellationToken ct)
    {
        section.NameEn = Guard.Required(request.NameEn, "Name (English)", Section.NameMaxLength);
        section.NameAr = Guard.Required(request.NameAr, "Name (Arabic)", Section.NameMaxLength);
        if (request.WarehouseId is { } warehouse && !await db.Warehouses.AnyAsync(w => w.Id == warehouse, ct))
        {
            throw new NotFoundException("warehouse_not_found", $"Warehouse {warehouse} does not exist.");
        }

        section.WarehouseId = request.WarehouseId;
        section.SortOrder = request.SortOrder;
        section.IsActive = request.IsActive;
    }

    private async Task ApplyAsync(CashBox box, SaveCashBoxRequest request, CancellationToken ct)
    {
        box.NameEn = Guard.Required(request.NameEn, "Name (English)", Section.NameMaxLength);
        box.NameAr = Guard.Required(request.NameAr, "Name (Arabic)", Section.NameMaxLength);
        box.Kind = Guard.Defined(request.Kind, "Kind");
        if (request.SectionId is { } section && !await db.Sections.AnyAsync(s => s.Id == section, ct))
        {
            throw SectionNotFound(section);
        }

        if (request.HolderId is { } holder && !await db.Staff.AnyAsync(s => s.Id == holder, ct))
        {
            throw new NotFoundException("staff_not_found", $"Staff member {holder} does not exist.");
        }

        box.SectionId = request.SectionId;
        box.HolderId = request.HolderId;
        box.IsActive = request.IsActive;
    }

    private static SectionDto ToDto(Section s) => new(s.Id, s.Code, s.NameEn, s.NameAr, s.WarehouseId, s.SortOrder, s.IsActive);

    internal static NotFoundException SectionNotFound(int id) => new("section_not_found", $"Section {id} does not exist.");

    private static NotFoundException BoxNotFound(int id) => new("cash_box_not_found", $"Cash box {id} does not exist.");
}
