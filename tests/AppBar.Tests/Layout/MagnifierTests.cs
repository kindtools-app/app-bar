namespace AppBar.Tests.Layout;

public class MagnifierTests
{
    private static readonly LayoutMetrics M = new();
    private const float Unit = 52, Max = 1.7f, Range = 2.5f;

    private static float[] Run(SlotKind[] kinds, float? mouseX)
    {
        var c = new float[kinds.Length];
        BarLayout.Compute(kinds, Enumerable.Repeat(1f, kinds.Length).ToArray(), M, c);
        var t = new float[kinds.Length];
        Magnifier.Targets(kinds, c, mouseX, Unit, Max, Range, t);
        return t;
    }

    private static float[] Centers(SlotKind[] kinds)
    {
        var c = new float[kinds.Length];
        BarLayout.Compute(kinds, Enumerable.Repeat(1f, kinds.Length).ToArray(), M, c);
        return c;
    }

    private static readonly SlotKind[] Five = Enumerable.Repeat(SlotKind.Item, 5).ToArray();

    [Fact]
    public void Peak_under_cursor_and_symmetric()
    {
        var t = Run(Five, Centers(Five)[2]);
        Assert.Equal(1.7f, t[2], 3);
        Assert.Equal(t[1], t[3], 3);
        Assert.True(t[1] > 1 && t[1] < 1.7f);
    }

    [Fact]
    public void Beyond_range_is_one()
    {
        var t = Run(Five, Centers(Five)[0]);
        Assert.Equal(1f, t[3], 3); // 3 jednostki > zasięg 2,5
        Assert.Equal(1f, t[4], 3);
    }

    [Fact]
    public void Smoothstep_value_at_half_range()
    {
        var c = Centers(Five);
        var t = new float[5];
        Magnifier.Targets(Five, c, c[2] + 1.25f * Unit, Unit, Max, Range, t);
        Assert.Equal(1.35f, t[2], 3); // d = 1,25 ⇒ t = 0,5 ⇒ smoothstep 0,5 ⇒ 1 + 0,7·0,5
    }

    [Fact]
    public void No_mouse_all_one()
    {
        Assert.All(Run(Five, null), v => Assert.Equal(1f, v, 3));
    }

    [Fact]
    public void Separator_never_scales()
    {
        var kinds = new[] { SlotKind.Item, SlotKind.Separator, SlotKind.Item };
        var t = Run(kinds, Centers(kinds)[1]);
        Assert.Equal(1f, t[1], 3);
        Assert.True(t[0] > 1);
    }
}
