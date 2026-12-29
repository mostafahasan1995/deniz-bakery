using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>
/// The accounting reports (A1) as <see cref="ReportDocument"/>s: the same tables feed the screen, the print-out and the
/// CSV file (<see cref="CsvExport"/>: UTF-8 with a byte order mark, so Excel shows Arabic). Dollars and pounds stand in
/// columns of their own, never added together.
/// </summary>
public static class AccountingTables
{
    /// <summary>A box: opening + in − out = closing per currency, with every movement.</summary>
    public static ReportDocument BoxStatement(CashBoxStatementDto statement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return new ReportDocument(
            "box-statement",
            AccountingText.BoxStatementTitle.Format(language, Name(statement.Box.NameEn, statement.Box.NameAr, language)),
            ReportTables.RangeText(statement.From, statement.To, language),
            statement.From,
            statement.To,
            [
                .. Totals(AccountingText.Opening, statement.Opening, language),
                .. Totals(AccountingText.In, statement.In, language),
                .. Totals(AccountingText.Out, statement.Out, language),
                .. Totals(AccountingText.Closing, statement.Closing, language),
            ],
            [.. Kinds(statement.Kinds, language), MovementTable(statement.Movements, null, language)]);
    }

    /// <summary>
    /// The movements of all boxes together as the filter left them (A2), with the totals per kind of operation. The transfers
    /// between boxes are totals of their own. <paramref name="filter"/>: what was chosen, written under the title.
    /// </summary>
    public static ReportDocument CashLog(CashLogDto log, string filter, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(log);
        var range = ReportTables.RangeText(log.From, log.To, language);
        var totals = new List<ReportTotal>();
        if (log.Opening is { } opening)
        {
            totals.AddRange(Totals(AccountingText.Opening, opening, language));
        }

        totals.AddRange(Totals(AccountingText.In, log.In, language));
        totals.AddRange(Totals(AccountingText.Out, log.Out, language));
        totals.AddRange(Totals(AccountingText.MovementTransferIn, log.TransfersIn, language));
        totals.AddRange(Totals(AccountingText.MovementTransferOut, log.TransfersOut, language));
        if (log.Closing is { } closing)
        {
            totals.AddRange(Totals(AccountingText.Closing, closing, language));
        }

        return new ReportDocument(
            "cash-log",
            CollectionsText.LogTitle.For(language),
            string.IsNullOrWhiteSpace(filter) ? range : AccountingUiText.Joined.Format(language, range, filter),
            log.From,
            log.To,
            totals,
            [.. Kinds(log.Kinds, language), MovementTable(log.Movements, log.Boxes, language)]);
    }

    /// <summary>Every movement; with <paramref name="boxes"/> a column says in which box.</summary>
    private static ReportTable MovementTable(IReadOnlyList<CashMovementDto> movements, IReadOnlyList<CashBoxDto>? boxes, AppLanguage language)
    {
        var names = boxes?.ToDictionary(b => b.Id, b => Name(b.NameEn, b.NameAr, language));
        ReportCell Details(CashMovementDto movement)
        {
            var text = MovementFormat.Detail(movement, language);
            return new ReportCell(BidiText.FixNumbers(text, language), text);
        }

        List<ReportColumn> columns =
        [
            Text(ReportsText.ColumnDate, language),
            Text(AccountingText.ColumnType, language),
            Text(AccountingText.ColumnNumber, language),
            Text(CollectionsText.ColumnDetails, language),
            Text(ReportsText.ColumnStaff, language),
            MoneyColumn(AccountingText.InUsd, language),
            MoneyColumn(AccountingText.OutUsd, language),
            MoneyColumn(AccountingText.InSyp, language),
            MoneyColumn(AccountingText.OutSyp, language),
        ];
        if (names is not null)
        {
            columns.Insert(1, Text(CollectionsText.ColumnBox, language));
        }

        return new ReportTable(
            AccountingText.Movements.For(language),
            columns,
            movements.Select(m =>
            {
                List<ReportCell> cells =
                [
                    ReportTables.DateCell(m.Day, language),
                    ReportTables.TextCell(MovementFormat.Kind(m, language)),
                    NumberOrEmpty(m.Number),
                    Details(m),
                    ReportTables.TextCell(m.StaffName),
                    Part(m, Currency.Usd, into: true, language),
                    Part(m, Currency.Usd, into: false, language),
                    Part(m, Currency.Syp, into: true, language),
                    Part(m, Currency.Syp, into: false, language),
                ];
                if (names is not null)
                {
                    cells.Insert(1, ReportTables.TextCell(names.GetValueOrDefault(m.CashBoxId, "")));
                }

                return (IReadOnlyList<ReportCell>)cells;
            }).ToList(),
            Wide: names is null ? 3 : 4);
    }

