namespace Gym.Domain;

public enum CakeOrderState
{
    Ordered = 0,
    Ready = 1,
    Delivered = 2,
    Cancelled = 3,
}

/// <summary>
/// A cake ordered for a day and hour (docs/PLAN.md "Cake orders (Deniz)"). It keeps no money itself: the deposit is a receipt
/// voucher on the customer's account (<see cref="DepositVoucherId"/>), the delivery a sale on his account with the rest paid
/// (<see cref="SaleId"/>). Cancelled: the deposit is given back (<see cref="PaybackVoucherId"/>) or kept
/// (<see cref="SaleId"/>: the kept deposit is sold as income). Server only.
/// </summary>
public class CakeOrder : IRequested
{
    public const int PhoneMaxLength = 32;
    public const int TextMaxLength = 300;
    public const int NoteMaxLength = 500;

    public int Id { get; set; }

    public Guid? RequestId { get; set; }

    public long Number { get; set; }

    public int PersonId { get; set; }

    public Person? Person { get; set; }

    /// <summary>The name and phone as written on the order.</summary>
    public string CustomerName { get; set; } = "";

    public string? Phone { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public int? OptionId { get; set; }

    public ProductOption? Option { get; set; }

    /// <summary>What was ordered, as text (the way's name, or as typed).</summary>
    public string? OptionName { get; set; }

    /// <summary>What it takes from the stock when it is delivered.</summary>
    public decimal PackQuantity { get; set; } = 1;

    public int? People { get; set; }

    /// <summary>The text on the cake.</summary>
    public string? CakeText { get; set; }

    public string? Note { get; set; }

    /// <summary>The day and hour of the delivery.</summary>
    public DateTime DueAt { get; set; }

    public decimal Price { get; set; }

    public Currency PriceCurrency { get; set; }

    /// <summary>What was paid in advance, in <see cref="PriceCurrency"/>.</summary>
    public decimal Deposit { get; set; }

    public int? DepositVoucherId { get; set; }

    public CakeOrderState State { get; set; }

    public DateTime CreatedAt { get; set; }

    public int CreatedById { get; set; }

    /// <summary>When it was delivered or cancelled, and by whom.</summary>
    public DateTime? ClosedAt { get; set; }

    public int? ClosedById { get; set; }

    public long? SaleId { get; set; }

    public int? PaybackVoucherId { get; set; }

    public string? CancelReason { get; set; }

    /// <summary>What is left to pay at the delivery.</summary>
    public decimal Rest => Price - Deposit;

    public bool IsOpen => State is CakeOrderState.Ordered or CakeOrderState.Ready;
}
