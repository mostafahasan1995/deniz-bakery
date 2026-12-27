using System.Windows;
using System.Windows.Automation;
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
/// "تفريغ الصناديق" (A2): one form with every box, what the system says is in it, what was counted, what is taken, what
/// stays and the difference, per currency. Everything is taken unless the person writes less.
/// </summary>
internal static class CollectionDialog
{
    /// <summary>The form. The saved record, or null: nothing was saved.</summary>
    /// <param name="page">The page that opens it.</param>
    /// <param name="fill">Smoke screenshots: a box that is short and one that keeps its change.</param>
    public static async Task<CashCollectionDto?> ShowAsync(PageView page, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        var language = context.Language;
        if (await AccountingUi.TryAsync(page, async () => new
            {
                Boxes = await context.Api.GetCashBoxesAsync().ConfigureAwait(true),
                Staff = await context.Api.GetColleaguesAsync().ConfigureAwait(true),
            }).ConfigureAwait(true) is not { } data)
        {
            return null;
        }

        var me = context.Session.Staff;
        var staff = data.Staff.Select(s => new Choice(s.Id, s.FullName)).ToList();
        if (data.Staff.All(s => s.Id != me.Id))
        {
            staff.Insert(0, new Choice(me.Id, me.FullName));
        }

        var target = CollectionForm.DefaultTarget(data.Boxes);
        var into = Forms.Pick(CollectionsText.IntoBox, AccountingUi.BoxChoices(data.Boxes, language), target);
        var takenBy = Forms.Pick(CollectionsText.TakenBy, staff, me.Id);
        var note = Forms.Text(FinanceText.NoteOptional, maxLength: 200);
        var warning = FinanceUi.Caption("", "Brush.Warning");
        var error = FinanceUi.Caption("", "Brush.Bad");
        error.Visibility = Visibility.Collapsed;
        var table = new BoxTable(CollectionForm.Boxes(data.Boxes, target), target, language);
        table.Changed += (_, _) =>
        {
            var more = table.TakesMore;
            warning.Text = string.Join("\n", more.Select(b => CollectionsText.TakesMore.Format(language, b)));
            warning.Visibility = more.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            error.Visibility = Visibility.Collapsed;
        };
        into.Box.SelectionChanged += (_, _) => table.Target = FinanceUi.SelectedId(into.Box);
        if (fill)
        {
            table.FillForSmoke();
        }

        table.Refresh();
        var bar = new WrapPanel();
        foreach (var (text, icon, action) in new (LocalText, System.Windows.Media.Geometry, Action)[]
                 {
                     (CollectionsText.AllMatch, UiIcons.Check, table.CountAll),
                     (CollectionsText.TakeAll, AccountingIcons.Safe, () => table.Take(everything: true)),
                     (CollectionsText.TakeNothing, UiIcons.Minus, () => table.Take(everything: false)),
                 })
        {
            var button = AccountingUi.Button(text, icon, "Button.Secondary", () =>
            {
                action();
                return Task.CompletedTask;
            });
            button.Margin = new Thickness(0, 0, 10, 6);
            bar.Children.Add(button);
        }

        var requestId = Guid.NewGuid(); // one per opened form: a retry never empties the boxes twice
        CashCollectionDto? saved = null;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = CollectionsText.Page,
            Message = CollectionsText.Message,
            Content = Forms.Stack(Forms.Columns(into.Field, takenBy.Field), bar, table.View, warning, error, note.Field),
            PrimaryText = CollectionsText.Empty,
            Width = 920,
            OnPrimary = async () =>
            {
                var result = CollectionForm.Request(table.Inputs, FinanceUi.SelectedId(into.Box), FinanceUi.SelectedId(takenBy.Box), note.Box.Text, requestId);
                error.Text = result.Error?.For(language) ?? "";
                error.Visibility = result.Error is null ? Visibility.Collapsed : Visibility.Visible;
                if (result.Request is not { } request
                    || await AccountingUi.TryAsync(page, () => context.Api.CreateCashCollectionAsync(request)).ConfigureAwait(true) is not { } done)
                {
                    return false;
                }

                AccountingUi.Saved(context, CollectionsText.Saved.Format(language, done.Item.Number), done.Warnings);
                saved = done.Item;
                return true;
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>A record opened by its id (from a statement line); true when it was cancelled.</summary>
    public static async Task<bool> OpenAsync(PageView page, int id) =>
        await AccountingUi.TryAsync(page, () => page.Context.Api.GetCashCollectionAsync(id)).ConfigureAwait(true) is { } collection
        && await OpenAsync(page, collection).ConfigureAwait(true);

    /// <summary>The official receipt: print it for the signatures, or cancel the whole record with a reason.</summary>
    public static Task<bool> OpenAsync(PageView page, CashCollectionDto collection) =>
        SlipDialog.ShowAsync(
            page, collection, CollectionsText.Page, SlipLayout.CashCollection,
            new SlipAction<CashCollectionDto>(
                CollectionsText.Cancel, UiIcons.Close,
                c => c.Cancelled is null && AccountingUi.Allows(page, PermissionNames.AccountingCancel),
                c => AccountingUi.CancelAsync(
                    page, FinanceUi.Both(l => CollectionsText.CancelTitle.Format(l, c.Number)), CollectionsText.Cancel,
                    request => page.Context.Api.CancelCashCollectionAsync(c.Id, request))));

    /// <summary>The boxes in a table: two lines each, pounds over dollars.</summary>
    private sealed class BoxTable
    {
        private static readonly double[] Widths = [1.5, 1.05, 1.15, 1.15, 1.05, 1.05];
        private readonly AppLanguage language;
        private readonly List<BoxRow> rows;
        private readonly Figure[] totals = [new(), new(), new(), new(), new()];
        private int? target;

        public BoxTable(IReadOnlyList<CashBoxDto> boxes, int? target, AppLanguage language)
        {
            this.language = language;
            this.target = target;
            rows = boxes.Select(b => new BoxRow(b, CollectionForm.IsChosenAtFirst(b, target), language, this)).ToList();
            LocalText[] headers =
            [
                CollectionsText.ColumnBox, CollectionsText.ColumnSystem, CollectionsText.ColumnCounted, CollectionsText.ColumnTaken, CollectionsText.ColumnStays,
                CollectionsText.ColumnDifference,
            ];
            View.Children.Add(Line(headers.Select(h => Text(h.For(language), "Text.Caption")).ToList<UIElement>()));
            foreach (var row in rows)
            {
                View.Children.Add(row.View);
            }

            List<UIElement> sums = [Text(CollectionsText.Total.For(language), "Text.Strong"), .. totals.Select(t => t.View)];
            View.Children.Add(Line(sums, "Brush.Inset"));
        }

        public event EventHandler? Changed;

        public StackPanel View { get; } = new();

        public IReadOnlyList<CollectionInput> Inputs => rows.Select(r => r.Input).ToList();

        /// <summary>The names of the chosen boxes more is taken from than was counted.</summary>
        public IReadOnlyList<string> TakesMore => rows.Where(r => r.Input.IsChosen && CollectionForm.Figures(r.Input, target).TakesMore).Select(r => r.Name).ToList();

        public int? Target
        {
            set
            {
                target = value;
                Refresh();
            }
        }

        public void Take(bool everything)
        {
            rows.ForEach(r => r.Take(everything));
            Refresh();
        }

        /// <summary>Every chosen box was counted and holds what its fields say.</summary>
        public void CountAll()
        {
            rows.Where(r => r.Input.IsChosen).ToList().ForEach(r => r.Count());
            Refresh();
        }

        /// <summary>The first chosen box 10,000 pounds short, the second keeps 50,000 of its change and was not counted, the others match.</summary>
        public void FillForSmoke()
        {
            var chosen = rows.Where(r => r.Input.IsChosen).ToList();
            chosen.FirstOrDefault()?.TypeCount(-10_000);
            chosen.Skip(1).FirstOrDefault()?.Leave(50_000);
            chosen.Skip(2).ToList().ForEach(r => r.Count());
        }

        public void Refresh()
        {
            rows.ForEach(r => r.Refresh(target));
            var sums = CollectionForm.Totals(Inputs, target);
            totals[0].Show(sums.Balance, language, "Brush.Text");
            totals[1].Show(sums.Counted, language, "Brush.Text");
            totals[2].Show(sums.Taken, language, "Brush.Gold");
            totals[3].Show(sums.Stays, language, "Brush.Text");
            ShowDifference(totals[4], sums.Difference, isCounted: sums.Difference is not null, language);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The difference of a counted box; "Not counted" says that nothing is known.</summary>
        public static void ShowDifference(Figure figure, CurrencyAmounts? difference, bool isCounted, AppLanguage language)
        {
            if (isCounted)
            {
                figure.ShowSigned(difference ?? CurrencyAmounts.Zero, language);
            }
            else
            {
                figure.Say(CollectionsText.NotCounted.For(language), "Brush.TextTertiary");
            }
        }

        /// <summary>One line of the table: the box, then five columns.</summary>
        public static Border Line(IReadOnlyList<UIElement> cells, string? background = null)
        {
            var grid = new Grid();
            for (var i = 0; i < cells.Count; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Widths[i], GridUnitType.Star) });
                if (cells[i] is FrameworkElement cell)
                {
                    cell.Margin = new Thickness(i == 0 ? 4 : 10, 0, 0, 0);
                    cell.VerticalAlignment = VerticalAlignment.Center;
                }

                Grid.SetColumn(cells[i], i);
                grid.Children.Add(cells[i]);
            }

            var line = new Border { Child = grid, Padding = new Thickness(4, 6, 4, 6), BorderThickness = new Thickness(0, 0, 0, 1) };
            line.SetResourceReference(Border.BorderBrushProperty, "Brush.Line");
            if (background is not null)
            {
                line.SetResourceReference(Border.BackgroundProperty, background);
            }

            return line;
        }

        private static TextBlock Text(string text, string style)
        {
            var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
            block.SetResourceReference(FrameworkElement.StyleProperty, style);
            return block;
        }
    }

