using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.App.Diagnostics;
using AppBar.App.Graphics;
using AppBar.Core.Config;
using AppBar.Core.Display;
using AppBar.Core.Input;
using AppBar.Core.Items;
using AppBar.Core.Layout;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Bar;

/// <summary>
/// Pasek: jedno okno DirectComposition, które stoi w miejscu przy górnej krawędzi monitora
/// (tło 9-slice z przydymionego szkła + szum, kafelki, etykieta); obszar kliku ograniczony regionem okna.
/// Animacja to tylko zmiana transformacji visuali + regionu + <c>Commit()</c>.
/// </summary>
internal sealed unsafe class BarWindow : IDisposable
{
    private const string ClassName = "AppBar.Window";
    private static readonly LayoutMetrics M = new();
    private static BarWindow? current;

    private GfxDevice g;
    private MonitorInfo monitor;
    private float s;            // skala DPI
    private float maxScale;
    private HWND content;

    private IDCompositionTarget* target;
    private IDCompositionVisual* root, bgL, bgM, bgR, noiseVisual, labelVisual, hintVisual;
    private bool treeReady; // false po nieudanym BuildTree – Apply nic wtedy nie robi, zamiast sięgać po null
    private IDCompositionSurface* bgSurface, noiseSurface, labelSurface, hintSurface;
    private int hintW, hintH;

    private readonly List<Slot> slots = [];
    private SlotKind[] kinds = [];
    private float[] centers = [], lastScales = [], scratch = [];
    // przeciąganie: pozycja niewidoczna w pasku (jedzie w okienku ikony) i ostatnie położenie paska dla SlotScreenCenter
    private int hiddenIndex = -1, lastOffY;
    private float lastOrigin;
    // dwa rzędy (TwoRows): położenia od środka paska, który stoi w miejscu
    private int[] rows = [];
    private bool secondRow, secondRowOpen, tallShown;
    private float anchorTop, anchorBottom;
    private IDCompositionSurface* bgTallSurface, noiseTallSurface;
    private int labelIndex = -1, labelW, labelH, lastLabel = -1;
    private float lastSlide;

    // geometria w px okna
    private bool windowPosPending;
    private int winX, winY, winW, winH, topGap, barH, barTallH, capPx, padPx, restPx, maxPx, sepW, sepH, noiseW;

    // przydymione szkło bez rozmycia systemowego (rozmycie DWM na Win10 zawsze kryje cały prostokąt okna,
    // regionu nie słucha – docs/spike-rozmycie.md): odcień makiety A, gęstszy dla czytelności, + drobny szum
    private (float R, float G, float B) glassColor = (24 / 255f, 26 / 255f, 34 / 255f);
    private float glassOpacity = 0.82f;
    private const byte NoiseAlpha = 12;
    private float radiusPx;
    private Rectangle lastLabelRgn = Rectangle.Empty;
    // obszar kliku: szkło + wystające pod nie powiększone kafelki (bufory wielokrotnego użytku – Apply idzie co klatkę)
    private readonly List<Rectangle> tileRects = [], regionRects = [], lastRegionRects = [];

    private sealed class Slot
    {
        public required BarItem Item { get; set; }
        public required SlotKind Kind;
        public IconBitmap? Icon;
        public IDCompositionVisual* Visual;
        public IDCompositionSurface* Rest, Max;
        public bool UsingMax;
        public bool Hidden;
        /// <summary>Kafelek akcji (null dla programów, folderów…) i jego stan („wyciszone”).</summary>
        public BarAction? Action;
        public BarActionState State;
        public char Glyph => Action is null ? '\0' : State == BarActionState.Active ? Action.ActiveGlyph : Action.Glyph;
        public string Label => Action is { } a && CustomLabel(Item) is null ? a.LabelFor(State) : Item.Label;

        private static string? CustomLabel(BarItem i) => string.IsNullOrWhiteSpace(i.CustomName) ? null : i.CustomName;
    }

    /// <summary>Stan kafelków akcji (np. czy mikrofon jest wyciszony), czytany przy budowaniu kafelków.</summary>
    public Func<BarAction, BarActionState>? ActionState { get; set; }

    /// <summary>Wygląd pozycji do okienka unoszonej ikony.</summary>
    public readonly record struct DragTile(SlotKind Kind, uint Top, uint Bottom, IconBitmap? Icon, bool Missing);

    public event Action<int>? ItemClicked;

