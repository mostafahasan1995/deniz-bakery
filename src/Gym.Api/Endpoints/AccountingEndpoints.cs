using System.Security.Claims;
using Gym.Api.Auth;
using Gym.Api.Live;

namespace Gym.Api.Endpoints;

/// <summary>Accounting (A1): sections, cash boxes, vouchers, suppliers, purchases, warehouses, refunds, month close.</summary>
internal static class AccountingEndpoints
{
    private static readonly string[] Everyone = [PermissionNames.AppReception, PermissionNames.AppCafeteria, PermissionNames.AppAdmin];

    /// <summary>Who chooses a cash box on a form, so reads their names and balances.</summary>
    private static readonly string[] BoxReaders =
    [
        PermissionNames.AccountingBoxes, PermissionNames.AccountingTransfers, PermissionNames.AccountingVouchers, PermissionNames.AccountingPurchases,
        PermissionNames.AccountingRefunds, PermissionNames.AccountingSetup, PermissionNames.FinanceExpenses, PermissionNames.FinancePayroll,
    ];

    /// <summary>Who chooses a warehouse on a form.</summary>
    private static readonly string[] WarehouseReaders =
        [PermissionNames.AccountingWarehouses, PermissionNames.AccountingPurchases, PermissionNames.AccountingSetup, PermissionNames.CafeteriaStock, PermissionNames.CafeteriaItems,
            PermissionNames.AppCafeteria];

