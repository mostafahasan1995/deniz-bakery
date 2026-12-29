using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>What the voucher form holds; the fields its purpose does not use are ignored.</summary>
public sealed record VoucherInput(
    VoucherPurpose Purpose,
    int? CashBoxId,
    Currency Currency,
    string? Amount,
    DateOnly? Date,
    string? Party = null,
    string? Reason = null,
    int? SupplierId = null,
    int? BillId = null,
    int? StaffId = null,
    int? PersonId = null,
    int? CategoryId = null,
    int? SectionId = null,
    Currency? SettleCurrency = null);

/// <summary>The forms of the accounting screens (A1): checks what was typed and builds the request.</summary>
public static class AccountingForms
{
    /// <summary>What money goes out for, the most common first (without the old "other payment": it is a withdrawal).</summary>
    public static IReadOnlyList<VoucherPurpose> PaymentPurposes { get; } =
    [
        VoucherPurpose.SupplierPayment, VoucherPurpose.Expense, VoucherPurpose.StaffAdvance, VoucherPurpose.ManagementWithdrawal, VoucherPurpose.CreditPayback,
    ];

    /// <summary>What money comes in for, the most common first (sales and subscriptions need no voucher).</summary>
    public static IReadOnlyList<VoucherPurpose> ReceiptPurposes { get; } =
        [VoucherPurpose.DebtPayment, VoucherPurpose.ManagementDeposit, VoucherPurpose.SupplierRefund, VoucherPurpose.OtherReceipt];

    public static IReadOnlyList<VoucherPurpose> Purposes(VoucherKind kind) => kind == VoucherKind.Receipt ? ReceiptPurposes : PaymentPurposes;

    public static bool NeedsSupplier(VoucherPurpose purpose) => purpose is VoucherPurpose.SupplierPayment or VoucherPurpose.SupplierRefund;

    /// <summary>The purposes without a supplier, a debtor or a category: the name is typed.</summary>
    public static bool HasTypedName(VoucherPurpose purpose) =>
        purpose is VoucherPurpose.ManagementWithdrawal or VoucherPurpose.ManagementDeposit or VoucherPurpose.OtherPayment or VoucherPurpose.OtherReceipt;

    /// <summary>
    /// What a payment in one currency takes off a debt in the other, to show while typing: only for today, at today's rate (the
    /// server converts another day at its own). Null: nothing to show.
    /// </summary>
    public static decimal? Settles(VoucherPurpose purpose, decimal? amount, Currency paid, Currency debt, DateOnly? day, DateOnly today, decimal? sypPerUsd) =>
        purpose is VoucherPurpose.SupplierPayment or VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback && debt != paid && day == today && amount is { } value
            ? AccountingFormat.Convert(value, paid, debt, sypPerUsd)
            : null;

    public sealed record VoucherResult(CreateVoucherRequest? Request, LocalText? WhoError, LocalText? BoxError, LocalText? AmountError, LocalText? DateError);

    /// <summary>A voucher: who or what it is for (by purpose), a box, an amount above 0 and a day.</summary>
    public static VoucherResult Voucher(VoucherInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var purpose = input.Purpose;
        var supplier = NeedsSupplier(purpose);
        var account = purpose is VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback;
        var debtor = account || purpose == VoucherPurpose.StaffAdvance;
        LocalText? whoError =
            supplier && input.SupplierId is null ? AccountingErrors.SupplierRequired
            : purpose == VoucherPurpose.StaffAdvance && input.StaffId is null ? AccountingErrors.StaffRequired
            : account && input.StaffId is null && input.PersonId is null ? AccountingErrors.DebtorRequired
            : purpose == VoucherPurpose.Expense && input.CategoryId is null ? AccountingErrors.CategoryRequired
            : null;
        LocalText? boxError = input.CashBoxId is null ? AdminText.Required : null;
        LocalText? dateError = input.Date is null ? AdminText.Required : null;
        var (amount, amountError) = FinanceForms.PositiveAmount(input.Amount, input.Currency);
        if (whoError is not null || input.CashBoxId is not { } box || input.Date is not { } day || amount is not { } value)
        {
            return new VoucherResult(null, whoError, boxError, amountError, dateError);
        }

        var bill = purpose == VoucherPurpose.SupplierPayment ? input.BillId : null;
        var request = new CreateVoucherRequest(
            purpose,
            box,
            input.Currency,
            value,
            day,
            HasTypedName(purpose) ? FormChecks.Optional(input.Party) : null,
            FormChecks.Optional(input.Reason),
            supplier ? input.SupplierId : null,
            bill,
            debtor ? input.StaffId : null,
            account && input.StaffId is null ? input.PersonId : null,
            ExpenseCategoryId: purpose == VoucherPurpose.Expense ? input.CategoryId : null,
            SectionId: purpose == VoucherPurpose.Expense ? input.SectionId : null,
            SettleCurrency: (bill is null && purpose == VoucherPurpose.SupplierPayment) || account ? input.SettleCurrency : null);
        return new VoucherResult(request, null, null, null, null);
    }

