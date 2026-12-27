namespace Gym.Contracts;

// Accounting (A2, docs/PLAN.md "Accounting (A2)"): what every amount of a box was for, and the boxes emptied into the main one.

/// <summary>
/// What a cash movement was for, to show next to its kind and number. <see cref="Party"/>: the member, supplier, debtor or
/// other person. <see cref="SubjectEn"/>/<see cref="SubjectAr"/>: a sale's items ("Water x2, Coffee x1"), a membership's plan
/// ("30 days"), the trainer of a private training payment (its months when the payer is the trainer), the expense category, the
/// other box of a transfer, the payroll's month.
/// <see cref="Purpose"/>: a voucher's. <see cref="SaleNumber"/>: the receipt a refund or a debt payment belongs to.
/// </summary>
public sealed record CashMovementDetailDto(
    string? Party = null, string? SubjectEn = null, string? SubjectAr = null, VoucherPurpose? Purpose = null, long? SaleNumber = null);

/// <summary>What came in and went out for one kind of operation, per currency (both positive).</summary>
public sealed record CashKindTotalDto(CashMovementType Type, CurrencyAmounts In, CurrencyAmounts Out, int Count);

/// <summary>
/// The movements of all boxes together, or of the ones the filter leaves, over local days (oldest first).
/// <see cref="In"/> and <see cref="Out"/> are without the transfers between boxes, which only move money from one box to
/// another: those are in <see cref="TransfersIn"/> and <see cref="TransfersOut"/>. <see cref="Kinds"/>: the totals per kind
/// (the transfers have their own lines). <see cref="Opening"/> and <see cref="Closing"/> only without a filter by kind,
/// employee or text: opening + in − out + transfers in − transfers out = closing. <see cref="Boxes"/>: the boxes covered.
/// </summary>
public sealed record CashLogDto(
    DateOnly From,
    DateOnly To,
    CurrencyAmounts In,
    CurrencyAmounts Out,
    CurrencyAmounts TransfersIn,
    CurrencyAmounts TransfersOut,
    IReadOnlyList<CashKindTotalDto> Kinds,
    IReadOnlyList<CashBoxDto> Boxes,
    IReadOnlyList<CashMovementDto> Movements,
    CurrencyAmounts? Opening = null,
    CurrencyAmounts? Closing = null);

/// <summary>The totals of a log or a statement, shared by the server and the sample.</summary>
public static class CashLogRules
{
    public static bool IsTransfer(CashMovementType type) => type is CashMovementType.TransferIn or CashMovementType.TransferOut;

    /// <summary>One line per kind, in the order of the kinds.</summary>
    public static IReadOnlyList<CashKindTotalDto> Kinds(IEnumerable<CashMovementDto> movements)
    {
        ArgumentNullException.ThrowIfNull(movements);
        return movements.GroupBy(m => m.Type).OrderBy(g => g.Key)
            .Select(g => new CashKindTotalDto(g.Key, Into(g), OutOf(g), g.Count()))
            .ToList();
    }

    /// <summary>The log of <paramref name="movements"/>; <paramref name="opening"/> null: filtered, so there is no opening or closing.</summary>
    public static CashLogDto Of(
        DateOnly from, DateOnly to, IReadOnlyList<CashBoxDto> boxes, IReadOnlyList<CashMovementDto> movements, CurrencyAmounts? opening)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var (transfers, others) = (movements.Where(m => IsTransfer(m.Type)).ToList(), movements.Where(m => !IsTransfer(m.Type)).ToList());
        var closing = opening?.Plus(CurrencyAmounts.Sum(movements.Select(m => (m.Currency, m.Amount))));
        return new CashLogDto(from, to, Into(others), OutOf(others), Into(transfers), OutOf(transfers), Kinds(movements), boxes, movements, opening, closing);
    }

    /// <summary>
    /// The filter of the log. A transfer is one kind, whichever side is asked for. The text is looked for in the note, the
    /// employee, the party and the subject in both languages (spelled as the member search does), and as the number.
    /// </summary>
    public static bool Matches(CashMovementDto movement, CashMovementType? type, int? staffId, string? text)
    {
        ArgumentNullException.ThrowIfNull(movement);
        if (type is { } kind && movement.Type != kind && !(IsTransfer(kind) && IsTransfer(movement.Type)))
        {
            return false;
        }

        if (staffId is { } staff && movement.StaffId != staff)
        {
            return false;
        }

        var wanted = SearchText.Normalize(text);
        if (wanted.Length == 0)
        {
            return true;
        }

        var detail = movement.Detail;
        return new[] { movement.Note, movement.StaffName, detail?.Party, detail?.SubjectEn, detail?.SubjectAr }
                   .Any(t => SearchText.Normalize(t).Contains(wanted, StringComparison.Ordinal))
               || new[] { movement.Number, detail?.SaleNumber }.Any(n => n?.ToString(System.Globalization.CultureInfo.InvariantCulture) == wanted);
    }

    /// <summary>"Water x2, Coffee x1", in both languages.</summary>
    public static (string? En, string? Ar) Items(IEnumerable<(string NameEn, string NameAr, int Quantity)> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var all = items.ToList();
        return all.Count == 0 ? (null, null)
            : (string.Join(", ", all.Select(i => FormattableString.Invariant($"{i.NameEn} x{i.Quantity}"))),
                string.Join("، ", all.Select(i => FormattableString.Invariant($"{i.NameAr} ×{i.Quantity}"))));
    }

    /// <summary>What a membership was: "30 days"; one from before the plans in days: "3 months".</summary>
    public static (string En, string Ar) Plan(int days, int months) =>
        days > 0
            ? (FormattableString.Invariant($"{days} {(days == 1 ? "day" : "days")}"), Counted(days, "يوم", "يومان", "أيام", "يومًا"))
            : (FormattableString.Invariant($"{months} {(months == 1 ? "month" : "months")}"), Counted(months, "شهر", "شهران", "أشهر", "شهرًا"));

    private static string Counted(int count, string one, string two, string few, string many) => count switch
    {
        1 => one,
        2 => two,
        _ => FormattableString.Invariant($"{count} {(count % 100 is >= 3 and <= 10 ? few : count % 100 is 0 or 1 or 2 ? one : many)}"),
    };

    private static CurrencyAmounts Into(IEnumerable<CashMovementDto> movements) =>
        CurrencyAmounts.Sum(movements.Where(m => m.Amount > 0).Select(m => (m.Currency, m.Amount)));

    private static CurrencyAmounts OutOf(IEnumerable<CashMovementDto> movements) =>
        CurrencyAmounts.Sum(movements.Where(m => m.Amount < 0).Select(m => (m.Currency, -m.Amount)));
}

