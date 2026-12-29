using System.Globalization;
using Gym.Admin.Pages;
using Gym.Contracts;
using Gym.Domain;
using Gym.UI;

namespace Gym.Admin.Logic;

/// <summary>One row of the ways of selling in the item form, as typed.</summary>
public sealed record WayInput(int? Id, ProductOptionKind Kind, string NameAr, string NameEn, string Quantity, string Price, string Wholesale, bool IsActive)
{
    public static WayInput Of(ProductOptionDto way, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(way);
        return new WayInput(
            way.Id, way.Kind, way.NameAr, way.NameEn, way.Quantity.ToString("0.###", CultureInfo.InvariantCulture),
            way.Price == 0 ? "" : Money.FormatAmount(currency, way.Price), way.WholesalePrice is { } wholesale ? Money.FormatAmount(currency, wholesale) : "", way.IsActive);
    }
}

/// <summary>What is wrong in one row (null: nothing).</summary>
public sealed record WayErrors(LocalText? Name, LocalText? Quantity, LocalText? Price, LocalText? Wholesale)
{
    public bool Any => (Name ?? Quantity ?? Price ?? Wholesale) is not null;
}

/// <summary>
/// Reads the ways of selling (docs/PLAN.md "Selling (Deniz)"). An empty price is "not set yet": the till then asks for it to be
/// set instead of selling at 0. By weight and as ordered have names of their own when none is typed.
/// </summary>
public static class ItemWays
{
    public static (IReadOnlyList<SaveProductOptionRequest> Ways, IReadOnlyList<WayErrors> Errors) Read(IReadOnlyList<WayInput> rows, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var ways = new List<SaveProductOptionRequest>();
        var errors = new List<WayErrors>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var usual = row.Kind switch
            {
                ProductOptionKind.Weight => (LocalText?)ItemsText.WayWeight,
                ProductOptionKind.Custom => ItemsText.WayCustom,
                _ => null,
            };
            var arabic = FormChecks.Optional(row.NameAr) ?? FormChecks.Optional(row.NameEn) ?? usual?.For(AppLanguage.Arabic);
            var english = FormChecks.Optional(row.NameEn) ?? FormChecks.Optional(row.NameAr) ?? usual?.For(AppLanguage.English);
            var (quantity, quantityError) = row.Kind == ProductOptionKind.Weight ? (1m, null) : GoodsForms.Quantity(row.Quantity);
            var (price, priceError) = row.Kind == ProductOptionKind.Custom || string.IsNullOrWhiteSpace(row.Price) ? (0m, null) : FormChecks.Amount(row.Price, currency);
            var (wholesale, wholesaleError) = string.IsNullOrWhiteSpace(row.Wholesale) ? (null, null) : FormChecks.Amount(row.Wholesale, currency);
            errors.Add(new WayErrors(arabic is null ? AdminText.Required : null, quantityError, priceError, wholesaleError));
            if (!errors[i].Any)
            {
                ways.Add(new SaveProductOptionRequest(row.Id, english!, arabic!, row.Kind, quantity!.Value, price!.Value, wholesale, i + 1, row.IsActive));
            }
        }

        return (ways, errors);
    }
}
