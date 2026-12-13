namespace AppBar.Core.Items;

/// <summary>Kolor kafelka liczony z pikseli ikony (algorytm ze szkicu <c>szkice/kafelki-v1.html</c>).</summary>
public static class TileColor
{
    private const int Grid = 32;
    private const uint FallbackTop = 0xFF555555, FallbackBottom = 0xFF333333;

    /// <summary>
    /// Gradient kafelka: średnia kolorów ważona nasyceniem (<c>a · (0,15 + sat²)</c>, piksele z alfą &lt; 0,5 pomijane),
    /// góra ×1,25, dół ×0,7. Wejście: BGRA z premnożoną alfą.
    /// </summary>
    public static (uint TopArgb, uint BottomArgb) Compute(ReadOnlySpan<byte> bgraPremul, int width, int height, int stride)
    {
        if (width <= 0 || height <= 0) return (FallbackTop, FallbackBottom);

        double r = 0, g = 0, b = 0, w = 0;
        for (int gy = 0; gy < Grid; gy++)
        {
            int y = gy * height / Grid;
            for (int gx = 0; gx < Grid; gx++)
            {
                int x = gx * width / Grid;
                int i = y * stride + x * 4;
                if (i + 3 >= bgraPremul.Length) continue;
                int a = bgraPremul[i + 3];
                if (a < 128) continue;
                // cofnięcie premnożenia
                double pb = bgraPremul[i] * 255.0 / a, pg = bgraPremul[i + 1] * 255.0 / a, pr = bgraPremul[i + 2] * 255.0 / a;
                double mx = Math.Max(pr, Math.Max(pg, pb)), mn = Math.Min(pr, Math.Min(pg, pb));
                double sat = mx > 0 ? (mx - mn) / mx : 0;
                double wt = a / 255.0 * (0.15 + sat * sat);
                r += pr * wt; g += pg * wt; b += pb * wt; w += wt;
            }
        }
        if (w <= 0) return (FallbackTop, FallbackBottom);
        r /= w; g /= w; b /= w;
        return (Pack(r, g, b, 1.25), Pack(r, g, b, 0.7));
    }

    private static uint Pack(double r, double g, double b, double k)
    {
        static uint C(double v) => (uint)Math.Clamp(Math.Round(v), 0, 255);
        return 0xFF000000u | C(r * k) << 16 | C(g * k) << 8 | C(b * k);
    }
}
