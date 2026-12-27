using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>The item form (A1): decimal quantities, the estimated cost and its margin.</summary>
public static class ItemCosts
{
    /// <summary>A minimum or a counted quantity: 0 or more, up to 3 decimals.</summary>
    public static (decimal? Value, LocalText? Error) Minimum(string? text) =>
        string.IsNullOrWhiteSpace(text) ? (null, AdminText.Required)
        : GoodsForms.Number(text, QuantityRules.Decimals) is { } value && value <= QuantityRules.Max ? (value, null)
        : (null, AccountingErrors.InvalidQuantity);

    /// <summary>The margin of the typed price and cost, and what was last paid for one; null when neither is known.</summary>
    public static string? Hint(string? price, string? cost, Currency currency, ProductCostDto? known, AppLanguage language)
    {
        var parts = new List<string>();
        if (FormChecks.Amount(price, currency).Value is { } p && p > 0 && GoodsForms.UnitCost(cost, currency).Value is { } c)
        {
            var percent = Math.Round((p - c) / p * 100m, 1, MidpointRounding.AwayFromZero);
            parts.Add(ItemsText.Margin.Format(language, Money.Format(currency, p - c, language), BidiText.Ltr(NumberText.Format(percent))));
        }

        if (known is { LastPurchaseCost: { } last, LastPurchaseCurrency: { } paid, LastPurchasedOn: { } day })
        {
            parts.Add(ItemsText.LastBought.Format(language, Money.Format(paid, last, language), DateText.ShortDate(day, language)));
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }
}
