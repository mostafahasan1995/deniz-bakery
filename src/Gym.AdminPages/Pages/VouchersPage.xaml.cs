using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>Accounting > Vouchers: receipt and payment vouchers of a period.</summary>
public partial class VouchersPage : PageView
{
    private readonly bool ready;
    private IReadOnlyList<CashBoxDto> boxes = [];
    private IReadOnlyList<VoucherDto> vouchers = [];
    private VoucherKind? kind;
    private int? boxId;
    private bool updating;
    private int version;

    public VouchersPage(PageContext context)
        : base(context)
    {
        InitializeComponent();
        ready = true;
    }

    public override async Task OnShownAsync(CancellationToken cancellationToken)
    {
        boxes = await Context.Api.GetCashBoxesAsync(includeInactive: true, ct: cancellationToken).ConfigureAwait(true);
        FillBoxes();
        await LoadAsync(cancellationToken).ConfigureAwait(true);
    }

    public override void OnLanguageChanged()
    {
        FillBoxes();
        Render();
    }

    /// <summary>Smoke screenshots: last month's vouchers too (every kind, a cancelled one).</summary>
    internal Task ShowLastMonthForSmokeAsync()
    {
        Period.Show(ReportPreset.LastMonth);
        return LoadAsync(CancellationToken.None);
    }

    internal async Task ShowThisMonthForSmokeAsync(Action then)
    {
        Period.Show(ReportPreset.ThisMonth);
        await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        then();
    }

    internal void NewForSmoke(VoucherPurpose purpose, decimal amount) =>
        _ = VoucherDialog.ShowAsync(this, new VoucherStart(VoucherRules.KindOf(purpose), purpose, Amount: amount));

    /// <summary>Smoke screenshots: the form as the button opens it (every purpose to choose from).</summary>
    internal void NewPaymentForSmoke() => _ = NewAsync(VoucherKind.Payment);

    /// <summary>Smoke screenshots: a voucher on paper; a cancelled one when there is one.</summary>
    internal void OpenForSmoke(bool cancelled)
    {
        if (vouchers.FirstOrDefault(v => (v.Cancelled is not null) == cancelled) is { } voucher)
        {
            _ = VoucherDialog.OpenAsync(this, voucher);
        }
    }

    private void FillBoxes()
    {
        var language = Context.Language;
        updating = true;
        var choices = boxes.OrderBy(b => b.Kind).ThenBy(b => b.Id)
            .Select(b => new Choice(b.Id, HrFormat.Name(b.NameEn, b.NameAr, language)))
            .Prepend(new Choice(null, VouchersText.AllBoxes.For(language))).ToList();
        BoxFilter.ItemsSource = choices;
        BoxFilter.SelectedItem = choices.FirstOrDefault(c => Equals(c.Value, boxId)) ?? choices[0];
        updating = false;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var mine = ++version;
        var result = await Context.Api.GetVouchersAsync(Period.From, Period.To, kind, null, boxId, cancellationToken).ConfigureAwait(true);
        if (mine != version)
        {
            return; // a newer request is on its way
        }

        vouchers = result.OrderByDescending(v => v.Date).ThenByDescending(v => v.At).ToList();
        Render();
    }

    private async Task ReloadAsync()
    {
        try
        {
            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Context.Ui.ShowError(ex);
        }
    }

    private void Render()
    {
        var language = Context.Language;
        var (into, outOf) = AccountingLists.VoucherTotals(vouchers);
        InText.Text = VouchersText.TotalIn.Format(language, AccountingFormat.Pair(into, language));
        OutText.Text = VouchersText.TotalOut.Format(language, AccountingFormat.Pair(outOf, language));
        InText.Visibility = kind == VoucherKind.Payment ? Visibility.Collapsed : Visibility.Visible;
        OutText.Visibility = kind == VoucherKind.Receipt ? Visibility.Collapsed : Visibility.Visible;
        var rows = vouchers.Select(v => new VoucherRow(
            v,
            VouchersText.Purpose(v.Purpose).For(language),
            (v.Kind == VoucherKind.Receipt ? VouchersText.ReceiptNumber : VouchersText.PaymentNumber).Format(language, v.Number),
            string.IsNullOrWhiteSpace(v.PartyName) ? AdminText.Dash.For(language) : v.PartyName,
            BidiText.FixNumbers(v.Reason, language),
            HrFormat.Name(v.CashBoxNameEn, v.CashBoxNameAr, language),
            DateText.ShortDate(v.Date, language),
            Money.Format(v.Currency, v.Amount, language),
            v.Kind == VoucherKind.Payment,
            v.Cancelled is not null)).ToList();
        VouchersGrid.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task NewAsync(VoucherKind newKind)
    {
        if (await VoucherDialog.ShowAsync(this, new VoucherStart(newKind)).ConfigureAwait(true) is not null)
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async Task OpenAsync(VoucherRow row)
    {
        if (await VoucherDialog.OpenAsync(this, row.Voucher).ConfigureAwait(true))
        {
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnFilterChecked(object sender, RoutedEventArgs e)
    {
        if (!ready)
        {
            return;
        }

        kind = ReferenceEquals(sender, InButton) ? VoucherKind.Receipt : ReferenceEquals(sender, OutButton) ? VoucherKind.Payment : null;
        await ReloadAsync().ConfigureAwait(true);
    }

    private async void OnBoxChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updating && ready)
        {
            boxId = FinanceUi.SelectedId(BoxFilter);
            await ReloadAsync().ConfigureAwait(true);
        }
    }

    private async void OnPeriodChanged(object? sender, EventArgs e) => await ReloadAsync().ConfigureAwait(true);

    private async void OnReceiptClick(object sender, RoutedEventArgs e) => await NewAsync(VoucherKind.Receipt).ConfigureAwait(true);

    private async void OnPaymentClick(object sender, RoutedEventArgs e) => await NewAsync(VoucherKind.Payment).ConfigureAwait(true);

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: VoucherRow row })
        {
            await OpenAsync(row).ConfigureAwait(true);
        }
    }

    private async void OnGridDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (VouchersGrid.SelectedItem is VoucherRow row)
        {
            await OpenAsync(row).ConfigureAwait(true);
        }
    }

    public sealed record VoucherRow(
        VoucherDto Voucher, string Purpose, string Number, string Party, string Reason, string Box, string Date, string Amount, bool IsOut, bool IsCancelled)
    {
        public Visibility CancelledVisibility => IsCancelled ? Visibility.Visible : Visibility.Collapsed;
    }
}
