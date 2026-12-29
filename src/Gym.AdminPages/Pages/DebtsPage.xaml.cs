using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Debts: sales on account and staff advances, paid back in parts.</summary>
public partial class DebtsPage : PageView
{
    private IReadOnlyList<DebtorDto> debtors = [];
    private DebtorStatementDto? statement;
    private int version;

    public DebtsPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        Accounts.SelectedChanged += async (_, _) => await ReloadAsync(withList: false).ConfigureAwait(true);
        Accounts.MoreChanged += async (_, _) => await ReloadAsync(withList: true).ConfigureAwait(true);
        Accounts.Statement.PeriodChanged += async (_, _) => await ReloadAsync(withList: false).ConfigureAwait(true);
        Accounts.Statement.SourceOpened += async source =>
        {
            if (await VoucherDialog.OpenAsync(this, (int)source.Id).ConfigureAwait(true))
            {
                await ReloadAsync(withList: true).ConfigureAwait(true);
            }
        };
        Accounts.Statement.PrintRequested += (_, _) =>
        {
            if (statement is { } s)
            {
                FinanceOutput.PrintReport(this, Context, AccountingTables.DebtorStatement(s, Context.Language));
            }
        };
        Accounts.Statement.ExportRequested += async (_, _) =>
        {
            if (statement is { } s)
            {
                await FinanceOutput.SaveCsvAsync(this, Context, AccountingTables.DebtorStatement(s, Context.Language)).ConfigureAwait(true);
            }
        };
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        debtors = await Context.Api.GetDebtorsAsync(Accounts.ShowsMore, cancellationToken).ConfigureAwait(true);
        RenderList();
        await LoadStatementAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged()
    {
        RenderList();
        RenderStatement();
    }

    /// <summary>Smoke screenshots: receiving a part of a debt.</summary>
    internal void ReceiveForSmoke() => _ = ReceiveAsync(Selected?.Balance.Usd);

    internal void AdvanceForSmoke() => _ = AdvanceAsync(200_000m);

    internal void AddPersonForSmoke() => _ = EditPersonAsync(null);

    private DebtorDto? Selected => debtors.FirstOrDefault(d => Key(d) == Accounts.SelectedKey);

    private static string Key(DebtorDto debtor) => VoucherDialog.DebtorKey(debtor.StaffId, debtor.PersonId);

