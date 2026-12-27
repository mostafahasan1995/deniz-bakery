using Gym.Contracts;
using Gym.Domain;

namespace Gym.Station;

// Accounting (A1): the lists a till needs (sections, its workplace, warehouses, the people who buy on account) come from this
// PC's copy, also offline; bills, vouchers, transfers, refunds and the reports need the server (docs/PLAN.md "Accounting (A1)").
public sealed partial class LocalFirstGymApi
{
    public Task<IReadOnlyList<SectionDto>> GetSectionsAsync(bool includeInactive = false, CancellationToken ct = default) =>
        ReadAsync((db, clock) => new CashBoxService(db, clock).SectionsAsync(includeInactive, ct), ct);

    public Task<SectionDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateSectionAsync(request, c), ct);

    public Task<SectionDto> UpdateSectionAsync(int id, SaveSectionRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.UpdateSectionAsync(id, request, c), ct);

    /// <summary>Also offline (A2): then, and while work waits to be sent, the balance is provisional.</summary>
    public async Task<WorkplaceDto> GetWorkplaceAsync(int? sectionId = null, CancellationToken ct = default) =>
        await ReadAsync((db, clock) => new CashBoxService(db, clock).WorkplaceAsync(sectionId, OwnSection, me?.Id, ct), ct)
            with { IsProvisional = !engine.IsOnline || engine.PendingCount > 0 };

    public Task<IReadOnlyList<StaffNameDto>> GetColleaguesAsync(CancellationToken ct = default) =>
        ReadAsync((db, clock) => new CashBoxService(db, clock).ColleaguesAsync(ct), ct);

    public Task<IReadOnlyList<CashBoxDto>> GetCashBoxesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCashBoxesAsync(includeInactive, c), ct);

    public Task<CashBoxDto> CreateCashBoxAsync(SaveCashBoxRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateCashBoxAsync(request, c), ct);

    public Task<CashBoxDto> UpdateCashBoxAsync(int id, SaveCashBoxRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.UpdateCashBoxAsync(id, request, c), ct);

    public Task<CashBoxDto> SetOpeningBalanceAsync(int id, SetOpeningBalanceRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.SetOpeningBalanceAsync(id, request, c), ct);

    public Task<CashBoxStatementDto> GetCashBoxStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCashBoxStatementAsync(id, from, to, c), ct);

    public Task<CashLogDto> GetCashLogAsync(
        DateOnly from, DateOnly to, int? cashBoxId = null, CashMovementType? type = null, int? staffId = null, string? text = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCashLogAsync(from, to, cashBoxId, type, staffId, text, c), ct);

    public Task<IReadOnlyList<CashCollectionDto>> GetCashCollectionsAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCashCollectionsAsync(from, to, cashBoxId, c), ct);

    public Task<CashCollectionDto> GetCashCollectionAsync(int id, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCashCollectionAsync(id, c), ct);

    public Task<AccountingResult<CashCollectionDto>> CreateCashCollectionAsync(CreateCashCollectionRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateCashCollectionAsync(request, c), ct);

    public Task<CashCollectionDto> CancelCashCollectionAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CancelCashCollectionAsync(id, request, c), ct);

    public Task<GoodsMovementReportDto> GetGoodsMovementAsync(int warehouseId, DateOnly from, DateOnly to, bool? forSale = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetGoodsMovementAsync(warehouseId, from, to, forSale, c), ct);

    public Task<IReadOnlyList<CashTransferDto>> GetCashTransfersAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetCashTransfersAsync(from, to, cashBoxId, c), ct);

    public Task<AccountingResult<CashTransferDto>> CreateCashTransferAsync(CreateCashTransferRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateCashTransferAsync(request, c), ct);

    public Task<CashTransferDto> CancelCashTransferAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CancelCashTransferAsync(id, request, c), ct);

    public Task<IReadOnlyList<VoucherDto>> GetVouchersAsync(DateOnly from, DateOnly to, VoucherKind? kind = null, VoucherPurpose? purpose = null, int? cashBoxId = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetVouchersAsync(from, to, kind, purpose, cashBoxId, c), ct);

    public Task<VoucherDto> GetVoucherAsync(int id, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetVoucherAsync(id, c), ct);

    public Task<AccountingResult<VoucherDto>> CreateVoucherAsync(CreateVoucherRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateVoucherAsync(request, c), ct);

    public Task<VoucherDto> CancelVoucherAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CancelVoucherAsync(id, request, c), ct);

    public Task<IReadOnlyList<HandoverDto>> GetHandoversAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetHandoversAsync(from, to, cashBoxId, c), ct);

    public Task<IReadOnlyList<SupplierDto>> GetSuppliersAsync(bool includeInactive = false, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetSuppliersAsync(includeInactive, c), ct);

    public Task<SupplierDto> CreateSupplierAsync(SaveSupplierRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateSupplierAsync(request, c), ct);

    public Task<SupplierDto> UpdateSupplierAsync(int id, SaveSupplierRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.UpdateSupplierAsync(id, request, c), ct);

    public Task<SupplierStatementDto> GetSupplierStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetSupplierStatementAsync(id, from, to, c), ct);

    public Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(DateOnly? from = null, DateOnly? to = null, int? supplierId = null, bool unpaidOnly = false, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetPurchasesAsync(from, to, supplierId, unpaidOnly, c), ct);

    public Task<PurchaseBillDto> GetPurchaseAsync(int id, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetPurchaseAsync(id, c), ct);

    public Task<AccountingResult<PurchaseBillDto>> CreatePurchaseBillAsync(CreatePurchaseBillRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreatePurchaseBillAsync(request, c), ct);

    public Task<AccountingResult<PurchaseBillDto>> CreatePurchaseReturnAsync(CreatePurchaseReturnRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreatePurchaseReturnAsync(request, c), ct);

    public Task<AccountingResult<PurchaseBillDto>> CancelPurchaseAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CancelPurchaseAsync(id, request, c), ct);

    public Task<PurchasesReportDto> GetPurchasesReportAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetPurchasesReportAsync(from, to, c), ct);

    public Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(bool includeSettled = false, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetDebtorsAsync(includeSettled, c), ct);

    public Task<DebtorStatementDto> GetDebtorStatementAsync(int? staffId, int? personId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetDebtorStatementAsync(staffId, personId, from, to, c), ct);

    public Task<IReadOnlyList<PersonDto>> GetPeopleAsync(bool includeInactive = false, CancellationToken ct = default) =>
        store.Scope == ModelScope.Cafeteria
            ? ReadAsync((db, clock) => new DebtService(db, clock).PeopleAsync(includeInactive, ct), ct)
            : engine.OnlineAsync(c => remote.GetPeopleAsync(includeInactive, c), ct);

    public Task<PersonDto> CreatePersonAsync(SavePersonRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreatePersonAsync(request, c), ct);

    public Task<PersonDto> UpdatePersonAsync(int id, SavePersonRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.UpdatePersonAsync(id, request, c), ct);

    public Task<PayrollDto> SetPayrollDebtAsync(int year, int month, int staffId, SetPayrollDebtRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.SetPayrollDebtAsync(year, month, staffId, request, c), ct);

    public Task<IReadOnlyList<WarehouseDto>> GetWarehousesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        store.Scope == ModelScope.Cafeteria
            ? ReadAsync((db, clock) => new WarehouseService(db, clock).ListAsync(includeInactive, ct), ct)
            : engine.OnlineAsync(c => remote.GetWarehousesAsync(includeInactive, c), ct);

    public Task<WarehouseDto> CreateWarehouseAsync(SaveWarehouseRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateWarehouseAsync(request, c), ct);

    public Task<WarehouseDto> UpdateWarehouseAsync(int id, SaveWarehouseRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.UpdateWarehouseAsync(id, request, c), ct);

    public Task<WarehouseStockReportDto> GetWarehouseStockAsync(CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetWarehouseStockAsync(c), ct);

    public Task<IReadOnlyList<StockDocumentDto>> GetStockDocumentsAsync(DateOnly from, DateOnly to, StockDocumentKind? kind = null, int? warehouseId = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetStockDocumentsAsync(from, to, kind, warehouseId, c), ct);

    public Task<StockDocumentDto> GetStockDocumentAsync(int id, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetStockDocumentAsync(id, c), ct);

    public Task<AccountingResult<StockDocumentDto>> CreateStockTransferAsync(CreateStockTransferRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateStockTransferAsync(request, c), ct);

    public Task<AccountingResult<StockDocumentDto>> CreateStockIssueAsync(CreateStockIssueRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CreateStockIssueAsync(request, c), ct);

    public Task<AccountingResult<StockDocumentDto>> CancelStockDocumentAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CancelStockDocumentAsync(id, request, c), ct);

    public Task<IReadOnlyList<ProductCostDto>> GetProductCostsAsync(CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetProductCostsAsync(c), ct);

    public Task<ProductCostDto> SetProductCostAsync(int productId, SetProductCostRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.SetProductCostAsync(productId, request, c), ct);

    public Task<IReadOnlyList<RefundDto>> GetRefundsAsync(DateOnly from, DateOnly to, RefundKind? kind = null, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetRefundsAsync(from, to, kind, c), ct);

    public Task<IReadOnlyList<RefundDto>> GetSaleRefundsAsync(long saleId, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetSaleRefundsAsync(saleId, c), ct);

    /// <summary>From the till the money leaves this PC's box, where the login's own shift is open (the server checks it).</summary>
    public async Task<AccountingResult<RefundDto>> RefundSaleAsync(long saleId, RefundSaleRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request is { AtTill: true, CashBoxId: null })
        {
            request = request with { CashBoxId = await OwnBoxAsync(ct) };
        }

        return await OnlineThenSync(c => remote.RefundSaleAsync(saleId, request, c), ct);
    }

    public Task<AccountingResult<RefundDto>> RefundSubscriptionAsync(int subscriptionId, RefundSubscriptionRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.RefundSubscriptionAsync(subscriptionId, request, c), ct);

    public Task<StaffDto> SetStaffSectionAsync(int staffId, SetStaffSectionRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.SetStaffSectionAsync(staffId, request, c), ct);

    public Task<SectionProfitReportDto> GetSectionProfitAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetSectionProfitAsync(from, to, c), ct);

    public Task<IReadOnlyList<MonthCloseDto>> GetMonthClosesAsync(CancellationToken ct = default) =>
        engine.OnlineAsync(c => remote.GetMonthClosesAsync(c), ct);

    public Task<MonthCloseDto> CloseMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.CloseMonthAsync(year, month, request, c), ct);

    public Task<MonthCloseDto> ReopenMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default) =>
        OnlineThenSync(c => remote.ReopenMonthAsync(year, month, request, c), ct);
}
