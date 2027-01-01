using AppBar.Core.Config;

namespace AppBar.Tests.Config;

public class BarFileTests
{
    private static readonly AppSettings Bar = new()
    {
        MaxScale = 2, GlassOpacity = 0.5, AccentArgb = 0xFF112233, HideInFullscreen = false,
        Language = "pl", Theme = "dark", Monitor = "m", CheckForUpdates = false, SkippedVersion = "9.0.0",
        Items =
        [
            new BarItem("a", ItemKind.Program, @"C:\Users\ola\AppData\Local\X\x.exe", "X", @"C:\Users\Ola\i.ico", Arguments: "--p", RunAsAdmin: true),
            new BarItem("b", ItemKind.Separator, "", ""),
            new BarItem("c", ItemKind.Folder, @"C:\Users\olaf\D", "D"),
        ],
    };

    private static string Export() => BarFile.Write(Bar, @"C:\Users\Ola");

    [Fact]
    public void Paths_follow_the_user_folder_of_the_other_pc()
    {
        var r = BarFile.Read(Export(), @"D:\Home\jan\")!;
        Assert.Equal(@"D:\Home\jan\AppData\Local\X\x.exe", r.Items[0].ParsingName);
        Assert.Equal(@"D:\Home\jan\i.ico", r.Items[0].CustomIconPath);
        Assert.Equal(@"C:\Users\olaf\D", r.Items[2].ParsingName); // inny użytkownik o podobnej nazwie
        Assert.Equal("--p", r.Items[0].Arguments);
        Assert.True(r.Items[0].RunAsAdmin);
    }

    [Fact]
    public void Same_pc_gives_the_same_items_and_look()
    {
        var r = BarFile.Apply(new AppSettings(), BarFile.Read(Export(), @"C:\Users\Ola")!);
        Assert.Equal(3, r.Items.Count);
        Assert.Equal((2, 0.5, 0xFF112233u, false), (r.MaxScale, r.GlassOpacity, r.AccentArgb!.Value, r.HideInFullscreen));
    }

    [Fact]
    public void Personal_settings_are_neither_exported_nor_replaced()
    {
        string text = Export();
        foreach (string name in new[] { "language", "theme", "monitor", "checkForUpdates", "skippedVersion", "lastUpdateCheck" })
            Assert.DoesNotContain($"\"{name}\"", text, StringComparison.OrdinalIgnoreCase);
        var mine = new AppSettings { Language = "de", Monitor = "x", Theme = "light" };
        var r = BarFile.Apply(mine, BarFile.Read(text, "")!);
        Assert.Equal(("de", "x", "light", true), (r.Language, r.Monitor, r.Theme, r.CheckForUpdates));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "items": [] }""")]
    [InlineData("""{ "format": 5, "items": [] }""")]
    [InlineData("""{ "format": "kindtools-app-bar", "items": 5 }""")]
    [InlineData("""{ "format": "kindtools-app-bar", "maxScale": "x", "items": [] }""")]
    public void Other_files_are_refused(string text) => Assert.Null(BarFile.Read(text, @"C:\Users\Ola"));

    [Fact]
    public void Values_are_clamped_and_ids_made_unique()
    {
        var read = BarFile.Read("""
            { "format": "kindtools-app-bar", "maxScale": 99, "items": [ null,
              { "id": "a", "kind": "Folder", "parsingName": "D:\\1" }, { "id": "a", "kind": "Folder", "parsingName": "D:\\2" } ] }
            """, "")!;
        var r = BarFile.Apply(new AppSettings(), read);
        Assert.Equal(AppSettings.MaxScaleLimit, r.MaxScale);
        Assert.Equal(2, r.Items.Select(i => i.Id).Distinct().Count());
    }
}
