using System.Globalization;
using System.Text.Json;
using Gym.Client;
using Xunit.Abstractions;

namespace Gym.IntegrationTests.Api;

/// <summary>
/// Weeks of random work of a gym on the real API and PostgreSQL, each step also written into the <see cref="ReferenceLedger"/>:
/// after every step the boxes, the suppliers, the debts, the goods and the profit must be the reference's, and now and then
/// every report too. A failure names the seed and the last steps: the same seed does the same again.
/// </summary>
public sealed class LedgerSequenceTests(ITestOutputHelper output)
{
    private const int Steps = 130;

    /// <summary>
    /// Prices in dollars (pounds rounded to 1 or to 500) or in pounds; <paramref name="switches"/>: how often they go to the other
    /// currency on the way.
    /// </summary>
    [Theory]
    [InlineData(1, Currency.Usd, 1, 0)]
    [InlineData(2, Currency.Usd, 500, 0)]
    [InlineData(3, Currency.Syp, 1, 0)]
    [InlineData(4, Currency.Usd, 1, 1)]
    [InlineData(5, Currency.Syp, 1, 1)]
    [InlineData(6, Currency.Usd, 500, 2)]
    [InlineData(7, Currency.Syp, 500, 2)]
    [InlineData(8, Currency.Usd, 1, 2)]
    [InlineData(205, Currency.Usd, 500, 1)]
    [InlineData(206, Currency.Syp, 1, 2)]
    [InlineData(214, Currency.Syp, 1, 1)]
    [InlineData(225, Currency.Usd, 500, 0)]
    public async Task Random_work_always_agrees_with_an_independent_ledger(int seed, Currency prices, int sypStep, int switches)
    {
        var gym = new ApiFactory();
        try
        {
            await gym.InitializeAsync();
            var run = new LedgerSequence(gym, seed, prices, sypStep, switches);
            await run.RunAsync(Steps);
            output.WriteLine($"Seed {seed}: " + string.Join(", ", run.Done.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => $"{d.Key} {d.Value}")));
        }
        finally
        {
            await ((IAsyncLifetime)gym).DisposeAsync();
        }
    }
}

/// <summary>One random sequence: the operations, what each means in the reference, and the comparison.</summary>
internal sealed class LedgerSequence
{
    private const string MonthEnd = "payroll and month close";
    private const string PaidAgain = "payroll of a month";
    private const string TakenBack = "payroll cancelled";
    private const int MainBox = AccountingIds.MainBox;
    private const int BankBox = AccountingIds.BankBox;
    private static readonly DateOnly Start = new(2027, 3, 8);
    private static readonly int[] Warehouses = [1, 2, 3];

    private readonly ApiFactory gym;
    private readonly Random random;
    private readonly Random extra; // its own numbers, so the other operations of a seed stay what they were
    private readonly int seed;
    private readonly int sypStep;
    private readonly int switches;
    private readonly ReferenceLedger books;
    private readonly List<string> log = [];
    private readonly List<(string Name, int Weight, Func<Task<string?>> Do)> operations;

    // The price of an item by its id, and of a way of selling by minus its id.
    private readonly Dictionary<int, decimal> prices = [];
    private readonly Dictionary<int, IReadOnlyList<ProductOptionDto>> ways = [];
    private readonly List<(DateTime At, Currency Home, IReadOnlyDictionary<int, decimal> Prices)> priceLists = [];
    private readonly List<Arrival> arrivals = [];
    private readonly List<(DateTime At, int Id, decimal Rate)> rateIds = [];
    private readonly List<int> suppliers = [];
    private readonly List<(int? Staff, int? Person)> debtors = [];
    private readonly List<Sale> sales = [];
    private readonly List<Membership> memberships = [];
    private readonly List<Bill> bills = [];
    private readonly List<Undoable> documents = [];
    private readonly List<Spending> spendings = [];
    private readonly Dictionary<int, int?> staffSections = [];
    private readonly List<PaidMonth> payrolls = [];
    private readonly HashSet<(int Year, int Month)> unpaid = [];
    private readonly Dictionary<int, (GymApiClient Client, int StaffId, int Section, int Warehouse)> tills = [];

    private GymApiClient admin = null!;
    private int planId;
    private decimal planPrice;
    private Guid trainer;
    private decimal trainingFee;
    private int cardMethod;
    private int[] categories = [];
    private DateOnly closedUntil = Start.AddDays(-1);

    public LedgerSequence(ApiFactory gym, int seed, Currency home, int sypStep, int switches)
    {
        (this.gym, this.seed, this.sypStep, this.switches) = (gym, seed, sypStep, switches);
        random = new Random(seed);
        extra = new Random(seed + 7_000);
        books = new ReferenceLedger(home)
        {
            SectionOfBox = box => box switch
            {
                AccountingIds.ReceptionBox => AccountingIds.ReceptionSection,
                AccountingIds.BarBox => AccountingIds.BarSection,
                AccountingIds.CafeteriaBox => AccountingIds.CafeteriaSection,
                _ => null,
            },
        };
        operations =
        [
            ("sale", 16, SellAsync),
            ("sale on account", 5, SellOnAccountAsync),
            ("late offline sale", 7, SellLateAsync),
            ("sale refund", 8, RefundSaleAsync),
            ("membership", 7, SubscribeAsync),
            ("private training", 4, TrainAsync),
            ("membership refund", 4, RefundMembershipAsync),
            ("purchase bill", 9, BuyAsync),
            ("purchase return", 7, ReturnAsync),
            ("bill cancelled", 2, CancelBillAsync),
            ("supplier payment", 7, PaySupplierAsync),
            ("advance", 3, AdvanceAsync),
            ("debt payment", 5, CollectDebtAsync),
            ("owner's money and others", 4, OtherVoucherAsync),
            ("expense", 6, SpendAsync),
            ("expense changed", 3, ChangeExpenseAsync),
            ("expense deleted", 1, DeleteExpenseAsync),
            ("cash transfer", 3, TransferAsync),
            ("boxes emptied", 5, CollectAsync),
            ("document cancelled", 6, CancelDocumentAsync),
            ("shift opened or closed", 13, ShiftAsync),
            ("opening balance corrected", 2, CorrectOpeningAsync),
            ("goods moved", 6, MoveGoodsAsync),
            ("stock corrected", 2, AdjustStockAsync),
            ("next day", 11, () => NextDayAsync()),
        ];
    }

    /// <summary>How often each operation was done.</summary>
    public Dictionary<string, int> Done { get; } = [];

    private List<int> Items => prices.Keys.Where(p => p > 0).ToList();

    private Currency Home => books.Home;

    private DateTime Now => gym.Time.GetUtcNow().UtcDateTime;

    private DateOnly Today => gym.Today;

    private bool InDollars => Home == Currency.Usd;

    /// <param name="Price">The price of one count.</param>
    /// <param name="Pack">The goods of one count.</param>
    /// <param name="Line">The line's id on the receipt.</param>
    private sealed record SoldLine(int Product, int Quantity, decimal Price, int? Way = null, ProductOptionKind? Kind = null, decimal Pack = 1, long Line = 0)
    {
        public SaleLineRequest Request => new(
            Product, Quantity, Way, Kind == ProductOptionKind.Weight ? Pack : null, Kind == ProductOptionKind.Custom ? "As ordered" : null,
            Kind == ProductOptionKind.Custom ? Price : null);
    }

    private sealed class Sale
    {
        public required long Id { get; init; }

        public required IReadOnlyList<SoldLine> Lines { get; init; }

        public required decimal Total { get; init; }

        public required Currency Currency { get; init; }

        public required decimal Paid { get; init; }

        public int? Box { get; init; }

        public string? Debtor { get; init; }

        public required int Section { get; init; }

        public required int Warehouse { get; init; }

        public required ReferenceLedger.Entry Income { get; init; }

        /// <summary>How many of each line were given back.</summary>
        public Dictionary<long, int> Back { get; } = [];

        public decimal GivenBack { get; set; }
    }

    private sealed class Membership
    {
        public required int Id { get; init; }

        public required ReferenceLedger.Entry Income { get; init; }

        public required Currency Currency { get; init; }

        public required decimal Paid { get; init; }

        public decimal GivenBack { get; set; }
    }

    private sealed class Bill
    {
        public required int Id { get; init; }

        public required int Supplier { get; init; }

        public required Currency Currency { get; init; }

        public required IReadOnlyList<(int Product, decimal Quantity, decimal Cost)> Lines { get; init; }

        public required decimal Goods { get; init; }

        public required decimal Total { get; init; }

        public required DateOnly Date { get; init; }

        public required int Warehouse { get; init; }

        public int? Section { get; init; }

        public required decimal Rate { get; init; }

        public required DateTime At { get; init; }

        public required ReferenceLedger.Entry Cost { get; init; }

        public Dictionary<int, decimal> Back { get; } = [];

        public List<(DateOnly Date, int Warehouse, decimal Total, IReadOnlyList<(int Product, decimal Quantity)> Lines, ReferenceLedger.Entry Cost)> Returns { get; } = [];

        public decimal Paid { get; set; }

        public bool Cancelled { get; set; }

        public decimal Returned => Returns.Sum(r => r.Total);

        public decimal Remaining => Total - Paid - Returned;
    }

    /// <summary>Goods that came into a warehouse with a bill or a transfer: which section bears them and what one unit cost.</summary>
    private sealed record Arrival(int Product, int Warehouse, DateOnly Day, DateTime At, int? Section, decimal? UnitCost, Currency Currency, decimal? Rate, object Owner);

    /// <summary>A document that can be cancelled: the call, and what it means in the reference.</summary>
    private sealed record Undoable(string Name, DateOnly Date, Func<Task> CancelAsync, Action Undo);

    private sealed class Spending
    {
        public required long Id { get; init; }

        public required DateOnly Date { get; set; }

        public required decimal Amount { get; set; }

        public required Currency Currency { get; set; }

        public int? Box { get; set; }

        public int? Section { get; set; }

        /// <summary>When it was entered and the rate of its day then: kept while the day stays.</summary>
        public required DateTime At { get; init; }

        public required decimal Rate { get; set; }

        public required ReferenceLedger.Entry Cost { get; set; }
    }

    /// <summary>A payment of a month's payroll: what it carried over per person, and what taking it back means.</summary>
    private sealed record PaidMonth(int Year, int Month, int RunId, DateOnly PaidOn, Currency Currency, IReadOnlyDictionary<int, decimal> Carried, Action Undo);

    // The run

