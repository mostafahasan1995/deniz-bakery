using Gym.Contracts;
using Gym.Domain;

namespace Gym.Client.Sample;

/// <summary>
/// The accounting sample (A1): three sections, five boxes with the money of the sample's sales and payments, transfers,
/// vouchers of every kind, suppliers with paid, part paid and unpaid bills, raw materials in the main warehouse, staff
/// and other people who owe money, a refund of each kind, handovers, the boxes emptied once (A2) and a closed month.
/// </summary>
public sealed partial class SampleGymApi
{
    private const int CafeteriaWarehouseId = 3;

    private void SeedAccounting()
    {
        var admin = staff[0];
        var reception = staff[1];
        var cashier = staff.First(s => s.Role == StaffRole.Cashier);
        SeedPlaces(cashier, reception);
        SeedMoney(admin);
        SeedGoods(admin, cashier);
        SeedDebts(admin, cashier);

        // Refunds: yesterday, a sale with one item thrown away and part of a membership.
        var yesterday = Today.AddDays(-1);
        var refunded = sales.Where(s => LocalDay(s.At) == yesterday && s.CashBoxId == BoxCalled(AccountingCodes.Cafeteria).Id && !s.IsOnAccount).OrderBy(s => s.Id).FirstOrDefault();
        if (refunded is not null)
        {
            AddSaleRefund(refunded.Id, new RefundSaleRequest("المنتج منتهي الصلاحية", [new RefundSaleLineRequest(refunded.Lines[0].ProductId, 1, Waste: true)]), At(yesterday, 21, 0), cashier);
        }

        if (!shop)
        {
            var member = members.First(m => m.MemberNo == 231);
            var membership = subscriptions.Last(s => s.MemberId == member.Id && s.Kind == SubscriptionKind.Membership);
            AddSubscriptionRefund(membership.Id, new RefundSubscriptionRequest("سفر المشترك", 5m, Currency.Usd, BoxCalled(AccountingCodes.Reception).Id), At(yesterday, 18, 30), admin);
        }

        SeedShiftCounts(admin);
        SeedCollections(admin);

        var closed = FirstOfMonth(Today).AddMonths(-3);
        monthCloses.Add(new MonthCloseDto(closed.Year, closed.Month, true, At(FirstOfMonth(Today).AddMonths(-2).AddDays(4), 13, 0), admin.FullName, "تمت المراجعة"));
        var reopened = closed.AddMonths(-1);
        monthCloses.Add(new MonthCloseDto(
            reopened.Year, reopened.Month, false, At(closed.AddDays(5), 13, 0), admin.FullName, "فاتورة ناقصة", At(closed.AddDays(6), 10, 0), admin.FullName));
    }

    private void SeedPlaces(StaffDto cashier, StaffDto reception)
    {
        sections.AddRange(
        [
            new(1, AccountingCodes.Reception, "Reception", "الاستقبال", null, 1, !shop),
            new(2, AccountingCodes.Bar, shop ? "Workshop" : "Bar", shop ? "المعمل" : "البار", shop ? 1 : 2, 2, true),
            new(3, AccountingCodes.Cafeteria, shop ? "Hall" : "Cafeteria", shop ? "الصالة" : "الكافتيريا", CafeteriaWarehouseId, 3, true),
        ]);
        boxes.AddRange(
        [
            new BoxRow { Id = 1, Code = AccountingCodes.Main, NameEn = "Main box", NameAr = "الصندوق الرئيسي", HolderId = staff[0].Id },
            new BoxRow { Id = 2, Code = AccountingCodes.Reception, NameEn = "Reception box", NameAr = "صندوق الاستقبال", SectionId = 1, HolderId = shop ? null : reception.Id, IsActive = !shop },
            new BoxRow { Id = 3, Code = AccountingCodes.Bar, NameEn = shop ? "Workshop box" : "Bar box", NameAr = shop ? "صندوق المعمل" : "صندوق البار", SectionId = 2, HolderId = shop ? 10 : null },
            new BoxRow { Id = 4, Code = AccountingCodes.Cafeteria, NameEn = shop ? "Hall box" : "Cafeteria box", NameAr = shop ? "صندوق الصالة" : "صندوق الكافتيريا", SectionId = 3, HolderId = cashier.Id },
            new BoxRow { Id = 5, Code = AccountingCodes.Bank, NameEn = "Bank", NameAr = "البنك", Kind = CashBoxKind.Bank },
        ]);

        foreach (var person in staff.Where(s => s.Role is StaffRole.Reception or StaffRole.Cashier).ToList())
        {
            Replace(person, person with { SectionId = person.Role == StaffRole.Reception ? 1 : 3 });
        }

        if (shop)
        {
            // The staff on the workshop's shift are the workshop's, the others the hall's.
            foreach (var person in staff.Where(s => s.Role != StaffRole.Admin && s.Deleted is null).ToList())
            {
                Replace(person, person with { SectionId = employees.GetValueOrDefault(person.Id)?.ShiftId == 1 ? 2 : 3 });
            }
        }

        foreach (var (month, payroll) in paidPayrolls.ToList())
        {
            paidPayrolls[month] = payroll with { Lines = payroll.Lines.Select(l => l with { SectionId = Staff(l.StaffId).SectionId }).ToList() };
        }
    }

