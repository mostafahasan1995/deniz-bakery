using System.Globalization;

namespace Gym.Infrastructure.Services;

/// <summary>
/// The full log of the boxes (A2): every movement with what it was for (the items of a sale, the member and plan of a
/// payment, the party of a voucher, the other box of a transfer), of all boxes together or filtered. Server only.
/// </summary>
public sealed class CashLogService(GymDbContext db, GymClock clock)
{
    /// <summary>
    /// The movements of the days (both included), oldest first. The transfers between boxes are summed apart. An opening and a
    /// closing balance only when nothing but the box is filtered.
    /// </summary>
    public async Task<CashLogDto> LogAsync(
        DateOnly from, DateOnly to, int? cashBoxId, CashMovementType? type, int? staffId, string? text, CancellationToken ct = default)
    {
        HrService.CheckRange(from, to, CashBoxService.MaxReportDays);
        var service = new CashBoxService(db, clock);
        var boxes = cashBoxId is { } id ? [await service.GetBoxAsync(id, ct)] : await service.BoxesAsync(includeInactive: true, ct: ct);
        var own = db.CashMovements.AsNoTracking().Where(m => cashBoxId == null || m.CashBoxId == cashBoxId);
        CurrencyAmounts? opening = null;
        if (type is null && staffId is null && string.IsNullOrWhiteSpace(text))
        {
            opening = CurrencyAmounts.Sum((await own
                    .Where(m => m.Day < from)
                    .GroupBy(m => m.Currency)
                    .Select(g => new { Currency = g.Key, Amount = g.Sum(m => m.Amount) })
                    .ToListAsync(ct))
                .Select(b => (b.Currency, b.Amount)));
        }

        var transfers = type is { } kind && CashLogRules.IsTransfer(kind);
        var rows = await own
            .Where(m => m.Day >= from && m.Day <= to && (staffId == null || m.StaffId == staffId)
                        && (type == null || m.Type == type || (transfers && (m.Type == CashMovementType.TransferIn || m.Type == CashMovementType.TransferOut))))
            .OrderBy(m => m.Day).ThenBy(m => m.At).ThenBy(m => m.Id)
            .ToListAsync(ct);
        var movements = (await ToDtosAsync(rows, ct)).Where(m => CashLogRules.Matches(m, type, staffId, text)).ToList();
        return CashLogRules.Of(from, to, boxes, movements, opening);
    }

