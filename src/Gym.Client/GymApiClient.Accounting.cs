using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client;

// Accounting (A1): routes in docs/PLAN.md "API overview".
public sealed partial class GymApiClient
{
    public Task<IReadOnlyList<SectionDto>> GetSectionsAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<SectionDto>>("api/accounting/sections" + Query(("includeInactive", includeInactive)), ct);

    public Task<SectionDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default) =>
        PostAsync<SectionDto>("api/accounting/sections", request, ct);

    public Task<SectionDto> UpdateSectionAsync(int id, SaveSectionRequest request, CancellationToken ct = default) =>
        SendAsync<SectionDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/sections/{id}"), request, ct);

    public Task<WorkplaceDto> GetWorkplaceAsync(int? sectionId = null, CancellationToken ct = default) =>
        GetAsync<WorkplaceDto>("api/accounting/workplace" + Query(("sectionId", sectionId)), ct);

    public Task<IReadOnlyList<StaffNameDto>> GetColleaguesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<StaffNameDto>>("api/accounting/colleagues", ct);

    public Task<IReadOnlyList<CashBoxDto>> GetCashBoxesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CashBoxDto>>("api/accounting/cash-boxes" + Query(("includeInactive", includeInactive)), ct);

    public Task<CashBoxDto> CreateCashBoxAsync(SaveCashBoxRequest request, CancellationToken ct = default) =>
        PostAsync<CashBoxDto>("api/accounting/cash-boxes", request, ct);

    public Task<CashBoxDto> UpdateCashBoxAsync(int id, SaveCashBoxRequest request, CancellationToken ct = default) =>
        SendAsync<CashBoxDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/cash-boxes/{id}"), request, ct);

    public Task<CashBoxDto> SetOpeningBalanceAsync(int id, SetOpeningBalanceRequest request, CancellationToken ct = default) =>
        SendAsync<CashBoxDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/cash-boxes/{id}/opening-balance"), request, ct);

    public Task<CashBoxStatementDto> GetCashBoxStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<CashBoxStatementDto>(FormattableString.Invariant($"api/accounting/cash-boxes/{id}/statement") + Query(("from", from), ("to", to)), ct);

    public Task<CashLogDto> GetCashLogAsync(
        DateOnly from, DateOnly to, int? cashBoxId = null, CashMovementType? type = null, int? staffId = null, string? text = null, CancellationToken ct = default) =>
        GetAsync<CashLogDto>("api/accounting/cash-log"
            + Query(("from", from), ("to", to), ("cashBoxId", cashBoxId), ("type", type), ("staffId", staffId), ("text", string.IsNullOrWhiteSpace(text) ? null : text)), ct);

    public Task<IReadOnlyList<CashCollectionDto>> GetCashCollectionsAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CashCollectionDto>>("api/accounting/cash-collections" + Query(("from", from), ("to", to), ("cashBoxId", cashBoxId)), ct);

    public Task<CashCollectionDto> GetCashCollectionAsync(int id, CancellationToken ct = default) =>
        GetAsync<CashCollectionDto>(FormattableString.Invariant($"api/accounting/cash-collections/{id}"), ct);

    public Task<AccountingResult<CashCollectionDto>> CreateCashCollectionAsync(CreateCashCollectionRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<CashCollectionDto>>("api/accounting/cash-collections", request, ct);

    public Task<CashCollectionDto> CancelCashCollectionAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        PostAsync<CashCollectionDto>(FormattableString.Invariant($"api/accounting/cash-collections/{id}/cancel"), request, ct);

    public Task<GoodsMovementReportDto> GetGoodsMovementAsync(int warehouseId, DateOnly from, DateOnly to, bool? forSale = null, CancellationToken ct = default) =>
        GetAsync<GoodsMovementReportDto>("api/accounting/reports/goods" + Query(("warehouseId", warehouseId), ("from", from), ("to", to), ("forSale", forSale)), ct);

    public Task<IReadOnlyList<CashTransferDto>> GetCashTransfersAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CashTransferDto>>("api/accounting/cash-transfers" + Query(("from", from), ("to", to), ("cashBoxId", cashBoxId)), ct);

    public Task<AccountingResult<CashTransferDto>> CreateCashTransferAsync(CreateCashTransferRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<CashTransferDto>>("api/accounting/cash-transfers", request, ct);

    public Task<CashTransferDto> CancelCashTransferAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        PostAsync<CashTransferDto>(FormattableString.Invariant($"api/accounting/cash-transfers/{id}/cancel"), request, ct);

    public Task<IReadOnlyList<VoucherDto>> GetVouchersAsync(DateOnly from, DateOnly to, VoucherKind? kind = null, VoucherPurpose? purpose = null, int? cashBoxId = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<VoucherDto>>("api/accounting/vouchers" + Query(("from", from), ("to", to), ("kind", kind), ("purpose", purpose), ("cashBoxId", cashBoxId)), ct);

    public Task<VoucherDto> GetVoucherAsync(int id, CancellationToken ct = default) =>
        GetAsync<VoucherDto>(FormattableString.Invariant($"api/accounting/vouchers/{id}"), ct);

    public Task<AccountingResult<VoucherDto>> CreateVoucherAsync(CreateVoucherRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<VoucherDto>>("api/accounting/vouchers", request, ct);

    public Task<VoucherDto> CancelVoucherAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        PostAsync<VoucherDto>(FormattableString.Invariant($"api/accounting/vouchers/{id}/cancel"), request, ct);

    public Task<IReadOnlyList<HandoverDto>> GetHandoversAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<HandoverDto>>("api/accounting/handovers" + Query(("from", from), ("to", to), ("cashBoxId", cashBoxId)), ct);

    public Task<IReadOnlyList<SupplierDto>> GetSuppliersAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<SupplierDto>>("api/accounting/suppliers" + Query(("includeInactive", includeInactive)), ct);

    public Task<SupplierDto> CreateSupplierAsync(SaveSupplierRequest request, CancellationToken ct = default) =>
        PostAsync<SupplierDto>("api/accounting/suppliers", request, ct);

    public Task<SupplierDto> UpdateSupplierAsync(int id, SaveSupplierRequest request, CancellationToken ct = default) =>
        SendAsync<SupplierDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/suppliers/{id}"), request, ct);

    public Task<SupplierStatementDto> GetSupplierStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<SupplierStatementDto>(FormattableString.Invariant($"api/accounting/suppliers/{id}/statement") + Query(("from", from), ("to", to)), ct);

    public Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(DateOnly? from = null, DateOnly? to = null, int? supplierId = null, bool unpaidOnly = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<PurchaseSummaryDto>>("api/accounting/purchases" + Query(("from", from), ("to", to), ("supplierId", supplierId), ("unpaidOnly", unpaidOnly)), ct);

    public Task<PurchaseBillDto> GetPurchaseAsync(int id, CancellationToken ct = default) =>
        GetAsync<PurchaseBillDto>(FormattableString.Invariant($"api/accounting/purchases/{id}"), ct);

    public Task<AccountingResult<PurchaseBillDto>> CreatePurchaseBillAsync(CreatePurchaseBillRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<PurchaseBillDto>>("api/accounting/purchases", request, ct);

    public Task<AccountingResult<PurchaseBillDto>> CreatePurchaseReturnAsync(CreatePurchaseReturnRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<PurchaseBillDto>>("api/accounting/purchases/returns", request, ct);

    public Task<AccountingResult<PurchaseBillDto>> CancelPurchaseAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<PurchaseBillDto>>(FormattableString.Invariant($"api/accounting/purchases/{id}/cancel"), request, ct);

    public Task<PurchasesReportDto> GetPurchasesReportAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<PurchasesReportDto>("api/accounting/reports/purchases" + Query(("from", from), ("to", to)), ct);

    public Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(bool includeSettled = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<DebtorDto>>("api/accounting/debtors" + Query(("includeSettled", includeSettled)), ct);

    public Task<DebtorStatementDto> GetDebtorStatementAsync(int? staffId, int? personId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<DebtorStatementDto>("api/accounting/debtors/statement" + Query(("staffId", staffId), ("personId", personId), ("from", from), ("to", to)), ct);

    public Task<IReadOnlyList<PersonDto>> GetPeopleAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<PersonDto>>("api/accounting/people" + Query(("includeInactive", includeInactive)), ct);

    public Task<PersonDto> CreatePersonAsync(SavePersonRequest request, CancellationToken ct = default) =>
        PostAsync<PersonDto>("api/accounting/people", request, ct);

    public Task<PersonDto> UpdatePersonAsync(int id, SavePersonRequest request, CancellationToken ct = default) =>
        SendAsync<PersonDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/people/{id}"), request, ct);

    public Task<PayrollDto> SetPayrollDebtAsync(int year, int month, int staffId, SetPayrollDebtRequest request, CancellationToken ct = default) =>
        SendAsync<PayrollDto>(HttpMethod.Put, FormattableString.Invariant($"api/payroll/{year}/{month}/debts/{staffId}"), request, ct);

    public Task<IReadOnlyList<WarehouseDto>> GetWarehousesAsync(bool includeInactive = false, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<WarehouseDto>>("api/accounting/warehouses" + Query(("includeInactive", includeInactive)), ct);

    public Task<WarehouseDto> CreateWarehouseAsync(SaveWarehouseRequest request, CancellationToken ct = default) =>
        PostAsync<WarehouseDto>("api/accounting/warehouses", request, ct);

    public Task<WarehouseDto> UpdateWarehouseAsync(int id, SaveWarehouseRequest request, CancellationToken ct = default) =>
        SendAsync<WarehouseDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/warehouses/{id}"), request, ct);

    public Task<WarehouseStockReportDto> GetWarehouseStockAsync(CancellationToken ct = default) =>
        GetAsync<WarehouseStockReportDto>("api/accounting/warehouses/stock", ct);

    public Task<IReadOnlyList<StockDocumentDto>> GetStockDocumentsAsync(DateOnly from, DateOnly to, StockDocumentKind? kind = null, int? warehouseId = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<StockDocumentDto>>("api/accounting/stock-documents" + Query(("from", from), ("to", to), ("kind", kind), ("warehouseId", warehouseId)), ct);

    public Task<StockDocumentDto> GetStockDocumentAsync(int id, CancellationToken ct = default) =>
        GetAsync<StockDocumentDto>(FormattableString.Invariant($"api/accounting/stock-documents/{id}"), ct);

    public Task<AccountingResult<StockDocumentDto>> CreateStockTransferAsync(CreateStockTransferRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<StockDocumentDto>>("api/accounting/stock-documents/transfers", request, ct);

    public Task<AccountingResult<StockDocumentDto>> CreateStockIssueAsync(CreateStockIssueRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<StockDocumentDto>>("api/accounting/stock-documents/issues", request, ct);

    public Task<AccountingResult<StockDocumentDto>> CancelStockDocumentAsync(int id, CancelRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<StockDocumentDto>>(FormattableString.Invariant($"api/accounting/stock-documents/{id}/cancel"), request, ct);

    public Task<IReadOnlyList<ProductCostDto>> GetProductCostsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ProductCostDto>>("api/accounting/product-costs", ct);

    public Task<ProductCostDto> SetProductCostAsync(int productId, SetProductCostRequest request, CancellationToken ct = default) =>
        SendAsync<ProductCostDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/product-costs/{productId}"), request, ct);

    public Task<IReadOnlyList<RefundDto>> GetRefundsAsync(DateOnly from, DateOnly to, RefundKind? kind = null, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<RefundDto>>("api/accounting/refunds" + Query(("from", from), ("to", to), ("kind", kind)), ct);

    public Task<IReadOnlyList<RefundDto>> GetSaleRefundsAsync(long saleId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<RefundDto>>(FormattableString.Invariant($"api/accounting/refunds/sales/{saleId}"), ct);

    public Task<AccountingResult<RefundDto>> RefundSaleAsync(long saleId, RefundSaleRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<RefundDto>>(FormattableString.Invariant($"api/accounting/refunds/sales/{saleId}"), request, ct);

    public Task<AccountingResult<RefundDto>> RefundSubscriptionAsync(int subscriptionId, RefundSubscriptionRequest request, CancellationToken ct = default) =>
        PostAsync<AccountingResult<RefundDto>>(FormattableString.Invariant($"api/accounting/refunds/subscriptions/{subscriptionId}"), request, ct);

    public Task<StaffDto> SetStaffSectionAsync(int staffId, SetStaffSectionRequest request, CancellationToken ct = default) =>
        SendAsync<StaffDto>(HttpMethod.Put, FormattableString.Invariant($"api/accounting/staff/{staffId}/section"), request, ct);

    public Task<SectionProfitReportDto> GetSectionProfitAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<SectionProfitReportDto>("api/accounting/reports/sections" + Query(("from", from), ("to", to)), ct);

    public Task<IReadOnlyList<MonthCloseDto>> GetMonthClosesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<MonthCloseDto>>("api/accounting/months", ct);

    public Task<MonthCloseDto> CloseMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default) =>
        PostAsync<MonthCloseDto>(FormattableString.Invariant($"api/accounting/months/{year}/{month}/close"), request, ct);

    public Task<MonthCloseDto> ReopenMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default) =>
        PostAsync<MonthCloseDto>(FormattableString.Invariant($"api/accounting/months/{year}/{month}/reopen"), request, ct);
}
