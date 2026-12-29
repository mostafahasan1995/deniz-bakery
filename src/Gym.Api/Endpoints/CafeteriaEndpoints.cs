using System.Security.Claims;
using Gym.Api.Auth;
using Gym.Api.Live;
using Gym.Infrastructure.Persistence;

namespace Gym.Api.Endpoints;

internal static class CafeteriaEndpoints
{
    /// <summary>Who may read the cafeteria's stock, sales and shifts (H2): the Cafeteria app or the Admin app.</summary>
    private static readonly string[] CafeteriaReaders = [PermissionNames.AppCafeteria, PermissionNames.AppAdmin];

    /// <summary>Who may read sales (A1: also who refunds them, everybody's).</summary>
    private static readonly string[] SaleReaders = [.. CafeteriaReaders, PermissionNames.AccountingRefunds];

    /// <summary>Who may open one sale's receipt (A2: also from the log of the cash boxes); the list of sales stays with <see cref="SaleReaders"/>.</summary>
    private static readonly string[] ReceiptReaders = [.. SaleReaders, PermissionNames.AccountingBoxes];

    /// <summary>Who may read shifts (A1: the reception has them too); without cafeteria.all-sales only the login's own.</summary>
    private static readonly string[] ShiftReaders = [.. CafeteriaReaders, PermissionNames.ReceptionShift];

