using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Admin;

/// <summary>
/// Accounting (A1): the pages of the sidebar group المحاسبة / Accounting, what opens each of them, and their smoke screenshot
/// states. Spread into <see cref="AdminPages"/>, <see cref="AdminNav"/> and <see cref="AdminAccess"/>.
/// </summary>
internal static class AdminAccounting
{
    public const string CashBoxesId = "cash-boxes";
    public const string CollectionsId = "cash-collections";
    public const string VouchersId = "vouchers";
    public const string SuppliersId = "suppliers";
    public const string PurchasesId = "purchases";
    public const string WarehousesId = "warehouses";
    public const string DebtsId = "debts";
    public const string RefundsId = "refunds";
    public const string SectionProfitId = "section-profit";
    public const string MonthCloseId = "month-close";
    public const string SetupId = "accounting-setup";

    public static IReadOnlyList<ShellPage> Pages { get; } =
    [
        new(CashBoxesId, AccountingIcons.Safe, AccountingUiText.CashBoxes, context => new CashBoxesPage(context)),
        new(CollectionsId, FinanceIcons.Wallet, CollectionsText.Page, context => new CashCollectionsPage(context)),
        new(VouchersId, AccountingIcons.Exchange, AccountingUiText.Vouchers, context => new VouchersPage(context)),
        new(SuppliersId, AccountingIcons.Truck, AccountingUiText.Suppliers, context => new SuppliersPage(context)),
        new(PurchasesId, UiIcons.Receipt, AccountingUiText.Purchases, context => new PurchasesPage(context)),
        new(WarehousesId, AccountingIcons.Warehouse, AccountingUiText.Warehouses, context => new WarehousesPage(context)),
        new(DebtsId, UiIcons.Users, AccountingUiText.Debts, context => new DebtsPage(context)) { Title = AccountingUiText.DebtsTitle },
        new(RefundsId, UiIcons.Renew, RefundsText.Page, context => new RefundsPage(context)),
        new(SectionProfitId, AccountingIcons.Pie, AccountingUiText.SectionProfit, context => new SectionProfitPage(context)),
        new(MonthCloseId, UiIcons.Lock, AccountingUiText.MonthClose, context => new MonthClosePage(context)),
        new(SetupId, UiIcons.Settings, AccountingUiText.Setup, context => new AccountingSetupPage(context)),
    ];

    /// <summary>The page ids in the sidebar's order: the daily ones first.</summary>
    public static IReadOnlyList<string> Order { get; } =
        [CashBoxesId, CollectionsId, VouchersId, SuppliersId, PurchasesId, DebtsId, RefundsId, WarehousesId, SectionProfitId, MonthCloseId, SetupId];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Permissions { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        [CashBoxesId] = [PermissionNames.AccountingBoxes],
        [CollectionsId] = [PermissionNames.AccountingTransfers],
        [VouchersId] = [PermissionNames.AccountingVouchers],
        [SuppliersId] = [PermissionNames.AccountingSuppliers],
        [PurchasesId] = [PermissionNames.AccountingPurchases],
        [WarehousesId] = [PermissionNames.AccountingWarehouses],
        [DebtsId] = [PermissionNames.AccountingDebts],
        [RefundsId] = [PermissionNames.AccountingRefunds],
        [SectionProfitId] = [PermissionNames.AccountingSections],
        [MonthCloseId] = [PermissionNames.AccountingMonthClose],
        [SetupId] = [PermissionNames.AccountingSetup],
    };

