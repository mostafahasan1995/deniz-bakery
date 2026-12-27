namespace Gym.Infrastructure.Persistence;

// Accounting (A1, docs/PLAN.md "Accounting (A1)"). Synced: sections, cash boxes, the drawers' cash movements, warehouses and
// people. Server only: the rest.
public sealed partial class GymDbContext
{
    public DbSet<Section> Sections => Set<Section>();

    public DbSet<CashBox> CashBoxes => Set<CashBox>();

    public DbSet<CashMovement> CashMovements => Set<CashMovement>();

    public DbSet<CashTransfer> CashTransfers => Set<CashTransfer>();

    public DbSet<CashCollection> CashCollections => Set<CashCollection>();

    public DbSet<CashCollectionLine> CashCollectionLines => Set<CashCollectionLine>();

    public DbSet<Voucher> Vouchers => Set<Voucher>();

    public DbSet<MonthClose> MonthCloses => Set<MonthClose>();

    public DbSet<Warehouse> Warehouses => Set<Warehouse>();

    public DbSet<StockDocument> StockDocuments => Set<StockDocument>();

    public DbSet<StockDocumentLine> StockDocumentLines => Set<StockDocumentLine>();

    public DbSet<ProductCost> ProductCosts => Set<ProductCost>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchaseLine> PurchaseLines => Set<PurchaseLine>();

    public DbSet<Person> People => Set<Person>();

    public DbSet<DebtMovement> DebtMovements => Set<DebtMovement>();

    public DbSet<PayrollDebt> PayrollDebts => Set<PayrollDebt>();

    public DbSet<Refund> Refunds => Set<Refund>();

    public DbSet<RefundLine> RefundLines => Set<RefundLine>();
}
