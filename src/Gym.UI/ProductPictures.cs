using System.IO;
using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gym.UI;

/// <summary>A drawing an item can have: its key (kept with the item) and its name in the form's list.</summary>
public sealed record ProductPicture(string Key, LocalText Name)
{
    public ImageSource? Image => ProductPictures.Get(Key);
}

/// <summary>
/// The bundled drawings of the bakery's items (docs/PLAN.md "Selling (Deniz)"): the files of <c>ProductPictures/</c> by their
/// name. An item keeps the name only (<c>ProductDto.Icon</c>); without one, or with one this app does not know, the screens show
/// the category's line icon.
/// </summary>
public static class ProductPictures
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Loaded = new(StringComparer.Ordinal);

    public static IReadOnlyList<ProductPicture> All { get; } =
    [
        new("samoon", new("Bread rolls", "صمون")),
        new("toast", new("Toast", "توست")),
        new("croissant", new("Croissant", "كروسان")),
        new("eclair", new("Éclair", "كلير")),
        new("ras-abed", new("Chocolate dome", "راس العبد")),
        new("mahlaya", new("Mahlaya", "محلاية")),
        new("muhallabia", new("Milk pudding", "مهلبية")),
        new("cake-dry-small", new("Plain cake, small", "كيك ناشف صغير")),
        new("cake-dry-medium", new("Plain cake, medium", "كيك ناشف وسط")),
        new("cake-dry-large", new("Plain cake, large", "كيك ناشف كبير")),
        new("cake-decorated", new("Decorated cake", "كيك مزيّن")),
        new("barazek", new("Barazek", "برازق")),
        new("sable", new("Sablé", "سابليه")),
        new("biscuit", new("Biscuits", "بسكوت")),
        new("ghraybeh", new("Ghraybeh", "غريبة")),
        new("biscuit-anise", new("Anise biscuits", "بسكوت يانسون")),
        new("biscuit-seeds", new("Seed biscuits", "بسكوت بالبزر")),
        new("kaak-butter", new("Butter kaak", "كعك بزبدة")),
        new("maamoul-walnut", new("Walnut maamoul", "معمول بجوز")),
        new("maamoul-date", new("Date maamoul", "معمول بعجوة")),
        new("date-ajwa", new("Decorated dates", "عجوة تمر مزينة")),
        new("success", new("Succès", "سوكسيه")),
        new("petit-four", new("Petit four", "بيتفور")),
        new("other-bread", new("Other bread", "خبز آخر")),
        new("other-sweets", new("Other sweets", "حلويات أخرى")),
    ];

    /// <summary>The drawing with this name, or null.</summary>
    public static ImageSource? Get(string? key) => key is null || All.All(p => p.Key != key) ? null : Loaded.GetOrAdd(key, Load);

    private static ImageSource? Load(string key)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri($"pack://application:,,,/Gym.UI;component/ProductPictures/{key}.png", UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            return null; // the line icon instead
        }
    }
}
