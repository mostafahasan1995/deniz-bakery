using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Client;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>What the voucher form opens with. A given purpose, supplier, bill or person is fixed: only the rest is asked.</summary>
internal sealed record VoucherStart(
    VoucherKind Kind,
    VoucherPurpose? Purpose = null,
    int? SupplierId = null,
    PurchaseSummaryDto? Bill = null,
    int? StaffId = null,
    int? PersonId = null,
    decimal? Amount = null,
    Currency Currency = Currency.Syp,
    string? Reason = null);

/// <summary>
/// The one form for money in and money out (A1), used by the Vouchers, Suppliers, Purchase bills and Debts pages: what it is
/// for, who, the box, the amount in the currency really taken or paid. Fields follow the purpose.
/// </summary>
internal static class VoucherDialog
{
    private sealed record Lists(
        IReadOnlyList<CashBoxDto> Boxes,
        IReadOnlyList<SupplierDto> Suppliers,
        IReadOnlyList<StaffNameDto> Staff,
        IReadOnlyList<DebtorDto> Debtors,
        IReadOnlyList<ExpenseCategoryDto> Categories,
        IReadOnlyList<SectionDto> Sections);

    /// <summary>Shows the form; the saved voucher, or null when it was closed.</summary>
    public static async Task<VoucherDto?> ShowAsync(PageView page, VoucherStart start)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(start);
        var context = page.Context;
        var language = context.Language;
        if (await AccountingUi.TryAsync(page, () => LoadAsync(context.Api, start)).ConfigureAwait(true) is not { } lists)
        {
            return null;
        }

        var purposes = start.Purpose is { } only ? [only] : AccountingForms.Purposes(start.Kind);
        var purpose = Forms.Pick(VouchersText.ForWhat, purposes.Select(p => new Choice(p, VouchersText.Purpose(p).For(language))), purposes[0]);
        purpose.Field.Visibility = purposes.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        var supplier = Forms.Pick(
            VouchersText.Supplier,
            lists.Suppliers.Where(s => s.IsActive || s.Id == start.SupplierId).OrderBy(s => s.Name, StringComparer.CurrentCulture).Select(s => new Choice(s.Id, s.Name)),
            start.SupplierId);
        supplier.Box.IsEnabled = start.SupplierId is null;
        var bill = Forms.Pick(VouchersText.Bill, [NoBill(language)], null);
        var staff = Forms.Pick(VouchersText.StaffMember, lists.Staff.Select(s => new Choice(s.Id, s.FullName)), start.StaffId);
        staff.Box.IsEnabled = start.StaffId is null;
        var debtorKey = start.StaffId is not null || start.PersonId is not null ? DebtorKey(start.StaffId, start.PersonId) : null;
        var debtor = Forms.Pick(VouchersText.WhoPays, lists.Debtors.Select(d => new Choice(DebtorKey(d.StaffId, d.PersonId), d.Name)), debtorKey);
        debtor.Box.IsEnabled = debtorKey is null;
        var category = Forms.Pick(
            ExpensesText.Category,
            lists.Categories.Where(c => c is { IsActive: true, IsSalaries: false }).Select(c => new Choice(c.Id, ExpenseTotals.CategoryName(c, language))),
            null);
        var section = Forms.Pick(AccountingUiText.SectionOptional, AccountingUi.SectionChoices(lists.Sections, AccountingUiText.GeneralSection, language), null);
        var party = Forms.Text(start.Kind == VoucherKind.Receipt ? VouchersText.ReceivedFrom : VouchersText.PaidTo, maxLength: 120);
        var expense = Forms.Columns(category.Field, section.Field);
        var withdrawal = FinanceUi.Caption(VouchersText.WithdrawalHint.For(language));
        var supplierRow = new StackPanel();
        supplierRow.Children.Add(supplier.Field);
        bill.Field.Margin = new Thickness(0, Forms.Gap, 0, 0);
        supplierRow.Children.Add(bill.Field);

        var money = MoneyInput.Create(currency: start.Currency, amount: start.Amount);
        var boxes = start.Kind == VoucherKind.Payment ? AccountingUi.PayBoxes(lists.Boxes) : lists.Boxes;
        var box = Forms.Pick(AccountingUiText.Box, AccountingUi.BoxChoices(boxes, language), null);
        AccountingUi.ShowBalance(box.Field, box.Box, boxes);
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        var reason = Forms.Text(VouchersText.ReasonOptional, start.Reason, maxLength: 200);
        var print = Forms.Check(AccountingUiText.PrintAfterSaving, false);

        IReadOnlyList<PurchaseSummaryDto> bills = start.Bill is { } given ? [given] : [];
        var billVersion = 0;

