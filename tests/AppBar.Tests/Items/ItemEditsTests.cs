using AppBar.Core.Config;
using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class ItemEditsTests
{
    private static readonly BarItem[] Items =
    [
        new("a", ItemKind.Program, @"C:\a.exe", "A"),
        new("b", ItemKind.Folder, @"D:\B", "B"),
    ];

    [Theory]
    [InlineData(1, "a,|,b")]
    [InlineData(0, "|,a,b")]
    [InlineData(2, "a,b,|")]
    [InlineData(9, "a,b,|")]
    public void Separator_is_inserted_at_place(int at, string expected)
    {
        var list = ItemEdits.InsertSeparator(Items, at);
        Assert.Equal(expected, string.Join(",", list.Select(i => i.Kind == ItemKind.Separator ? "|" : i.Id)));
    }

    [Fact]
    public void New_separator_has_own_id()
    {
        var sep = ItemEdits.InsertSeparator(Items, 1)[1];
        Assert.False(string.IsNullOrEmpty(sep.Id));
        Assert.DoesNotContain(Items, i => i.Id == sep.Id);
        Assert.Equal("", sep.ParsingName);
    }

    [Fact]
    public void Edit_sets_name_icon_arguments_and_admin_for_program()
    {
        var item = ItemEdits.Edit(Items, "a", "  Mój A ", @"C:\i.ico", " --x ", runAsAdmin: true)[0];
        Assert.Equal("Mój A", item.CustomName);
        Assert.Equal("Mój A", item.Label);
        Assert.Equal("A", item.DisplayName); // nazwa z Windows zostaje do przywrócenia
        Assert.Equal(@"C:\i.ico", item.CustomIconPath);
        Assert.Equal("--x", item.Arguments);
        Assert.True(item.RunAsAdmin);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("A")]
    public void Empty_or_original_name_restores_windows_name(string name)
    {
        var edited = ItemEdits.Edit(Items, "a", "X", null, null, false);
        var item = ItemEdits.Edit(edited, "a", name, null, null, false)[0];
        Assert.Null(item.CustomName);
        Assert.Equal("A", item.Label);
    }

    [Fact]
    public void Folder_gets_no_arguments_or_admin()
    {
        var item = ItemEdits.Edit(Items, "b", "B2", null, "--x", runAsAdmin: true)[1];
        Assert.Equal("B2", item.Label);
        Assert.Null(item.Arguments);
        Assert.False(item.RunAsAdmin);
    }

    [Fact]
    public void Unknown_id_leaves_list_unchanged()
    {
        Assert.Equal(Items, ItemEdits.Edit(Items, "zzz", "X", null, null, false));
    }

    [Fact]
    public void Edited_item_survives_save_and_load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"appbar-edit-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(path, TimeProvider.System);
            store.Update(f => SettingsMerge.WithItems(f, ItemEdits.Edit(Items, "a", "Mój A", @"C:\i.ico", "--x", true)));
            var a = store.Load().Items[0];
            Assert.Equal(("Mój A", @"C:\i.ico", "--x", true), (a.CustomName, a.CustomIconPath, a.Arguments, a.RunAsAdmin));
            Assert.DoesNotContain("runAsAdmin", File.ReadAllText(path).Replace("\"runAsAdmin\": true", "", StringComparison.Ordinal), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
