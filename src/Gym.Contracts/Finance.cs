namespace Gym.Contracts;

// Expenses and the profit report (H1). Admin only; never synced to the stations; never grantable to reception.

/// <summary>The seeded expense categories. Salaries is filled by the payroll; the manager adds more (no code).</summary>
public static class ExpenseCategoryCodes
{
    public const string Salaries = "salaries";
    public const string Wages = "wages";
    public const string Maintenance = "maintenance";
    public const string RawMaterials = "raw_materials";
    public const string Rent = "rent";
    public const string ElectricityFuel = "electricity_fuel";
    public const string Other = "other";

    public static IReadOnlyList<string> All { get; } = [Salaries, Wages, Maintenance, RawMaterials, Rent, ElectricityFuel, Other];
}

public sealed record ExpenseCategoryDto(int Id, string? Code, string NameEn, string NameAr, int SortOrder, bool IsActive)
{
    /// <summary>The Salaries category: its expenses come from the paid payrolls.</summary>
    public bool IsSalaries => Code == ExpenseCategoryCodes.Salaries;
}

public sealed record SaveExpenseCategoryRequest(string NameEn, string NameAr, int SortOrder = 0, bool IsActive = true);

/// <summary>
/// An expense on a day, in the input currency of its time. A paid payroll adds one Salaries expense
/// (<see cref="PayrollYear"/>, <see cref="PayrollMonth"/>): it changes only through the payroll (<c>expense_from_payroll</c>).
/// <see cref="ExchangeRate"/>: the rate of its day, kept with it, so its value in the reports never changes later.
/// </summary>
public sealed record ExpenseDto(
    long Id,
    int CategoryId,
    string CategoryNameEn,
    string CategoryNameAr,
    DateOnly Date,
    decimal Amount,
    Currency Currency,
    string? Note,
    string CreatedBy,
    DateTime CreatedAt,
    int? PayrollYear = null,
    int? PayrollMonth = null,
    int? PaymentMethodId = null,
    int? SectionId = null,
    int? CashBoxId = null,
    int? VoucherId = null,
    decimal? ExchangeRate = null)
{
    public bool IsFromPayroll => PayrollYear is not null;
}

/// <summary>
/// An expense in the input currency (more than 0); <see cref="PaymentMethodId"/> (H2): how it was paid (null: cash). A1:
/// <see cref="SectionId"/> (null: General) and <see cref="CashBoxId"/>, the box it was paid from (null: no box, nothing
/// moves). <see cref="Currency"/>: the currency really paid (null: the input currency).
/// </summary>
public sealed record SaveExpenseRequest(
    int CategoryId,
    DateOnly Date,
    decimal Amount,
    string? Note = null,
    int? PaymentMethodId = null,
    int? SectionId = null,
    int? CashBoxId = null,
    Currency? Currency = null);

public sealed record ExpenseCategoryTotalDto(int CategoryId, string NameEn, string NameAr, int Count, decimal Total);

/// <summary>A month of the profit report (in the report's currency).</summary>
public sealed record ProfitMonthDto(
    int Year, int Month, decimal Subscriptions, decimal PrivateTraining, decimal Cafeteria, decimal Expenses, decimal Purchases = 0, decimal Refunds = 0,
    decimal CashDifferences = 0)
{
    public decimal Revenue => Subscriptions + PrivateTraining + Cafeteria;

    public decimal Profit => Revenue - Purchases - Expenses + CashDifferences;
}

/// <summary>
/// Profit over local days (both ends included) = subscriptions + private training + cafeteria − expenses, in today's
/// input currency (amounts from before a currency switch converted like the other reports), with the expenses by
/// category and each month of the period. A1: also − <see cref="Purchases"/> (by bill date, paid or not, less the
/// returns). <see cref="Refunds"/> are already taken off the three revenue lines (on the refund day). For information,
/// never inside the profit: <see cref="StockValue"/> (the goods in stock now) and <see cref="RawMaterialsExpenses"/>
/// (expenses of that old category: warn that the same goods must not be entered as a purchase too).
/// <see cref="CashDifferences"/>: what the counts of the boxes found more (+) or less (−) than they should hold, on the day
/// of the count; what the first count of a box found is its opening balance, never a difference.
/// <see cref="Withdrawals"/>: what the management took for itself; it left the boxes and is shown under the profit, never in it.
/// </summary>
public sealed record ProfitReportDto(
    DateOnly From,
    DateOnly To,
    Currency Currency,
    decimal Subscriptions,
    decimal PrivateTraining,
    decimal Cafeteria,
    IReadOnlyList<ExpenseCategoryTotalDto> ExpensesByCategory,
    IReadOnlyList<ProfitMonthDto> ByMonth,
    decimal Purchases = 0,
    decimal Refunds = 0,
    decimal? StockValue = null,
    decimal RawMaterialsExpenses = 0,
    decimal CashDifferences = 0,
    decimal Withdrawals = 0)
{
    public decimal Revenue => Subscriptions + PrivateTraining + Cafeteria;

    public decimal Expenses => ExpensesByCategory.Sum(c => c.Total);

    public decimal Profit => Revenue - Purchases - Expenses + CashDifferences;
}
