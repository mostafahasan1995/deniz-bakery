namespace Gym.Contracts;

// Penalties, one-off bonuses and deductions, and the monthly payroll (H1). Admin only; never synced to the stations.

/// <summary>
/// One step of the penalties ladder. A deduction has an amount or a number of days (<see cref="DeductionValue"/>: what it
/// takes off the payroll of the month of <see cref="Date"/>, days × the day's pay).
/// </summary>
public sealed record PenaltyDto(
    int Id,
    int StaffId,
    string StaffName,
    PenaltyStep Step,
    DateOnly Date,
    string Reason,
    decimal? DeductionAmount,
    decimal? DeductionDays,
    decimal DeductionValue,
    Currency Currency,
    string CreatedBy,
    DateTime CreatedAt);

/// <summary>
/// Records a step the manager decided (any step; the suggestion is only a suggestion). A deduction needs an amount (in
/// the input currency) or days. A dismissal ends the employment: inactive, end date = <see cref="Date"/>, login removed.
/// </summary>
public sealed record CreatePenaltyRequest(
    int StaffId,
    PenaltyStep Step,
    DateOnly Date,
    string Reason,
    decimal? DeductionAmount = null,
    decimal? DeductionDays = null);

/// <summary>Something the manager is reminded of on the penalties page (e.g. an unjustified absence on that day).</summary>
public sealed record PenaltyNoticeDto(PenaltyNoticeKind Kind, DateOnly Date, string? Detail = null);

/// <summary>
/// A staff member on the penalties page: his last step, the suggested next step (the one after it; null after a
/// dismissal) and the notices since his last step. Nothing happens by itself.
/// </summary>
public sealed record PenaltyStatusDto(
    int StaffId,
    string StaffName,
    string? PositionNameEn,
    string? PositionNameAr,
    bool IsActive,
    PenaltyStep? LastStep,
    DateOnly? LastStepDate,
    PenaltyStep? SuggestedStep,
    IReadOnlyList<PenaltyNoticeDto> Notices);

/// <summary>A one-off bonus or deduction in a month's payroll (H2: of a pay item type, or none).</summary>
public sealed record PayAdjustmentDto(
    int Id,
    int StaffId,
    string StaffName,
    int Year,
    int Month,
    PayAdjustmentKind Kind,
    decimal Amount,
    Currency Currency,
    string Reason,
    string CreatedBy,
    DateTime CreatedAt,
    int? TypeId = null,
    string? TypeNameEn = null,
    string? TypeNameAr = null);

/// <summary>
/// A one-off bonus or deduction (in the input currency, more than 0) for a month that is not paid yet. With a
/// <see cref="TypeId"/> (H2) the kind is the type's (an allowance type is a bonus).
/// </summary>
public sealed record SavePayAdjustmentRequest(int StaffId, int Year, int Month, PayAdjustmentKind Kind, decimal Amount, string Reason, int? TypeId = null);

/// <summary>
/// One employee's line of a month's payroll, in the payroll's currency. Base salary = the position's monthly salary for
/// that month, prorated by the days employed; allowance = his monthly allowance; overtime = the paid minutes × hourly
/// rate × multiplier; bonuses and deductions = the month's one-off amounts; penalty deductions; unjustified absences and
/// unpaid leave days = hourly rate × that day's planned hours. Notices are shown, never block. A1: <see cref="Debt"/> is
/// what he owes now and <see cref="DebtDeduction"/> what this payroll takes of it (proposed: all of it, up to the net; the
/// manager can type another amount, never more than the net). <see cref="CarriedOver"/>: more was deducted than he earned, so
/// he gets 0 and owes the rest, which the next payroll takes like every debt (0 in the months paid before this rule).
/// </summary>
public sealed record PayrollLineDto(
    int StaffId,
    string StaffName,
    int? PositionId,
    string? PositionNameEn,
    string? PositionNameAr,
    decimal MonthlySalary,
    int MonthlyHours,
    decimal OvertimeMultiplier,
    int EmployedDays,
    int DaysInMonth,
    decimal BaseSalary,
    decimal Allowance,
    int OvertimeMinutes,
    decimal OvertimePay,
    decimal Bonuses,
    decimal Deductions,
    decimal PenaltyDeductions,
    int AbsenceDays,
    decimal AbsenceDeduction,
    int UnpaidLeaveDays,
    decimal UnpaidLeaveDeduction,
    int TargetMinutes,
    int WorkedMinutes,
    IReadOnlyList<PayrollNotice> Notices,
    IReadOnlyList<PayrollItemDto>? Items = null,
    decimal RuleAllowances = 0,
    decimal RuleDeductions = 0,
    decimal DebtDeduction = 0,
    CurrencyAmounts? Debt = null,
    int? SectionId = null,
    decimal CarriedOver = 0)
{
    public decimal HourlyRate => MonthlyHours > 0 ? MonthlySalary / MonthlyHours : 0m;

    /// <summary>Base + allowance + overtime + bonuses + the recurring allowances (H2 pay rules, <see cref="Items"/>).</summary>
    public decimal Gross => BaseSalary + Allowance + OvertimePay + Bonuses + RuleAllowances;

    /// <summary>Deductions + penalties + absences + unpaid leave + the recurring deductions (H2 pay rules).</summary>
    public decimal TotalDeductions => Deductions + PenaltyDeductions + AbsenceDeduction + UnpaidLeaveDeduction + RuleDeductions;

    /// <summary>What he earned this month (the debt taken off below does not change it); below 0: more was deducted than he earned.</summary>
    public decimal Net => Gross - TotalDeductions;

    /// <summary>
    /// The salary cost of the gym: the net, also below 0 (he owes the gym what is carried over). A minus of a month paid before
    /// that rule was forgiven: it cost nothing.
    /// </summary>
    public decimal Cost => Math.Max(0, Net) - CarriedOver;

    /// <summary>A1: the cash he gets: the net (0 when it is carried over) less what is taken for his debt (advances, purchases on account).</summary>
    public decimal ToPay => Net + CarriedOver - DebtDeduction;
}

