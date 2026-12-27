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
    /// What is in the box now, per currency, next to what the system says and the difference while typing (it never blocks);
    /// <paramref name="open"/> opens the shift. True when it was opened. <paramref name="typed"/>: amounts already in the
    /// fields, <paramref name="offline"/>: as without the server (smoke screenshots).
    /// </summary>
    public static async Task<bool> OpenAsync(
        PageContext context, WorkplaceDto? place, Func<CurrencyAmounts, Task> open, CurrencyAmounts? typed = null, bool offline = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(open);
        var language = context.Language;
        var inputs = new CashInputs(language, typed);
        var content = new StackPanel();
        var box = place?.CashBox;
        if (box is { BalanceHidden: false })
        {
            var notes = new List<string>();
            if (box.LastCount is { } last)
            {
                notes.Add(ShiftText.LastCount.Format(language, Money.Format(last.Counted, language), DateText.DateAndTime(last.At, language)));
            }
            else if (ShiftDesk.IsFirstCount(box))
            {
                notes.Add(ShiftText.FirstCount.For(language));
            }

            if (offline || context.Sync is { IsOnline: false } or { PendingCount: > 0 })
            {
                notes.Add(ShiftText.Provisional.For(language));
            }

            content.Children.Add(InTheBox(ShiftText.SystemSays, box, box.Balance, notes, language));
        }
        else if (box is not null)
        {
            content.Children.Add(Caption(StationSections.Name(box.NameEn, box.NameAr, language), strong: true));
        }

        content.Children.Add(inputs.Row);
        content.Children.Add(Difference(inputs, counted => ShiftDesk.OpeningGap(box, counted), language));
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
        var notes = new List<string>();
        if (ShiftDesk.OpeningDifferenceLine(cash, language) is { } atOpening)
        {
            notes.Add(atOpening);
        }

        if (cash.IsProvisional)
        {
            notes.Add(ShiftText.Provisional.For(language));
        }

        content.Children.Add(InTheBox(ShiftText.Expected, place?.CashBox, cash.Expected, notes, language));

        var inputs = new CashInputs(language, typed);
        inputs.Pounds.Hint = ShiftText.CountHint.For(language);
        content.Children.Add(inputs.Row);
        content.Children.Add(Difference(inputs, counted => counted.Minus(cash.Expected), language));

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

    /// <summary>What should be in the box: the big amounts, the box's name and the notes under them.</summary>
    private static Border InTheBox(LocalText label, CashBoxDto? box, CurrencyAmounts amounts, IEnumerable<string> notes, AppLanguage language)
    {
        var texts = new StackPanel();
        texts.Children.Add(Caption(box is null ? label.For(language) : label.For(language) + " · " + StationSections.Name(box.NameEn, box.NameAr, language)));
        var amount = Caption(Money.Format(amounts, language), strong: true);
        amount.FontSize = 20;
        amount.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
        texts.Children.Add(amount);
        foreach (var note in notes)
        {
            texts.Children.Add(Caption(note));
        }

        var card = new Border { Padding = new Thickness(16, 10, 16, 10), Child = texts };
        card.SetResourceReference(FrameworkElement.StyleProperty, "Card.Inset");
        return card;
    }

    /// <summary>"Short 5,000 SYP" under the fields, at once while typing; hidden while <paramref name="gap"/> gives nothing.</summary>
    private static TextBlock Difference(CashInputs inputs, Func<CurrencyAmounts, CurrencyAmounts?> gap, AppLanguage language)
    {
        var text = Caption("", strong: true);
        text.Margin = new Thickness(2, 10, 2, 0);
        void Show()
        {
            var difference = inputs.Read().Counted is { } counted ? gap(counted) : null;
            text.Visibility = difference is null ? Visibility.Collapsed : Visibility.Visible;
            if (difference is not null)
            {
                text.Text = ShiftDesk.DifferenceText(difference, language);
                text.SetResourceReference(TextBlock.ForegroundProperty, ShiftDesk.DifferenceBrush(difference));
            }
        }

        inputs.Changed += (_, _) => Show();
        Show();
        return text;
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