    /// <summary>Two amounts one over the other; a long one gets smaller, never cut.</summary>
    private sealed class Figure
    {
        private readonly TextBlock syp = Amount();
        private readonly TextBlock usd = Amount();

        public Figure()
        {
            foreach (var text in new[] { syp, usd })
            {
                View.Children.Add(new Viewbox
                {
                    Child = text, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 3),
                });
            }
        }

        public StackPanel View { get; } = new();

        public void Show(CurrencyAmounts? amounts, AppLanguage language, string brush)
        {
            foreach (var (text, currency) in new[] { (syp, Currency.Syp), (usd, Currency.Usd) })
            {
                text.Text = amounts is null ? AdminText.Dash.For(language)
                    : Money.Format(currency, amounts.In(currency), language);
                text.SetResourceReference(TextBlock.ForegroundProperty, brush);
            }
        }

        /// <summary>Amounts with their sign, each currency in its own colour: a shortage in one says nothing about the other.</summary>
        public void ShowSigned(CurrencyAmounts amounts, AppLanguage language)
        {
            foreach (var (text, currency) in new[] { (syp, Currency.Syp), (usd, Currency.Usd) })
            {
                var amount = amounts.In(currency);
                text.Text = CollectionForm.Signed(currency, amount, language);
                text.SetResourceReference(TextBlock.ForegroundProperty, CollectionForm.DifferenceBrush(CurrencyAmounts.Of(currency, amount)));
            }
        }

