using Gym.Infrastructure.Services;
using Gym.Infrastructure.Storage;
using Gym.Infrastructure.Sync;

namespace Gym.Infrastructure.Persistence;

/// <summary>
/// Applies the migrations (creating the database if needed) and adds the default plans and categories once. H2: encrypts
/// the fingerprint templates still stored plain (with the server's <paramref name="cipher"/>).
/// </summary>
public sealed class DatabaseInitializer(GymDbContext db, FingerprintCipher? cipher = null)
{
    /// <summary>The switch the integration tests turn on: the tests of the hidden gym parts need the gym's positions and shifts.</summary>
    public const string GymSeedsSwitch = "Gym.SeedGymParts";

    /// <summary>False (the product): a new database starts with the shop's positions, shifts, sections, boxes and warehouses.</summary>
    public bool SeedsGym { get; init; } = AppContext.TryGetSwitch(GymSeedsSwitch, out var on) && on;

    /// <summary>Deniz: a new database starts with the bakery's items (<see cref="BakeryItems"/>) and prices in Syrian pounds. On in the server; the tests bring their own items.</summary>
    public bool WithBakery { get; set; }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);
        await SeedDefaultsAsync(ct);
        await new FingerprintService(db, new GymClock(TimeProvider.System), cipher).EncryptStoredAsync(ct);
    }

    public async Task SeedDefaultsAsync(CancellationToken ct = default)
    {
        if (!await db.Plans.AnyAsync(ct))
        {
            db.Plans.AddRange(Plan.Defaults());
        }

        if (!await db.ProductCategories.AnyAsync(ct))
        {
            var categories = ProductCategory.Defaults();
            db.ProductCategories.AddRange(categories);
            if (WithBakery && !await db.Staff.AnyAsync(ct) && !await db.Products.AnyAsync(ct))
            {
                var settings = await db.Settings.FirstAsync(s => s.Id == GymSettings.SingletonId, ct);
                settings.InputCurrency = Currency.Syp;
                await db.SaveChangesAsync(ct);
                db.Products.AddRange(BakeryItems.Create(categories, settings.InputCurrency, DateTime.UtcNow));
                await db.SaveChangesAsync(ct);
            }
        }

        await SeedHrAsync(ct);
        await Gym.Infrastructure.Services.ListSeeds.SeedAsync(db, ct);
        await Gym.Infrastructure.Services.DocumentSeeds.SeedAsync(db, DateTime.UtcNow, ct);

        // The database's identity for the stations' copies (a restore gives it a new one: restore-backup.ps1).
        if (!await db.SyncMeta.AnyAsync(ct))
        {
            db.SyncMeta.Add(new SyncMeta { Id = SyncMeta.SingletonId, Epoch = Guid.NewGuid() });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// H1, once: the shop's 6 positions (the gym's 11 with <see cref="SeedsGym"/>) with their first terms (salary 0 until the owner gives the amounts; 208 hours, 260 for the
    /// workshop, 143 for the trainers; leave 14 days; multiplier 1), the existing staff mapped onto them by type, the work shifts and the
    /// expense categories.
    /// </summary>
    private async Task SeedHrAsync(CancellationToken ct)
    {
        if (!await db.Positions.AnyAsync(ct))
        {
            var positions = (SeedsGym ? Position.Defaults() : Position.ShopDefaults()).ToList();
            db.Positions.AddRange(positions);
            await db.SaveChangesAsync(ct);
            foreach (var position in positions)
            {
                db.PositionTerms.Add(new PositionTerms
                {
                    PositionId = position.Id,
                    EffectiveMonth = new DateOnly(2000, 1, 1),
                    MonthlySalary = 0m,
                    Currency = (await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct))?.InputCurrency ?? Currency.Usd,
                    MonthlyHours = position.ShiftGroup != ShiftGroup.Trainers ? HrDefaults.MonthlyHoursStaff
                        : SeedsGym ? HrDefaults.MonthlyHoursTrainers : HrDefaults.MonthlyHoursWorkshop,
                    OvertimeMultiplier = HrDefaults.OvertimeMultiplier,
                    AnnualLeaveDays = HrDefaults.AnnualLeaveDays,
                });
            }

            // Staff made inactive before H1 have no last day: their employment ends at their last sign-in (or when they were
            // added), so they do not count as absent in every later month.
            foreach (var gone in await db.Staff.Where(s => !s.IsActive && s.EndedOn == null).ToListAsync(ct))
            {
                gone.EndedOn = DateOnly.FromDateTime((gone.LastLoginAt ?? gone.CreatedAt).ToLocalTime());
            }

            // H2: the seeded positions' permissions (the Receptionist and the Cashier; the Administrator has everything).
            foreach (var position in positions)
            {
                foreach (var name in PermissionService.DefaultsFor(position.Code))
                {
                    db.PositionPermissions.Add(new PositionPermission { PositionId = position.Id, Name = name, GrantedAt = DateTime.UtcNow });
                }
            }

            var byCode = positions.Where(p => p.Code is not null).ToDictionary(p => p.Code!, p => p.Id);
            foreach (var staff in await db.Staff.Where(s => s.PositionId == null && s.Type != StaffType.Other).ToListAsync(ct))
            {
                staff.PositionId = byCode.TryGetValue(PositionCodes.ForStaffType(staff.Type), out var id) ? id : null;
            }

            if (!SeedsGym)
            {
                await NameShopAsync(ct);
            }
        }

        if (!await db.WorkShifts.AnyAsync(ct))
        {
            db.WorkShifts.AddRange(SeedsGym ? WorkShift.Defaults() : WorkShift.ShopDefaults());
        }

        if (!await db.ExpenseCategories.AnyAsync(ct))
        {
            db.ExpenseCategories.AddRange(ExpenseCategory.Defaults());
        }
    }

    /// <summary>
    /// Once, on a new database (with the positions): the copied migrations made the gym's name, sections, boxes and
    /// warehouses. The bar becomes the workshop with the raw materials' warehouse, the cafeteria the hall; the reception and
    /// the bar's warehouse stay, inactive. The codes stay, so every rule that uses them works as before.
    /// </summary>
    private async Task NameShopAsync(CancellationToken ct)
    {
        if (await db.Settings.FirstOrDefaultAsync(ct) is { GymName: GymSettings.ModelGymName } settings)
        {
            settings.GymName = GymSettings.DefaultGymName;
        }

        foreach (var section in await db.Sections.ToListAsync(ct))
        {
            switch (section.Id)
            {
                case AccountingIds.ReceptionSection:
                    section.IsActive = false;
                    break;
                case AccountingIds.BarSection:
                    (section.NameEn, section.NameAr, section.WarehouseId) = ("Workshop", "المعمل", AccountingIds.MainWarehouse);
                    break;
                case AccountingIds.CafeteriaSection:
                    (section.NameEn, section.NameAr) = ("Hall", "الصالة");
                    break;
            }
        }

        foreach (var box in await db.CashBoxes.ToListAsync(ct))
        {
            switch (box.Id)
            {
                case AccountingIds.ReceptionBox:
                    box.IsActive = false;
                    break;
                case AccountingIds.BarBox:
                    (box.NameEn, box.NameAr) = ("Workshop box", "صندوق المعمل");
                    break;
                case AccountingIds.CafeteriaBox:
                    (box.NameEn, box.NameAr) = ("Hall box", "صندوق الصالة");
                    break;
            }
        }

        foreach (var warehouse in await db.Warehouses.ToListAsync(ct))
        {
            switch (warehouse.Id)
            {
                case AccountingIds.MainWarehouse:
                    (warehouse.NameEn, warehouse.NameAr) = ("Main warehouse (raw materials)", "المستودع الرئيسي (مواد أولية)");
                    break;
                case AccountingIds.BarWarehouse:
                    warehouse.IsActive = false;
                    break;
                case AccountingIds.CafeteriaWarehouse:
                    (warehouse.NameEn, warehouse.NameAr) = ("Shop warehouse", "مستودع المحل");
                    break;
            }
        }
    }
}
