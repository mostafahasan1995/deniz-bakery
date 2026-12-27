using System.Globalization;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Suppliers: balances, statement, pay, add and edit, what we owe on paper or as CSV.</summary>
public partial class SuppliersPage : PageView
{
    private IReadOnlyList<SupplierDto> suppliers = [];
    private SupplierStatementDto? statement;
    private int version;

    public SuppliersPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        Accounts.SelectedChanged += async (_, _) => await ReloadAsync(withList: false).ConfigureAwait(true);
        Accounts.MoreChanged += async (_, _) => await ReloadAsync(withList: true).ConfigureAwait(true);
        Accounts.Statement.PeriodChanged += async (_, _) => await ReloadAsync(withList: false).ConfigureAwait(true);
        Accounts.Statement.SourceOpened += async source => await OpenAsync(source).ConfigureAwait(true);
        Accounts.Statement.PrintRequested += (_, _) =>
        {
            if (statement is { } s)
            {
                FinanceOutput.PrintReport(this, Context, AccountingTables.SupplierStatement(s, Context.Language));
            }
        };
        Accounts.Statement.ExportRequested += async (_, _) =>
        {
            if (statement is { } s)
            {
                await FinanceOutput.SaveCsvAsync(this, Context, AccountingTables.SupplierStatement(s, Context.Language)).ConfigureAwait(true);
            }
        };
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        suppliers = await Context.Api.GetSuppliersAsync(Accounts.ShowsMore, cancellationToken).ConfigureAwait(true);
        RenderList();
        await LoadStatementAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged()
    {
        RenderList();
        RenderStatement();
    }

    /// <summary>Smoke screenshots: paying the supplier we owe, one of their bills chosen.</summary>
    internal void PayForSmoke() => _ = PayAsync(100m);

    internal void AddForSmoke() => _ = EditAsync(null);

    internal void EditForSmoke() => _ = EditAsync(Selected);

    internal void PayablesForSmoke() => _ = PayablesAsync();

    private SupplierDto? Selected => suppliers.FirstOrDefault(s => Key(s) == Accounts.SelectedKey);

    private static string Key(SupplierDto supplier) => supplier.Id.ToString(CultureInfo.InvariantCulture);

    private async Task LoadStatementAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var result = Selected is { } supplier
            ? await Context.Api.GetSupplierStatementAsync(supplier.Id, Accounts.Statement.From, Accounts.Statement.To, cancellationToken).ConfigureAwait(true)
            : null;
        if (mine != version)
        {
            return; // a newer request is on its way
        }