    /// <summary>In and out per kind of operation, per currency (none when the server sent no totals).</summary>
    private static IReadOnlyList<ReportTable> Kinds(IReadOnlyList<CashKindTotalDto>? kinds, AppLanguage language) =>
        kinds is not { Count: > 0 } ? [] :
        [
            new ReportTable(
                CollectionsText.ShowKinds.For(language),
                [
                    Text(CollectionsText.ColumnKind, language),
                    MoneyColumn(AccountingText.InUsd, language),
                    MoneyColumn(AccountingText.OutUsd, language),
                    MoneyColumn(AccountingText.InSyp, language),
                    MoneyColumn(AccountingText.OutSyp, language),
                ],
                kinds.Select(k => Row(
                    ReportTables.TextCell(AccountingText.Movement(k.Type).For(language)),
                    ReportTables.MoneyCell(k.In.Usd, language),
                    ReportTables.MoneyCell(k.Out.Usd, language),
                    ReportTables.SypCell(k.In.Syp, language),
                    ReportTables.SypCell(k.Out.Syp, language))).ToList(),
                Wide: 0),
        ];

    /// <summary>A supplier's account: what we owe him before, the bills, returns and payments, and after.</summary>
    public static ReportDocument SupplierStatement(SupplierStatementDto statement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return Account(
            "supplier-statement", AccountingText.SupplierStatementTitle.Format(language, statement.Supplier.Name),
            statement.From, statement.To, statement.Opening, statement.Closing, statement.Entries, language);
    }

    /// <summary>The account of a staff member or a person who owes us.</summary>
    public static ReportDocument DebtorStatement(DebtorStatementDto statement, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return Account(
            "debtor-statement", AccountingText.DebtorStatementTitle.Format(language, statement.Debtor.Name),
            statement.From, statement.To, statement.Opening, statement.Closing, statement.Entries, language);
    }

    /// <summary>What we owe the suppliers on <paramref name="day"/> (those with a balance, the credits with them too).</summary>
    public static ReportDocument Payables(IEnumerable<SupplierDto> suppliers, DateOnly day, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(suppliers);
        var rows = suppliers.Where(s => !s.Balance.IsZero).ToList();
        return Balances(
            "payables", AccountingText.PayablesTitle, AccountingText.ColumnSupplier, day,
            rows.Select(s => (s.Name, s.Phone, s.Balance)).ToList(), language);
    }

    /// <summary>What others owe us on <paramref name="day"/>: staff and other people.</summary>
    public static ReportDocument Receivables(IEnumerable<DebtorDto> debtors, DateOnly day, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(debtors);
        var rows = debtors.Where(d => !d.Balance.IsZero).ToList();
        return Balances(
            "receivables", AccountingText.ReceivablesTitle, AccountingText.ColumnName, day,
            rows.Select(d => (d.Name, d.Phone, d.Balance)).ToList(), language);
    }