    public async Task RunAsync(int steps)
    {
        var step = 0;
        try
        {
            await SetUpAsync();
            await CompareAsync(everything: true);
            var total = operations.Sum(o => o.Weight);
            for (step = 1; step <= steps; step++)
            {
                gym.Time.Advance(TimeSpan.FromMinutes(random.Next(2, 9)));
                var pick = random.Next(total);
                var (name, _, act) = operations.First(o => (pick -= o.Weight) < 0);
                if (step == steps * 3 / 4 && !Done.ContainsKey(MonthEnd))
                {
                    name = "next month"; // every run has a payroll and a closed month
                    act = () => NextDayAsync(new DateOnly(Today.Year, Today.Month, 1).AddMonths(1));
                }

                if ((step == steps * 35 / 100 && switches > 0) || (step == steps * 65 / 100 && switches > 1))
                {
                    name = "prices in the other currency";
                    act = SwitchAsync;
                }

                var note = await act();
                log.Add($"{step}. {Today:MM-dd} {gym.Time.GetUtcNow():HH:mm} {name}: {note ?? "nothing to do"}");
                if (note is not null)
                {
                    Done[name] = Done.GetValueOrDefault(name) + 1;
                }

                await CompareAsync(everything: step % 40 == 0 || step == steps);
                if (extra.Next(100) >= 9)
                {
                    continue;
                }

                gym.Time.Advance(TimeSpan.FromSeconds(40));
                if (await PayrollWorkAsync() is { } more)
                {
                    log.Add($"{step}. {Today:MM-dd} {gym.Time.GetUtcNow():HH:mm} {more}");
                    await CompareAsync(everything: false);
                }
            }

            // Every run takes a payroll back whose debts a later one may have, and pays it again.
            gym.Time.Advance(TimeSpan.FromMinutes(1));
            if (!payrolls.Any(p => (p.Year, p.Month) == (Today.Year, Today.Month)))
            {
                await PayMonthAsync(Today.Year, Today.Month);
                await CompareAsync(everything: false);
            }

            foreach (var paid in payrolls.Where(p => p.PaidOn > closedUntil).OrderBy(p => p.RunId).ToList())
            {
                gym.Time.Advance(TimeSpan.FromMinutes(1));
                log.Add("The end: " + await CancelPayrollAsync(paid));
                await CompareAsync(everything: false);
            }

            foreach (var (year, month) in unpaid.Order().ToList())
            {
                gym.Time.Advance(TimeSpan.FromMinutes(1));
                await PayMonthAsync(year, month);
                await CompareAsync(everything: false);
            }

            await CompareAsync(everything: true);
        }
        catch (Exception e)
        {
            throw new InvalidOperationException(
                $"Seed {seed} ({Home}, step {sypStep}) at step {step}: {e.Message}\nLast steps:\n{string.Join('\n', log.TakeLast(25))}", e);
        }
    }

    private async Task SetUpAsync()
    {
        gym.Time.SetToday(Start);
        admin = await gym.AdminAsync();
        await EnterRateAsync(11_777m);
        if (!InDollars)
        {
            await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(Currency.Syp));
        }

        await admin.UpdateSettingsAsync(await admin.GetSettingsAsync() with { SypRoundingStep = sypStep });
        planPrice = InDollars ? 23.35m : 275_000m;
        planId = (await admin.CreatePlanAsync(new SavePlanRequest(17, planPrice))).Id;
        trainingFee = InDollars ? 24.99m : 265_500m;
        await admin.UpdateSettingsAsync(await admin.GetSettingsAsync() with { PrivateTrainingMonthlyFee = trainingFee });
        cardMethod = (await admin.GetPaymentMethodsAsync()).Single(m => m.Code == PaymentMethodCodes.Card).Id;
        categories = (await admin.GetExpenseCategoriesAsync()).Where(c => !c.IsSalaries).Select(c => c.Id).ToArray();

        foreach (var price in InDollars ? [0.35m, 1.25m, 2.99m, 7.10m, 18.75m] : new[] { 3_500m, 14_750m, 33_333m, 90_000m, 212_500m })
        {
            var category = (await admin.GetCategoriesAsync())[0].Id;
            var product = await admin.CreateProductAsync(new SaveProductRequest("Item " + price.ToString(CultureInfo.InvariantCulture), "صنف", category, price, Unit: ProductUnit.Kilogram));
            prices[product.Id] = price;
            await AddWaysAsync(product, price);
            foreach (var warehouse in Warehouses)
            {
                await admin.StockInAsync(new StockInRequest(product.Id, 1_000m, WarehouseId: warehouse));
                books.Move(product.Id, warehouse, 1_000m);
            }
        }

        priceLists.Add((Now, Home, new Dictionary<int, decimal>(prices)));
        foreach (var (box, section, warehouse, role) in new[]
        {
            (AccountingIds.ReceptionBox, AccountingIds.ReceptionSection, 3, StaffRole.Reception),
            (AccountingIds.BarBox, AccountingIds.BarSection, 2, StaffRole.Cashier),
            (AccountingIds.CafeteriaBox, AccountingIds.CafeteriaSection, 3, StaffRole.Cashier),
        })
        {
            var (client, staff) = await gym.StaffAsync(role);
            tills[box] = (client, staff.Id, section, warehouse);
            debtors.Add((staff.Id, null));
            staffSections[staff.Id] = section == AccountingIds.CafeteriaSection ? null : section;
            await admin.SetStaffSectionAsync(staff.Id, new SetStaffSectionRequest(staffSections[staff.Id]));
        }

        trainer = (await tills[AccountingIds.ReceptionBox].Client.CreateMemberAsync(
            new CreateMemberRequest("Coach", "Fadi", NationalNo: TestData.NationalNo(), Type: MemberType.PrivateTrainer))).Id;
        foreach (var name in new[] { "Neighbour", "Trainer's friend" })
        {
            debtors.Add((null, (await admin.CreatePersonAsync(new SavePersonRequest(name))).Id));
        }

        for (var i = 1; i <= 3; i++)
        {
            var owed = i == 1 ? CurrencyAmounts.Zero : new CurrencyAmounts(i * 11.11m, i * 77_777m);
            var supplier = await admin.CreateSupplierAsync(new SaveSupplierRequest("Supplier " + i, OpeningBalance: owed));
            suppliers.Add(supplier.Id);
            foreach (var currency in Enum.GetValues<Currency>())
            {
                books.Post(new(SupplierAccount(supplier.Id), currency, -owed.In(currency)), new("owner", currency, owed.In(currency)));
            }
        }

