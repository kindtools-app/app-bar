using AppBar.Core.Layout;

namespace AppBar.Tests.Layout;

public class TwoRowsTests
{
    private static readonly LayoutMetrics M = new();
    private const SlotKind I = SlotKind.Item, S = SlotKind.Separator;

    // górny rząd: 5 ikon, separator, 2 ikony; dolny: 4 ikony
    private static readonly SlotKind[] Kinds = [I, I, I, I, I, S, I, I, I, I, I, I];
    private static readonly int[] Rows = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1];

    private static float[] Rest(out float width)
    {
        var c = new float[Kinds.Length];
        width = TwoRows.Rest(Kinds, Rows, M, c);
        return c;
    }

    /// <summary>Jedna klatka fali jak w programie: cele z układu spoczynkowego, skale ustalone.</summary>
    private static (float[] Centers, float[] Scales, float Left, float Right) At(int row, float x, float maxScale = TwoRows.MaxScale, float progress = 1)
    {
        var rest = Rest(out _);
        var scales = new float[Kinds.Length];
        Magnifier.Targets(Kinds, rest, x, M.Unit, maxScale, 2.5f, scales);
        for (int i = 0; i < scales.Length; i++) scales[i] = Rows[i] == row ? 1 + (scales[i] - 1) * progress : 1;
        var c = new float[Kinds.Length];
        var (l, r) = TwoRows.Wave(Kinds, Rows, scales, row == 0 ? x : 0, row == 1 ? x : 0, M, c);
        return (c, scales, l, r);
    }

    [Fact]
    public void Rows_are_centered_and_the_wider_one_sets_the_width()
    {
        var c = Rest(out float width);
        Assert.Equal(7 * 44 + 5 + 7 * 8 + 24, width, 3);
        Assert.Equal(0, c[8] + c[11], 3);
        Assert.Equal(52, c[9] - c[8], 3);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(0.4f)] // w połowie narastania fali
    public void Icon_under_the_cursor_is_always_the_one_whose_place_it_is(float progress)
    {
        var rest = Rest(out _);
        for (int row = 0; row < 2; row++)
        for (float x = -230; x <= 230; x += 0.5f)
        {
            var (c, scales, _, _) = At(row, x, progress: progress);
            int expected = TwoRows.IndexAt(Kinds, Rows, rest, Enumerable.Repeat(1f, Kinds.Length).ToArray(), M, row, x);
            int hit = TwoRows.IndexAt(Kinds, Rows, c, scales, M, row, x);
            if (expected >= 0 && hit != expected)
                Assert.True(Math.Abs(Math.Abs(x - rest[expected]) - (Kinds[expected] == S ? 6.5f : 26)) < 0.01f, $"rząd {row}, x {x}: {hit} zamiast {expected}");
        }
    }

    [Fact]
    public void Other_row_does_not_move()
    {
        var rest = Rest(out _);
        for (float x = -200; x <= 200; x += 7)
        {
            var (c, _, _, _) = At(0, x);
            for (int i = 8; i < 12; i++) Assert.Equal(rest[i], c[i], 3);
        }
    }

    [Fact]
    public void Wave_moves_smoothly_with_the_cursor()
    {
        var before = At(0, -200).Centers;
        for (float x = -199.5f; x <= 200; x += 0.5f)
        {
            var now = At(0, x).Centers;
            for (int i = 0; i < 8; i++) Assert.True(Math.Abs(now[i] - before[i]) < 1.5f, $"skok {now[i] - before[i]} przy {x}");
            before = now;
        }
    }

    [Fact]
    public void Glass_covers_the_spread_icons()
    {
        for (float x = -200; x <= 200; x += 5)
        {
            var (c, s, l, r) = At(0, x);
            for (int i = 0; i < Kinds.Length; i++)
            {
                float half = Kinds[i] == S ? 2.5f : 22 * s[i];
                Assert.True(c[i] - half >= l + M.PadX - 0.01f && c[i] + half <= r - M.PadX + 0.01f);
            }
        }
    }

    [Fact]
    public void Biggest_icons_stay_out_of_the_other_row_and_on_the_screen()
    {
        const float s = TwoRows.MaxScale;
        float top = TwoRows.TileTop(0, s, M), bottom = TwoRows.TileTop(1, s, M);
        Assert.True(top + 44 * s <= M.PadY + 44 + M.Gap);   // nad dolnym rzędem
        Assert.True(bottom >= M.PadY + 44);                 // pod górnym rzędem
        Assert.True(top >= -8);                             // pasek stoi 8 px pod krawędzią ekranu
        Assert.Equal(M.PadY, TwoRows.TileTop(0, 1, M));
        Assert.Equal(M.PadY + 52, TwoRows.TileTop(1, 1, M));
        Assert.Equal(112, TwoRows.Height(M));
        Assert.Equal(0, TwoRows.RowAt(55.9f, M));
        Assert.Equal(1, TwoRows.RowAt(56, M));
    }

    [Fact]
    public void Dragged_icon_leaves_its_row_and_opens_a_gap_in_the_other()
    {
        var c = new float[Kinds.Length];
        TwoRows.Rest(Kinds, Rows, M, c, moved: 0, gap: new RowSlot(1, 2));
        Assert.Equal(new[] { 8, 9, 0, 10, 11 }, new[] { 0, 8, 9, 10, 11 }.OrderBy(i => c[i]));
        Assert.Equal(-c[8], c[11], 3);
        Assert.Equal(-(c[1] - 22), c[7] + 22, 3); // górny rząd się zwarł i dalej stoi na środku
    }

    [Fact]
    public void Drop_place_does_not_depend_on_where_the_gap_is()
    {
        var rest = Rest(out _);
        Assert.Equal(new RowSlot(1, 0), TwoRows.SlotAt(Kinds, Rows, 0, M, 1, rest[8] - 5));
        Assert.Equal(new RowSlot(1, 4), TwoRows.SlotAt(Kinds, Rows, 0, M, 1, 500));
        Assert.Equal(new RowSlot(0, 2), TwoRows.SlotAt(Kinds, Rows, 2, M, 0, rest[2] + 10)); // na swoim miejscu
        Assert.Equal(2, TwoRows.ListIndex(Rows, 2, new RowSlot(0, 2)));
        Assert.Equal(7 + 1, TwoRows.ListIndex(Rows, 2, new RowSlot(1, 1)));
        Assert.Equal(8 + 1, TwoRows.ListIndex(Rows, 9, new RowSlot(1, 1)));
    }

    [Fact]
    public void Empty_second_row_takes_the_first_icon()
    {
        SlotKind[] kinds = [I, I];
        int[] rows = [0, 0];
        var slot = TwoRows.SlotAt(kinds, rows, 0, M, 1, 300);
        Assert.Equal(new RowSlot(1, 0), slot);
        Assert.Equal(1, TwoRows.ListIndex(rows, 0, slot));
        var c = new float[2];
        TwoRows.Rest(kinds, rows, M, c, 0, slot);
        Assert.Equal([0f, 0f], c);
    }
}
