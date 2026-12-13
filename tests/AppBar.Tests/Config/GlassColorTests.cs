using AppBar.Core.Config;

namespace AppBar.Tests.Config;

public class GlassColorTests
{
    private static void Near(float expected, float actual) => Assert.Equal(expected, actual, 4);

    [Fact]
    public void Zero_strength_is_todays_smoke()
    {
        var (r, g, b) = GlassColor.Mix(0xFFFF0000, 0, 0);
        Near(24 / 255f, r); Near(26 / 255f, g); Near(34 / 255f, b);
    }

    [Fact]
    public void Full_strength_is_darkened_accent()
    {
        var (r, g, b) = GlassColor.Mix(0xFFFF0000, 1, 0);
        Near(0.45f, r); Near(0, g); Near(0, b);
    }

    [Fact]
    public void Null_accent_uses_windows_accent()
    {
        var (r, g, b) = GlassColor.Mix(null, 1, 0xFF0000FF);
        Near(0, r); Near(0, g); Near(0.45f, b);
    }

    [Fact]
    public void FromDwmAbgr_swaps_channels()
    {
        Assert.Equal(0xFF0078D4u, GlassColor.FromDwmAbgr(0xFFD47800));
    }
}