    public static ReportDocument Purchases(PurchasesReportDto report, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        ReportTable Table(LocalText title, LocalText column, IReadOnlyList<PurchaseTotalDto> rows) => new(
            title.For(language),
            [Text(column, language), MoneyColumn(ReportsText.ColumnTotal, language)],
            rows.Select(r => Row(
                ReportTables.TextCell(r.Id is null ? AccountingText.NoSection.For(language) : Name(r.NameEn, r.NameAr, language)),
                ReportTables.MoneyCell(r.Total, report.Currency, language))).ToList());
        var byItem = new ReportTable(
            ReportsText.ByItem.For(language),
            [
                Text(ReportsText.ColumnItem, language),
                Text(AccountingText.ColumnUnit, language),
                new(ReportsText.ColumnQuantity.For(language), ReportColumnKind.Number),
                MoneyColumn(ReportsText.ColumnTotal, language),
            ],
            report.ByItem.Select(i => Row(
                ReportTables.TextCell(Name(i.NameEn, i.NameAr, language)),
                ReportTables.TextCell(AccountingText.Unit(i.Unit).For(language)),
                QuantityCell(i.Quantity),
                ReportTables.MoneyCell(i.Total, report.Currency, language))).ToList());
        return new ReportDocument(
            "purchases",
            AccountingText.PurchasesTitle.For(language),
            ReportTables.RangeText(report.From, report.To, language),
            report.From,
            report.To,
            [
                new ReportTotal(AccountingText.Bills.For(language), NumberText.Format((long)report.BillCount), Digits(report.BillCount), false),
                Total(ReportsText.TotalRevenue, report.Total, report.Currency, language),
            ],
            [
                Table(AccountingText.BySupplier, AccountingText.ColumnSupplier, report.BySupplier),
                Table(AccountingText.BySection, AccountingText.ColumnSection, report.BySection),
                byItem,
            ]);
    }

    /// <summary>The stock of every item in each warehouse, with its value where a cost is known.</summary>
    public static ReportDocument WarehouseStock(WarehouseStockReportDto report, DateOnly day, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        var table = new ReportTable(
            AccountingText.StockTable.For(language),
            [
                Text(ReportsText.ColumnItem, language),
                Text(AccountingText.ColumnUnit, language),
                .. report.Warehouses.Select(w => new ReportColumn(Name(w.NameEn, w.NameAr, language), ReportColumnKind.Number)),
                new(ReportsText.ColumnTotal.For(language), ReportColumnKind.Number),
                MoneyColumn(AccountingText.ColumnUnitCost, language),
                MoneyColumn(AccountingText.ColumnValue, language),
            ],
            report.Rows.Select(r => (IReadOnlyList<ReportCell>)
            [
                ReportTables.TextCell(Name(r.NameEn, r.NameAr, language)),
                ReportTables.TextCell(AccountingText.Unit(r.Unit).For(language)),
                .. report.Warehouses.Select(w => QuantityCell(r.QuantityIn(w.Id))),
                QuantityCell(r.Total),
                MoneyOrEmpty(r.UnitCost, report.Currency, language),
                MoneyOrEmpty(r.Value, report.Currency, language),
            ]).ToList());
        return new ReportDocument(
            "stock",
            AccountingText.StockTitle.For(language),
            ReportTables.RangeText(day, day, language),
            day,
            day,
            [Total(AccountingText.StockValue, report.TotalValue, report.Currency, language)],
            [table]);
    }

