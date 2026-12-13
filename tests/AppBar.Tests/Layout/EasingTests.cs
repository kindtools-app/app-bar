namespace AppBar.Tests.Layout;

public class EasingTests
{
    [Fact]
    public void Slide_endpoints()
    {
        Assert.Equal(0f, Easing.Slide(0), 3);
        Assert.Equal(1f, Easing.Slide(1), 3);
    }

    [Fact]
    public void Slide_overshoots_slightly() =>
        Assert.Contains(Enumerable.Range(1, 99), i => Easing.Slide(i / 100f) > 1f);

    [Fact]
    public void Slide_is_fast_at_start() => Assert.True(Easing.Slide(0.2f) > 0.5f);

    [Fact]
    public void Linear_bezier_is_identity()
    {
        foreach (var t in new[] { 0.1f, 0.37f, 0.5f, 0.9f })
            Assert.Equal(t, Easing.CubicBezier(1f / 3, 1f / 3, 2f / 3, 2f / 3, t), 3);
    }

    [Fact]
    public void Clamps_outside_unit_interval()
    {
        Assert.Equal(0f, Easing.Slide(-0.5f), 3);
        Assert.Equal(1f, Easing.Slide(1.5f), 3);
    }

    [Fact]
    public void Known_css_ease_value() =>
        Assert.Equal(0.8024f, Easing.CubicBezier(0.25f, 0.1f, 0.25f, 1f, 0.5f), 3); // CSS „ease” w połowie
}
