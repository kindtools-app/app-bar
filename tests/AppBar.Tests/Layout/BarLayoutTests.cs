namespace AppBar.Tests.Layout;

public class BarLayoutTests
{
    private static readonly LayoutMetrics M = new();

    [Fact]
    public void Compute_all_ones_matches_static_width()
    {
        var kinds = new[] { SlotKind.Item, SlotKind.Item, SlotKind.Separator, SlotKind.Item };
        var c = new float[4];
        float w = BarLayout.Compute(kinds, new float[] { 1, 1, 1, 1 }, M, c);
        Assert.Equal(12 + 44 + 8 + 44 + 8 + (2 + 1 + 2) + 8 + 44 + 12, w, 3);
        Assert.Equal(12 + 22, c[0], 3);
        Assert.Equal(12 + 44 + 8 + 22, c[1], 3);
        Assert.Equal(12 + 44 + 8 + 44 + 8 + 2.5f, c[2], 3);
    }

    [Fact]
    public void Compute_scaled_item_widens_bar()
    {
        var kinds = new[] { SlotKind.Item, SlotKind.Item };
        var c = new float[2];
        float w = BarLayout.Compute(kinds, new float[] { 1.5f, 1 }, M, c);
        Assert.Equal(12 + 66 + 8 + 44 + 12, w, 3);
        Assert.Equal(12 + 33, c[0], 3);
    }

    [Fact]
    public void Compute_separator_ignores_scale()
    {
        var kinds = new[] { SlotKind.Separator };
        var c = new float[1];
        float w = BarLayout.Compute(kinds, new float[] { 2 }, M, c);
        Assert.Equal(12 + 5 + 12, w, 3);
    }

    [Fact]
    public void Compute_empty_bar_is_padding_only()
    {
        float w = BarLayout.Compute(ReadOnlySpan<SlotKind>.Empty, ReadOnlySpan<float>.Empty, M, Span<float>.Empty);
        Assert.Equal(24, w, 3);
    }

    [Fact]
    public void IndexAt_finds_item_under_x()
    {
        var kinds = new[] { SlotKind.Item, SlotKind.Separator, SlotKind.Item };
        var scales = new float[] { 1, 1, 1 };
        var c = new float[3];
        BarLayout.Compute(kinds, scales, M, c);
        Assert.Equal(0, BarLayout.IndexAt(kinds, c, scales, M, c[0]));
        Assert.Equal(0, BarLayout.IndexAt(kinds, c, scales, M, c[0] - 21));
        Assert.Equal(2, BarLayout.IndexAt(kinds, c, scales, M, c[2] + 21));
    }

    [Fact]
    public void IndexAt_returns_minus_one_on_separator_and_outside()
    {
        var kinds = new[] { SlotKind.Item, SlotKind.Separator, SlotKind.Item };
        var scales = new float[] { 1, 1, 1 };
        var c = new float[3];
        BarLayout.Compute(kinds, scales, M, c);
        Assert.Equal(-1, BarLayout.IndexAt(kinds, c, scales, M, c[1]));
        Assert.Equal(-1, BarLayout.IndexAt(kinds, c, scales, M, 2));
        Assert.Equal(-1, BarLayout.IndexAt(kinds, c, scales, M, c[2] + 40));
    }

    [Theory]
    [InlineData(-50f, 0)]
    [InlineData(10f, 0)]
    [InlineData(40f, 1)]
    [InlineData(95f, 2)]
    [InlineData(500f, 3)]
    public void InsertIndex_counts_centers_left_of_drop(float x, int expected)
    {
        float[] centers = [30f, 80f, 130f];
        Assert.Equal(expected, BarLayout.InsertIndex(centers, x));
    }

    [Fact]
    public void InsertIndex_on_empty_bar_is_zero()
    {
        Assert.Equal(0, BarLayout.InsertIndex([], 100f));
    }

    [Fact]
    public void IndexAt_with_separators_finds_separator_for_dragging()
    {
        var kinds = new[] { SlotKind.Item, SlotKind.Separator, SlotKind.Item };
        var scales = new float[] { 1, 1, 1 };
        var c = new float[3];
        BarLayout.Compute(kinds, scales, M, c);
        Assert.Equal(1, BarLayout.IndexAt(kinds, c, scales, M, c[1], includeSeparators: true));
        Assert.Equal(1, BarLayout.IndexAt(kinds, c, scales, M, c[1] + M.Gap / 2, includeSeparators: true));
        Assert.Equal(0, BarLayout.IndexAt(kinds, c, scales, M, c[0], includeSeparators: true));
    }
}