    private async Task LoadStatementAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var result = Selected is { } debtor
            ? await Context.Api.GetDebtorStatementAsync(debtor.StaffId, debtor.PersonId, Accounts.Statement.From, Accounts.Statement.To, cancellationToken).ConfigureAwait(true)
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
            DebtsText.ListTitle.For(language),
            AccountingUiText.AllTotal.Format(language, AccountingFormat.Pair(AccountingFormat.OwedTotal(debtors.Select(d => d.Balance)), language)),
            debtors
                .OrderBy(d => d.Balance.IsZero).ThenBy(d => d.Name, StringComparer.CurrentCulture)
                .Select(d => new AccountRow(
                    Key(d),
                    d.Name,
                    AccountingFormat.Debtor(d.Balance, language),
                    BidiText.Ltr(d.Phone),
                    d.Phone ?? "",
                    (d.IsStaff ? DebtsText.Staff : DebtsText.Person).For(language),
                    d.IsStaff ? PillTone.Info : PillTone.Neutral,
                    IsQuiet: d.Balance.IsZero)).ToList(),
            DebtsText.Empty.For(language),
            DebtsText.ShowSettled.For(language));
    }

    private void RenderStatement()
    {
        var language = Context.Language;
        var debtor = Selected;
        Accounts.SetHeader(debtor?.Name ?? AccountingUiText.Debts.For(language), debtor is null ? "" : AccountingFormat.Debtor(debtor.Balance, language));
        var pays = AccountingUi.Allows(this, PermissionNames.AccountingVouchers);
        var list = new List<Button>();
        var actions = new List<Button>();
        if (pays)
        {
            list.Add(AccountingUi.Button(DebtsText.Advance, UiIcons.Minus, "Button.Ghost", () => AdvanceAsync()));
        }

        if (AccountingUi.Allows(this, PermissionNames.AccountingDebts))
        {
            list.Add(AccountingUi.Button(DebtsText.AddPerson, UiIcons.UserPlus, "Button.Ghost", () => EditPersonAsync(null)));
        }

        list.Add(AccountingUi.Button(DebtsText.Receivables, UiIcons.Printer, "Button.Ghost", ReceivablesAsync));
        if (debtor is not null && pays)
        {
            actions.Add(AccountingUi.Button(DebtsText.Receive, UiIcons.Cash, "Button.Primary", () => ReceiveAsync()));
        }

        if (debtor is { PersonId: { } personId } && AccountingUi.Allows(this, PermissionNames.AccountingDebts))
        {
            actions.Add(AccountingUi.Button(CommonText.Edit, UiIcons.Settings, "Button.Secondary", () => EditPersonAsync(personId)));
        }

        Accounts.SetActions(list, actions);
        Accounts.Statement.Show(statement is null ? null : StatementModel.OfDebtor(statement, language), language);
    }

    private async Task ReceiveAsync(decimal? amount = null)
    {
        if (Selected is { } debtor)
        {
            var currency = debtor.Balance.Syp <= 0 && debtor.Balance.Usd > 0 ? Currency.Usd : Currency.Syp;
            await VoucherAsync(new VoucherStart(
                VoucherKind.Receipt, VoucherPurpose.DebtPayment, StaffId: debtor.StaffId, PersonId: debtor.PersonId, Amount: amount, Currency: currency)).ConfigureAwait(true);
        }
    }

    private Task AdvanceAsync(decimal? amount = null) => VoucherAsync(new VoucherStart(VoucherKind.Payment, VoucherPurpose.StaffAdvance, Amount: amount));

    private async Task VoucherAsync(VoucherStart start)
    {
        if (await VoucherDialog.ShowAsync(this, start).ConfigureAwait(true) is { } voucher)
        {
            Accounts.Select(VoucherDialog.DebtorKey(voucher.StaffId, voucher.PersonId));
            await ReloadAsync(withList: true).ConfigureAwait(true);
        }
    }

    private Task ReceivablesAsync() => ReportChoice.ShowAsync(this, AccountingTables.Receivables(debtors, FinanceUi.Today, Context.Language));

    /// <summary>Adds (null) or edits a person who is neither staff nor a member.</summary>
    private async Task EditPersonAsync(int? personId)
    {
        var language = Context.Language;
        PersonDto? person = null;
        if (personId is { } id)
        {
            var people = await AccountingUi.TryAsync(this, () => Context.Api.GetPeopleAsync(includeInactive: true)).ConfigureAwait(true);
            person = people?.FirstOrDefault(p => p.Id == id);
            if (person is null)
            {
                return;
            }
        }

        var name = Forms.Text(AdminText.Name, person?.Name, maxLength: 120);
        var phone = Forms.Text(AdminText.Phone, person?.Phone, leftToRight: true, maxLength: 30);
        var note = Forms.Text(FinanceText.NoteOptional, person?.Note, maxLength: 200);
        var trader = new System.Windows.Controls.CheckBox { Content = DebtsText.Trader.For(language), IsChecked = person?.IsTrader == true, Margin = new System.Windows.Thickness(2, 14, 0, 0) };
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = person is null ? DebtsText.AddPerson : DebtsText.EditPerson,
            Content = Forms.Stack(name.Field, phone.Field, note.Field, trader),
            PrimaryText = CommonText.Save,
            OnPrimary = async () =>
            {
                var (value, error) = FormChecks.Required(name.Box.Text);
                name.Field.Error = error?.For(language);
                if (value is null)
                {
                    return false;
                }

                var request = new SavePersonRequest(value, FormChecks.Optional(phone.Box.Text), FormChecks.Optional(note.Box.Text), person?.IsActive ?? true, trader.IsChecked == true);
                if (await AccountingUi.TryAsync(this, () => person is null ? Context.Api.CreatePersonAsync(request) : Context.Api.UpdatePersonAsync(person.Id, request))
                        .ConfigureAwait(true) is null)
                {
                    return false;
                }

                Context.Ui.Toast(AdminText.Saved);
                await ReloadAsync(withList: true).ConfigureAwait(true);
                return true;
            },
        }).ConfigureAwait(true);
    }
}