        foreach (var box in new[] { MainBox, AccountingIds.CafeteriaBox })
        {
            var amount = new CurrencyAmounts(random.Next(20_000, 90_000) / 100m, random.Next(100, 900) * 10_000m);
            await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(amount));
            books.SetOpening(box, amount);
        }
    }

    // What is typed

    private static string SupplierAccount(int id) => "supplier:" + id;

    private static string DebtorAccount((int? Staff, int? Person) who) => who.Staff is { } staff ? "staff:" + staff : "person:" + who.Person;

    private T Pick<T>(IReadOnlyList<T> from) => from[random.Next(from.Count)];

    private bool Chance(int percent) => random.Next(100) < percent;

    private Currency AnyCurrency() => Chance(50) ? Currency.Usd : Currency.Syp;

    /// <summary>A currency a customer can pay in: pounds only when the prices are in pounds.</summary>
    private Currency CustomerCurrency() => InDollars ? AnyCurrency() : Currency.Syp;

    private decimal Amount(Currency currency) => currency == Currency.Usd
        ? random.Next(50, 40_000) / 100m
        : Chance(4) ? 100_000_000_007m + random.Next(1_000_000) : Chance(50) ? random.Next(5, 5_000) * 1_000m : random.Next(20_000, 5_000_000);

    private int AnyBox() => random.Next(MainBox, BankBox + 1);

    private int? AnySection() => Chance(35) ? null : random.Next(1, 4);

    /// <summary>Today, or sometimes an earlier day of an open month.</summary>
    private DateOnly OpenDay()
    {
        var first = closedUntil.AddDays(1);
        return Chance(70) || first >= Today ? Today : first.AddDays(random.Next(Today.DayNumber - first.DayNumber + 1));
    }

    /// <summary>What a price costs a customer who pays in the currency.</summary>
    private decimal Due(decimal price, Currency currency, decimal rate) => Due(price, Home, currency, rate);

    private decimal Due(decimal price, Currency priceCurrency, Currency currency, decimal rate) =>
        priceCurrency == Currency.Syp || currency == Currency.Usd ? price : Math.Round(price * rate / sypStep, 0, MidpointRounding.AwayFromZero) * sypStep;

    private static string Text(decimal amount, Currency currency) => string.Create(CultureInfo.InvariantCulture, $"{amount} {currency}");

    /// <summary>Sends a document, sometimes twice: the same one must come back.</summary>
    private async Task<T> SendAsync<T>(Func<Task<T>> send, Func<T, int> id)
    {
        var first = await send();
        if (Chance(20))
        {
            Assert.Equal(id(first), id(await send()));
        }

        return first;
    }

    private async Task EnterRateAsync(decimal rate)
    {
        var entered = await admin.SetExchangeRateAsync(new SetExchangeRateRequest(rate));
        rateIds.Add((Now, entered.Id, rate));
        books.SetRate(Today, rate);
    }

    // Selling

    /// <summary>Deniz: each item also in a box of 0.35, a box of 1 at the item's own price, by weight and as ordered.</summary>
    private async Task AddWaysAsync(ProductDto product, decimal price)
    {
        var box = ReferenceLedger.Round(price * 0.4m, Home);
        var saved = await admin.UpdateProductAsync(product.Id, new SaveProductRequest(
            product.NameEn, product.NameAr, product.CategoryId, price, Unit: ProductUnit.Kilogram, Options:
            [
                new(null, "Box", "علبة", ProductOptionKind.Pack, 0.35m, box, SortOrder: 1),
                new(null, "Kilo", "كيلو", ProductOptionKind.Pack, 1m, price, SortOrder: 2),
                new(null, "Weight", "وزن", ProductOptionKind.Weight, 1m, price, SortOrder: 3),
                new(null, "Order", "طلب", ProductOptionKind.Custom, 1.5m, 0m, SortOrder: 4),
            ]));
        Assert.Equal(price, saved.Price); // the price of one unit: the kilo box's
        ways[product.Id] = saved.Options!;
        foreach (var way in saved.Options!)
        {
            prices[-way.Id] = way.Price;
        }
    }

    /// <summary>Some items, by the piece or in one of their ways; now and then the same item in two ways.</summary>
    private IReadOnlyList<SoldLine> Basket(IReadOnlyDictionary<int, decimal>? of = null, Currency? pricedIn = null)
    {
        var list = of ?? prices;
        var home = pricedIn ?? Home;
        var lines = new List<SoldLine>();
        foreach (var product in Items.OrderBy(_ => random.Next()).Take(random.Next(1, 4)).ToList())
        {
            var quantity = random.Next(1, 5);
            var pieces = extra.Next(100) < 45;
            if (pieces)
            {
                lines.Add(new SoldLine(product, quantity, list[product]));
            }

            if (!pieces || extra.Next(100) < 35)
            {
                foreach (var way in ways[product].OrderBy(_ => extra.Next()).Take(extra.Next(1, 3)).ToList())
                {
                    lines.Add(way.Kind switch
                    {
                        ProductOptionKind.Weight when extra.Next(500, 5_000) / 1_000m is var weight =>
                            new SoldLine(product, 1, WeightPrice(list[-way.Id], weight, home), way.Id, way.Kind, weight),
                        ProductOptionKind.Custom => new SoldLine(product, 1, home == Currency.Usd ? extra.Next(100, 9_000) / 100m : extra.Next(1_000, 900_000), way.Id, way.Kind, way.Quantity),
                        _ => new SoldLine(product, extra.Next(1, 4), list[-way.Id], way.Id, way.Kind, way.Quantity),
                    });
                }
            }
        }

        return lines;
    }

    /// <summary>The price of a weight: cents, or the nearest pounds step.</summary>
    private decimal WeightPrice(decimal price, decimal weight, Currency currency) => currency == Currency.Usd
        ? ReferenceLedger.Round(price * weight, Currency.Usd)
        : Math.Round(price * weight / sypStep, 0, MidpointRounding.AwayFromZero) * sypStep;

    private static IReadOnlyList<SaleLineRequest> Lines(IEnumerable<SoldLine> lines) => lines.Select(l => l.Request).ToList();

    /// <summary>The lines with their ids on the receipt: one line per way, with its price and goods.</summary>
    private static List<SoldLine> OnReceipt(ReceiptDto receipt, IReadOnlyList<SoldLine> lines)
    {
        Assert.Equal(lines.Count, receipt.Lines.Count);
        return lines
            .Select(l =>
            {
                var line = receipt.Lines.Single(r => (r.ProductId, r.OptionId) == (l.Product, l.Way));
                Assert.Equal((l.Quantity, l.Price, l.Pack, l.Price * l.Quantity), (line.Quantity, line.UnitPrice, line.PackQuantity, line.LineTotal));
                return l with { Line = line.LineId };
            })
            .ToList();
    }

    private Sale Record(ReceiptDto receipt, IReadOnlyList<SoldLine> lines, Currency currency, decimal rate, DateTime at, int section, int warehouse, int? box, string? debtor, Currency? pricedIn = null)
    {
        var priceCurrency = pricedIn ?? Home;
        var total = lines.Sum(l => l.Price * l.Quantity);
        var paid = Due(total, priceCurrency, currency, rate);
        Assert.Equal((total, currency, paid), (receipt.Total, receipt.Currency, receipt.PaidAmount));
        lines = OnReceipt(receipt, lines);
        if (box is { } into)
        {
            books.Cash(into, at, currency, paid, "income");
        }
        else
        {
            books.Post(new(debtor!, currency, paid), new("income", currency, -paid));
        }

        var income = books.Sold(
            DateOnly.FromDateTime(at), ReferenceLedger.Sales, section, total, priceCurrency, paid, currency, priceCurrency == Currency.Usd ? rate : null, at);
        foreach (var line in lines)
        {
            books.Move(line.Product, warehouse, -line.Quantity * line.Pack);
        }

        var sale = new Sale
        {
            Id = receipt.Id, Lines = lines, Total = total, Currency = currency, Paid = paid, Box = box, Debtor = debtor, Section = section, Warehouse = warehouse,
            Income = income,
        };
        sales.Add(sale);
        return sale;
    }

    private async Task<string?> SellAsync()
    {
        var box = Chance(50) ? AccountingIds.BarBox : AccountingIds.CafeteriaBox;
        var till = tills[box];
        var (lines, currency, card) = (Basket(), CustomerCurrency(), Chance(15));
        var receipt = await till.Client.CreateSaleAsync(new CreateSaleRequest(
            "Till " + box, Lines(lines), Payment: new PaymentRequest(currency, PaymentMethodId: card ? cardMethod : null, CashBoxId: box), SectionId: till.Section));
        var sale = Record(receipt, lines, currency, books.Rate, Now, till.Section, till.Warehouse, card ? BankBox : box, null);
        return $"sale {receipt.Number} of {Text(sale.Paid, currency)} into box {sale.Box}";
    }

    private async Task<string?> SellOnAccountAsync()
    {
        var till = tills[AccountingIds.CafeteriaBox];
        var (lines, currency, who) = (Basket(), CustomerCurrency(), Pick(debtors));
        var part = extra.Next(100) < 50 ? ReferenceLedger.Round(Due(lines.Sum(l => l.Price * l.Quantity), currency, books.Rate) * extra.Next(5, 110) / 100m, currency) : 0m;
        var receipt = await till.Client.CreateSaleAsync(new CreateSaleRequest(
            "Till", Lines(lines), Payment: new PaymentRequest(currency, CashBoxId: AccountingIds.CafeteriaBox), OnAccount: new OnAccountRequest(who.Staff, who.Person),
            PaidNow: part == 0 ? null : part));
        var sale = Record(receipt, lines, currency, books.Rate, Now, till.Section, till.Warehouse, null, DebtorAccount(who));
        if (part > 0)
        {
            // Deniz: a part paid at once is a debt payment into the till's box.
            books.Post(new(sale.Debtor!, currency, -part), new("exchange", currency, part));
            books.Cash(AccountingIds.CafeteriaBox, Now, currency, part, "exchange");
        }

        return $"sale {receipt.Number} of {Text(sale.Paid, currency)} for {sale.Debtor}, {part} paid at once";
    }

    /// <summary>A sale made on a till without network some hours ago, maybe before the box was counted: it arrives now.</summary>
    private async Task<string?> SellLateAsync()
    {
        var box = Chance(50) ? AccountingIds.BarBox : AccountingIds.CafeteriaBox;
        var till = tills[box];
        var at = Now.AddMinutes(-random.Next(3, 60 * 40)).AddSeconds(30);
        if (at < rateIds[0].At.AddMinutes(30))
        {
            return null;
        }

        // The till charged the prices it had then, maybe still in the other currency.
        var (_, priceCurrency, list) = priceLists.Last(p => p.At <= at);
        var (lines, currency) = (Basket(list, priceCurrency), priceCurrency == Currency.Usd ? AnyCurrency() : Currency.Syp);
        var rate = rateIds.Last(r => r.At <= at);
        var payload = new SaleCreateOp(
            new CreateSaleRequest(
                "Till " + box, Lines(lines), Payment: new PaymentRequest(currency, priceCurrency == Currency.Usd ? rate.Id : null, CashBoxId: box), SectionId: till.Section),
            "L-" + log.Count.ToString(CultureInfo.InvariantCulture),
            lines.Select((l, i) => new SaleLinePrice(l.Product, l.Price, priceCurrency, i, l.Pack)).ToList());
        var operation = new SyncOperationDto(Guid.NewGuid(), SyncOpKinds.SaleCreate, at, till.StaffId, true, JsonSerializer.SerializeToElement(payload, GymJson.Options));
        var request = new SyncPushRequest("till-" + box, "Till " + box, SyncScopeNames.Cafeteria, [operation]);
        var result = Assert.Single((await till.Client.PushSyncAsync(request)).Results);
        Assert.True(result.Status == SyncOpStatus.Applied, $"{result.Code}: {result.Message}");
        if (Chance(30))
        {
            Assert.True(Assert.Single((await till.Client.PushSyncAsync(request)).Results).Duplicate); // the answer was lost: sent again
        }

        var receipt = await admin.GetSaleAsync(result.Outcome!.SaleId!.Value);
        var sale = Record(receipt, lines, currency, rate.Rate, at, till.Section, till.Warehouse, box, null, priceCurrency);
        return $"sale {receipt.Number} of {Text(sale.Paid, currency)} made {at:MM-dd HH:mm:ss} into box {box}";
    }

    private async Task<string?> RefundSaleAsync()
    {
        var open = sales.Where(s => s.Lines.Any(l => l.Quantity > s.Back.GetValueOrDefault(l.Line))).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var sale = Pick(open);
        var left = sale.Lines.Select(l => (l.Product, l.Price, l.Pack, l.Line, Left: l.Quantity - sale.Back.GetValueOrDefault(l.Line))).Where(l => l.Left > 0).ToList();
        var whole = Chance(35);
        var some = whole ? left : left.Take(random.Next(1, left.Count + 1)).Select(l => (l.Product, l.Price, l.Pack, l.Line, Left: random.Next(1, l.Left + 1))).ToList();
        var request = new RefundSaleRequest(
            "Cold", whole ? null : some.Select(l => new RefundSaleLineRequest(l.Product, l.Left, Chance(30), l.Line)).ToList(), RequestId: Guid.NewGuid());
        var refund = (await SendAsync(() => admin.RefundSaleAsync(sale.Id, request), r => r.Item.Id)).Item;

        // What is given back is the share of what was paid; with the last piece, exactly the rest.
        foreach (var line in some)
        {
            sale.Back[line.Line] = sale.Back.GetValueOrDefault(line.Line) + line.Left;
        }

        var share = some.Sum(l => l.Price * l.Left) * sale.Paid / sale.Total;
        var rest = sale.Paid - sale.GivenBack;
        Assert.Equal(sale.Currency, refund.Currency);
        Assert.Equal(refund.Amount, refund.Lines!.Sum(l => l.Amount));
        if (sale.Lines.All(l => l.Quantity == sale.Back.GetValueOrDefault(l.Line)))
        {
            Assert.Equal(rest, refund.Amount);
        }
        else
        {
            var unit = sale.Currency == Currency.Usd ? 0.01m : 1m;
            Assert.InRange(refund.Amount, Math.Min(rest, share - (unit * some.Count)), Math.Min(rest, share + (unit * some.Count)));
        }

        if (sale.Box is { } box)
        {
            books.Cash(box, Now, sale.Currency, -refund.Amount, "income");
        }
        else
        {
            books.Post(new(sale.Debtor!, sale.Currency, -refund.Amount), new("income", sale.Currency, refund.Amount));
        }

        books.Back(Today, ReferenceLedger.Sales, sale.Section, sale.Income, sale.Paid, sale.GivenBack, refund.Amount);
        sale.GivenBack += refund.Amount;
        foreach (var line in some)
        {
            var waste = request.Lines?.Single(l => l.LineId == line.Line).Waste ?? false;
            books.Move(line.Product, sale.Warehouse, waste ? 0 : line.Left * line.Pack);
        }

        return $"{Text(refund.Amount, refund.Currency)} of sale id {sale.Id}";
    }

    // Memberships

    private async Task<string?> SubscribeAsync()
    {
        var (client, currency, card) = (tills[AccountingIds.ReceptionBox].Client, CustomerCurrency(), Chance(15));
        var member = await client.CreateMemberAsync(new CreateMemberRequest(
            "Sami", "Haddad", NationalNo: TestData.NationalNo(), PlanId: planId,
            Payment: new PaymentRequest(currency, PaymentMethodId: card ? cardMethod : null, CashBoxId: AccountingIds.ReceptionBox)));
        var payment = Assert.Single(await admin.GetMemberSubscriptionsAsync(member.Id));
        var paid = Due(planPrice, currency, books.Rate);
        Assert.Equal((planPrice, currency, paid), (payment.PricePaid, payment.Currency, payment.PaidAmount));
        var box = card ? BankBox : AccountingIds.ReceptionBox;
        return Joined(payment.Id, ReferenceLedger.Memberships, planPrice, currency, paid, box);
    }

    private string Joined(int id, string kind, decimal price, Currency currency, decimal paid, int box)
    {
        books.Cash(box, Now, currency, paid, "income");
        var income = books.Sold(Today, kind, AccountingIds.ReceptionSection, price, Home, paid, currency, InDollars ? books.Rate : null, Now);
        memberships.Add(new Membership { Id = id, Income = income, Currency = currency, Paid = paid });
        return $"payment {id} of {Text(paid, currency)} into box {box}";
    }

    /// <summary>The trainer pays the gym for some months of private training.</summary>
    private async Task<string?> TrainAsync()
    {
        var (months, currency, card) = (random.Next(1, 4), CustomerCurrency(), Chance(15));
        var payment = await tills[AccountingIds.ReceptionBox].Client.AddPrivateServiceAsync(
            trainer, months, new PaymentRequest(currency, PaymentMethodId: card ? cardMethod : null, CashBoxId: AccountingIds.ReceptionBox));
        var (price, paid) = (months * trainingFee, Due(months * trainingFee, currency, books.Rate));
        Assert.Equal((price, currency, paid), (payment.PricePaid, payment.Currency, payment.PaidAmount));
        return Joined(payment.Id, ReferenceLedger.Training, price, currency, paid, card ? BankBox : AccountingIds.ReceptionBox);
    }

    private async Task<string?> RefundMembershipAsync()
    {
        var open = memberships.Where(m => m.GivenBack < m.Paid).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var payment = Pick(open);
        var same = Chance(75);
        var currency = same ? payment.Currency : payment.Currency == Currency.Usd ? Currency.Syp : Currency.Usd;
        var rest = payment.Paid - payment.GivenBack;
        var amount = same ? Chance(45) ? rest : Math.Max(currency == Currency.Usd ? 0.01m : 1m, ReferenceLedger.Round(rest * random.Next(5, 95) / 100m, currency))
            : currency == Currency.Usd ? 3.21m : 43_210m;
        var box = AnyBox();
        var request = new RefundSubscriptionRequest("Travelling", amount, currency, box, RequestId: Guid.NewGuid());
        await SendAsync(() => admin.RefundSubscriptionAsync(payment.Id, request), r => r.Item.Id);
        books.Cash(box, Now, currency, -amount, "income");
        var kind = payment.Income.Kind;
        if (same)
        {
            books.Back(Today, kind, AccountingIds.ReceptionSection, payment.Income, payment.Paid, payment.GivenBack, amount);
            payment.GivenBack += amount;
        }
        else
        {
            books.Result(Today, kind, AccountingIds.ReceptionSection, -amount, currency, books.Rate, Now);
        }

        return $"{Text(amount, currency)} of payment {payment.Id} ({kind}) from box {box}";
    }

    // Buying

    private async Task<string?> BuyAsync()
    {
        var (supplier, currency, warehouse, section, date) = (Pick(suppliers), AnyCurrency(), Pick(Warehouses), AnySection(), OpenDay());
        var lines = Items.OrderBy(_ => random.Next()).Take(random.Next(1, 4))
            .Select(p => (Product: p, Quantity: random.Next(1, 90_000) / 1_000m, Cost: currency == Currency.Usd ? random.Next(1, 90_000) / 10_000m : random.Next(50, 90_000)))
            .ToList();
        var goods = lines.Sum(l => ReferenceLedger.Round(l.Quantity * l.Cost, currency));
        var discount = Chance(40) ? ReferenceLedger.Round(goods * random.Next(1, 30) / 100m, currency) : 0m;
        var total = goods - discount;
        if (total <= 0)
        {
            return null;
        }

        var pay = Chance(30) ? new PurchasePaymentRequest(AnyBox(), currency, total) : null;
        var request = new CreatePurchaseBillRequest(
            supplier, currency, warehouse, lines.Select(l => new PurchaseLineRequest(l.Product, l.Quantity, l.Cost)).ToList(), date, section, Discount: discount, Payment: pay,
            RequestId: Guid.NewGuid());
        var item = (await SendAsync(() => admin.CreatePurchaseBillAsync(request), r => r.Item.Id)).Item;
        Assert.Equal(total, item.Total);

        books.Post(new("purchases", currency, total), new(SupplierAccount(supplier), currency, -total));
        var rate = books.RateOn(date);
        var bill = new Bill
        {
            Id = item.Id, Supplier = supplier, Currency = currency, Lines = lines, Goods = goods, Total = total, Date = date, Warehouse = warehouse, Section = section, Rate = rate,
            Cost = books.Result(date, ReferenceLedger.Purchases, section, -total, currency, rate, Now), At = Now,
        };
        bills.Add(bill);
        lines.ForEach(l => arrivals.Add(new Arrival(l.Product, warehouse, date, Now, section, discount == 0 ? l.Cost : l.Cost * total / goods, currency, rate, bill)));
        lines.ForEach(l => books.Move(l.Product, warehouse, l.Quantity));
        if (pay is not null)
        {
            Paid(item.Payments.Single(), bill, supplier, currency, total, currency, total, pay.CashBoxId);
        }

        return $"bill id {bill.Id} of {Text(total, currency)} on {date:MM-dd} into warehouse {warehouse}, section {section}" + (pay is null ? "" : $", paid from box {pay.CashBoxId}");
    }

    private async Task<string?> ReturnAsync()
    {
        var open = bills.Where(b => !b.Cancelled && b.Lines.Any(l => l.Quantity > b.Back.GetValueOrDefault(l.Product))).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var bill = Pick(open);
        var whole = Chance(40);
        var lines = bill.Lines
            .Select(l => (l.Product, l.Cost, Left: l.Quantity - bill.Back.GetValueOrDefault(l.Product)))
            .Where(l => l.Left > 0)
            .Select(l => (l.Product, l.Cost, Quantity: whole ? l.Left : Math.Max(0.001m, Math.Round(l.Left * random.Next(5, 100) / 100m, 3))))
            .ToList();
        if (!whole)
        {
            lines = lines.Take(random.Next(1, lines.Count + 1)).ToList();
        }

        var (date, warehouse) = (Today, bill.Warehouse);
        var request = new CreatePurchaseReturnRequest(
            bill.Supplier, bill.Currency, warehouse, lines.Select(l => new PurchaseLineRequest(l.Product, l.Quantity, l.Cost)).ToList(), bill.Id, date, RequestId: Guid.NewGuid());
        var item = (await SendAsync(() => admin.CreatePurchaseReturnAsync(request), r => r.Item.Id)).Item;
        foreach (var line in lines)
        {
            bill.Back[line.Product] = bill.Back.GetValueOrDefault(line.Product) + line.Quantity;
        }

        // The goods go back at what they cost after the discount; when all are back, nothing of the bill is left.
        var returned = bill.Returned + item.Total;
        if (bill.Lines.All(l => l.Quantity == bill.Back.GetValueOrDefault(l.Product)))
        {
            Assert.True(returned == bill.Total, $"bill id {bill.Id} of {bill.Total} is given back completely with {returned} (now {item.Total})");
        }
        else
        {
            var expected = bill.Lines.Sum(l => bill.Back.GetValueOrDefault(l.Product) * l.Cost) * bill.Total / bill.Goods;
            var unit = (bill.Currency == Currency.Usd ? 0.01m : 1m) * (bill.Lines.Count + 1);
            Assert.InRange(returned, expected - unit, expected + unit);
        }

        books.Post(new(SupplierAccount(bill.Supplier), bill.Currency, item.Total), new("purchases", bill.Currency, -item.Total));
        var cost = books.Back(date, ReferenceLedger.Purchases, bill.Section, bill.Cost, bill.Total, bill.Returned, item.Total);
        bill.Returns.Add((date, warehouse, item.Total, lines.Select(l => (l.Product, l.Quantity)).ToList(), cost));
        lines.ForEach(l => books.Move(l.Product, warehouse, -l.Quantity));
        return $"{Text(item.Total, bill.Currency)} of bill id {bill.Id}";
    }

    private async Task<string?> CancelBillAsync()
    {
        var open = bills.Where(b => !b.Cancelled && b.Date > closedUntil && b.Returns.All(r => r.Date > closedUntil)).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var bill = Pick(open);
        await admin.CancelPurchaseAsync(bill.Id, new CancelRequest("Wrong"));
        bill.Cancelled = true;
        var left = bill.Total - bill.Returned;
        books.Post(new(SupplierAccount(bill.Supplier), bill.Currency, left), new("purchases", bill.Currency, -left));
        books.Remove(bill.Cost);
        arrivals.RemoveAll(a => a.Owner == bill);
        foreach (var line in bill.Lines)
        {
            books.Move(line.Product, bill.Warehouse, -line.Quantity);
        }

        foreach (var back in bill.Returns)
        {
            books.Remove(back.Cost);
            foreach (var (product, quantity) in back.Lines)
            {
                books.Move(product, back.Warehouse, quantity);
            }
        }

        return $"bill id {bill.Id}";
    }

    /// <summary>A payment to a supplier: the debt goes down in its own currency, the box in the one that was paid.</summary>
    private void Paid(VoucherDto voucher, Bill? bill, int supplier, Currency debt, decimal settled, Currency currency, decimal amount, int box)
    {
        Assert.Equal((debt, settled), (voucher.SettledCurrency ?? voucher.Currency, voucher.SettledAmount ?? voucher.Amount));
        Settle(1);
        documents.Add(new Undoable($"payment {voucher.Number}", voucher.Date, () => admin.CancelVoucherAsync(voucher.Id, new CancelRequest("Wrong")), () => Settle(-1)));

        void Settle(int sign)
        {
            books.Post(new(SupplierAccount(supplier), debt, sign * settled), new("exchange", debt, -sign * settled));
            books.Cash(box, Now, currency, -sign * amount, "exchange");
            if (bill is not null)
            {
                bill.Paid += sign * settled;
            }
        }
    }

    /// <summary>What an amount takes off a debt in another currency; dollars pay a rest in pounds of less than a cent.</summary>
    private static decimal Settled(decimal amount, Currency currency, Currency debt, decimal rate, decimal owed)
    {
        var settled = ReferenceLedger.Convert(amount, currency, debt, rate);
        return currency == Currency.Usd && debt == Currency.Syp && owed > 0 && Math.Abs(owed - settled) < rate / 100m ? owed : settled;
    }

    private async Task<string?> PaySupplierAsync()
    {
        var unpaid = bills.Where(b => !b.Cancelled && b.Remaining > 0).ToList();
        var bill = unpaid.Count > 0 && Chance(70) ? Pick(unpaid) : null;
        var supplier = bill?.Supplier ?? Pick(suppliers);
        var (currency, box, date) = (AnyCurrency(), AnyBox(), OpenDay());
        var debt = bill?.Currency ?? (Chance(60) ? currency : AnyCurrency());
        var rate = books.RateOn(date);
        var owed = bill?.Remaining ?? -books.Balance(SupplierAccount(supplier), debt);
        var amount = owed > 0 && Chance(60) ? ReferenceLedger.Convert(owed, debt, currency, rate) : Amount(currency);
        if (ReferenceLedger.Convert(amount, currency, debt, rate) == 0 || amount == 0)
        {
            return null;
        }

        var request = new CreateVoucherRequest(
            VoucherPurpose.SupplierPayment, box, currency, amount, date, SupplierId: supplier, BillId: bill?.Id, SettleCurrency: debt, RequestId: Guid.NewGuid());
        var voucher = (await SendAsync(() => admin.CreateVoucherAsync(request), r => r.Item.Id)).Item;
        Paid(voucher, bill, supplier, debt, Settled(amount, currency, debt, rate, owed), currency, amount, box);
        return $"{Text(amount, currency)} from box {box} on {date:MM-dd} for {(bill is null ? "supplier " + supplier : "bill id " + bill.Id)} ({debt})";
    }

    // Debts, the owner's money, others

    private async Task<string?> DebtVoucherAsync(VoucherPurpose purpose, (int? Staff, int? Person) who, Currency currency, Currency debt, decimal amount, DateOnly date)
    {
        var (box, account, rate) = (AnyBox(), DebtorAccount(who), books.RateOn(date));
        var owed = books.Balance(account, debt);
        var advance = purpose == VoucherPurpose.StaffAdvance;
        if (amount == 0 || ReferenceLedger.Convert(amount, currency, debt, rate) == 0)
        {
            return null;
        }

        var request = new CreateVoucherRequest(purpose, box, currency, amount, date, StaffId: who.Staff, PersonId: who.Person, SettleCurrency: debt, RequestId: Guid.NewGuid());
        var voucher = (await SendAsync(() => admin.CreateVoucherAsync(request), r => r.Item.Id)).Item;
        var settled = Settled(amount, currency, debt, rate, advance ? 0 : owed);
        Assert.Equal((debt, settled), (voucher.SettledCurrency ?? voucher.Currency, voucher.SettledAmount ?? voucher.Amount));
        Move(advance ? 1 : -1);
        documents.Add(new Undoable($"voucher {voucher.Number}", date, () => admin.CancelVoucherAsync(voucher.Id, new CancelRequest("Wrong")), () => Move(advance ? -1 : 1)));
        return $"{Text(amount, currency)} on {date:MM-dd}, {Text(settled, debt)} of {account}, box {box}";

        void Move(int sign)
        {
            books.Post(new(account, debt, sign * settled), new("exchange", debt, -sign * settled));
            books.Cash(box, Now, currency, -sign * amount, "exchange");
        }
    }

    private async Task<string?> AdvanceAsync()
    {
        var (who, currency) = (Pick(debtors.Where(d => d.Staff is not null).ToList()), AnyCurrency());
        var amount = currency == Currency.Usd ? random.Next(100, 9_000) / 100m : random.Next(10, 900) * 1_000m;
        return await DebtVoucherAsync(VoucherPurpose.StaffAdvance, who, currency, Chance(80) ? currency : AnyCurrency(), amount, OpenDay());
    }

    private async Task<string?> CollectDebtAsync()
    {
        var owing = debtors.SelectMany(d => Enum.GetValues<Currency>().Select(c => (Who: d, Debt: c, Owed: books.Balance(DebtorAccount(d), c)))).Where(d => d.Owed > 0).ToList();
        if (owing.Count == 0)
        {
            return null;
        }

        var (who, debt, owed) = Pick(owing);
        var (currency, date) = (AnyCurrency(), OpenDay());
        var whole = ReferenceLedger.Convert(owed, debt, currency, books.RateOn(date));
        var amount = Chance(55) ? whole : ReferenceLedger.Round(whole * random.Next(10, 120) / 100m, currency);
        return await DebtVoucherAsync(VoucherPurpose.DebtPayment, who, currency, debt, amount, date);
    }

    private async Task<string?> OtherVoucherAsync()
    {
        var purpose = Pick(new[] { VoucherPurpose.ManagementWithdrawal, VoucherPurpose.ManagementDeposit, VoucherPurpose.OtherPayment, VoucherPurpose.OtherReceipt, VoucherPurpose.Expense });
        var (box, currency, date, section) = (AnyBox(), AnyCurrency(), OpenDay(), AnySection());
        var amount = Amount(currency);
        var isExpense = purpose == VoucherPurpose.Expense;
        var request = new CreateVoucherRequest(
            purpose, box, currency, amount, date, "Somebody", "Something", ExpenseCategoryId: isExpense ? Pick(categories) : null, SectionId: isExpense ? section : null, RequestId: Guid.NewGuid());
        var voucher = (await SendAsync(() => admin.CreateVoucherAsync(request), r => r.Item.Id)).Item;
        var sign = purpose is VoucherPurpose.ManagementDeposit or VoucherPurpose.OtherReceipt ? 1 : -1;
        var account = isExpense ? "expenses" : purpose is VoucherPurpose.OtherReceipt ? "others" : "owner"; // the old "other payment" is a withdrawal too
        books.Cash(box, Now, currency, sign * amount, account);
        var cost = isExpense ? books.Result(date, ReferenceLedger.Expenses, section, -amount, currency, books.RateOn(date), Now) : null;
        var withdrawal = account == "owner" && sign < 0 ? books.Withdraw(date, amount, currency, books.RateOn(date), Now) : null;
        documents.Add(new Undoable($"voucher {voucher.Number}", date, () => admin.CancelVoucherAsync(voucher.Id, new CancelRequest("Wrong")), () =>
        {
            books.Cash(box, Now, currency, -sign * amount, account);
            if (cost is not null)
            {
                books.Remove(cost);
            }

            if (withdrawal is not null)
            {
                books.TakeBack(withdrawal);
            }
        }));
        return $"{purpose} {Text(amount, currency)} on {date:MM-dd}, box {box}";
    }

    // Expenses

    private async Task<string?> SpendAsync()
    {
        var (date, currency, box, section) = (OpenDay(), AnyCurrency(), Chance(75) ? AnyBox() : (int?)null, AnySection());
        var amount = Amount(currency);
        var expense = await admin.CreateExpenseAsync(new SaveExpenseRequest(Pick(categories), date, amount, "Something", SectionId: section, CashBoxId: box, Currency: currency));
        spendings.Add(new Spending
        {
            Id = expense.Id, Date = date, Amount = amount, Currency = currency, Box = box, Section = section, At = Now, Rate = books.RateOn(date),
            Cost = books.Result(date, ReferenceLedger.Expenses, section, -amount, currency, books.RateOn(date), Now),
        });
        PayFor(box, currency, amount);
        return $"id {expense.Id} {Text(amount, currency)} on {date:MM-dd}, box {box}, section {section}";
    }

    private void PayFor(int? box, Currency currency, decimal amount)
    {
        if (box is { } from)
        {
            books.Cash(from, Now, currency, -amount, "expenses");
        }
        else
        {
            books.Post(new("expenses", currency, amount), new("paid elsewhere", currency, -amount));
        }
    }

    private async Task<string?> ChangeExpenseAsync()
    {
        var open = spendings.Where(s => s.Date > closedUntil).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var spending = Pick(open);
        var (date, currency, box, section) = (Chance(50) ? spending.Date : OpenDay(), Chance(70) ? spending.Currency : AnyCurrency(), Chance(70) ? spending.Box : AnyBox(), AnySection());
        var amount = Chance(30) && currency == spending.Currency ? spending.Amount : Amount(currency);
        await admin.UpdateExpenseAsync(spending.Id, new SaveExpenseRequest(Pick(categories), date, amount, "Something else", SectionId: section, CashBoxId: box, Currency: currency));
        PayFor(spending.Box, spending.Currency, -spending.Amount);
        PayFor(box, currency, amount);
        books.Remove(spending.Cost);
        spending.Rate = date == spending.Date ? spending.Rate : books.RateOn(date);
        (spending.Date, spending.Currency, spending.Box, spending.Section, spending.Amount) = (date, currency, box, section, amount);
        spending.Cost = books.Result(date, ReferenceLedger.Expenses, section, -amount, currency, spending.Rate, spending.At);
        return $"id {spending.Id} is {Text(amount, currency)} on {date:MM-dd}, box {box}, section {section}";
    }

    private async Task<string?> DeleteExpenseAsync()
    {
        var open = spendings.Where(s => s.Date > closedUntil).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var spending = Pick(open);
        await admin.DeleteExpenseAsync(spending.Id, "Wrong");
        PayFor(spending.Box, spending.Currency, -spending.Amount);
        books.Remove(spending.Cost);
        spendings.Remove(spending);
        return $"id {spending.Id}";
    }

    // The boxes

    private async Task<string?> TransferAsync()
    {
        var (from, currency, date) = (AnyBox(), AnyCurrency(), OpenDay());
        var to = (from % BankBox) + 1;
        var amount = Amount(currency);
        var request = new CreateCashTransferRequest(from, to, currency, amount, date, RequestId: Guid.NewGuid());
        var transfer = (await SendAsync(() => admin.CreateCashTransferAsync(request), r => r.Item.Id)).Item;
        Move(from, to);
        documents.Add(new Undoable($"transfer {transfer.Number}", date, () => admin.CancelCashTransferAsync(transfer.Id, new CancelRequest("Wrong")), () => Move(to, from)));
        return $"{Text(amount, currency)} from box {from} to {to}";

        void Move(int source, int target)
        {
            books.Cash(source, Now, currency, -amount, "between boxes");
            books.Cash(target, Now, currency, amount, "between boxes");
        }
    }

    /// <summary>What somebody counts in a box: what it holds, or a little more or less.</summary>
    private CurrencyAmounts CountOf(int box)
    {
        var held = books.Held(box);
        return Chance(55) && held.Usd >= 0 && held.Syp >= 0
            ? held
            : new CurrencyAmounts(Math.Max(0, held.Usd + (random.Next(-500, 500) / 100m)), Math.Max(0, held.Syp + (random.Next(-90, 90) * 500m)));
    }

    private async Task<string?> CollectAsync()
    {
        var boxes = new[] { AccountingIds.ReceptionBox, AccountingIds.BarBox, AccountingIds.CafeteriaBox }.OrderBy(_ => random.Next()).Take(random.Next(1, 3)).ToList();
        var lines = new List<(int Box, CurrencyAmounts? Counted, CurrencyAmounts Taken)>();
        foreach (var box in boxes)
        {
            var counted = Chance(60) ? CountOf(box) : null;
            var there = counted ?? books.Held(box);
            var part = Chance(60) ? 100 : random.Next(0, 100);
            lines.Add((box, counted, new CurrencyAmounts(
                ReferenceLedger.Round(Math.Max(0, there.Usd) * part / 100m, Currency.Usd), ReferenceLedger.Round(Math.Max(0, there.Syp) * part / 100m, Currency.Syp))));
        }

        var request = new CreateCashCollectionRequest(lines.Select(l => new CashCollectionLineRequest(l.Box, l.Counted, l.Taken)).ToList(), MainBox, RequestId: Guid.NewGuid());
        var held = lines.ToDictionary(l => l.Box, l => books.Held(l.Box));
        var collection = (await SendAsync(() => admin.CreateCashCollectionAsync(request), r => r.Item.Id)).Item;
        var at = Now;
        var made = new List<ReferenceLedger.BoxCount>();
        foreach (var (box, counted, taken) in lines)
        {
            var line = collection.Lines.Single(l => l.CashBoxId == box);
            Assert.Equal((held[box], counted ?? held[box], taken), (line.Balance, line.Counted, line.Taken));
            if (counted is not null)
            {
                made.Add(books.Count(box, at, counted));
            }
        }

        Take(1);
        documents.Add(new Undoable($"collection {collection.Number}", collection.Date, () => admin.CancelCashCollectionAsync(collection.Id, new CancelRequest("Wrong")), () =>
        {
            made.ForEach(count => books.Cancel(count, Today));
            Take(-1);
        }));
        return string.Join("; ", lines.Select(l => $"box {l.Box} counted {l.Counted?.ToString() ?? "-"} taken {l.Taken}"));

        void Take(int sign)
        {
            foreach (var (box, _, taken) in lines)
            {
                foreach (var currency in Enum.GetValues<Currency>().Where(c => taken.In(c) != 0))
                {
                    books.Cash(box, Now, currency, -sign * taken.In(currency), "between boxes");
                    books.Cash(MainBox, Now, currency, sign * taken.In(currency), "between boxes");
                }
            }
        }
    }

    private async Task<string?> CancelDocumentAsync()
    {
        var open = documents.Where(d => d.Date > closedUntil).ToList();
        if (open.Count == 0)
        {
            return null;
        }

        var document = Pick(open);
        await document.CancelAsync();
        Assert.Equal("already_cancelled", (await Assert.ThrowsAsync<GymApiException>(document.CancelAsync)).Code);
        document.Undo();
        documents.Remove(document);
        return document.Name;
    }

    private async Task<string?> ShiftAsync()
    {
        var box = Pick(tills.Keys.ToList());
        var client = tills[box].Client;
        var (held, counted) = (books.Held(box), CountOf(box));
        if (await client.GetCurrentShiftAsync() is { } open)
        {
            var closed = await client.CloseShiftAsync(open.Id, new CloseShiftRequest(Counted: counted));
            Assert.Equal((held, counted, counted.Minus(held)), (closed.Cash!.Expected, closed.Cash.Counted!, closed.Cash.Difference!));
            books.Count(box, Now, counted);
            Same($"items sold in the shift of box {box}", closed.SalesTotal, closed.Products.Sum(p => p.Total));
            return $"box {box} closed with {counted}, it held {held}";
        }

        var shift = await client.OpenShiftAsync(new OpenShiftRequest("Till " + box, Opening: counted, CashBoxId: box));
        Assert.Equal((box, counted), (shift.CashBoxId ?? 0, shift.Opening!));
        books.Count(box, Now, counted);
        return $"box {box} opened with {counted}, it held {held}";
    }

    private async Task<string?> CorrectOpeningAsync()
    {
        if (closedUntil >= Start)
        {
            return null; // the month of the opening balances is closed
        }

        var box = AnyBox(); // also one whose first count said what it had
        var amount = new CurrencyAmounts(random.Next(20_000, 90_000) / 100m, random.Next(100, 900) * 10_000m);
        if (extra.Next(100) < 30)
        {
            amount = extra.Next(2) == 0 ? amount with { Usd = 0 } : amount with { Syp = 0 }; // nobody knows what it had in that currency
        }

        await admin.SetOpeningBalanceAsync(box, new SetOpeningBalanceRequest(amount, Start));
        books.SetOpening(box, amount);
        return $"box {box} {amount}";
    }

    // The goods

    private async Task<string?> MoveGoodsAsync()
    {
        var kind = Pick(new[] { StockDocumentKind.Transfer, StockDocumentKind.Transfer, StockDocumentKind.Issue, StockDocumentKind.Waste });
        var (from, date) = (Pick(Warehouses), OpenDay());
        int? to = kind == StockDocumentKind.Transfer ? (from % 3) + 1 : null;
        var lines = Items.OrderBy(_ => random.Next()).Take(random.Next(1, 3)).Select(p => new StockLineRequest(p, random.Next(1, 20_000) / 1_000m)).ToList();
        var requestId = Guid.NewGuid();
        var document = (await SendAsync(
            () => to is { } target
                ? admin.CreateStockTransferAsync(new CreateStockTransferRequest(from, target, lines, Date: date, RequestId: requestId))
                : admin.CreateStockIssueAsync(new CreateStockIssueRequest(kind, from, lines, "Kitchen", date, requestId)),
            r => r.Item.Id)).Item;
        Move(1);
        var cost = to is { } into ? lines.SelectMany(l => CarryCost(l.ProductId, l.Quantity, from, into, date, document)).ToList() : [];
        documents.Add(new Undoable($"{kind} {document.Number}", date, () => admin.CancelStockDocumentAsync(document.Id, new CancelRequest("Wrong")), () =>
        {
            Move(-1);
            books.TakeBack(cost);
            arrivals.RemoveAll(a => a.Owner == (object)document);
        }));
        return $"{kind} from warehouse {from} to {to}: " + string.Join(", ", lines.Select(l => $"{l.Quantity} of {l.ProductId}"));

        void Move(int sign)
        {
            foreach (var line in lines)
            {
                books.Move(line.ProductId, from, -sign * line.Quantity);
                if (to is { } target)
                {
                    books.Move(line.ProductId, target, sign * line.Quantity);
                }
            }
        }
    }

    /// <summary>
    /// Who bore the goods in the warehouse they leave gives their cost to the section of the warehouse they go to: the newest bill
    /// or transfer that brought the item there says who, and what one unit cost; without one, the warehouse's own section, at the
    /// cost of the newest bill anywhere (no bill at all: no cost is known).
    /// </summary>
    private IReadOnlyList<ReferenceLedger.Entry> CarryCost(int product, decimal quantity, int from, int to, DateOnly day, object document)
    {
        static int? SectionOf(int warehouse) => warehouse switch { 2 => AccountingIds.BarSection, 3 => AccountingIds.CafeteriaSection, _ => null };
        var last = arrivals.Where(a => a.Product == product && a.Warehouse == from && a.Day <= day).OrderBy(a => a.Day).ThenBy(a => a.At).LastOrDefault();
        var section = last is null ? SectionOf(from) : last.Section;
        var source = last?.UnitCost is not null ? last
            : arrivals.Where(a => a.Product == product && a.Owner is Bill).OrderBy(a => a.Day).ThenBy(a => ((Bill)a.Owner).Id).LastOrDefault();
        if (source is null)
        {
            arrivals.Add(new Arrival(product, to, day, Now, SectionOf(to), null, default, null, document));
            return [];
        }

        var (unit, currency) = (source.UnitCost!.Value, source.Currency);
        var rate = books.RateOf(currency, source.Rate, source.Day, source.At);
        arrivals.Add(new Arrival(product, to, day, Now, SectionOf(to), Math.Round(unit, 8, MidpointRounding.AwayFromZero), currency, rate, document));
        return books.MoveCost(day, section, SectionOf(to), ReferenceLedger.Round(quantity * unit, currency), currency, rate, Now);
    }

    private async Task<string?> AdjustStockAsync()
    {
        var (product, warehouse) = (Pick(Items), Pick(Warehouses));
        var counted = Math.Max(0, books.Quantity(product, warehouse) + (random.Next(-3_000, 3_000) / 1_000m));
        await admin.AdjustStockAsync(new StockAdjustmentRequest(product, CountedQuantity: counted, Note: "Counted", WarehouseId: warehouse));
        books.Move(product, warehouse, counted - books.Quantity(product, warehouse));
        return $"{counted} of {product} in warehouse {warehouse}";
    }

    // The days

    /// <summary>One to four days later, usually with a new rate. After the end of a month its salaries are paid and the month is closed.</summary>
    private async Task<string?> NextDayAsync(DateOnly? day = null)
    {
        var before = Today;
        gym.Time.SetToday(day ?? before.AddDays(random.Next(1, 5)), 8);
        if (Chance(70))
        {
            await EnterRateAsync(Math.Round(books.Rate * random.Next(85, 121) / 100m, 2));
        }

        if (before.Month == Today.Month)
        {
            return $"{Today:MM-dd}, a dollar is {books.Rate}";
        }

        if (!payrolls.Any(p => (p.Year, p.Month) == (before.Year, before.Month)))
        {
            await PayMonthAsync(before.Year, before.Month);
        }

        Done[MonthEnd] = Done.GetValueOrDefault(MonthEnd) + 1;
        await admin.CloseMonthAsync(before.Year, before.Month, new MonthCloseRequest());
        closedUntil = new DateOnly(Today.Year, Today.Month, 1).AddDays(-1);
        var refused = await Assert.ThrowsAsync<GymApiException>(() => admin.CreateExpenseAsync(new SaveExpenseRequest(categories[0], closedUntil, 5_000m, CashBoxId: MainBox)));
        Assert.Equal("month_closed", refused.Code);
        if (payrolls.FirstOrDefault(p => p.PaidOn <= closedUntil) is { } locked)
        {
            Assert.Equal(
                "month_closed",
                (await Assert.ThrowsAsync<GymApiException>(() => admin.CancelPayrollAsync(locked.Year, locked.Month, new CancelPayrollRequest("Wrong", locked.RunId)))).Code);
        }

        return $"{Today:MM-dd}, a dollar is {books.Rate}; the month before is paid and closed";
    }

    /// <summary>All prices go to the other currency: to dollars always with a new rate, to pounds sometimes with one.</summary>
    private async Task<string?> SwitchAsync()
    {
        var to = InDollars ? Currency.Syp : Currency.Usd;
        decimal? typed = to == Currency.Usd || Chance(50) ? Math.Round(books.Rate * random.Next(85, 121) / 100m, 2) : null;
        var changed = await admin.ChangeInputCurrencyAsync(new ChangeCurrencyRequest(to, typed));
        if (typed is { } entered)
        {
            rateIds.Add((Now, (await admin.GetExchangeRateAsync()).Rate!.Id, entered));
            books.SetRate(Today, entered);
        }

        var rate = books.Rate;
        foreach (var product in prices.Keys.ToList())
        {
            prices[product] = Converted(prices[product]);
        }

        (planPrice, trainingFee) = (Converted(planPrice), Converted(trainingFee));
        books.Switch(Today, Now, to, rate);
        priceLists.Add((Now, to, new Dictionary<int, decimal>(prices)));
        Assert.Equal((to, rate, trainingFee), (changed.Settings.InputCurrency, changed.Change.SypPerUsd, changed.Settings.PrivateTrainingMonthlyFee));
        Assert.Equal((planPrice, to), (await admin.GetPlansAsync()).Where(p => p.Id == planId).Select(p => (p.Price, p.PriceCurrency)).Single());
        foreach (var product in (await admin.GetProductsAsync()).Where(p => prices.ContainsKey(p.Id)))
        {
            Assert.Equal((prices[product.Id], to), (product.Price, product.PriceCurrency));
            Assert.All(product.Options!, o => Assert.Equal(prices[-o.Id], o.Price));
        }

        return $"{to} at {rate}";

        decimal Converted(decimal price) => to == Currency.Usd
            ? ReferenceLedger.Round(price / rate, Currency.Usd)
            : Math.Round(price * rate / sypStep, 0, MidpointRounding.AwayFromZero) * sypStep;
    }

    /// <summary>
    /// Between the other work: a payroll that is paid and not in a closed month is taken back, or a month that is not paid (one
    /// that was taken back, or already the one that is running) is paid.
    /// </summary>
    private async Task<string?> PayrollWorkAsync()
    {
        var open = payrolls.Where(p => p.PaidOn > closedUntil).ToList();
        if (open.Count > 0 && extra.Next(100) < 50)
        {
            return await CancelPayrollAsync(open[extra.Next(open.Count)]);
        }

        var months = unpaid.Where(m => !payrolls.Any(p => (p.Year, p.Month) == m)).ToList();
        if (!payrolls.Any(p => (p.Year, p.Month) == (Today.Year, Today.Month)) && !months.Contains((Today.Year, Today.Month)))
        {
            months.Add((Today.Year, Today.Month));
        }

        if (months.Count == 0)
        {
            return null;
        }

        var (year, month) = months[extra.Next(months.Count)];
        await PayMonthAsync(year, month);
        Done[PaidAgain] = Done.GetValueOrDefault(PaidAgain) + 1;
        return $"the payroll of {year}-{month} is paid";
    }

    /// <summary>
    /// A payment is taken back: the cash comes back into the box, the debts are owed again and what was carried over is not. Who
    /// has that taken already by a later payroll has a credit then, and the answer says so.
    /// </summary>
    private async Task<string?> CancelPayrollAsync(PaidMonth paid)
    {
        var request = new CancelPayrollRequest("Wrong", paid.RunId);
        var result = await admin.CancelPayrollAsync(paid.Year, paid.Month, request);
        Assert.Equal("already_cancelled", (await Assert.ThrowsAsync<GymApiException>(() => admin.CancelPayrollAsync(paid.Year, paid.Month, request))).Code);
        paid.Undo();
        payrolls.Remove(paid);
        unpaid.Add((paid.Year, paid.Month));
        Assert.Equal((PayrollStatus.Draft, (int?)null), (result.Item.Status, result.Item.RunId));
        Assert.Contains(result.Item.Cancelled!, c => c.RunId == paid.RunId);
        var credits = paid.Carried.Where(c => c.Value > 0)
            .Select(c => (Staff: (long?)c.Key, Credit: -books.Balance(DebtorAccount((c.Key, null)), paid.Currency)))
            .Where(c => c.Credit > 0).OrderBy(c => c.Staff).ToList();
        Assert.Equal(
            credits, result.Warnings.Where(w => w.Kind == AccountingWarningKind.CarriedDebtSettled).Select(w => (Staff: (long?)w.Id, Credit: w.Value)).OrderBy(w => w.Staff).ToList());
        Done[TakenBack] = Done.GetValueOrDefault(TakenBack) + 1;
        return $"the payment {paid.RunId} of the payroll {paid.Year}-{paid.Month} is cancelled, credits: {credits.Count}";
    }

    /// <summary>
    /// The positions have no salary here, so each net is the typed bonus less the typed deduction (one of them below zero).
    /// The cost is every net, also the one below zero: who earned less than nothing owes it to the gym (debtor against salaries),
    /// and the next payroll takes it. The cash is what the others earned less the debts taken off.
    /// </summary>
    private async Task PayMonthAsync(int year, int month)
    {
        foreach (var old in await admin.GetPayAdjustmentsAsync(year, month))
        {
            await admin.DeletePayAdjustmentAsync(old.Id); // the month was paid before and is changed now
        }

        var scale = InDollars ? 1m : 10_000m;
        var nets = new Dictionary<int, decimal>();
        foreach (var staff in staffSections.Keys)
        {
            var (bonus, deduction) = (ReferenceLedger.Round(random.Next(1_000, 60_000) / 100m * scale, Home), ReferenceLedger.Round(random.Next(1_000, 30_000) / 100m * scale, Home));
            if (nets.Count == 0)
            {
                deduction = bonus + (75m * scale);
            }

            await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(staff, year, month, PayAdjustmentKind.Bonus, bonus, "Worked"));
            await admin.CreatePayAdjustmentAsync(new SavePayAdjustmentRequest(staff, year, month, PayAdjustmentKind.Deduction, deduction, "Broken"));
            nets[staff] = bonus - deduction;
        }

        var other = InDollars ? Currency.Syp : Currency.Usd;
        var expected = nets.ToDictionary(n => n.Key, n =>
        {
            var debt = books.Balance(DebtorAccount((n.Key, null)));
            return Math.Max(0, Math.Min(n.Value, debt.In(Home) + ReferenceLedger.Convert(debt.In(other), other, Home, books.Rate)));
        });
        var box = AnyBox();
        var paid = await admin.PayPayrollAsync(year, month, new PayPayrollRequest(CashBoxId: box));
        var (currency, undo) = (Home, new List<ReferenceLedger.Line[]>());
        void Book(params ReferenceLedger.Line[] lines)
        {
            books.Post(lines);
            undo.Add(lines.Select(l => l with { Amount = -l.Amount }).ToArray());
        }

        foreach (var (staff, net) in nets)
        {
            var line = paid.Lines.Single(l => l.StaffId == staff);
            Assert.Equal((net, expected[staff], Math.Max(0, -net)), (line.Net, line.DebtDeduction, line.CarriedOver));

            // The debt in the currency of the salary first, then the other one at today's rate.
            var account = DebtorAccount((staff, null));
            var left = expected[staff];
            var own = Math.Min(left, Math.Max(0, books.Balance(account, Home)));
            Settle(Home, own);
            left -= own;
            var foreign = books.Balance(account, other);
            if (left > 0 && foreign > 0)
            {
                Settle(other, left == ReferenceLedger.Convert(foreign, other, Home, books.Rate) ? foreign : Math.Min(foreign, ReferenceLedger.Convert(left, Home, other, books.Rate)));
            }

            if (net >= 0)
            {
                Book(new("salaries", Home, net), new("salaries to pay", Home, -net));
            }
            else
            {
                Book(new(account, Home, -net), new("salaries", Home, net));
            }

            Book(new("salaries to pay", Home, expected[staff]), new("exchange", Home, -expected[staff]));

            void Settle(Currency of, decimal amount) => Book(new(account, of, -amount), new("exchange", of, amount));
        }

        var earned = nets.Where(n => staffSections[n.Key] is not null).GroupBy(n => staffSections[n.Key]!.Value).ToDictionary(g => g.Key, g => g.Sum(n => n.Value));
        var cost = books.Payroll(Today, earned, nets.Values.Sum(), Home, books.Rate, Now);
        var cash = nets.Sum(n => Math.Max(0, n.Value) - expected[n.Key]);
        Assert.Equal((nets.Values.Sum(), cash), (paid.TotalNet, paid.TotalToPay));
        books.Cash(box, Now, Home, -cash, "salaries to pay");
        Assert.Equal(0m, books.Balance("salaries to pay", Home));
        unpaid.Remove((year, month));
        payrolls.Add(new PaidMonth(year, month, paid.RunId!.Value, Today, Home, nets.ToDictionary(n => n.Key, n => Math.Max(0, -n.Value)), () =>
        {
            undo.ForEach(lines => books.Post(lines));
            books.Cash(box, Now, currency, cash, "salaries to pay");
            foreach (var part in cost)
            {
                books.Remove(part);
            }
        }));
        log.Add($"   payroll {year}-{month}: nets {string.Join(", ", nets.Values)}; debts taken {string.Join(", ", expected.Values)}; box {box}");
    }

    // The comparison

    private async Task CompareAsync(bool everything)
    {
        foreach (var currency in Enum.GetValues<Currency>())
        {
            Assert.Equal(0m, books.Everything(currency)); // assets = liabilities + equity
        }

        var boxes = await admin.GetCashBoxesAsync(includeInactive: true);
        foreach (var box in boxes)
        {
            Same($"box {box.Id}", books.Held(box.Id), box.Balance);
            Same($"box {box.Id} (books)", books.Balance(ReferenceLedger.Box(box.Id)), box.Balance);
        }

        var accounts = await admin.GetSuppliersAsync(includeInactive: true);
        foreach (var supplier in accounts)
        {
            Same($"supplier {supplier.Id}", CurrencyAmounts.Zero.Minus(books.Balance(SupplierAccount(supplier.Id))), supplier.Balance);
        }

        var people = await admin.GetDebtorsAsync(includeSettled: true);
        foreach (var who in debtors)
        {
            Same(DebtorAccount(who), books.Balance(DebtorAccount(who)), people.SingleOrDefault(d => d.StaffId == who.Staff && d.PersonId == who.Person)?.Balance ?? CurrencyAmounts.Zero);
        }

        var stock = await admin.GetWarehouseStockAsync();
        foreach (var row in stock.Rows.Where(r => prices.ContainsKey(r.ProductId)))
        {
            foreach (var warehouse in Warehouses)
            {
                Same($"stock of {row.ProductId} in {warehouse}", books.Quantity(row.ProductId, warehouse), row.QuantityIn(warehouse));
            }
        }

        await CompareProfitAsync(Start.AddDays(-1), Today);
        var dashboard = await admin.GetDashboardAsync();
        Same("today's memberships", books.Total(Today, Today, ReferenceLedger.Memberships), dashboard.RevenueSubscriptions);
        Same("today's private training", books.Total(Today, Today, ReferenceLedger.Training), dashboard.RevenuePrivateTraining);
        Same("today's sales", books.Total(Today, Today, ReferenceLedger.Sales), dashboard.RevenueCafeteria);
        if (everything)
        {
            await CompareReportsAsync(boxes, accounts, people, stock);
        }
    }

    private async Task<ProfitReportDto> CompareProfitAsync(DateOnly from, DateOnly to)
    {
        var name = $"{from:MM-dd} to {to:MM-dd}: ";
        var profit = await admin.GetProfitReportAsync(from, to);
        Same(name + "memberships", books.Total(from, to, ReferenceLedger.Memberships), profit.Subscriptions);
        Same(name + "private training", books.Total(from, to, ReferenceLedger.Training), profit.PrivateTraining);
        Same(name + "sales", books.Total(from, to, ReferenceLedger.Sales), profit.Cafeteria);
        Same(name + "purchases", -books.Total(from, to, ReferenceLedger.Purchases), profit.Purchases);
        Same(name + "salaries and expenses", -books.Total(from, to, ReferenceLedger.Expenses) - books.Total(from, to, ReferenceLedger.Salaries), profit.Expenses);
        Same(name + "cash differences", books.Total(from, to, ReferenceLedger.Differences), profit.CashDifferences);
        Same(name + "profit", books.Profit(from, to), profit.Profit);
        Same(name + "withdrawals", books.Withdrawn(from, to), profit.Withdrawals);
        Same(name + "cash differences of the months", profit.CashDifferences, profit.ByMonth.Sum(m => m.CashDifferences));
        Same(name + "months", profit.Profit, profit.ByMonth.Sum(m => m.Profit));

        var sections = await admin.GetSectionProfitAsync(from, to);
        Same(name + "sections", profit.Profit, sections.Profit);
        Same(name + "withdrawals on the sections' report", profit.Withdrawals, sections.Withdrawals);
        Same(name + "goods between sections", 0m, sections.Sections.Sum(s => s.GoodsMoved));
        foreach (var section in sections.Sections)
        {
            var which = $"{name}section {section.SectionId?.ToString(CultureInfo.InvariantCulture) ?? "general"} ";
            Same(which + "memberships", books.TotalOf(from, to, ReferenceLedger.Memberships, section.SectionId), section.Subscriptions);
            Same(which + "private training", books.TotalOf(from, to, ReferenceLedger.Training, section.SectionId), section.PrivateTraining);
            Same(which + "goods from other sections", books.MovedTo(from, to, section.SectionId), section.GoodsMoved);
            Same(which + "sales", books.TotalOf(from, to, ReferenceLedger.Sales, section.SectionId), section.Sales);
            Same(which + "purchases", -books.TotalOf(from, to, ReferenceLedger.Purchases, section.SectionId), section.Purchases);
            Same(which + "salaries", -books.TotalOf(from, to, ReferenceLedger.Salaries, section.SectionId), section.Salaries);
            Same(which + "expenses", -books.TotalOf(from, to, ReferenceLedger.Expenses, section.SectionId), section.Expenses);
            Same(which + "cash differences", books.TotalOf(from, to, ReferenceLedger.Differences, section.SectionId), section.CashDifferences);
        }

        return profit;
    }

    /// <summary>The same figures on every other report: days, statements, the log of the boxes, purchases, sales, goods.</summary>
    private async Task CompareReportsAsync(IReadOnlyList<CashBoxDto> boxes, IReadOnlyList<SupplierDto> accounts, IReadOnlyList<DebtorDto> people, WarehouseStockReportDto stock)
    {
        var (from, middle) = (Start.AddDays(-1), Start.AddDays((Today.DayNumber - Start.DayNumber) / 2));
        var whole = await admin.GetProfitReportAsync(from, Today);
        var days = 0m;
        for (var day = from; day <= Today; day = day.AddDays(1))
        {
            var one = await admin.GetProfitReportAsync(day, day);
            Same($"profit of {day:MM-dd}", books.Profit(day, day), one.Profit);
            days += one.Profit;
        }

        Same("the days together", whole.Profit, days);
        await CompareProfitAsync(from, middle);

        foreach (var box in boxes)
        {
            var (first, second) = (await admin.GetCashBoxStatementAsync(box.Id, from, middle), await admin.GetCashBoxStatementAsync(box.Id, middle.AddDays(1), Today.AddDays(1)));
            Same($"statement of box {box.Id}: opening", CurrencyAmounts.Zero, first.Opening);
            Same($"statement of box {box.Id}: carried over", first.Closing, second.Opening);
            Same($"statement of box {box.Id}: closing", box.Balance, second.Closing);
            Same($"statement of box {box.Id}: rows", second.Closing, second.Opening.Plus(CurrencyAmounts.Sum(second.Movements.Select(m => (m.Currency, m.Amount)))));
        }

        var log = await admin.GetCashLogAsync(from, Today);
        Same("the log of all boxes", CurrencyAmounts.Sum(boxes.SelectMany(b => new[] { (Currency.Usd, b.Balance.Usd), (Currency.Syp, b.Balance.Syp) })), log.In.Minus(log.Out));
        Same("the transfers of all boxes", log.TransfersIn, log.TransfersOut);

        foreach (var supplier in accounts)
        {
            var statement = await admin.GetSupplierStatementAsync(supplier.Id, middle, Today);
            Same($"statement of supplier {supplier.Id}", supplier.Balance, statement.Closing);
            Same($"statement of supplier {supplier.Id}: rows", statement.Closing, statement.Opening.Plus(CurrencyAmounts.Sum(statement.Entries.Select(e => (e.Currency, e.Amount)))));
        }

        foreach (var person in people)
        {
            var statement = await admin.GetDebtorStatementAsync(person.StaffId, person.PersonId, middle, Today);
            Same($"statement of {person.Name}", person.Balance, statement.Closing);
        }

        foreach (var bill in bills.Where(b => !b.Cancelled))
        {
            Same($"bill id {bill.Id}: open", bill.Remaining, (await admin.GetPurchaseAsync(bill.Id)).Remaining);
        }

        var purchases = await admin.GetPurchasesReportAsync(from, Today);
        Same("purchases report", whole.Purchases, purchases.Total);
        Same("purchases by supplier", purchases.Total, purchases.BySupplier.Sum(s => s.Total));
        Same("purchases by section", purchases.Total, purchases.BySection.Sum(s => s.Total));
        Same("purchases by item", purchases.Total, purchases.ByItem.Sum(s => s.Total));

        var sold = await admin.GetSalesReportAsync(from, Today);
        Same("sales report", whole.Cafeteria, sold.NetTotal);
        Same("sales by day", sold.Total, sold.ByDay.Sum(d => d.Total));
        Same("sales by item", sold.Total, sold.ByProduct.Sum(p => p.Total));
        Same("sales by cashier", sold.Total, sold.ByCashier.Sum(c => c.Total));
        var joined = await admin.GetSubscriptionReportAsync(from, Today);
        Same("memberships report", whole.Subscriptions + whole.PrivateTraining, joined.NetTotal);
        Same("memberships by kind", joined.Total, joined.ByPlan.Sum(r => r.Total));
        for (var day = from; day <= Today; day = day.AddDays(1))
        {
            Same($"sales of {day:MM-dd}", books.Total(day, day, ReferenceLedger.Sales), OfDay(sold.ByDay, day) - OfDay(sold.RefundsByDay, day));
            Same($"memberships of {day:MM-dd}", books.Total(day, day, ReferenceLedger.Memberships) + books.Total(day, day, ReferenceLedger.Training), OfDay(joined.ByDay, day) - OfDay(joined.RefundsByDay, day));
        }

        static decimal OfDay(IReadOnlyList<DayAmount>? days, DateOnly day) => days?.Where(d => d.Date == day).Sum(d => d.Total) ?? 0m;

        foreach (var warehouse in Warehouses)
        {
            var goods = await admin.GetGoodsMovementAsync(warehouse, from, Today);
            foreach (var row in goods.Rows.Where(r => prices.ContainsKey(r.ProductId)))
            {
                Same($"goods report of {row.ProductId} in {warehouse}", books.Quantity(row.ProductId, warehouse), row.Quantity.Closing);
            }
        }

        // The goods are worth the net cost of the newest bill that is not cancelled, at its own rate (without a bill: nothing).
        Same("stock value on two reports", stock.TotalValue, whole.StockValue ?? 0m);
        var unit = InDollars ? 0.01m : 1m;
        foreach (var row in stock.Rows.Where(r => prices.ContainsKey(r.ProductId)))
        {
            var bill = bills.Where(b => !b.Cancelled && b.Lines.Any(l => l.Product == row.ProductId)).OrderBy(b => b.Date).ThenBy(b => b.Id).LastOrDefault();
            var quantity = Warehouses.Sum(w => books.Quantity(row.ProductId, w));
            var value = bill is null ? 0 : books.Worth(quantity * bill.Lines.Single(l => l.Product == row.ProductId).Cost * bill.Total / bill.Goods, bill.Currency, bill.Rate, bill.Date, bill.At);
            Assert.InRange(row.Value ?? 0m, value - unit, value + unit);
        }
    }

    private static void Same<T>(string what, T expected, T actual) =>
        Assert.True(EqualityComparer<T>.Default.Equals(expected, actual), $"{what}: the reference says {expected}, the system says {actual}");
}
