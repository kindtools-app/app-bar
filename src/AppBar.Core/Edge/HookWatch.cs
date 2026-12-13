namespace AppBar.Core.Edge;

/// <summary>
/// Strażnik haka myszy. Windows po cichu zdejmuje hak <c>WH_MOUSE_LL</c>, gdy wątek UI nie odpowie w czasie
/// <c>LowLevelHooksTimeout</c> – pasek przestaje się wtedy wysuwać. Co kilka sekund porównujemy pozycję kursora
/// z poprzedniego sprawdzenia: kursor się ruszył, a hak nie zgłosił w tym czasie żadnego zdarzenia = hak nie żyje.
/// (Pozycje z haka i z GetCursorPos różnią się przy krawędzi ekranu, więc porównujemy tylko kursor z kursorem.)
/// </summary>
public sealed class HookWatch
{
    private int lastX, lastY;
    private long lastEvents;
    private bool started;

    /// <param name="cursorX">Pozycja kursora teraz (GetCursorPos).</param>
    /// <param name="cursorY">Pozycja kursora teraz (GetCursorPos).</param>
    /// <param name="hookEvents">Licznik zdarzeń, które dotarły do haka.</param>
    /// <returns><c>true</c>: hak trzeba założyć ponownie.</returns>
    public bool Check(int cursorX, int cursorY, long hookEvents)
    {
        bool dead = started && (cursorX != lastX || cursorY != lastY) && hookEvents == lastEvents;
        started = true;
        lastX = cursorX;
        lastY = cursorY;
        lastEvents = hookEvents;
        return dead;
    }
}
