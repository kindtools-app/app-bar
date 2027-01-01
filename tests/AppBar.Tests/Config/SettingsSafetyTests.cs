using AppBar.Core.Config;
using AppBar.Core.Items;
using Microsoft.Extensions.Time.Testing;

namespace AppBar.Tests.Config;

/// <summary>Błędy naprawione w 1.1: zajęty, uszkodzony albo nowszy plik ustawień nie może kosztować pozycji ani opcji.</summary>
public sealed class SettingsSafetyTests : IDisposable
{
    private readonly string dir = Path.Combine(AppContext.BaseDirectory, "tmp-safety", Guid.NewGuid().ToString("N"));
    private readonly string path;
    private readonly SettingsStore store;

    public SettingsSafetyTests()
    {
        Directory.CreateDirectory(dir);
        path = Path.Combine(dir, "settings.json");
        store = new SettingsStore(path, new FakeTimeProvider());
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);

    private static BarItem Item(string id) => new(id, ItemKind.Folder, @"D:\" + id, id);
    private FileStream Lock() => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    private string[] Ids() => [.. store.Load().Items.Select(i => i.Id)];

    // ---------- plik zajęty przy starcie paska ----------

    [Fact]
    public void Item_added_after_a_locked_start_joins_the_saved_ones()
    {
        store.Save(new AppSettings { MaxScale = 2, Items = [Item("a"), Item("b")] });
        var session = new BarSession(store);
        using (Lock()) Assert.Empty(session.Start(attempts: 1).Items);
        Assert.False(session.Loaded);

        var shown = session.SaveItems([Item("new")]);

        Assert.Equal(["a", "b", "new"], shown!.Items.Select(i => i.Id));
        Assert.Equal(2, shown.MaxScale);
        Assert.Equal(["a", "b", "new"], Ids());
        Assert.True(session.Loaded);
    }

    [Fact]
    public void Item_added_while_still_locked_is_saved_on_recovery()
    {
        store.Save(new AppSettings { Items = [Item("a")] });
        var session = new BarSession(store);
        using (Lock())
        {
            session.Start(attempts: 1);
            Assert.ThrowsAny<IOException>(() => session.SaveItems([Item("new")]));
            Assert.False(session.TryRecover(out _));
        }
        Assert.True(session.TryRecover(out var s));
        Assert.Equal(["a", "new"], s.Items.Select(i => i.Id));
        Assert.Equal(["a", "new"], Ids());
    }

    [Fact]
    public void Normal_start_saves_the_list_as_shown()
    {
        store.Save(new AppSettings { Items = [Item("a"), Item("b")] });
        var session = new BarSession(store);
        session.Start();
        Assert.Null(session.SaveItems([Item("b")]));
        Assert.Equal(["b"], Ids());
    }

    [Fact]
    public void Start_without_a_file_counts_as_loaded()
    {
        var session = new BarSession(store);
        session.Start();
        Assert.True(session.Loaded);
    }

    // ---------- plik zajęty przy otwieraniu okna ustawień ----------

    [Fact]
    public void Only_the_changed_option_is_written()
    {
        var file = new AppSettings { MaxScale = 2.2, Language = "pl", CheckForUpdates = false, Monitor = "m", SkippedVersion = "9.0.0" };
        var shown = new AppSettings(); // okno nie odczytało pliku
        var r = SettingsMerge.WithOptions(file, shown, shown with { GlassOpacity = 0.5 });
        Assert.Equal(file with { GlassOpacity = 0.5 }, r);
    }

    [Fact]
    public void Every_option_of_the_window_is_carried_over()
    {
        var changed = new AppSettings
        {
            MaxScale = 2, WaveRange = 3, RevealDelayMs = 50, HideDelayMs = 100, HideInFullscreen = false, GlassOpacity = 0.6,
            AccentArgb = 0xFF112233, AccentStrength = 0.4, Language = "de", Theme = "dark", CheckForUpdates = false, Monitor = "m",
        };
        var file = new AppSettings();
        Assert.Equal(changed with { Items = file.Items, UnknownItems = file.UnknownItems }, SettingsMerge.WithOptions(file, new AppSettings(), changed));
    }

    [Fact]
    public void Update_check_stays_off_when_the_file_is_busy()
    {
        store.Save(new AppSettings { CheckForUpdates = false });
        using (Lock()) Assert.False(new StoredUpdateState(store).CheckForUpdates);
    }

    // ---------- uszkodzony plik ----------

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    [InlineData("{ przerwany")]
    [InlineData("[]")]
    [InlineData("""{ "maxScale": 1, "maxScale": 2, "items": [] , "items": [] }""")]
    public void Damaged_file_is_replaced_by_the_last_good_copy(string damaged)
    {
        store.Save(new AppSettings { Items = [Item("a")] });
        store.Save(new AppSettings { Items = [Item("a"), Item("b")] });
        File.WriteAllText(path, damaged);
        Assert.Equal(["a"], Ids()); // stan sprzed ostatniej zmiany
        Assert.Equal(["a"], Ids());
        Assert.Single(Directory.GetFiles(dir, "*.bad-*"));
    }

    [Fact]
    public void Damaged_copy_too_gives_defaults()
    {
        File.WriteAllText(path, "x");
        File.WriteAllText(store.LastGoodPath, "y");
        Assert.Empty(store.Load().Items);
    }

    [Fact]
    public void Busy_copy_leaves_everything_for_the_next_try()
    {
        store.Save(new AppSettings { Items = [Item("a")] });
        store.Save(new AppSettings { Items = [Item("a")] });
        File.WriteAllText(path, "x");
        using (new FileStream(store.LastGoodPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.False(store.TryLoadCurrent(out _, attempts: 1));
        Assert.Equal(["a"], Ids());
    }

    [Fact]
    public void Deleted_file_means_a_fresh_start()
    {
        store.Save(new AppSettings { Items = [Item("a")] });
        store.Save(new AppSettings { Items = [Item("a")] });
        File.Delete(path);
        Assert.Empty(store.Load().Items);
    }

    // ---------- plik z nowszej wersji (app-bar#5) ----------

    private const string Newer = """
        { "newOption": { "x": 1 }, "items": [
          { "kind": "Clock", "id": "z0" },
          { "id": "a", "kind": "Folder", "parsingName": "D:\\a", "displayName": "a" },
          { "id": "z1", "kind": "Widget", "city": "Łódź" },
          { "id": "z2", "kind": "Action", "parsingName": "action:from.future" },
          { "id": "b", "kind": "Folder", "parsingName": "D:\\b", "displayName": "b" } ] }
        """;

    private string[] RawIds()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        return [.. doc.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()!)];
    }

    [Fact]
    public void Unknown_tiles_are_hidden_and_the_file_stays()
    {
        File.WriteAllText(path, Newer);
        Assert.Equal(["a", "b"], Ids());
        Assert.Empty(Directory.GetFiles(dir, "*.bad-*"));
    }

    [Fact]
    public void Unknown_tiles_and_options_survive_a_save()
    {
        File.WriteAllText(path, Newer);
        store.Update(f => SettingsMerge.WithItems(f, f.Items) with { MaxScale = 2 });
        Assert.Equal(["z0", "a", "z1", "z2", "b"], RawIds());
        string text = File.ReadAllText(path);
        Assert.Contains("newOption", text, StringComparison.Ordinal);
        Assert.Contains("city", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_tiles_survive_removing_their_neighbour()
    {
        File.WriteAllText(path, Newer);
        store.Update(f => SettingsMerge.WithItems(f, [f.Items[1]]));
        Assert.Equal(["z0", "b", "z1", "z2"], RawIds());
    }

    // ---------- klik w folder po aktualizacji ----------

    [Fact]
    public void After_an_update_from_1_0_a_folder_still_opens_in_explorer()
    {
        File.WriteAllText(path, """{ "version": 1, "maxScale": 1.7, "items": [ { "id": "a", "kind": "Folder", "parsingName": "D:\\a", "displayName": "a" } ] }""");
        Assert.False(store.Load().FolderList);
        Assert.False(store.Update(f => SettingsMerge.WithItems(f, [Item("a"), Item("b")])).FolderList); // także po pierwszym zapisie w 1.1
        Assert.False(store.Load().FolderList);
    }

    [Fact]
    public void New_install_shows_the_list_also_on_the_next_start()
    {
        Assert.True(store.Load().FolderList);
        store.Update(f => f); // tak plik powstaje przy pierwszym uruchomieniu
        Assert.True(store.Load().FolderList);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Chosen_folder_click_stays(bool list)
    {
        store.Update(f => f with { FolderList = list });
        Assert.Equal(list, store.Load().FolderList);
    }
}
