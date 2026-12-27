using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>
/// Accounting > Cash boxes: balances and their total, a box's statement or all boxes together with filters (A2), emptying
/// the boxes, transfer, opening balance, handovers.
/// </summary>
public partial class CashBoxesPage : PageView
{
    /// <summary>The line of the list that shows all boxes together.</summary>
    private const string AllKey = "all";

    private readonly LogFilterBar filters = new();
    private IReadOnlyList<CashBoxDto> boxes = [];
    private IReadOnlyList<StaffNameDto> people = [];
    private CashBoxStatementDto? statement;
    private CashLogDto? log;
    private int version;

    public CashBoxesPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        Accounts.HasSearch = false;
        Accounts.EmphasizeTotal();
        filters.Changed += async (_, _) => await ReloadAsync(withBoxes: false).ConfigureAwait(true);
        Accounts.SelectedChanged += async (_, _) => await ReloadAsync(withBoxes: false).ConfigureAwait(true);
        Accounts.Statement.PeriodChanged += async (_, _) => await ReloadAsync(withBoxes: false).ConfigureAwait(true);
        Accounts.Statement.SourceOpened += async source => await OpenAsync(source).ConfigureAwait(true);
        Accounts.Statement.PrintRequested += (_, _) =>
        {
            if (Document() is { } document)
            {
                FinanceOutput.PrintReport(this, Context, document);
            }
        };
        Accounts.Statement.ExportRequested += async (_, _) =>
        {
            if (Document() is { } document)
            {
                await FinanceOutput.SaveCsvAsync(this, Context, document).ConfigureAwait(true);
            }
        };
    }

    private bool ShowsAll => Accounts.SelectedKey == AllKey;

    /// <summary>What is on screen as a report: the box, or all boxes as the filter left them.</summary>
    private ReportDocument? Document() =>
        ShowsAll ? (log is null ? null : AccountingTables.CashLog(log, filters.Describe(), Context.Language))
        : statement is null ? null : AccountingTables.BoxStatement(statement, Context.Language);

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        boxes = await Context.Api.GetCashBoxesAsync(ct: cancellationToken).ConfigureAwait(true);
        people = await Context.Api.GetColleaguesAsync(cancellationToken).ConfigureAwait(true);
        if (Accounts.SelectedKey is null && boxes.Count > 0)
        {
            Accounts.Select(Key(Ordered[0])); // opens on the first box, not on all of them
        }

        RenderBoxes();
        await LoadStatementAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged()
    {
        RenderBoxes();
        RenderStatement();
    }

    /// <summary>Smoke screenshots: the transfer form, filled in.</summary>
    internal void TransferForSmoke() => _ = TransferAsync("500000");

    internal void OpeningForSmoke() => _ = OpeningAsync();

    internal void HandoversForSmoke()
    {
        Accounts.Statement.ShowPeriod(ReportPreset.ThisMonth);
        _ = HandoversAsync(all: true);
    }

    /// <summary>Smoke screenshots: all boxes together: every movement, one kind, or the totals per kind.</summary>
    internal async Task AllForSmokeAsync(CashMovementType? type = null, bool kinds = false)
    {
        Accounts.Select(AllKey);
        Accounts.Statement.ShowPeriod(ReportPreset.ThisMonth);
        filters.ChooseKind(type);
        Accounts.Statement.ShowKinds(kinds);
        await LoadStatementAsync(CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Smoke screenshots: a sale's receipt opened from its line in the log.</summary>
    internal async Task SaleForSmokeAsync()
    {
        await AllForSmokeAsync().ConfigureAwait(true);
        if (log?.Movements.LastOrDefault(m => m is { SaleId: not null, Type: CashMovementType.Sale }) is { SaleId: { } sale })
        {
            _ = SaleReceiptDialog.OpenAsync(this, sale);
        }
    }

    /// <summary>Smoke screenshots: a transfer opened from its movement (the paper with Cancel).</summary>
    internal void TransferSlipForSmoke() => _ = OpenFirstAsync(StatementSourceKind.Transfer);

    private CashBoxDto? Selected => boxes.FirstOrDefault(b => Key(b) == Accounts.SelectedKey);

    private IReadOnlyList<CashBoxDto> Ordered => boxes.OrderBy(b => b.Kind).ThenBy(b => b.Id).ToList();

    private static string Key(CashBoxDto box) => box.Id.ToString(CultureInfo.InvariantCulture);

    private async Task LoadStatementAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        if (ShowsAll)
        {
            var filter = filters.Value;
            var all = await Context.Api.GetCashLogAsync(
                Accounts.Statement.From, Accounts.Statement.To, filter.BoxId, filter.Type, filter.StaffId, filter.Text, cancellationToken).ConfigureAwait(true);
            if (mine == version)
            {
                log = all;
                RenderStatement();
            }

            return;
        }

        var result = Selected is { } box
            ? await Context.Api.GetCashBoxStatementAsync(box.Id, Accounts.Statement.From, Accounts.Statement.To, cancellationToken).ConfigureAwait(true)
            : null;
        if (mine != version)
        {
            return; // a newer request is on its way
        }

        statement = result;
        RenderStatement();
    }

    private async Task ReloadAsync(bool withBoxes)
    {
        try
        {
            if (withBoxes)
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

    private void RenderBoxes()
    {
        var language = Context.Language;
        var total = boxes.Aggregate(CurrencyAmounts.Zero, (sum, b) => sum.Plus(b.Balance));
        filters.Fill(boxes, people, language);
        Accounts.SetAccounts(
            CashBoxesText.AllBoxes.For(language),
            AccountingUiText.AllTotal.Format(language, AccountingFormat.Pair(total, language)),
            Ordered.Select(b => new AccountRow(
                Key(b),
                HrFormat.Name(b.NameEn, b.NameAr, language),
                b.BalanceHidden ? "" : AccountingFormat.Pair(b.Balance, language),
                b.OpenShiftStaff is { } onShift ? CashBoxesText.OpenShift.Format(language, onShift)
                : b.HolderName is { } holder ? CashBoxesText.HeldBy.Format(language, holder)
                : "",
                PillText: b.Kind == CashBoxKind.Bank ? CashBoxesText.KindBank.For(language) : null,
                PillTone: PillTone.Info,
                IsBad: AccountingFormat.IsBelowZero(b.Balance),
                IsQuiet: b.Balance.IsZero))
                .Prepend(new AccountRow(AllKey, CollectionsText.AllTogether.For(language), "", CollectionsText.AllTogetherHint.For(language)))
                .ToList(),
            CommonText.NothingHere.For(language));
    }

    private void RenderStatement()
    {
        var language = Context.Language;
        var box = Selected;
        Accounts.SetHeader(
            box is null ? (ShowsAll ? CollectionsText.AllTogether : AccountingUiText.CashBoxes).For(language) : HrFormat.Name(box.NameEn, box.NameAr, language),
            box?.LastCount is { } count
                ? CashBoxesText.LastCount.Format(language, DateText.ShortDate(HrFormat.LocalDay(count.At), language), count.By)
                : "");
        var buttons = new List<Button>();
        var over = new List<Button>();
        if (AccountingUi.Allows(this, PermissionNames.AccountingTransfers))
        {
            over.Add(AccountingUi.Button(CollectionsText.Empty, AccountingIcons.Safe, "Button.Primary", EmptyAsync));
            buttons.Add(AccountingUi.Button(CashBoxesText.Transfer, AccountingIcons.Exchange, "Button.Secondary", () => TransferAsync()));
        }

        buttons.Add(AccountingUi.Button(CashBoxesText.Counts, UiIcons.Users, "Button.Secondary", () => HandoversAsync(all: false)));
        if (box is not null && AccountingUi.Allows(this, PermissionNames.AccountingSetup))
        {
            buttons.Add(AccountingUi.Button(CashBoxesText.OpeningBalance, UiIcons.Cash, "Button.Secondary", OpeningAsync));
        }

        Accounts.SetActions(over, buttons);
        Accounts.Statement.SetFilters(ShowsAll ? filters.View : null);
        Accounts.Statement.Show(
            ShowsAll ? (log is null ? null : StatementModel.OfLog(log, language)) : statement is null ? null : StatementModel.OfBox(statement, language), language);
    }

    /// <summary>Counts and empties the boxes, then shows the receipt to print and sign (A2).</summary>
    private async Task EmptyAsync()
    {
        if (await CollectionDialog.ShowAsync(this).ConfigureAwait(true) is not { } saved)
        {
            return;
        }

        await ReloadAsync(withBoxes: true).ConfigureAwait(true);
        if (await CollectionDialog.OpenAsync(this, saved).ConfigureAwait(true))
        {
            await ReloadAsync(withBoxes: true).ConfigureAwait(true);
        }
    }

    /// <summary>Money from one box to another: two movements in one record.</summary>
    private async Task TransferAsync(string? fill = null)
    {
        var language = Context.Language;
        var choices = AccountingUi.BoxChoices(boxes, language);
        var from = Forms.Pick(CashBoxesText.FromBox, choices, Selected?.Id);
        var to = Forms.Pick(CashBoxesText.ToBox, choices, boxes.FirstOrDefault(b => b.IsActive && b.Id != Selected?.Id)?.Id);
        AccountingUi.ShowBalance(from.Field, from.Box, boxes);
        AccountingUi.ShowBalance(to.Field, to.Box, boxes);
        var money = MoneyInput.Create();
        money.Box.Text = fill ?? "";
        var requestId = Guid.NewGuid(); // one per opened form: a retry never records it twice
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        var note = Forms.Text(FinanceText.NoteOptional, maxLength: 200);
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = CashBoxesText.TransferTitle,
            Content = Forms.Stack(Forms.Columns(from.Field, to.Field), money.Row, Forms.Columns(date.Field, note.Field)),
            PrimaryText = CashBoxesText.Transfer,
            Width = 580,
            OnPrimary = async () =>
            {
                var result = AccountingForms.Transfer(
                    FinanceUi.SelectedId(from.Box), FinanceUi.SelectedId(to.Box), money.Currency, money.Box.Text, FinanceUi.SelectedDay(date.Box), note.Box.Text);
                from.Field.Error = result.FromError?.For(language);
                to.Field.Error = result.ToError?.For(language);
                money.Field.Error = result.AmountError?.For(language);
                date.Field.Error = result.DateError?.For(language);
                if (result.Request is not { } request
                    || await AccountingUi.TryAsync(this, () => Context.Api.CreateCashTransferAsync(request with { RequestId = requestId })).ConfigureAwait(true) is not { } done)
                {
                    return false;
                }

                AccountingUi.Saved(Context, AdminText.Saved.For(language), done.Warnings);
                await ReloadAsync(withBoxes: true).ConfigureAwait(true);
                return true;
            },
        }).ConfigureAwait(true);
    }

    private async Task OpeningAsync()
    {
        if (Selected is not { } box)
        {
            return;
        }

        var language = Context.Language;
        var amounts = PairInput.Create();
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => CashBoxesText.OpeningTitle.Format(l, HrFormat.Name(box.NameEn, box.NameAr, l))),
            Message = CashBoxesText.OpeningMessage,
            Content = Forms.Stack(amounts.Row, date.Field),
            PrimaryText = CommonText.Save,
            OnPrimary = async () =>
            {
                var day = FinanceUi.SelectedDay(date.Box);
                date.Field.Error = day is null ? AdminText.Required.For(language) : null;
                if (amounts.Read(language) is not { } value || day is null
                    || await AccountingUi.TryAsync(this, () => Context.Api.SetOpeningBalanceAsync(box.Id, new SetOpeningBalanceRequest(value, day))).ConfigureAwait(true) is null)
                {
                    return false;
                }

                Context.Ui.Toast(AdminText.Saved);
                await ReloadAsync(withBoxes: true).ConfigureAwait(true);
                return true;
            },
        }).ConfigureAwait(true);
    }

    /// <summary>Who handed the box to whom in the period: counted, what should have been in it, the difference.</summary>
    private async Task HandoversAsync(bool all)
    {
        var language = Context.Language;
        var box = all ? null : Selected;
        var from = all ? Accounts.Statement.From.AddMonths(-1) : Accounts.Statement.From;
        if (await AccountingUi.TryAsync(this, () => Context.Api.GetHandoversAsync(from, Accounts.Statement.To, box?.Id)).ConfigureAwait(true) is not { } handovers)
        {
            return;
        }

        var list = new StackPanel();
        foreach (var handover in handovers.OrderByDescending(h => h.At))
        {
            var title = new TextBlock { Text = CashBoxesText.FromTo.Format(language, handover.FromStaff, handover.ToStaff), TextWrapping = TextWrapping.Wrap };
            title.SetResourceReference(StyleProperty, "Text.Strong");
            var difference = handover.Counted?.Minus(handover.Expected);
            var pill = new StatusPill
            {
                Tone = difference is null ? PillTone.Neutral : difference.IsZero ? PillTone.Good : PillTone.Warning,
                Text = difference is null or { IsZero: true }
                    ? CashBoxesText.NoDifference.For(language)
                    : CashBoxesText.Difference.Format(language, AccountingFormat.Pair(difference, language)),
                VerticalAlignment = VerticalAlignment.Top,
                Visibility = difference is null ? Visibility.Collapsed : Visibility.Visible,
            };
            DockPanel.SetDock(pill, Dock.Right);
            var head = new DockPanel();
            head.Children.Add(pill);
            head.Children.Add(title);
            var panel = new StackPanel();
            panel.Children.Add(head);
            panel.Children.Add(FinanceUi.Caption(AccountingUiText.Joined.Format(
                language, HrFormat.Name(handover.CashBoxNameEn, handover.CashBoxNameAr, language), DateText.DateAndTime(handover.At, language))));
            if (handover.Counted is { } counted)
            {
                panel.Children.Add(FinanceUi.Caption(CashBoxesText.Counted.Format(language, AccountingFormat.Pair(counted, language))));
                panel.Children.Add(FinanceUi.Caption(CashBoxesText.Expected.Format(language, AccountingFormat.Pair(handover.Expected, language))));
            }

            var card = new Border { Child = panel, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8) };
            card.SetResourceReference(StyleProperty, "Card.Inset");
            list.Children.Add(card);
        }

        if (list.Children.Count == 0)
        {
            list.Children.Add(FinanceUi.Caption(CashBoxesText.NoCounts.For(language)));
        }

        await Context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = box is null ? CashBoxesText.Counts : FinanceUi.Both(l => CashBoxesText.CountsTitle.Format(l, HrFormat.Name(box.NameEn, box.NameAr, l))),
            Message = CashBoxesText.CountsMessage,
            Content = list,
            PrimaryText = CommonText.Close,
            SecondaryText = null,
            Width = 600,
        }).ConfigureAwait(true);
    }

    private async Task OpenFirstAsync(StatementSourceKind kind)
    {
        if (statement is { } s
            && StatementModel.OfBox(s, Context.Language).Lines.Select(l => l.Source).OfType<StatementSource>().FirstOrDefault(x => x.Kind == kind) is { } source)
        {
            await OpenAsync(source).ConfigureAwait(true);
        }
    }

    private async Task OpenAsync(StatementSource source)
    {
        if (source.Kind == StatementSourceKind.Sale)
        {
            await SaleReceiptDialog.OpenAsync(this, source.Id).ConfigureAwait(true);
            return;
        }

        var id = (int)source.Id;
        var changed = source.Kind switch
        {
            StatementSourceKind.Transfer => await OpenTransferAsync(id).ConfigureAwait(true),
            StatementSourceKind.Collection => await CollectionDialog.OpenAsync(this, id).ConfigureAwait(true),
            _ => await VoucherDialog.OpenAsync(this, id).ConfigureAwait(true),
        };
        if (changed)
        {
            await ReloadAsync(withBoxes: true).ConfigureAwait(true);
        }
    }

    private async Task<bool> OpenTransferAsync(int id)
    {
        // The movement's day can be a later one (a cancelled transfer): look around the period on screen.
        var transfers = await AccountingUi.TryAsync(
            this, () => Context.Api.GetCashTransfersAsync(Accounts.Statement.From.AddMonths(-6), Accounts.Statement.To, Selected?.Id)).ConfigureAwait(true);
        if (transfers is null)
        {
            return false;
        }

        if (transfers.FirstOrDefault(t => t.Id == id) is not { } transfer)
        {
            Context.Ui.Toast(AccountingErrors.NotFound, ToastKind.Info);
            return false;
        }

        return await SlipDialog.ShowAsync(
            this, transfer, CashBoxesText.TransferTitle, SlipLayout.CashTransfer,
            new SlipAction<CashTransferDto>(
                CashBoxesText.CancelTransfer, UiIcons.Close,
                t => t.Cancelled is null && AccountingUi.Allows(this, PermissionNames.AccountingCancel),
                t => AccountingUi.CancelAsync(
                    this, FinanceUi.Both(l => CashBoxesText.CancelTitle.Format(l, t.Number)), CashBoxesText.CancelTransfer,
                    request => Context.Api.CancelCashTransferAsync(t.Id, request)))).ConfigureAwait(true);
    }
}
