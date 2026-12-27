using Gym.Admin;
using Gym.Admin.Logic;
using Gym.Admin.Pages;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Tests.Admin;

/// <summary>A2: the form that empties the boxes, its receipt, the log of all boxes, and the goods movement.</summary>
public sealed class CollectionScreensTests
{
    private static readonly DateOnly Today = new(2026, 11, 27);
    private static readonly Guid RequestId = Guid.NewGuid();

    private static readonly CashBoxDto Main = new(1, AccountingCodes.Main, "Main box", "الصندوق الرئيسي", CashBoxKind.Cash, null, null, null, true, new(100m, 0m));
    private static readonly CashBoxDto Bar = new(3, AccountingCodes.Bar, "Bar box", "صندوق البار", CashBoxKind.Cash, 2, null, null, true, new(20m, 500_000m));
    private static readonly CashBoxDto Cafeteria = new(4, AccountingCodes.Cafeteria, "Cafeteria box", "صندوق الكافتيريا", CashBoxKind.Cash, 3, null, null, true, new(0m, 1_250_000m));
    private static readonly CashBoxDto Bank = new(5, AccountingCodes.Bank, "Bank", "البنك", CashBoxKind.Bank, null, null, null, true, new(900m, 0m));

    /// <summary>A box as the form opens it: nothing typed, everything taken.</summary>
    private static CollectionInput Opened(CashBoxDto box) => new(
        box, true, CollectionForm.Plain(Currency.Syp, box.Balance.Syp), CollectionForm.Plain(Currency.Usd, box.Balance.Usd), false,
        CollectionForm.Plain(Currency.Syp, box.Balance.Syp), CollectionForm.Plain(Currency.Usd, box.Balance.Usd));

    [Fact]
    public void The_form_opens_with_every_cash_box_chosen_and_the_money_going_to_the_main_one()
    {
        CashBoxDto[] boxes = [Bank, Main, Cafeteria, Bar, Bar with { Id = 9, IsActive = false }];
        var target = CollectionForm.DefaultTarget(boxes);
        var shown = CollectionForm.Boxes(boxes, target);

        Assert.Equal(1, target);
        Assert.Equal([3, 4, 1, 5], shown.Select(b => b.Id));
        Assert.Equal([3, 4], shown.Where(b => CollectionForm.IsChosenAtFirst(b, target)).Select(b => b.Id));
        Assert.Equal(("1,250,000", "20.00", "0"), (CollectionForm.Plain(Currency.Syp, 1_250_000m), CollectionForm.Plain(Currency.Usd, 20m), CollectionForm.Plain(Currency.Usd, -3m)));
    }

    [Fact]
    public void An_untouched_form_takes_everything_and_says_nothing_was_counted()
    {
        var result = CollectionForm.Request([Opened(Bar), Opened(Cafeteria), Opened(Bank) with { IsChosen = false }], 1, 11, "  ", RequestId);

        Assert.Null(result.Error);
        Assert.Equal((1, 11, null, RequestId), (result.Request!.ToBoxId, result.Request.TakenById, result.Request.Note, result.Request.RequestId));
        Assert.Equal([3, 4], result.Request.Lines.Select(l => l.CashBoxId)); // the bank was not chosen
        Assert.All(result.Request.Lines, l => Assert.Null(l.Counted));
        Assert.Equal([Bar.Balance, Cafeteria.Balance], result.Request.Lines.Select(l => l.Taken));
    }