        /// <summary>Words instead of the amounts.</summary>
        public void Say(string words, string brush)
        {
            syp.Text = words;
            usd.Text = "";
            syp.SetResourceReference(TextBlock.ForegroundProperty, brush);
        }

        private static TextBlock Amount()
        {
            var text = new TextBlock { TextTrimming = TextTrimming.None, FontSize = 14 };
            text.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
            return text;
        }
    }

    private sealed class BoxRow
    {
        private readonly CashBoxDto box;
        private readonly BoxTable table;
        private readonly AppLanguage language;
        private readonly CheckBox check;
        private readonly TextBlock caption = FinanceUi.Caption("");
        private readonly CheckBox countedCheck;
        private readonly TextBox countedSyp;
        private readonly TextBox countedUsd;
        private readonly TextBox takenSyp;
        private readonly TextBox takenUsd;
        private readonly StackPanel counted;
        private readonly StackPanel taken;
        private readonly Figure balance = new();
        private readonly Figure stays = new();
        private readonly Figure difference = new();
        private bool takenTyped;
        private bool updating;

        public BoxRow(CashBoxDto box, bool chosen, AppLanguage language, BoxTable table)
        {
            this.box = box;
            this.table = table;
            this.language = language;
            Name = HrFormat.Name(box.NameEn, box.NameAr, language);
            check = new CheckBox { Content = Name, IsChecked = chosen };
            countedCheck = new CheckBox { Content = CollectionsText.Counted.For(language), Margin = new Thickness(0, 4, 0, 0) };
            AutomationProperties.SetName(countedCheck, CollectionsText.Counted.For(language) + ": " + Name);
            var first = new StackPanel();
            first.Children.Add(check);
            first.Children.Add(caption);
            first.Children.Add(countedCheck);
            countedSyp = NewInput(CollectionsText.ColumnCounted, Currency.Syp);
            countedUsd = NewInput(CollectionsText.ColumnCounted, Currency.Usd);
            takenSyp = NewInput(CollectionsText.ColumnTaken, Currency.Syp);
            takenUsd = NewInput(CollectionsText.ColumnTaken, Currency.Usd);
            counted = Two(countedSyp, countedUsd);
            taken = Two(takenSyp, takenUsd);
            ShowBalanceAsCount(always: true);
            Follow(box.Balance);
            check.Click += (_, _) => table.Refresh();
            countedCheck.Click += (_, _) => OnCountedClick();
            foreach (var input in new[] { countedSyp, countedUsd })
            {
                input.TextChanged += (_, _) => OnTyped(isCount: true);
                input.LostKeyboardFocus += (_, _) => ShowBalanceAsCount(always: false); // an empty one is its balance: show it
            }

            takenSyp.TextChanged += (_, _) => OnTyped(isCount: false);
            takenUsd.TextChanged += (_, _) => OnTyped(isCount: false);
            View = BoxTable.Line([first, balance.View, counted, taken, stays.View, difference.View]);
        }

        public string Name { get; }

        public UIElement View { get; }

        public CollectionInput Input => new(box, check.IsChecked == true, countedSyp.Text, countedUsd.Text, countedCheck.IsChecked == true, takenSyp.Text, takenUsd.Text);

        /// <summary>Everything that was counted, or nothing. The table refreshes afterwards.</summary>
        public void Take(bool everything)
        {
            takenTyped = !everything;
            Follow(everything ? CollectionForm.Figures(Input, null).Counted ?? CurrencyAmounts.Zero : CurrencyAmounts.Zero);
        }

        /// <summary>It was counted, and holds what the fields say.</summary>
        public void Count() => countedCheck.IsChecked = true;

        /// <summary>Smoke screenshots: the pounds counted differ by <paramref name="pounds"/>.</summary>
        public void TypeCount(decimal pounds) => countedSyp.Text = CollectionForm.Plain(Currency.Syp, box.Balance.Syp + pounds);

        /// <summary>Smoke screenshots: these pounds stay in the box.</summary>
        public void Leave(decimal pounds) => takenSyp.Text = CollectionForm.Plain(Currency.Syp, box.Balance.Syp - pounds);

        public void Refresh(int? target)
        {
            var chosen = check.IsChecked == true;
            var receives = box.Id == target;
            var figures = CollectionForm.Figures(Input, target);
            caption.Text = receives ? CollectionsText.Receives.For(language)
                : box.OpenShiftStaff is { } onShift ? CashBoxesText.OpenShift.Format(language, onShift)
                : box.LastCount is { } last ? CashBoxesText.LastCount.Format(language, DateText.ShortDate(HrFormat.LocalDay(last.At), language), last.By)
                : box.Kind == CashBoxKind.Bank ? CashBoxesText.KindBank.For(language)
                : "";
            caption.Visibility = caption.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

            // A box that is not chosen is one short line: its name and what it holds.
            counted.Visibility = countedCheck.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
            taken.Visibility = chosen && !receives ? Visibility.Visible : Visibility.Collapsed;
            stays.View.Visibility = difference.View.Visibility = counted.Visibility;
            balance.Show(box.Balance, language, AccountingFormat.IsBelowZero(box.Balance) ? "Brush.Bad" : "Brush.Text");
            stays.Show(figures.Stays, language, figures.TakesMore ? "Brush.Bad" : "Brush.Text");
            BoxTable.ShowDifference(difference, figures.Difference, figures.IsCounted, language);
            Mark(countedSyp, figures.CountedSypError);
            Mark(countedUsd, figures.CountedUsdError);
            Mark(takenSyp, figures.TakenSypError);
            Mark(takenUsd, figures.TakenUsdError);
        }

        /// <summary>A red border, and the reason in the tooltip, on an amount that cannot be read.</summary>
        private void Mark(TextBox input, LocalText? error)
        {
            input.ToolTip = error?.For(language);
            if (error is null)
            {
                input.ClearValue(Control.BorderBrushProperty);
            }
            else
            {
                input.SetResourceReference(Control.BorderBrushProperty, "Brush.Bad");
            }
        }

        private void OnTyped(bool isCount)
        {
            if (updating)
            {
                return;
            }

            if (isCount)
            {
                countedCheck.IsChecked = true;
                if (!takenTyped && CollectionForm.Figures(Input, null).Counted is { } value)
                {
                    Follow(value); // everything counted is taken until the person writes another amount
                }
            }
            else
            {
                takenTyped = true;
            }

            table.Refresh();
        }

        /// <summary>The tick: counted as the fields say; without it the box is not counted and shows its balance again.</summary>
        private void OnCountedClick()
        {
            if (countedCheck.IsChecked != true)
            {
                ShowBalanceAsCount(always: true);
                if (!takenTyped)
                {
                    Follow(box.Balance);
                }
            }

            table.Refresh();
        }

        /// <summary>Writes the balance in the counted fields: in both, or only in an empty one.</summary>
        private void ShowBalanceAsCount(bool always)
        {
            updating = true;
            foreach (var (input, currency) in new[] { (countedSyp, Currency.Syp), (countedUsd, Currency.Usd) })
            {
                if (always || string.IsNullOrWhiteSpace(input.Text))
                {
                    input.Text = CollectionForm.Plain(currency, box.Balance.In(currency));
                }
            }

            updating = false;
        }

        private void Follow(CurrencyAmounts amounts)
        {
            updating = true;
            takenSyp.Text = CollectionForm.Plain(Currency.Syp, amounts.Syp);
            takenUsd.Text = CollectionForm.Plain(Currency.Usd, amounts.Usd);
            updating = false;
        }

        private TextBox NewInput(LocalText column, Currency currency)
        {
            var input = new TextBox
            {
                FlowDirection = FlowDirection.LeftToRight, MaxLength = 18, MinHeight = 34, Height = 34, Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 2, 0, 2),
            };
            AutomationProperties.SetName(input, CollectionsText.InputName.Format(
                language, column.For(language), Name, (currency == Currency.Syp ? AccountingUiText.Pounds : AccountingUiText.Dollars).For(language)));
            input.GotKeyboardFocus += (_, _) => input.SelectAll();
            return input;
        }

        private static StackPanel Two(UIElement first, UIElement second)
        {
            var panel = new StackPanel();
            panel.Children.Add(first);
            panel.Children.Add(second);
            return panel;
        }
    }
}