    /// <summary>
    /// The goods movement of a warehouse (A2): every column of the report as quantities, then the same as values.
    /// <paramref name="filter"/>: raw materials or items for sale, empty: all.
    /// </summary>
    public static ReportDocument GoodsMovement(GoodsMovementReportDto report, IReadOnlyList<WarehouseDto> warehouses, string filter, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        (LocalText Header, Func<GoodsAmountsDto, decimal> Of)[] parts =
        [
            (WarehousesText.Opening, a => a.Opening), (WarehousesText.Bought, a => a.Bought), (WarehousesText.Received, a => a.Received),
            (WarehousesText.BroughtBack, a => a.BroughtBack), (WarehousesText.Sold, a => a.Sold), (WarehousesText.Issued, a => a.Issued),
            (WarehousesText.Waste, a => a.Wasted), (WarehousesText.ToSupplier, a => a.ReturnedToSupplier), (WarehousesText.Sent, a => a.Sent),
            (WarehousesText.Counted, a => a.Counted), (WarehousesText.Closing, a => a.Closing), (WarehousesText.Consumed, a => a.Consumed),
        ];
        var rows = report.Rows.OrderBy(r => r.IsForSale).ThenBy(r => Name(r.NameEn, r.NameAr, language), StringComparer.CurrentCulture).ToList();
        var quantities = new ReportTable(
            WarehousesText.ByQuantity.For(language),
            [
                Text(ReportsText.ColumnItem, language), Text(AccountingText.ColumnUnit, language),
                .. parts.Select(p => new ReportColumn(p.Header.For(language), ReportColumnKind.Number)),
                Text(WarehousesText.ReceivedFrom, language),
            ],
            rows.Select(r => (IReadOnlyList<ReportCell>)
            [
                ReportTables.TextCell(Name(r.NameEn, r.NameAr, language)), ReportTables.TextCell(AccountingText.Unit(r.Unit).For(language)),
                .. parts.Select(p => QuantityCell(p.Of(r.Quantity))),
                ReportTables.TextCell(GoodsMovementRows.From(r, warehouses, language) ?? ""),
            ]).ToList(),
            Wide: 0);
        var values = new ReportTable(
            WarehousesText.ByValue.For(language),
            [Text(ReportsText.ColumnItem, language), .. parts.Select(p => MoneyColumn(p.Header, language))],
            rows.Select(r => (IReadOnlyList<ReportCell>)
            [
                ReportTables.TextCell(Name(r.NameEn, r.NameAr, language)),
                .. parts.Select(p => MoneyOrEmpty(r.Value is { } value ? p.Of(value) : null, report.Currency, language)),
            ])
                .Append([ReportTables.TextCell(ReportsText.ColumnTotal.For(language)), .. parts.Select(p => ReportTables.MoneyCell(rows.Sum(r => r.Value is { } value ? p.Of(value) : 0), report.Currency, language))])
                .ToList(),
            Wide: 0);
        var range = ReportTables.RangeText(report.From, report.To, language);
        return new ReportDocument(
            "goods-movement",
            WarehousesText.MovementTitle.Format(language, Name(report.Warehouse.NameEn, report.Warehouse.NameAr, language)),
            string.IsNullOrWhiteSpace(filter) ? range : AccountingUiText.Joined.Format(language, range, filter),
            report.From,
            report.To,
            [
                Total(WarehousesText.Consumed, report.ConsumedValue, report.Currency, language),
                Total(WarehousesText.Closing, report.TotalValue.Closing, report.Currency, language),
            ],
            [quantities, values]);
    }