    [Fact]
    public void Counted_less_taken_stays_and_counted_less_the_balance_is_the_difference()
    {
        var typed = Opened(Bar) with { CountedSyp = "٤٩٠٠٠٠", IsCounted = true, TakenSyp = "440,000" };
        var figures = CollectionForm.Figures(typed, 1);

        Assert.Equal(new CurrencyAmounts(20m, 490_000m), figures.Counted);
        Assert.Equal(new CurrencyAmounts(0m, -10_000m), figures.Difference);
        Assert.Equal(new CurrencyAmounts(0m, 50_000m), figures.Stays);
        Assert.False(figures.TakesMore);
        Assert.Equal(figures.Counted, CollectionForm.Request([typed], 1, null, null, RequestId).Request!.Lines[0].Counted);
        Assert.True(CollectionForm.Figures(typed with { TakenSyp = "500000" }, 1).TakesMore); // a warning on the form
        Assert.NotNull(CollectionForm.Request([typed with { TakenSyp = "500000" }], 1, null, null, RequestId).Request); // it never blocks

        // One currency typed: the other is its balance, never a shortage.
        Assert.Equal(new CurrencyAmounts(20m, 490_000m), CollectionForm.Figures(typed with { CountedUsd = " " }, 1).Counted);

        var totals = CollectionForm.Totals([typed, Opened(Cafeteria), Opened(Bank) with { IsChosen = false }], 1);
        Assert.Equal(new CurrencyAmounts(20m, 1_750_000m), totals.Balance);
        Assert.Equal(new CurrencyAmounts(20m, 1_690_000m), totals.Taken);
        Assert.Equal(new CurrencyAmounts(0m, 50_000m), totals.Stays);
        Assert.Equal(new CurrencyAmounts(0m, -10_000m), totals.Difference);
        Assert.Equal("-10,000 SYP", CollectionForm.DifferenceText(totals.Difference!, AppLanguage.English));
        Assert.Equal("+$2.00", CollectionForm.DifferenceText(new CurrencyAmounts(2m), AppLanguage.English));
        Assert.Equal(CashBoxesText.NoDifference.Ar, CollectionForm.DifferenceText(CurrencyAmounts.Zero, AppLanguage.Arabic));
    }

    [Fact]
    public void A_count_that_matches_is_a_count_and_no_count_says_so()
    {
        var untouched = CollectionForm.Figures(Opened(Bar), 1);
        Assert.Null(untouched.Difference); // nobody counted: no praise
        Assert.Equal(Bar.Balance.Minus(Bar.Balance), untouched.Stays);
        Assert.Null(CollectionForm.Totals([Opened(Bar)], 1).Difference);

        var matches = Opened(Bar) with { IsCounted = true };
        Assert.Equal(CurrencyAmounts.Zero, CollectionForm.Figures(matches, 1).Difference);
        Assert.Equal(Bar.Balance, CollectionForm.Request([matches], 1, null, null, RequestId).Request!.Lines[0].Counted);

        var counted = new CashCollectionLineDto(3, "Bar box", "صندوق البار", Bar.Balance, Bar.Balance, Bar.Balance, WasCounted: true);
        var not = counted with { WasCounted = false };
        CashCollectionDto Record(params CashCollectionLineDto[] lines) => new(1, 1, Today, DateTime.UtcNow, 1, "Main box", "الصندوق الرئيسي", 11, "Rana", null, "Rana", lines);
        Assert.Equal(CollectionsText.NotCounted.Ar, CollectionForm.DifferenceText(Record(not), AppLanguage.Arabic));
        Assert.Equal(CashBoxesText.NoDifference.En, CollectionForm.DifferenceText(Record(counted), AppLanguage.English));
        Assert.EndsWith("1 of 2 counted", CollectionForm.DifferenceText(Record(counted, not), AppLanguage.English), StringComparison.Ordinal);
        Assert.Equal([true, false, false], new[] { Record(counted), Record(not), Record(counted, not) }.Select(c => CollectionLists.Rows([c], AppLanguage.English)[0].IsMatched));
        Assert.Contains(CollectionsText.NotCounted.En, SlipLayout.CashCollection(Record(not), AppLanguage.English).Lines!.Rows[0]);
    }

