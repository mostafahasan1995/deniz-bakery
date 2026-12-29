using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;
using Gym.UI.Controls;

namespace Gym.Admin.Logic;

public enum CakeOrderTab
{
    Today,
    Coming,
    Late,
    Closed,
}

/// <summary>One order in the list.</summary>
public sealed record CakeOrderRow(CakeOrderDto Order, string Number, string When, string Customer, string Phone, string Cake, string Details, string Price, string Rest, string State, PillTone Tone, bool IsLate);

/// <summary>The cake orders by day (docs/PLAN.md "Cake orders (Deniz)"): today, the coming ones, and those whose hour is over.</summary>
public static class CakeOrderLists
{
    /// <summary>The open orders of a tab. One of this morning that is still here is of today and late.</summary>
    public static IReadOnlyList<CakeOrderDto> Of(CakeOrderTab tab, IEnumerable<CakeOrderDto> open, DateTime utcNow)
    {
        var today = DateOnly.FromDateTime(utcNow.ToLocalTime());
        return open.Where(o => tab switch
        {
            CakeOrderTab.Today => Day(o) == today,
            CakeOrderTab.Coming => Day(o) > today,
            CakeOrderTab.Late => IsLate(o, utcNow),
            _ => true,
        }).ToList();
    }

    public static bool IsLate(CakeOrderDto order, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.IsOpen && order.DueAt < utcNow;
    }

    public static CakeOrderRow Row(CakeOrderDto order, AppLanguage language, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(order);
        var late = IsLate(order, utcNow);
        return new CakeOrderRow(
            order, order.Number.ToString(CultureInfo.InvariantCulture), Due(order.DueAt, language, utcNow), order.CustomerName, order.Phone ?? "",
            HrFormat.Name(order.ProductNameEn, order.ProductNameAr, language),
            string.Join(" · ", new[] { order.OptionName, order.OptionId is not null && order.OptionName?.Any(char.IsAsciiDigit) == true ? null : order.People is { } people ? CakeOrdersText.ForPeople.Format(language, people) : null, order.CakeText }.Where(t => !string.IsNullOrEmpty(t))),
            Money.Format(order.PriceCurrency, order.Price, language), Money.Format(order.PriceCurrency, order.IsOpen ? Math.Max(0, order.Rest) : 0, language),
            (late ? CakeOrdersText.IsLate : StateText(order.State)).For(language), late ? PillTone.Bad : ToneOf(order.State), late);
    }

    /// <summary>"17:00 · tomorrow", or the day itself: the hour first, so it is never what is cut off.</summary>
    public static string Due(DateTime utc, AppLanguage language, DateTime utcNow)
    {
        var day = DateOnly.FromDateTime(utc.ToLocalTime());
        var near = (day.DayNumber - DateOnly.FromDateTime(utcNow.ToLocalTime()).DayNumber) switch
        {
            0 => CakeOrdersText.DayToday.For(language),
            1 => CakeOrdersText.DayTomorrow.For(language),
            -1 => CakeOrdersText.DayYesterday.For(language),
            _ => DateText.ShortDate(day, language),
        };
        return $"{DateText.Time(utc)} · {near}";
    }

    /// <summary>"Decorated cake · 8 people".</summary>
    public static string Cake(CakeOrderDto order, AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(order);
        var name = HrFormat.Name(order.ProductNameEn, order.ProductNameAr, language);
        return string.IsNullOrEmpty(order.OptionName) ? name : $"{name} · {order.OptionName}";
    }

    public static LocalText StateText(CakeOrderState state) => state switch
    {
        CakeOrderState.Ready => CakeOrdersText.Ready,
        CakeOrderState.Delivered => CakeOrdersText.Delivered,
        CakeOrderState.Cancelled => CakeOrdersText.Cancelled,
        _ => CakeOrdersText.Ordered,
    };

    private static PillTone ToneOf(CakeOrderState state) => state switch
    {
        CakeOrderState.Ready => PillTone.Good,
        CakeOrderState.Delivered => PillTone.Neutral,
        CakeOrderState.Cancelled => PillTone.Warning,
        _ => PillTone.Info,
    };

    private static DateOnly Day(CakeOrderDto order) => DateOnly.FromDateTime(order.DueAt.ToLocalTime());
}
