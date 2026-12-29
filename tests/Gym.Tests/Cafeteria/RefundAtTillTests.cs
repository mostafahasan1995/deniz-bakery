using Gym.Cafeteria;
using Gym.Cafeteria.Pages;
using Gym.Cafeteria.Receipts;
using Gym.Client;
using Gym.Client.Sample;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Station;

namespace Gym.Tests.Cafeteria;

/// <summary>A2: the refund at the till, for an employee the manager allows it.</summary>
public sealed class RefundAtTillTests
{
    private static readonly RefundableLine Water = new(1, "Water", "ماء", 3, 2);
    private static readonly RefundableLine Coffee = new(2, "Coffee", "قهوة", 1, 1);

    private static ReceiptDto Sale(long number = 70, string? debtor = null) => new(
        7, number, new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc), "Till", 1, "Hiba", 3,
        [new ReceiptLineDto(1, "Water", "ماء", 3, 1m, 3m), new ReceiptLineDto(2, "Coffee", "قهوة", 1, 3m, 3m)],
        6m, null, null, Currency.Usd, 6m, DebtorName: debtor);

    [Fact]
    public void The_button_needs_the_permission_and_a_sale_the_server_knows()
    {
        var without = PermissionRules.Effective(null, [PermissionNames.CafeteriaSell], []);
        var with = PermissionRules.Effective(null, [PermissionNames.CafeteriaSell, PermissionNames.CafeteriaRefund], []);

        Assert.False(CafeteriaPermissions.CanRefund(without, Sale()));
        Assert.True(CafeteriaPermissions.CanRefund(with, Sale()));
        Assert.False(CafeteriaPermissions.CanRefund(with, Sale(number: 0))); // made offline, not sent yet
        Assert.False(CafeteriaPermissions.CanRefund(with, null));
    }

    [Fact]
    public void The_request_never_names_a_box_and_says_it_is_from_the_till()
    {
        var id = Guid.NewGuid();
        var request = SaleRefunds.AtTill([new(Water, "٢", true), new(Coffee, "", false)], " Cold ", id).Request!;

        Assert.True(request.AtTill);
        Assert.Null(request.CashBoxId);
        Assert.Equal(("Cold", id), (request.Reason, request.RequestId));
        Assert.Equal([new RefundSaleLineRequest(1, 2, true)], request.Lines!);
    }

    [Fact]
    public void The_form_says_what_is_missing()
    {
        var empty = SaleRefunds.AtTill([new(Water, "", false)], " ", Guid.NewGuid());
        Assert.Null(empty.Request);
        Assert.Equal(RefundText.ChooseItems, empty.LinesError);
        Assert.True(empty.ReasonMissing);
        Assert.Equal(RefundText.UpToLeft, SaleRefunds.AtTill([new(Water, "3", false)], "Cold", Guid.NewGuid()).LinesError);
        Assert.Equal(RefundText.UpToLeft, SaleRefunds.AtTill([new(Water, "-1", false)], "Cold", Guid.NewGuid()).LinesError);
    }

    [Theory]
    [InlineData(AppLanguage.Arabic)]
    [InlineData(AppLanguage.English)]
    public void The_refusals_of_the_server_are_said_in_plain_words(AppLanguage language)
    {
        string Of(string code) => RefundAtTillDialog.Describe(new GymApiException(System.Net.HttpStatusCode.Conflict, code, "raw"), language);

        Assert.Equal(RefundText.NoOpenShift.For(language), Of("no_open_shift"));
        Assert.Equal(RefundText.NotOwnBox.For(language), Of("not_own_box"));
        Assert.Equal(RefundText.Invalid.For(language), Of("invalid_refund"));
        Assert.Equal(RefundText.NeedsServer.For(language), Of("offline"));
        Assert.Equal(RefundText.NeedsServer.For(language), RefundAtTillDialog.Describe(new System.Net.Http.HttpRequestException("x"), language));
    }

    [Fact]
    public void The_receipt_names_the_employee_and_an_on_account_sale_the_debtor()
    {
        var refund = new RefundDto(
            5, 12, RefundKind.Sale, new DateOnly(2026, 12, 20), DateTime.UtcNow, Currency.Usd, 2m, null, "Cold", "Hiba", 4, SaleId: 7,
            Lines: [new RefundLineDto(1, "Water", "ماء", 2, 2m, true)]);
        var rows = ReceiptLayout.ForRefund(refund, Sale(), "Till", AppLanguage.English).Rows;

        Assert.Contains(new ReceiptRow(ReceiptRowKind.Info, RefundText.By.En, "Hiba"), rows);
        Assert.Contains(new ReceiptRow(ReceiptRowKind.Info, RefundText.Number.En, "12"), rows);
        Assert.Contains(new ReceiptRow(ReceiptRowKind.Total, RefundText.GivenBack.En, "$2.00"), rows);
        Assert.Contains(rows, r => r.Kind == ReceiptRowKind.ItemDetail && r.Text.Contains(RefundText.Damaged.En, StringComparison.Ordinal));

        var debt = ReceiptLayout.ForRefund(refund with { OnAccount = true, CashBoxId = null }, Sale(debtor: "Sami"), "Till", AppLanguage.English).Rows;
        Assert.Contains(new ReceiptRow(ReceiptRowKind.Total, RefundText.OffTheDebt.En, "$2.00"), debt);
        Assert.Contains(debt, r => r.Value == "Sami");
    }

    [Fact]
    public async Task The_money_leaves_the_shifts_box_and_shows_in_the_shift()
    {
        // The sample's shift opens at 08:00: before that hour it is still the shift of the day before.
        var today = DateOnly.FromDateTime(DateTime.Now.AddHours(-9));
        var api = new SampleGymApi(today);
        await CafeteriaApp.Definition.SampleSetup!(api);
        await api.LoginAsync(SampleGymApi.UsernameFor(StaffRole.Cashier), SampleGymApi.SamplePassword);
        var shift = (await api.GetCurrentShiftAsync())!;
        var before = await api.GetShiftSummaryAsync(shift.Id);
        var sale = await api.GetSaleAsync((await api.GetSalesAsync(today.AddDays(-7), today)).First(s => !s.IsOnAccount).Id);
        var line = SaleRefunds.Lines(sale, await api.GetSaleRefundsAsync(sale.Id)).First(l => l.Left > 0);

        var refund = (await api.RefundSaleAsync(sale.Id, SaleRefunds.AtTill([new(line, "1", false)], "Cold", Guid.NewGuid()).Request!)).Item;

        var after = await api.GetShiftSummaryAsync(shift.Id);
        var given = CurrencyAmounts.Of(refund.Currency, refund.Amount);
        Assert.Equal(before.Cash!.Expected.Minus(given), after.Cash!.Expected);
        Assert.Equal((ShiftDesk.Refunded(before) ?? CurrencyAmounts.Zero).Plus(given), ShiftDesk.Refunded(after));
        Assert.Contains(ReceiptLayout.ForShift(after, AppLanguage.English, DateTime.UtcNow).Rows, r => r.Text == RefundText.Refunds.En);
    }
}
