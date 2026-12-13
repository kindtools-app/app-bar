namespace AppBar.Core.Config;

/// <summary>Barwa szkła paska: ciemny dym zabarwiony akcentem w zadanej sile.</summary>
public static class GlassColor
{
    private const float BaseR = 24 / 255f, BaseG = 26 / 255f, BaseB = 34 / 255f;
    /// <summary>Akcent jest przyciemniany – szkło ma zostać ciemne, żeby jasne ikony i podpisy były czytelne.</summary>
    private const float AccentDarken = 0.45f;

    /// <summary>
    /// Kolor RGB (0–1). <paramref name="accentArgb"/> null = akcent Windows (<paramref name="windowsAccentArgb"/>).
    /// Siła 0 = dzisiejszy neutralny dym, 1 = przyciemniony akcent.
    /// </summary>
    public static (float R, float G, float B) Mix(uint? accentArgb, double strength, uint windowsAccentArgb)
    {
        uint a = accentArgb ?? windowsAccentArgb;
        float t = (float)Math.Clamp(strength, 0, 1);
        float r = ((a >> 16) & 0xFF) / 255f * AccentDarken;
        float g = ((a >> 8) & 0xFF) / 255f * AccentDarken;
        float b = (a & 0xFF) / 255f * AccentDarken;
        return (BaseR + (r - BaseR) * t, BaseG + (g - BaseG) * t, BaseB + (b - BaseB) * t);
    }

    /// <summary>Wartość rejestru <c>DWM\AccentColor</c> (0xAABBGGRR) → 0xAARRGGBB.</summary>
    public static uint FromDwmAbgr(uint abgr) =>
        (abgr & 0xFF00FF00) | ((abgr & 0xFF) << 16) | ((abgr >> 16) & 0xFF);
}
