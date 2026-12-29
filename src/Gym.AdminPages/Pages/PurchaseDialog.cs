using System.Windows;
using System.Windows.Controls;
using Gym.Admin.Controls;
using Gym.Admin.Logic;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin.Pages;

/// <summary>The forms of purchase bills (A1): a new bill (paid now, later or in parts), goods returned, and an opened bill.</summary>
internal static class PurchaseDialog
{
    /// <summary>A new bill. <paramref name="fill"/> (smoke screenshots) types some lines. True when it was saved.</summary>
    public static async Task<bool> NewBillAsync(PageView page, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        var language = context.Language;
        if (await LoadAsync(page).ConfigureAwait(true) is not { } lists)
        {
            return false;
        }

        var boxes = AccountingUi.PayBoxes(await AccountingUi.TryAsync(page, () => context.Api.GetCashBoxesAsync()).ConfigureAwait(true) ?? []);
        var supplier = Forms.Pick(VouchersText.Supplier, lists.Suppliers.Select(s => new Choice(s.Id, s.Name)), null);
        var number = Forms.Text(PurchasesText.SupplierBillNo, leftToRight: true, maxLength: 40);
        var warehouse = Forms.Pick(PurchasesText.IntoWarehouse, WarehouseChoices(lists.Warehouses, language), lists.Main);
        var section = Forms.Pick(AccountingUiText.SectionOptional, AccountingUi.SectionChoices(lists.Sections, AccountingText.NoSection, language), null);
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        var (currencySegment, syp, usd) = FinanceUi.Segment("Bill" + Guid.NewGuid().ToString("N"), AccountingUiText.Pounds, AccountingUiText.Dollars, firstChecked: true);
        syp.MinWidth = usd.MinWidth = 84;
        var goods = new GoodsEditor(lists.Products, language, withCost: true);
        var discount = Forms.Text(PurchasesText.Discount, leftToRight: true, placeholder: "0", maxLength: 15);
        var note = Forms.Text(FinanceText.NoteOptional, maxLength: 200);
        var total = TotalText();
        var (paySegment, later, now) = FinanceUi.Segment("Pay" + Guid.NewGuid().ToString("N"), PurchasesText.PayLater, PurchasesText.PayNow, firstChecked: true);
        var paid = MoneyInput.Create(PurchasesText.PaidNow);
        var box = Forms.Pick(AccountingUiText.Box, AccountingUi.BoxChoices(boxes, language), null);
        AccountingUi.ShowBalance(box.Field, box.Box, boxes);
        var payment = Forms.Stack(paid.Row, box.Field);
        payment.Visibility = Visibility.Collapsed;

        Currency BillCurrency() => usd.IsChecked == true ? Currency.Usd : Currency.Syp;
        void Update()
        {
            goods.Currency = BillCurrency();
            total.Text = PurchasesText.TotalIs.Format(language, Money.Format(BillCurrency(), GoodsForms.Total(goods.Lines, discount.Box.Text, BillCurrency()), language));
        }

        void SwitchCurrency()
        {
            goods.Currency = BillCurrency();
            goods.Refresh();
        }

        goods.Changed += (_, _) => Update();
        discount.Box.TextChanged += (_, _) => Update();
        syp.Checked += (_, _) => SwitchCurrency();
        usd.Checked += (_, _) => SwitchCurrency();
        later.Checked += (_, _) => payment.Visibility = Visibility.Collapsed;
        now.Checked += (_, _) =>
        {
            payment.Visibility = Visibility.Visible;
            if (string.IsNullOrWhiteSpace(paid.Box.Text) && paid.Currency == BillCurrency()
                && GoodsForms.Total(goods.Lines, discount.Box.Text, BillCurrency()) is > 0 and var all)
            {
                paid.Box.Text = MoneyInput.Plain(paid.Currency, all) ?? "";
            }
        };
        Update();
        if (fill)
        {
            var raw = lists.Products.Where(p => !p.IsForSale).Take(2).ToList();
            foreach (var (product, i) in raw.Select((p, i) => (p, i)))
            {
                goods.Add(product, i == 0 ? "12.5" : "3", i == 0 ? "140000" : "15000");
            }

            now.IsChecked = true;
            paid.Box.Text = "400000";
        }

        var saved = false;
        var requestId = Guid.NewGuid(); // one per opened form: a retry never records it twice
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = PurchasesText.NewBillTitle,
            Content = Forms.Stack(
                Forms.Columns(supplier.Field, date.Field, warehouse.Field),
                Forms.Columns(FinanceUi.Labelled(PurchasesText.BillCurrency, currencySegment), number.Field, section.Field),
                goods.View,
                Forms.Columns(discount.Field, note.Field),
                total,
                FinanceUi.Labelled(PurchasesText.PaymentLabel, paySegment),
                payment),
            PrimaryText = PurchasesText.SaveBill,
            Tone = DialogTone.Gold,
            Width = 780,
            OnPrimary = async () =>
            {
                var result = GoodsForms.Bill(new PurchaseInput(
                    FinanceUi.SelectedId(supplier.Box), BillCurrency(), FinanceUi.SelectedId(warehouse.Box), goods.Lines, FinanceUi.SelectedDay(date.Box),
                    FinanceUi.SelectedId(section.Box), number.Box.Text, discount.Box.Text, note.Box.Text, now.IsChecked == true, FinanceUi.SelectedId(box.Box),
                    paid.Currency, paid.Box.Text));
                supplier.Field.Error = result.SupplierError?.For(language);
                warehouse.Field.Error = result.WarehouseError?.For(language);
                date.Field.Error = result.DateError?.For(language);
                discount.Field.Error = result.DiscountError?.For(language);
                box.Field.Error = result.BoxError?.For(language);
                paid.Field.Error = result.PaidError?.For(language);
                goods.ShowErrors(result.LineErrors, result.LinesError);
                if (result.Request is not { } request
                    || await AccountingUi.TryAsync(page, () => context.Api.CreatePurchaseBillAsync(request with { RequestId = requestId })).ConfigureAwait(true) is not { } done)
                {
                    return false;
                }

                AccountingUi.Saved(context, PurchasesText.BillSaved.Format(language, done.Item.Summary.Number), done.Warnings);
                return saved = true;
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>Goods sent back: of <paramref name="bill"/> (its items, type what goes back), or without a bill.</summary>
    public static async Task<PurchaseBillDto?> ReturnAsync(PageView page, PurchaseBillDto? bill, bool fill = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        var language = context.Language;
        if (await LoadAsync(page).ConfigureAwait(true) is not { } lists)
        {
            return null;
        }

        var supplier = Forms.Pick(
            VouchersText.Supplier,
            bill is null ? lists.Suppliers.Select(s => new Choice(s.Id, s.Name)) : [new Choice(bill.Summary.SupplierId, bill.Summary.SupplierName)],
            bill?.Summary.SupplierId);
        supplier.Box.IsEnabled = bill is null;
        var warehouse = Forms.Pick(PurchasesText.OutOfWarehouse, WarehouseChoices(lists.Warehouses, language), bill?.Summary.WarehouseId ?? lists.Main);
        var date = Forms.Date(AdminText.Date, FinanceUi.Today);
        var section = Forms.Pick(AccountingUiText.SectionOptional, AccountingUi.SectionChoices(lists.Sections, AccountingText.NoSection, language), null);
        var (currencySegment, syp, usd) = FinanceUi.Segment(
            "Return" + Guid.NewGuid().ToString("N"), AccountingUiText.Pounds, AccountingUiText.Dollars, firstChecked: (bill?.Summary.Currency ?? Currency.Syp) == Currency.Syp);
        syp.MinWidth = usd.MinWidth = 84;
        var note = Forms.Text(FinanceText.NoteOptional, maxLength: 200);
        var total = TotalText();
        var goods = new GoodsEditor(lists.Products, language, withCost: true, canAdd: bill is null);

        Currency Chosen() => bill?.Summary.Currency ?? (usd.IsChecked == true ? Currency.Usd : Currency.Syp);
        void SwitchCurrency()
        {
            goods.Currency = Chosen();
            goods.Refresh();
        }

        goods.Currency = Chosen();
        goods.Changed += (_, _) =>
            total.Text = PurchasesText.TotalIs.Format(language, Money.Format(Chosen(), GoodsForms.ReturnTotal(goods.Lines, bill, Chosen()), language));
        syp.Checked += (_, _) => SwitchCurrency();
        usd.Checked += (_, _) => SwitchCurrency();
        if (bill is not null)
        {
            var bought = bill.Lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => (g.First().Unit, Quantity: g.Sum(l => l.Quantity)));
            goods.Info = id => bought.TryGetValue(id, out var b) ? GoodsText.Bought.Format(language, AccountingFormat.QuantityWithUnit(b.Quantity, b.Unit, language)) : null;
            foreach (var line in bill.Lines.DistinctBy(l => l.ProductId))
            {
                goods.Add(line.ProductId, line.NameEn, line.NameAr, line.Unit, fill ? "2" : null, AccountingFormat.Plain(line.UnitCost));
            }
        }

        goods.Refresh();
        PurchaseBillDto? saved = null;
        var requestId = Guid.NewGuid(); // one per opened form: a retry never records it twice
        await context.Ui.ShowDialogAsync(new DialogRequest
        {
            Title = bill is null ? PurchasesText.NewReturnTitle : FinanceUi.Both(l => PurchasesText.ReturnOf.Format(l, bill.Summary.Number)),
            Message = bill is null ? null : PurchasesText.ReturnMessage,
            Content = bill is null
                ? Forms.Stack(
                    Forms.Columns(supplier.Field, date.Field, warehouse.Field),
                    Forms.Columns(FinanceUi.Labelled(PurchasesText.BillCurrency, currencySegment), section.Field, note.Field),
                    goods.View,
                    total)
                : Forms.Stack(Forms.Columns(supplier.Field, date.Field, warehouse.Field), goods.View, total, note.Field),
            PrimaryText = PurchasesText.SaveReturn,
            Width = 780,
            OnPrimary = async () =>
            {
                var result = GoodsForms.Return(new PurchaseInput(
                    FinanceUi.SelectedId(supplier.Box), Chosen(), FinanceUi.SelectedId(warehouse.Box), goods.Lines, FinanceUi.SelectedDay(date.Box),
                    bill is null ? FinanceUi.SelectedId(section.Box) : bill.Summary.SectionId, Note: note.Box.Text, BillId: bill?.Id));
                supplier.Field.Error = result.SupplierError?.For(language);
                warehouse.Field.Error = result.WarehouseError?.For(language);
                date.Field.Error = result.DateError?.For(language);
                goods.ShowErrors(result.LineErrors, result.LinesError);
                if (result.Request is not { } request
                    || await AccountingUi.TryAsync(page, () => context.Api.CreatePurchaseReturnAsync(request with { RequestId = requestId })).ConfigureAwait(true) is not { } done)
                {
                    return false;
                }

                saved = done.Item;
                AccountingUi.Saved(context, PurchasesText.ReturnSaved.Format(language, saved.Summary.Number), done.Warnings);
                return true;
            },
        }).ConfigureAwait(true);
        return saved;
    }

    /// <summary>Opens a bill or a return: the paper with its payments; pay, return goods, cancel. True when something changed.</summary>
    public static async Task<bool> OpenAsync(PageView page, int id)
    {
        ArgumentNullException.ThrowIfNull(page);
        var context = page.Context;
        if (await AccountingUi.TryAsync(page, () => context.Api.GetPurchaseAsync(id)).ConfigureAwait(true) is not { } bill)
        {
            return false;
        }

        Task<PurchaseBillDto?> Again(PurchaseBillDto b) => AccountingUi.TryAsync(page, () => context.Api.GetPurchaseAsync(b.Id));
        var isReturn = bill.Summary.Kind == PurchaseKind.Return;
        var cancel = isReturn ? PurchasesText.CancelReturn : PurchasesText.CancelBill;
        return await SlipDialog.ShowAsync(
            page, bill, isReturn ? PurchasesText.Returned : PurchasesText.ColumnBill, SlipLayout.Purchase,
            new SlipAction<PurchaseBillDto>(
                PurchasesText.PayBill, UiIcons.Cash,
                b => b.Remaining > 0 && AccountingUi.Allows(page, PermissionNames.AccountingVouchers),
                async b => await VoucherDialog.ShowAsync(page, new VoucherStart(
                    VoucherKind.Payment, VoucherPurpose.SupplierPayment, b.Summary.SupplierId, b.Summary, Amount: b.Remaining, Currency: b.Summary.Currency)).ConfigureAwait(true) is null
                    ? null
                    : await Again(b).ConfigureAwait(true)),
            new SlipAction<PurchaseBillDto>(
                PurchasesText.NewReturn, UiIcons.Renew,
                b => b.Summary is { Kind: PurchaseKind.Bill, Cancelled: null } && AccountingUi.Allows(page, PermissionNames.AccountingPurchases),
                async b => await ReturnAsync(page, b).ConfigureAwait(true) is null ? null : await Again(b).ConfigureAwait(true)),
            new SlipAction<PurchaseBillDto>(
                cancel, UiIcons.Close,
                b => b.Summary.Cancelled is null && AccountingUi.Allows(page, PermissionNames.AccountingCancel),
                async b =>
                {
                    var title = FinanceUi.Both(l => (isReturn ? PurchasesText.CancelReturnTitle : PurchasesText.CancelBillTitle).Format(l, b.Summary.Number));
                    var done = await AccountingUi.CancelAsync(page, title, cancel, request => context.Api.CancelPurchaseAsync(b.Id, request)).ConfigureAwait(true);
                    if (done is { Warnings.Count: > 0 })
                    {
                        AccountingUi.Saved(context, "", done.Warnings);
                    }

                    return done?.Item;
                })).ConfigureAwait(true);
    }

    private sealed record Lists(IReadOnlyList<SupplierDto> Suppliers, IReadOnlyList<WarehouseDto> Warehouses, IReadOnlyList<SectionDto> Sections, IReadOnlyList<ProductDto> Products)
    {
        public int? Main => (Warehouses.FirstOrDefault(w => w.IsMain) ?? Warehouses.FirstOrDefault())?.Id;
    }

    private static Task<Lists?> LoadAsync(PageView page)
    {
        var api = page.Context.Api;
        return AccountingUi.TryAsync(page, async () => new Lists(
            (await api.GetSuppliersAsync().ConfigureAwait(true)).OrderBy(s => s.Name, StringComparer.CurrentCulture).ToList(),
            await api.GetWarehousesAsync().ConfigureAwait(true),
            await api.GetSectionsAsync().ConfigureAwait(true),
            OrderForBuying(await api.GetProductsAsync().ConfigureAwait(true))));
    }

    /// <summary>The raw materials first (what is bought most), then the rest by name.</summary>
    internal static IReadOnlyList<ProductDto> OrderForBuying(IEnumerable<ProductDto> products) =>
        products.Where(p => p.IsActive).OrderBy(p => p.IsForSale).ThenByDescending(p => p.TracksStock).ThenBy(p => p.NameAr, StringComparer.CurrentCulture).ToList();

    internal static IReadOnlyList<Choice> WarehouseChoices(IEnumerable<WarehouseDto> warehouses, AppLanguage language) =>
        warehouses.Where(w => w.IsActive).OrderBy(w => w.SortOrder).ThenBy(w => w.Id).Select(w => new Choice(w.Id, HrFormat.Name(w.NameEn, w.NameAr, language))).ToList();

    private static TextBlock TotalText()
    {
        var text = new TextBlock { FontSize = 18, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.None };
        text.SetResourceReference(FrameworkElement.StyleProperty, "Text.Strong");
        text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Gold");
        return text;
    }
}
