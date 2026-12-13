using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class TileColorTests
{
    private static byte[] Image(int w, int h, Func<int, int, (byte b, byte g, byte r, byte a)> px)
    {
        var data = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (b, g, r, a) = px(x, y);
                int i = (y * w + x) * 4;
                // premultiplied
                data[i] = (byte)(b * a / 255); data[i + 1] = (byte)(g * a / 255); data[i + 2] = (byte)(r * a / 255); data[i + 3] = a;
            }
        return data;
    }

    private static (int r, int g, int b) Rgb(uint argb) => ((int)(argb >> 16) & 255, (int)(argb >> 8) & 255, (int)argb & 255);

    [Fact]
    public void Pure_red_opaque_gives_reddish_tile()
    {
        var img = Image(64, 64, (_, _) => (0, 0, 200, 255));
        var (top, bottom) = TileColor.Compute(img, 64, 64, 64 * 4);
        var (tr, tg, tb) = Rgb(top);
        var (br, bg, bb) = Rgb(bottom);
        Assert.Equal(250, tr);           // 200 × 1,25
        Assert.Equal(140, br);           // 200 × 0,7
        Assert.True(tg == 0 && tb == 0 && bg == 0 && bb == 0);
        Assert.Equal(0xFFu, top >> 24);
        Assert.Equal(0xFFu, bottom >> 24);
    }

    [Fact]
    public void Top_is_clamped_to_255()
    {
        var img = Image(8, 8, (_, _) => (0, 0, 250, 255));
        var (top, _) = TileColor.Compute(img, 8, 8, 32);
        Assert.Equal(255, Rgb(top).r);
    }

    [Fact]
    public void Fully_transparent_gives_fallback_gray()
    {
        var img = new byte[32 * 32 * 4];
        var (top, bottom) = TileColor.Compute(img, 32, 32, 128);
        Assert.Equal(0xFF555555u, top);
        Assert.Equal(0xFF333333u, bottom);
    }

    [Fact]
    public void Semi_transparent_pixels_below_half_are_ignored()
    {
        var img = Image(16, 16, (x, _) => x < 8 ? ((byte)0, (byte)0, (byte)200, (byte)100) : ((byte)200, (byte)0, (byte)0, (byte)255));
        var (top, _) = TileColor.Compute(img, 16, 16, 64);
        var (r, _, b) = Rgb(top);
        Assert.Equal(0, r);   // czerwone mają alfę 100/255 < 0,5
        Assert.Equal(250, b);
    }

    [Fact]
    public void Gray_icon_gives_neutral_tile()
    {
        var img = Image(32, 32, (_, _) => (128, 128, 128, 255));
        var (r, g, b) = Rgb(TileColor.Compute(img, 32, 32, 128).TopArgb);
        Assert.True(Math.Abs(r - g) < 4 && Math.Abs(g - b) < 4);
    }

    [Fact]
    public void Saturated_pixels_dominate_over_gray()
    {
        var img = Image(64, 64, (x, _) => x < 32 ? ((byte)128, (byte)128, (byte)128, (byte)255) : ((byte)220, (byte)60, (byte)20, (byte)255));
        var (r, _, b) = Rgb(TileColor.Compute(img, 64, 64, 256).TopArgb);
        Assert.True(b > r + 40, $"b={b} r={r}");
    }

    [Fact]
    public void Respects_stride_padding()
    {
        // 4×4 obraz w buforze o szerokości wiersza 32 bajty (16 bajtów dopełnienia z zielonym)
        var buf = new byte[4 * 32];
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++) { int i = y * 32 + x * 4; buf[i + 2] = 200; buf[i + 3] = 255; }
            for (int x = 4; x < 8; x++) { int i = y * 32 + x * 4; buf[i + 1] = 255; buf[i + 3] = 255; }
        }
        var (_, g, _) = Rgb(TileColor.Compute(buf, 4, 4, 32).TopArgb);
        Assert.Equal(0, g);
    }
}
