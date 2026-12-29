using System.Globalization;
using Gym.Domain;

namespace Gym.Cafeteria.Sales;

/// <summary>What the cashier types from the scale: grams (as the scale shows them) or kilos; the weight is in kilos like the item.</summary>
public sealed class WeightEntry
{
    public string Text { get; set; } = "";

    /// <summary>Grams for an item in kilos; an item in another unit has no choice.</summary>
    public bool InGrams { get; set; } = true;

    /// <summary>The weight in the item's unit; null: nothing usable typed.</summary>
    public decimal? Weight
    {
        get
        {
            var text = SearchText.NormalizeDigits(Text).Trim().Replace('٫', '.').Replace(',', '.');
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var typed))
            {
                return null;
            }

            var weight = QuantityRules.Round(InGrams ? typed / 1000 : typed);
            return weight > 0 && weight <= QuantityRules.Max ? QuantityRules.Trim(weight) : null;
        }
    }

    /// <summary>A key of the on-screen pad: a digit, "." or "⌫".</summary>
    public void Press(string key)
    {
        if (key == "⌫")
        {
            Text = Text.Length > 0 ? Text[..^1] : "";
        }
        else if (key != "." || !Text.Contains('.', StringComparison.Ordinal))
        {
            Text += key;
        }
    }

    /// <summary>A quick button: this weight, written in the unit being typed.</summary>
    public void Set(decimal weight) => Text = (InGrams ? weight * 1000 : weight).ToString("0.###", CultureInfo.InvariantCulture);
}
