using System.Drawing;

namespace AppBar.Core.Layout;

/// <summary>
/// Obszar kliku paska: szkło plus te części powiększonych kafelków, które wystają pod szkło.
/// Przezroczyste miejsce pod szkłem między kafelkami musi przepuszczać kliknięcia do okien pod spodem.
/// </summary>
public static class HitRegion
{
    public static void Build(Rectangle glass, ReadOnlySpan<Rectangle> tiles, List<Rectangle> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Clear();
        if (glass.Bottom <= 0 || glass.Width <= 0) return; // pasek schowany za górną krawędzią
        output.Add(glass);
        foreach (var t in tiles)
            if (t.Bottom > glass.Bottom && t.Width > 0)
                output.Add(Rectangle.FromLTRB(t.Left, glass.Bottom, t.Right, t.Bottom));
    }
}
