using System.Windows;
using System.Windows.Controls;

namespace Gym.UI.Controls;

/// <summary>The shop's name, "دينيز", in Amiri Bold and the gold of the logo (the darker gold by day).</summary>
public sealed class Wordmark : TextBlock
{
    public Wordmark()
    {
        Text = "دينيز";
        FontWeight = FontWeights.Bold;
        SetResourceReference(FontFamilyProperty, "Font.Name");
        SetResourceReference(ForegroundProperty, "Brush.Wordmark");
    }
}
