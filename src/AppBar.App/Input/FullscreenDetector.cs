using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.Core.Display;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Input;

/// <summary>
/// Czy na monitorze paska działa coś pełnoekranowego (gra, film, prezentacja). Sprawdzane przy zmianie okna
/// pierwszego planu (<c>EVENT_SYSTEM_FOREGROUND</c>) i przy wejściu kursora w strefę – bez odpytywania.
/// </summary>
internal sealed unsafe class FullscreenDetector : IDisposable
{
    private static FullscreenDetector? current;
    private HWINEVENTHOOK hook;

    /// <summary>Okno pierwszego planu się zmieniło – warto sprawdzić <see cref="IsFullscreen"/>.</summary>
    public event Action? ForegroundChanged;

    public FullscreenDetector()
    {
        current = this;
        hook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, HMODULE.Null,
            &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static void OnEvent(HWINEVENTHOOK h, uint ev, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            current?.ForegroundChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Diagnostics.Log.Error("hak pierwszego planu", ex);
        }
    }

    public static bool IsFullscreen(MonitorInfo monitor)
    {
        var fg = PInvoke.GetForegroundWindow();
        if (PInvoke.SHQueryUserNotificationState(out var state).Succeeded)
        {
            if (state == QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE) return true;
            // ten stan jest wspólny dla wszystkich ekranów: gra na innym monitorze nie blokuje paska na tym
            if (state is QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY or QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN &&
                (fg.IsNull || !PInvoke.GetWindowRect(fg, out var w) || monitor.Shows(Rectangle.FromLTRB(w.left, w.top, w.right, w.bottom))))
                return true;
        }

        if (fg.IsNull || fg == PInvoke.GetDesktopWindow() || fg == PInvoke.GetShellWindow()) return false;
        if (IsShellClass(fg)) return false;

        // zmaksymalizowane okno z paskiem tytułu to nie pełny ekran (przy autoukrywanym pasku zadań też zakrywa monitor)
        var style = (WINDOW_STYLE)PInvoke.GetWindowLong(fg, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        if (PInvoke.IsZoomed(fg) && (style & WINDOW_STYLE.WS_CAPTION) == WINDOW_STYLE.WS_CAPTION) return false;

        if (!PInvoke.GetWindowRect(fg, out var r)) return false;
        var b = monitor.Bounds;
        return r.left <= b.Left && r.top <= b.Top && r.right >= b.Right && r.bottom >= b.Bottom;
    }

    private static bool IsShellClass(HWND hwnd)
    {
        Span<char> buf = stackalloc char[64];
        int n;
        fixed (char* p = buf) n = PInvoke.GetClassName(hwnd, p, buf.Length);
        var name = buf[..Math.Max(0, n)];
        return name.SequenceEqual("Progman") || name.SequenceEqual("WorkerW") || name.SequenceEqual("Shell_TrayWnd");
    }

    public void Dispose()
    {
        if (!hook.IsNull) { PInvoke.UnhookWinEvent(hook); hook = HWINEVENTHOOK.Null; }
        if (current == this) current = null;
    }
}
