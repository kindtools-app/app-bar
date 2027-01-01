using AppBar.Core.Config;
using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class ItemRowsTests
{
    private static BarItem It(string id, bool low = false) => new(id, ItemKind.Program, @"C:\" + id + ".exe", id, SecondRow: low);
    private static string Show(IEnumerable<BarItem> items) => string.Join(' ', items.Select(i => i.SecondRow ? i.Id + "'" : i.Id));

    [Fact]
    public void First_row_comes_first_and_is_never_empty()
    {
        Assert.Equal("b a' c'", Show(ItemRows.Normalize([It("a", true), It("b"), It("c", true)])));
        Assert.Equal("a b", Show(ItemRows.Normalize([It("a", true), It("b", true)])));
        Assert.Empty(ItemRows.Normalize([]));
    }

    [Fact]
    public void New_item_joins_the_row_of_its_left_neighbour()
    {
        BarItem[] items = [It("a"), It("b"), It("c", true)];
        Assert.Equal("x a b c'", Show(ItemRows.Insert(items, 0, [It("x")])));
        Assert.Equal("a b x c'", Show(ItemRows.Insert(items, 2, [It("x")])));
        Assert.Equal("a b c' x'", Show(ItemRows.Insert(items, int.MaxValue, [It("x")])));
        Assert.Equal("a b x' c'", Show(ItemRows.Insert(items, 2, [It("x")], secondRow: true)));
    }

    [Fact]
    public void Moving_with_the_second_row_off_keeps_the_order_the_user_sees()
    {
        BarItem[] items = [It("a"), It("b"), It("c", true), It("d", true)];
        for (int from = 0; from < 4; from++)
        for (int to = 0; to < 4; to++)
        {
            var seen = items.Select(i => i.Id).ToList();
            string id = seen[from];
            seen.RemoveAt(from);
            seen.Insert(to, id);
            Assert.Equal(seen, ItemRows.Move(items, from, to).Select(i => i.Id));
        }
    }

    [Fact]
    public void Last_icon_of_the_first_row_pulls_the_second_one_up() =>
        Assert.Equal("a b", Show(ItemRows.Move([It("a"), It("b", true)], 0, 0, secondRow: true)));

    [Fact]
    public void Rows_survive_the_file_and_one_row_files_look_as_before()
    {
        string dir = Directory.CreateTempSubdirectory("appbar").FullName;
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"), TimeProvider.System);
            store.Save(new AppSettings { Items = [It("a"), It("b")] });
            string text = File.ReadAllText(store.FilePath);
            Assert.Equal(1, text.Split("secondRow").Length - 1); // tylko opcja, nic przy pozycjach
            store.Save(new AppSettings { SecondRow = true, Items = [It("a"), It("b", true)] });
            Assert.Equal("a b'", Show(store.LoadCurrent().Items));
        }
        finally { Directory.Delete(dir, true); }
    }
}