    /// <summary>Opening balances two weeks ago, then the sample's own sales, payments and expenses since, shift by shift.</summary>
    private void SeedMoney(StaffDto admin)
    {
        var start = Today.AddDays(-14);
        var (main, front, bar, cafeteria, bank) = (1, 2, 3, 4, 5);
        Opening(main, 1_850m, 14_500_000m);
        if (!shop)
        {
            Opening(front, 40m, 350_000m);
        }

        Opening(bar, 30m, 150_000m);
        Opening(cafeteria, 20m, 0m);
        Opening(bank, 640m, 0m);

        for (var i = 0; i < shifts.Count; i++)
        {
            shifts[i] = shifts[i] with { CashBoxId = cafeteria, Opening = CurrencyAmounts.Of(shifts[i].CashCurrency, shifts[i].OpeningCash) };
        }

        for (var i = 0; i < sales.Count; i++)
        {
            sales[i] = sales[i] with { SectionId = 3, WarehouseId = CafeteriaWarehouseId, CashBoxId = BoxForPayment(sales[i].PaymentMethodId, cafeteria) };
            RecordCash(sales[i], Staff(sales[i].CashierId));
        }

        foreach (var payment in subscriptions.Where(s => LocalDay(s.CreatedAt) >= start).OrderBy(s => s.CreatedAt))
        {
            RecordCash(payment, Staff(payment.CreatedById));
        }

        for (var i = 0; i < expenses.Count; i++)
        {
            if (!expenses[i].IsFromPayroll && expenses[i].Date >= start)
            {
                expenses[i] = expenses[i] with { CashBoxId = main };
                RecordCash(expenses[i]);
            }
        }

        AddVoucher(new CreateVoucherRequest(VoucherPurpose.ManagementWithdrawal, main, Currency.Usd, 300m, Today.AddDays(-6), "الإدارة", "سحب إداري"), At(Today.AddDays(-6), 13, 0), admin);
        AddVoucher(new CreateVoucherRequest(VoucherPurpose.ManagementDeposit, main, Currency.Syp, 2_000_000m, Today.AddDays(-4), "الإدارة", "تغذية الصندوق"), At(Today.AddDays(-4), 11, 0), admin);
        AddVoucher(new CreateVoucherRequest(VoucherPurpose.OtherReceipt, main, Currency.Usd, 25m, Today.AddDays(-3), "شركة الإعلانات", "أجرة لوحة إعلانية"), At(Today.AddDays(-3), 12, 0), admin);
        var mistake = AddVoucher(
            new CreateVoucherRequest(VoucherPurpose.OtherPayment, main, Currency.Usd, 40m, Today.AddDays(-2), "صيانة", "مدخل بالخطأ"), At(Today.AddDays(-2), 12, 0), admin);
        ReverseAll(m => m.VoucherId == mistake.Id, "أُدخل مرتين", onItsDay: true);
        vouchers[vouchers.IndexOf(mistake)] = mistake with { Cancelled = new CancelledDto(At(Today.AddDays(-2), 12, 20), admin.FullName, "أُدخل مرتين") };

        void Opening(int box, decimal usd, decimal syp)
        {
            var at = At(start, 8, 0);
            if (usd != 0)
            {
                Move(box, start, at, CashMovementType.OpeningBalance, Currency.Usd, usd, "رصيد افتتاحي", admin);
            }

            if (syp != 0)
            {
                Move(box, start, at, CashMovementType.OpeningBalance, Currency.Syp, syp, "رصيد افتتاحي", admin);
            }
        }
    }

