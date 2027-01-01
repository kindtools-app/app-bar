using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.App.Diagnostics;
using AppBar.Core.Config;
using AppBar.Core.Input;
using AppBar.Core.Localization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Tray;

/// <summary>
/// Ikona w zasobniku: menu „Zakończ”, dymki. Ukryte okno najwyższego poziomu (nie „message-only”), bo tylko takie
/// dostaje rozgłaszane <c>TaskbarCreated</c> – po restarcie Eksploratora ikona wraca.
/// </summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    private const string ClassName = "AppBar.Tray";
    private const uint WmTray = PInvoke.WM_APP + 2;
    private const uint IconId = 1;
    private const int CmdSettings = 1, CmdAbout = 2, CmdExit = 3;
    private const uint NinBalloonUserClick = PInvoke.WM_USER + 5;
    private const nuint WatchTimerId = 1;
    private const uint WmDwmColorizationChanged = 0x0320;
    private const int IdiApp = 32512; // grupa ikon z <ApplicationIcon>

    private static TrayIcon? current;
    private readonly uint taskbarCreated, msgSettingsChanged, msgSettingsActive, msgWavePreview, msgExit, msgUpdateAvailable;
    private Action? balloonClick;
    private readonly Dictionary<nuint, Action> once = [];
    private nuint nextOnceId = 100;
    private HWND hwnd;
    private HICON icon;
    private bool added;

    public event Action? ExitRequested;
    /// <summary>„Ustawienia…” z menu zasobnika.</summary>
    public event Action? SettingsRequested;
    /// <summary>„O programie App Bar” z menu zasobnika.</summary>
    public event Action? AboutRequested;
    /// <summary>Proces sprawdzający znalazł nowszą wersję (spakowana: major&lt;&lt;32 | minor&lt;&lt;16 | build).</summary>
    public event Action<long>? UpdateAvailable;
    /// <summary>Okno ustawień zapisało plik.</summary>
    public event Action? SettingsFileChanged;
    /// <summary>Okno ustawień aktywne (uchwyt) albo nie (0).</summary>
    public event Action<nint>? SettingsActive;
    /// <summary>Podgląd fali wł./wył. (ruszany suwak powiększenia lub fali).</summary>
    public event Action<bool>? WavePreview;
    /// <summary>Naciśnięty skrót paska.</summary>
    public event Action? HotkeyPressed;
    /// <summary>Zmiana akcentu w Windows.</summary>
    public event Action? AccentChanged;
    /// <summary>Tik timera kontrolnego (co 1 s, tylko między <see cref="StartWatch"/> a <see cref="StopWatch"/>).</summary>
    public event Action? WatchTick;

    /// <summary>Właściciel menu podręcznych (okno paska nie może być aktywne).</summary>
    public HWND Hwnd => hwnd;

    public TrayIcon()
    {
        current = this;
        var hinst = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value;
        fixed (char* cls = ClassName)
        {
            var wc = new WNDCLASSEXW { cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &WndProc, hInstance = hinst, lpszClassName = cls };
            PInvoke.RegisterClassEx(&wc);
            hwnd = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, cls, (PCWSTR)null, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, HWND.Null, HMENU.Null, hinst, null);
        }
        fixed (char* name = "TaskbarCreated") taskbarCreated = PInvoke.RegisterWindowMessage(name);
        fixed (char* name = BarMessages.SettingsChanged) msgSettingsChanged = PInvoke.RegisterWindowMessage(name);
        fixed (char* name = BarMessages.SettingsActive) msgSettingsActive = PInvoke.RegisterWindowMessage(name);
        fixed (char* name = BarMessages.WavePreview) msgWavePreview = PInvoke.RegisterWindowMessage(name);
        fixed (char* name = BarMessages.Exit) msgExit = PInvoke.RegisterWindowMessage(name);
        fixed (char* name = BarMessages.UpdateAvailable) msgUpdateAvailable = PInvoke.RegisterWindowMessage(name);

        int cx = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        icon = (HICON)PInvoke.LoadImage(hinst, (PCWSTR)(char*)IdiApp, GDI_IMAGE_TYPE.IMAGE_ICON, cx, cx, IMAGE_FLAGS.LR_DEFAULTCOLOR).Value;
        if (icon.IsNull) icon = PInvoke.LoadIcon(HINSTANCE.Null, PInvoke.IDI_APPLICATION);
        Add();
    }

    private NOTIFYICONDATAW Data(NOTIFY_ICON_DATA_FLAGS flags) => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = hwnd,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = WmTray,
        hIcon = icon,
    };

    private void Add()
    {
        var d = Data(NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP);
        d.szTip = "App Bar";
        added = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &d);
        if (!added) { Log.Info("ikona w zasobniku: NIM_ADD nie powiódł się"); return; }
        d.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, &d);
    }

    /// <summary>Dymek z ostrzeżeniem (np. „Nie znaleziono: …”).</summary>
    /// <param name="onClick">Klik w dymek (np. aktualizacja → okno „O programie”); null – zwykłe ostrzeżenie.</param>
    /// <param name="info">Zwykła wiadomość zamiast ostrzeżenia, także bez akcji po kliknięciu.</param>
    public void ShowBalloon(string title, string text, Action? onClick = null, bool info = false)
    {
        if (!added) return;
        balloonClick = onClick;
        var d = Data(NOTIFY_ICON_DATA_FLAGS.NIF_INFO);
        d.szInfoTitle = title.Length > 63 ? title[..63] : title;
        d.szInfo = text.Length > 255 ? text[..255] : text;
        d.dwInfoFlags = onClick is null && !info ? NOTIFY_ICON_INFOTIP_FLAGS.NIIF_WARNING : NOTIFY_ICON_INFOTIP_FLAGS.NIIF_INFO;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, &d);
    }

    private const int HotkeyId = 1;
    private Hotkey? registered;

    /// <summary>Zajmuje skrót w Windows (null – zwalnia). False, gdy ma go inny program.</summary>
    public bool SetHotkey(Hotkey? hotkey)
    {
        if (hotkey == registered) return true;
        if (registered is not null) PInvoke.UnregisterHotKey(hwnd, HotkeyId);
        registered = null;
        if (hotkey is not { } h) return true;
        var mods = HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        if (h.Ctrl) mods |= HOT_KEY_MODIFIERS.MOD_CONTROL;
        if (h.Alt) mods |= HOT_KEY_MODIFIERS.MOD_ALT;
        if (h.Shift) mods |= HOT_KEY_MODIFIERS.MOD_SHIFT;
        if (!PInvoke.RegisterHotKey(hwnd, HotkeyId, mods, (uint)h.Key)) return false;
        registered = h;
        return true;
    }

    public void StartWatch() => PInvoke.SetTimer(hwnd, WatchTimerId, 1000, null);

    public void StopWatch() => PInvoke.KillTimer(hwnd, WatchTimerId);

    /// <summary>Jednorazowo wykonaj <paramref name="act"/> na wątku UI po <paramref name="ms"/> ms.</summary>
    public void After(uint ms, Action act)
    {
        nuint id = nextOnceId++;
        once[id] = act;
        PInvoke.SetTimer(hwnd, id, ms, null);
    }

    /// <summary>Menu podręczne w punkcie ekranu; zwraca indeks wybranej pozycji (od 0) albo -1.</summary>
    /// <summary>
    /// Menu with sections and one level of submenus. Returns the chosen entry (its <see cref="MenuEntry.Act"/> is run
    /// by the caller once the menu is closed), or null.
    /// </summary>
    public static MenuEntry? ShowMenu(HWND owner, Point at, IReadOnlyList<MenuEntry> entries)
    {
        var all = new List<MenuEntry>();
        var menus = new List<HMENU>();
        HMENU Build(IReadOnlyList<MenuEntry> list)
        {
            var m = PInvoke.CreatePopupMenu();
            menus.Add(m);
            foreach (var e in list)
            {
                if (e.IsSeparator)
                {
                    PInvoke.AppendMenu(m, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default(PCWSTR));
                    continue;
                }
                if (e.Children is { Count: > 0 } children)
                {
                    var sub = Build(children);
                    fixed (char* t = e.Text) PInvoke.AppendMenu(m, MENU_ITEM_FLAGS.MF_POPUP, (nuint)(nint)sub.Value, t);
                    continue;
                }
                all.Add(e);
                var flags = MENU_ITEM_FLAGS.MF_STRING;
                if (!e.Enabled) flags |= MENU_ITEM_FLAGS.MF_GRAYED;
                if (e.Checked) flags |= MENU_ITEM_FLAGS.MF_CHECKED;
                fixed (char* t = e.Text) PInvoke.AppendMenu(m, flags, (nuint)all.Count, t);
            }
            return m;
        }

        var root = Build(entries);
        try
        {
            PInvoke.SetForegroundWindow(owner);
            int cmd = PInvoke.TrackPopupMenu(root, TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON,
                at.X, at.Y, 0, owner, null);
            PInvoke.PostMessage(owner, PInvoke.WM_NULL, default, default);
            return cmd >= 1 && cmd <= all.Count ? all[cmd - 1] : null;
        }
        finally
        {
            PInvoke.DestroyMenu(root); // niszczy też podmenu
        }
    }

    public static int ShowMenu(HWND owner, Point at, params string[] items)
    {
        var menu = PInvoke.CreatePopupMenu();
        try
        {
            for (int i = 0; i < items.Length; i++)
                fixed (char* t = items[i]) PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)(i + 1), t);
            // bez tego menu nie znika po kliknięciu obok (znany wymóg TrackPopupMenu)
            PInvoke.SetForegroundWindow(owner);
            int cmd = PInvoke.TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON,
                at.X, at.Y, 0, owner, null);
            PInvoke.PostMessage(owner, PInvoke.WM_NULL, default, default);
            return cmd - 1;
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static LRESULT WndProc(HWND h, uint msg, WPARAM w, LPARAM l)
    {
        var self = current;
        try
        {
            if (self != null && h == self.hwnd)
            {
                if (msg == self.taskbarCreated)
                {
                    Log.Info("Eksplorator uruchomiony ponownie – ikona w zasobniku od nowa");
                    self.Add();
                    return default;
                }
                if (msg == self.msgSettingsChanged) { self.SettingsFileChanged?.Invoke(); return default; }
                if (msg == self.msgSettingsActive) { self.SettingsActive?.Invoke((nint)w.Value); return default; }
                if (msg == self.msgExit) { self.ExitRequested?.Invoke(); return default; }
                if (msg == self.msgUpdateAvailable) { self.UpdateAvailable?.Invoke((long)w.Value); return default; }
                if (msg == self.msgWavePreview) { self.WavePreview?.Invoke(w.Value != 0); return default; }
                if (msg == PInvoke.WM_HOTKEY) { self.HotkeyPressed?.Invoke(); return default; }
                if (msg == PInvoke.WM_TIMER && w.Value == WatchTimerId) { self.WatchTick?.Invoke(); return default; }
                if (msg == PInvoke.WM_TIMER && self.once.Remove(w.Value, out var act))
                {
                    PInvoke.KillTimer(h, w.Value);
                    act();
                    return default;
                }
                if (msg == WmDwmColorizationChanged ||
                    (msg == PInvoke.WM_SETTINGCHANGE && l.Value != 0 && new string((char*)l.Value) == "ImmersiveColorSet"))
                {
                    self.AccentChanged?.Invoke();
                }
                if (msg == WmTray)
                {
                    uint ev = (uint)(l.Value & 0xFFFF); // NOTIFYICON_VERSION_4: zdarzenie w LOWORD(lParam)
                    if (ev == NinBalloonUserClick) { var click = self.balloonClick; self.balloonClick = null; click?.Invoke(); return default; }
                    if (ev is PInvoke.WM_CONTEXTMENU or PInvoke.WM_RBUTTONUP)
                    {
                        PInvoke.GetCursorPos(out var pt);
                        int choice = ShowMenu(h, new Point(pt.X, pt.Y), Strings.Get("Menu_Settings"), Strings.Get("Menu_About"), Strings.Get("Menu_Exit"));
                        if (choice == CmdSettings - 1) self.SettingsRequested?.Invoke();
                        else if (choice == CmdAbout - 1) self.AboutRequested?.Invoke();
                        else if (choice == CmdExit - 1) self.ExitRequested?.Invoke();
                    }
                    return default;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("zasobnik", ex);
        }
        return PInvoke.DefWindowProc(h, msg, w, l);
    }

    public void Dispose()
    {
        SetHotkey(null);
        if (added)
        {
            var d = Data(0);
            PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &d);
            added = false;
        }
        if (!hwnd.IsNull) { PInvoke.DestroyWindow(hwnd); hwnd = HWND.Null; }
        if (current == this) current = null;
    }
}

/// <summary>One menu line: a command, a greyed section title (<see cref="Enabled"/> false), a separator or a submenu.</summary>
internal sealed record MenuEntry(string Text, Action? Act = null, bool Enabled = true, bool Checked = false, IReadOnlyList<MenuEntry>? Children = null)
{
    public bool IsSeparator { get; init; }

    public static MenuEntry Separator { get; } = new(string.Empty) { IsSeparator = true };

    public static MenuEntry Title(string text) => new(text, Enabled: false);
}
