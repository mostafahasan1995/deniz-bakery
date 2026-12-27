using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;
using Gym.UI.Station;

namespace Gym.Admin.Pages;

/// <summary>Gives money back (A1): for a sale (all or some of its items) or for a subscription.</summary>
internal static class RefundDialog
{
    /// <summary>The refund of a sale; true when it was saved.</summary>
    public static async Task<bool> SaleAsync(PageView page, long saleId, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        var language = context.Language;
        var api = context.Api;
        if (await AccountingUi.TryAsync(page, async () => new
            {
                Sale = await api.GetSaleAsync(saleId).ConfigureAwait(true),
                Before = await api.GetSaleRefundsAsync(saleId).ConfigureAwait(true),
                Boxes = await api.GetCashBoxesAsync().ConfigureAwait(true),
            }).ConfigureAwait(true) is not { } data)
        {
            return false;
        }

        var (sale, before, boxes) = (data.Sale, data.Before, data.Boxes);
        var lines = RefundForms.Lines(sale, before);
        if (lines.All(l => l.Left == 0))
        {
            context.Ui.Toast(RefundsText.NothingLeft, ToastKind.Warning);
            return false;
        }

        var total = Forms.Note("");
        total.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
        total.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
        var rows = lines.Select(l => new LineRow(l, language, fill)).ToList();
        void ShowTotal()
        {
            var (wanted, _) = RefundForms.Wanted(rows.Select(r => r.Input).ToList());
            var amount = Money.Format(sale.Currency, wanted.Count == 0 ? 0m : RefundForms.Amount(sale, before, wanted), language);
            total.Text = sale.IsOnAccount ? RefundsText.OffDebt.Format(language, amount, sale.DebtorName) : RefundsText.GivesBack.Format(language, amount);
        }

        var items = new StackPanel();
        foreach (var row in rows)
        {
            row.Quantity.TextChanged += (_, _) => ShowTotal();
            items.Children.Add(row.View);
        }

        ShowTotal();
        var error = Forms.Note("");
        error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Bad");
        error.Visibility = Visibility.Collapsed;
        var box = Forms.Pick(AccountingUiText.FromBoxLabel, AccountingUi.BoxChoices(boxes, language), sale.CashBoxId ?? FinanceForms.BoxOf(null, boxes));
        AccountingUi.ShowBalance(box.Field, box.Box, boxes);
        box.Field.Visibility = sale.IsOnAccount ? Visibility.Collapsed : Visibility.Visible;
        var reason = Forms.Text(AccountingUiText.Reason, maxLength: 200);
        var requestId = Guid.NewGuid(); // one per opened form: a retry never pays twice
        var saved = false;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => RefundsText.SaleTitle.Format(l, SyncText.ReceiptNumber(sale.Number, sale.LocalNumber, l))),
            Message = RefundsText.SaleMessage,
            Content = Forms.Stack(items, error, total, box.Field, reason.Field),
            PrimaryText = RefundsText.Refund,
            Tone = DialogTone.Gold,
            Width = 560,
            OnPrimary = async () =>
            {
                var result = RefundForms.Sale(rows.Select(r => r.Input).ToList(), reason.Box.Text, FinanceUi.SelectedId(box.Box), sale.IsOnAccount);
                var lineError = result.LinesError ?? result.LineErrors.FirstOrDefault(e => e is not null);
                error.Text = lineError?.For(language) ?? "";
                error.Visibility = lineError is null ? Visibility.Collapsed : Visibility.Visible;
                reason.Field.Error = result.ReasonError?.For(language);
                box.Field.Error = result.BoxError?.For(language);
                if (result.Request is not { } request
                    || await AccountingUi.TryAsync(page, () => api.RefundSaleAsync(saleId, request with { RequestId = requestId })).ConfigureAwait(true) is not { } done)
                {
                    return false;
                }

                AccountingUi.Saved(context, RefundsText.Saved.Format(language, done.Item.Number), done.Warnings);
                saved = true;
                return true;
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>The refund of a subscription or a private training service; true when it was saved.</summary>
    public static async Task<bool> SubscriptionAsync(PageView page, SubscriptionDto subscription, string title, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(subscription);
        var context = page.Context;
        var language = context.Language;
        var api = context.Api;
        var today = FinanceUi.Today;
        if (await AccountingUi.TryAsync(page, async () => new
            {
                Boxes = await api.GetCashBoxesAsync().ConfigureAwait(true),
                Before = (await api.GetRefundsAsync(DateOnly.FromDateTime(subscription.CreatedAt.ToLocalTime()), today, RefundKind.Subscription).ConfigureAwait(true))
                    .Where(r => r.SubscriptionId == subscription.Id).ToList(),
            }).ConfigureAwait(true) is not { } data)
        {
            return false;
        }

        var paid = CurrencyAmounts.Of(subscription.Currency, subscription.PaidAmount == 0 ? subscription.PricePaid : subscription.PaidAmount);
        var given = data.Before.Aggregate(CurrencyAmounts.Zero, (sum, r) => sum.Plus(CurrencyAmounts.Of(r.Currency, r.Amount)));
        var facts = RefundsText.Paid.Format(language, AccountingFormat.Pair(paid, language))
                    + (given.IsZero ? "" : " · " + RefundsText.Before.Format(language, AccountingFormat.Pair(given, language)));
        var money = MoneyInput.Create(currency: subscription.Currency, amount: fill ? Math.Max(paid.Usd, paid.Syp) : null);
        var box = Forms.Pick(
            AccountingUiText.FromBoxLabel, AccountingUi.BoxChoices(data.Boxes, language),
            data.Boxes.FirstOrDefault(b => b.Id == AccountingIds.ReceptionBox)?.Id ?? FinanceForms.BoxOf(null, data.Boxes));
        AccountingUi.ShowBalance(box.Field, box.Box, data.Boxes);
        var reason = Forms.Text(AccountingUiText.Reason, maxLength: 200);
        var end = Forms.Check(RefundsText.EndNow, false);
        end.Visibility = subscription.EndDate > today ? Visibility.Visible : Visibility.Collapsed;
        var requestId = Guid.NewGuid();
        var saved = false;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => RefundsText.SubscriptionTitle.Format(l, title)),
            Content = Forms.Stack(Forms.Note(facts), money.Row, box.Field, reason.Field, end),
            PrimaryText = RefundsText.RefundMoney,
            Tone = DialogTone.Gold,
            Width = 560,
            OnPrimary = async () =>
            {
                var result = RefundForms.Subscription(money.Box.Text, money.Currency, reason.Box.Text, FinanceUi.SelectedId(box.Box), end.IsChecked == true);
                money.Field.Error = result.AmountError?.For(language);
                reason.Field.Error = result.ReasonError?.For(language);
                box.Field.Error = result.BoxError?.For(language);
                if (result.Request is not { } request
                    || await AccountingUi.TryAsync(page, () => api.RefundSubscriptionAsync(subscription.Id, request with { RequestId = requestId })).ConfigureAwait(true)
                        is not { } done)
                {
                    return false;
                }

                AccountingUi.Saved(context, RefundsText.Saved.Format(language, done.Item.Number), done.Warnings);
                saved = true;
                return true;
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>One item: its name, how many come back, and whether they are damaged.</summary>
    private sealed class LineRow
    {
        private readonly RefundableLine line;
        private readonly CheckBox damaged;

        public LineRow(RefundableLine line, AppLanguage language, bool fill)
        {
            this.line = line;
            var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
            BidiText.SetText(name, HrFormat.Name(line.NameEn, line.NameAr, language));
            var left = Forms.Note(line.Left == 0 ? RefundsText.AlreadyRefunded.For(language) : RefundsText.Left.Format(language, NumberText.Format(line.Left)));
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(name);
            texts.Children.Add(left);
            Quantity = new TextBox
            {
                Width = 84, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight, MaxLength = 5,
                IsEnabled = line.Left > 0, Text = fill && line.Left > 0 ? "1" : "",
            };
            damaged = Forms.Check(RefundsText.Damaged, false);
            damaged.IsEnabled = line.Left > 0;
            damaged.VerticalAlignment = VerticalAlignment.Center;
            var view = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(damaged, Dock.Right);
            DockPanel.SetDock(Quantity, Dock.Right);
            view.Children.Add(damaged);
            view.Children.Add(Quantity);
            view.Children.Add(texts);
            View = view;
        }

        public UIElement View { get; }

        public TextBox Quantity { get; }

        public RefundLineInput Input => new(line, Quantity.Text, damaged.IsChecked == true);
    }
}
