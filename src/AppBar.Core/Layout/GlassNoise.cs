namespace AppBar.Core.Layout;

/// <summary>
/// Drobny szum „szkła” kładziony na rozmycie (Win10 akryl ignoruje region okna, więc tło to rozmycie
/// + własny odcień + ten szum). Szare piksele BGRA z premnożoną alfą, deterministyczne dla ziarna.
/// </summary>
public static class GlassNoise
{
    public static byte[] Create(int width, int height, uint seed, byte alpha)
    {
        var px = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            uint h = Hash((uint)i ^ (seed * 0x9E3779B9u));
            byte grey = (byte)((h >> 24) * alpha / 255);
            int o = i * 4;
            px[o] = px[o + 1] = px[o + 2] = grey;
            px[o + 3] = alpha;
        }
        return px;
    }

    // lowbias32 (Chris Wellons) – szybki, dobrze mieszający hash
    private static uint Hash(uint x)
    {
        x ^= x >> 16;
        x *= 0x7FEB352Du;
        x ^= x >> 15;
        x *= 0x846CA68Bu;
        x ^= x >> 16;
        return x;
    }
}
