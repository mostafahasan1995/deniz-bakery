using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client;

// Accounting (A1): sections, cash boxes, vouchers, suppliers, debts, warehouses, refunds, month close (docs/PLAN.md
// "Accounting (A1)"). All of it needs the server, except opening and closing a shift (IGymApi.cs), which also work offline.
public partial interface IGymApi
{
    // Sections and boxes

    Task<IReadOnlyList<SectionDto>> GetSectionsAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<SectionDto> CreateSectionAsync(SaveSectionRequest request, CancellationToken ct = default);

    Task<SectionDto> UpdateSectionAsync(int id, SaveSectionRequest request, CancellationToken ct = default);

    /// <summary>
    /// This PC's section, box (with its last count) and warehouse; works offline on a station. <paramref name="sectionId"/>
    /// null: the station's own setting, else the section of the app (Cafeteria or Reception).
    /// </summary>
    Task<WorkplaceDto> GetWorkplaceAsync(int? sectionId = null, CancellationToken ct = default);

    /// <summary>The active staff by name (the handover, a sale on account); works offline on a station.</summary>
    Task<IReadOnlyList<StaffNameDto>> GetColleaguesAsync(CancellationToken ct = default);

    /// <summary>Every box with its balance. A login without <c>accounting.boxes</c> gets only the boxes it holds or works on.</summary>
    Task<IReadOnlyList<CashBoxDto>> GetCashBoxesAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<CashBoxDto> CreateCashBoxAsync(SaveCashBoxRequest request, CancellationToken ct = default);

    Task<CashBoxDto> UpdateCashBoxAsync(int id, SaveCashBoxRequest request, CancellationToken ct = default);

    Task<CashBoxDto> SetOpeningBalanceAsync(int id, SetOpeningBalanceRequest request, CancellationToken ct = default);

    Task<CashBoxStatementDto> GetCashBoxStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>
    /// The movements of all boxes together (A2), filtered by box, kind (a transfer is one kind, whichever side is given),
    /// employee and text (the items, the member, the party, the note, a number).
    /// </summary>
    Task<CashLogDto> GetCashLogAsync(
        DateOnly from, DateOnly to, int? cashBoxId = null, CashMovementType? type = null, int? staffId = null, string? text = null, CancellationToken ct = default);

    // Emptying the boxes (A2)

