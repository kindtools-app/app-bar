using AppBar.Core.Config;

namespace AppBar.Core.Items;

/// <summary>
/// Dwa rzędy na jednej liście: najpierw pozycje pierwszego rzędu, potem drugiego (<see cref="BarItem.SecondRow"/>).
/// Dzięki temu po wyłączeniu drugiego rzędu jego ikony stoją na końcu jednego rzędu, a po włączeniu wracają na dół.
/// </summary>
public static class ItemRows
{
    /// <summary>Porządek rzędów; gdy pierwszy jest pusty, drugi zajmuje jego miejsce.</summary>
    public static List<BarItem> Normalize(IReadOnlyList<BarItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.All(i => i.SecondRow)) return [.. items.Select(i => i with { SecondRow = false })];
        return [.. items.Where(i => !i.SecondRow), .. items.Where(i => i.SecondRow)];
    }

    /// <summary>Wstawia pozycje na miejscu listy; bez podanego rzędu trafiają do tego, w którym jest pozycja przed nimi.</summary>
    public static List<BarItem> Insert(IReadOnlyList<BarItem> items, int at, IEnumerable<BarItem> added, bool? secondRow = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(added);
        at = Math.Clamp(at, 0, items.Count);
        bool low = secondRow ?? (at > 0 && items[at - 1].SecondRow);
        var list = items.ToList();
        list.InsertRange(at, added.Select(i => i with { SecondRow = low }));
        return Normalize(list);
    }

    /// <summary>Przenosi pozycję; miejsce liczone w liście bez niej. Rząd jak w <see cref="Insert"/>.</summary>
    public static List<BarItem> Move(IReadOnlyList<BarItem> items, int from, int insertAt, bool? secondRow = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (from < 0 || from >= items.Count) return [.. items];
        var rest = items.ToList();
        rest.RemoveAt(from);
        return Insert(rest, insertAt, [items[from]], secondRow);
    }
}
