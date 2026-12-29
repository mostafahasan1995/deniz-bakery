using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gym.Infrastructure.Persistence.Configurations;

// Accounting (A1). Synced (row version): sections, cash_boxes, cash_movements, warehouses, people. The new columns of older
// tables that point here are configured at the end (EF applies every configuration of an entity).

internal static class AccountingColumns
{
    public static PropertyBuilder<TEnum> Name<TEnum>(this PropertyBuilder<TEnum> b, int length = 24) => b.HasConversion<string>().HasMaxLength(length);

    /// <summary>The columns of a record that can be cancelled.</summary>
    public static void Cancellable<T>(this EntityTypeBuilder<T> b)
        where T : class, ICancellable
    {
        b.Property(x => x.CancelReason).HasMaxLength(CancelRules.ReasonMaxLength);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(x => x.CancelledById).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>One document per request id of an app (<c>ux_…_request</c>).</summary>
    public static void Requested<T>(this EntityTypeBuilder<T> b, string table)
        where T : class, IRequested => b.HasIndex(x => x.RequestId).IsUnique().HasDatabaseName($"ux_{table}_request");
}

internal sealed class SectionConfiguration : IEntityTypeConfiguration<Section>
{
    public void Configure(EntityTypeBuilder<Section> b)
    {
        b.ToTable("sections");
        b.HasRowVersion();
        b.HasKey(s => s.Id);
        b.Property(s => s.Code).HasMaxLength(Section.CodeMaxLength);
        b.Property(s => s.NameEn).HasMaxLength(Section.NameMaxLength);
        b.Property(s => s.NameAr).HasMaxLength(Section.NameMaxLength);
        b.HasIndex(s => s.Code).IsUnique().HasDatabaseName("ux_sections_code");
        b.HasOne<Warehouse>().WithMany().HasForeignKey(s => s.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CashBoxConfiguration : IEntityTypeConfiguration<CashBox>
{
    public void Configure(EntityTypeBuilder<CashBox> b)
    {
        b.ToTable("cash_boxes");
        b.HasRowVersion();
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(Section.CodeMaxLength);
        b.Property(x => x.NameEn).HasMaxLength(Section.NameMaxLength);
        b.Property(x => x.NameAr).HasMaxLength(Section.NameMaxLength);
        b.Property(x => x.Kind).Name();
        b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("ux_cash_boxes_code");
        b.HasOne<Section>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(x => x.HolderId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CashMovementConfiguration : IEntityTypeConfiguration<CashMovement>
{
    public void Configure(EntityTypeBuilder<CashMovement> b)
    {
        b.ToTable("cash_movements", t => t.HasCheckConstraint("ck_cash_movements_amount", "amount <> 0"));
        b.HasRowVersion();
        b.HasKey(m => m.Id);
        b.Property(m => m.Type).Name();
        b.Property(m => m.Currency).Name(8);
        b.Property(m => m.Note).HasMaxLength(CashMovement.NoteMaxLength);
        b.HasOne<CashBox>().WithMany().HasForeignKey(m => m.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(m => m.StaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(m => m.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(m => new { m.CashBoxId, m.Day });
        b.HasIndex(m => m.SaleId);
        b.HasIndex(m => m.VoucherId);
        b.HasIndex(m => m.TransferId);
        b.HasIndex(m => m.CollectionId);
        b.HasIndex(m => m.ExpenseId);

        // One movement is reversed once.
        b.HasIndex(m => m.ReversesId).IsUnique().HasDatabaseName("ux_cash_movements_reverses");
        b.HasOne(m => m.Adjusts).WithMany().HasForeignKey(m => m.AdjustsId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class CashTransferConfiguration : IEntityTypeConfiguration<CashTransfer>
{
    public void Configure(EntityTypeBuilder<CashTransfer> b)
    {
        b.ToTable("cash_transfers", t => t.HasCheckConstraint("ck_cash_transfers_amount", "amount > 0 AND from_box_id <> to_box_id"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Currency).Name(8);
        b.Property(x => x.Note).HasMaxLength(CashMovement.NoteMaxLength);
        b.Cancellable();
        b.HasOne<CashBox>().WithMany().HasForeignKey(x => x.FromBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashBox>().WithMany().HasForeignKey(x => x.ToBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.Number).IsUnique().HasDatabaseName("ux_cash_transfers_number");
        b.Requested("cash_transfers");
        b.HasIndex(x => x.Date);
    }
}

internal sealed class CashCollectionConfiguration : IEntityTypeConfiguration<CashCollection>
{
    public void Configure(EntityTypeBuilder<CashCollection> b)
    {
        b.ToTable("cash_collections");
        b.HasKey(x => x.Id);
        b.Property(x => x.Note).HasMaxLength(CashMovement.NoteMaxLength);
        b.Cancellable();
        b.HasOne<CashBox>().WithMany().HasForeignKey(x => x.ToBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(x => x.TakenById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne(l => l.Collection).HasForeignKey(l => l.CollectionId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.Number).IsUnique().HasDatabaseName("ux_cash_collections_number");
        b.Requested("cash_collections");
        b.HasIndex(x => x.Date);
    }
}

internal sealed class CashCollectionLineConfiguration : IEntityTypeConfiguration<CashCollectionLine>
{
    public void Configure(EntityTypeBuilder<CashCollectionLine> b)
    {
        b.ToTable("cash_collection_lines", t => t.HasCheckConstraint("ck_cash_collection_lines_taken", "taken_usd >= 0 AND taken_syp >= 0"));
        b.HasKey(l => l.Id);
        b.HasOne<CashBox>().WithMany().HasForeignKey(l => l.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(l => l.StaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Shift>().WithMany().HasForeignKey(l => l.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(l => new { l.CollectionId, l.CashBoxId }).IsUnique().HasDatabaseName("ux_cash_collection_lines_box");
    }
}

internal sealed class VoucherConfiguration : IEntityTypeConfiguration<Voucher>
{
    public void Configure(EntityTypeBuilder<Voucher> b)
    {
        b.ToTable("vouchers", t => t.HasCheckConstraint("ck_vouchers_amount", "amount > 0"));
        b.HasKey(v => v.Id);
        b.Property(v => v.Kind).Name();
        b.Property(v => v.Purpose).Name();
        b.Property(v => v.Currency).Name(8);
        b.Property(v => v.SettledCurrency).Name(8);
        b.Property(v => v.PartyName).HasMaxLength(Voucher.PartyMaxLength);
        b.Property(v => v.Reason).HasMaxLength(Voucher.ReasonMaxLength);
        b.Cancellable();
        b.HasOne<CashBox>().WithMany().HasForeignKey(v => v.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Supplier>().WithMany().HasForeignKey(v => v.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Purchase>().WithMany().HasForeignKey(v => v.BillId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(v => v.StaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(v => v.PersonId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(v => v.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(v => new { v.Kind, v.Number }).IsUnique().HasDatabaseName("ux_vouchers_number");
        b.Requested("vouchers");
        b.HasIndex(v => v.Date);
        b.HasIndex(v => v.SaleId);
    }
}

internal sealed class MonthCloseConfiguration : IEntityTypeConfiguration<MonthClose>
{
    public void Configure(EntityTypeBuilder<MonthClose> b)
    {
        b.ToTable("month_closes", t => t.HasCheckConstraint("ck_month_closes_month", "month BETWEEN 1 AND 12"));
        b.HasKey(m => m.Id);
        b.Property(m => m.Note).HasMaxLength(MonthClose.NoteMaxLength);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(m => m.ClosedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(m => m.ReopenedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(m => new { m.Year, m.Month }).IsUnique().HasDatabaseName("ux_month_closes_month");
    }
}

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> b)
    {
        b.ToTable("warehouses");
        b.HasRowVersion();
        b.HasKey(w => w.Id);
        b.Property(w => w.Code).HasMaxLength(Section.CodeMaxLength);
        b.Property(w => w.NameEn).HasMaxLength(Section.NameMaxLength);
        b.Property(w => w.NameAr).HasMaxLength(Section.NameMaxLength);
        b.HasIndex(w => w.Code).IsUnique().HasDatabaseName("ux_warehouses_code");
    }
}

internal sealed class StockDocumentConfiguration : IEntityTypeConfiguration<StockDocument>
{
    public void Configure(EntityTypeBuilder<StockDocument> b)
    {
        b.ToTable("stock_documents");
        b.HasKey(d => d.Id);
        b.Property(d => d.Kind).Name();
        b.Property(d => d.Note).HasMaxLength(StockMovement.NoteMaxLength);
        b.Cancellable();
        b.HasOne<Warehouse>().WithMany().HasForeignKey(d => d.FromWarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Warehouse>().WithMany().HasForeignKey(d => d.ToWarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(d => d.GivenById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(d => d.ReceivedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(d => d.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(d => d.Lines).WithOne().HasForeignKey(l => l.DocumentId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(d => new { d.Kind, d.Number }).IsUnique().HasDatabaseName("ux_stock_documents_number");
        b.Requested("stock_documents");
        b.HasIndex(d => d.Date);
    }
}

internal sealed class StockDocumentLineConfiguration : IEntityTypeConfiguration<StockDocumentLine>
{
    public void Configure(EntityTypeBuilder<StockDocumentLine> b)
    {
        b.ToTable("stock_document_lines", t => t.HasCheckConstraint("ck_stock_document_lines_quantity", "quantity > 0"));
        b.HasKey(l => l.Id);
        b.Property(l => l.Quantity).HasPrecision(14, QuantityRules.Decimals);
        b.Property(l => l.UnitCost).HasPrecision(22, 8);
        b.Property(l => l.CostCurrency).Name(8);
        b.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Section>().WithMany().HasForeignKey(l => l.FromSectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Section>().WithMany().HasForeignKey(l => l.ToSectionId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductCostConfiguration : IEntityTypeConfiguration<ProductCost>
{
    public void Configure(EntityTypeBuilder<ProductCost> b)
    {
        b.ToTable("product_costs", t => t.HasCheckConstraint("ck_product_costs_cost", "cost >= 0"));
        b.HasKey(c => c.ProductId);
        b.Property(c => c.ProductId).ValueGeneratedNever();
        b.Property(c => c.Currency).Name(8);
        b.HasOne<Product>().WithMany().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.ToTable("suppliers");
        b.HasKey(s => s.Id);
        b.Property(s => s.Name).HasMaxLength(Supplier.NameMaxLength);
        b.Property(s => s.Phone).HasMaxLength(Supplier.PhoneMaxLength);
        b.Property(s => s.Note).HasMaxLength(Supplier.NoteMaxLength);
    }
}

internal sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> b)
    {
        b.ToTable("purchases", t => t.HasCheckConstraint("ck_purchases_total", "total >= 0 AND discount >= 0"));
        b.HasKey(p => p.Id);
        b.Property(p => p.Kind).Name();
        b.Property(p => p.Currency).Name(8);
        b.Property(p => p.SupplierBillNo).HasMaxLength(Purchase.SupplierBillNoMaxLength);
        b.Property(p => p.Note).HasMaxLength(Purchase.NoteMaxLength);
        b.Cancellable();
        b.HasOne(p => p.Supplier).WithMany().HasForeignKey(p => p.SupplierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Warehouse>().WithMany().HasForeignKey(p => p.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Section>().WithMany().HasForeignKey(p => p.SectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Purchase>().WithMany().HasForeignKey(p => p.ReturnOfId).OnDelete(DeleteBehavior.NoAction); // a data reset deletes both at once
        b.HasOne<StaffMember>().WithMany().HasForeignKey(p => p.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(p => p.Lines).WithOne().HasForeignKey(l => l.PurchaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(p => new { p.Kind, p.Number }).IsUnique().HasDatabaseName("ux_purchases_number");
        b.Requested("purchases");
        b.HasIndex(p => p.Date);
    }
}

internal sealed class PurchaseLineConfiguration : IEntityTypeConfiguration<PurchaseLine>
{
    public void Configure(EntityTypeBuilder<PurchaseLine> b)
    {
        b.ToTable("purchase_lines", t => t.HasCheckConstraint("ck_purchase_lines_quantity", "quantity > 0 AND unit_cost >= 0"));
        b.HasKey(l => l.Id);
        b.Property(l => l.Quantity).HasPrecision(14, QuantityRules.Decimals);
        b.Property(l => l.UnitCost).HasPrecision(16, 4);
        b.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PersonConfiguration : IEntityTypeConfiguration<Person>
{
    public void Configure(EntityTypeBuilder<Person> b)
    {
        b.ToTable("people");
        b.HasRowVersion();
        b.HasKey(p => p.Id);
        b.Property(p => p.Name).HasMaxLength(Person.NameMaxLength);
        b.Property(p => p.Phone).HasMaxLength(Person.PhoneMaxLength);
        b.Property(p => p.Note).HasMaxLength(Person.NoteMaxLength);
        b.Property(p => p.IsTrader).HasDefaultValue(false);
    }
}

internal sealed class DebtMovementConfiguration : IEntityTypeConfiguration<DebtMovement>
{
    public void Configure(EntityTypeBuilder<DebtMovement> b)
    {
        b.ToTable("debt_movements", t =>
        {
            t.HasCheckConstraint("ck_debt_movements_amount", "amount <> 0");
            t.HasCheckConstraint("ck_debt_movements_debtor", "(staff_id IS NULL) <> (person_id IS NULL)");
        });
        b.HasKey(d => d.Id);
        b.Property(d => d.Kind).Name();
        b.Property(d => d.Currency).Name(8);
        b.Property(d => d.Note).HasMaxLength(DebtMovement.NoteMaxLength);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(d => d.StaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(d => d.PersonId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(d => d.VoucherId);

        // A paid payroll takes a debt once per person and currency.
        b.HasIndex(d => new { d.PayrollRunId, d.StaffId, d.Currency }).IsUnique().HasDatabaseName("ux_debt_movements_payroll");
    }
}

internal sealed class PayrollDebtConfiguration : IEntityTypeConfiguration<PayrollDebt>
{
    public void Configure(EntityTypeBuilder<PayrollDebt> b)
    {
        b.ToTable("payroll_debts", t => t.HasCheckConstraint("ck_payroll_debts_amount", "amount >= 0"));
        b.HasKey(d => d.Id);
        b.Property(d => d.Currency).Name(8);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(d => d.StaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(d => new { d.Year, d.Month, d.StaffId }).IsUnique().HasDatabaseName("ux_payroll_debts_staff");
    }
}

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> b)
    {
        b.ToTable("refunds", t => t.HasCheckConstraint("ck_refunds_source", "(sale_id IS NULL) <> (subscription_id IS NULL)"));
        b.HasKey(r => r.Id);
        b.Property(r => r.Kind).Name();
        b.Property(r => r.Currency).Name(8);
        b.Property(r => r.Reason).HasMaxLength(CancelRules.ReasonMaxLength);
        b.HasOne<CashBox>().WithMany().HasForeignKey(r => r.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Sale>().WithMany().HasForeignKey(r => r.SaleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Subscription>().WithMany().HasForeignKey(r => r.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(r => r.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RefundId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(r => r.Number).IsUnique().HasDatabaseName("ux_refunds_number");
        b.Requested("refunds");
        b.HasIndex(r => r.Date);
    }
}

internal sealed class RefundLineConfiguration : IEntityTypeConfiguration<RefundLine>
{
    public void Configure(EntityTypeBuilder<RefundLine> b)
    {
        b.ToTable("refund_lines", t => t.HasCheckConstraint("ck_refund_lines_quantity", "quantity > 0"));
        b.HasKey(l => l.Id);
        b.HasOne<SaleLine>().WithMany().HasForeignKey(l => l.SaleLineId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

// The new columns of older tables. Whole numbers without a foreign key where the other table is not on every station that
// has the row (a cafeteria PC has no stock counts, for example).

internal sealed class SaleAccountingConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> b)
    {
        b.Property(s => s.DebtorName).HasMaxLength(Person.NameMaxLength);
        b.HasOne<Section>().WithMany().HasForeignKey(s => s.SectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashBox>().WithMany().HasForeignKey(s => s.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Warehouse>().WithMany().HasForeignKey(s => s.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(s => s.DebtorStaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Person>().WithMany().HasForeignKey(s => s.DebtorPersonId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ShiftAccountingConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> b)
    {
        b.HasOne<CashBox>().WithMany().HasForeignKey(s => s.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(s => s.HandedToId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PaymentMethodAccountingConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public void Configure(EntityTypeBuilder<PaymentMethod> b) =>
        b.HasOne<CashBox>().WithMany().HasForeignKey(m => m.CashBoxId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class StaffAccountingConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public void Configure(EntityTypeBuilder<StaffMember> b) =>
        b.HasOne<Section>().WithMany().HasForeignKey(s => s.SectionId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class ExpenseAccountingConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> b)
    {
        b.HasOne<Section>().WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CashBox>().WithMany().HasForeignKey(x => x.CashBoxId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Voucher>().WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PayrollLineAccountingConfiguration : IEntityTypeConfiguration<PayrollLine>
{
    public void Configure(EntityTypeBuilder<PayrollLine> b) =>
        b.HasOne<Section>().WithMany().HasForeignKey(l => l.SectionId).OnDelete(DeleteBehavior.Restrict);
}
