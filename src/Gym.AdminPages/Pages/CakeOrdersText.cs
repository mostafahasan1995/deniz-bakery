using Gym.UI;

namespace Gym.Admin.Pages;

/// <summary>The strings of the cake orders page (Admin and the Cashier).</summary>
public static class CakeOrdersText
{
    public static LocalText Page { get; } = new("Cake orders", "طلبيات الكيك");

    /// <summary>0 = how many.</summary>
    public static LocalText Today { get; } = new("Today ({0})", "اليوم ({0})");

    public static LocalText Coming { get; } = new("Coming ({0})", "القادمة ({0})");

    public static LocalText Late { get; } = new("Late ({0})", "المتأخرة ({0})");

    public static LocalText Closed { get; } = new("Finished", "المنتهية");

    public static LocalText New { get; } = new("New order", "طلبية جديدة");

    /// <summary>0 = the number.</summary>
    public static LocalText Edit { get; } = new("Change order {0}", "تعديل الطلبية {0}");

    /// <summary>0 = the number.</summary>
    public static LocalText Order { get; } = new("Order {0}", "طلبية {0}");

    public static LocalText Due { get; } = new("Delivery", "التسليم");

    public static LocalText DueDay { get; } = new("Delivery day", "يوم التسليم");

    public static LocalText DueTime { get; } = new("Hour", "الساعة");

    public static LocalText Customer { get; } = new("Customer", "الزبون");

    public static LocalText Phone { get; } = new("Phone", "الهاتف");

    public static LocalText Cake { get; } = new("Cake", "الكيك");

    public static LocalText Way { get; } = new("Size", "الحجم");

    public static LocalText AsOrdered { get; } = new("As the customer wants", "حسب الطلب");

    public static LocalText Described { get; } = new("What the customer wants", "ماذا يريد الزبون");

    public static LocalText People { get; } = new("Number of people", "عدد الأشخاص");

    /// <summary>0 = how many.</summary>
    public static LocalText ForPeople { get; } = new("People: {0}", "عدد الأشخاص: {0}");

    public static LocalText OnCake { get; } = new("Text on the cake", "الكتابة على الكيك");

    public static LocalText Note { get; } = new("Note", "ملاحظة");

    public static LocalText Price { get; } = new("Price", "السعر");

    public static LocalText Deposit { get; } = new("Deposit", "العربون");

    public static LocalText DepositPaid { get; } = new("Deposit paid now", "العربون المدفوع الآن");

    public static LocalText DepositHint { get; } = new("Empty: no deposit. It goes into the box.", "فارغ: بلا عربون. يدخل الصندوق.");

    public static LocalText Rest { get; } = new("Rest", "الباقي");

    public static LocalText State { get; } = new("State", "الحالة");

    public static LocalText Ordered { get; } = new("Ordered", "مطلوبة");

    public static LocalText Ready { get; } = new("Ready", "جاهزة");

    public static LocalText Delivered { get; } = new("Delivered", "سُلِّمت");

    public static LocalText Cancelled { get; } = new("Cancelled", "ملغاة");

    public static LocalText IsLate { get; } = new("Late", "متأخرة");

    public static LocalText SetReady { get; } = new("Ready", "جاهزة");

    public static LocalText SetNotReady { get; } = new("Not ready", "غير جاهزة");

    public static LocalText Deliver { get; } = new("Deliver", "تسليم");

    /// <summary>0 = the number.</summary>
    public static LocalText DeliverTitle { get; } = new("Deliver order {0}", "تسليم الطلبية {0}");

    public static LocalText PaysNow { get; } = new("The customer pays now", "يدفع الزبون الآن");

    public static LocalText PaysNowHint { get; } = new("Less than the rest: what is left stays on the customer's account.", "أقل من الباقي: يبقى الفرق ديناً على حسابه.");

    public static LocalText Cancel { get; } = new("Cancel the order", "إلغاء الطلبية");

    /// <summary>0 = the number.</summary>
    public static LocalText CancelTitle { get; } = new("Cancel order {0}?", "إلغاء الطلبية {0}؟");

    public static LocalText Reason { get; } = new("Reason", "السبب");

    /// <summary>0 = the deposit.</summary>
    public static LocalText WhatOfDeposit { get; } = new("The deposit of {0}", "العربون {0}");

    public static LocalText GiveBack { get; } = new("Give it back", "يُعاد للزبون");

    public static LocalText Keep { get; } = new("Keep it", "يبقى للمحل");

    public static LocalText KeepHint { get; } = new(
        "Given back: the money leaves the box now. Kept: it counts as a sale of today.", "يُعاد: يخرج المبلغ من الصندوق الآن. يبقى: يُحسب من مبيعات اليوم.");

    public static LocalText KeepOrder { get; } = new("Back", "رجوع");

    public static LocalText Kept { get; } = new("The deposit was kept", "بقي العربون للمحل");

    public static LocalText GivenBack { get; } = new("The deposit was given back", "أُعيد العربون");

    /// <summary>0 = the number, 1 = the rest.</summary>
    public static LocalText Saved { get; } = new("Order {0} is saved. Rest: {1}", "حُفظت الطلبية {0}. الباقي: {1}");

    /// <summary>0 = the number.</summary>
    public static LocalText DeliveredToast { get; } = new("Order {0} is delivered", "سُلِّمت الطلبية {0}");

    /// <summary>0 = the number.</summary>
    public static LocalText CancelledToast { get; } = new("Order {0} is cancelled", "أُلغيت الطلبية {0}");

    public static LocalText Receipt { get; } = new("Receipt", "الإيصال");

    public static LocalText Empty { get; } = new("No orders here.", "لا طلبيات هنا.");

    public static LocalText Choose { get; } = new("Choose an order from the list.", "اختر طلبية من القائمة.");

    public static LocalText DayToday { get; } = new("today", "اليوم");

    public static LocalText DayTomorrow { get; } = new("tomorrow", "غداً");

    public static LocalText DayYesterday { get; } = new("yesterday", "أمس");

    /// <summary>0 = who, 1 = when.</summary>
    public static LocalText TakenBy { get; } = new("Taken by {0} · {1}", "أخذها {0} · {1}");

    /// <summary>0 = who, 1 = when.</summary>
    public static LocalText ClosedBy { get; } = new("Finished by {0} · {1}", "أنهاها {0} · {1}");

    public static LocalText PastDue { get; } = new("This hour is over. The order can still be saved.", "هذا الموعد مضى. يمكن حفظ الطلبية مع ذلك.");
}
