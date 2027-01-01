namespace AppBar.Core.Items;

/// <summary>Przewijanie listy folderu i wybór wiersza strzałkami (px).</summary>
public sealed class ListScroll(int count, int visible, int rowHeight)
{
    public int Offset { get; private set; }

    /// <summary>Wybrany wiersz albo -1.</summary>
    public int Selected { get; private set; } = -1;

    private int Max => Math.Max(0, (count - visible) * rowHeight);

    public void ScrollBy(int px) => Offset = Math.Clamp(Offset + px, 0, Max);

    /// <summary>Wiersz pod kursorem; <paramref name="y"/> od góry widocznej części.</summary>
    public int RowAt(int y)
    {
        if (y < 0 || y >= Math.Min(visible, count) * rowHeight) return -1;
        int row = (y + Offset) / rowHeight;
        return row < count ? row : -1;
    }

    public void Select(int row) => Selected = row >= 0 && row < count ? row : -1;

    /// <summary>Strzałki, Page Up/Down: wybór przesuwa się i zawsze go widać. Bez wyboru w dół zaczyna od góry, w górę od dołu.</summary>
    public void Move(int by)
    {
        if (count == 0) return;
        Choose(Selected < 0 ? (by > 0 ? 0 : count - 1) : (int)Math.Clamp((long)Selected + by, 0, count - 1));
    }

    /// <summary>Home.</summary>
    public void MoveToStart()
    {
        if (count > 0) Choose(0);
    }

    /// <summary>End.</summary>
    public void MoveToEnd()
    {
        if (count > 0) Choose(count - 1);
    }

    private void Choose(int row)
    {
        Selected = row;
        int top = Selected * rowHeight;
        if (top < Offset) Offset = top;
        else if (top + rowHeight > Offset + visible * rowHeight) Offset = top + rowHeight - visible * rowHeight;
    }
}
