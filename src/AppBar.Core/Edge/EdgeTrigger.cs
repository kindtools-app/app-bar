using System.Drawing;

namespace AppBar.Core.Edge;

public enum BarVisibility
{
    /// <summary>Pasek schowany.</summary>
    Hidden,
    /// <summary>Kursor w strefie krawędzi, czekamy na opóźnienie wysunięcia.</summary>
    Arming,
    /// <summary>Pasek wysunięty, kursor nad nim albo w strefie.</summary>
    Shown,
    /// <summary>Kursor zjechał z paska, czekamy na opóźnienie chowania.</summary>
    Lingering,
}

public readonly record struct EdgeTriggerOptions(int RevealDelayMs = 150, int HideDelayMs = 350, float ZoneHeightPx = 2, bool HotkeyOnly = false)
{
    public EdgeTriggerOptions() : this(150) { }
}

/// <summary>
/// Maszyna stanów wysuwania paska. Czysta logika: czas i położenie myszy przychodzą z argumentów.
/// Strefa wyczuwania ma szerokość paska; kliknięcie w trakcie opóźnienia anuluje wysunięcie.
/// </summary>
public sealed class EdgeTrigger(EdgeTriggerOptions options)
{
    private float zoneLeft, zoneRight, zoneTop;
    private bool hasZone;
    private RectangleF? bar;
    private bool fullscreen, pinned;
    private bool suppressedUntilLeave;
    private bool opened; // tryb skrótu: otwarty skrótem (przypięcie na chwilę niczego nie zmienia)
    private long deadline;

    public BarVisibility State { get; private set; } = BarVisibility.Hidden;

    public bool WantsVisible => State is BarVisibility.Shown or BarVisibility.Lingering;

    public long? NextDeadlineMs => State is BarVisibility.Arming or BarVisibility.Lingering ? deadline : null;

    public void SetZone(float left, float right, float monitorTop)
    {
        zoneLeft = left;
        zoneRight = right;
        zoneTop = monitorTop;
        hasZone = right > left;
    }

    public void SetBarBounds(RectangleF? bounds) => bar = bounds;

    public void SetFullscreen(bool value)
    {
        fullscreen = value;
        if (value && !pinned && !options.HotkeyOnly) State = BarVisibility.Hidden;
    }

    /// <summary>Przeciąganie pliku: reguły wysuwania te same, tylko kliknięć nie ma.</summary>
    public void SetDragging(bool value)
    {
        _ = value;
    }

    public void SetPinned(bool value)
    {
        pinned = value;
        if (value) State = BarVisibility.Shown;
        else if (options.HotkeyOnly) State = opened ? BarVisibility.Shown : BarVisibility.Hidden;
    }

    /// <summary>Skrót klawiszowy: otwiera schowany pasek i chowa otwarty.</summary>
    public void Toggle()
    {
        if (!options.HotkeyOnly) return;
        opened = !opened;
        if (!pinned) State = opened ? BarVisibility.Shown : BarVisibility.Hidden;
    }

    public void OnMouseMove(float x, float y, long nowMs)
    {
        if (pinned || options.HotkeyOnly) return;
        bool inZone = InZone(x, y);
        if (!inZone) suppressedUntilLeave = false;

        switch (State)
        {
            case BarVisibility.Hidden:
                if (inZone && !fullscreen && !suppressedUntilLeave)
                {
                    State = BarVisibility.Arming;
                    deadline = nowMs + options.RevealDelayMs;
                }
                break;
            case BarVisibility.Arming:
                if (!inZone) State = BarVisibility.Hidden;
                break;
            case BarVisibility.Shown:
                if (!inZone && !OverBar(x, y))
                {
                    State = BarVisibility.Lingering;
                    deadline = nowMs + options.HideDelayMs;
                }
                break;
            case BarVisibility.Lingering:
                if (inZone || OverBar(x, y)) State = BarVisibility.Shown;
                break;
        }
    }

    /// <summary>Schowaj od razu (np. po uruchomieniu programu); kursor musi opuścić strefę, zanim pasek znów się wysunie.</summary>
    public void HideNow()
    {
        opened = false;
        if (pinned) return;
        State = BarVisibility.Hidden;
        suppressedUntilLeave = true;
    }

    public void OnMouseDown(long nowMs)
    {
        _ = nowMs;
        if (pinned) return;
        switch (State)
        {
            case BarVisibility.Arming:
                State = BarVisibility.Hidden;
                suppressedUntilLeave = true;
                break;
            case BarVisibility.Lingering:
                State = BarVisibility.Hidden;
                break;
        }
    }

    public void Tick(long nowMs)
    {
        if (pinned) return;
        if (State == BarVisibility.Arming && nowMs >= deadline) State = BarVisibility.Shown;
        else if (State == BarVisibility.Lingering && nowMs >= deadline) State = BarVisibility.Hidden;
    }

    private bool InZone(float x, float y) =>
        hasZone && x >= zoneLeft && x <= zoneRight && y >= zoneTop && y < zoneTop + options.ZoneHeightPx;

    private bool OverBar(float x, float y) => bar is RectangleF b && b.Contains(x, y);
}