/// <summary>
/// A month's payroll (the 1st to the last day). A draft is computed from the data each time it is read; "Paid" freezes
/// it and records it as one Salaries expense (<see cref="ExpenseId"/>). A payment can be cancelled: the month is a draft
/// again, and <see cref="Cancelled"/> keeps what was taken back. <see cref="RunId"/>: the payment of a paid month.
/// </summary>
public sealed record PayrollDto(
    int Year,
    int Month,
    DateOnly From,
    DateOnly To,
    PayrollStatus Status,
    Currency Currency,
    IReadOnlyList<PayrollLineDto> Lines,
    DateTime? PaidAt = null,
    string? PaidBy = null,
    DateOnly? PaidOn = null,
    long? ExpenseId = null,
    string? Note = null,
    int? RunId = null,
    IReadOnlyList<CancelledPayrollDto>? Cancelled = null)
{
    public decimal TotalGross => Lines.Sum(l => l.Gross);

    public decimal TotalDeductions => Lines.Sum(l => l.TotalDeductions);

    /// <summary>What the month cost: the nets, a minus that is carried over too. Paid out = this + carried over − taken for debts.</summary>
    public decimal TotalNet => Lines.Sum(l => l.Cost);

    public decimal TotalDebtDeductions => Lines.Sum(l => l.DebtDeduction);

    /// <summary>What the staff owe the gym after this month because more was deducted than they earned.</summary>
    public decimal TotalCarriedOver => Lines.Sum(l => l.CarriedOver);

    /// <summary>The cash that leaves the box: nobody's minus lowers what the others get.</summary>
    public decimal TotalToPay => Lines.Sum(l => Math.Max(0, l.ToPay));
}

/// <summary>A month in the payroll list (paid ones and the drafts), newest first.</summary>
public sealed record PayrollSummaryDto(
    int Year,
    int Month,
    PayrollStatus Status,
    Currency Currency,
    int StaffCount,
    decimal TotalNet,
    DateTime? PaidAt = null,
    string? PaidBy = null);

/// <summary>
/// Marks a month's payroll as paid (<see cref="PaidOn"/>: the expense's day, default today). 409 <c>payroll_paid</c> when it
/// already is. A1: <see cref="CashBoxId"/> is the box the money leaves (null: no box, nothing moves).
/// </summary>
public sealed record PayPayrollRequest(DateOnly? PaidOn = null, string? Note = null, int? CashBoxId = null);

/// <summary>
/// A payment of a month's payroll that was cancelled, kept for the record: when and by whom it was paid, its salary cost, the
/// cash paid out, what it took for debts and carried over (all taken back), and who cancelled it, when and why.
/// </summary>
public sealed record CancelledPayrollDto(
    int RunId,
    DateOnly PaidOn,
    DateTime PaidAt,
    string PaidBy,
    Currency Currency,
    decimal TotalNet,
    decimal PaidOut,
    decimal DebtDeductions,
    decimal CarriedOver,
    CancelledDto Cancelled);

/// <summary>
/// Cancels a month's payment (the month of the pay day must be open); the reason is required. <see cref="RunId"/>: the payment
/// that is meant (<see cref="PayrollDto.RunId"/>), so a second click never cancels a newer payment; null: the one there is.
/// 409 <c>already_cancelled</c>, <c>payroll_not_paid</c>, <c>month_closed</c>.
/// </summary>
public sealed record CancelPayrollRequest(string Reason, int? RunId = null);

/// <summary>What a month's payroll takes of a staff member's debt, in the input currency (null: back to the proposal; 0: nothing).</summary>
public sealed record SetPayrollDebtRequest(decimal? Amount);

/// <summary>One employee's payslip: his payroll line and what it was made of, for printing.</summary>
public sealed record PayslipDto(
    int Year,
    int Month,
    DateOnly From,
    DateOnly To,
    PayrollStatus Status,
    Currency Currency,
    PayrollLineDto Line,
    IReadOnlyList<OvertimeDayDto> Overtime,
    IReadOnlyList<PayAdjustmentDto> Adjustments,
    IReadOnlyList<PenaltyDto> Penalties,
    IReadOnlyList<AbsenceDto> Absences,
    IReadOnlyList<LeaveDto> Leaves,
    DateTime? PaidAt = null,
    DateOnly? PaidOn = null,
    decimal? ExchangeRate = null);
