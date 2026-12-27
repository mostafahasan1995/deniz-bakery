using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>A total over a statement: its label and the amount in each currency.</summary>
public sealed record StatementTotal(string Label, string Syp, string Usd, bool IsBad);

/// <summary>A movement of a statement. <see cref="Source"/> is what can be opened (null: nothing).</summary>
public sealed record StatementLine(string Date, string What, string Detail, string Amount, bool IsOut, string Last, object? Source)
{
    public bool CanOpen => Source is not null;
}

/// <summary>What a statement line opens.</summary>
public enum StatementSourceKind
{
    Voucher,
    Transfer,
    Bill,
}

public sealed record StatementSource(StatementSourceKind Kind, int Id);

/// <summary>
/// A statement as the screen shows it (A1): the totals and few columns that fit a small screen. The print-out and the CSV
/// file use <see cref="AccountingTables"/> with every column. The movements are shown newest first.
/// </summary>
public sealed record StatementModel(IReadOnlyList<StatementTotal> Totals, string LastHeader, IReadOnlyList<StatementLine> Lines)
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
            statement.Movements.Reverse().Select(m => new StatementLine(
                Day(m.Day),
                WithNumber(
                    m.ReversesId is null
                        ? AccountingText.Movement(m.Type).For(language)
                        : AccountingText.Cancelled.Format(language, AccountingText.Movement(m.Type).For(language)),
                    m.Number, language),
                BidiText.FixNumbers(m.Note, language),
                Money.Format(m.Currency, m.Amount, language),
                m.Amount < 0,
                m.StaffName,
                m.TransferId is { } transfer ? new StatementSource(StatementSourceKind.Transfer, transfer)
                : m.VoucherId is { } voucher ? new StatementSource(StatementSourceKind.Voucher, voucher)
                : null)).ToList());
    }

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
                BidiText.FixNumbers(e.Note, language),
                Money.Format(e.Currency, e.Amount, language),
                e.Amount < 0,
                Money.Format(e.Currency, e.Balance, language),
                e.DocumentId is { } id && source(e) is { } kind ? new StatementSource(kind, (int)id) : null)).ToList());

    /// <summary>The narrow date column: 2026/12/27, as the date pickers show it.</summary>
    private static string Day(DateOnly date) => date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);

    private static string WithNumber(string what, long? number, AppLanguage language) =>
        number is > 0 ? AccountingUiText.Joined.Format(language, what, number) : what;

    private static StatementTotal Total(LocalText label, CurrencyAmounts amounts, AppLanguage language) =>
        new(label.For(language), Money.FormatSyp(amounts.Syp, language), Money.Format(amounts.Usd, language), AccountingFormat.IsBelowZero(amounts));
}
