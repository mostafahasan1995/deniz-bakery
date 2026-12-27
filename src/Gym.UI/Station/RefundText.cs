namespace Gym.UI.Station;

/// <summary>Texts of the refund of a sale, the same in the management pages (A1) and at the till (A2).</summary>
public static class RefundText
{
    public static LocalText Refund { get; } = new("Refund", "إرجاع");

    /// <summary>0 = the receipt number.</summary>
    public static LocalText SaleTitle { get; } = new("Refund receipt {0}", "إرجاع الإيصال {0}");

    public static LocalText SaleMessage { get; } = new(
        "Write how many of each item came back. Damaged ones do not go back to the stock.", "اكتب عدد القطع المُرجعة من كل صنف. القطع التالفة لا تعود إلى المخزون.");

    /// <summary>0 = left to refund.</summary>
    public static LocalText Left { get; } = new("up to {0}", "حتى {0}");

    public static LocalText AlreadyRefunded { get; } = new("Already refunded", "أُرجع سابقًا");

    public static LocalText UpToLeft { get; } = new("Not more than was sold.", "ليس أكثر مما بيع.");

    public static LocalText ChooseItems { get; } = new("Write how many came back.", "اكتب عدد القطع المُرجعة.");

    public static LocalText Damaged { get; } = new("Damaged", "تالف");

    /// <summary>0 = the amount.</summary>
    public static LocalText GivesBack { get; } = new("To give back: {0}", "المبلغ المُعاد: {0}");

    /// <summary>0 = the amount, 1 = the name.</summary>
    public static LocalText OffDebt { get; } = new("Taken off what {1} owes: {0}", "يُخصم من دين {1}: {0}");

    public static LocalText NothingLeft { get; } = new("Everything in this receipt was refunded already.", "كل أصناف هذا الإيصال أُرجعت سابقًا.");

    /// <summary>0 = the refund's number.</summary>
    public static LocalText Saved { get; } = new("Refund no. {0} saved.", "تم حفظ الاسترجاع رقم {0}.");

    // At the till (A2)

    public static LocalText AllItems { get; } = new("Everything came back", "إرجاع الكل");

    public static LocalText FromYourBox { get; } = new(
        "The cash comes out of your own box now, even if the sale was paid by card or made by a colleague.",
        "يخرج المبلغ نقدًا من صندوقك أنت الآن، حتى لو دُفع البيع بالبطاقة أو باعه زميلك.");

    public static LocalText Reason { get; } = new("Reason", "السبب");

    public static LocalText ReasonNeeded { get; } = new("Write the reason.", "اكتب السبب.");

    public static LocalText NeedsServer { get; } = new(
        "A refund needs the server, and it cannot be reached now. Try again when the connection is back.",
        "الإرجاع يحتاج الخادم، ولا يمكن الوصول إليه الآن. أعد المحاولة عند عودة الاتصال.");

    public static LocalText NoOpenShift { get; } = new("Open your shift first: the money comes out of its box.", "افتح ورديتك أولًا: المبلغ يخرج من صندوقها.");

    public static LocalText NotOwnBox { get; } = new("The money can only come out of the box of your own shift.", "لا يخرج المبلغ إلا من صندوق ورديتك.");

    public static LocalText Invalid { get; } = new(
        "This cannot be refunded: check what is left of this receipt.", "لا يمكن إرجاع ذلك: تحقّق مما بقي من هذا الإيصال.");

    /// <summary>0 = what was given back during the shift.</summary>
    public static LocalText InShift { get; } = new("Refunds: {0}", "المسترجعات: {0}");

    public static LocalText Refunds { get; } = new("Refunds", "المسترجعات");

    // The refund's receipt

    public static LocalText ReceiptTitle { get; } = new("Refund receipt", "إيصال إرجاع");

    public static LocalText Number { get; } = new("Refund no.", "رقم الإرجاع");

    public static LocalText OfReceipt { get; } = new("Sale receipt", "إيصال البيع");

    public static LocalText By { get; } = new("Refunded by", "أرجعها");

    public static LocalText GivenBack { get; } = new("Given back", "المبلغ المُعاد");

    public static LocalText OffTheDebt { get; } = new("Off the debt", "خُصم من الدَّين");

    public static LocalText Signature { get; } = new("Customer: ____________", "الزبون: ____________");
}