        VoucherPurpose Purpose() => Forms.Selected<VoucherPurpose>(purpose.Box);
        int? SupplierId() => FinanceUi.SelectedId(supplier.Box);
        PurchaseSummaryDto? Bill() => FinanceUi.SelectedId(bill.Box) is { } id ? bills.FirstOrDefault(b => b.Id == id) : null;
        DebtorDto? Debtor() => debtor.Box.SelectedItem is Choice { Value: string key } ? lists.Debtors.FirstOrDefault(d => DebtorKey(d.StaffId, d.PersonId) == key) : null;

        // What is owed now, in the purpose's account (null: the purpose has none).
        CurrencyAmounts? Owed() => Purpose() switch
        {
            VoucherPurpose.SupplierPayment => Bill() is { } b ? CurrencyAmounts.Of(b.Currency, b.Remaining) : lists.Suppliers.FirstOrDefault(s => s.Id == SupplierId())?.Balance,
            VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback => Debtor()?.Balance,
            _ => null,
        };

        void ShowHints()
        {
            supplier.Field.Hint = lists.Suppliers.FirstOrDefault(s => s.Id == SupplierId()) is { } s ? AccountingFormat.Supplier(s.Balance, language) : null;
            debtor.Field.Hint = Debtor() is { } d ? AccountingFormat.Debtor(d.Balance, language) : null;
            var target = Bill()?.Currency ?? AccountingFormat.SettleCurrency(Owed(), money.Currency) ?? money.Currency;
            money.Field.Hint = AccountingForms.Settles(
                    Purpose(), money.Peek(), money.Currency, target, FinanceUi.SelectedDay(date.Box), FinanceUi.Today, ExchangeRates.Current.SypPerUsd) is { } value
                ? VouchersText.SettlesOther.Format(language, Money.Format(target, value, language))
                : null;
        }

        void ShowFields()
        {
            var now = Purpose();
            supplierRow.Visibility = Shown(AccountingForms.NeedsSupplier(now));
            bill.Field.Visibility = Shown(now == VoucherPurpose.SupplierPayment);
            staff.Field.Visibility = Shown(now == VoucherPurpose.StaffAdvance);
            debtor.Field.Visibility = Shown(now is VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback);
            expense.Visibility = Shown(now == VoucherPurpose.Expense);
            party.Field.Visibility = Shown(AccountingForms.HasTypedName(now));
            withdrawal.Visibility = Shown(VoucherRules.IsWithdrawal(now));
            ShowHints();
        }

        void FillBills(int? selected)
        {
            var choices = bills
                .Select(b => new Choice(b.Id, VouchersText.BillChoice.Format(language, b.Number, Money.Format(b.Currency, b.Remaining, language))))
                .Prepend(NoBill(language)).ToList();
            bill.Box.ItemsSource = choices;
            bill.Box.SelectedItem = choices.FirstOrDefault(c => Equals(c.Value, selected)) ?? choices[0];
        }

        async Task LoadBillsAsync()
        {
            if (start.Bill is not null || SupplierId() is not { } id || (start.Purpose ?? VoucherPurpose.SupplierPayment) != VoucherPurpose.SupplierPayment || start.Kind != VoucherKind.Payment)
            {
                return;
            }

            var mine = ++billVersion;
            var unpaid = await AccountingUi.TryAsync(page, () => context.Api.GetPurchasesAsync(supplierId: id, unpaidOnly: true)).ConfigureAwait(true);
            if (mine == billVersion && unpaid is not null)
            {
                bills = unpaid.Where(b => b.Kind == PurchaseKind.Bill && b.Remaining > 0).OrderBy(b => b.Date).ToList();
                FillBills(null);
            }
        }

        FillBills(start.Bill?.Id);
        bill.Box.IsEnabled = start.Bill is null;
        purpose.Box.SelectionChanged += (_, _) => ShowFields();
        debtor.Box.SelectionChanged += (_, _) => ShowHints();
        bill.Box.SelectionChanged += (_, _) => ShowHints();
        supplier.Box.SelectionChanged += async (_, _) =>
        {
            ShowHints();
            await LoadBillsAsync().ConfigureAwait(true);
        };
        money.Changed += (_, _) => ShowHints();
        date.Box.SelectedDateChanged += (_, _) => ShowHints();
        ShowFields();
        await LoadBillsAsync().ConfigureAwait(true);

