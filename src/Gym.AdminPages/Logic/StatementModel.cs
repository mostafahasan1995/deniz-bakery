using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>A total over a statement: its label and the amount in each currency.</summary>
public sealed record StatementTotal(string Label, string Syp, string Usd, bool IsBad);

/// <summary>
/// A movement of a statement. <see cref="Source"/> is what can be opened (null: nothing). <see cref="LastCaption"/> stands
/// under <see cref="Last"/> (the employee under the box, when all boxes are shown together).
/// </summary>
public sealed record StatementLine(string Date, string What, string Detail, string Amount, bool IsOut, string Last, object? Source, string LastCaption = "")
{
    public bool HasDetail => Detail.Length > 0;

    public bool HasCaption => LastCaption.Length > 0;

    public bool CanOpen => Source is not null;
}

/// <summary>What a statement line opens.</summary>
public enum StatementSourceKind
{
    Voucher,
    Transfer,
    Bill,

    /// <summary>A sale's receipt (A2).</summary>
    Sale,

    /// <summary>The boxes emptied (A2).</summary>
    Collection,
}

public sealed record StatementSource(StatementSourceKind Kind, long Id);

/// <summary>
/// A statement as the screen shows it (A1): the totals and few columns that fit a small screen. The print-out and the CSV
/// file use <see cref="AccountingTables"/> with every column. The movements are shown newest first.
/// </summary>
/// <param name="Kinds">The totals per kind of operation; null: this statement has none.</param>
/// <param name="Note">A line under the totals (the transfers that are not in them), or null.</param>
public sealed record StatementModel(
    IReadOnlyList<StatementTotal> Totals, string LastHeader, IReadOnlyList<StatementLine> Lines, IReadOnlyList<KindTotalRow>? Kinds = null, string? Note = null)
{
    public static StatementModel OfBox(CashBoxStatementDto statement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return new StatementModel(
            [
                Total(AccountingText.Opening, statement.Opening, language),
                Total(AccountingText.In, statement.In, language),
                Total(AccountingText.Out, statement.Out, language),
                Total(AccountingText.Closing, statement.Closing, language),
            ],
            AccountingUiText.ColumnBy.For(language),
            statement.Movements.Reverse().Select(m => Line(m, m.StaffName, "", language)).ToList(),
            KindTotals.Rows(statement.Kinds, language));
    }

    /// <summary>
    /// The movements of all boxes together (A2). Opening and closing only without a filter; the transfers between boxes are not
    /// money in or out, so they are named under the totals.
    /// </summary>
    public static StatementModel OfLog(CashLogDto log, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(log);
        var boxes = log.Boxes.ToDictionary(b => b.Id, b => HrFormat.Name(b.NameEn, b.NameAr, language));
        var totals = new List<StatementTotal> { Total(AccountingText.In, log.In, language), Total(AccountingText.Out, log.Out, language) };
        if (log.Opening is { } opening && log.Closing is { } closing)
        {
            totals.Insert(0, Total(AccountingText.Opening, opening, language));
            totals.Add(Total(AccountingText.Closing, closing, language));
        }

        return new StatementModel(
            totals,
            CollectionsText.ColumnBoxBy.For(language),
            log.Movements.Reverse().Select(m => Line(m, boxes.GetValueOrDefault(m.CashBoxId, ""), m.StaffName, language)).ToList(),
            KindTotals.Rows(log.Kinds, language),
            log.TransfersIn.IsZero && log.TransfersOut.IsZero
                ? null
                : log.TransfersIn == log.TransfersOut ? CollectionsText.TransfersBoth.Format(language, AccountingFormat.Pair(log.TransfersIn, language))
                : CollectionsText.TransfersNote.Format(language, AccountingFormat.Pair(log.TransfersIn, language), AccountingFormat.Pair(log.TransfersOut, language)));
    }

    private static StatementLine Line(CashMovementDto m, string last, string caption, AppLanguage language) => new(
        Day(m.Day),
        WithNumber(MovementFormat.Kind(m, language), m.Number, language),
        BidiText.FixNumbers(MovementFormat.Detail(m, language), language),
        Money.Format(m.Currency, m.Amount, language),
        m.Amount < 0,
        last,
        SourceOf(m),
        caption);

    /// <summary>What a movement opens: its document, or the receipt of its sale.</summary>
    private static StatementSource? SourceOf(CashMovementDto m) =>
        m.CollectionId is { } collection ? new StatementSource(StatementSourceKind.Collection, collection)
        : m.TransferId is { } transfer ? new StatementSource(StatementSourceKind.Transfer, transfer)
        : m.VoucherId is { } voucher ? new StatementSource(StatementSourceKind.Voucher, voucher)
        : m.SaleId is { } sale ? new StatementSource(StatementSourceKind.Sale, sale)
        : null;

    public static StatementModel OfSupplier(SupplierStatementDto statement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return OfAccount(statement.Opening, statement.Closing, statement.Entries, language, e => e.Kind switch
        {
            AccountEntryKind.PurchaseBill or AccountEntryKind.PurchaseReturn => StatementSourceKind.Bill,
            AccountEntryKind.Payment or AccountEntryKind.Refund => StatementSourceKind.Voucher,
            _ => null,
        });
    }

    public static StatementModel OfDebtor(DebtorStatementDto statement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return OfAccount(statement.Opening, statement.Closing, statement.Entries, language, e => e.Kind switch
        {
            AccountEntryKind.Payment or AccountEntryKind.Advance => StatementSourceKind.Voucher,
            _ => null,
        });
    }

    private static StatementModel OfAccount(
        CurrencyAmounts opening, CurrencyAmounts closing, IReadOnlyList<AccountEntryDto> entries, AppLanguage language, Func<AccountEntryDto, StatementSourceKind?> source) =>
        new(
            [Total(AccountingText.Opening, opening, language), Total(AccountingText.Closing, closing, language)],
            AccountingUiText.ColumnBalanceAfter.For(language),
            entries.Reverse().Select(e => new StatementLine(
                Day(e.Date),
                WithNumber(AccountingText.Entry(e.Kind).For(language), e.Number, language),
                BidiText.FixNumbers(e.Note ?? (language == AppLanguage.Arabic ? e.ItemsAr : e.ItemsEn), language),
                Money.Format(e.Currency, e.Amount, language),
                e.Amount < 0,
                Money.Format(e.Currency, e.Balance, language),
                e.DocumentId is { } id && source(e) is { } kind ? new StatementSource(kind, id) : null)).ToList());

    /// <summary>The narrow date column: 2026/12/27, as the date pickers show it.</summary>
    private static string Day(DateOnly date) => date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);

    private static string WithNumber(string what, long? number, AppLanguage language) =>
        number is > 0 ? AccountingUiText.Joined.Format(language, what, number) : what;

    private static StatementTotal Total(LocalText label, CurrencyAmounts amounts, AppLanguage language) =>
        new(label.For(language), Money.FormatSyp(amounts.Syp, language), Money.Format(amounts.Usd, language), AccountingFormat.IsBelowZero(amounts));
}