    /// <summary>
    /// Income and costs of each section and General, and the whole gym in the last row. Goods bought for no section are
    /// General's purchases and also a total of their own.
    /// </summary>
    public static ReportDocument SectionProfit(SectionProfitReportDto report, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(report);
        ReportCell Amount(decimal value) => ReportTables.MoneyCell(value, report.Currency, language);
        IReadOnlyList<ReportCell> Line(string name, decimal subscriptions, decimal training, decimal sales, decimal purchases, decimal goodsMoved, decimal salaries, decimal expenses, decimal differences, decimal profit) =>
            [
                ReportTables.TextCell(name),
                .. ShopParts.ShowsGym ? new[] { Amount(subscriptions), Amount(training) } : [],
                Amount(sales), Amount(purchases), Amount(goodsMoved), Amount(salaries), Amount(expenses), Amount(differences), Amount(profit),
            ];

        var rows = report.Sections
            .Where(ShopParts.ShowsProfitOf)
            .Select(s => Line(Name(s.NameEn, s.NameAr, language), s.Subscriptions, s.PrivateTraining, s.Sales, s.Purchases, s.GoodsMoved, s.Salaries, s.Expenses, s.CashDifferences, s.Profit))
            .ToList();
        rows.Add(Line(
            AccountingText.WholeGym.For(language),
            report.Sections.Sum(s => s.Subscriptions),
            report.Sections.Sum(s => s.PrivateTraining),
            report.Sections.Sum(s => s.Sales),
            report.Purchases,
            report.Sections.Sum(s => s.GoodsMoved),
            report.Salaries,
            report.Expenses,
            report.CashDifferences,
            report.Profit));
        var totals = new List<ReportTotal>
        {
            Total(ProfitText.Revenue, report.Revenue, report.Currency, language),
            Total(ProfitText.Purchases, report.Purchases, report.Currency, language),
            Total(AccountingText.UnassignedPurchases, report.UnassignedPurchases, report.Currency, language),
            Total(AccountingText.Salaries, report.Salaries, report.Currency, language),
            Total(ProfitText.Expenses, report.Expenses, report.Currency, language),
            Total(ProfitText.CashDifferences, report.CashDifferences, report.Currency, language),
            Total(SectionProfitText.Net, report.Profit, report.Currency, language),
            Total(AccountingText.StockValueNote, report.StockValue, report.Currency, language),
        };
        if (report.Withdrawals != 0)
        {
            totals.Add(Total(AccountingText.WithdrawalsNote, report.Withdrawals, report.Currency, language));
        }

        if (report.RawMaterialsExpenses != 0)
        {
            totals.Add(Total(AccountingText.RawMaterialsNote, report.RawMaterialsExpenses, report.Currency, language));
        }

        return new ReportDocument(
            "section-income-costs",
            AccountingText.SectionProfitTitle.For(language),
            ReportTables.RangeText(report.From, report.To, language),
            report.From,
            report.To,
            totals,
            [
                new ReportTable(
                    AccountingText.BySection.For(language),
                    [
                        Text(AccountingText.ColumnSection, language),
                        .. ShopParts.ShowsGym ? new[] { MoneyColumn(ProfitText.Subscriptions, language), MoneyColumn(ProfitText.PrivateTraining, language) } : [],
                        MoneyColumn(ReportsText.ColumnSales, language),
                        MoneyColumn(ProfitText.Purchases, language),
                        MoneyColumn(SectionProfitText.GoodsMoved, language),
                        MoneyColumn(AccountingText.Salaries, language),
                        MoneyColumn(ProfitText.Expenses, language),
                        MoneyColumn(ProfitText.CashDifferences, language),
                        MoneyColumn(SectionProfitText.Net, language),
                    ],
                    rows),
            ]);
    }

    /// <summary>A quantity: "1,250.5" on screen, "1250.5" in the CSV file.</summary>
    public static ReportCell QuantityCell(decimal quantity) =>
        new(NumberText.Format(quantity), quantity.ToString("0.###", CultureInfo.InvariantCulture));

    private static ReportDocument Account(
        string fileKey, string title, DateOnly from, DateOnly to, CurrencyAmounts opening, CurrencyAmounts closing, IReadOnlyList<AccountEntryDto> entries, AppLanguage language) =>
        new(
            fileKey,
            title,
            ReportTables.RangeText(from, to, language),
            from,
            to,
            [.. Totals(AccountingText.Opening, opening, language), .. Totals(AccountingText.Closing, closing, language)],
            [
                new ReportTable(
                    AccountingText.Movements.For(language),
                    [
                        Text(ReportsText.ColumnDate, language),
                        Text(AccountingText.ColumnType, language),
                        Text(AccountingText.ColumnNumber, language),
                        Text(AccountingText.ColumnNote, language),
                        Text(ReportsText.ColumnCurrency, language),
                        MoneyColumn(FinanceText.ColumnAmount, language),
                        MoneyColumn(AccountingText.ColumnBalance, language),
                    ],
                    entries.Select(e => Row(
                        ReportTables.DateCell(e.Date, language),
                        ReportTables.TextCell(AccountingText.Entry(e.Kind).For(language)),
                        NumberOrEmpty(e.Number),
                        ReportTables.TextCell(e.Note ?? (language == AppLanguage.Arabic ? e.ItemsAr : e.ItemsEn) ?? ""),
                        ReportTables.TextCell((e.Currency == Currency.Syp ? CommonText.CurrencySyp : CommonText.CurrencyUsd).For(language)),
                        ReportTables.MoneyCell(e.Amount, e.Currency, language),
                        ReportTables.MoneyCell(e.Balance, e.Currency, language))).ToList()),
            ]);