    /// <summary>The rows as shown, each with its detail.</summary>
    internal async Task<List<CashMovementDto>> ToDtosAsync(IReadOnlyList<CashMovement> rows, CancellationToken ct)
    {
        var names = await db.Staff.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.FullName, ct);
        var sources = await SourcesAsync(rows, ct);
        return rows
            .Select(m =>
            {
                var detail = sources.DetailOf(m);
                return new CashMovementDto(
                    m.Id, m.CashBoxId, m.Day, m.At, m.Type, m.Currency, m.Amount, m.ExchangeRate, names.GetValueOrDefault(m.StaffId, ""),
                    m.Note ?? (m.SubscriptionId is not null ? detail?.Party : null), m.Number, m.ShiftId, m.SaleId, m.SubscriptionId, m.VoucherId,
                    m.TransferId, m.ExpenseId, m.PayrollRunId, m.RefundId, m.ReversesId, m.AdjustsId, detail, m.CollectionId, m.StaffId);
            })
            .ToList();
    }

    /// <summary>Everything the rows point to, read once per kind.</summary>
    private async Task<Sources> SourcesAsync(IReadOnlyList<CashMovement> rows, CancellationToken ct)
    {
        List<T> Ids<T>(Func<CashMovement, T?> id)
            where T : struct => rows.Select(id).OfType<T>().Distinct().ToList();

        var result = new Sources();
        if (Ids(m => m.RefundId) is { Count: > 0 } refunds)
        {
            var given = await db.Refunds.AsNoTracking().Where(r => refunds.Contains(r.Id)).Select(r => new { r.Id, r.SaleId, r.SubscriptionId }).ToListAsync(ct);
            var goods = await db.Set<RefundLine>().AsNoTracking()
                .Where(l => refunds.Contains(l.RefundId))
                .OrderBy(l => l.Id)
                .Select(l => new { l.RefundId, l.SaleLineId, l.Product!.NameEn, l.Product.NameAr, l.Quantity })
                .ToListAsync(ct);
            var lineIds = goods.Select(l => l.SaleLineId).OfType<long>().Distinct().ToList();
            var sold = (await SalesService.SoldLinesAsync(db.SaleLines.Where(l => lineIds.Contains(l.Id)), ct)).ToDictionary(l => l.Line.LineId, l => l.Line);
            var lines = goods.ToLookup(l => l.RefundId, l => l.SaleLineId is { } id && sold.TryGetValue(id, out var line)
                ? (line.NameEn, line.NameAr, l.Quantity)
                : (l.NameEn, l.NameAr, l.Quantity));
            var refunded = given.Select(r => r.SaleId).OfType<long>().Distinct().ToList();
            result.SaleNumbers = await db.Sales.AsNoTracking().Where(s => refunded.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Number, ct);
            foreach (var refund in given)
            {
                result.Refunds[refund.Id] = (refund.SaleId, refund.SubscriptionId, CashLogRules.Items(lines[refund.Id]));
            }
        }

        if (Ids(m => m.RefundId is null ? m.SaleId : null) is { Count: > 0 } sales)
        {
            result.Sales = (await SalesService.SoldLinesAsync(db.SaleLines.Where(l => sales.Contains(l.SaleId)), ct))
                .GroupBy(l => l.SaleId)
                .ToDictionary(g => g.Key, g => CashLogRules.Items(g.Select(l => (l.Line.NameEn, l.Line.NameAr, l.Line.Quantity))));
        }

        if (Ids(m => m.SubscriptionId) is { Count: > 0 } payments)
        {
            result.Payments = (await db.Subscriptions.AsNoTracking()
                    .Where(s => payments.Contains(s.Id))
                    .Select(s => new
                    {
                        s.Id, s.Kind, s.Days, s.Months, s.Member!.FirstName, s.Member.FatherName, s.Member.LastName,
                        TrainerFirst = s.Member.PrivateTrainer!.FirstName, TrainerFather = s.Member.PrivateTrainer.FatherName, TrainerLast = s.Member.PrivateTrainer.LastName,
                    })
                    .ToListAsync(ct))
                .ToDictionary(s => s.Id, s =>
                {
                    var trainer = s.Kind == SubscriptionKind.PrivateTraining ? Member.JoinNames(s.TrainerFirst, s.TrainerFather, s.TrainerLast) : "";
                    var plan = CashLogRules.Plan(s.Days, s.Months);
                    return (Member.JoinNames(s.FirstName, s.FatherName, s.LastName), trainer.Length > 0 ? trainer : plan.En, trainer.Length > 0 ? trainer : plan.Ar);
                });
        }

        if (Ids(m => m.VoucherId) is { Count: > 0 } vouchers)
        {
            result.Vouchers = await db.Vouchers.AsNoTracking()
                .Where(v => vouchers.Contains(v.Id))
                .Select(v => new { v.Id, v.PartyName, v.Purpose, SaleNumber = db.Sales.Where(s => s.Id == v.SaleId).Select(s => (long?)s.Number).FirstOrDefault() })
                .ToDictionaryAsync(v => v.Id, v => (v.PartyName, v.Purpose, v.SaleNumber), ct);
        }

        if (Ids(m => m.ExpenseId) is { Count: > 0 } expenses)
        {
            result.Expenses = await db.Expenses.AsNoTracking()
                .Where(x => expenses.Contains(x.Id))
                .Select(x => new { x.Id, x.Category!.NameEn, x.Category.NameAr })
                .ToDictionaryAsync(x => x.Id, x => (x.NameEn, x.NameAr), ct);
        }

        if (Ids(m => m.PayrollRunId) is { Count: > 0 } payrolls)
        {
            result.Payrolls = await db.PayrollRuns.AsNoTracking()
                .Where(p => payrolls.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => string.Create(CultureInfo.InvariantCulture, $"{p.Month:D2}/{p.Year}"), ct);
            foreach (var p in await db.CancelledPayrolls.AsNoTracking().Where(p => payrolls.Contains(p.RunId)).Select(p => new { p.RunId, p.Year, p.Month }).ToListAsync(ct))
            {
                result.Payrolls[p.RunId] = string.Create(CultureInfo.InvariantCulture, $"{p.Month:D2}/{p.Year}");
            }
        }

        if (Ids(m => m.TransferId) is { Count: > 0 } transfers)
        {
            result.Transfers = await db.CashTransfers.AsNoTracking()
                .Where(t => transfers.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => (t.FromBoxId, t.ToBoxId), ct);
        }

        var emptied = rows.Where(m => CashLogRules.IsTransfer(m.Type)).Select(m => m.CollectionId).OfType<int>().Distinct().ToList();
        if (emptied.Count > 0)
        {
            // Also the sides in the boxes the filter left out.
            result.Collections = (await db.CashMovements.AsNoTracking()
                    .Where(m => m.CollectionId != null && emptied.Contains(m.CollectionId.Value)
                                && (m.Type == CashMovementType.TransferIn || m.Type == CashMovementType.TransferOut))
                    .ToListAsync(ct))
                .ToLookup(m => m.CollectionId!.Value);
        }

        if (result.Transfers.Count > 0 || emptied.Count > 0)
        {
            result.Boxes = await db.CashBoxes.AsNoTracking().ToDictionaryAsync(b => b.Id, b => (b.NameEn, b.NameAr), ct);
        }

        return result;
    }

    private sealed class Sources
    {
        public Dictionary<int, (long? SaleId, int? SubscriptionId, (string? En, string? Ar) Items)> Refunds { get; } = [];

        public Dictionary<long, (string? En, string? Ar)> Sales { get; set; } = [];

        public Dictionary<int, (string Member, string En, string Ar)> Payments { get; set; } = [];

        public Dictionary<int, (string Party, VoucherPurpose Purpose, long? SaleNumber)> Vouchers { get; set; } = [];

        public Dictionary<long, (string En, string Ar)> Expenses { get; set; } = [];

        public Dictionary<int, string> Payrolls { get; set; } = [];

        public Dictionary<int, (int From, int To)> Transfers { get; set; } = [];

        public ILookup<int, CashMovement> Collections { get; set; } = Array.Empty<CashMovement>().ToLookup(m => m.CashBoxId);

        public Dictionary<int, (string En, string Ar)> Boxes { get; set; } = [];

        public Dictionary<long, long> SaleNumbers { get; set; } = [];

        public CashMovementDetailDto? DetailOf(CashMovement m)
        {
            if (m.RefundId is { } refundId && Refunds.TryGetValue(refundId, out var refund))
            {
                return refund.SubscriptionId is { } paid && Payments.TryGetValue(paid, out var of)
                    ? new CashMovementDetailDto(of.Member, of.En, of.Ar)
                    : new CashMovementDetailDto(SubjectEn: refund.Items.En, SubjectAr: refund.Items.Ar, SaleNumber: refund.SaleId is { } sale ? SaleNumbers.GetValueOrDefault(sale) : null);
            }

            if (m.SaleId is { } saleId)
            {
                return Sales.TryGetValue(saleId, out var items) ? new CashMovementDetailDto(SubjectEn: items.En, SubjectAr: items.Ar) : null;
            }

            if (m.SubscriptionId is { } paymentId)
            {
                return Payments.TryGetValue(paymentId, out var payment) ? new CashMovementDetailDto(payment.Member, payment.En, payment.Ar) : null;
            }

            (string En, string Ar)? category = m.ExpenseId is { } expenseId && Expenses.TryGetValue(expenseId, out var spent) ? spent : null;
            if (m.VoucherId is { } voucherId && Vouchers.TryGetValue(voucherId, out var voucher))
            {
                return new CashMovementDetailDto(string.IsNullOrEmpty(voucher.Party) ? null : voucher.Party, category?.En, category?.Ar, voucher.Purpose, voucher.SaleNumber);
            }

            if (category is { } own)
            {
                return new CashMovementDetailDto(SubjectEn: own.En, SubjectAr: own.Ar);
            }

            if (m.PayrollRunId is { } runId)
            {
                return Payrolls.TryGetValue(runId, out var month) ? new CashMovementDetailDto(SubjectEn: month, SubjectAr: month) : null;
            }

            return OtherBox(m) is { } other && Boxes.TryGetValue(other, out var box) ? new CashMovementDetailDto(SubjectEn: box.En, SubjectAr: box.Ar) : null;
        }

        /// <summary>The box on the other side of a transfer, or of what a collection took.</summary>
        private int? OtherBox(CashMovement m)
        {
            if (m.TransferId is { } id && Transfers.TryGetValue(id, out var transfer))
            {
                return transfer.From == m.CashBoxId ? transfer.To : transfer.From;
            }

            // The two sides of what was taken from a box are recorded one after the other.
            return m.CollectionId is not { } collection || !CashLogRules.IsTransfer(m.Type)
                ? null
                : Collections[collection]
                    .Where(x => x.Currency == m.Currency && x.Amount == -m.Amount && x.CashBoxId != m.CashBoxId && (x.ReversesId == null) == (m.ReversesId == null))
                    .MinBy(x => Math.Abs(x.Id - m.Id))?.CashBoxId;
        }
    }
}
