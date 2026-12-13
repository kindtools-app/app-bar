using System.Drawing;
using AppBar.Core.Layout;

namespace AppBar.Tests.Layout;

public class ReorderLayoutTests
{
    private static readonly SlotKind[] Kinds = [SlotKind.Item, SlotKind.Item, SlotKind.Separator, SlotKind.Item];
    private static readonly LayoutMetrics M = new();

    private static (float[] Centers, float Width) Rest()
    {
        var c = new float[Kinds.Length];
        float w = BarLayout.Compute(Kinds, [1, 1, 1, 1], M, c);
        return (c, w);
    }

    [Theory]
    [InlineData(0, 1, "b,a,c,d")]
    [InlineData(0, 2, "b,c,a,d")]
    [InlineData(3, 0, "d,a,b,c")]
    [InlineData(1, 1, "a,b,c,d")]
    [InlineData(0, 3, "b,c,d,a")]
    public void Move_reorders(int from, int at, string expected) =>
        Assert.Equal(expected, string.Join(",", Reorder.Move(["a", "b", "c", "d"], from, at)));

    [Fact]
    public void Move_single_item_is_noop() => Assert.Equal(["a"], Reorder.Move(["a"], 0, 0));

    [Fact]
    public void Centers_without_gap_equal_rest_layout()
    {
        var (rest, restW) = Rest();
        var c = new float[Kinds.Length];
        float w = ReorderLayout.Centers(Kinds, 1, null, M, c);
        Assert.Equal(restW, w);
        Assert.Equal(rest, c);
    }

    [Fact]
    public void Gap_at_start_shifts_others_right()
    {
        var (rest, _) = Rest();
        var c = new float[Kinds.Length];
        ReorderLayout.Centers(Kinds, 3, 0, M, c);
        Assert.Equal(rest[0], c[3]);  // luka na pierwszym miejscu
        Assert.Equal(rest[1], c[0]);  // ikony tej samej szerokości przesunięte o jedno miejsce
        Assert.Equal(rest[0] + 2 * M.Unit, c[1]);
    }

    [Fact]
    public void Width_is_same_for_every_gap()
    {
        var (_, restW) = Rest();
        var c = new float[Kinds.Length];
        foreach (int? gap in new int?[] { null, 0, 1, 2, 3 })
            Assert.Equal(restW, ReorderLayout.Centers(Kinds, 0, gap, M, c), 3);
    }

    [Theory]
    [InlineData(-500f, 0)]
    [InlineData(5000f, 3)]
    public void Target_beyond_edges_is_first_or_last(float x, int expected) =>
        Assert.Equal(expected, ReorderLayout.TargetIndex(Kinds, 1, M, x));

    [Fact]
    public void Target_at_own_place_gives_own_index()
    {
        var (rest, _) = Rest();
        Assert.Equal(1, ReorderLayout.TargetIndex(Kinds, 1, M, rest[1]));
        Assert.Equal(3, ReorderLayout.TargetIndex(Kinds, 3, M, rest[3]));
    }

    [Fact]
    public void Target_past_neighbour_center_moves_one_place()
    {
        var (rest, _) = Rest();
        Assert.Equal(1, ReorderLayout.TargetIndex(Kinds, 0, M, rest[1] + 1));
        Assert.Equal(0, ReorderLayout.TargetIndex(Kinds, 0, M, rest[1] - 1));
    }

    [Fact]
    public void Over_bar_depends_only_on_height()
    {
        var bar = new RectangleF(800, 8, 300, 60);
        Assert.True(ReorderLayout.IsOverBar(bar, new PointF(10, 70), 8));
        Assert.False(ReorderLayout.IsOverBar(bar, new PointF(900, 80), 8));
    }

    [Fact]
    public void Insert_gap_widens_bar_and_shifts_items_after_it()
    {
        var (rest, restW) = Rest();
        var c = new float[Kinds.Length];
        float w = ReorderLayout.CentersWithInsert(Kinds, 1, SlotKind.Item, M, c);
        Assert.Equal(restW + M.BaseSize + M.Gap, w, 3);
        Assert.Equal(rest[0], c[0]);
        Assert.Equal(rest[1] + M.Unit, c[1]);
        Assert.Equal(rest[3] + M.Unit, c[3]);
    }

    [Fact]
    public void Insert_without_gap_is_rest_layout()
    {
        var (rest, restW) = Rest();
        var c = new float[Kinds.Length];
        Assert.Equal(restW, ReorderLayout.CentersWithInsert(Kinds, null, SlotKind.Item, M, c), 3);
        Assert.Equal(rest, c);
    }

    [Fact]
    public void Insert_gap_at_end_keeps_items()
    {
        var (rest, restW) = Rest();
        var c = new float[Kinds.Length];
        Assert.Equal(restW + M.BaseSize + M.Gap, ReorderLayout.CentersWithInsert(Kinds, 4, SlotKind.Item, M, c), 3);
        Assert.Equal(rest, c);
    }
}