        statement = result;
        RenderStatement();
    }

    private async Task ReloadAsync(bool withList)
    {
        try
        {
            if (withList)
            {
                await OnShownAsync(CancellationToken.None).ConfigureAwait(true);
            }
            else
            {
                await LoadStatementAsync(CancellationToken.None).ConfigureAwait(true);
            }
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }

    private void RenderList()
    {
        var language = Context.Language;
        Accounts.SetAccounts(
            SuppliersText.ListTitle.For(language),
            AccountingUiText.Joined.Format(
                language, SuppliersText.Payables.For(language), AccountingFormat.Pair(AccountingFormat.OwedTotal(suppliers.Select(s => s.Balance)), language)),
            suppliers
                .OrderByDescending(s => s.Balance.Syp > 0 || s.Balance.Usd > 0).ThenBy(s => s.Name, StringComparer.CurrentCulture)
                .Select(s => new AccountRow(
                    Key(s),
                    s.Name,
                    AccountingFormat.Supplier(s.Balance, language),
                    s.OpenBills > 0 ? SuppliersText.OpenBills.Format(language, s.OpenBills) : "",
                    s.Phone ?? "",
                    PillText: s.IsActive ? null : AdminText.Inactive.For(language),
                    IsQuiet: s.Balance.IsZero)).ToList(),
            SuppliersText.Empty.For(language),
            AccountingUiText.ShowInactive.For(language));
    }

    private void RenderStatement()
    {
        var language = Context.Language;
        var supplier = Selected;
        Accounts.SetHeader(
            supplier?.Name ?? AccountingUiText.Suppliers.For(language),
            supplier is null ? "" : string.Join(" · ", new[] { BidiText.Ltr(supplier.Phone), supplier.Note ?? "" }.Where(t => t.Length > 0)));
        var list = new List<Button>();
        var actions = new List<Button>();
        var edits = AccountingUi.Allows(this, PermissionNames.AccountingSuppliers);
        if (edits)
        {
            list.Add(AccountingUi.Button(SuppliersText.Add, UiIcons.Plus, "Button.Secondary", () => EditAsync(null)));
        }

        list.Add(AccountingUi.Button(SuppliersText.Payables, UiIcons.Printer, "Button.Secondary", PayablesAsync));
        if (supplier is not null && AccountingUi.Allows(this, PermissionNames.AccountingVouchers))
        {
            actions.Add(AccountingUi.Button(SuppliersText.Pay, UiIcons.Cash, "Button.Primary", () => PayAsync()));
        }

        if (supplier is not null && edits)
        {
            actions.Add(AccountingUi.Button(CommonText.Edit, UiIcons.Settings, "Button.Secondary", () => EditAsync(supplier)));
        }

        Accounts.SetActions(list, actions);
        Accounts.Statement.Show(statement is null ? null : StatementModel.OfSupplier(statement, language), language);
    }

    private async Task PayAsync(decimal? amount = null)
    {
        if (Selected is not { } supplier)
        {
            return;
        }

        var currency = supplier.Balance.Syp <= 0 && supplier.Balance.Usd > 0 ? Currency.Usd : Currency.Syp;
        var start = new VoucherStart(VoucherKind.Payment, VoucherPurpose.SupplierPayment, supplier.Id, Amount: amount, Currency: currency);
        if (await VoucherDialog.ShowAsync(this, start).ConfigureAwait(true) is not null)
        {
            await ReloadAsync(withList: true).ConfigureAwait(true);
        }
    }

    private async Task OpenAsync(StatementSource source)
    {
        var changed = source.Kind == StatementSourceKind.Bill
            ? await PurchaseDialog.OpenAsync(this, (int)source.Id).ConfigureAwait(true)
            : await VoucherDialog.OpenAsync(this, (int)source.Id).ConfigureAwait(true);
        if (changed)
        {
            await ReloadAsync(withList: true).ConfigureAwait(true);
        }
    }

    /// <summary>What we owe every supplier: printed, or saved for Excel.</summary>
    private Task PayablesAsync() => ReportChoice.ShowAsync(this, AccountingTables.Payables(suppliers, FinanceUi.Today, Context.Language));

    /// <summary>Adds (null) or edits a supplier. What was owed before is typed once and can be corrected.</summary>
    private async Task EditAsync(SupplierDto? supplier)
    {
        var language = Context.Language;
        var name = Forms.Text(AdminText.Name, supplier?.Name, maxLength: 120);
        var phone = Forms.Text(AdminText.Phone, supplier?.Phone, leftToRight: true, maxLength: 30);
        var note = Forms.Text(FinanceText.NoteOptional, supplier?.Note, maxLength: 200);
        var opening = PairInput.Create(supplier?.OpeningBalance, SuppliersText.OwedBeforeHint);
        var active = Forms.Check(AccountingUiText.ActiveCheck, supplier?.IsActive ?? true);
        active.Visibility = supplier is null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = supplier is null ? SuppliersText.Add : SuppliersText.EditTitle,
            Content = Forms.Stack(Forms.Columns(name.Field, phone.Field), note.Field, FinanceUi.Caption(SuppliersText.OwedBefore.For(language)), opening.Row, active),
            PrimaryText = CommonText.Save,
            Width = 580,
            OnPrimary = async () =>
            {
                var (value, error) = FormChecks.Required(name.Box.Text);
                name.Field.Error = error?.For(language);
                if (opening.Read(language) is not { } owed || value is null)
                {
                    return false;
                }

                var request = new SaveSupplierRequest(value, FormChecks.Optional(phone.Box.Text), FormChecks.Optional(note.Box.Text), active.IsChecked == true, owed);
                var saved = await AccountingUi.TryAsync(
                    this, () => supplier is null ? Context.Api.CreateSupplierAsync(request) : Context.Api.UpdateSupplierAsync(supplier.Id, request)).ConfigureAwait(true);
                if (saved is null)
                {
                    return false;
                }

                Context.Ui.Toast(AdminText.Saved);
                Accounts.Select(Key(saved));
                await ReloadAsync(withList: true).ConfigureAwait(true);
                return true;
            },
        }).ConfigureAwait(true);
    }
}
