using Gym.Cafeteria.Pages;
using Gym.Cafeteria.Receipts;
using Gym.Contracts;
using Gym.Domain;
using Gym.Infrastructure.Persistence;
using Gym.Station;
using Gym.UI;
using Gym.UI.Shell;

namespace Gym.Cafeteria;

/// <summary>
/// The Cafeteria app for the shared shell: name, default station name and the sidebar pages (in order).
/// To add a page: a PageView in Pages/, its strings in CafeteriaText, one line below. The smoke screenshots pick it up.
/// Hardware: a USB barcode scanner in keyboard mode (no driver) and any Windows printer for the receipts
/// (<see cref="IReceiptPrinter"/>; ESC/POS can come once the printer model is known).
/// </summary>
internal static class CafeteriaApp
{
    private static readonly PreviewReceiptPrinter SamplePrinter = new();
    private static readonly WindowsReceiptPrinter WindowsPrinter = new();

    public static AppDefinition Definition { get; } = new()
    {
        App = GymApp.Cafeteria,
        AppName = CafeteriaText.AppName,
        NavLabel = CafeteriaText.NavLabel,
        DefaultStationName = "Cashier 1",

        // Luxe design: the sale / error sounds and the Sound / Muted button in the header.
        HasSounds = true,
        Pages =
        [
            new("cashier", UiIcons.Cart, CafeteriaText.Cashier, context => new CashierPage(context)) { Title = CafeteriaText.CashierTitle },
            new("stock", UiIcons.Box, CafeteriaText.Stock, context => new StockPage(context)),

            // H2: the stock count (needs the server; selling goes on offline).
            new("stock-count", UiIcons.Barcode, CafeteriaStationText.StockCount, context => new StockCountPage(context)),
            new("shift-close", UiIcons.Clock, CafeteriaText.ShiftClose, context => new ShiftClosePage(context)),
            new("receipts", UiIcons.Receipt, CafeteriaText.Receipts, context => new ReceiptsPage(context)) { Title = CafeteriaText.ReceiptsTitle },

            // Deniz: the cake orders (they need the server), and the Admin pages the login may open (supplier bills, vouchers), as
            // in the Reception app's Management group; without the gym pages (ShopParts).
            Gym.Admin.AdminPages.CakeOrders with { Group = null, Create = context => new ServerPage(context, Gym.Admin.AdminPages.CakeOrders.Create) },
            .. Gym.Admin.StationManagement.Pages.Where(p => ShopParts.ShowsPage(p.Id)),
        ],
        TextAssemblies = [typeof(Gym.Admin.StationManagement).Assembly],

        // H2 stage 2: the sidebar shows the pages the login's permissions allow (and follows a live change).
        CanOpenPage = CafeteriaPermissions.CanOpen,

        // H2: the sample cashier may count stock and refund at the till (the manager ticked both for them), so the
        // screenshots show them.
        SampleSetup = api => api.SetStaffPermissionsAsync(
            4, new SetStaffPermissionsRequest([new PermissionOverrideDto(PermissionNames.CafeteriaStockCount, true), new PermissionOverrideDto(PermissionNames.CafeteriaRefund, true)])),

        // Extra screenshots (sample data): a sale just paid (in dollars, then in pounds), the stock that cannot go below
        // zero, the shift report, a receipt paid in pounds, and last the exchange rate warnings (they stay on).
        SmokeStates =
        [
            // Deniz: the ways an item is sold (boxes, by weight on the keypad, a cake for some people or as ordered), the search.
            new("cashier-search", "cashier", view => ((CashierPage)view).SearchForScreenshotAsync("معمول")),
            new("cashier-ways", "cashier", view => ((CashierPage)view).ShowChoiceForScreenshotAsync("barazek")),
            new("cashier-weight", "cashier", view => ((CashierPage)view).ShowChoiceForScreenshotAsync("samoon", "750")),
            new("cashier-cake", "cashier", view => ((CashierPage)view).ShowChoiceForScreenshotAsync("cake-decorated")),
            new("cashier-paid", "cashier", view => ((CashierPage)view).ChargeForScreenshotAsync()),
            new("cashier-syp", "cashier", view => ((CashierPage)view).PayInSypForScreenshotAsync()),
            new("cashier-paid-syp", "cashier", view => ((CashierPage)view).ChargeInSypForScreenshotAsync()),
            // A1: a sale written on someone's account (choosing who, then sold), counting the box at the close.
            new("cashier-on-account", "cashier", view => ((CashierPage)view).ShowOnAccountSampleAsync()),
            new("cashier-on-account-paid", "cashier", view => ((CashierPage)view).SellOnAccountSampleAsync()),
            // Deniz: a trader with wholesale prices and a part paid now; the A4 invoice.
            new("cashier-trader", "cashier", view => ((CashierPage)view).ShowTraderSampleAsync()),
            new("cashier-invoice", "cashier", view => ((CashierPage)view).ShowInvoiceSampleAsync()),
            // Deniz: a new cake order, its delivery; what the cashier may do of the Admin pages (bills, vouchers).
            new("cake-orders-new", Gym.Admin.Pages.CakeOrdersPage.Id, view => OpenOrder(view, page => page.NewForSmoke())),
            new("cake-orders-deliver", Gym.Admin.Pages.CakeOrdersPage.Id, view => OpenOrder(view, page => page.ActForSmoke(cancel: false))),
            new("management-group", "cashier", view => Gym.Admin.AdminNav.OpenGroupForSmokeAsync(view, Gym.Admin.StationManagement.GroupId)),
            new("shift-close-count", "shift-close", view => ((ShiftClosePage)view).ShowCountSampleAsync()),
            new("stock-adjust", "stock", view => ((StockPage)view).OpenAdjustForScreenshotAsync()),
            new("shift-report", "shift-close", view => ((ShiftClosePage)view).OpenReportForScreenshot()),
            new("receipts-syp", "receipts", view => ((ReceiptsPage)view).ShowSypSaleForScreenshotAsync()),
            // A2: giving money back at the till: the form, its receipt, and the shift with the refund in it.
            new("receipts-refund", "receipts", view => ((ReceiptsPage)view).RefundForScreenshotAsync(done: false)),
            new("receipts-refunded", "receipts", view => ((ReceiptsPage)view).RefundForScreenshotAsync(done: true)),
            new("shift-close-refund", "shift-close", _ => Task.CompletedTask),
            // H2 stage 2: paid by card, the stock count (typing on the keypad, the differences, applying, the past counts, starting
            // one), the shift closed offline and its report.
            new("cashier-card", "cashier", view => ((CashierPage)view).PayByCardForScreenshotAsync()),
            new("stock-count-keypad", "stock-count", view => ((StockCountPage)view).TypeSampleAsync()),
            new("stock-count-differences", "stock-count", view => ((StockCountPage)view).ShowDifferencesSampleAsync()),
            new("stock-count-apply", "stock-count", view => ((StockCountPage)view).ShowApplySampleAsync()),
            new("stock-count-history", "stock-count", view => ((StockCountPage)view).ShowHistorySampleAsync()),
            new("stock-count-start", "stock-count", view => ((StockCountPage)view).ShowStartSampleAsync()),
            new("shift-closed-offline", "shift-close", view => ((ShiftClosePage)view).ShowClosedOfflineSampleAsync(report: false)),
            new("shift-report-offline", "shift-close", view => ((ShiftClosePage)view).ShowClosedOfflineSampleAsync(report: true)),
            new("cashier-rate-stale", "cashier", view => ((CashierPage)view).ShowRateStateForScreenshotAsync(ExchangeRateState.Stale)),
            new("cashier-no-rate", "cashier", view => ((CashierPage)view).ShowRateStateForScreenshotAsync(ExchangeRateState.None)),

            // Last: the admin switched the prices to Syrian pounds. Pounds only; past sales keep their dollars.
            new("cashier-syp-mode", "cashier", view => ((CashierPage)view).ShowSypModeForScreenshotAsync()),
            new("cashier-paid-syp-mode", "cashier", view => ((CashierPage)view).ChargeForScreenshotAsync()),
            new("stock-syp-mode", "stock", _ => Task.CompletedTask),
            new("shift-close-syp-mode", "shift-close", _ => Task.CompletedTask),
            new("receipts-syp-mode", "receipts", _ => Task.CompletedTask),

            // A1, last: the shift is closed and the next one opens with the count of the box.
            // A2: with the difference while typing, without the server, and a shift that was opened short.
            new("shift-open", "shift-close", view => ((ShiftClosePage)view).ShowOpenSampleAsync()),
            new("shift-open-offline", "shift-close", view => ((ShiftClosePage)view).ShowOpenSampleAsync(offline: true)),
            new("shift-opened-short", "shift-close", view => ((ShiftClosePage)view).ShowOpenedShortSampleAsync()),
        ],
        SelfTestChecks = CafeteriaSelfTest.Checks,

        // Local-first (owner, 2026-12-01): this PC works on its own encrypted copy, also when the server cannot be reached.
        OpenLocalFirst = settings => StationApp.Open(settings.ServerUri, ModelScope.Cafeteria),
    };

    /// <summary>Opens a form of the cake orders page and lets the screenshot go on over it.</summary>
    private static Task OpenOrder(System.Windows.FrameworkElement view, Func<Gym.Admin.Pages.CakeOrdersPage, Task> open)
    {
        _ = open((Gym.Admin.Pages.CakeOrdersPage)((ServerPage)view).Page);
        return Task.CompletedTask;
    }

    /// <summary>The receipt printer: nothing is printed in the smoke screenshots (no hardware in CI).</summary>
    public static IReceiptPrinter PrinterFor(PageContext context) => context.IsSample ? SamplePrinter : WindowsPrinter;
}