    private static ReportDocument Balances(
        string fileKey, LocalText title, LocalText nameColumn, DateOnly day, List<(string Name, string? Phone, CurrencyAmounts Balance)> rows, AppLanguage language) =>
        new(
            fileKey,
            title.For(language),
            ReportTables.RangeText(day, day, language),
            day,
            day,
            [.. Totals(ReportsText.TotalRevenue, AccountingFormat.OwedTotal(rows.Select(r => r.Balance)), language)],
            [
                new ReportTable(
                    AccountingText.BalancesTable.For(language),
                    [
                        Text(nameColumn, language),
                        Text(AccountingText.ColumnPhone, language),
                        MoneyColumn(CommonText.CurrencyUsd, language),
                        MoneyColumn(CommonText.CurrencySyp, language),
                    ],
                    rows.Select(r => Row(
                        ReportTables.TextCell(r.Name),
                        ReportTables.TextCell(r.Phone ?? ""),
                        ReportTables.MoneyCell(r.Balance.Usd, language),
                        ReportTables.SypCell(r.Balance.Syp, language))).ToList()),
            ]);

    private static string Name(string en, string ar, AppLanguage language) => language == AppLanguage.Arabic ? ar : en;

    private static ReportColumn Text(LocalText header, AppLanguage language) => new(header.For(language), ReportColumnKind.Text);

    private static ReportColumn MoneyColumn(LocalText header, AppLanguage language) => new(header.For(language), ReportColumnKind.Money);

    private static IReadOnlyList<ReportCell> Row(params ReportCell[] cells) => cells;

    private static string Digits(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static ReportCell NumberOrEmpty(long? number) => ReportTables.TextCell(number is > 0 ? Digits(number.Value) : "");

    private static ReportCell MoneyOrEmpty(decimal? amount, Currency currency, AppLanguage language) =>
        amount is { } value ? ReportTables.MoneyCell(value, currency, language) : ReportTables.TextCell("");

    private static ReportCell Part(CashMovementDto movement, Currency currency, bool into, AppLanguage language) =>
        movement.Currency == currency && (movement.Amount > 0) == into
            ? ReportTables.MoneyCell(Math.Abs(movement.Amount), currency, language)
            : ReportTables.TextCell("");

    private static ReportTotal Total(LocalText label, decimal amount, Currency currency, AppLanguage language)
    {
        var cell = ReportTables.MoneyCell(amount, currency, language);
        return new ReportTotal(label.For(language), cell.Display, cell.Raw, true);
    }

    /// <summary>One amount per currency: "Opening (USD)", "Opening (SYP)".</summary>
    private static ReportTotal[] Totals(LocalText label, CurrencyAmounts amounts, AppLanguage language)
    {
        ReportTotal One(LocalText currency, ReportCell cell) =>
            new(AccountingText.PerCurrency.Format(language, label.For(language), currency.For(language)), cell.Display, cell.Raw, true);

        return [One(AccountingText.Usd, ReportTables.MoneyCell(amounts.Usd, language)), One(AccountingText.Syp, ReportTables.SypCell(amounts.Syp, language))];
    }
}