    public static void MapCafeteriaEndpoints(this RouteGroupBuilder api)
    {
        var categories = api.MapGroup("/product-categories").WithTags("Cafeteria");

        categories.MapGet("/", (bool? includeInactive, ProductService service, CancellationToken ct) =>
            service.ListCategoriesAsync(includeInactive ?? false, ct)).RequireAuthorization(Policies.AnyStaff);

        categories.MapPost("/", async (SaveCategoryRequest request, ProductService service, CancellationToken ct) =>
        {
            var category = await service.CreateCategoryAsync(request, ct);
            return Results.Created($"/api/product-categories/{category.Id}", category);
        }).RequireAuthorization(Policies.AnyStaff).RequirePermission(PermissionNames.CafeteriaItems);

        categories.MapPut("/{id:int}", (int id, SaveCategoryRequest request, ProductService service, CancellationToken ct) =>
            service.UpdateCategoryAsync(id, request, ct)).RequireAuthorization(Policies.AnyStaff).RequirePermission(PermissionNames.CafeteriaItems);

        var products = api.MapGroup("/products").WithTags("Cafeteria");

        products.MapGet("/", (string? q, int? categoryId, bool? includeInactive, ProductService service, CancellationToken ct) =>
            service.ListAsync(q, categoryId, includeInactive ?? false, ct)).RequireAuthorization(Policies.AnyStaff);

        products.MapGet("/{id:int}", (int id, ProductService service, CancellationToken ct) => service.GetAsync(id, ct))
            .RequireAuthorization(Policies.AnyStaff);

        products.MapGet("/by-barcode/{barcode}", (string barcode, ProductService service, CancellationToken ct) => service.GetByBarcodeAsync(barcode, ct))
            .RequireAuthorization(Policies.AnyStaff);

        products.MapPost("/", async (SaveProductRequest request, ProductService service, LiveUpdates live, CancellationToken ct) =>
        {
            var product = await service.CreateAsync(request, ct);
            await live.ProductChangedAsync(product.Id);
            return Results.Created($"/api/products/{product.Id}", product);
        }).RequireAuthorization(Policies.AnyStaff).RequirePermission(PermissionNames.CafeteriaItems);

        products.MapPut("/{id:int}", async (int id, SaveProductRequest request, ProductService service, LiveUpdates live, CancellationToken ct) =>
        {
            var product = await service.UpdateAsync(id, request, ct);
            await live.ProductChangedAsync(id);
            return product;
        }).RequireAuthorization(Policies.AnyStaff).RequirePermission(PermissionNames.CafeteriaItems);

        var stock = api.MapGroup("/stock").WithTags("Cafeteria").RequireAuthorization(Policies.AnyStaff);

        stock.MapGet("/", (bool? lowOnly, StockService service, CancellationToken ct) => service.GetLevelsAsync(null, lowOnly ?? false, ct))
            .RequirePermission(CafeteriaReaders);

        stock.MapPost("/in", async (StockInRequest request, ClaimsPrincipal user, StockService service, LiveUpdates live, CancellationToken ct) =>
        {
            var level = await service.StockInAsync(request, user.StaffId(), ct);
            await live.StockChangedAsync([level]);
            return level;
        }).RequirePermission(PermissionNames.CafeteriaStock);

        // Either "delta" (the change) or "countedQuantity" (a stocktake). The stock cannot go below zero.
        stock.MapPost("/adjustments", async (StockAdjustmentRequest request, ClaimsPrincipal user, StockService service, LiveUpdates live, CancellationToken ct) =>
        {
            var level = await service.AdjustAsync(request, user.StaffId(), ct);
            await live.StockChangedAsync([level]);
            return level;
        }).RequirePermission(PermissionNames.CafeteriaStock);

        stock.MapGet("/movements", (int? productId, DateOnly? from, DateOnly? to, StockService service, GymClock clock, CancellationToken ct) =>
            service.ListMovementsAsync(productId, from ?? clock.Today.AddDays(-30), to ?? clock.Today, ct)).RequirePermission(CafeteriaReaders);

        var sales = api.MapGroup("/sales").WithTags("Cafeteria").RequireAuthorization(Policies.AnyStaff);

        // One transaction: lines + stock movements. The stock never stops a sale: it goes below zero.
        sales.MapPost("/", async (CreateSaleRequest request, HttpContext http, SalesService service, StockService stockService, LiveUpdates live, GymDbContext db, GymClock clock, CancellationToken ct) =>
        {
            if (request.OnAccount is not null && !await http.AllowsAsync(PermissionNames.CafeteriaOnAccount))
            {
                throw new ForbiddenException("not_allowed", "The manager has not allowed selling on account for this login.");
            }

            await MonthGuard.EnsureOpenAsync(db, ct, clock.Today);
            var receipt = await service.CreateAsync(
                request, http.User.StaffId(), new SaleOptions(AllowNegativeStock: true, MayChangePrice: await http.AllowsAsync(PermissionNames.CafeteriaPrice)), ct);
            await live.SaleCompletedAsync(receipt);
            await live.StockChangedAsync(await stockService.GetLevelsAsync(receipt.Lines.Select(l => l.ProductId).ToList(), lowOnly: false, ct));
            return Results.Created($"/api/sales/{receipt.Id}", receipt);
        }).RequirePermission(PermissionNames.CafeteriaSell);

        sales.MapGet("/{id:long}", (long id, SalesService service, CancellationToken ct) => service.GetReceiptAsync(id, ct)).RequirePermission(ReceiptReaders);

        sales.MapGet("/{id:long}/invoice", (long id, SalesService service, CancellationToken ct) => service.InvoiceAsync(id, ct)).RequirePermission(ReceiptReaders);

        // Goods sold above the recorded stock (docs/PLAN.md "Selling (Deniz)"), for the manager.
        sales.MapGet("/unrecorded", (DateOnly? from, DateOnly? to, int? cashierId, SalesService service, GymClock clock, CancellationToken ct) =>
            service.UnrecordedAsync(from ?? clock.Today, to ?? from ?? clock.Today, cashierId, ct)).RequirePermission(PermissionNames.CafeteriaAllSales);

        sales.MapGet("/best-sellers", (SalesService service, CancellationToken ct) => service.BestSellersAsync(ct)).RequirePermission(SaleReaders);

        // A cashier sees his own sales; cafeteria.all-sales (an admin) sees all (or one cashier's).
        sales.MapGet("/", async (DateOnly? from, DateOnly? to, int? cashierId, HttpContext http, SalesService service, GymClock clock, CancellationToken ct) =>
            await service.ListAsync(from ?? clock.Today, to ?? from ?? clock.Today, await AllSalesAsync(http) || await http.AllowsAsync(PermissionNames.AccountingRefunds) ? cashierId : http.User.StaffId(), ct))
            .RequirePermission(SaleReaders);

        // Cakes ordered for a day and hour (docs/PLAN.md "Cake orders (Deniz)"). Cancelling (the deposit back or kept) is a permission of its own.
        var orders = api.MapGroup("/cake-orders").WithTags("Cafeteria").RequireAuthorization(Policies.AnyStaff);
        orders.MapGet("/", (bool? closed, DateOnly? from, DateOnly? to, CakeOrderService service, GymClock clock, CancellationToken ct) =>
            service.ListAsync(closed ?? false, from ?? clock.Today, to ?? from ?? clock.Today, ct)).RequirePermission(PermissionNames.CafeteriaOrders);
        orders.MapGet("/{id:int}", (int id, CakeOrderService service, CancellationToken ct) => service.GetAsync(id, ct)).RequirePermission(PermissionNames.CafeteriaOrders);
        orders.MapPost("/", (SaveCakeOrderRequest request, ClaimsPrincipal user, CakeOrderService service, CancellationToken ct) =>
            service.CreateAsync(request, user.StaffId(), ct)).RequirePermission(PermissionNames.CafeteriaOrders);
        orders.MapPut("/{id:int}", (int id, SaveCakeOrderRequest request, CakeOrderService service, CancellationToken ct) => service.UpdateAsync(id, request, ct))
            .RequirePermission(PermissionNames.CafeteriaOrders);
        orders.MapPost("/{id:int}/ready", (int id, bool? ready, CakeOrderService service, CancellationToken ct) => service.SetReadyAsync(id, ready ?? true, ct))
            .RequirePermission(PermissionNames.CafeteriaOrders);
        orders.MapPost("/{id:int}/deliver", async (int id, DeliverCakeOrderRequest request, ClaimsPrincipal user, CakeOrderService service, SalesService sold, LiveUpdates live, CancellationToken ct) =>
        {
            var order = await service.DeliverAsync(id, request, user.StaffId(), ct);
            await live.SaleCompletedAsync(await sold.GetReceiptAsync(order.SaleId!.Value, ct));
            return order;
        }).RequirePermission(PermissionNames.CafeteriaOrders);
        orders.MapPost("/{id:int}/cancel", (int id, CancelCakeOrderRequest request, ClaimsPrincipal user, CakeOrderService service, CancellationToken ct) =>
            service.CancelAsync(id, request, user.StaffId(), ct)).RequirePermission(PermissionNames.CafeteriaOrdersCancel);

        var shifts = api.MapGroup("/shifts").WithTags("Cafeteria").RequireAuthorization(Policies.AnyStaff);

        // A1: the reception has shifts too; without a box, the box of the login's own section.
        shifts.MapPost("/open", async (OpenShiftRequest request, HttpContext http, ShiftService service, CancellationToken ct) =>
            await service.OpenAsync(
                request, http.User.StaffId(), await http.AllowsAsync(PermissionNames.CafeteriaSell) ? AccountingIds.CafeteriaSection : AccountingIds.ReceptionSection, ct,
                refuseBox: true))
            .RequirePermission(PermissionNames.CafeteriaSell, PermissionNames.ReceptionShift);

        shifts.MapGet("/current", async (int? cashBoxId, ClaimsPrincipal user, ShiftService service, CancellationToken ct) =>
            await service.GetCurrentAsync(user.StaffId(), cashBoxId, ct) is { } shift ? Results.Ok(shift) : Results.NoContent()).RequirePermission(ShiftReaders);

        shifts.MapPost("/{id:int}/close", async (int id, CloseShiftRequest request, HttpContext http, ShiftService service, CancellationToken ct) =>
            await service.CloseAsync(id, request, http.User.StaffId(), await AllSalesAsync(http), ct)).RequirePermission(PermissionNames.CafeteriaShiftClose, PermissionNames.ReceptionShift);

        shifts.MapGet("/{id:int}/summary", async (int id, HttpContext http, ShiftService service, CancellationToken ct) =>
            await service.GetSummaryAsync(id, http.User.StaffId(), await AllSalesAsync(http), ct)).RequirePermission(ShiftReaders);

        shifts.MapGet("/", async (DateOnly? from, DateOnly? to, int? cashierId, HttpContext http, ShiftService service, GymClock clock, CancellationToken ct) =>
            await service.ListAsync(from ?? clock.Today, to ?? from ?? clock.Today, await AllSalesAsync(http) ? cashierId : http.User.StaffId(), ct))
            .RequirePermission(ShiftReaders);
    }

    /// <summary>Every cashier's sales and shifts (H2: cafeteria.all-sales; before, the Admin role).</summary>
    private static Task<bool> AllSalesAsync(HttpContext http) => http.AllowsAsync(PermissionNames.CafeteriaAllSales);
}