    // klik tylko, gdy wciśnięto i puszczono na tej samej pozycji bez przeciągnięcia
    private readonly ClickGesture click = new(
        Math.Max(1, PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXDRAG)),
        Math.Max(1, PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYDRAG)));

    /// <summary>Przeciąganie pozycji zaczęte (indeks, kursor na ekranie).</summary>
    public event Action<int, Point>? DragStarted;

    /// <summary>Puszczenie przycisku po przeciąganiu (kursor na ekranie).</summary>
    public event Action<Point>? DragEnded;

    /// <summary>Przeciąganie przerwane (utrata myszy, Esc przez <see cref="AbortDrag"/>).</summary>
    public event Action? DragCancelled;
    public event Action<int, Point>? ItemRightClicked;
    public event Action<Point>? EmptyRightClicked;

    /// <summary>Wybudzenie albo zmiana ekranów: urządzenie GPU mogło zostać utracone – sprawdź (od razu i ponownie po 2 s).</summary>
    public event Action? GraphicsCheckRequested;

    /// <summary>Budzik pętli: <see cref="PostWake"/> albo upływ <see cref="SetWakeTimer"/>.</summary>
    public event Action? Woken;

    /// <summary>Zmiana monitorów albo DPI (zebrana w jedno zdarzenie po 300 ms ciszy).</summary>
    public event Action? DisplayChanged;

    /// <summary>Co kilka sekund (<see cref="StartHookCheck"/>): sprawdź, czy hak myszy żyje.</summary>
    public event Action? HookCheck;

    /// <summary>Takt sprawdzania brakujących ikon po starcie (<see cref="StartIconPoll"/>).</summary>
    public event Action? IconPoll;

    /// <summary>Podłączono wolumin (WM_DEVICECHANGE) albo <see cref="ScheduleDriveRetry"/> – po krótkiej chwili.</summary>
    public event Action? DriveRetry;

    private const nuint RecheckTimerId = 1, WakeTimerId = 2, DisplayTimerId = 3, HookCheckTimerId = 4, IconPollTimerId = 5, DriveRetryTimerId = 6;
    private const uint WmWake = PInvoke.WM_APP + 1;

    /// <summary>Prostokąt samego paska (ekran, px) przy obecnym wysunięciu.</summary>
    public RectangleF BarScreenBounds { get; private set; }

    /// <summary>Obszar, który łapie kliknięcia (ekran, px): pasek od górnej krawędzi monitora + powiększone kafelki + etykieta.</summary>
    public RectangleF HitScreenBounds { get; private set; }

    /// <summary>Lewa i prawa krawędź paska przy skali 1 (ekran, px) – szerokość strefy wyczuwania.</summary>
    public (float Left, float Right) RestZone { get; private set; }

    /// <summary>Szerokość paska przy skali 1 (DIP).</summary>
    public float RestWidthDip => (RestZone.Right - RestZone.Left) / s;

    public HWND ContentHwnd => content;

    public MonitorInfo Monitor => monitor;

    public BarWindow(GfxDevice gfx, MonitorInfo monitor, double maxScale)
    {
        g = gfx;
        this.monitor = monitor;
        this.maxScale = (float)maxScale;
        current = this;
        RegisterClass();
        var ex = WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        fixed (char* cls = ClassName)
        {
            var hinst = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value;
            content = PInvoke.CreateWindowEx(ex | WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP, cls, (PCWSTR)null, WINDOW_STYLE.WS_POPUP, 0, 0, 1, 1, HWND.Null, HMENU.Null, hinst, null);
        }
        ComputeGeometry();
        BuildTree();
    }

    private static void RegisterClass()
    {
        fixed (char* cls = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value,
                lpszClassName = cls,
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
            };
            PInvoke.RegisterClassEx(&wc); // drugi raz zwraca 0 – bez znaczenia
        }
    }

    // ---------- geometria ----------

    /// <summary>
    /// Wymiary z DPI i powiększenia. <paramref name="immediate"/> = false (przebudowa widocznego paska): okno zmienia
    /// rozmiar i obszar dopiero w następnym <see cref="Apply"/>, razem z nową treścią – bez pustej klatki.
    /// </summary>
    private void ComputeGeometry(bool immediate = true)
    {
        s = monitor.Dpi / 96f;
        topGap = (int)Math.Round(8 * s);
        barH = (int)Math.Round(60 * s);
        barTallH = (int)Math.Round(TwoRows.Height(M) * s);
        radiusPx = 20 * s;
        capPx = (int)Math.Ceiling(radiusPx) + 1;
        padPx = (int)Math.Ceiling(6 * s);
        restPx = (int)Math.Round(M.BaseSize * s);
        maxPx = (int)Math.Ceiling(M.BaseSize * maxScale * s);
        sepW = Math.Max(1, (int)Math.Round((M.SeparatorWidth + 2 * M.SeparatorMargin) * s));
        sepH = restPx;

        // okno i szum liczone na największe możliwe powiększenie, nie na bieżące: zmiana powiększenia (suwak)
        // nie rusza okna – przesunięcie okna i nowa treść nie trafiają na ekran w tej samej klatce, pasek by się rwał
        var limitScales = new float[kinds.Length];
        Array.Fill(limitScales, (float)AppSettings.MaxScaleLimit);
        var tmp = new float[kinds.Length];
        float maxBarW = BarLayout.Compute(kinds, limitScales, M, tmp) * s;
        int limitPx = (int)Math.Ceiling(M.BaseSize * AppSettings.MaxScaleLimit * s);
        int margin = (int)Math.Ceiling(90 * s); // etykieta skrajnej ikony może wystawać poza pasek
        noiseW = (int)Math.Ceiling(Math.Max(maxBarW, 360 * s)); // pusty pasek z napisem też potrzebuje szumu
        int oldX = winX, oldY = winY, oldW = winW, oldH = winH;
        winW = (int)Math.Ceiling(Math.Max(maxBarW, 360 * s)) + 2 * margin;
        winH = topGap + (int)Math.Ceiling(M.PadY * s) + limitPx + (int)Math.Ceiling(40 * s);
        if (secondRow) winH += (int)Math.Ceiling(M.Unit * s);
        winX = monitor.Bounds.Left + (monitor.Bounds.Width - winW) / 2;
        winY = monitor.Bounds.Top;

        if (!immediate)
        {
            windowPosPending |= winX != oldX || winY != oldY || winW != oldW || winH != oldH;
            return;
        }
        windowPosPending = false;
        const SET_WINDOW_POS_FLAGS f = SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER;
        PInvoke.SetWindowPos(content, HWND.Null, winX, winY, winW, winH, f);
        // pusty region do pierwszego Apply: nic nie widać i nic nie łapie kliknięć
        SetRegion(content, PInvoke.CreateRectRgn(0, 0, 0, 0), false);
        lastRegionRects.Clear();
        lastLabelRgn = Rectangle.Empty;
    }

    // ---------- drzewo DirectComposition ----------

    private void BuildTree()
    {
        if (target == null)
        {
            IDCompositionTarget* t;
            g.DComp->CreateTargetForHwnd(content, true, &t);
            target = t;
        }
        root = NewVisual();
        target->SetRoot(root); // przy przebudowie stare drzewo widać do Commit z nowym

        var noise = GlassNoise.Create(noiseW, barH, seed: 1, alpha: NoiseAlpha);
        bgSurface = TileRenderer.Background(g, capPx, barH, radiusPx, glassColor, glassOpacity, noise, noiseW);
        tallShown = false;
        bgL = NewVisual(); bgM = NewVisual(); bgR = NewVisual();
        foreach (var v in new[] { (nint)bgL, (nint)bgM, (nint)bgR })
        {
            var vis = (IDCompositionVisual*)v;
            vis->SetContent((Windows.Win32.System.Com.IUnknown*)bgSurface);
            root->AddVisual(vis, false, null);
        }
        var cl = new D2D_RECT_F { left = 0, top = 0, right = capPx, bottom = TallestH };
        bgL->SetClip(&cl);
        var cm = new D2D_RECT_F { left = capPx, top = 0, right = capPx + 1, bottom = TallestH };
        bgM->SetClip(&cm);
        bgM->SetBitmapInterpolationMode(DCOMPOSITION_BITMAP_INTERPOLATION_MODE.DCOMPOSITION_BITMAP_INTERPOLATION_MODE_NEAREST_NEIGHBOR);
        var cr = new D2D_RECT_F { left = capPx + 1, top = 0, right = 2 * capPx + 1, bottom = TallestH };
        bgR->SetClip(&cr);

        // kolejność warstw jawnie przez widok odniesienia: tło < szum < kafelki < etykieta
        noiseSurface = TileRenderer.NoiseStrip(g, noise, noiseW, barH);
        if (secondRow)
        {
            var tall = GlassNoise.Create(noiseW, barTallH, seed: 1, alpha: NoiseAlpha);
            bgTallSurface = TileRenderer.Background(g, capPx, barTallH, radiusPx, glassColor, glassOpacity, tall, noiseW);
            noiseTallSurface = TileRenderer.NoiseStrip(g, tall, noiseW, barTallH);
        }
        noiseVisual = NewVisual();
        noiseVisual->SetContent((Windows.Win32.System.Com.IUnknown*)noiseSurface);
        root->AddVisual(noiseVisual, true, bgR);

        labelVisual = NewVisual();
        root->AddVisual(labelVisual, true, noiseVisual);
        labelIndex = -1;

        foreach (var slot in slots) CreateSlotVisual(slot);

        if (slots.Count == 0)
        {
            hintSurface = TileRenderer.Hint(g, AppBar.Core.Localization.Strings.Get("Bar_EmptyHint"), s, out hintW, out hintH);
            hintVisual = NewVisual();
            hintVisual->SetContent((Windows.Win32.System.Com.IUnknown*)hintSurface);
            root->AddVisual(hintVisual, true, noiseVisual);
        }
        treeReady = true;
    }

    private int TallestH => secondRow ? barTallH : barH;

    /// <summary>Szkło na jeden albo dwa rzędy (podmiana treści w tej samej klatce co ikony).</summary>
    private void SetTall(bool tall)
    {
        if (tall == tallShown) return;
        tallShown = tall;
        var bg = (Windows.Win32.System.Com.IUnknown*)(tall ? bgTallSurface : bgSurface);
        bgL->SetContent(bg);
        bgM->SetContent(bg);
        bgR->SetContent(bg);
        noiseVisual->SetContent((Windows.Win32.System.Com.IUnknown*)(tall ? noiseTallSurface : noiseSurface));
    }

    /// <summary>Szerokość paska w DIP przy danych skalach (pusty pasek mieści napis-podpowiedź).</summary>
    private float BarWidthDip(ReadOnlySpan<float> scales, Span<float> centersOut) =>
        kinds.Length == 0 && hintW > 0 ? hintW / s + 2 * M.PadX : BarLayout.Compute(kinds, scales, M, centersOut);

    private IDCompositionVisual* NewVisual()
    {
        IDCompositionVisual* v;
        g.DComp->CreateVisual(&v);
        return v;
    }

    private void CreateSlotVisual(Slot slot)
    {
        slot.Visual = NewVisual();
        slot.Visual->SetBitmapInterpolationMode(DCOMPOSITION_BITMAP_INTERPOLATION_MODE.DCOMPOSITION_BITMAP_INTERPOLATION_MODE_LINEAR);
        if (slot.Kind == SlotKind.Separator)
        {
            slot.Rest = TileRenderer.Separator(g, sepW, sepH);
            slot.Visual->SetContent((Windows.Win32.System.Com.IUnknown*)slot.Rest);
        }
        else
        {
            var (top, bottom) = ColorsOf(slot);
            bool missing = slot.Icon is null && slot.Action is null;
            slot.Rest = TileRenderer.Tile(g, restPx, padPx, top, bottom, slot.Icon, missing, slot.Glyph, slot.State == BarActionState.Unavailable);
            slot.Max = TileRenderer.Tile(g, maxPx, padPx, top, bottom, slot.Icon, missing, slot.Glyph, slot.State == BarActionState.Unavailable);
            slot.Visual->SetContent((Windows.Win32.System.Com.IUnknown*)slot.Rest);
            slot.UsingMax = false;
        }
        // zaraz nad szumem, czyli pod etykietą
        root->AddVisual(slot.Visual, true, noiseVisual);
    }

    private static (uint Top, uint Bottom) ColorsOf(Slot slot) =>
        slot.Action is not null && slot.Item.TileTopArgb is null
            ? slot.State switch
            {
                BarActionState.Active => (0xFFC24545u, 0xFF8A2A2Au), // „wyciszone” na czerwono
                BarActionState.Unavailable => (0xFF34373Cu, 0xFF26282Cu), // brak urządzenia: bledszy
                _ => (0xFF4B5058u, 0xFF2C3036u), // grafit
            }
            : slot.Item.TileTopArgb is uint tt && slot.Item.TileBottomArgb is uint bb
            ? (tt, bb)
            : slot.Icon is { } ic ? TileColor.Compute(ic.BgraPremul, ic.Width, ic.Height, ic.Width * 4) : (0xFF555555u, 0xFF333333u);

    /// <summary>Powierzchnia unoszonej pozycji: kafelek ok. 1,2× z cieniem (albo dłuższy separator). Zwalnia wywołujący.</summary>
    public IDCompositionSurface* RenderDragSurface(GfxDevice gfx, int index, out int width, out int height)
    {
        var slot = slots[index];
        if (slot.Kind == SlotKind.Separator)
        {
            width = sepW;
            height = (int)Math.Round(sepH * DragLift);
            return TileRenderer.Separator(gfx, width, height);
        }
        int tile = (int)Math.Round(restPx * DragLift);
        width = height = tile + 2 * padPx;
        var (top, bottom) = ColorsOf(slot);
        return TileRenderer.Tile(gfx, tile, padPx, top, bottom, slot.Icon, slot.Icon is null && slot.Action is null, slot.Glyph, slot.State == BarActionState.Unavailable);
    }

    /// <summary>
    /// Ile razy trzeba zmniejszyć unoszoną kopię pozycji <paramref name="index"/>, żeby miała rozmiar kafelka w pasku
    /// (w poziomie, w pionie).
    /// </summary>
    public (float X, float Y) DragShrink(int index)
    {
        if (index < 0 || index >= slots.Count) return (1, 1);
        if (slots[index].Kind == SlotKind.Separator)
            return (1, sepH / (float)Math.Max(1, (int)Math.Round(sepH * DragLift)));
        float k = restPx / (float)Math.Max(1, (int)Math.Round(restPx * DragLift));
        return (k, k);
    }

    /// <summary>Powiększenie unoszonej ikony.</summary>
    private const float DragLift = 1.2f;

    /// <summary>Ikony w obecnej kolejności (żeby po przestawieniu nie wczytywać ich z dysku od nowa).</summary>
    public IReadOnlyList<IconBitmap?> Icons => slots.Select(x => x.Icon).ToList();

    /// <summary>Środek miejsca o środku <paramref name="centerDip"/> na ekranie (px) przy ostatniej klatce.</summary>
    public PointF SlotScreenCenter(float centerDip, int row = 0) =>
        new(winX + lastOrigin + centerDip * s, winY + lastOffY + topGap + TwoRows.TileTop(row, 1, M) * s + restPx / 2f);

    /// <summary>Przerwij przeciąganie (Esc, przebudowa listy): bez kliku, z <see cref="DragCancelled"/>.</summary>
    public void AbortDrag()
    {
        bool was = click.Dragging;
        click.Cancel(); // przed zwolnieniem myszy – WM_CAPTURECHANGED nie zgłosi wtedy drugi raz
        if (PInvoke.GetCapture() == content) PInvoke.ReleaseCapture();
        if (was) DragCancelled?.Invoke();
    }

    /// <param name="keepTarget">Przebudowa na tym samym urządzeniu: cel okna zostaje, więc do Commit widać stare drzewo.</param>
    private void ReleaseTree(bool keepTarget = false)
    {
        treeReady = false;
        foreach (var slot in slots) ReleaseSlot(slot);
        Release(ref labelSurface);
        ReleaseV(ref labelVisual);
        ReleaseV(ref bgL); ReleaseV(ref bgM); ReleaseV(ref bgR); ReleaseV(ref noiseVisual); ReleaseV(ref hintVisual);
        Release(ref bgSurface); Release(ref noiseSurface); Release(ref bgTallSurface); Release(ref noiseTallSurface); Release(ref hintSurface); hintW = hintH = 0;
        ReleaseV(ref root);
        if (!keepTarget && target != null) { target->Release(); target = null; }
    }

    private static void ReleaseSlot(Slot slot)
    {
        if (slot.Visual != null) { slot.Visual->Release(); slot.Visual = null; }
        if (slot.Rest != null) { slot.Rest->Release(); slot.Rest = null; }
        if (slot.Max != null) { slot.Max->Release(); slot.Max = null; }
    }

    private static void Release(ref IDCompositionSurface* p)
    {
        if (p != null) { p->Release(); p = null; }
    }

    private static void ReleaseV(ref IDCompositionVisual* p)
    {
        if (p != null) { p->Release(); p = null; }
    }

    // ---------- API ----------

    public int IconPixelSize => maxPx;

    /// <summary>Skala DPI monitora (px na DIP).</summary>
    public float Scale => s;

    /// <summary>Wstawia do kolejki budzik <see cref="Woken"/> (bezpieczne z haka myszy – nie blokuje go).</summary>
    public void PostWake() => PInvoke.PostMessage(content, WmWake, default, default);

    /// <summary>Jednorazowy budzik po <paramref name="ms"/> ms (zastępuje poprzedni).</summary>
    public void SetWakeTimer(uint ms) => PInvoke.SetTimer(content, WakeTimerId, Math.Max(1u, ms), null);

    public void KillWakeTimer() => PInvoke.KillTimer(content, WakeTimerId);

    /// <summary>Stały timer strażnika haka myszy (<see cref="HookCheck"/>).</summary>
    public void StartHookCheck(uint ms) => PInvoke.SetTimer(content, HookCheckTimerId, ms, null);

    /// <summary>Stały timer sprawdzania brakujących ikon (<see cref="IconPoll"/>).</summary>
    public void StartIconPoll(uint ms) => PInvoke.SetTimer(content, IconPollTimerId, ms, null);

    public void StopIconPoll() => PInvoke.KillTimer(content, IconPollTimerId);

    /// <summary>Jednorazowe <see cref="DriveRetry"/> po <paramref name="ms"/> ms (zastępuje poprzednie).</summary>
    public void ScheduleDriveRetry(uint ms) => PInvoke.SetTimer(content, DriveRetryTimerId, ms, null);

    /// <summary>Ponowne sprawdzenie GPU za chwilę (po błędzie rysowania albo nieudanym odtworzeniu urządzenia).</summary>
    public void ScheduleGraphicsRecheck(uint ms) => PInvoke.SetTimer(content, RecheckTimerId, ms, null);

    /// <summary>Nowe maksymalne powiększenie: przelicza rozmiary (też <see cref="IconPixelSize"/>); powierzchnie odtworzy następne <see cref="SetItems"/>.</summary>
    public void SetMaxScale(double value)
    {
        maxScale = (float)value;
        ComputeGeometry(immediate: false); // okno zmieni rozmiar w Apply po SetItems
    }

    /// <summary>Barwa i krycie szkła; przerysowuje tło tylko przy zmianie.</summary>
    public void SetGlass((float R, float G, float B) color, float opacity)
    {
        if (color == glassColor && Math.Abs(opacity - glassOpacity) < 1e-4f) return;
        glassColor = color;
        glassOpacity = opacity;
        if (!treeReady || bgSurface == null) return;
        var noise = GlassNoise.Create(noiseW, barH, seed: 1, alpha: NoiseAlpha);
        TileRenderer.DrawBackground(g, bgSurface, capPx, barH, radiusPx, glassColor, glassOpacity, noise, noiseW);
        if (bgTallSurface != null)
            TileRenderer.DrawBackground(g, bgTallSurface, capPx, barTallH, radiusPx, glassColor, glassOpacity,
                GlassNoise.Create(noiseW, barTallH, seed: 1, alpha: NoiseAlpha), noiseW);
        g.DComp->Commit();
    }

    /// <summary>Nowa lista pozycji: geometria i całe drzewo od nowa (rzadkie – start, dodanie, usunięcie).</summary>
    public void SetItems(IReadOnlyList<BarItem> items, IReadOnlyList<IconBitmap?> icons)
    {
        bool sameCount = items.Count == slots.Count;
        ReleaseTree(keepTarget: true);
        slots.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var kind = items[i].Kind == ItemKind.Separator ? SlotKind.Separator : SlotKind.Item;
            var action = items[i].Kind == ItemKind.Action ? BarActions.Find(items[i].ParsingName) : null;
            slots.Add(new Slot
            {
                Item = items[i],
                Kind = kind,
                Icon = i < icons.Count ? icons[i] : null,
                Action = action,
                State = action is { HasState: true } && ActionState is { } state ? state(action) : BarActionState.Normal,
            });
        }
        kinds = slots.Select(x => x.Kind).ToArray();
        UpdateRows();
        centers = new float[kinds.Length];
        scratch = new float[kinds.Length];
        hiddenIndex = -1;
        if (!sameCount) lastScales = Enumerable.Repeat(1f, kinds.Length).ToArray(); // ta sama liczba: fala zostaje
        ComputeGeometry(immediate: false);
        BuildTree();
        Apply(lastScales, lastSlide, -1);
    }

    /// <summary>
    /// Po przesunięciu przeciąganiem: ta sama lista w nowej kolejności. Kafelki i ich powierzchnie zostają (bez
    /// przebudowy drzewa, która na chwilę gasiła pasek); przesunięta pozycja znów jest widoczna od następnego
    /// <see cref="Apply"/>.
    /// </summary>
    public void MoveSlot(int from, int insertAt, IReadOnlyList<BarItem> items)
    {
        if (from < 0 || from >= slots.Count || items.Count != slots.Count) return;
        var moved = slots[from];
        slots.RemoveAt(from);
        slots.Insert(Math.Clamp(insertAt, 0, slots.Count), moved);
        for (int i = 0; i < slots.Count; i++) slots[i].Item = items[i];
        kinds = slots.Select(x => x.Kind).ToArray();
        UpdateRows();
        lastScales = AppBar.Core.Layout.Reorder.Move(lastScales, from, insertAt).ToArray();
        hiddenIndex = -1;
        labelIndex = -1; // etykieta pod nowym indeksem – SetLabel ją odtworzy
        if (labelVisual != null) labelVisual->SetContent(null);
        Release(ref labelSurface);
    }

    private void UpdateRows() => rows = slots.Select(x => secondRow && x.Item.SecondRow ? 1 : 0).ToArray();

    /// <summary>Drugi rząd dozwolony w ustawieniach; działa od następnego <see cref="SetItems"/>.</summary>
    public bool SecondRow
    {
        get => secondRow;
        set => secondRow = value;
    }

    /// <summary>Miejsce na drugi rząd, także pusty – na czas przeciągania.</summary>
    public bool SecondRowOpen
    {
        get => secondRowOpen;
        set => secondRowOpen = value && secondRow;
    }

    /// <summary>Pasek ma teraz dwa rzędy: położenia X są od środka paska, nie od lewej krawędzi.</summary>
    public bool HasTwoRows => secondRow && slots.Count > 0 && (secondRowOpen || rows.Contains(1));

    /// <summary>Rząd każdej pozycji (0 = górny).</summary>
    public ReadOnlySpan<int> Rows => rows;

    /// <summary>Rząd na wysokości <paramref name="screenY"/>.</summary>
    public int RowAtScreen(float screenY) => HasTwoRows ? TwoRows.RowAt((screenY - winY - lastOffY - topGap) / s, M) : 0;

    /// <summary>Położenie kursora (od środka paska), od którego rozsuwają się ikony rzędu.</summary>
    public void SetWaveAnchor(int row, float x)
    {
        if (row == 0) anchorTop = x; else anchorBottom = x;
    }

    /// <summary>Środki spoczynkowe w układzie, którego teraz używa pasek.</summary>
    public void RestCenters(Span<float> output)
    {
        if (HasTwoRows) TwoRows.Rest(kinds, rows, M, output);
        else BarLayout.Compute(kinds, Ones(), M, output);
    }

    /// <summary>Środki z ostatniej klatki liczone od środka paska – start przeciągania w dwóch rzędach.</summary>
    public float[] CentersFromMiddle()
    {
        float shift = (lastOrigin - winW / 2f) / s;
        return centers.Select(c => c + shift).ToArray();
    }

    private float[] Ones()
    {
        var a = new float[kinds.Length];
        Array.Fill(a, 1f);
        return a;
    }

    public BarItem? ItemAtIndex(int i) => i >= 0 && i < slots.Count ? slots[i].Item : null;

    public int Count => slots.Count;

    /// <summary>
    /// Ustawia klatkę: skale pozycji, wysunięcie 0..1 i indeks etykiety (-1 = brak). W trakcie przesuwania
    /// <paramref name="centersDip"/> podaje gotowe środki (DIP od lewej krawędzi paska), a <paramref name="hidden"/>
    /// to pozycja niewidoczna w pasku (jedzie w okienku ikony).
    /// </summary>
    public void Apply(ReadOnlySpan<float> scales, float slide01, int label, ReadOnlySpan<float> centersDip = default, int hidden = -1,
        float widthDip = 0)
    {
        scales.CopyTo(lastScales);
        lastSlide = slide01;
        lastLabel = label;
        hiddenIndex = hidden;
        if (!treeReady) return; // drzewo czeka na odtworzenie (utracone GPU)
        if (windowPosPending)
        {
            windowPosPending = false;
            const SET_WINDOW_POS_FLAGS f = SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOREDRAW;
            PInvoke.SetWindowPos(content, HWND.Null, winX, winY, winW, winH, f);
        }
        bool two = HasTwoRows;
        SetTall(two);
        int h = two ? barTallH : barH;
        float barWdip, leftDip = 0;
        if (two)
        {
            float right;
            if (centersDip.Length == kinds.Length)
            {
                centersDip.CopyTo(centers);
                right = (widthDip > 0 ? widthDip : TwoRows.Rest(kinds, rows, M, scratch)) / 2;
                leftDip = -right;
            }
            else
            {
                (leftDip, right) = TwoRows.Wave(kinds, rows, scales, anchorTop, anchorBottom, M, centers);
            }
            barWdip = right - leftDip;
        }
        else if (centersDip.Length == kinds.Length && kinds.Length > 0)
        {
            barWdip = widthDip > 0 ? widthDip : BarWidthDip(scales, scratch); // luka z zewnątrz poszerza pasek
            centersDip.CopyTo(centers);
        }
        else
        {
            barWdip = BarWidthDip(scales, centers);
        }
        int barW = (int)Math.Round(barWdip * s);
        int barLeft = two ? (int)Math.Round(winW / 2f + leftDip * s) : (winW - barW) / 2;
        float origin = two ? winW / 2f : barLeft;
        int hideDist = winH;
        int offY = (int)Math.Round(-(1 - Math.Clamp(slide01, 0, 1)) * hideDist);

        root->SetOffsetY(offY);

        // tło 9-slice
        bgL->SetOffsetX(barLeft); bgL->SetOffsetY(topGap);
        float k = Math.Max(0, barW - 2 * capPx);
        var mm = new D2D_MATRIX_3X2_F { Anonymous = new() { m11 = k, m22 = 1, dx = barLeft + capPx - capPx * k, dy = topGap } };
        bgM->SetTransform(&mm);
        bgR->SetOffsetX(barLeft + barW - (2 * capPx + 1)); bgR->SetOffsetY(topGap);
        noiseVisual->SetOffsetX(barLeft); noiseVisual->SetOffsetY(topGap);
        var nc = new D2D_RECT_F { left = capPx, top = 0, right = Math.Max(capPx, barW - capPx), bottom = h };
        noiseVisual->SetClip(&nc);

        // kafelki
        float maxBottom = 0;
        tileRects.Clear();
        lastOrigin = origin;
        lastOffY = offY;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            float cx = origin + centers[i] * s;
            float tileTop = topGap + (two ? TwoRows.TileTop(rows[i], slot.Kind == SlotKind.Separator ? 1 : scales[i], M) : M.PadY) * s;
            if (i == hiddenIndex)
            {
                if (!slot.Hidden) { slot.Visual->SetContent(null); slot.Hidden = true; }
                continue;
            }
            if (slot.Hidden)
            {
                slot.Hidden = false;
                slot.Visual->SetContent((Windows.Win32.System.Com.IUnknown*)(slot.UsingMax && slot.Max != null ? slot.Max : slot.Rest));
            }
            if (slot.Kind == SlotKind.Separator)
            {
                slot.Visual->SetOffsetX(MathF.Round(cx - sepW / 2f));
                slot.Visual->SetOffsetY(MathF.Round(tileTop));
                continue;
            }
            float sc = scales[i];
            bool atRest = Math.Abs(sc - 1f) < 0.002f;
            if (atRest == slot.UsingMax)
            {
                slot.UsingMax = !atRest;
                slot.Visual->SetContent((Windows.Win32.System.Com.IUnknown*)(atRest ? slot.Rest : slot.Max));
            }
            if (atRest)
            {
                var id = new D2D_MATRIX_3X2_F { Anonymous = new() { m11 = 1, m22 = 1, dx = MathF.Round(cx - restPx / 2f) - padPx, dy = MathF.Round(tileTop) - padPx } };
                slot.Visual->SetTransform(&id);
            }
            else
            {
                float size = M.BaseSize * sc * s, kk = size / maxPx;
                var m = new D2D_MATRIX_3X2_F { Anonymous = new() { m11 = kk, m22 = kk, dx = cx - size / 2 - padPx * kk, dy = tileTop - padPx * kk } };
                slot.Visual->SetTransform(&m);
                maxBottom = Math.Max(maxBottom, tileTop + size);
                tileRects.Add(Rectangle.FromLTRB((int)MathF.Floor(cx - size / 2), (int)MathF.Floor(tileTop) + offY,
                    (int)MathF.Ceiling(cx + size / 2), (int)MathF.Ceiling(tileTop + size + 2) + offY));
            }
        }

        if (hintVisual != null)
        {
            hintVisual->SetOffsetX(barLeft + (barW - hintW) / 2);
            hintVisual->SetOffsetY(topGap + (barH - hintH) / 2);
        }

        // etykieta
        SetLabel(label);
        Rectangle labelRect = Rectangle.Empty;
        if (labelIndex >= 0 && labelIndex < slots.Count)
        {
            float cx = origin + centers[labelIndex] * s;
            float size = M.BaseSize * scales[labelIndex] * s;
            // podpis górnego rzędu idzie pod cały pasek, żeby nie zasłaniał dolnych ikon
            float under = !two ? topGap + M.PadY * s + size
                : rows[labelIndex] == 0 ? topGap + h
                : topGap + TwoRows.TileTop(1, scales[labelIndex], M) * s + size;
            int lx = (int)Math.Round(cx - labelW / 2f), ly = (int)Math.Round(under + 6 * s);
            labelVisual->SetOffsetX(lx);
            labelVisual->SetOffsetY(ly);
            labelRect = new Rectangle(lx, ly + offY, labelW, labelH);
        }

        // regiony: tło (kształt paska) i treść (obszar kliku)
        var hit = Rectangle.FromLTRB(barLeft, 0, barLeft + barW, Math.Max(topGap + h, (int)Math.Ceiling(maxBottom + 2)) + offY);
        if (hit.Bottom < 0) hit = Rectangle.Empty;
        HitRegion.Build(Rectangle.FromLTRB(barLeft, 0, barLeft + barW, topGap + h + offY),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(tileRects), regionRects);
        UpdateContentRegion(labelRect);

        BarScreenBounds = new RectangleF(winX + barLeft, winY + topGap + offY, barW, h);
        var hitAll = labelRect.IsEmpty ? hit : Rectangle.Union(hit, labelRect);
        HitScreenBounds = new RectangleF(winX + hitAll.Left, winY + Math.Max(0, hitAll.Top), hitAll.Width, Math.Max(0, hitAll.Bottom - Math.Max(0, hitAll.Top)));
        float restW = (two ? TwoRows.Rest(kinds, rows, M, scratch) : BarWidthDip(Ones(), scratch)) * s;
        RestZone = (winX + (winW - restW) / 2, winX + (winW + restW) / 2);

        g.DComp->Commit();
    }

    private void SetLabel(int index)
    {
        if (index == labelIndex) return;
        labelIndex = index;
        Release(ref labelSurface);
        if (index >= 0 && index < slots.Count && slots[index].Kind == SlotKind.Item)
        {
            labelSurface = TileRenderer.Label(g, slots[index].Label, s, out labelW, out labelH);
            labelVisual->SetContent((Windows.Win32.System.Com.IUnknown*)labelSurface);
        }
        else
        {
            labelIndex = -1;
            labelVisual->SetContent(null);
        }
    }

    /// <summary>System przejmuje region tylko przy powodzeniu; przy błędzie trzeba go zwolnić samemu.</summary>
    private static void SetRegion(HWND hwnd, HRGN rgn, bool redraw)
    {
        if (PInvoke.SetWindowRgn(hwnd, rgn, redraw) == 0) PInvoke.DeleteObject((HGDIOBJ)rgn.Value);
    }

    private void UpdateContentRegion(Rectangle label)
    {
        if (label == lastLabelRgn && regionRects.SequenceEqual(lastRegionRects)) return;
        lastRegionRects.Clear();
        lastRegionRects.AddRange(regionRects);
        lastLabelRgn = label;
        var rgn = PInvoke.CreateRectRgn(0, 0, 0, 0);
        foreach (var r in regionRects) AddRect(rgn, r);
        if (!label.IsEmpty) AddRect(rgn, label);
        SetRegion(content, rgn, true);
    }

    private static void AddRect(HRGN rgn, Rectangle r)
    {
        var part = PInvoke.CreateRectRgn(r.Left, r.Top, r.Right, r.Bottom);
        PInvoke.CombineRgn(rgn, rgn, part, RGN_COMBINE_MODE.RGN_OR);
        PInvoke.DeleteObject((HGDIOBJ)part.Value);
    }

    public void Show()
    {
        PInvoke.ShowWindow(content, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        const SET_WINDOW_POS_FLAGS f = SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE;
        PInvoke.SetWindowPos(content, HWND.HWND_TOPMOST, 0, 0, 0, 0, f);
    }

    public void Hide()
    {
        PInvoke.ShowWindow(content, SHOW_WINDOW_CMD.SW_HIDE);
    }

    public bool IsVisible => PInvoke.IsWindowVisible(content);

    /// <summary>Nowy monitor albo DPI: przelicz geometrię i przerysuj powierzchnie.</summary>
    public void MoveTo(MonitorInfo m)
    {
        monitor = m;
        ComputeGeometry();
        RecreateSurfaces(g);
    }

    /// <summary>Po utracie urządzenia GPU albo zmianie DPI – wszystko od nowa na podanym urządzeniu.</summary>
    public void RecreateSurfaces(GfxDevice gfx)
    {
        ReleaseTree();
        g = gfx;
        BuildTree();
        Apply(lastScales, lastSlide, lastLabel); // ten sam stan co przed odtworzeniem
    }

    /// <summary>Indeks pozycji pod punktem okna treści (px), albo -1.</summary>
    public int ItemAtClient(int x, int y)
    {
        if (HasTwoRows)
            return TwoRows.IndexAt(kinds, rows, centers, lastScales, M, RowAtScreen(winY + y), (x - winW / 2f) / s);
        float barWdip = BarWidthDip(lastScales, centers);
        int barW = (int)Math.Round(barWdip * s);
        int barLeft = (winW - barW) / 2;
        return BarLayout.IndexAt(kinds, centers, lastScales, M, (x - barLeft) / s, includeSeparators: true);
    }

    /// <summary>Punkt ekranu → indeks pozycji (do haka myszy), albo -1.</summary>
    public int ItemAtScreen(float x, float y) =>
        HitScreenBounds.Contains(x, y) ? ItemAtClient((int)(x - winX), (int)(y - winY)) : -1;

    /// <summary>Środek pozycji w px ekranu wzdłuż X przy obecnych skalach (dla fali powiększenia).</summary>
    public float ScreenToBarDip(float screenX)
    {
        if (HasTwoRows) return (screenX - winX - winW / 2f) / s;
        float barWdip = BarWidthDip(lastScales, scratch); // nie nadpisuje środków (w trakcie przesuwania są podane z zewnątrz)
        float barLeft = (winW - barWdip * s) / 2f;
        return (screenX - winX - barLeft) / s;
    }

    public ReadOnlySpan<SlotKind> Kinds => kinds;

    public ReadOnlySpan<float> CentersDip => centers;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM w, LPARAM l)
    {
        // tu dzieje się prawie wszystko (pętla klatek, uruchamianie, zapis) – wyjątek nie może wyjść do Windows,
        // bo proces kończy się wtedy bez śladu w logu
        try
        {
            return WndProcCore(hwnd, msg, w, l);
        }
        catch (Exception ex)
        {
            Log.Error($"okno paska, wiadomość 0x{msg:X4}", ex);
            if (GfxDevice.IsLost(ex) && current is { } self && hwnd == self.content)
                PInvoke.SetTimer(hwnd, RecheckTimerId, 200, null); // odtworzenie urządzenia za chwilę
            return default;
        }
    }

    private static LRESULT WndProcCore(HWND hwnd, uint msg, WPARAM w, LPARAM l)
    {
        const int MaNoActivate = 3;
        const nuint PbtResumeSuspend = 0x7, PbtResumeAutomatic = 0x12;
        var self = current;
        switch (msg)
        {
            case PInvoke.WM_MOUSEACTIVATE:
                return (LRESULT)MaNoActivate;
            case PInvoke.WM_DPICHANGED when self != null && hwnd == self.content:
                PInvoke.SetTimer(hwnd, DisplayTimerId, 300, null);
                return default; // pozycję i rozmiar ustawiamy sami
            case PInvoke.WM_DISPLAYCHANGE when self != null && hwnd == self.content:
                PInvoke.SetTimer(hwnd, DisplayTimerId, 300, null);
                self.GraphicsCheckRequested?.Invoke();
                PInvoke.SetTimer(hwnd, RecheckTimerId, 2000, null);
                break;
            case PInvoke.WM_POWERBROADCAST when self != null && hwnd == self.content && (w.Value == PbtResumeSuspend || w.Value == PbtResumeAutomatic):
                self.GraphicsCheckRequested?.Invoke();
                PInvoke.SetTimer(hwnd, RecheckTimerId, 2000, null);
                break;
            case PInvoke.WM_TIMER when self != null && hwnd == self.content && w.Value == RecheckTimerId:
                PInvoke.KillTimer(hwnd, RecheckTimerId);
                self.GraphicsCheckRequested?.Invoke();
                return default;
            case PInvoke.WM_TIMER when self != null && hwnd == self.content && w.Value == DisplayTimerId:
                PInvoke.KillTimer(hwnd, DisplayTimerId);
                self.DisplayChanged?.Invoke();
                return default;
            case PInvoke.WM_TIMER when self != null && hwnd == self.content && w.Value == HookCheckTimerId:
                self.HookCheck?.Invoke();
                return default;
            case PInvoke.WM_TIMER when self != null && hwnd == self.content && w.Value == IconPollTimerId:
                self.IconPoll?.Invoke();
                return default;
            case PInvoke.WM_TIMER when self != null && hwnd == self.content && w.Value == DriveRetryTimerId:
                PInvoke.KillTimer(hwnd, DriveRetryTimerId);
                self.DriveRetry?.Invoke();
                return default;
            case PInvoke.WM_DEVICECHANGE when self != null && hwnd == self.content && l.Value != 0 &&
                                              IconRetry.IsVolumeArrival((uint)w.Value, ((uint*)l.Value)[1]):
                // okno najwyższego poziomu dostaje rozgłoszenie o nowym dysku; DEV_BROADCAST_HDR: rozmiar, typ urządzenia
                PInvoke.SetTimer(hwnd, DriveRetryTimerId, IconRetry.DriveArrivalDelayMs, null);
                break;
            case PInvoke.WM_TIMER when self != null && hwnd == self.content && w.Value == WakeTimerId:
                PInvoke.KillTimer(hwnd, WakeTimerId);
                self.Woken?.Invoke();
                return default;
            case WmWake when self != null && hwnd == self.content:
                self.Woken?.Invoke();
                return default;
            case PInvoke.WM_LBUTTONDOWN when self != null && hwnd == self.content:
                self.click.Down(self.ItemAtClient(GetX(l), GetY(l)), GetX(l), GetY(l));
                PInvoke.SetCapture(hwnd); // puszczenie poza paskiem też musi tu trafić, żeby skasować gest
                return default;
            case PInvoke.WM_MOUSEMOVE when self != null && hwnd == self.content:
                if (self.click.Move(GetX(l), GetY(l)))
                    self.DragStarted?.Invoke(self.click.PressedIndex, self.ToScreen(l));
                break;
            case PInvoke.WM_LBUTTONUP when self != null && hwnd == self.content:
            {
                int x = GetX(l), y = GetY(l);
                bool dragged = self.click.Dragging;
                int? clicked = self.click.Up(self.ItemAtClient(x, y), x, y); // zeruje przeciąganie przed zwolnieniem myszy
                if (PInvoke.GetCapture() == hwnd) PInvoke.ReleaseCapture();
                if (dragged) self.DragEnded?.Invoke(self.ToScreen(l));
                else if (clicked is int i) self.ItemClicked?.Invoke(i);
                return default;
            }
            case PInvoke.WM_CAPTURECHANGED when self != null && hwnd == self.content:
                // Alt+Tab, okno systemowe, klawisz Windows – mysz zabrana w trakcie przeciągania
                if (self.click.Dragging)
                {
                    self.click.Cancel();
                    self.DragCancelled?.Invoke();
                }
                return default;
            case PInvoke.WM_RBUTTONUP when self != null && hwnd == self.content:
            {
                var pt = new Point(self.winX + GetX(l), self.winY + GetY(l));
                int i = self.ItemAtClient(GetX(l), GetY(l));
                if (i >= 0) self.ItemRightClicked?.Invoke(i, pt); else self.EmptyRightClicked?.Invoke(pt);
                return default;
            }
        }
        return PInvoke.DefWindowProc(hwnd, msg, w, l);
    }

    private Point ToScreen(LPARAM l) => new(winX + GetX(l), winY + GetY(l));

    private static int GetX(LPARAM l) => (short)(l.Value & 0xFFFF);

    private static int GetY(LPARAM l) => (short)((l.Value >> 16) & 0xFFFF);

    public void Dispose()
    {
        ReleaseTree();
        if (!content.IsNull) { PInvoke.DestroyWindow(content); content = HWND.Null; }
        if (current == this) current = null;
    }
}