    public sealed record TransferResult(CreateCashTransferRequest? Request, LocalText? FromError, LocalText? ToError, LocalText? AmountError, LocalText? DateError);

    /// <summary>A transfer between two different boxes.</summary>
    public static TransferResult Transfer(int? from, int? to, Currency currency, string? amount, DateOnly? date, string? note)
    {
        LocalText? fromError = from is null ? AdminText.Required : null;
        LocalText? toError = to is null ? AdminText.Required : to == from ? CashBoxesText.SameBox : null;
        LocalText? dateError = date is null ? AdminText.Required : null;
        var (value, amountError) = FinanceForms.PositiveAmount(amount, currency);
        return from is { } source && to is { } target && toError is null && date is { } day && value is { } positive
            ? new TransferResult(new CreateCashTransferRequest(source, target, currency, positive, day, FormChecks.Optional(note)), null, null, null, null)
            : new TransferResult(null, fromError, toError, amountError, dateError);
    }

    /// <summary>An amount in each currency (0 when empty): an opening balance, a count. May be required to be 0 or more.</summary>
    public static (CurrencyAmounts? Value, LocalText? SypError, LocalText? UsdError) Pair(string? syp, string? usd)
    {
        var (pounds, sypError) = OrZero(syp, Currency.Syp);
        var (dollars, usdError) = OrZero(usd, Currency.Usd);
        return pounds is { } s && dollars is { } u ? (new CurrencyAmounts(u, s), null, null) : (null, sypError, usdError);
    }

    /// <summary>An amount of 0 or more; empty is 0.</summary>
    public static (decimal? Value, LocalText? Error) OrZero(string? text, Currency currency) =>
        string.IsNullOrWhiteSpace(text) ? (0m, null) : FormChecks.Amount(text, currency);

    public sealed record NamesResult(string? En, string? Ar, LocalText? EnError, LocalText? ArError);

    /// <summary>
    /// The two names of a section, box or warehouse. One is enough: the other language gets the same name, so the manager is
    /// not asked for an English name he does not need.
    /// </summary>
    public static NamesResult Names(string? en, string? ar)
    {
        var english = FormChecks.Optional(en);
        var arabic = FormChecks.Optional(ar);
        return english is null && arabic is null
            ? new NamesResult(null, null, null, AdminText.Required)
            : new NamesResult(english ?? arabic, arabic ?? english, null, null);
    }
}

/// <summary>A month of the Month close page.</summary>
public sealed record MonthLine(int Year, int Month, MonthCloseDto? Record)
{
    public bool IsClosed => Record?.IsClosed == true;

    /// <summary>Only a finished month can be closed.</summary>
    public bool CanClose(DateOnly today) => !IsClosed && new DateOnly(Year, Month, 1).AddMonths(1) <= today;
}

/// <summary>The months of the Month close page and the vouchers' totals.</summary>
public static class AccountingLists
{
    /// <summary>How many months the page lists besides older closed ones.</summary>
    public const int MonthsShown = 12;

    /// <summary>The last 12 months, newest first (this month too), with every older month that has a record.</summary>
    public static IReadOnlyList<MonthLine> Months(IReadOnlyList<MonthCloseDto> records, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(records);
        var byMonth = records.GroupBy(r => (r.Year, r.Month)).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.ClosedAt).First());
        var first = new DateOnly(today.Year, today.Month, 1);
        return Enumerable.Range(0, MonthsShown).Select(i => first.AddMonths(-i)).Select(d => (d.Year, d.Month))
            .Union(byMonth.Keys)
            .OrderByDescending(m => m.Year).ThenByDescending(m => m.Month)
            .Select(m => new MonthLine(m.Year, m.Month, byMonth.GetValueOrDefault(m)))
            .ToList();
    }

    /// <summary>What the vouchers brought in and paid out; cancelled ones do not count.</summary>
    public static (CurrencyAmounts In, CurrencyAmounts Out) VoucherTotals(IEnumerable<VoucherDto> vouchers)
    {
        ArgumentNullException.ThrowIfNull(vouchers);
        var valid = vouchers.Where(v => v.Cancelled is null).ToList();
        CurrencyAmounts Of(VoucherKind kind) => CurrencyAmounts.Sum(valid.Where(v => v.Kind == kind).Select(v => (v.Currency, v.Amount)));
        return (Of(VoucherKind.Receipt), Of(VoucherKind.Payment));
    }
}
