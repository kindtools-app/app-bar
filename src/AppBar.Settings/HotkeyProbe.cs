using System.Runtime.InteropServices;
using AppBar.Core.Input;

namespace AppBar.Settings;

/// <summary>Czy skrót jest wolny: zajmuje go na moment i od razu zwalnia.</summary>
internal static partial class HotkeyProbe
{
    private const int Id = 0x4B54;

    public static bool IsFree(Hotkey hotkey)
    {
        uint mods = (hotkey.Alt ? 1u : 0) | (hotkey.Ctrl ? 2u : 0) | (hotkey.Shift ? 4u : 0);
        if (!RegisterHotKey(0, Id, mods, (uint)hotkey.Key)) return false;
        UnregisterHotKey(0, Id);
        return true;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);
}
