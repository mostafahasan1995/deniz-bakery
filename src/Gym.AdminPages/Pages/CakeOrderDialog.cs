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

/// <summary>The forms of a cake order: taking (or changing) it, the delivery with the rest paid, the cancelling. Null: nothing was saved.</summary>
internal static class CakeOrderDialog
{
    private const string FirstCake = "cake-decorated";

    public static async Task<CakeOrderDto?> ShowAsync(PageView page, CakeOrderDto? order, bool sample = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        var language = context.Language;
        if (await AccountingUi.TryAsync(page, () => context.Api.GetProductsAsync()).ConfigureAwait(true) is not { } products)
        {
            return null;
        }

        var cakes = products.Where(p => p.IsForSale || p.Id == order?.ProductId).ToList();
        var start = order?.ProductId ?? (cakes.FirstOrDefault(p => p.Icon == FirstCake) ?? cakes.FirstOrDefault(p => p.Options?.Any(o => o.Kind == ProductOptionKind.Custom) == true))?.Id;
        var currency = order?.PriceCurrency ?? ExchangeRates.Current.InputCurrency;
        var due = order?.DueAt.ToLocalTime() ?? DateTime.Today.AddDays(1).AddHours(17);

        var name = Forms.Text(CakeOrdersText.Customer, order?.CustomerName, maxLength: 120);
        var phone = Forms.Text(CakeOrdersText.Phone, order?.Phone, leftToRight: true, maxLength: 30);
        var cake = Forms.Pick(CakeOrdersText.Cake, cakes.Select(p => new Choice(p.Id, HrFormat.Name(p.NameEn, p.NameAr, language))), start);
        var way = Forms.Pick(CakeOrdersText.Way, [], null);
        var described = Forms.Text(CakeOrdersText.Described, order?.OptionName, maxLength: SellingRules.OptionTextMaxLength);
        var people = Forms.Text(CakeOrdersText.People, order?.People?.ToString(CultureInfo.InvariantCulture), leftToRight: true, maxLength: 4);
        var onCake = Forms.Text(CakeOrdersText.OnCake, order?.CakeText, maxLength: CakeOrder.TextMaxLength);
        var note = Forms.Text(CakeOrdersText.Note, order?.Note, maxLength: CakeOrder.NoteMaxLength);
        var day = Forms.Date(CakeOrdersText.DueDay, DateOnly.FromDateTime(due));
        var hour = Forms.Pick(CakeOrdersText.DueTime, Hours(TimeOnly.FromDateTime(due)), TimeOnly.FromDateTime(due));
        var price = Forms.Text(CakeOrdersText.Price, order is null ? null : MoneyInput.Plain(currency, order.Price), leftToRight: true, maxLength: 18);
        var deposit = Forms.Text(CakeOrdersText.DepositPaid, leftToRight: true, hint: CakeOrdersText.DepositHint, maxLength: 18);
        var past = FinanceUi.Caption(CakeOrdersText.PastDue.For(language), "Brush.Warning");

        cake.Box.SelectionChanged += (_, _) => ShowWays(null);
        way.Box.SelectionChanged += (_, _) => ShowWay(typed: false);
        day.Box.SelectedDateChanged += (_, _) => ShowDue();
        hour.Box.SelectionChanged += (_, _) => ShowDue();
        ShowWays(order?.OptionId);
        if (order is not null)
        {
            price.Box.Text = MoneyInput.Plain(currency, order.Price);
        }

        ShowDue();
        if (sample)
        {
            (name.Box.Text, phone.Box.Text, onCake.Box.Text) = ("سمر", "0900000021", "كل عام وأنت بخير");
            way.Box.SelectedIndex = 2;
            deposit.Box.Text = currency == Currency.Usd ? "3" : "50000";
        }

        CakeOrderDto? saved = null;
        var requestId = Guid.NewGuid(); // the same order when Save is pressed again
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = order is null ? CakeOrdersText.New : FinanceUi.Both(l => CakeOrdersText.Edit.Format(l, order.Number)),
            Width = 900,
            Content = Forms.Stack(
                Forms.Columns(name.Field, phone.Field, people.Field), Forms.Columns(cake.Field, way.Field, onCake.Field), described.Field,
                Forms.Columns(day.Field, hour.Field, note.Field), past, Forms.Columns(price.Field, order is null ? deposit.Field : new Border(), new Border())),
            PrimaryText = CommonText.Save,
            OnPrimary = async () =>
            {
                var (customer, nameError) = FormChecks.Required(name.Box.Text);
                name.Field.Error = nameError?.For(language);
                var (charged, priceError) = FinanceForms.PositiveAmount(price.Box.Text, currency);
                price.Field.Error = priceError?.For(language);
                var (paid, paidError) = string.IsNullOrWhiteSpace(deposit.Box.Text) ? (0m, null) : FinanceForms.PositiveAmount(deposit.Box.Text, currency);
                deposit.Field.Error = paidError?.For(language);
                var (count, peopleError) = string.IsNullOrWhiteSpace(people.Box.Text) ? (null, null) : FormChecks.WholeNumber(people.Box.Text, 1, 1000);
                people.Field.Error = peopleError?.For(language);
                day.Field.Error = FinanceUi.SelectedDay(day.Box) is null ? AdminText.Required.For(language) : null;
                if (customer is null || charged is not { } total || paid is not { } advance || peopleError is not null || FinanceUi.SelectedId(cake.Box) is not { } product || Due() is not { } at)
                {
                    return false;
                }

                var option = Option();
                var request = new SaveCakeOrderRequest(
                    customer, FormChecks.Optional(phone.Box.Text), product, option?.Id, described.Field.Visibility == Visibility.Visible ? FormChecks.Optional(described.Box.Text) : null, count,
                    FormChecks.Optional(onCake.Box.Text), FormChecks.Optional(note.Box.Text), at.ToUniversalTime(), total, advance, RequestId: requestId);
                saved = await AccountingUi.TryAsync(page, () => order is null ? context.Api.CreateCakeOrderAsync(request) : context.Api.UpdateCakeOrderAsync(order.Id, request)).ConfigureAwait(true);
                return saved is not null;
            },
        }).ConfigureAwait(true);
        return saved;

        ProductDto? Product() => cakes.FirstOrDefault(p => p.Id == FinanceUi.SelectedId(cake.Box));

        ProductOptionDto? Option() => Product()?.Options?.FirstOrDefault(o => o.Id == FinanceUi.SelectedId(way.Box));

        DateTime? Due() => FinanceUi.SelectedDay(day.Box) is { } date && hour.Box.SelectedItem is Choice { Value: TimeOnly time } ? date.ToDateTime(time, DateTimeKind.Local) : null;

        void ShowDue() => past.Visibility = Due() is { } at && at < DateTime.Now ? Visibility.Visible : Visibility.Collapsed;

        void ShowWays(int? wanted)
        {
            var ways = (Product()?.Options ?? []).Where(o => (o.IsActive || o.Id == wanted) && o.Kind != ProductOptionKind.Weight).OrderBy(o => o.SortOrder)
                .Select(o => new Choice(o.Id, o.Kind == ProductOptionKind.Custom ? CakeOrdersText.AsOrdered.For(language) : HrFormat.Name(o.NameEn, o.NameAr, language))).ToList();
            way.Box.ItemsSource = ways;
            way.Box.SelectedItem = ways.FirstOrDefault(w => Equals(w.Value, wanted)) ?? ways.FirstOrDefault();
            way.Field.Visibility = ways.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            ShowWay(typed: wanted is not null);
        }

        // The price of the chosen size; a cake as the customer wants it is described and priced by hand.
        void ShowWay(bool typed)
        {
            var option = Option();
            described.Field.Visibility = option is null || option.Kind == ProductOptionKind.Custom ? Visibility.Visible : Visibility.Collapsed;
            if (!typed)
            {
                price.Box.Text = MoneyInput.Plain(currency, (option?.Price ?? Product()?.Price) is > 0 and var usual ? usual : null) ?? "";
            }
        }
    }

    /// <summary>The cake is given: what the customer pays of the rest.</summary>
    public static async Task<CakeOrderDto?> DeliverAsync(PageView page, CakeOrderDto order)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(order);
        var context = page.Context;
        var language = context.Language;
        var rest = Math.Max(0, order.Rest);
        var pays = Forms.Text(CakeOrdersText.PaysNow, MoneyInput.Plain(order.PriceCurrency, rest), leftToRight: true, hint: CakeOrdersText.PaysNowHint, maxLength: 18);
        CakeOrderDto? done = null;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => CakeOrdersText.DeliverTitle.Format(l, order.Number)),
            Message = FinanceUi.Both(l => $"{order.CustomerName} · {CakeOrderLists.Cake(order, l)}"),
            Content = Forms.Stack(
                Forms.Columns(
                    Amount(CakeOrdersText.Price, order.Price), Amount(CakeOrdersText.Deposit, order.Deposit), Amount(CakeOrdersText.Rest, rest)),
                pays.Field),
            PrimaryText = CakeOrdersText.Deliver,
            OnPrimary = async () =>
            {
                var (paid, error) = Paid(pays.Box.Text, order.PriceCurrency);
                pays.Field.Error = error?.For(language);
                if (paid is not { } now)
                {
                    return false;
                }

                done = await AccountingUi.TryAsync(page, () => context.Api.DeliverCakeOrderAsync(order.Id, new DeliverCakeOrderRequest(context.StationName, now))).ConfigureAwait(true);
                return done is not null;
            },
        }).ConfigureAwait(true);
        return done;

        FormField Amount(LocalText label, decimal amount)
        {
            var text = new TextBlock { Text = Money.Format(order.PriceCurrency, amount, language), FontSize = 18 };
            text.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
            return FinanceUi.Labelled(label, text);
        }
    }

    public static async Task<CakeOrderDto?> CancelAsync(PageView page, CakeOrderDto order, string? sampleReason = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(order);
        var context = page.Context;
        var language = context.Language;
        var reason = Forms.Text(CakeOrdersText.Reason, sampleReason, maxLength: 200);
        var (segment, _, keep) = FinanceUi.Segment("CakeDeposit", CakeOrdersText.GiveBack, CakeOrdersText.Keep, firstChecked: true);
        var deposit = FinanceUi.Labelled(FinanceUi.Both(l => CakeOrdersText.WhatOfDeposit.Format(l, Money.Format(order.PriceCurrency, order.Deposit, l))), segment);
        deposit.Hint = CakeOrdersText.KeepHint.For(language);
        CakeOrderDto? done = null;
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = FinanceUi.Both(l => CakeOrdersText.CancelTitle.Format(l, order.Number)),
            Message = FinanceUi.Both(l => $"{order.CustomerName} · {CakeOrderLists.Cake(order, l)}"),
            Content = order.Deposit > 0 ? Forms.Stack(reason.Field, deposit) : reason.Field,
            PrimaryText = CakeOrdersText.Cancel,
            SecondaryText = CakeOrdersText.KeepOrder,
            Tone = DialogTone.Danger,
            OnPrimary = async () =>
            {
                var (text, error) = FormChecks.Required(reason.Box.Text);
                reason.Field.Error = error?.For(language);
                if (text is null)
                {
                    return false;
                }

                done = await AccountingUi.TryAsync(
                    page, () => context.Api.CancelCakeOrderAsync(order.Id, new CancelCakeOrderRequest(text, keep.IsChecked == true, context.StationName))).ConfigureAwait(true);
                return done is not null;
            },
        }).ConfigureAwait(true);
        return done;
    }

    /// <summary>0 or empty: nothing now, all of it stays on his account.</summary>
    private static (decimal? Value, LocalText? Error) Paid(string text, Currency currency) =>
        string.IsNullOrWhiteSpace(text) || Money.Parse(currency, text) == 0 ? (0m, null) : FinanceForms.PositiveAmount(text, currency);

    /// <summary>Every half hour of the day from 7:00, and the order's own.</summary>
    private static IEnumerable<Choice> Hours(TimeOnly own) =>
        Enumerable.Range(14, 34).Select(i => new TimeOnly(i / 2, i % 2 * 30)).Append(own).Distinct().Order()
            .Select(t => new Choice(t, t.ToString("HH:mm", CultureInfo.InvariantCulture)));
}
