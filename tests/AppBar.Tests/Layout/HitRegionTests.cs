using System.Drawing;
using AppBar.Core.Layout;

namespace AppBar.Tests.Layout;

public class HitRegionTests
{
    private static readonly Rectangle Glass = Rectangle.FromLTRB(100, 0, 500, 68);

    [Fact]
    public void Tiles_inside_glass_add_nothing()
    {
        var output = new List<Rectangle>();
        HitRegion.Build(Glass, [Rectangle.FromLTRB(120, 16, 164, 60)], output);
        Assert.Equal([Glass], output);
    }

    [Fact]
    public void Magnified_tile_adds_only_its_part_below_glass()
    {
        var output = new List<Rectangle>();
        HitRegion.Build(Glass, [Rectangle.FromLTRB(200, 16, 275, 93)], output);
        Assert.Equal([Glass, Rectangle.FromLTRB(200, 68, 275, 93)], output);
    }

    [Fact]
    public void Band_between_tiles_below_glass_is_not_covered()
    {
        var output = new List<Rectangle>();
        HitRegion.Build(Glass, [Rectangle.FromLTRB(200, 16, 260, 80), Rectangle.FromLTRB(270, 16, 340, 93)], output);
        Assert.DoesNotContain(output, r => r.Contains(265, 75));
        Assert.Contains(output, r => r.Contains(230, 75));
        Assert.Contains(output, r => r.Contains(300, 90));
    }

    [Fact]
    public void Hidden_bar_has_empty_region()
    {
        var output = new List<Rectangle> { Glass };
        HitRegion.Build(Rectangle.FromLTRB(100, 0, 500, -5), [Rectangle.FromLTRB(200, -60, 260, -10)], output);
        Assert.Empty(output);
    }
}
