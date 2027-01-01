using AppBar.Core.Config;

namespace AppBar.Tests.Config;

public class SettingsMergeTests
{
    private static readonly BarItem A = new("a", ItemKind.Program, @"C:\a.exe", "A");
    private static readonly BarItem B = new("b", ItemKind.Folder, @"D:\B", "B");
    private static readonly BarItem C = new("c", ItemKind.File, @"D:\c.xlsx", "C");

    [Fact]
    public void WithOptions_keeps_items_from_file()
    {
        var file = new AppSettings { Items = [A, B] };
        var options = new AppSettings { MaxScale = 2, GlassOpacity = 0.6, AccentArgb = 0xFF112233, AccentStrength = 0.5, Items = [] };
        var r = SettingsMerge.WithOptions(file, new AppSettings(), options);
        Assert.Equal([A, B], r.Items);
        Assert.Equal(2, r.MaxScale);
        Assert.Equal(0.6, r.GlassOpacity);
        Assert.Equal(0xFF112233u, r.AccentArgb);
        Assert.Equal(0.5, r.AccentStrength);
    }

    [Fact]
    public void WithItems_keeps_options_from_file()
    {
        var file = new AppSettings { GlassOpacity = 0.5, MaxScale = 2.2, Items = [A] };
        var r = SettingsMerge.WithItems(file, [C]);
        Assert.Equal(0.5, r.GlassOpacity);
        Assert.Equal(2.2, r.MaxScale);
        Assert.Equal([C], r.Items);
    }

    [Fact]
    public void Options_change_does_not_touch_items()
    {
        Assert.True(SettingsMerge.SameItems([A, B], [A with { }, B with { }]));
        Assert.False(SettingsMerge.SameItems([A, B], [B, A]));
        Assert.False(SettingsMerge.SameItems([A], [A with { DisplayName = "X" }]));
        Assert.False(SettingsMerge.SameItems([A], [A, B]));
    }

    [Fact]
    public void SliderDefaults_resets_only_slider_values()
    {
        var item = new BarItem("a", ItemKind.Folder, "D:/X", "X");
        var s = new AppSettings
        {
            MaxScale = 2.3, WaveRange = 3.5, RevealDelayMs = 900, HideDelayMs = 50, GlassOpacity = 0.5, AccentStrength = 0.9,
            AccentArgb = 0xFF881798, HideInFullscreen = false, Items = [item],
        };
        var d = new AppSettings();
        var r = SettingsMerge.SliderDefaults(s);
        Assert.Equal(d.MaxScale, r.MaxScale);
        Assert.Equal(d.WaveRange, r.WaveRange);
        Assert.Equal(d.RevealDelayMs, r.RevealDelayMs);
        Assert.Equal(d.HideDelayMs, r.HideDelayMs);
        Assert.Equal(d.GlassOpacity, r.GlassOpacity);
        Assert.Equal(d.AccentStrength, r.AccentStrength);
        Assert.Equal(0xFF881798u, r.AccentArgb); // kolor, pełny ekran i pozycje zostają
        Assert.False(r.HideInFullscreen);
        Assert.Equal(item, Assert.Single(r.Items));
    }
}
