using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gym.Infrastructure.Persistence.Configurations;

internal sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> b)
    {
        b.ToTable("product_categories");
        b.HasRowVersion();
        b.HasKey(c => c.Id);
        b.Property(c => c.NameEn).HasMaxLength(ProductCategory.NameMaxLength);
        b.Property(c => c.NameAr).HasMaxLength(ProductCategory.NameMaxLength);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("products", t =>
        {
            t.HasCheckConstraint("ck_products_price", "price >= 0");
            t.HasCheckConstraint("ck_products_min_stock", "min_stock >= 0");
        });
        b.HasRowVersion();
        b.HasKey(p => p.Id);
        b.Property(p => p.NameEn).HasMaxLength(Product.NameMaxLength);
        b.Property(p => p.NameAr).HasMaxLength(Product.NameMaxLength);
        b.Property(p => p.Barcode).HasMaxLength(Product.BarcodeMaxLength);
        b.Property(p => p.Icon).HasMaxLength(Product.IconMaxLength);
        b.HasIndex(p => p.Barcode).IsUnique().HasDatabaseName("ux_products_barcode");
        b.Property(p => p.MinStock).HasPrecision(14, QuantityRules.Decimals);
        b.Property(p => p.Unit).HasConversion<string>().HasMaxLength(16).HasDefaultValue(ProductUnit.Piece).HasSentinel((ProductUnit)(-1));
        b.Property(p => p.IsForSale).HasDefaultValue(true);
        b.Property(p => p.TracksStock).HasDefaultValue(true);
        b.Property(p => p.PriceCurrency).HasConversion<string>().HasMaxLength(8).HasDefaultValue(Currency.Usd).HasSentinel((Currency)(-1));
        b.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductOptionConfiguration : IEntityTypeConfiguration<ProductOption>
{
    public void Configure(EntityTypeBuilder<ProductOption> b)
    {
        b.ToTable("product_options", t => t.HasCheckConstraint("ck_product_options_values", "quantity > 0 AND price >= 0 AND wholesale_price >= 0"));
        b.HasRowVersion();
        b.HasKey(o => o.Id);
        b.Property(o => o.NameEn).HasMaxLength(ProductOption.NameMaxLength);
        b.Property(o => o.NameAr).HasMaxLength(ProductOption.NameMaxLength);
        b.Property(o => o.Kind).Name(16);
        b.Property(o => o.Quantity).HasPrecision(14, QuantityRules.Decimals);
        b.HasOne(o => o.Product).WithMany(p => p.Options).HasForeignKey(o => o.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("stock_movements", t => t.HasCheckConstraint("ck_stock_movements_quantity", "quantity <> 0"));
        b.HasRowVersion();
        b.HasKey(m => m.Id);
        b.Property(m => m.Type).HasConversion<string>().HasMaxLength(32);
        b.Property(m => m.Note).HasMaxLength(StockMovement.NoteMaxLength);
        b.HasOne(m => m.Product).WithMany(p => p.Movements).HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(m => m.Sale).WithMany().HasForeignKey(m => m.SaleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(m => m.Staff).WithMany().HasForeignKey(m => m.StaffId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(m => m.At);
        b.Property(m => m.Quantity).HasPrecision(14, QuantityRules.Decimals);
        b.Property(m => m.WarehouseId).HasDefaultValue(AccountingIds.CafeteriaWarehouse);
        b.HasOne<Warehouse>().WithMany().HasForeignKey(m => m.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> b)
    {
        b.ToTable("sales", t => t.HasCheckConstraint("ck_sales_total", "total >= 0"));
        b.HasRowVersion();
        b.HasKey(s => s.Id);
        b.Property(s => s.Number).HasDefaultValueSql($"nextval('{GymDbContext.SaleNumberSequence}')");
        b.HasIndex(s => s.Number).IsUnique().HasDatabaseName("ux_sales_number");
        b.Property(s => s.LocalNumber).HasMaxLength(Sale.LocalNumberMaxLength);
        b.HasIndex(s => s.LocalNumber);
        b.Property(s => s.Station).HasMaxLength(CheckIn.StationMaxLength);
        b.Property(s => s.Currency).HasConversion<string>().HasMaxLength(8).HasDefaultValue(Currency.Usd).HasSentinel((Currency)(-1));
        b.Property(s => s.PriceCurrency).HasConversion<string>().HasMaxLength(8).HasDefaultValue(Currency.Usd).HasSentinel((Currency)(-1));
        b.HasOne(s => s.Cashier).WithMany().HasForeignKey(s => s.CashierId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(s => s.Shift).WithMany().HasForeignKey(s => s.ShiftId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(s => s.Lines).WithOne(l => l.Sale).HasForeignKey(l => l.SaleId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(s => s.At);
    }
}

internal sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> b)
    {
        b.ToTable("sale_lines", t =>
        {
            t.HasCheckConstraint("ck_sale_lines_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_sale_lines_pack_quantity", "pack_quantity >= 0");
        });
        b.HasRowVersion();
        b.HasKey(l => l.Id);
        b.Property(l => l.OptionName).HasMaxLength(SellingRules.OptionTextMaxLength);
        b.Property(l => l.PackQuantity).HasPrecision(14, QuantityRules.Decimals).HasDefaultValue(1m).HasSentinel(-1m);
        b.Property(l => l.Unrecorded).HasPrecision(14, QuantityRules.Decimals).HasDefaultValue(0m);
        b.HasOne(l => l.Option).WithMany().HasForeignKey(l => l.OptionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CakeOrderConfiguration : IEntityTypeConfiguration<CakeOrder>
{
    public void Configure(EntityTypeBuilder<CakeOrder> b)
    {
        b.ToTable("cake_orders", t => t.HasCheckConstraint("ck_cake_orders_amounts", "price >= 0 AND deposit >= 0 AND pack_quantity >= 0"));
        b.HasKey(o => o.Id);
        b.Property(o => o.CustomerName).HasMaxLength(Person.NameMaxLength);
        b.Property(o => o.Phone).HasMaxLength(CakeOrder.PhoneMaxLength);
        b.Property(o => o.OptionName).HasMaxLength(SellingRules.OptionTextMaxLength);
        b.Property(o => o.CakeText).HasMaxLength(CakeOrder.TextMaxLength);
        b.Property(o => o.Note).HasMaxLength(CakeOrder.NoteMaxLength);
        b.Property(o => o.CancelReason).HasMaxLength(CancelRules.ReasonMaxLength);
        b.Property(o => o.PackQuantity).HasPrecision(14, QuantityRules.Decimals);
        b.Property(o => o.PriceCurrency).Name(8);
        b.Property(o => o.State).Name(16);
        b.HasOne(o => o.Person).WithMany().HasForeignKey(o => o.PersonId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(o => o.Product).WithMany().HasForeignKey(o => o.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(o => o.Option).WithMany().HasForeignKey(o => o.OptionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Voucher>().WithMany().HasForeignKey(o => o.DepositVoucherId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Voucher>().WithMany().HasForeignKey(o => o.PaybackVoucherId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Sale>().WithMany().HasForeignKey(o => o.SaleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(o => o.CreatedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<StaffMember>().WithMany().HasForeignKey(o => o.ClosedById).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(o => o.Number).IsUnique().HasDatabaseName("ux_cake_orders_number");
        b.HasIndex(o => o.DueAt);
        b.Requested("cake_orders");
    }
}

internal sealed class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> b)
    {
        b.ToTable("shifts");
        b.HasRowVersion();
        b.HasKey(s => s.Id);
        b.Property(s => s.Station).HasMaxLength(CheckIn.StationMaxLength);
        b.Property(s => s.Note).HasMaxLength(Shift.NoteMaxLength);
        b.Property(s => s.CashCurrency).HasConversion<string>().HasMaxLength(8).HasDefaultValue(Currency.Usd).HasSentinel((Currency)(-1));
        b.HasOne(s => s.Cashier).WithMany().HasForeignKey(s => s.CashierId).OnDelete(DeleteBehavior.Restrict);

        // One open shift per cashier and box (A1: a person can work on two drawers).
        b.HasIndex(s => new { s.CashierId, s.CashBoxId }).IsUnique().HasFilter("closed_at IS NULL").HasDatabaseName("ux_shifts_open_per_cashier_box");
        b.HasIndex(s => s.OpenedAt);
    }
}