/// <summary>
/// One box in a collection, per currency: the system's <see cref="Balance"/>, what was <see cref="Counted"/>, what management
/// has <see cref="Taken"/>. <see cref="StaffName"/>: whose shift was open on it (<see cref="ShiftId"/>), else who closed the
/// last one; null when the box never had a shift. <see cref="WasCounted"/> false: nobody typed a count, so
/// <see cref="Counted"/> only repeats the balance and says nothing about the drawer (show "not counted").
/// </summary>
public sealed record CashCollectionLineDto(
    int CashBoxId,
    string NameEn,
    string NameAr,
    CurrencyAmounts Balance,
    CurrencyAmounts Counted,
    CurrencyAmounts Taken,
    int? StaffId = null,
    string? StaffName = null,
    int? ShiftId = null,
    bool WasCounted = true)
{
    /// <summary>Counted − balance: short when negative.</summary>
    public CurrencyAmounts Difference => Counted.Minus(Balance);

    /// <summary>What stayed in the box.</summary>
    public CurrencyAmounts Remaining => Counted.Minus(Taken);
}

/// <summary>The boxes counted and emptied into one box by management ("تفريغ الصناديق"): one record with its own number.</summary>
public sealed record CashCollectionDto(
    int Id,
    long Number,
    DateOnly Date,
    DateTime At,
    int ToBoxId,
    string ToBoxNameEn,
    string ToBoxNameAr,
    int TakenById,
    string TakenBy,
    string? Note,
    string CreatedBy,
    IReadOnlyList<CashCollectionLineDto> Lines,
    CancelledDto? Cancelled = null)
{
    public CurrencyAmounts Taken => Lines.Aggregate(CurrencyAmounts.Zero, (sum, l) => sum.Plus(l.Taken));

    public CurrencyAmounts Difference => Lines.Aggregate(CurrencyAmounts.Zero, (sum, l) => sum.Plus(l.Difference));
}

/// <summary>
/// One chosen box. <see cref="Counted"/> null: nobody counted it, so there is no difference and it is no count of the box: a sale
/// that arrives later still adds to it. Send it only when the person typed it (then both currencies count), also when it
/// equals the balance: a sale made while the form is open would otherwise look like missing cash.
/// <see cref="Taken"/> null: everything counted (nothing from the target box itself); send the amounts shown on the form, they
/// are what really left the drawer.
/// </summary>
public sealed record CashCollectionLineRequest(int CashBoxId, CurrencyAmounts? Counted = null, CurrencyAmounts? Taken = null);

/// <summary>
/// Counts and empties boxes now. <see cref="ToBoxId"/> null: the main box; <see cref="TakenById"/> null: the caller. The
/// target may be in <see cref="Lines"/> to be counted too, with nothing taken from it (<c>same_cash_box</c>).
/// </summary>
public sealed record CreateCashCollectionRequest(
    IReadOnlyList<CashCollectionLineRequest> Lines, int? ToBoxId = null, int? TakenById = null, string? Note = null, Guid? RequestId = null);
