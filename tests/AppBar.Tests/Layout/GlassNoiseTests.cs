using AppBar.Core.Layout;

namespace AppBar.Tests.Layout;

public class GlassNoiseTests
{
    [Fact]
    public void SameSeedGivesSamePixels()
    {
        var a = GlassNoise.Create(64, 16, seed: 7, alpha: 10);
        var b = GlassNoise.Create(64, 16, seed: 7, alpha: 10);
        Assert.Equal(a, b);
    }

    [Fact]
    public void DifferentSeedGivesDifferentPixels()
    {
        Assert.NotEqual(GlassNoise.Create(64, 16, 1, 10), GlassNoise.Create(64, 16, 2, 10));
    }

    [Fact]
    public void EveryPixelHasGivenAlphaAndValidPremultipliedGrey()
    {
        var px = GlassNoise.Create(50, 20, 3, alpha: 12);
        Assert.Equal(50 * 20 * 4, px.Length);
        for (int i = 0; i < px.Length; i += 4)
        {
            Assert.Equal(12, px[i + 3]);
            Assert.True(px[i] <= 12, $"kanał ponad alfą w pikselu {i / 4}");
            Assert.Equal(px[i], px[i + 1]);
            Assert.Equal(px[i], px[i + 2]);
        }
    }

    [Fact]
    public void GreyLevelsAreSpreadNotFlat()
    {
        var px = GlassNoise.Create(128, 64, 5, alpha: 255);
        var levels = new HashSet<byte>();
        long sum = 0;
        for (int i = 0; i < px.Length; i += 4) { levels.Add(px[i]); sum += px[i]; }
        double mean = sum / (px.Length / 4.0);
        Assert.True(levels.Count > 200, $"tylko {levels.Count} poziomów szarości");
        Assert.InRange(mean, 110, 145);
    }
}