    [Fact]
    public void Nothing_is_taken_from_the_box_that_receives_and_wrong_amounts_are_named()
    {
        var receives = CollectionForm.Request([Opened(Main)], 1, null, null, RequestId).Request!;
        Assert.Equal(CurrencyAmounts.Zero, receives.Lines[0].Taken);

        Assert.Equal(CollectionsText.ChooseBox, CollectionForm.Request([Opened(Bar) with { IsChosen = false }], 1, null, null, RequestId).Error);
        var wrong = Opened(Bar) with { TakenUsd = "x" };
        Assert.NotNull(CollectionForm.Figures(wrong, 1).TakenUsdError);
        Assert.Equal(CollectionsText.CheckAmounts, CollectionForm.Request([wrong], 1, null, null, RequestId).Error);
        Assert.Null(CollectionForm.Request([wrong with { IsChosen = false }, Opened(Cafeteria)], 1, null, null, RequestId).Error);
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public async Task The_receipt_has_every_box_and_a_line_to_sign_for_both_sides(AppLanguage language)
    {
        var api = new SampleGymApi(Today);
        var from = Today.AddDays(-30);
        var past = await api.GetCashCollectionsAsync(from, Today);
        var collection = Assert.Single(past);
        var slip = SlipLayout.CashCollection(collection, language);

        Assert.True(slip.IsWide);
        Assert.Equal(collection.Lines.Count, slip.Lines!.Rows.Count);
        Assert.All(slip.Lines.Rows, r => Assert.Equal(slip.Lines.Headers.Count, r.Count));
        Assert.Equal(AccountingFormat.Pair(collection.Taken, language), slip.Total!.Value);
        Assert.True(slip.Signatures.Count >= 2);
        Assert.Contains(collection.TakenBy, slip.Signatures[^1], StringComparison.Ordinal);
        Assert.Null(slip.Cancelled);

        var row = Assert.Single(CollectionLists.Rows(past, language));
        Assert.True(row.IsShort); // the reception was one dollar short
        Assert.Equal((collection.Taken, collection.Difference), CollectionLists.Totals(past));

        var cancelled = await api.CancelCashCollectionAsync(collection.Id, new CancelRequest("Counted twice"));
        Assert.NotNull(SlipLayout.CashCollection(cancelled, language).Cancelled);
        Assert.Equal((CurrencyAmounts.Zero, CurrencyAmounts.Zero), CollectionLists.Totals([cancelled]));
        Assert.True(CollectionLists.Rows([cancelled], language)[0].IsCancelled);
    }

    [Fact]
    public async Task Emptying_from_the_form_leaves_what_stays_in_the_box()
    {
        var api = new SampleGymApi(Today);
        var before = await api.GetCashBoxesAsync();
        var target = CollectionForm.DefaultTarget(before);
        var box = before.First(b => b.Code == AccountingCodes.Cafeteria);
        var kept = new CurrencyAmounts(0m, 1_000m);
        var input = Opened(box) with
        {
            TakenSyp = CollectionForm.Plain(Currency.Syp, box.Balance.Syp - kept.Syp),
        };

        var saved = (await api.CreateCashCollectionAsync(CollectionForm.Request([input], target, null, null, RequestId).Request!)).Item;

        var after = await api.GetCashBoxesAsync();
        Assert.Equal(kept, after.First(b => b.Id == box.Id).Balance);
        Assert.Equal(KindTotals.Sum(before.Select(b => b.Balance)), KindTotals.Sum(after.Select(b => b.Balance))); // it only moved
        Assert.Equal(CurrencyAmounts.Zero, saved.Difference);
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public async Task All_boxes_together_add_up_without_the_transfers(AppLanguage language)
    {
        var api = new SampleGymApi(Today);
        var from = Today.AddDays(-30);
        var log = await api.GetCashLogAsync(from, Today);
        var model = StatementModel.OfLog(log, language);

        Assert.Equal(log.Movements.Count, model.Lines.Count);
        Assert.Equal(4, model.Totals.Count);
        Assert.NotNull(model.Note); // money moved between boxes: said apart
        Assert.All(model.Lines, l => Assert.False(string.IsNullOrWhiteSpace(l.Last)));
        var total = Assert.Single(model.Kinds!, k => k.IsTotal);
        Assert.Equal(Money.Format(Currency.Syp, log.In.Syp, language), total.InSyp);
        Assert.Equal(log.In, KindTotals.Sum(log.Kinds.Where(k => !CashLogRules.IsTransfer(k.Type)).Select(k => k.In)));
        Assert.Equal(log.Closing, log.Opening!.Plus(log.In).Minus(log.Out).Plus(log.TransfersIn).Minus(log.TransfersOut));

        var kinds = model.Lines.Select(l => l.Source).OfType<StatementSource>().Select(s => s.Kind).ToHashSet();
        Assert.Contains(StatementSourceKind.Sale, kinds);
        Assert.Contains(StatementSourceKind.Collection, kinds);

        var sales = StatementModel.OfLog(await api.GetCashLogAsync(from, Today, type: CashMovementType.Sale), language);
        Assert.NotEmpty(sales.Lines);
        Assert.Equal(2, sales.Totals.Count); // no opening and closing of a part
        Assert.All(sales.Lines, l => Assert.True(l.HasDetail)); // what was sold
    }

    [Fact]
    public void A_movement_says_what_it_was_for_once()
    {
        var transfer = new CashMovementDto(
            1, 3, Today, DateTime.UtcNow, CashMovementType.TransferOut, Currency.Syp, -5_000m, null, "Rana", "evening", 4, Detail: new(null, "Main box", "الصندوق الرئيسي", null, null));
        Assert.Equal(CollectionsText.ToBox.Format(AppLanguage.English, "Main box") + " · evening", MovementFormat.Detail(transfer, AppLanguage.English));
        Assert.Equal(CollectionsText.Movement.Ar, MovementFormat.Kind(transfer with { CollectionId = 2 }, AppLanguage.Arabic));
        Assert.Equal("Sami", MovementFormat.Detail(transfer with { Type = CashMovementType.Sale, Note = "Sami ", Detail = new("Sami", null, null, null, null) }, AppLanguage.English));
        Assert.DoesNotContain(MovementFormat.Filters, f => f.Type == CashMovementType.TransferIn); // the two sides are one filter
        Assert.Empty(KindTotals.Rows(null, AppLanguage.English));
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public async Task A_sale_opens_as_its_receipt(AppLanguage language)
    {
        var api = new SampleGymApi(Today);
        var sale = await api.GetSaleAsync((await api.GetSalesAsync(Today.AddDays(-10), Today))[0].Id);
        var slip = SlipLayout.Sale(sale, language);

        Assert.Equal(sale.Lines.Count, slip.Lines!.Rows.Count);
        Assert.Equal(Money.Format(sale.PriceCurrency, sale.Total, language), slip.Total!.Value);
        Assert.Contains(slip.Rows, r => r.Value == sale.CashierName);
        Assert.Empty(slip.Signatures);
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public async Task Goods_at_the_start_and_in_less_out_are_the_goods_at_the_end(AppLanguage language)
    {
        var api = new SampleGymApi(Today);
        var warehouses = await api.GetWarehousesAsync();
        foreach (var warehouse in warehouses)
        {
            var report = await api.GetGoodsMovementAsync(warehouse.Id, Today.AddDays(-20), Today);
            Assert.Equal(report.Rows.Count, GoodsMovementRows.Lines(report, warehouses, values: false, language).Count);
            Assert.Equal(report.Rows.Count, GoodsMovementRows.Lines(report, warehouses, values: true, language).Count);
            var document = AccountingTables.GoodsMovement(report, warehouses, "", language);
            Assert.All(document.Tables, t => Assert.All(t.Rows, r => Assert.Equal(t.Columns.Count, r.Count)));
            Assert.All(document.Tables[0].Rows, r =>
            {
                var n = r.Skip(2).Take(11).Select(c => decimal.Parse(c.Raw, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Assert.Equal(n[10], n[0] + n[1] + n[2] + n[3] - n[4] - n[5] - n[6] - n[7] - n[8] + n[9]);
            });
        }
    }

    [Fact]
    public void The_goods_on_screen_put_returns_off_the_sales_and_used_with_damaged()
    {
        var cafeteria = new WarehouseDto(3, "cafeteria", "Cafeteria", "الكافتيريا", false, 3, true);
        var main = new WarehouseDto(1, "main", "Main", "الرئيسي", true, 1, true);
        var quantity = new GoodsAmountsDto(10m, 4m, 6m, 1m, 8m, 2m, 0.5m, 1m, 3m, -0.5m);
        var report = new GoodsMovementReportDto(
            Today, Today, Currency.Usd, cafeteria,
            [
                new(1, "Milk", "حليب", 1, ProductUnit.Litre, false, quantity, 2m, quantity.Select(q => q * 2), [new WarehouseQuantityDto(1, 6m)]),
                new(2, "Cups", "أكواب", 1, ProductUnit.Piece, false, new GoodsAmountsDto(5m), null, null, []),
            ],
            quantity.Select(q => q * 2));

        var milk = GoodsMovementRows.Lines(report, [main, cafeteria], values: false, AppLanguage.English).Single(l => l.Name == "Milk");
        Assert.Equal(("10", "4", "6", "7", "2.5", "1", "3", "6", "10"), (milk.Opening, milk.Bought, milk.Received, milk.Sold, milk.Used, milk.ToSupplier, milk.Sent, milk.Closing, milk.Consumed));
        Assert.True(milk.IsShort);
        Assert.StartsWith("Main 6", milk.ReceivedFrom, StringComparison.Ordinal);

        var values = GoodsMovementRows.Lines(report, [main, cafeteria], values: true, AppLanguage.English);
        Assert.Equal("12.00", values.Single(l => l.Name == "Milk").Closing);
        Assert.Equal(AdminText.Dash.En, values.Single(l => l.Name == "Cups").Closing); // no cost known
    }
}
