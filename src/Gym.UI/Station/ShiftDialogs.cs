using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Gym.Client;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI.Controls;
using Gym.UI.Shell;

namespace Gym.UI.Station;

/// <summary>Opening a box and counting it at the close (A1): the same two forms on the tills and at the reception.</summary>
public static class ShiftDialogs
{
    private const double Gap = 14;

    /// <summary>
    /// What is in the box now, per currency; <paramref name="open"/> opens the shift. True when it was opened.
    /// <paramref name="typed"/>: amounts already in the fields (smoke screenshots).
    /// </summary>
    public static async Task<bool> OpenAsync(PageContext context, WorkplaceDto? place, Func<CurrencyAmounts, Task> open, CurrencyAmounts? typed = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(open);
        var language = context.Language;
        var inputs = new CashInputs(language, typed);
        var content = new StackPanel();
        if (place?.CashBox is { } box)
        {
            content.Children.Add(Caption(StationSections.Name(box.NameEn, box.NameAr, language), strong: true));
            if (box.LastCount is { } last)
            {
                content.Children.Add(Caption(ShiftText.LastCount.Format(language, Money.Format(last.Counted, language), DateText.DateAndTime(last.At, language))));
            }
        }

        content.Children.Add(inputs.Row);
        return await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = ShiftText.OpenTitle,
            Message = ShiftText.OpenMessage,
            Content = content,
            PrimaryText = ShiftText.Open,
            Width = 540,
            OnPrimary = async () =>
            {
                var count = inputs.Read();
                if (!count.IsValid)
                {
                    return false;
                }

                if (count.Counted is not { } opening)
                {
                    inputs.Pounds.Error = ShiftText.OpeningRequired.For(language);
                    return false;
                }

                if (!await TryAsync(context, () => open(opening)).ConfigureAwait(true))
                {
                    return false;
                }

                context.Ui.Toast(ShiftText.Opened);
                return true;
            },
        }).ConfigureAwait(true);
    }

    /// <summary>
    /// The count at the close: what should be in the box, what was counted per currency with the difference at once, to whom
    /// the box is handed and (with <paramref name="goodsCount"/>) the stock count of the shift.
    /// </summary>
    public static async Task<ShiftSummaryDto?> CloseAsync(
        PageContext context, ShiftSummaryDto summary, WorkplaceDto? place, bool goodsCount, Func<CloseShiftRequest, Task<ShiftSummaryDto>> close,
        CurrencyAmounts? typed = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(close);
        var language = context.Language;
        var receivers = await ShiftDesk.ReceiversAsync(context.Api, summary.Shift.CashierId).ConfigureAwait(true);
        var counts = goodsCount ? await ShiftDesk.GoodsCountsAsync(context.Api, summary.Shift).ConfigureAwait(true) : [];
        var cash = ShiftDesk.Cash(summary);

        var content = new StackPanel();
        var expected = new Border { Padding = new Thickness(16, 10, 16, 10) };
        expected.SetResourceReference(FrameworkElement.StyleProperty, "Card.Inset");
        var expectedTexts = new StackPanel();
        var label = place?.CashBox is { } box
            ? ShiftText.Expected.For(language) + " · " + StationSections.Name(box.NameEn, box.NameAr, language)
            : ShiftText.Expected.For(language);
        expectedTexts.Children.Add(Caption(label));
        var amount = Caption(Money.Format(cash.Expected, language), strong: true);
        amount.FontSize = 20;
        amount.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
        expectedTexts.Children.Add(amount);
        if (cash.IsProvisional)
        {
            expectedTexts.Children.Add(Caption(ShiftText.Provisional.For(language)));
        }

        expected.Child = expectedTexts;
        content.Children.Add(expected);

        var inputs = new CashInputs(language, typed);
        inputs.Pounds.Hint = ShiftText.CountHint.For(language);
        content.Children.Add(inputs.Row);
        var difference = Caption("", strong: true);
        difference.Margin = new Thickness(2, 10, 2, 0);
        difference.Visibility = Visibility.Collapsed;
        content.Children.Add(difference);
        inputs.Changed += (_, _) => ShowDifference();
        ShowDifference();
        void ShowDifference()
        {
            var counted = inputs.Read().Counted;
            difference.Visibility = counted is null ? Visibility.Collapsed : Visibility.Visible;
            if (counted is not null)
            {
                var gap = counted.Minus(cash.Expected);
                difference.Text = ShiftDesk.DifferenceText(gap, language);
                difference.SetResourceReference(TextBlock.ForegroundProperty, ShiftDesk.DifferenceBrush(gap));
            }
        }

        var (handField, handBox) = Pick(
            ShiftText.HandTo.For(language), receivers.Select(s => (s.FullName, (int?)s.Id)).Prepend((ShiftText.Nobody.For(language), null)));
        var (goodsField, goodsBox) = Pick(
            ShiftText.GoodsCount.For(language),
            counts.Select(c => (ShiftText.GoodsCountChoice.Format(language, c.Id, DateText.Time(c.StartedAt)), (int?)c.Id)).Prepend((ShiftText.NoGoodsCount.For(language), null)));
        if (counts.Count > 0)
        {
            goodsBox.SelectedIndex = 1; // the newest one was made for this
            content.Children.Add(Columns(handField, goodsField));
        }
        else
        {
            goodsField.Hint = ShiftText.GoodsCountHint.For(language);
            content.Children.Add(goodsCount ? Columns(handField, goodsField) : handField);
        }

        var note = new TextBox { MaxLength = 500 };
        content.Children.Add(Field(ShiftText.Note.For(language), note));

        ShiftSummaryDto? closed = null;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = ShiftText.CloseTitle,
            Content = content,
            PrimaryText = ShiftText.Close,
            Tone = DialogTone.Gold,
            Width = 600,
            OnPrimary = async () =>
            {
                var count = inputs.Read();
                if (!count.IsValid)
                {
                    return false;
                }

                var request = new CloseShiftRequest(
                    Note: string.IsNullOrWhiteSpace(note.Text) ? null : note.Text.Trim(), Counted: count.Counted, HandToStaffId: Selected(handBox), StockCountId: Selected(goodsBox));
                if (!await TryAsync(context, async () => closed = await close(request).ConfigureAwait(true)).ConfigureAwait(true))
                {
                    return false;
                }

                var receiver = receivers.FirstOrDefault(r => r.Id == request.HandToStaffId)?.FullName;
                context.Ui.Toast(receiver is null ? ShiftText.Closed.For(language) : ShiftText.ClosedAndHanded.Format(language, receiver));
                return true;
            },
        }).ConfigureAwait(true);
        return closed;
    }

    private static async Task<bool> TryAsync(PageContext context, Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is GymApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            context.Ui.ShowError(ex);
            return false;
        }
    }

    private static int? Selected(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as int?;

    private static TextBlock Caption(string text, bool strong = false)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None, Margin = new Thickness(0, 2, 0, 0) };
        block.SetResourceReference(FrameworkElement.StyleProperty, strong ? "Text.Strong" : "Text.Caption");
        return block;
    }

    private static FormField Field(string label, UIElement input)
    {
        AutomationProperties.SetName(input, label);
        return new FormField { Label = label, Content = input, Margin = new Thickness(0, Gap, 0, 0) };
    }

    private static (FormField Field, ComboBox Box) Pick(string label, IEnumerable<(string Text, int? Id)> choices)
    {
        var box = new ComboBox();
        foreach (var (text, id) in choices)
        {
            box.Items.Add(new ComboBoxItem { Content = text, Tag = id });
        }

        box.SelectedIndex = 0;
        return (Field(label, box), box);
    }

    private static Grid Columns(UIElement first, UIElement second)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(second, 2);
        grid.Children.Add(first);
        grid.Children.Add(second);
        return grid;
    }

    /// <summary>The cash in pounds and in dollars, side by side.</summary>
    private sealed class CashInputs
    {
        private readonly AppLanguage language;
        private readonly TextBox pounds = new() { FlowDirection = FlowDirection.LeftToRight, MaxLength = 18 };
        private readonly TextBox dollars = new() { FlowDirection = FlowDirection.LeftToRight, MaxLength = 18 };

        public CashInputs(AppLanguage language, CurrencyAmounts? typed)
        {
            pounds.Text = typed is null ? "" : Money.FormatAmount(Currency.Syp, typed.Syp);
            dollars.Text = typed is null ? "" : Money.FormatAmount(Currency.Usd, typed.Usd);
            this.language = language;
            Pounds = Field(ShiftText.Pounds.For(language), pounds);
            Dollars = Field(ShiftText.Dollars.For(language), dollars);
            Row = Columns(Pounds, Dollars);
            pounds.TextChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
            dollars.TextChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        }

        public event EventHandler? Changed;

        public FormField Pounds { get; }

        public FormField Dollars { get; }

        public Grid Row { get; }

        /// <summary>What was typed; the errors show under the fields.</summary>
        public CashCount Read()
        {
            var count = CashCount.Read(pounds.Text, dollars.Text);
            Pounds.Error = count.PoundsError?.For(language);
            Dollars.Error = count.DollarsError?.For(language);
            return count;
        }
    }
}
