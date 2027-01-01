using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.App.Diagnostics;
using AppBar.App.Graphics;
using AppBar.Core.Config;
using AppBar.Core.Items;
using AppBar.Core.Localization;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Bar;

/// <summary>
/// Lista zawartości folderu pod ikoną: od najnowszych, klik otwiera. Folder i ikony czyta osobny wątek, bo dysk sieciowy
/// potrafi odpowiadać długo. W odróżnieniu od paska bierze fokus – działa Esc, strzałki i Enter, a klik obok ją zamyka.
/// Zamknięta nie trzyma pamięci GPU.
/// </summary>
internal sealed unsafe class FolderListWindow : IDisposable
{
    private const string ClassName = "AppBar.FolderList";
    private const uint WmData = PInvoke.WM_APP + 3, WmCloseSoon = PInvoke.WM_APP + 4;
    private const nuint ShowTimerId = 1;
    private const int MaxRows = 8, WidthDip = 340;

    private static FolderListWindow? current;
    private readonly Func<GfxDevice> gfx;
    private HWND hwnd;
    private IDCompositionTarget* target;
    private IDCompositionVisual* visual;
    private IDCompositionSurface* surface;

    /// <summary>Jedno otwarcie listy; wątek czytający pisze tylko do swojego.</summary>
    private sealed class Session(BarItem folder)
    {
        public readonly BarItem Folder = folder;
        public volatile FolderListing? Listing;
        public volatile bool Failed, Cancelled;
        public readonly ConcurrentDictionary<int, IconBitmap> Icons = new();
        public int IconPx;
    }

    private Session? session;
    private ListMetrics metrics;
    private ListScroll scroll = new(0, 0, 1);
    private Point anchor;
    private Rectangle screen, bounds, button;
    private float scale = 1;
    private bool shown, laidOut, buttonHot, pressedButton, tracking;
    private int pressedRow = -1;

    public event Action? Closed;

    /// <summary>Otwórz plik, podfolder albo sam folder (przycisk).</summary>
    public event Action<BarItem>? OpenRequested;

    public bool IsOpen => session != null;

    /// <summary>Id folderu z paska, którego lista jest otwarta.</summary>
    public string? FolderId => session?.Folder.Id;

    public bool Contains(Point p) => shown && bounds.Contains(p);