    public static void MapAccountingEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/accounting").WithTags("Accounting").RequireAuthorization(Policies.AnyStaff);
        MapPlaces(group);
        MapMoney(group);
        MapPurchases(group);
        MapPeople(group);
        MapGoods(group);
        MapReports(group);
    }

    private static void MapPlaces(RouteGroupBuilder group)
    {
        group.MapGet("/sections", (bool? includeInactive, CashBoxService service, CancellationToken ct) => service.SectionsAsync(includeInactive ?? false, ct))
            .RequirePermission(Everyone);
        group.MapPost("/sections", async (SaveSectionRequest request, CashBoxService service, CancellationToken ct) =>
        {
            var section = await service.CreateSectionAsync(request, ct);
            return Results.Created($"/api/accounting/sections/{section.Id}", section);
        }).RequirePermission(PermissionNames.AccountingSetup);
        group.MapPut("/sections/{id:int}", (int id, SaveSectionRequest request, CashBoxService service, CancellationToken ct) => service.UpdateSectionAsync(id, request, ct))
            .RequirePermission(PermissionNames.AccountingSetup);

        // Without a section: the reception's for a login that does not sell, else the cafeteria's.
        group.MapGet("/workplace", async (int? sectionId, HttpContext http, CashBoxService service, CancellationToken ct) =>
            await service.WorkplaceAsync(
                sectionId, await http.AllowsAsync(PermissionNames.CafeteriaSell) ? AccountingIds.CafeteriaSection : AccountingIds.ReceptionSection,
                http.User.StaffId(), ct))
            .RequirePermission(Everyone);

        group.MapGet("/colleagues", (CashBoxService service, CancellationToken ct) => service.ColleaguesAsync(ct)).RequirePermission(Everyone);

        group.MapGet("/cash-boxes", (bool? includeInactive, ClaimsPrincipal user, CashBoxService service, CancellationToken ct) =>
            service.BoxesAsync(includeInactive ?? false, user.StaffId(), ct))
            .RequirePermission(BoxReaders);
        group.MapPost("/cash-boxes", async (SaveCashBoxRequest request, CashBoxService service, CancellationToken ct) =>
        {
            var box = await service.CreateBoxAsync(request, ct);
            return Results.Created($"/api/accounting/cash-boxes/{box.Id}", box);
        }).RequirePermission(PermissionNames.AccountingSetup);
        group.MapPut("/cash-boxes/{id:int}", (int id, SaveCashBoxRequest request, CashBoxService service, CancellationToken ct) => service.UpdateBoxAsync(id, request, ct))
            .RequirePermission(PermissionNames.AccountingSetup);
        group.MapPut("/cash-boxes/{id:int}/opening-balance", (int id, SetOpeningBalanceRequest request, ClaimsPrincipal user, CashBoxService service, CancellationToken ct) =>
            service.SetOpeningBalanceAsync(id, request, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingSetup);
        group.MapGet("/cash-boxes/{id:int}/statement", (int id, DateOnly from, DateOnly to, CashBoxService service, CancellationToken ct) =>
            service.StatementAsync(id, from, to, ct)).RequirePermission(PermissionNames.AccountingBoxes);
        group.MapGet("/cash-log", (DateOnly from, DateOnly to, int? cashBoxId, CashMovementType? type, int? staffId, string? text, CashLogService service, CancellationToken ct) =>
            service.LogAsync(from, to, cashBoxId, type, staffId, text, ct)).RequirePermission(PermissionNames.AccountingBoxes);
        group.MapGet("/handovers", (DateOnly from, DateOnly to, int? cashBoxId, CashBoxService service, ShiftService shifts, CancellationToken ct) =>
            service.HandoversAsync(from, to, cashBoxId, shifts, ct)).RequirePermission(PermissionNames.AccountingBoxes);

        group.MapGet("/warehouses", (bool? includeInactive, WarehouseService service, CancellationToken ct) => service.ListAsync(includeInactive ?? false, ct))
            .RequirePermission(WarehouseReaders);
        group.MapPost("/warehouses", async (SaveWarehouseRequest request, WarehouseService service, CancellationToken ct) =>
        {
            var warehouse = await service.CreateAsync(request, ct);
            return Results.Created($"/api/accounting/warehouses/{warehouse.Id}", warehouse);
        }).RequirePermission(PermissionNames.AccountingSetup);
        group.MapPut("/warehouses/{id:int}", (int id, SaveWarehouseRequest request, WarehouseService service, CancellationToken ct) => service.UpdateAsync(id, request, ct))
            .RequirePermission(PermissionNames.AccountingSetup);

        group.MapPut("/staff/{id:int}/section", (int id, SetStaffSectionRequest request, StaffService service, CancellationToken ct) => service.SetSectionAsync(id, request, ct))
            .RequirePermission(PermissionNames.AccountingSetup, PermissionNames.Staff);
    }

    private static void MapMoney(RouteGroupBuilder group)
    {
        group.MapGet("/cash-transfers", (DateOnly from, DateOnly to, int? cashBoxId, CashBoxService service, CancellationToken ct) =>
            service.TransfersAsync(from, to, cashBoxId, ct)).RequirePermission(PermissionNames.AccountingTransfers, PermissionNames.AccountingBoxes);
        group.MapPost("/cash-transfers", async (CreateCashTransferRequest request, ClaimsPrincipal user, CashBoxService service, CancellationToken ct) =>
        {
            var result = await service.TransferAsync(request, user.StaffId(), ct);
            return Results.Created($"/api/accounting/cash-transfers/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingTransfers);
        group.MapPost("/cash-transfers/{id:int}/cancel", (int id, CancelRequest request, ClaimsPrincipal user, CashBoxService service, CancellationToken ct) =>
            service.CancelTransferAsync(id, request, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingCancel);

        // A2: the boxes counted and emptied into one box, as one record.
        group.MapGet("/cash-collections", (DateOnly from, DateOnly to, int? cashBoxId, CashCollectionService service, CancellationToken ct) =>
            service.ListAsync(from, to, cashBoxId, ct)).RequirePermission(PermissionNames.AccountingTransfers, PermissionNames.AccountingBoxes);
        group.MapGet("/cash-collections/{id:int}", (int id, CashCollectionService service, CancellationToken ct) => service.GetAsync(id, ct))
            .RequirePermission(PermissionNames.AccountingTransfers, PermissionNames.AccountingBoxes);
        group.MapPost("/cash-collections", async (CreateCashCollectionRequest request, ClaimsPrincipal user, CashCollectionService service, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(request, user.StaffId(), ct);
            return Results.Created($"/api/accounting/cash-collections/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingTransfers);
        group.MapPost("/cash-collections/{id:int}/cancel", (int id, CancelRequest request, ClaimsPrincipal user, CashCollectionService service, CancellationToken ct) =>
            service.CancelAsync(id, request, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingCancel);

        group.MapGet("/vouchers", (DateOnly from, DateOnly to, VoucherKind? kind, VoucherPurpose? purpose, int? cashBoxId, ClaimsPrincipal user, VoucherService service, CancellationToken ct) =>
            service.ListAsync(from, to, kind, purpose, cashBoxId, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingVouchers);
        group.MapGet("/vouchers/{id:int}", (int id, ClaimsPrincipal user, VoucherService service, CancellationToken ct) => service.OpenAsync(id, user.StaffId(), ct))
            .RequirePermission(PermissionNames.AccountingVouchers, PermissionNames.AccountingBoxes, PermissionNames.AccountingPurchases, PermissionNames.AccountingDebts, PermissionNames.AccountingSuppliers);
        group.MapPost("/vouchers", async (CreateVoucherRequest request, ClaimsPrincipal user, VoucherService service, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(request, user.StaffId(), ct);
            return Results.Created($"/api/accounting/vouchers/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingVouchers);
        group.MapPost("/vouchers/{id:int}/cancel", (int id, CancelRequest request, ClaimsPrincipal user, VoucherService service, CancellationToken ct) =>
            service.CancelAsync(id, request, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingCancel);

        group.MapGet("/refunds", (DateOnly from, DateOnly to, RefundKind? kind, RefundService service, CancellationToken ct) => service.ListAsync(from, to, kind, ct))
            .RequirePermission(PermissionNames.AccountingRefunds);
        group.MapGet("/refunds/sales/{saleId:long}", (long saleId, RefundService service, CancellationToken ct) => service.OfSaleAsync(saleId, ct))
            .RequirePermission(PermissionNames.AccountingRefunds, PermissionNames.CafeteriaRefund);

        // With only cafeteria.refund (A2) the money leaves the box of the login's own open shift, whatever the request says.
        group.MapPost("/refunds/sales/{saleId:long}", async (long saleId, RefundSaleRequest request, HttpContext http, RefundService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var result = await service.RefundSaleAsync(saleId, request, http.User.StaffId(), tillOnly: !await http.AllowsAsync(PermissionNames.AccountingRefunds), ct);
            await AnnounceAsync(live, stock, result.Item.Lines!.Select(l => l.ProductId), ct);
            return Results.Created("/api/accounting/refunds", result);
        }).RequirePermission(PermissionNames.AccountingRefunds, PermissionNames.CafeteriaRefund);
        group.MapPost("/refunds/subscriptions/{id:int}", async (int id, RefundSubscriptionRequest request, ClaimsPrincipal user, RefundService service, LiveUpdates live, CancellationToken ct) =>
        {
            var result = await service.RefundSubscriptionAsync(id, request, user.StaffId(), ct);
            if (result.Item is { EndedOn: not null, MemberId: { } member })
            {
                await live.MemberChangedAsync(member, MemberChangeKind.Updated);
            }

            return Results.Created("/api/accounting/refunds", result);
        }).RequirePermission(PermissionNames.AccountingRefunds);
    }

    private static void MapPurchases(RouteGroupBuilder group)
    {
        group.MapGet("/suppliers", (bool? includeInactive, PurchaseService service, CancellationToken ct) => service.SuppliersAsync(includeInactive ?? false, ct))
            .RequirePermission(PermissionNames.AccountingSuppliers, PermissionNames.AccountingPurchases, PermissionNames.AccountingVouchers);
        group.MapPost("/suppliers", async (SaveSupplierRequest request, PurchaseService service, CancellationToken ct) =>
        {
            var supplier = await service.CreateSupplierAsync(request, ct);
            return Results.Created($"/api/accounting/suppliers/{supplier.Id}", supplier);
        }).RequirePermission(PermissionNames.AccountingSuppliers);
        group.MapPut("/suppliers/{id:int}", (int id, SaveSupplierRequest request, PurchaseService service, CancellationToken ct) => service.UpdateSupplierAsync(id, request, ct))
            .RequirePermission(PermissionNames.AccountingSuppliers);
        group.MapGet("/suppliers/{id:int}/statement", (int id, DateOnly from, DateOnly to, PurchaseService service, CancellationToken ct) =>
            service.StatementAsync(id, from, to, ct)).RequirePermission(PermissionNames.AccountingSuppliers);

        group.MapGet("/purchases", (DateOnly? from, DateOnly? to, int? supplierId, bool? unpaidOnly, PurchaseService service, CancellationToken ct) =>
            service.ListAsync(from, to, supplierId, unpaidOnly ?? false, ct)).RequirePermission(PermissionNames.AccountingPurchases, PermissionNames.AccountingVouchers);
        group.MapGet("/purchases/{id:int}", (int id, PurchaseService service, CancellationToken ct) => service.GetAsync(id, ct))
            .RequirePermission(PermissionNames.AccountingPurchases, PermissionNames.AccountingSuppliers);
        group.MapPost("/purchases", async (CreatePurchaseBillRequest request, ClaimsPrincipal user, PurchaseService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var (result, products) = await service.CreateBillAsync(request, user.StaffId(), ct);
            await AnnounceAsync(live, stock, products, ct);
            return Results.Created($"/api/accounting/purchases/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingPurchases);
        group.MapPost("/purchases/returns", async (CreatePurchaseReturnRequest request, ClaimsPrincipal user, PurchaseService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var (result, products) = await service.CreateReturnAsync(request, user.StaffId(), ct);
            await AnnounceAsync(live, stock, products, ct);
            return Results.Created($"/api/accounting/purchases/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingPurchases);
        group.MapPost("/purchases/{id:int}/cancel", async (int id, CancelRequest request, ClaimsPrincipal user, PurchaseService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var (result, products) = await service.CancelAsync(id, request, user.StaffId(), ct);
            await AnnounceAsync(live, stock, products, ct);
            return result;
        }).RequirePermission(PermissionNames.AccountingCancel);
    }

    private static void MapPeople(RouteGroupBuilder group)
    {
        group.MapGet("/debtors", (bool? includeSettled, DebtService service, CancellationToken ct) => service.DebtorsAsync(includeSettled ?? false, ct))
            .RequirePermission(PermissionNames.AccountingDebts, PermissionNames.AccountingVouchers);
        group.MapGet("/debtors/statement", (int? staffId, int? personId, DateOnly from, DateOnly to, DebtService service, CancellationToken ct) =>
            service.StatementAsync(staffId, personId, from, to, ct)).RequirePermission(PermissionNames.AccountingDebts);
        group.MapGet("/people", (bool? includeInactive, DebtService service, CancellationToken ct) => service.PeopleAsync(includeInactive ?? false, ct))
            .RequirePermission(PermissionNames.AccountingDebts, PermissionNames.AccountingVouchers, PermissionNames.CafeteriaOnAccount);
        group.MapPost("/people", async (SavePersonRequest request, DebtService service, CancellationToken ct) =>
        {
            var person = await service.CreatePersonAsync(request, ct);
            return Results.Created($"/api/accounting/people/{person.Id}", person);
        }).RequirePermission(PermissionNames.AccountingDebts);
        group.MapPut("/people/{id:int}", (int id, SavePersonRequest request, DebtService service, CancellationToken ct) => service.UpdatePersonAsync(id, request, ct))
            .RequirePermission(PermissionNames.AccountingDebts);
    }

    private static void MapGoods(RouteGroupBuilder group)
    {
        group.MapGet("/warehouses/stock", async (WarehouseService service, SettingsService settings, CurrencyService currencies, CancellationToken ct) =>
            await service.StockAsync(await MoneyAsync(settings, currencies, ct), ct)).RequirePermission(PermissionNames.AccountingWarehouses);
        group.MapGet("/stock-documents", (DateOnly from, DateOnly to, StockDocumentKind? kind, int? warehouseId, WarehouseService service, CancellationToken ct) =>
            service.DocumentsAsync(from, to, kind, warehouseId, ct)).RequirePermission(PermissionNames.AccountingWarehouses);
        group.MapGet("/stock-documents/{id:int}", (int id, WarehouseService service, CancellationToken ct) => service.GetDocumentAsync(id, ct))
            .RequirePermission(PermissionNames.AccountingWarehouses);
        group.MapPost("/stock-documents/transfers", async (CreateStockTransferRequest request, ClaimsPrincipal user, WarehouseService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var result = await service.TransferAsync(request, user.StaffId(), ct);
            await AnnounceAsync(live, stock, result.Item.Lines.Select(l => l.ProductId), ct);
            return Results.Created($"/api/accounting/stock-documents/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingWarehouses);
        group.MapPost("/stock-documents/issues", async (CreateStockIssueRequest request, ClaimsPrincipal user, WarehouseService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var result = await service.IssueAsync(request, user.StaffId(), ct);
            await AnnounceAsync(live, stock, result.Item.Lines.Select(l => l.ProductId), ct);
            return Results.Created($"/api/accounting/stock-documents/{result.Item.Id}", result);
        }).RequirePermission(PermissionNames.AccountingWarehouses);
        group.MapPost("/stock-documents/{id:int}/cancel", async (int id, CancelRequest request, ClaimsPrincipal user, WarehouseService service, StockService stock, LiveUpdates live, CancellationToken ct) =>
        {
            var result = await service.CancelAsync(id, request, user.StaffId(), ct);
            await AnnounceAsync(live, stock, result.Item.Lines.Select(l => l.ProductId), ct);
            return result;
        }).RequirePermission(PermissionNames.AccountingCancel);

        group.MapGet("/product-costs", async (WarehouseService service, SettingsService settings, CurrencyService currencies, CancellationToken ct) =>
            await service.CostsAsync(await MoneyAsync(settings, currencies, ct), ct)).RequirePermission(PermissionNames.AccountingCosts);
        group.MapPut("/product-costs/{id:int}", async (int id, SetProductCostRequest request, WarehouseService service, SettingsService settings, CurrencyService currencies, CancellationToken ct) =>
            await service.SetCostAsync(id, request, await MoneyAsync(settings, currencies, ct), ct)).RequirePermission(PermissionNames.AccountingCosts);
    }

    private static void MapReports(RouteGroupBuilder group)
    {
        group.MapGet("/reports/purchases", async (DateOnly from, DateOnly to, PurchaseService service, SettingsService settings, CurrencyService currencies, CancellationToken ct) =>
            await service.ReportAsync(from, to, await MoneyAsync(settings, currencies, ct), ct)).RequirePermission(PermissionNames.AccountingPurchases);
        group.MapGet("/reports/sections", (DateOnly from, DateOnly to, SectionReportService service, CancellationToken ct) => service.ProfitAsync(from, to, ct))
            .RequirePermission(PermissionNames.AccountingSections);
        group.MapGet("/reports/goods", async (int warehouseId, DateOnly from, DateOnly to, bool? forSale, WarehouseService service, SettingsService settings, CurrencyService currencies, CancellationToken ct) =>
            await service.GoodsAsync(warehouseId, from, to, forSale, await MoneyAsync(settings, currencies, ct), ct)).RequirePermission(PermissionNames.AccountingWarehouses);
        group.MapGet("/months", (SectionReportService service, CancellationToken ct) => service.MonthsAsync(ct)).RequirePermission(PermissionNames.AccountingMonthClose);
        group.MapPost("/months/{year:int}/{month:int}/close", (int year, int month, MonthCloseRequest request, ClaimsPrincipal user, SectionReportService service, CancellationToken ct) =>
            service.CloseAsync(year, month, request, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingMonthClose);
        group.MapPost("/months/{year:int}/{month:int}/reopen", (int year, int month, MonthCloseRequest request, ClaimsPrincipal user, SectionReportService service, CancellationToken ct) =>
            service.ReopenAsync(year, month, request, user.StaffId(), ct)).RequirePermission(PermissionNames.AccountingMonthClose);
    }

    private static async Task<MoneyConverter> MoneyAsync(SettingsService settings, CurrencyService currencies, CancellationToken ct) =>
        await currencies.ConverterAsync(await settings.GetInputCurrencyAsync(ct), ct);

    private static async Task AnnounceAsync(LiveUpdates live, StockService stock, IEnumerable<int> products, CancellationToken ct) =>
        await live.StockChangedAsync(await stock.GetLevelsAsync(products.Distinct().ToList(), lowOnly: false, ct));
}