    /// <summary>
    /// Each evening the takings above $20 went to the main box by hand, then the box was counted per currency (one evening
    /// $2 short) and handed to the other cashier, who started with what was counted.
    /// </summary>
    private void SeedShiftCounts(StaffDto admin)
    {
        var (main, cafeteria) = (1, 4);
        var cashiers = staff.Where(s => s.Role == StaffRole.Cashier && s.IsActive).ToList();
        for (var i = 0; i < shifts.Count; i++)
        {
            if (shifts[i].ClosedAt is not { } closedAt)
            {
                continue;
            }

            var evening = LocalDay(closedAt);
            var takings = Summary(shifts[i]).Cash!.Expected;
            if (takings.Syp > 0)
            {
                Transfer(new CreateCashTransferRequest(cafeteria, main, Currency.Syp, takings.Syp, evening, "تسليم الغلة"), At(evening, 21, 50), admin);
            }

            if (takings.Usd > 20m)
            {
                Transfer(new CreateCashTransferRequest(cafeteria, main, Currency.Usd, takings.Usd - 20m, evening, "تسليم الغلة"), At(evening, 21, 52), admin);
            }

            var before = Summary(shifts[i]);
            var missing = i == 2 ? 2m : 0m;
            var counted = before.Cash!.Expected.Minus(new CurrencyAmounts(missing));
            if (missing > 0)
            {
                Move(cafeteria, evening, closedAt, CashMovementType.CountDifference, Currency.Usd, -missing, null, Staff(shifts[i].CashierId), shifts[i].Id);
            }

            var next = cashiers.First(c => c.Id != shifts[i].CashierId || cashiers.Count == 1);
            shifts[i] = shifts[i] with
            {
                Counted = counted, ClosingCash = before.ExpectedCash - missing, HandedToId = next.Id, HandedTo = next.FullName,
                StockCountId = i % 3 == 0 ? stockCounts.FirstOrDefault(c => c.Status == StockCountStatus.Applied)?.Id : null,
            };
            if (i + 1 < shifts.Count)
            {
                shifts[i + 1] = shifts[i + 1] with { Opening = counted, OpeningCash = WorthOf(counted) };
            }
        }
    }

    private void SeedGoods(StaffDto admin, StaffDto cashier)
    {
        // Raw materials are never sold; the hot coffee is made to order, so it has no stock.
        (int Id, string En, string Ar, int Category, ProductUnit Unit, decimal Min)[] raw =
        [
            (101, "Milk", "حليب", 1, ProductUnit.Litre, 10m),
            (102, "Coffee beans", "بن", 1, ProductUnit.Kilogram, 2m),
            (103, "Ghee", "سمنة", 3, ProductUnit.Kilogram, 1m),
            (104, "Hookah tobacco", "معسل", 3, ProductUnit.Kilogram, 0.5m),
        ];
        products.AddRange(raw.Select(r => new ProductRow
        {
            Id = r.Id, NameEn = r.En, NameAr = r.Ar, CategoryId = r.Category, Unit = r.Unit, MinStock = r.Min, IsForSale = false,
        }));
        products.Add(new ProductRow { Id = 105, NameEn = "Hot coffee", NameAr = "قهوة ساخنة", CategoryId = 1, Price = 1.00m, TracksStock = false });

        foreach (var (product, cost) in new[] { (1, 0.12m), (3, 0.95m), (4, 0.60m), (6, 1.40m), (7, 1.10m), (9, 1.05m), (13, 29m), (14, 16m), (105, 0.20m) })
        {
            productCosts[product] = cost;
        }

        var created = At(Today.AddDays(-60), 10, 0);
        suppliers.AddRange(
        [
            new SupplierRow { Id = 1, Name = "شركة الشام للمواد الغذائية", Phone = "0900000001", Note = "التوريد كل أحد", CreatedAt = created, Opening = new CurrencyAmounts(0, 1_200_000m) },
            new SupplierRow { Id = 2, Name = "مستودع البركة", Phone = "0900000002", CreatedAt = created },
            new SupplierRow { Id = 3, Name = "Power Supplements", Phone = "0900000003", CreatedAt = created, Opening = new CurrencyAmounts(150m) },
            new SupplierRow { Id = 4, Name = "مورد قديم", IsActive = false, CreatedAt = created },
        ]);

        // The owner's example: a bill of 3,000,000 with 2,000,000 paid.
        var milk = Buy(1, Currency.Syp, 1, [new(101, 60m, 15_000m), new(102, 12.5m, 140_000m), new(103, 5m, 70_000m)], -9, 3, "A-1180", 0, "مواد أولية");
        Pay(milk, 1, Currency.Syp, 1_500_000m, -9);
        Pay(milk, 1, Currency.Syp, 500_000m, -4);
        var tobacco = Buy(2, Currency.Usd, shop ? 1 : 2, [new(104, 6.75m, 12m)], -8, 2, "552", 1m, null);
        Pay(tobacco, 1, Currency.Usd, 80m, -8);
        var stock = Buy(1, Currency.Syp, 1, [new(101, 24m, 15_500m)], -3, null, "A-1204", 0, "للمستودع الرئيسي");
        AddPurchase(PurchaseKind.Return, 1, Currency.Syp, 1, [new(101, 4m, 15_500m)], Today.AddDays(-2), null, null, 0, "عبوات تالفة", stock.Id, At(Today.AddDays(-2), 11, 0), admin);

        AddStockDocument(
            StockDocumentKind.Transfer, 1, CafeteriaWarehouseId, [new(101, 20m), new(102, 3.25m), new(103, 1.5m)], Today.AddDays(-7), "حاجة الأسبوع", admin.Id, cashier.Id,
            At(Today.AddDays(-7), 9, 30), admin);
        AddStockDocument(StockDocumentKind.Transfer, 1, shop ? CafeteriaWarehouseId : 2, [new(102, 1m)], Today.AddDays(-5), null, admin.Id, cashier.Id, At(Today.AddDays(-5), 9, 30), admin);
        AddStockDocument(StockDocumentKind.Issue, CafeteriaWarehouseId, null, [new(101, 6m), new(102, 0.75m)], Today.AddDays(-4), "استهلاك تحضير القهوة", null, null, At(Today.AddDays(-4), 22, 0), cashier);
        AddStockDocument(StockDocumentKind.Waste, CafeteriaWarehouseId, null, [new(101, 1.5m)], Today.AddDays(-1), "حليب فاسد", null, null, At(Today.AddDays(-1), 22, 0), cashier);

        PurchaseRow Buy(int supplier, Currency currency, int warehouse, PurchaseLineRequest[] lines, int day, int? section, string number, decimal discount, string? note) =>
            AddPurchase(PurchaseKind.Bill, supplier, currency, warehouse, lines, Today.AddDays(day), section, number, discount, note, null, At(Today.AddDays(day), 10, 15), admin);

        void Pay(PurchaseRow bill, int box, Currency currency, decimal amount, int day) =>
            AddVoucher(
                new CreateVoucherRequest(VoucherPurpose.SupplierPayment, box, currency, amount, Today.AddDays(day), BillId: bill.Id, Reason: "دفعة من الفاتورة"),
                At(Today.AddDays(day), 10, 30), admin);
    }

