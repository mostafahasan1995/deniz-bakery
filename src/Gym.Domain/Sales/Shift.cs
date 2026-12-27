namespace Gym.Domain;

/// <summary>A cashier's shift at a cafeteria station. Sales are linked to the cashier's open shift.</summary>
public class Shift
{
    public const int NoteMaxLength = 500;

    public int Id { get; set; }

    public int CashierId { get; set; }

    public StaffMember? Cashier { get; set; }

    public string Station { get; set; } = "";

    public DateTime OpenedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    /// <summary>
    /// Cash in the drawer at the start, in <see cref="CashCurrency"/> (in US dollars the pounds are counted at their
    /// dollar value).
    /// </summary>
    public decimal OpeningCash { get; set; }

    /// <summary>Cash counted at the close (in <see cref="CashCurrency"/>), if entered.</summary>
    public decimal? ClosingCash { get; set; }

    /// <summary>
    /// The currency of the cash and of the shift summary: the input currency when the shift was opened. When the input
    /// currency changes, an open shift's opening cash is converted (<see cref="ConvertCash"/>); closed shifts keep theirs.
    /// </summary>
    public Currency CashCurrency { get; set; } = Currency.Usd;

    public string? Note { get; set; }

    /// <summary>
    /// H2: the close was made on a cafeteria PC while it could not reach the server (the outbox); <see cref="ClosedAt"/> is
    /// the PC's time of the close, <see cref="CloseSyncedAt"/> when the server got it.
    /// </summary>
    public bool ClosedOffline { get; set; }

    /// <summary>H2: when the server recorded the close (= <see cref="ClosedAt"/> for a close made online); null while open.</summary>
    public DateTime? CloseSyncedAt { get; set; }

    /// <summary>The box this shift works on (A1; null: a shift from before A1 that is closed).</summary>
    public int? CashBoxId { get; set; }

    /// <summary>
    /// What was in the box at the start, per currency (A1): what it held, or what was counted. Null: only
    /// <see cref="OpeningCash"/> is known, typed in an app from before A1 on a box that was never counted.
    /// </summary>
    public decimal? OpeningUsd { get; set; }

    public decimal? OpeningSyp { get; set; }

    /// <summary>The opening was counted per currency (A1), so it is a count of the box like the close.</summary>
    public bool OpeningCounted { get; set; }

    /// <summary>What the box should have held at the close, per currency (A1; kept, so late work never changes it).</summary>
    public decimal? ExpectedUsd { get; set; }

    public decimal? ExpectedSyp { get; set; }

    /// <summary>What was counted at the close, per currency (A1).</summary>
    public decimal? ClosingUsd { get; set; }

    public decimal? ClosingSyp { get; set; }

    /// <summary>Who took the box over (A1).</summary>
    public int? HandedToId { get; set; }

    /// <summary>The stock count made at the handover, if any (A1).</summary>
    public int? StockCountId { get; set; }

    public bool IsOpen => ClosedAt is null;

    /// <summary>The input currency changed while this shift was open: its opening cash is converted at the change's rate.</summary>
    public void ConvertCash(Currency to, decimal sypPerUsd, int roundingStep)
    {
        if (!IsOpen || to == CashCurrency)
        {
            return;
        }

        OpeningCash = CurrencyRules.ConvertPrice(OpeningCash, CashCurrency, to, sypPerUsd, roundingStep);
        CashCurrency = to;
    }

    public void Close(decimal? closingCash, string? note, DateTime nowUtc)
    {
        if (!IsOpen)
        {
            throw new ConflictException("shift_closed", "This shift is already closed.");
        }

        if (closingCash is < 0)
        {
            throw new DomainException("invalid_amount", "The closing cash cannot be negative.");
        }

        ClosedAt = nowUtc;
        ClosingCash = closingCash;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