    /// <summary>The past collections, newest first; <paramref name="cashBoxId"/>: the ones that counted or received into this box.</summary>
    Task<IReadOnlyList<CashCollectionDto>> GetCashCollectionsAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default);

    Task<CashCollectionDto> GetCashCollectionAsync(int id, CancellationToken ct = default);

    /// <summary>Counts the chosen boxes and moves what was taken to the target box, all as one record.</summary>
    Task<AccountingResult<CashCollectionDto>> CreateCashCollectionAsync(CreateCashCollectionRequest request, CancellationToken ct = default);

    /// <summary>Takes back the whole collection: the amounts taken and the differences.</summary>
    Task<CashCollectionDto> CancelCashCollectionAsync(int id, CancelRequest request, CancellationToken ct = default);

    // Transfers between boxes

    Task<IReadOnlyList<CashTransferDto>> GetCashTransfersAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default);

    Task<AccountingResult<CashTransferDto>> CreateCashTransferAsync(CreateCashTransferRequest request, CancellationToken ct = default);

    Task<CashTransferDto> CancelCashTransferAsync(int id, CancelRequest request, CancellationToken ct = default);

    // Vouchers

    Task<IReadOnlyList<VoucherDto>> GetVouchersAsync(
        DateOnly from, DateOnly to, VoucherKind? kind = null, VoucherPurpose? purpose = null, int? cashBoxId = null, CancellationToken ct = default);

    Task<VoucherDto> GetVoucherAsync(int id, CancellationToken ct = default);

    Task<AccountingResult<VoucherDto>> CreateVoucherAsync(CreateVoucherRequest request, CancellationToken ct = default);

    Task<VoucherDto> CancelVoucherAsync(int id, CancelRequest request, CancellationToken ct = default);

    /// <summary>The shifts that were handed to another employee, newest first.</summary>
    Task<IReadOnlyList<HandoverDto>> GetHandoversAsync(DateOnly from, DateOnly to, int? cashBoxId = null, CancellationToken ct = default);

    // Suppliers and purchases

    /// <summary>The suppliers with what we owe each (also the "what we owe" report).</summary>
    Task<IReadOnlyList<SupplierDto>> GetSuppliersAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<SupplierDto> CreateSupplierAsync(SaveSupplierRequest request, CancellationToken ct = default);

    Task<SupplierDto> UpdateSupplierAsync(int id, SaveSupplierRequest request, CancellationToken ct = default);

    Task<SupplierStatementDto> GetSupplierStatementAsync(int id, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Bills and returns by date, newest first. <paramref name="unpaidOnly"/>: the bills with something left to pay (any date).</summary>
    Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        DateOnly? from = null, DateOnly? to = null, int? supplierId = null, bool unpaidOnly = false, CancellationToken ct = default);

    Task<PurchaseBillDto> GetPurchaseAsync(int id, CancellationToken ct = default);

    Task<AccountingResult<PurchaseBillDto>> CreatePurchaseBillAsync(CreatePurchaseBillRequest request, CancellationToken ct = default);

    Task<AccountingResult<PurchaseBillDto>> CreatePurchaseReturnAsync(CreatePurchaseReturnRequest request, CancellationToken ct = default);

    /// <summary>Cancels a bill or a return: its goods move back. Its payment vouchers stay (a credit) until they are cancelled too.</summary>
    Task<AccountingResult<PurchaseBillDto>> CancelPurchaseAsync(int id, CancelRequest request, CancellationToken ct = default);

    Task<PurchasesReportDto> GetPurchasesReportAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    // What others owe us

    /// <summary>Staff and people with a balance; <paramref name="includeSettled"/>: also those who owe nothing any more.</summary>
    Task<IReadOnlyList<DebtorDto>> GetDebtorsAsync(bool includeSettled = false, CancellationToken ct = default);

    /// <summary>One person's statement: give either the staff member or the person.</summary>
    Task<DebtorStatementDto> GetDebtorStatementAsync(int? staffId, int? personId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>The people who may buy on account and are not staff (also offline on a cafeteria PC).</summary>
    Task<IReadOnlyList<PersonDto>> GetPeopleAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<PersonDto> CreatePersonAsync(SavePersonRequest request, CancellationToken ct = default);

    Task<PersonDto> UpdatePersonAsync(int id, SavePersonRequest request, CancellationToken ct = default);

    /// <summary>What this month's draft payroll takes of a staff member's debt.</summary>
    Task<PayrollDto> SetPayrollDebtAsync(int year, int month, int staffId, SetPayrollDebtRequest request, CancellationToken ct = default);

    // Warehouses

    Task<IReadOnlyList<WarehouseDto>> GetWarehousesAsync(bool includeInactive = false, CancellationToken ct = default);

    Task<WarehouseDto> CreateWarehouseAsync(SaveWarehouseRequest request, CancellationToken ct = default);

    Task<WarehouseDto> UpdateWarehouseAsync(int id, SaveWarehouseRequest request, CancellationToken ct = default);

    /// <summary>Every tracked item with its stock per warehouse and its value.</summary>
    Task<WarehouseStockReportDto> GetWarehouseStockAsync(CancellationToken ct = default);

    Task<IReadOnlyList<StockDocumentDto>> GetStockDocumentsAsync(
        DateOnly from, DateOnly to, StockDocumentKind? kind = null, int? warehouseId = null, CancellationToken ct = default);

    Task<StockDocumentDto> GetStockDocumentAsync(int id, CancellationToken ct = default);

    Task<AccountingResult<StockDocumentDto>> CreateStockTransferAsync(CreateStockTransferRequest request, CancellationToken ct = default);

    Task<AccountingResult<StockDocumentDto>> CreateStockIssueAsync(CreateStockIssueRequest request, CancellationToken ct = default);

    Task<AccountingResult<StockDocumentDto>> CancelStockDocumentAsync(int id, CancelRequest request, CancellationToken ct = default);

    /// <summary>
    /// What came into and went out of a warehouse over local days, per item (A2). <paramref name="forSale"/>: true only the
    /// items for sale, false only the raw materials, null all.
    /// </summary>
    Task<GoodsMovementReportDto> GetGoodsMovementAsync(int warehouseId, DateOnly from, DateOnly to, bool? forSale = null, CancellationToken ct = default);

    /// <summary>The items' estimated costs, last purchase costs and margins.</summary>
    Task<IReadOnlyList<ProductCostDto>> GetProductCostsAsync(CancellationToken ct = default);

    Task<ProductCostDto> SetProductCostAsync(int productId, SetProductCostRequest request, CancellationToken ct = default);

    // Refunds, section profit, month close

    Task<IReadOnlyList<RefundDto>> GetRefundsAsync(DateOnly from, DateOnly to, RefundKind? kind = null, CancellationToken ct = default);

    /// <summary>What was already refunded of a sale; also with <c>cafeteria.refund</c>.</summary>
    Task<IReadOnlyList<RefundDto>> GetSaleRefundsAsync(long saleId, CancellationToken ct = default);

    Task<AccountingResult<RefundDto>> RefundSaleAsync(long saleId, RefundSaleRequest request, CancellationToken ct = default);

    Task<AccountingResult<RefundDto>> RefundSubscriptionAsync(int subscriptionId, RefundSubscriptionRequest request, CancellationToken ct = default);

    Task<StaffDto> SetStaffSectionAsync(int staffId, SetStaffSectionRequest request, CancellationToken ct = default);

    Task<SectionProfitReportDto> GetSectionProfitAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>The months that were ever closed, newest first.</summary>
    Task<IReadOnlyList<MonthCloseDto>> GetMonthClosesAsync(CancellationToken ct = default);

    Task<MonthCloseDto> CloseMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default);

    Task<MonthCloseDto> ReopenMonthAsync(int year, int month, MonthCloseRequest request, CancellationToken ct = default);
}