    /// <summary>The accounting dialogs and states, prices in dollars (nothing is saved: the sample keeps its figures).</summary>
    public static IReadOnlyList<SmokeState> SmokeStates { get; } =
    [
        new("cash-boxes-transfer", CashBoxesId, view => Open(((CashBoxesPage)view).TransferForSmoke)),
        new("cash-boxes-transfer-slip", CashBoxesId, view => Open(((CashBoxesPage)view).TransferSlipForSmoke)),
        new("cash-boxes-opening", CashBoxesId, view => Open(((CashBoxesPage)view).OpeningForSmoke)),
        new("cash-boxes-handovers", CashBoxesId, view => Open(((CashBoxesPage)view).HandoversForSmoke)),
        new("cash-boxes-all", CashBoxesId, view => ((CashBoxesPage)view).AllForSmokeAsync()),
        new("cash-boxes-all-filtered", CashBoxesId, view => ((CashBoxesPage)view).AllForSmokeAsync(CashMovementType.Sale)),
        new("cash-boxes-all-kinds", CashBoxesId, view => ((CashBoxesPage)view).AllForSmokeAsync(kinds: true)),
        new("cash-boxes-sale", CashBoxesId, view => ((CashBoxesPage)view).SaleForSmokeAsync()),
        new("cash-collections-new", CollectionsId, view => Open(((CashCollectionsPage)view).NewForSmoke)),
        new("cash-collections-receipt", CollectionsId, view => ((CashCollectionsPage)view).OpenForSmokeAsync()),
        new("vouchers-last-month", VouchersId, view => ((VouchersPage)view).ShowLastMonthForSmokeAsync()),
        new("vouchers-payment", VouchersId, view => ((VouchersPage)view).ShowThisMonthForSmokeAsync(((VouchersPage)view).NewPaymentForSmoke)),
        new("vouchers-expense", VouchersId, view => Open(() => ((VouchersPage)view).NewForSmoke(VoucherPurpose.Expense, 150_000m))),
        new("vouchers-withdrawal", VouchersId, view => Open(() => ((VouchersPage)view).NewForSmoke(VoucherPurpose.ManagementWithdrawal, 500_000m))),
        new("vouchers-deposit", VouchersId, view => Open(() => ((VouchersPage)view).NewForSmoke(VoucherPurpose.ManagementDeposit, 1_000_000m))),
        new("vouchers-open", VouchersId, view => Open(() => ((VouchersPage)view).OpenForSmoke(cancelled: false))),
        new("vouchers-cancelled", VouchersId, view => Open(() => ((VouchersPage)view).OpenForSmoke(cancelled: true))),
        new("suppliers-pay", SuppliersId, view => Open(((SuppliersPage)view).PayForSmoke)),
        new("suppliers-edit", SuppliersId, view => Open(((SuppliersPage)view).EditForSmoke)),
        new("suppliers-payables", SuppliersId, view => Open(((SuppliersPage)view).PayablesForSmoke)),
        new("purchases-new", PurchasesId, view => Open(((PurchasesPage)view).NewForSmoke)),
        new("purchases-open", PurchasesId, view => Open(((PurchasesPage)view).OpenForSmoke)),
        new("purchases-return", PurchasesId, view => Open(((PurchasesPage)view).ReturnForSmoke)),
        new("purchases-unpaid", PurchasesId, view => ((PurchasesPage)view).ShowUnpaidForSmokeAsync()),
        new("warehouses-movements", WarehousesId, view => ((WarehousesPage)view).DocumentsForSmokeAsync()),
        new("warehouses-goods", WarehousesId, view => ((WarehousesPage)view).MovementForSmokeAsync(values: false)),
        new("warehouses-goods-value", WarehousesId, view => ((WarehousesPage)view).MovementForSmokeAsync(values: true)),
        new("warehouses-transfer", WarehousesId, view => Open(((WarehousesPage)view).TransferForSmoke)),
        new("warehouses-waste", WarehousesId, view => Open(((WarehousesPage)view).WasteForSmoke)),
        new("warehouses-open", WarehousesId, view => ((WarehousesPage)view).OpenForSmokeAsync()),
        new("debts-receive", DebtsId, view => Open(((DebtsPage)view).ReceiveForSmoke)),
        new("debts-advance", DebtsId, view => Open(((DebtsPage)view).AdvanceForSmoke)),
        new("debts-person", DebtsId, view => Open(((DebtsPage)view).AddPersonForSmoke)),
        new("refunds-sale", RefundsId, view => Open(((RefundsPage)view).RefundForSmoke)),
        new("refunds-list", RefundsId, view => ((RefundsPage)view).ShowRefundsForSmokeAsync()),
        new("section-profit-last-month", SectionProfitId, view => ((SectionProfitPage)view).ShowLastMonthForSmokeAsync()),
        new("month-close-confirm", MonthCloseId, view => Open(((MonthClosePage)view).CloseForSmoke)),
        new("accounting-setup-box", SetupId, view => ((AccountingSetupPage)view).EditForSmokeAsync(SetupTab.Boxes)),
        new("accounting-setup-sections", SetupId, view => ((AccountingSetupPage)view).ShowTabForSmokeAsync(SetupTab.Sections)),
        new("accounting-setup-warehouse", SetupId, view => ((AccountingSetupPage)view).EditForSmokeAsync(SetupTab.Warehouses)),
        new("accounting-setup-methods", SetupId, view => ((AccountingSetupPage)view).ShowTabForSmokeAsync(SetupTab.Methods)),
    ];

    /// <summary>The accounting pages with prices in Syrian pounds (after the switch to pounds).</summary>
    public static IReadOnlyList<SmokeState> SypStates { get; } =
    [
        new("cash-boxes-syp", CashBoxesId, _ => Task.CompletedTask),
        new("cash-collections-syp", CollectionsId, _ => Task.CompletedTask),
        new("purchases-syp", PurchasesId, _ => Task.CompletedTask),
        new("section-profit-syp", SectionProfitId, _ => Task.CompletedTask),
    ];

    private static Task Open(Action open)
    {
        open();
        return Task.CompletedTask;
    }
}
