namespace Gym.Domain;

// Accounting (A1, docs/PLAN.md "Accounting (A1)"): the kinds used by the cash boxes, vouchers, suppliers, debts,
// warehouses and refunds. Stored and sent as their names.

/// <summary>A drawer or safe with cash, or a bank account (card and transfer payments).</summary>
public enum CashBoxKind
{
    Cash = 0,
    Bank = 1,
}

/// <summary>Where a cash movement comes from. A reversal keeps the type of the movement it reverses.</summary>
public enum CashMovementType
{
    /// <summary>What a box had before the first recorded movement (typed by the manager, or counted at the first shift).</summary>
    OpeningBalance = 0,
    Sale = 1,
    Subscription = 2,
    PrivateTraining = 3,
    ReceiptVoucher = 4,
    PaymentVoucher = 5,
    TransferOut = 6,
    TransferIn = 7,
    Expense = 8,
    Payroll = 9,
    SupplierPayment = 10,
    Refund = 11,

    /// <summary>Counted − expected, when a shift is closed (or opened) with another amount than the box should hold.</summary>
    CountDifference = 12,
}

public enum VoucherKind
{
    /// <summary>Money in (سند قبض).</summary>
    Receipt = 0,

    /// <summary>Money out (سند دفع).</summary>
    Payment = 1,
}

/// <summary>What a voucher is for; the purpose decides its kind (<see cref="VoucherRules.KindOf"/>).</summary>
public enum VoucherPurpose
{
    // Payments
    SupplierPayment = 0,
    Expense = 1,
    StaffAdvance = 2,
    /// <summary>What the management takes for itself: it leaves the box and never lowers the profit.</summary>
    ManagementWithdrawal = 3,

    /// <summary>The old "other payment": the same as <see cref="ManagementWithdrawal"/> and shown so; not offered any more.</summary>
    OtherPayment = 4,

    /// <summary>A person's or a staff member's credit paid back to him (a deposit given back): no cost, his account goes up.</summary>
    CreditPayback = 5,

    // Receipts
    DebtPayment = 10,
    SupplierRefund = 11,
    ManagementDeposit = 12,
    OtherReceipt = 13,
}

public enum PurchaseKind
{
    /// <summary>Goods bought: stock in, our debt up.</summary>
    Bill = 0,

    /// <summary>Goods given back to the supplier: stock out, our debt down.</summary>
    Return = 1,
}

/// <summary>One line of a supplier's or a debtor's account statement.</summary>
public enum AccountEntryKind
{
    OpeningBalance = 0,
    PurchaseBill = 1,
    PurchaseReturn = 2,
    Payment = 3,
    Refund = 4,
    SaleOnAccount = 5,
    Advance = 6,
    PayrollDeduction = 7,

    /// <summary>More was deducted from a salary than was earned: the staff member owes the rest, the next payroll takes it.</summary>
    PayrollCarriedOver = 8,
}

public enum StockDocumentKind
{
    /// <summary>From one warehouse to another.</summary>
    Transfer = 0,

    /// <summary>Taken out for use (a reason).</summary>
    Issue = 1,

    /// <summary>Thrown away: broken, expired (a reason).</summary>
    Waste = 2,
}

/// <summary>The unit an item's stock is kept in.</summary>
public enum ProductUnit
{
    Piece = 0,
    Kilogram = 1,
    Gram = 2,
    Litre = 3,
    Millilitre = 4,
}

public enum RefundKind
{
    Sale = 0,
    Subscription = 1,
}

/// <summary>Something the person is told about after a record was saved. A warning never blocks.</summary>
public enum AccountingWarningKind
{
    /// <summary>The box now holds less than zero in the currency.</summary>
    BoxBelowZero = 0,

    /// <summary>An item's stock in the warehouse is now below zero.</summary>
    StockBelowZero = 1,

    /// <summary>More was paid than owed: the rest is a credit.</summary>
    Overpaid = 2,

    /// <summary>More of an item was given back to the supplier than its bill has (the value: how many too many).</summary>
    ReturnAboveBought = 3,

    /// <summary>The cost of an item is not known, so it moved to the other warehouse's section with no cost (A2; the value: the quantity).</summary>
    CostUnknown = 4,

    /// <summary>A payroll was cancelled whose carried debt was already taken or paid: the staff member now has a credit (the value).</summary>
    CarriedDebtSettled = 5,
}

public static class VoucherRules
{
    public static VoucherKind KindOf(VoucherPurpose purpose) => purpose >= VoucherPurpose.DebtPayment ? VoucherKind.Receipt : VoucherKind.Payment;

    /// <summary>What the management took for itself, the old "other payments" too.</summary>
    public static bool IsWithdrawal(VoucherPurpose purpose) => purpose is VoucherPurpose.ManagementWithdrawal or VoucherPurpose.OtherPayment;
}

/// <summary>The built-in sections, boxes and warehouses (seeded; the names can be changed).</summary>
public static class AccountingCodes
{
    public const string Main = "main";
    public const string Reception = "reception";
    public const string Bar = "bar";
    public const string Cafeteria = "cafeteria";
    public const string Bank = "bank";
}

/// <summary>Stock quantities have up to 3 decimals (kilograms, litres); what is sold on the till stays whole.</summary>
public static class QuantityRules
{
    public const int Decimals = 3;
    public const decimal Max = 10_000_000m;

    /// <summary>Rounded to 3 decimals, without trailing zeros (12.000 is 12).</summary>
    public static decimal Round(decimal quantity) => Trim(Math.Round(quantity, Decimals, MidpointRounding.AwayFromZero));

    /// <summary>Drops the trailing zeros a database gives back.</summary>
    public static decimal Trim(decimal quantity) => quantity / 1.0000000000000000000000000000m;

    /// <summary>A quantity on a document: more than 0, at most 3 decimals are kept.</summary>
    public static decimal CheckPositive(decimal quantity)
    {
        var rounded = quantity is > 0 and <= Max ? Round(quantity) : 0m;
        return rounded > 0 ? rounded : throw new DomainException("invalid_quantity", "The quantity must be more than 0.");
    }
}
