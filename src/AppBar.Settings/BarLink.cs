using System.Runtime.InteropServices;
using AppBar.Core.Config;

namespace AppBar.Settings;

/// <summary>Sygnały do paska: zarejestrowane komunikaty wysyłane do jego okna zasobnika (gdy pasek nie działa – nic).</summary>
internal static partial class BarLink
{
    public static void SettingsChanged() => Post(BarMessages.SettingsChanged, 0);

    public static void Active(nint window) => Post(BarMessages.SettingsActive, window);

    public static void WavePreview(bool on) => Post(BarMessages.WavePreview, on ? 1 : 0);

    /// <summary>Znakuje okno ustawień, żeby druga kopia mogła je znaleźć (<see cref="BringToFront"/>).</summary>
    public static void MarkSettingsWindow(nint window) => SetPropW(window, BarMessages.SettingsWindowProp, 1);

    /// <summary>Druga kopia: otwarte okno ustawień na wierzch.</summary>
    public static void BringToFront()
    {
        nint found = 0;
        EnumWindows((w, _) =>
        {
            if (GetPropW(w, BarMessages.SettingsWindowProp) == 0) return true;
            found = w;
            return false;
        }, 0);
        if (found == 0) return;
        if (IsIconic(found)) ShowWindow(found, 9); // SW_RESTORE
        SetForegroundWindow(found);
    }

    /// <summary>Prosi pasek o zamknięcie i czeka na koniec jego procesu (aktualizacja). False, gdy nie zdążył.</summary>
    public static bool CloseBar(TimeSpan timeout)
    {
        nint tray = FindWindowW(BarMessages.TrayClass, null);
        if (tray == 0) return true;
        GetWindowThreadProcessId(tray, out uint pid);
        try
        {
            using var bar = System.Diagnostics.Process.GetProcessById((int)pid);
            PostMessageW(tray, RegisterWindowMessageW(BarMessages.Exit), 0, 0);
            return bar.WaitForExit(timeout);
        }
        catch (ArgumentException)
        {
            return true; // już się zamknął
        }
    }

    private static void Post(string message, nint wParam)
    {
        nint tray = FindWindowW(BarMessages.TrayClass, null);
        if (tray != 0) PostMessageW(tray, RegisterWindowMessageW(message), wParam, 0);
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    private delegate bool EnumProc(nint hwnd, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumProc proc, nint lParam);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetPropW(nint hwnd, string name, nint data);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetPropW(nint hwnd, string name);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowW(string? className, string? windowName);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int cmd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);
}