    /// <summary>A coach with an advance and coffee on account, a neighbour who pays in parts.</summary>
    private void SeedDebts(StaffDto admin, StaffDto cashier)
    {
        people.AddRange(
        [
            new(1, "أبو سامر (محل الجوار)", "0900000011", null, true),
            new(2, shop ? "مطعم الزاوية" : "كابتن رامي (مدرب زائر)", "0900000012", "يدفع آخر الشهر", true),
        ]);
        OnAccount(6, null, Today.AddDays(-5), [(9, 2), (105, 3)]);
        OnAccount(null, 1, Today.AddDays(-4), [(105, 4), (10, 1)]);
        OnAccount(null, 2, Today.AddDays(-1), [(1, 4), (105, 2)]);
        AddVoucher(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, 1, Currency.Usd, 60m, Today.AddDays(-6), StaffId: 6, Reason: "سلفة على الراتب"), At(Today.AddDays(-6), 16, 0), admin);
        AddVoucher(new CreateVoucherRequest(VoucherPurpose.StaffAdvance, 1, Currency.Syp, 300_000m, Today.AddDays(-3), StaffId: 11, Reason: "سلفة"), At(Today.AddDays(-3), 16, 0), admin);
        AddVoucher(new CreateVoucherRequest(VoucherPurpose.DebtPayment, 4, Currency.Usd, 2m, Today.AddDays(-2), PersonId: 1, Reason: "دفعة من الحساب"), At(Today.AddDays(-2), 17, 0), cashier);

        void OnAccount(int? staffId, int? personId, DateOnly day, (int Product, int Quantity)[] lines)
        {
            var shift = shifts.First(s => LocalDay(s.OpenedAt) == day);
            var sale = AddSale(
                Staff(shift.CashierId), shift, shift.Station, At(day, 16, 20), lines.Select(l => (Product(l.Product), l.Quantity)).ToList(), null, null, null, CafeteriaWarehouseId);
            sales[^1] = sale = sale with
            {
                SectionId = 3, WarehouseId = CafeteriaWarehouseId, DebtorStaffId = staffId, DebtorPersonId = personId,
                DebtorName = staffId is { } id ? StaffName(id) : Person(personId!.Value).Name,
            };
            RecordDebt(sale);
        }
    }
}
