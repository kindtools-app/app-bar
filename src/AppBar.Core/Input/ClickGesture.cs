namespace AppBar.Core.Input;

/// <summary>
/// Gest myszy na pasku. Klik = wciśnięcie i puszczenie na tej samej pozycji, bez ruchu ponad próg przeciągania.
/// Ruch ponad próg na wciśniętej pozycji zaczyna przeciąganie (zmiana kolejności); po nim puszczenie nigdy nie uruchamia.
/// </summary>
public sealed class ClickGesture(int slopX, int slopY)
{
    private int pressed = -1;
    private int downX, downY;
    private bool cancelled;

    public ClickGesture(int slopPx) : this(slopPx, slopPx) { }

    /// <summary>Trwa przeciąganie pozycji <see cref="PressedIndex"/>.</summary>
    public bool Dragging { get; private set; }

    /// <summary>Wciśnięta pozycja albo -1.</summary>
    public int PressedIndex => pressed;

    public void Down(int index, int x, int y)
    {
        pressed = index;
        downX = x;
        downY = y;
        cancelled = false;
        Dragging = false;
    }

    /// <summary>Ruch przy wciśniętym przycisku. True dokładnie raz – gdy zaczyna się przeciąganie.</summary>
    public bool Move(int x, int y)
    {
        if (pressed < 0 || cancelled) return false;
        if (Math.Abs(x - downX) <= slopX && Math.Abs(y - downY) <= slopY) return false;
        cancelled = true; // to już nie klik
        Dragging = true;
        return true;
    }

    /// <summary>Przeciąganie przerwane z zewnątrz (utrata myszy, Esc) – bez kliku.</summary>
    public void Cancel()
    {
        cancelled = true;
        Dragging = false;
    }

    /// <summary>Indeks klikniętej pozycji albo null, gdy to nie był klik.</summary>
    public int? Up(int index, int x, int y)
    {
        Move(x, y);
        int p = pressed;
        bool ok = p >= 0 && !cancelled && index == p;
        pressed = -1;
        Dragging = false;
        return ok ? p : null;
    }
}
