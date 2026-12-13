using AppBar.Core.Config;

namespace AppBar.Core.Items;

/// <summary>Zmiany listy pozycji z menu paska.</summary>
public static class ItemEdits
{
    /// <summary>Nowy separator na miejscu <paramref name="at"/> (obcięte do 0..n).</summary>
    public static List<BarItem> InsertSeparator(IReadOnlyList<BarItem> items, int at)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items.ToList();
        list.Insert(Math.Clamp(at, 0, list.Count), new BarItem(BarItem.NewId(), ItemKind.Separator, "", ""));
        return list;
    }

    /// <summary>Nowy kafelek (akcja, apka Kindtools) na miejscu <paramref name="at"/> (obcięte do 0..n).</summary>
    public static List<BarItem> InsertItem(IReadOnlyList<BarItem> items, int at, BarItem item)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(item);
        var list = items.ToList();
        list.Insert(Math.Clamp(at, 0, list.Count), item);
        return list;
    }

    /// <summary>
    /// Okno edycji: nowa nazwa, ikona, argumenty i „jako administrator” dla pozycji <paramref name="id"/> (puste pola = domyślne).
    /// Argumenty i administrator tylko tam, gdzie mają sens (<see cref="BarItem.CanTakeArguments"/>). Brak pozycji = lista bez zmian.
    /// </summary>
    public static List<BarItem> Edit(IReadOnlyList<BarItem> items, string id, string? name, string? iconPath, string? arguments, bool runAsAdmin)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items.ToList();
        int i = list.FindIndex(x => x.Id == id);
        if (i < 0 || list[i].Kind == ItemKind.Separator) return list;
        var item = list[i];
        bool args = BarItem.CanTakeArguments(item.Kind, item.ParsingName);
        list[i] = item with
        {
            CustomName = Clean(name) is string n && n != item.DisplayName ? n : null,
            CustomIconPath = Clean(iconPath),
            Arguments = args ? Clean(arguments) : null,
            RunAsAdmin = args && runAsAdmin,
        };
        return list;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