    public FolderListWindow(Func<GfxDevice> gfx)
    {
        this.gfx = gfx;
        current = this;
        fixed (char* cls = ClassName)
        {
            var hinst = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = hinst,
                lpszClassName = cls,
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
            };
            PInvoke.RegisterClassEx(&wc);
            var ex = WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP;
            hwnd = PInvoke.CreateWindowEx(ex, cls, (PCWSTR)null, WINDOW_STYLE.WS_POPUP, 0, 0, 1, 1, HWND.Null, HMENU.Null, hinst, null);
        }
    }

    /// <param name="at">Środek ikony i dolna krawędź paska (ekran, px).</param>
    public void Open(BarItem folder, Point at, float dpiScale, Rectangle monitor)
    {
        Close();
        anchor = at;
        scale = dpiScale;
        screen = monitor;
        var s = new Session(folder) { IconPx = (int)MathF.Ceiling(20 * dpiScale) };
        session = s;
        laidOut = false;
        var thread = new Thread(() => Read(s)) { IsBackground = true, Name = "lista folderu" };
        thread.SetApartmentState(ApartmentState.STA); // ikony daje powłoka
        thread.Start();
        PInvoke.SetTimer(hwnd, ShowTimerId, 150, null); // zwykły folder jest gotowy wcześniej – bez mignięcia „Wczytywanie…”
    }

    private void Read(Session s)
    {
        PInvoke.OleInitialize(null);
        try
        {
            var listing = FolderListing.Read(s.Folder.ParsingName);
            s.Listing = listing;
            Notify(s);
            for (int i = 0; i < listing.Entries.Count && !s.Cancelled; i++)
            {
                if (IconLoader.Load(listing.Entries[i].Path, null, s.IconPx) is not { } icon) continue;
                s.Icons[i] = icon;
                if (i % 8 == 7) Notify(s);
            }
            Notify(s);
        }
        catch (Exception e)
        {
            Log.Info($"lista folderu {s.Folder.ParsingName}: {e.Message}");
            s.Failed = s.Listing is null;
            Notify(s);
        }
        finally
        {
            PInvoke.OleUninitialize();
        }
    }

    private void Notify(Session s)
    {
        if (!s.Cancelled) PInvoke.PostMessage(hwnd, WmData, default, default);
    }

    public void Close()
    {
        if (session is not { } s) return;
        s.Cancelled = true;
        session = null;
        shown = false;
        pressedRow = -1;
        pressedButton = buttonHot = tracking = false;
        PInvoke.KillTimer(hwnd, ShowTimerId);
        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);
        ReleaseGraphics();
        Closed?.Invoke();
    }

    /// <summary>Zamknij za chwilę (z haka myszy nie wolno robić nic dłuższego).</summary>
    public void CloseSoon() => PInvoke.PostMessage(hwnd, WmCloseSoon, default, default);

    private void ReleaseGraphics()
    {
        if (visual != null) { visual->Release(); visual = null; }
        if (target != null) { target->Release(); target = null; }
        if (surface != null) { surface->Release(); surface = null; }
    }

    // ---------- układ i rysowanie ----------

    private void Refresh()
    {
        if (session is not { } s) return;
        if (!laidOut && (s.Listing != null || s.Failed || !shown)) LayOut(s);
        Draw();
        if (shown) return;
        shown = true;
        PInvoke.KillTimer(hwnd, ShowTimerId);
        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOW);
        PInvoke.SetForegroundWindow(hwnd);
    }

    private void LayOut(Session s)
    {
        laidOut = s.Listing != null || s.Failed;
        int count = s.Listing?.Entries.Count ?? 0;
        int gap = (int)(10 * scale), margin = (int)(8 * scale);
        int width = Math.Min((int)(WidthDip * scale), screen.Width - 2 * margin);
        int top = anchor.Y + gap;
        int rows = Math.Clamp(count, 1, MaxRows);
        while (rows > 1 && new ListMetrics(scale, width, rows).Height > screen.Bottom - margin - top) rows--;
        metrics = new ListMetrics(scale, width, rows);
        scroll = new ListScroll(count, rows, metrics.Row);
        int left = Math.Clamp(anchor.X - width / 2, screen.Left + margin, screen.Right - margin - width);
        bounds = new Rectangle(left, top, width, metrics.Height);

        ReleaseGraphics();
        var g = gfx();
        surface = g.CreateSurface(width, metrics.Height);
        IDCompositionTarget* t;
        g.DComp->CreateTargetForHwnd(hwnd, true, &t);
        target = t;
        IDCompositionVisual* v;
        g.DComp->CreateVisual(&v);
        visual = v;
        visual->SetContent((Windows.Win32.System.Com.IUnknown*)surface);
        target->SetRoot(visual);
        PInvoke.SetWindowPos(hwnd, HWND.HWND_TOPMOST, left, top, width, metrics.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    private void Draw()
    {
        if (session is not { } s || surface == null) return;
        var entries = s.Listing?.Entries ?? [];
        int first = scroll.Offset / metrics.Row;
        var rows = new List<ListRow>();
        var now = DateTime.Now;
        string today = Strings.Get("List_Today"), yesterday = Strings.Get("List_Yesterday");
        for (int i = first; i < Math.Min(entries.Count, first + metrics.RowCount + 1); i++)
            rows.Add(new ListRow(entries[i].Name, FolderListing.When(entries[i].Changed, now, Strings.Culture, today, yesterday),
                s.Icons.GetValueOrDefault(i), i == scroll.Selected));
        string? message = s.Failed ? Strings.Get("List_Error") : s.Listing is null ? Strings.Get("List_Loading") : entries.Count == 0 ? Strings.Get("List_Empty") : null;
        string footer = entries.Count == 0 ? ""
            : s.Listing!.Total > entries.Count ? Strings.Format("List_CountMore", entries.Count, s.Listing.Total)
            : Strings.Format("List_Count", entries.Count);
        var view = new ListView(s.Folder.Label, Strings.Get("List_Explorer"), buttonHot, rows, first, scroll.Offset, entries.Count, message, footer);
        var g = gfx();
        button = TileRenderer.List(g, surface, metrics, view, (24 / 255f, 26 / 255f, 34 / 255f));
        g.DComp->Commit();
    }

    // ---------- wejście ----------

    private int RowAt(int x, int y) => x < metrics.Pad || x >= metrics.Width - metrics.Pad ? -1 : scroll.RowAt(y - metrics.RowsTop);

    private void Hover(int x, int y)
    {
        bool hot = button.Contains(x, y);
        int row = RowAt(x, y);
        if (hot == buttonHot && row == scroll.Selected) return;
        buttonHot = hot;
        scroll.Select(row);
        Draw();
    }

    private void OpenRow(int row)
    {
        if (session?.Listing is not { } l || row < 0 || row >= l.Entries.Count) return;
        var e = l.Entries[row];
        var kind = e.IsFolder ? ItemKind.Folder
            : e.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ItemKind.Program
            : ItemKind.File;
        Finish(new BarItem(BarItem.NewId(), kind, e.Path, e.Name));
    }

    private void Finish(BarItem item)
    {
        Close(); // najpierw: trzyma pasek otwarty
        OpenRequested?.Invoke(item);
    }

    private bool Key(uint key)
    {
        switch ((VIRTUAL_KEY)key)
        {
            case VIRTUAL_KEY.VK_ESCAPE: Close(); return true;
            case VIRTUAL_KEY.VK_RETURN:
                if (scroll.Selected >= 0) OpenRow(scroll.Selected);
                else if (session is { } s) Finish(s.Folder);
                return true;
            case VIRTUAL_KEY.VK_DOWN: scroll.Move(1); break;
            case VIRTUAL_KEY.VK_UP: scroll.Move(-1); break;
            case VIRTUAL_KEY.VK_NEXT: scroll.Move(metrics.RowCount); break;
            case VIRTUAL_KEY.VK_PRIOR: scroll.Move(-metrics.RowCount); break;
            case VIRTUAL_KEY.VK_HOME: scroll.MoveToStart(); break;
            case VIRTUAL_KEY.VK_END: scroll.MoveToEnd(); break;
            default: return false;
        }
        Draw();
        return true;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static LRESULT WndProc(HWND h, uint msg, WPARAM w, LPARAM l)
    {
        try
        {
            if (current is { } self && h == self.hwnd && self.session != null && self.Handle(msg, w, l)) return default;
        }
        catch (Exception ex)
        {
            Log.Error($"lista folderu, wiadomość 0x{msg:X4}", ex); // np. utracone urządzenie GPU
            try { current?.Close(); } catch (Exception e) { Log.Error("lista folderu: zamknięcie", e); }
            return default;
        }
        return PInvoke.DefWindowProc(h, msg, w, l);
    }

    private bool Handle(uint msg, WPARAM w, LPARAM l)
    {
        int x = (short)(l.Value & 0xFFFF), y = (short)((l.Value >> 16) & 0xFFFF);
        switch (msg)
        {
            case WmData:
            case PInvoke.WM_TIMER when w.Value == ShowTimerId:
                Refresh();
                return true;
            case WmCloseSoon:
                Close();
                return true;
            case PInvoke.WM_ACTIVATE when shown && (w.Value & 0xFFFF) == 0: // inne okno, Alt+Tab
                CloseSoon();
                return false;
            case PInvoke.WM_KEYDOWN:
                return Key((uint)w.Value);
            case PInvoke.WM_MOUSEMOVE:
                if (!tracking)
                {
                    var track = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE, hwndTrack = hwnd };
                    tracking = PInvoke.TrackMouseEvent(ref track);
                }
                Hover(x, y);
                return true;
            case PInvoke.WM_MOUSELEAVE:
                tracking = false;
                Hover(-1, -1);
                return true;
            case PInvoke.WM_MOUSEWHEEL:
                scroll.ScrollBy(-(short)((w.Value >> 16) & 0xFFFF) * 3 * metrics.Row / 120);
                scroll.Select(RowAt(x - bounds.X, y - bounds.Y)); // kółko podaje położenie na ekranie
                Draw();
                return true;
            case PInvoke.WM_LBUTTONDOWN:
                pressedButton = button.Contains(x, y);
                pressedRow = RowAt(x, y);
                return true;
            case PInvoke.WM_LBUTTONUP:
                if (pressedButton && button.Contains(x, y)) Finish(session!.Folder);
                else if (pressedRow >= 0 && pressedRow == RowAt(x, y)) OpenRow(pressedRow);
                pressedRow = -1;
                pressedButton = false;
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        Close();
        if (!hwnd.IsNull) { PInvoke.DestroyWindow(hwnd); hwnd = HWND.Null; }
        if (current == this) current = null;
    }
}
