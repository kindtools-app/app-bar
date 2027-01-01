using AppBar.Core.Config;
using Microsoft.Extensions.Time.Testing;

namespace AppBar.Tests.Config;

public sealed class SettingsStoreTests : IDisposable
{
    // katalog tymczasowy obok testów (dysk D), nie %TEMP% na C
    private readonly string dir = Path.Combine(AppContext.BaseDirectory, "tmp-settings", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));

    private string PathJson => Path.Combine(dir, "settings.json");
    private SettingsStore Store() => new(PathJson, time);

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    [Fact]
    public void Missing_file_returns_defaults()
    {
        var s = Store().Load();
        Assert.Equal(1.7, s.MaxScale);
        Assert.Equal(2.5, s.WaveRange);
        Assert.Equal(150, s.RevealDelayMs);
        Assert.Equal(350, s.HideDelayMs);
        Assert.True(s.HideInFullscreen);
        Assert.Empty(s.Items);
        Assert.Equal(0.82, s.GlassOpacity, 5);
        Assert.Null(s.AccentArgb);
        Assert.Equal(0, s.AccentStrength);
    }

    [Theory]
    [InlineData("""{ "glassOpacity": 0.1, "accentStrength": 3 }""", 0.40, 1.0)]
    [InlineData("""{ "glassOpacity": 5, "accentStrength": -1 }""", 1.0, 0.0)]
    public void New_fields_are_clamped(string json, double opacity, double strength)
    {
        var s = LoadJson(json);
        Assert.Equal(opacity, s.GlassOpacity, 5);
        Assert.Equal(strength, s.AccentStrength, 5);
    }

    [Fact]
    public void Update_on_locked_file_throws_and_keeps_items()
    {
        var item = new BarItem("a", ItemKind.Folder, @"D:\X", "X");
        Store().Save(new AppSettings { Items = [item] });
        string before = File.ReadAllText(PathJson);
        using (new FileStream(PathJson, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => Store().Update(f => SettingsMerge.WithOptions(f, new AppSettings(), new AppSettings { MaxScale = 2 })));
        }
        Assert.Equal(before, File.ReadAllText(PathJson));
    }

    [Fact]
    public async Task UpdateWithRetry_waits_for_a_short_lock()
    {
        Store().Save(new AppSettings { Items = [new BarItem("a", ItemKind.Folder, @"D:\X", "X")] });
        var locked = new FileStream(PathJson, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var release = Task.Run(async () => { await Task.Delay(120); locked.Dispose(); });
        var saved = Store().UpdateWithRetry(f => f with { MaxScale = 2 }, attempts: 20, delayMs: 25);
        await release;
        Assert.Equal(2, saved.MaxScale);
        Assert.Single(Store().Load().Items);
    }

    [Fact]
    public async Task Concurrent_updates_from_two_writers_lose_nothing()
    {
        Store().Save(new AppSettings());
        const int n = 40;
        var bar = Task.Run(() =>
        {
            for (int i = 0; i < n; i++)
                Store().UpdateWithRetry(f => SettingsMerge.WithItems(f, [.. f.Items, new BarItem($"i{i}", ItemKind.Folder, $@"D:\{i}", $"{i}")]), 50, 10);
        });
        var window = Task.Run(() =>
        {
            for (int i = 0; i < n; i++)
                Store().UpdateWithRetry(f => f with { RevealDelayMs = f.RevealDelayMs + 1 }, 50, 10);
        });
        await Task.WhenAll(bar, window);
        var s = Store().Load();
        Assert.Equal(n, s.Items.Count);
        Assert.Equal(150 + n, s.RevealDelayMs);
    }

    [Fact]
    public void Old_file_without_new_fields_gets_defaults()
    {
        var s = LoadJson("""{ "maxScale": 1.9, "items": [] }""");
        Assert.Equal(1.9, s.MaxScale, 5);
        Assert.Equal(0.82, s.GlassOpacity, 5);
        Assert.Equal(0, s.AccentStrength);
        Assert.Null(s.AccentArgb);
        Assert.Equal(2.5, s.WaveRange, 5);
        Assert.True(s.HideInFullscreen);
        Assert.Equal(150, s.RevealDelayMs);
    }

    [Fact]
    public void Roundtrip_preserves_accent()
    {
        Store().Save(new AppSettings { AccentArgb = 0xFF0078D4 });
        Assert.Equal(0xFF0078D4, Store().Load().AccentArgb);
        Store().Save(new AppSettings());
        Assert.DoesNotContain("accentArgb", File.ReadAllText(PathJson), StringComparison.Ordinal);
    }

    [Fact]
    public void Update_reads_current_file()
    {
        Store().Save(new AppSettings { MaxScale = 2 });
        var saved = Store().Update(s => s with { WaveRange = 3 });
        var back = Store().Load();
        Assert.Equal(2, back.MaxScale);
        Assert.Equal(3, back.WaveRange);
        Assert.Equal(back, saved with { Items = back.Items });
    }

    [Fact]
    public void Roundtrip_preserves_items_and_order()
    {
        var items = new[]
        {
            new BarItem("a", ItemKind.Program, @"C:\Program Files\X\x.exe", "X", null, 0xFF112233, 0xFF001122),
            new BarItem("b", ItemKind.Separator, "", ""),
            new BarItem("c", ItemKind.Folder, @"D:\Projects", "Projects", @"D:\icons\c.ico"),
        };
        Store().Save(new AppSettings { MaxScale = 2, Items = items });
        var back = Store().Load();
        Assert.Equal(2, back.MaxScale);
        Assert.Equal(items, back.Items);
    }

    [Fact]
    public void Enums_are_saved_as_text()
    {
        Store().Save(new AppSettings { Items = [new BarItem("a", ItemKind.Folder, @"D:\x", "x")] });
        Assert.Contains("\"Folder\"", File.ReadAllText(PathJson), StringComparison.Ordinal);
    }

    [Fact]
    public void Save_is_atomic_temp_then_replace()
    {
        Store().Save(new AppSettings { MaxScale = 2 });
        Assert.False(File.Exists(PathJson + ".tmp"));

        File.WriteAllText(PathJson + ".tmp", "{ przerwany zapis");
        Assert.Equal(2, Store().Load().MaxScale);
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_defaults_returned()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, "{ nie json");
        var s = Store().Load();
        Assert.Empty(s.Items);
        Assert.True(File.Exists(Path.Combine(dir, "settings.json.bad-20261208-120000")));
        Assert.False(File.Exists(PathJson));
    }

    [Fact]
    public void Null_items_become_empty()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, """{ "items": null }""");
        Assert.Empty(Store().Load().Items);
    }

    [Theory]
    [InlineData(9.0, 2.4)]
    [InlineData(0.5, 1.0)]
    public void MaxScale_is_clamped(double raw, double expected)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, $$"""{ "maxScale": {{raw.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }""");
        Assert.Equal(expected, Store().Load().MaxScale, 5);
    }

    [Fact]
    public void MaxScale_upper_bound_is_the_shared_limit()
    {
        // okno paska ma rozmiar liczony na tę granicę – zmiana powiększenia nie rusza okna
        Assert.Equal(2.4, AppSettings.MaxScaleLimit, 5);
        Assert.Equal(AppSettings.MaxScaleLimit, new AppSettings { MaxScale = 9 }.Clamped().MaxScale, 5);
    }

    [Fact]
    public void Other_values_are_clamped()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, """{ "waveRange": 0, "revealDelayMs": -5, "hideDelayMs": 99999 }""");
        var s = Store().Load();
        Assert.Equal(1, s.WaveRange);
        Assert.Equal(0, s.RevealDelayMs);
        Assert.Equal(2000, s.HideDelayMs);
    }

    [Fact]
    public void Reveal_delay_upper_bound()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, """{ "revealDelayMs": 5000 }""");
        Assert.Equal(2000, Store().Load().RevealDelayMs);
    }

    [Fact]
    public void Unknown_properties_are_ignored()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, """{ "cosNowego": 5, "maxScale": 1.9 }""");
        Assert.Equal(1.9, Store().Load().MaxScale, 5);
    }

    [Fact]
    public void DefaultPath_is_in_appdata()
    {
        Assert.EndsWith(Path.Combine("AppBar", "settings.json"), SettingsStore.DefaultPath, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), SettingsStore.DefaultPath, StringComparison.OrdinalIgnoreCase);
    }

    private AppSettings LoadJson(string json)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PathJson, json);
        return Store().Load();
    }

    [Fact]
    public void Null_item_is_dropped()
    {
        var s = LoadJson("""{ "items": [ null, { "id": "a", "kind": "Folder", "parsingName": "D:\\X", "displayName": "X" } ] }""");
        Assert.Equal("a", Assert.Single(s.Items).Id);
    }

    [Fact]
    public void Item_without_parsing_name_is_dropped_but_separator_stays()
    {
        var s = LoadJson("""{ "items": [ { "id": "a", "kind": "Program", "displayName": "X" }, { "id": "b", "kind": "Separator" } ] }""");
        var only = Assert.Single(s.Items);
        Assert.Equal(ItemKind.Separator, only.Kind);
        Assert.Equal("", only.ParsingName);
        Assert.Equal("", only.DisplayName);
    }

    [Fact]
    public void Missing_display_name_and_id_are_filled()
    {
        var s = LoadJson("""{ "items": [ { "kind": "Program", "parsingName": "C:\\Tools\\Edit.exe" } ] }""");
        var item = Assert.Single(s.Items);
        Assert.Equal("Edit", item.DisplayName);
        Assert.False(string.IsNullOrEmpty(item.Id));
    }

    [Fact]
    public void Missing_display_name_of_drive_root_uses_path()
    {
        var s = LoadJson("""{ "items": [ { "id": "a", "kind": "Folder", "parsingName": "E:\\" } ] }""");
        Assert.Equal(@"E:\", Assert.Single(s.Items).DisplayName);
    }

    [Fact]
    public void Bare_app_id_saved_from_taskbar_is_repaired()
    {
        var s = LoadJson("""{ "items": [ { "id": "a", "kind": "Program", "parsingName": "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "displayName": "Calculator" } ] }""");
        Assert.Equal(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", Assert.Single(s.Items).ParsingName);
    }
}