        VoucherDto? saved = null;
        var requestId = Guid.NewGuid(); // one per opened form: a retry never records it twice
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = start.Purpose is { } fixedPurpose ? VouchersText.Purpose(fixedPurpose) : start.Kind == VoucherKind.Receipt ? VouchersText.Receipt : VouchersText.Payment,
            Content = Forms.Stack(purpose.Field, withdrawal, supplierRow, staff.Field, debtor.Field, expense, party.Field, money.Row, Forms.Columns(box.Field, date.Field), reason.Field, print),
            PrimaryText = CommonText.Save,
            Tone = DialogTone.Gold,
            Width = 580,
            OnPrimary = async () =>
            {
                var now = Purpose();
                var who = now is VoucherPurpose.DebtPayment or VoucherPurpose.CreditPayback ? (Debtor()?.StaffId, Debtor()?.PersonId) : (FinanceUi.SelectedId(staff.Box), (int?)null);
                var result = AccountingForms.Voucher(new VoucherInput(
                    now, FinanceUi.SelectedId(box.Box), money.Currency, money.Box.Text, FinanceUi.SelectedDay(date.Box), party.Box.Text, reason.Box.Text,
                    SupplierId(), Bill()?.Id, who.Item1, who.Item2, FinanceUi.SelectedId(category.Box), FinanceUi.SelectedId(section.Box),
                    AccountingFormat.SettleCurrency(Owed(), money.Currency)));
                var whoError = result.WhoError?.For(language);
                supplier.Field.Error = whoError;
                staff.Field.Error = whoError;
                debtor.Field.Error = whoError;
                category.Field.Error = whoError;
                box.Field.Error = result.BoxError?.For(language);
                money.Field.Error = result.AmountError?.For(language);
                date.Field.Error = result.DateError?.For(language);
                if (result.Request is not { } request)
                {
                    return false;
                }

                if (await AccountingUi.TryAsync(page, () => context.Api.CreateVoucherAsync(request with { RequestId = requestId })).ConfigureAwait(true) is not { } done)
                {
                    return false;
                }

                saved = done.Item;
                AccountingUi.Saved(context, VouchersText.Saved.Format(language, saved.Number), done.Warnings);
                if (print.IsChecked == true)
                {
                    SlipOutput.Print(page, context, SlipLayout.Voucher(saved, language));
                }

                return true;
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>Opens a voucher: the paper, Print and (with the permission) Cancel. True when it was cancelled.</summary>
    public static async Task<bool> OpenAsync(PageView page, int id)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        return await AccountingUi.TryAsync(page, () => context.Api.GetVoucherAsync(id)).ConfigureAwait(true) is { } voucher
               && await OpenAsync(page, voucher).ConfigureAwait(true);
    }

    public static Task<bool> OpenAsync(PageView page, VoucherDto voucher)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(voucher);
        var context = page.Context;
        return SlipDialog.ShowAsync(
            page, voucher, voucher.Kind == VoucherKind.Receipt ? VouchersText.Receipt : VouchersText.Payment, SlipLayout.Voucher,
            new SlipAction<VoucherDto>(
                VouchersText.CancelVoucher, UiIcons.Close,
                v => v.Cancelled is null && AccountingUi.Allows(page, PermissionNames.AccountingCancel),
                v => AccountingUi.CancelAsync(
                    page, FinanceUi.Both(l => VouchersText.CancelTitle.Format(l, v.Number)), VouchersText.CancelVoucher,
                    request => context.Api.CancelVoucherAsync(v.Id, request))));
    }

    private static async Task<Lists> LoadAsync(IGymApi api, VoucherStart start)
    {
        bool Needs(params VoucherPurpose[] purposes) =>
            start.Purpose is { } only ? purposes.Contains(only) : purposes.Any(p => VoucherRules.KindOf(p) == start.Kind);

        var debt = Needs(VoucherPurpose.DebtPayment, VoucherPurpose.CreditPayback);
        var expense = Needs(VoucherPurpose.Expense);
        return new Lists(
            await api.GetCashBoxesAsync().ConfigureAwait(true),
            Needs(VoucherPurpose.SupplierPayment, VoucherPurpose.SupplierRefund) ? await api.GetSuppliersAsync(start.SupplierId is not null).ConfigureAwait(true) : [],
            Needs(VoucherPurpose.StaffAdvance) ? await api.GetColleaguesAsync().ConfigureAwait(true) : [],
            debt ? await api.GetDebtorsAsync(start.StaffId is not null || start.PersonId is not null).ConfigureAwait(true) : [],
            expense ? await api.GetExpenseCategoriesAsync().ConfigureAwait(true) : [],
            expense ? await api.GetSectionsAsync().ConfigureAwait(true) : []);
    }

    /// <summary>One key for a staff member or another person who owes us.</summary>
    internal static string DebtorKey(int? staffId, int? personId) =>
        staffId is { } staff ? "staff-" + NumberText.Format((long)staff) : "person-" + NumberText.Format((long)(personId ?? 0));

    private static Choice NoBill(AppLanguage language) => new(null, VouchersText.NoBill.For(language));

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
}
