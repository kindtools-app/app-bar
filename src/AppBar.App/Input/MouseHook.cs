using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.App.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Input;

/// <summary>
/// Globalny hak myszy niskiego poziomu (<c>WH_MOUSE_LL</c>) na wątku UI. Tylko odczyt: nigdy nie połyka zdarzeń,
/// zawsze oddaje je dalej. Wywołania zwrotne muszą być krótkie (system zrywa wolne haki).
/// </summary>
internal sealed unsafe class MouseHook : IDisposable
{
    private static MouseHook? current;
    private HHOOK hook;
    private long events;
    private readonly AppBar.Core.Edge.HookWatch watch = new();
    private long lastWatchLog;

    /// <summary>Ruch kursora: x, y w px ekranu.</summary>
    public event Action<int, int>? Moved;

    /// <summary>Wciśnięcie dowolnego przycisku myszy.</summary>
    public event Action? ButtonDown;

    public MouseHook()
    {
        current = this;
        Install();
    }

    /// <summary>
    /// Zakłada hak od nowa. Windows po cichu zdejmuje hak, który nie odpowiedział w czasie <c>LowLevelHooksTimeout</c>
    /// (wątek UI zajęty np. ikonami z dysku sieciowego albo uruchamianiem) – i nie ma jak tego wykryć.
    /// Dlatego po każdej dłuższej pracy na wątku UI hak zakładamy ponownie; to tanie.
    /// </summary>
    public void Reinstall()
    {
        if (!hook.IsNull) { PInvoke.UnhookWindowsHookEx(hook); hook = HHOOK.Null; }
        Install();
    }

    /// <summary>
    /// Strażnik (co kilka sekund z timera wątku UI): kursor się ruszył, a do haka nic nie dotarło – Windows go zdjął,
    /// zakładamy go ponownie. Fałszywy alarm (np. kursor przesunięty programowo) kosztuje tylko tanie ponowne założenie.
    /// </summary>
    public void CheckAlive()
    {
        if (!PInvoke.GetCursorPos(out var c)) return; // np. ekran blokady
        if (!watch.Check(c.X, c.Y, events)) return;
        long now = Environment.TickCount64;
        if (now - lastWatchLog > 60_000)
        {
            lastWatchLog = now;
            Log.Info("hak myszy: kursor się rusza, a zdarzeń brak – zakładam hak ponownie");
        }
        Reinstall();
    }

    private void Install()
    {
        hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, &Proc, PInvoke.GetModuleHandle((PCWSTR)null), 0);
        if (hook.IsNull) Log.Error($"SetWindowsHookEx nie powiódł się: {Marshal.GetLastPInvokeError()}");
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static LRESULT Proc(int code, WPARAM w, LPARAM l)
    {
        var self = current;
        if (code >= 0 && self != null)
        {
            try
            {
                var info = (MSLLHOOKSTRUCT*)l.Value;
                    self.events++; // tylko wątek UI (hak i strażnik)
                switch ((uint)w.Value)
                {
                    case PInvoke.WM_MOUSEMOVE:
                        self.Moved?.Invoke(info->pt.X, info->pt.Y);
                        break;
                    case PInvoke.WM_LBUTTONDOWN or PInvoke.WM_RBUTTONDOWN or PInvoke.WM_MBUTTONDOWN or PInvoke.WM_XBUTTONDOWN:
                        self.ButtonDown?.Invoke();
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("hak myszy", ex); // wyjątek nie może wyjść poza wywołanie natywne
            }
        }
        return PInvoke.CallNextHookEx(HHOOK.Null, code, w, l);
    }

    public void Dispose()
    {
        if (!hook.IsNull) { PInvoke.UnhookWindowsHookEx(hook); hook = HHOOK.Null; }
        if (current == this) current = null;
    }
}
