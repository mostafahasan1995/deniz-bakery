using System.Net;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gym.Client;
using Gym.Contracts;
using Gym.UI;
using Gym.UI.Controls;
using Gym.UI.Shell;
using Gym.UI.Station;

namespace Gym.Cafeteria.Pages;

/// <summary>
/// A2: the till's employee gives the money of a sale back (all or some of its items), when the manager allows it
/// (<c>cafeteria.refund</c>). The money leaves the box of the employee's own open shift; a sale on account lowers the debt.
/// No box and no balance is shown.
/// </summary>
internal static class RefundAtTillDialog
{
    /// <summary>The saved refund; null when nothing was refunded.</summary>
    /// <param name="fill">Smoke screenshots: one piece of the first item, with a reason.</param>
    public static async Task<RefundDto?> ShowAsync(PageContext context, long saleId, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        var language = context.Language;
        if (context.Sync is { IsOnline: false } && !context.IsSample)
        {
            context.Ui.Toast(RefundText.NeedsServer, ToastKind.Warning);
            return null;
        }

        ReceiptDto sale;
        IReadOnlyList<RefundDto> before;
        try
        {
            sale = await context.Api.GetSaleAsync(saleId).ConfigureAwait(true);
            before = await context.Api.GetSaleRefundsAsync(saleId).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Any failure is shown as a toast; the page stays usable.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            context.Ui.Toast(Describe(ex, language), ToastKind.Error);
            return null;
        }

        var lines = SaleRefunds.Lines(sale, before);
        if (lines.All(l => l.Left == 0))
        {
            context.Ui.Toast(RefundText.NothingLeft, ToastKind.Warning);
            return null;
        }

        var rows = lines.Select((l, i) => new RefundLineRow(l, language, fill && i == 0 ? 1 : 0)).ToList();
        var total = Text("Text.Strong", "Brush.Gold");
        total.FontSize = 17;
        void ShowTotal()
        {
            var (wanted, _) = SaleRefunds.Wanted(rows.Select(r => r.Input).ToList());
            var amount = Money.Format(sale.Currency, wanted.Count == 0 ? 0m : SaleRefunds.Amount(sale, before, wanted), language);
            total.Text = sale.IsOnAccount ? RefundText.OffDebt.Format(language, amount, sale.DebtorName) : RefundText.GivesBack.Format(language, amount);
        }

        var content = new StackPanel();
        foreach (var row in rows)
        {
            row.Quantity.TextChanged += (_, _) => ShowTotal();
            content.Children.Add(row.View);
        }

        ShowTotal();
        var all = new Button { Content = RefundText.AllItems.For(language), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 12) };
        all.SetResourceReference(FrameworkElement.StyleProperty, "Button.Secondary");
        ThemeAssist.SetIcon(all, UiIcons.Check);
        all.Click += (_, _) => rows.ForEach(r => r.FillAll());
        content.Children.Add(all);
        content.Children.Add(total);
        if (!sale.IsOnAccount)
        {
            var from = Text("Text.Caption", null);
            from.Text = RefundText.FromYourBox.For(language);
            content.Children.Add(from);
        }

        var reason = new TextBox { MaxLength = 200, Text = fill ? RefundText.Damaged.For(language) : "" };
        AutomationProperties.SetName(reason, RefundText.Reason.For(language));
        var field = new FormField { Label = RefundText.Reason.For(language), Content = reason, Margin = new Thickness(0, 12, 0, 0) };
        content.Children.Add(field);
        var error = Text("Text.Body", "Brush.Bad");
        error.Margin = new Thickness(2, 10, 2, 0);
        error.Visibility = Visibility.Collapsed;
        content.Children.Add(error);
        void ShowError(string? text)
        {
            error.Text = text ?? "";
            error.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        }

        var requestId = Guid.NewGuid(); // one per opened form: a retry never pays twice
        RefundDto? saved = null;
        LocalText title = new(
            RefundText.SaleTitle.Format(AppLanguage.English, SyncText.ReceiptNumber(sale.Number, sale.LocalNumber, AppLanguage.English)),
            RefundText.SaleTitle.Format(AppLanguage.Arabic, SyncText.ReceiptNumber(sale.Number, sale.LocalNumber, AppLanguage.Arabic)));
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = title,
            Message = RefundText.SaleMessage,
            Content = content,
            PrimaryText = RefundText.Refund,
            Tone = DialogTone.Gold,
            Width = 560,
            OnPrimary = async () =>
            {
                var result = SaleRefunds.AtTill(rows.Select(r => r.Input).ToList(), reason.Text, requestId);
                ShowError(result.LinesError?.For(language));
                field.Error = result.ReasonMissing ? RefundText.ReasonNeeded.For(language) : null;
                if (result.Request is not { } request)
                {
                    return false;
                }

                try
                {
                    saved = (await context.Api.RefundSaleAsync(saleId, request).ConfigureAwait(true)).Item;
                    context.Ui.Toast(RefundText.Saved.Format(language, saved.Number));
                    return true;
                }
#pragma warning disable CA1031 // The reason stays on the form, which can be sent again.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    ShowError(Describe(ex, language));
                    return false;
                }
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>Why it was not done, in words for the till.</summary>
    internal static string Describe(Exception error, AppLanguage language) => (error switch
    {
        GymApiException { Code: "no_open_shift" } => RefundText.NoOpenShift,
        GymApiException { Code: "not_own_box" } => RefundText.NotOwnBox,
        GymApiException { Code: "invalid_refund" } => RefundText.Invalid,
        GymApiException { StatusCode: HttpStatusCode.Forbidden } => CafeteriaStationText.ActionNotAllowed,
        _ => ErrorText.IsConnectionFailure(error) ? RefundText.NeedsServer : (LocalText?)null,
    })?.For(language) ?? ErrorText.Describe(error, language);

    private static TextBlock Text(string style, string? brush)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
        text.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (brush is not null)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, brush);
        }

        return text;
    }
}
