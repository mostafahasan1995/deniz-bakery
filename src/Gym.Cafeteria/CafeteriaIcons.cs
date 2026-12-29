using System.Windows.Media;
using Gym.UI;

namespace Gym.Cafeteria;

/// <summary>Line icons for the product categories (24 x 24 grid, like <see cref="UiIcons"/>).</summary>
public static class CafeteriaIcons
{
    /// <summary>A cup with a straw.</summary>
    public static Geometry Drink { get; } = Make("M6.5,8 h11 l-1.3,11.2 a1.5,1.5 0 0 1 -1.5,1.3 H9.3 a1.5,1.5 0 0 1 -1.5,-1.3 Z M5.5,8 h13 M12.5,8 l1.5,-5 h3");

    /// <summary>A shaker bottle.</summary>
    public static Geometry Shake { get; } = Make("M8,8.5 h8 v10.5 a2,2 0 0 1 -2,2 h-4 a2,2 0 0 1 -2,-2 Z M9,8.5 v-3 a2.5,2.5 0 0 1 2.5,-2.5 h1 a2.5,2.5 0 0 1 2.5,2.5 v3 M8,13 h8");

    /// <summary>A snack bar.</summary>
    public static Geometry Snack { get; } = Make("M4.5,8 h15 a1.5,1.5 0 0 1 1.5,1.5 v5 a1.5,1.5 0 0 1 -1.5,1.5 h-15 a1.5,1.5 0 0 1 -1.5,-1.5 v-5 a1.5,1.5 0 0 1 1.5,-1.5 Z M8.5,8 v8 M15.5,8 v8");

    /// <summary>A supplement tub.</summary>
    public static Geometry Supplement { get; } = Make("M6.5,8.5 h11 v10 a2.5,2.5 0 0 1 -2.5,2.5 h-6 a2.5,2.5 0 0 1 -2.5,-2.5 Z M7.5,4 h9 a1,1 0 0 1 1,1 v3.5 h-11 V5 a1,1 0 0 1 1,-1 Z M9.5,13 h5 M9.5,16 h5");

    /// <summary>A loaf with its cuts.</summary>
    public static Geometry Bread { get; } = Make("M4,11.5 a4,4 0 0 1 4,-4 h8 a4,4 0 0 1 4,4 v5 a1.5,1.5 0 0 1 -1.5,1.5 h-13 a1.5,1.5 0 0 1 -1.5,-1.5 Z M9,8 l-1.5,3.5 M13,8 l-1.5,3.5 M17,8 l-1.5,3.5");

    /// <summary>A cake with a candle.</summary>
    public static Geometry Cake { get; } = Make("M4.5,20 h15 v-7 a2,2 0 0 0 -2,-2 h-11 a2,2 0 0 0 -2,2 Z M4.5,15.5 c2.5,2 5,2 7.5,0 c2.5,2 5,2 7.5,0 M12,11 v-4 M12,4 v0.5");

    /// <summary>A croissant.</summary>
    public static Geometry Pastry { get; } = Make("M3.5,16.5 c0,-7 4,-10.5 8.5,-10.5 c4.5,0 8.5,3.5 8.5,10.5 c-2.5,0.5 -4,-1 -4.5,-3 c-2,-1.5 -6,-1.5 -8,0 c-0.5,2 -2,3.5 -4.5,3 Z M10,6.3 l-1,6.4 M14,6.3 l1,6.4");

    /// <summary>A box of sweets.</summary>
    public static Geometry SweetsBox { get; } = Make("M4,9.5 h16 v9 a1.5,1.5 0 0 1 -1.5,1.5 h-13 a1.5,1.5 0 0 1 -1.5,-1.5 Z M3,6 h18 v3.5 h-18 Z M12,6 v14");

    /// <summary>The icon for a category by its English name (the bakery's, and Drinks, Shakes, Snacks, Supplements), else a tag.</summary>
    public static Geometry ForCategory(string? categoryNameEn)
    {
        var name = categoryNameEn?.Trim().ToUpperInvariant() ?? "";
        return name switch
        {
            _ when name.Contains("BREAD", StringComparison.Ordinal) => Bread,
            _ when name.Contains("CAKE", StringComparison.Ordinal) => Cake,
            _ when name.Contains("PASTR", StringComparison.Ordinal) => Pastry,
            _ when name.Contains("BOX", StringComparison.Ordinal) => SweetsBox,
            _ when name.Contains("DRINK", StringComparison.Ordinal) => Drink,
            _ when name.Contains("SHAKE", StringComparison.Ordinal) => Shake,
            _ when name.Contains("SNACK", StringComparison.Ordinal) => Snack,
            _ when name.Contains("SUPPLEMENT", StringComparison.Ordinal) => Supplement,
            _ => UiIcons.Tag,
        };
    }

    private static Geometry Make(string pathData)
    {
        var geometry = Geometry.Parse(pathData);
        geometry.Freeze();
        return geometry;
    }
}
