using System.Drawing;
using AppBar.App.Diagnostics;
using AppBar.App.Graphics;
using AppBar.App.Input;
using AppBar.App.Shell;
using AppBar.Core.Config;
using AppBar.Core.Display;
using AppBar.Core.Edge;
using AppBar.Core.Input;
using AppBar.Core.Items;
using AppBar.Core.Layout;

namespace AppBar.App.Bar;

/// <summary>
/// Składa ruch paska: mysz (hak) → <see cref="EdgeTrigger"/> → wysuwanie (<see cref="SlideAnimator"/>) i fala
/// powiększenia (<see cref="Magnifier"/> + <see cref="Smoother"/>) → <see cref="BarWindow.Apply"/>.
/// Pętla klatek działa tylko w trakcie animacji; jedyny timer to termin z <see cref="EdgeTrigger.NextDeadlineMs"/>.
/// </summary>
internal sealed class BarController : IDisposable
{
    private const float SlideSeconds = 0.28f;
    private const float LabelMinScale = 1.04f;

    private static readonly LayoutMetrics M = new();

    private readonly BarWindow bar;
    private readonly MouseHook mouse;
    private readonly FullscreenDetector fullscreen;
    private readonly DropTarget drop;
    private readonly SlideAnimator slide = new(SlideSeconds);
    private readonly DragIconWindow dragIcon = new();

    // ---------- przesuwanie ikon ----------
    // External/ExternalClosing: przeciąganie z Eksploratora lub menu Start – luka na nową pozycję
    private enum DragPhase { None, Dragging, Landing, Returning, External, ExternalClosing }

    private const float LandSeconds = 0.2f;
    private DragPhase dragPhase;
    private int dragIndex = -1;
    private RowSlot? dragGap;
    private float[] shownCenters = [], dragTargets = [];
    private PointF dragIconPos, dragFrom;
    private float dragAnimT;
    private (float X, float Y) dragShrink = (1, 1);
    private Point externalCursor;
    private float shownWidth, targetWidth;

    private AppSettings settings;
    private readonly long startedMs = Environment.TickCount64;

    // stan kafelków akcji (wyciszenie) pokazany na pasku; sprawdzany przy wysuwaniu, w tle
    private readonly Dictionary<string, BarActionState> actionStates = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool actionStatesChanged;
    private Dictionary<string, BarActionState>? freshActionStates; // z wątku tła, przejmuje Pump
    private int actionCheckRunning;
    private EdgeTrigger trigger;
    private bool pinned, menuOpen, wavePreview, hotkeyActive;
    private readonly HoldSet held = new();
    private readonly ReleaseWatch dragRelease = new(0.25f); // przycisk puszczony, a komunikat nie dotarł

    private float[] scales = [], targets = [], restCenters = [];
    private Rectangle[] desktop = [];
    private int mouseX = int.MinValue, mouseY = int.MinValue;
    private bool lastFedInZone, animating, wakePosted;

    public event Action<BarItem>? ItemClicked;
    public event Action<BarItem, Point>? ItemRightClicked;
    public event Action<Point>? EmptyRightClicked;

    /// <summary>Lista pozycji się zmieniła (dodanie, usunięcie) – do zapisania.</summary>
    public event Action<AppSettings>? SettingsChanged;

    public GfxDevice Gfx { get; private set; }

    /// <summary>Ikony zmieniają miejsca (przesuwanie, nowa lista, inny monitor) – lista folderu wskazywałaby złą ikonę.</summary>
    public event Action? ItemsMoving;

    /// <summary>Urządzenie GPU zaraz zostanie zwolnione – okna, które na nim rysują, muszą się zamknąć.</summary>
    public event Action? GraphicsReplacing;

    public BarController(BarWindow window, AppSettings settings, GfxDevice gfx)
    {
        bar = window;
        Gfx = gfx;
        this.settings = settings;
        trigger = NewTrigger(settings);
        bar.SecondRow = settings.SecondRow;

        bar.Woken += Pump;
        bar.DisplayChanged += OnDisplayChanged;
        bar.GraphicsCheckRequested += () =>
        {
            CheckGraphics();
            mouse?.Reinstall(); // po wybudzeniu hak bywa zdjęty
        };
        // klik w separator nic nie robi (nie chowa paska); prawy klik w trakcie przesuwania – bez menu
        bar.ItemClicked += i => { if (bar.ItemAtIndex(i) is { Kind: not ItemKind.Separator } item) ItemClicked?.Invoke(item); };
        bar.ItemRightClicked += (i, pt) => { if (dragPhase == DragPhase.None && bar.ItemAtIndex(i) is { } item) ItemRightClicked?.Invoke(item, pt); };
        bar.EmptyRightClicked += pt => { if (dragPhase == DragPhase.None) EmptyRightClicked?.Invoke(pt); };
        bar.DragStarted += OnDragStarted;
        bar.DragEnded += pt => { dragIconPos = pt; FinishDrag(dropOnBar: IsOverBar(pt)); }; // lądowanie od punktu puszczenia
        bar.DragCancelled += () => FinishDrag(dropOnBar: false);

        // stan z pamięci (przebudowa paska nie pyta Core Audio w wątku UI); brak – pytamy raz i zapamiętujemy
        bar.ActionState = a => actionStates.TryGetValue(a.Id, out var known) ? known : actionStates[a.Id] = ActionRunner.StateOf(a);
        ApplyGlass();
        LoadItems();
        desktop = Monitors.Enumerate().Select(m => m.Bounds).ToArray();

        mouse = new MouseHook();
        mouse.Moved += OnMouseMoved;
        mouse.ButtonDown += OnButtonDown;
        // Windows po cichu zdejmuje hak po przytkaniu wątku UI: strażnik zakłada go wtedy ponownie
        bar.HookCheck += () => mouse.CheckAlive();
        bar.StartHookCheck(3000);

        // dysk podłączony po starcie (np. Google Drive po zalogowaniu): kafelki ze znakiem zapytania dostają ikony
        bar.DriveRetry += () =>
        {
            if (!RetryMissingIcons()) bar.ScheduleDriveRetry(500); // przesuwanie, menu, animacja – za chwilę
        };
        bar.IconPoll += OnIconPoll;
        if (MissingIcons().Count > 0) bar.StartIconPoll(IconRetry.PollIntervalMs);

        drop = new DropTarget(bar.ContentHwnd, () => bar.IconPixelSize * 2);
        drop.DraggingChanged += dragging =>
        {
            trigger.SetDragging(dragging);
            Hold(HoldReason.OleDrag, dragging); // nad paskiem w trakcie przeciągania nie chowamy
            if (!dragging && dragPhase == DragPhase.External) dragPhase = DragPhase.ExternalClosing;
            Wake();
        };
        drop.DragMoved += OnExternalDragMoved;
        drop.Dropped += Insert;

        fullscreen = new FullscreenDetector();
        fullscreen.ForegroundChanged += UpdateFullscreen;
        UpdateFullscreen();
    }

    /// <summary>Pasek zawsze wysunięty (<c>--pinned</c>).</summary>
    public void SetPinned(bool value)
    {
        pinned = value;
        trigger.SetPinned(pinned || held.Any);
        Wake();
    }

    /// <summary>Pasek trzymany otwarty (menu podręczne, przeciąganie), niezależnie od myszy – z każdego powodu osobno.</summary>
    private void Hold(HoldReason reason, bool value)
    {
        held.Set(reason, value);
        trigger.SetPinned(pinned || held.Any);
        // po zwolnieniu wyzwalacz czeka na ruch myszy – a przełączenie okna klawiaturą (Alt+Tab) żadnego nie daje
        if (!value && !pinned && !held.Any && Windows.Win32.PInvoke.GetCursorPos(out var c)) OnMouseMoved(c.X, c.Y);
        Wake();
    }

    /// <summary>
    /// Menu podręczne otwarte: pasek stoi wysunięty i zamrożony. TrackPopupMenu ma własną pętlę wiadomości –
    /// gdyby w niej ruszyła nasza pętla klatek, zabierałaby menu wiadomości (menu nie podświetla się, reaguje z opóźnieniem).
    /// </summary>
    public void SetMenuOpen(bool value)
    {
        menuOpen = value;
        Hold(HoldReason.Menu, value);
    }

    /// <summary>Pasek otwiera skrót (jest zarejestrowany w Windows); inaczej krawędź ekranu, choćby ustawienia mówiły co innego.</summary>
    public bool HotkeyActive
    {
        get => hotkeyActive;
        set
        {
            if (hotkeyActive == value) return;
            hotkeyActive = value;
            ReplaceTrigger();
            Wake();
        }
    }

    /// <summary>Naciśnięty skrót: otwórz albo schowaj pasek. Przy otwartych ustawieniach i menu pasek i tak stoi – nic się nie zmienia.</summary>
    public void Toggle()
    {
        if (!hotkeyActive || pinned || held.Any) return;
        trigger.Toggle();
        if (trigger.WantsVisible) QueueActionStateCheck();
        Log.Info($"skrót: pasek {(trigger.WantsVisible ? "otwarty" : "schowany")}");
        Wake();
    }

    private void ReplaceTrigger()
    {
        trigger = NewTrigger(settings, hotkeyActive);
        trigger.SetPinned(pinned || held.Any); // nowy wyzwalacz nie zna stanu starego
        UpdateZone();
        UpdateFullscreen();
    }

    /// <summary>Lista folderu pod paskiem jest otwarta: pasek stoi razem z nią.</summary>
    public void HoldForFolderList(bool value) => Hold(HoldReason.FolderList, value);

    /// <summary>Środek ikony i dolna krawędź paska na ekranie, do ustawienia listy folderu.</summary>
    public (Point Anchor, float Scale, Rectangle Monitor) AnchorOf(BarItem item)
    {
        int i = IndexOf(item);
        var bounds = bar.BarScreenBounds;
        float x = i >= 0 && i < bar.Count ? bar.SlotScreenCenter(bar.CentersDip[i]).X : bounds.Left + bounds.Width / 2;
        return (new Point((int)x, (int)bounds.Bottom), bar.Scale, bar.Monitor.Bounds);
    }

    public bool IsOverBarNow(Point screen) => bar.HitScreenBounds.Contains(screen);

    /// <summary>Wciśnięty przycisk myszy gdziekolwiek na ekranie.</summary>
    public event Action? ButtonDown;

    /// <summary>Schowaj od razu (po uruchomieniu programu).</summary>
    public void HideNow()
    {
        trigger.HideNow();
        Wake();
    }

    /// <summary>Po dłuższej pracy na wątku UI (np. uruchamianiu) – hak myszy mógł zostać zdjęty przez system.</summary>
    public void AfterBlockingWork() => mouse?.Reinstall();

    /// <summary>Ikony od nowa (np. po „Nie znaleziono” – kafelek dostaje znak zapytania).</summary>
    public void RefreshIcons()
    {
        LoadItems();
        Wake();
    }

    /// <summary>Pozycje na pasku teraz.</summary>
    public IReadOnlyList<BarItem> Items => settings.Items;

    /// <summary>Ustawienia, które teraz pokazuje pasek.</summary>
    public AppSettings Settings => settings;

    /// <summary>Miejsce pozycji na pasku albo -1.</summary>
    public int IndexOf(BarItem item)
    {
        for (int i = 0; i < settings.Items.Count; i++)
            if (settings.Items[i].Id == item.Id) return i;
        return -1;
    }

    /// <summary>Nowy separator na miejscu <paramref name="at"/> (za końcem = na końcu).</summary>
    public void AddSeparator(int at)
    {
        Log.Info($"dodano separator na miejscu {at}");
        Apply(settings with { Items = ItemEdits.InsertSeparator(settings.Items, at) });
    }

    /// <summary>
    /// Stan kafelków akcji mógł się zmienić poza paskiem: sprawdza go w tle (Core Audio, kilka ms – nie w haku myszy)
    /// i przebudowuje kafelki tylko przy różnicy.
    /// </summary>
    private void QueueActionStateCheck()
    {
        var stateful = settings.Items
            .Where(i => i.Kind == ItemKind.Action)
            .Select(i => BarActions.Find(i.ParsingName))
            .OfType<BarAction>()
            .Where(a => a.HasState)
            .DistinctBy(a => a.Id)
            .Select(a => (Action: a, Shown: actionStates.TryGetValue(a.Id, out var v) ? v : BarActionState.Normal))
            .ToList();
        if (stateful.Count == 0 || Interlocked.Exchange(ref actionCheckRunning, 1) == 1) return;
        _ = Task.Run(() =>
        {
            try
            {
                var fresh = stateful.Select(x => (x.Action.Id, State: ActionRunner.StateOf(x.Action), x.Shown)).ToList();
                if (fresh.Any(x => x.State != x.Shown))
                {
                    freshActionStates = fresh.ToDictionary(x => x.Id, x => x.State, StringComparer.OrdinalIgnoreCase);
                    actionStatesChanged = true;
                    bar.PostWake();
                }
            }
            finally
            {
                Volatile.Write(ref actionCheckRunning, 0);
            }
        });
    }

    /// <summary>Po kliknięciu kafelka akcji: nowy stan od razu na pasku (pasek zostaje wysunięty).</summary>
    public void AfterAction()
    {
        actionStates.Clear(); // stan zmienił się przed chwilą – przeczytać na nowo
        ShowItems(bar.Icons);
        mouse?.Reinstall();
    }

    /// <summary>Nowy kafelek z menu „Dodaj kafelek” na miejscu <paramref name="at"/> (za końcem = na końcu).</summary>
    public void AddItem(BarItem item, int at)
    {
        Log.Info($"dodano kafelek {item.ParsingName} na miejscu {at}");
        Apply(settings with { Items = ItemEdits.InsertItem(settings.Items, at, item) });
    }

    public void Remove(BarItem item)
    {
        var items = settings.Items.Where(i => i.Id != item.Id).ToList();
        if (items.Count == settings.Items.Count) return;
        Apply(settings with { Items = items });
    }

    private void Insert(IReadOnlyList<BarItem> dropped, Point screen)
    {
        // to samo miejsce, które pokazywała luka
        var slot = ExternalGap(screen);
        int at = Math.Clamp(ListIndex(-1, slot), 0, settings.Items.Count);
        var items = ItemRows.Insert(settings.Items, at, dropped, bar.HasTwoRows ? slot.Row == 1 : null);
        Log.Info($"dodano {dropped.Count} poz. na miejscu {at}: {string.Join(", ", dropped.Select(d => d.DisplayName))}");
        Apply(settings with { Items = items });
    }

    private void Apply(AppSettings newSettings)
    {
        Reload(newSettings);
        SettingsChanged?.Invoke(settings);
    }

    /// <summary>
    /// Nowe ustawienia (dodanie pozycji, okno ustawień). Ikony czytane z dysku tylko, gdy zmieniła się lista
    /// albo powiększenie – suwak w oknie ustawień wysyła zmiany co ~100 ms.
    /// </summary>
    public void Reload(AppSettings newSettings)
    {
        var old = settings;
        bool delaysChanged = newSettings.RevealDelayMs != old.RevealDelayMs || newSettings.HideDelayMs != old.HideDelayMs;
        bool scaleChanged = Math.Abs(newSettings.MaxScale - old.MaxScale) > 1e-9;
        bool itemsChanged = !SettingsMerge.SameItems(newSettings.Items, old.Items);
        settings = newSettings;
        if (delaysChanged) ReplaceTrigger();
        bool rowsChanged = newSettings.SecondRow != old.SecondRow;
        if (rowsChanged) { CancelDrag(); bar.SecondRow = newSettings.SecondRow; }
        if (scaleChanged) bar.SetMaxScale(settings.MaxScale);
        if (itemsChanged) LoadItems();
        else if (scaleChanged) ReloadIconsForScale();
        else if (rowsChanged) ShowItems(bar.Icons);
        else if (newSettings.Language != old.Language && bar.Count == 0) ShowItems(bar.Icons); // napis na pustym pasku
        if (newSettings.HideInFullscreen != old.HideInFullscreen) UpdateFullscreen();
        ApplyGlass();
        if (newSettings.Monitor != old.Monitor) OnDisplayChanged();
        Wake();
    }

    /// <summary>Okno ustawień aktywne: pasek stoi wysunięty (z innymi powodami trzymania liczony osobno).</summary>
    public void HoldForSettings(bool value) => Hold(HoldReason.Settings, value);

    /// <summary>Pierwsze uruchomienie: pasek stoi wysunięty przez kilka sekund, żeby było widać, gdzie jest.</summary>
    public void HoldForWelcome(bool value) => Hold(HoldReason.Welcome, value);

    /// <summary>Podgląd fali na środku paska, gdy kursor nie jest nad paskiem (ruszany suwak w oknie ustawień).</summary>
    public void SetWavePreview(bool value)
    {
        wavePreview = value;
        Wake();
    }

    /// <summary>Zmiana akcentu w Windows – ważna tylko, gdy szkło barwi „akcent Windows”.</summary>
    public void WindowsAccentChanged()
    {
        if (settings.AccentArgb is null && settings.AccentStrength > 0) { ApplyGlass(); Wake(); }
    }

    private void ApplyGlass()
    {
        var color = GlassColor.Mix(settings.AccentArgb, settings.AccentStrength, WindowsAccent());
        bar.SetGlass(color, (float)settings.GlassOpacity);
    }

    /// <summary>Akcent Windows z rejestru (DWM\AccentColor, 0xAABBGGRR); brak – domyślny niebieski Windows.</summary>
    private static uint WindowsAccent()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int v) return GlassColor.FromDwmAbgr(unchecked((uint)v));
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
        }
        return 0xFF0078D4;
    }

    private static EdgeTrigger NewTrigger(AppSettings s, bool hotkeyOnly = false) =>
        new(new EdgeTriggerOptions(s.RevealDelayMs, s.HideDelayMs) { HotkeyOnly = hotkeyOnly });

    private void LoadItems()
    {
        ItemsMoving?.Invoke();
        CancelDrag(); // przebudowa listy w trakcie przesuwania – indeksy by się rozjechały
        var icons = settings.Items
            .Select(i => i.Kind is ItemKind.Separator or ItemKind.Action ? null : IconLoader.Load(i.ParsingName, i.CustomIconPath, bar.IconPixelSize * 2))
            .ToList();
        ShowItems(icons);
        mouse?.Reinstall(); // ikony z dysku mogły trzymać wątek UI dłużej niż limit haka
    }

    /// <summary>
    /// Nowe powiększenie przy tej samej liście: ikony wczytane już w wystarczającym rozmiarze zostają, z dysku tylko
    /// za małe (suwak w oknie ustawień wysyła zmiany co ~100 ms).
    /// </summary>
    private void ReloadIconsForScale()
    {
        CancelDrag();
        int need = bar.IconPixelSize * 2;
        var current = bar.Icons;
        bool readDisk = false;
        var icons = settings.Items.Select((item, i) =>
        {
            if (item.Kind is ItemKind.Separator or ItemKind.Action) return null; // akcja: znak rysowany na kafelku
            if (i < current.Count && current[i] is { } ic && ic.Width >= need) return ic;
            readDisk = true;
            return IconLoader.Load(item.ParsingName, item.CustomIconPath, need);
        }).ToList();
        ShowItems(icons);
        if (readDisk) mouse?.Reinstall();
    }

    /// <summary>Indeksy kafelków, które powinny mieć ikonę z dysku, a pokazują znak zapytania.</summary>
    private IReadOnlyList<int> MissingIcons()
    {
        var icons = bar.Icons;
        return IconRetry.Missing(settings.Items.Select(i => i.Kind).ToList(), icons.Select(ic => ic != null).ToList());
    }

    /// <summary>Takt po starcie: próba co kilka sekund przez pierwsze 2 minuty, dopóki czegoś brakuje.</summary>
    private void OnIconPoll()
    {
        RetryMissingIcons(); // zajęty (przesuwanie, menu) – następny takt
        if (!IconRetry.KeepPolling(Environment.TickCount64 - startedMs, MissingIcons().Count > 0)) bar.StopIconPoll();
    }

    /// <summary>
    /// Ponownie czyta z dysku tylko brakujące ikony; wczytane zostają. Pasek przebudowany tylko, gdy coś się znalazło.
    /// Zwraca false, gdy pasek był zajęty (przesuwanie ikon, menu, animacja) – wtedy nic nie zrobiono, spróbować później.
    /// </summary>
    private bool RetryMissingIcons()
    {
        if (dragPhase != DragPhase.None || menuOpen || animating) return false;
        var todo = MissingIcons();
        if (todo.Count == 0) return true;
        int px = bar.IconPixelSize * 2;
        var icons = bar.Icons.ToList();
        int recovered = 0;
        foreach (int i in todo)
        {
            var item = settings.Items[i];
            if (IconLoader.Load(item.ParsingName, item.CustomIconPath, px) is not { } icon) continue;
            icons[i] = icon;
            recovered++;
        }
        if (recovered == 0) return true;
        ShowItems(icons);
        mouse?.Reinstall(); // ikony z dysku mogły trzymać wątek UI dłużej niż limit haka
        Log.Info($"ikony: wczytano ponownie {recovered} z {todo.Count} brakujących");
        Wake();
        return true;
    }

    /// <summary>Pozycje z <c>settings.Items</c> z gotowymi ikonami (po przestawieniu – bez czytania z dysku).</summary>
    private void ShowItems(IReadOnlyList<IconBitmap?> icons)
    {
        bar.SetItems(settings.Items, icons);

        int n = bar.Count;
        var ones = Enumerable.Repeat(1f, n).ToArray();
        if (scales.Length != n) scales = ones.ToArray(); // ta sama liczba pozycji (np. zmiana powiększenia): fala nie zaczyna od zera
        targets = new float[n];
        restCenters = new float[n];
        bar.RestCenters(restCenters);
        UpdateZone();
    }

    private void UpdateZone() =>
        trigger.SetZone(bar.RestZone.Left, bar.RestZone.Right, bar.Monitor.Bounds.Top);

    // ---------- wejście ----------

    private static readonly float EdgeZoneHeight = new EdgeTriggerOptions().ZoneHeightPx;

    private void OnMouseMoved(int rawX, int rawY)
    {
        // hak podaje pozycję sprzed przycięcia do pulpitu (przy dociskaniu do krawędzi y < 0)
        if (menuOpen) return;
        var p = DesktopClamp.Clamp(new Point(rawX, rawY), desktop);
        int x = p.X, y = p.Y;
        mouseX = x;
        mouseY = y;
        var b = bar.Monitor.Bounds;
        bool inZoneY = y >= b.Top && y < b.Top + EdgeZoneHeight;

        // schowany pasek: obchodzą nas tylko ruchy przy krawędzi (i pierwszy ruch po jej opuszczeniu)
        if (trigger.State == BarVisibility.Hidden && !inZoneY && !lastFedInZone) return;

        if (FrameClock.DebugFps && inZoneY && !lastFedInZone)
            Log.Info($"krawędź: mysz x={x}, strefa {bar.RestZone.Left:F0}..{bar.RestZone.Right:F0}, stan {trigger.State}");

        if (!hotkeyActive && trigger.State == BarVisibility.Hidden && inZoneY && !lastFedInZone &&
            x >= bar.RestZone.Left && x <= bar.RestZone.Right)
        {
            UpdateFullscreen(); // np. F11 w przeglądarce nie zmienia okna pierwszego planu
            QueueActionStateCheck(); // ktoś mógł wyciszyć mikrofon gdzie indziej
        }

        lastFedInZone = inZoneY;
        var before = trigger.State;
        trigger.OnMouseMove(x, y, Environment.TickCount64);
        if (FrameClock.DebugFps && trigger.State != before) Log.Info($"stan {before} → {trigger.State} (mysz {x},{y})");
        Wake();
    }

    private void OnButtonDown()
    {
        if (menuOpen) return;
        ButtonDown?.Invoke();
        if (trigger.State == BarVisibility.Hidden) return;
        trigger.OnMouseDown(Environment.TickCount64);
        Wake();
    }

    private void UpdateFullscreen()
    {
        if (!settings.HideInFullscreen || hotkeyActive) { trigger.SetFullscreen(false); return; }
        bool fs = FullscreenDetector.IsFullscreen(bar.Monitor);
        if (FrameClock.DebugFps) Log.Info($"pełny ekran: {fs}");
        trigger.SetFullscreen(fs);
        Wake();
    }

    /// <summary>Obudź pętlę przez kolejkę wiadomości (z haka nie wolno uruchamiać pętli – hak musi wrócić od razu).</summary>
    private void Wake()
    {
        if (animating || wakePosted || menuOpen) return;
        wakePosted = true;
        bar.PostWake();
    }

    // ---------- pętla ----------

    private void Pump()
    {
        wakePosted = false;
        if (actionStatesChanged && !animating && !menuOpen)
        {
            actionStatesChanged = false;
            if (Interlocked.Exchange(ref freshActionStates, null) is { } fresh)
                foreach (var (id, state) in fresh) actionStates[id] = state;
            ShowItems(bar.Icons); // te same ikony, nowe kolory i znaki kafelków akcji
        }
        if (animating || menuOpen) return; // także budzik z timera nie rusza pętli pod menu
        animating = true;
        try
        {
            if (Frame(0)) FrameClock.RunWhile(Frame);
        }
        finally
        {
            animating = false;
        }
        ScheduleDeadline();
    }

    private void ScheduleDeadline()
    {
        if (trigger.NextDeadlineMs is long d)
            bar.SetWakeTimer((uint)Math.Clamp(d - Environment.TickCount64, 1, int.MaxValue));
        else
            bar.KillWakeTimer();
    }

    /// <summary>Jedna klatka. Zwraca true, gdy potrzebna jest następna.</summary>
    private bool Frame(float dt)
    {
        long now = Environment.TickCount64;
        var before = trigger.State;
        trigger.Tick(now);
        if (FrameClock.DebugFps && trigger.State != before) Log.Info($"stan {before} → {trigger.State} (czas)");

        if (trigger.WantsVisible && !slide.Visible)
        {
            if (!bar.IsVisible) CheckGraphics();
            slide.SetVisible(true);
        }
        else if (!trigger.WantsVisible && slide.Visible)
        {
            slide.SetVisible(false);
        }
        slide.Step(dt);

        // fala: liczona na układzie spoczynkowym, żeby pozycje pod kursorem nie uciekały
        float? mx = null;
        if (dragPhase == DragPhase.None && slide.Visible && trigger.State == BarVisibility.Shown && bar.HitScreenBounds.Contains(mouseX, mouseY))
            mx = bar.HasTwoRows ? bar.ScreenToBarDip(mouseX) : (mouseX - bar.RestZone.Left) / bar.Scale;
        bool preview = wavePreview && mx is null && dragPhase == DragPhase.None && restCenters.Length > 0;
        if (preview) mx = (restCenters[0] + restCenters[^1]) / 2; // fala na środku, bez podpisu
        bool two = bar.HasTwoRows;
        int row = !two || preview ? 0 : bar.RowAtScreen(mouseY);
        float maxScale = (float)(two ? Math.Min(settings.MaxScale, TwoRows.MaxScale) : settings.MaxScale);
        if (two && mx is float anchor) bar.SetWaveAnchor(row, anchor);
        Magnifier.Targets(bar.Kinds, restCenters, mx, M.Unit, maxScale, (float)settings.WaveRange, targets);
        if (two)
            for (int i = 0; i < targets.Length; i++)
                if (bar.Rows[i] != row) targets[i] = 1; // fala tylko w rzędzie pod kursorem

        bool settled = true;
        int label = -1;
        float best = LabelMinScale;
        for (int i = 0; i < scales.Length; i++)
        {
            scales[i] = Smoother.Step(scales[i], targets[i], dt);
            if (Smoother.IsSettled(scales[i], targets[i])) scales[i] = targets[i];
            else settled = false;
            if (!preview && scales[i] > best && (!two || mx is null || bar.Rows[i] == row)) { best = scales[i]; label = i; }
        }

        if (held.Has(HoldReason.FolderList)) label = -1; // lista zaczyna się tam, gdzie podpis
        bool external = dragPhase is DragPhase.External or DragPhase.ExternalClosing;
        bool dragBusy = dragPhase != DragPhase.None && (external ? ExternalStep(dt) : DragStep(dt));
        if (dragPhase is DragPhase.External or DragPhase.ExternalClosing) bar.Apply(scales, slide.Position, -1, shownCenters, -1, shownWidth);
        else if (dragPhase != DragPhase.None) bar.Apply(scales, slide.Position, -1, shownCenters, dragIndex, bar.HasTwoRows ? shownWidth : 0);
        else bar.Apply(scales, slide.Position, label);
        if (slide.Visible && !bar.IsVisible) bar.Show(); // po Apply, żeby nie mignęła stara klatka
        trigger.SetBarBounds(slide.Visible ? bar.HitScreenBounds : null);

        if (!slide.Visible && slide.IsIdle && bar.IsVisible)
        {
            bar.Hide(); // ukryte okno = zero kosztu kompozycji
            Array.Fill(scales, 1f);
        }

        // w trakcie opóźnienia (Arming/Lingering) pętla nie jest potrzebna – budzi timer
        return !slide.IsIdle || !settled || dragBusy;
    }

    // ---------- przesuwanie ikon ----------

    private unsafe void OnDragStarted(int index, Point screen)
    {
        if (menuOpen || index < 0 || index >= bar.Count || dragPhase != DragPhase.None) { bar.AbortDrag(); return; }
        ItemsMoving?.Invoke();
        dragIndex = index;
        dragPhase = DragPhase.Dragging;
        dragGap = null;
        shownCenters = StartCenters(); // start z obecnych (z falą) – fala gaśnie, luka się układa
        dragTargets = new float[shownCenters.Length];
        shownWidth = bar.RestWidthDip;
        Hold(HoldReason.Reorder, true);
        dragRelease.Reset();
        var content = bar.RenderDragSurface(Gfx, index, out int w, out int h);
        dragIconPos = screen;
        dragIcon.Show(Gfx, content, w, h, dragIconPos);
        Log.Info($"przesuwanie: {bar.ItemAtIndex(index)?.DisplayName} z miejsca {index}");
        Wake();
    }

    // ---------- przeciąganie z zewnątrz ----------

    private void OnExternalDragMoved(Point screen)
    {
        externalCursor = screen;
        if (dragPhase is DragPhase.None or DragPhase.ExternalClosing)
        {
            if (bar.Count == 0) return; // pusty pasek – napis-podpowiedź, bez luki
            if (dragPhase == DragPhase.None)
            {
                shownCenters = StartCenters();
                dragTargets = new float[shownCenters.Length];
                shownWidth = targetWidth = ExternalCenters(null);
            }
            ItemsMoving?.Invoke();
            dragPhase = DragPhase.External;
        }
        Wake();
    }

    private static float[] Ones(int n)
    {
        var a = new float[n];
        Array.Fill(a, 1f);
        return a;
    }

    /// <summary>Środki z ostatniej klatki w układzie przeciągania; przy włączonym drugim rzędzie robi na niego miejsce.</summary>
    private float[] StartCenters()
    {
        if (!bar.SecondRow) return bar.CentersDip.ToArray();
        var centers = bar.CentersFromMiddle();
        bar.SecondRowOpen = true;
        return centers;
    }

    /// <summary>Koniec przeciągania: pusty drugi rząd znika.</summary>
    private void CloseSecondRow()
    {
        if (!bar.SecondRowOpen) return;
        bar.SecondRowOpen = false;
        bar.RestCenters(restCenters);
        UpdateZone();
    }

    /// <summary>Miejsce wstawienia z zewnątrz wg środków spoczynkowych; poza paskiem – na koniec.</summary>
    private RowSlot ExternalGap(Point screen)
    {
        int n = bar.Count;
        if (n == 0) return default;
        float x = bar.ScreenToBarDip(screen.X);
        if (bar.HasTwoRows) return TwoRows.SlotAt(bar.Kinds, bar.Rows, -1, M, bar.RowAtScreen(screen.Y), x);
        var rest = new float[n];
        BarLayout.Compute(bar.Kinds, Ones(n), M, rest);
        return new RowSlot(0, BarLayout.InsertIndex(rest, x));
    }

    private float ExternalCenters(RowSlot? gap) => bar.HasTwoRows
        ? TwoRows.Rest(bar.Kinds, bar.Rows, M, dragTargets, gap: gap)
        : ReorderLayout.CentersWithInsert(bar.Kinds, gap?.Index, SlotKind.Item, M, dragTargets);

    /// <summary>Miejsce przeciąganej ikony pod kursorem.</summary>
    private RowSlot DragSlot(PointF screen)
    {
        float x = bar.ScreenToBarDip(screen.X);
        return bar.HasTwoRows
            ? TwoRows.SlotAt(bar.Kinds, bar.Rows, dragIndex, M, bar.RowAtScreen(screen.Y), x)
            : new RowSlot(0, ReorderLayout.TargetIndex(bar.Kinds, dragIndex, M, x));
    }

    private void LayOutDrag()
    {
        if (bar.HasTwoRows) targetWidth = TwoRows.Rest(bar.Kinds, bar.Rows, M, dragTargets, dragIndex, dragGap);
        else ReorderLayout.Centers(bar.Kinds, dragIndex, dragGap?.Index, M, dragTargets);
    }

    private int ListIndex(int moved, RowSlot slot) => bar.HasTwoRows ? TwoRows.ListIndex(bar.Rows, moved, slot) : slot.Index;

    /// <summary>Klatka luki dla przeciągania z zewnątrz. True, dopóki potrzebne są kolejne.</summary>
    private bool ExternalStep(float dt)
    {
        if (shownCenters.Length != bar.Count) { dragPhase = DragPhase.None; CloseSecondRow(); return false; }
        targetWidth = ExternalCenters(dragPhase == DragPhase.External && IsOverBar(externalCursor) ? ExternalGap(externalCursor) : null);

        bool settled = true;
        for (int i = 0; i < shownCenters.Length; i++)
        {
            shownCenters[i] = Smoother.Step(shownCenters[i], dragTargets[i], dt);
            if (Smoother.IsSettled(shownCenters[i], dragTargets[i])) shownCenters[i] = dragTargets[i];
            else settled = false;
        }
        shownWidth = Smoother.Step(shownWidth, targetWidth, dt);
        if (Smoother.IsSettled(shownWidth, targetWidth)) shownWidth = targetWidth;
        else settled = false;

        if (dragPhase == DragPhase.ExternalClosing && settled)
        {
            dragPhase = DragPhase.None;
            CloseSecondRow();
            Wake();
            return false;
        }
        return dragPhase == DragPhase.External || !settled;
    }

    private unsafe void RecreateDragIcon()
    {
        var content = bar.RenderDragSurface(Gfx, dragIndex, out int w, out int h);
        dragIcon.Show(Gfx, content, w, h, dragIconPos);
    }

    private bool IsOverBar(PointF screen) => ReorderLayout.IsOverBar(bar.BarScreenBounds, screen, 8 * bar.Scale);

    /// <summary>Koniec przesuwania: nad paskiem ikona wjeżdża w lukę, inaczej wraca na swoje miejsce.</summary>
    private void FinishDrag(bool dropOnBar)
    {
        if (dragPhase != DragPhase.Dragging) return;
        dragGap = dropOnBar ? DragSlot(dragIconPos) : null;
        LayOutDrag();
        dragFrom = dragIconPos;
        dragShrink = bar.DragShrink(dragIndex);
        dragAnimT = 0;
        dragPhase = dropOnBar ? DragPhase.Landing : DragPhase.Returning;
        Wake();
    }

    /// <summary>Jedna klatka przesuwania. True, dopóki potrzebne są kolejne.</summary>
    private bool DragStep(float dt)
    {
        if (dragPhase == DragPhase.Dragging)
        {
            if (Windows.Win32.PInvoke.GetAsyncKeyState(0x1B) < 0) // Esc; pasek nie dostaje klawiatury (nie zabiera fokusu)
            {
                bar.AbortDrag(); // → DragCancelled → FinishDrag(false)
                return true;
            }
            var swap = Windows.Win32.UI.WindowsAndMessaging.SYSTEM_METRICS_INDEX.SM_SWAPBUTTON;
            int mainButton = Windows.Win32.PInvoke.GetSystemMetrics(swap) != 0 ? 0x02 : 0x01;
            if (dragRelease.Step(Windows.Win32.PInvoke.GetAsyncKeyState(mainButton) < 0, dt))
            {
                Log.Info("przesuwanie: przycisk puszczony bez komunikatu – przerwane");
                bar.AbortDrag();
                return true;
            }
            var cur = new PointF(mouseX, mouseY);
            dragGap = IsOverBar(cur) ? DragSlot(cur) : null;
            LayOutDrag();
            dragIconPos = cur;
        }

        bool settled = true;
        for (int i = 0; i < shownCenters.Length; i++)
        {
            shownCenters[i] = Smoother.Step(shownCenters[i], dragTargets[i], dt);
            if (Smoother.IsSettled(shownCenters[i], dragTargets[i])) shownCenters[i] = dragTargets[i];
            else settled = false;
        }
        if (bar.HasTwoRows) // ikona przechodzi między rzędami, więc szerokość się zmienia
        {
            shownWidth = Smoother.Step(shownWidth, targetWidth, dt);
            if (Smoother.IsSettled(shownWidth, targetWidth)) shownWidth = targetWidth;
        }

        if (dragPhase != DragPhase.Dragging)
        {
            dragAnimT = Math.Min(1, dragAnimT + dt / LandSeconds);
            var to = bar.SlotScreenCenter(dragTargets[dragIndex], dragGap?.Row ?? bar.Rows[dragIndex]);
            float e = Easing.Slide(dragAnimT);
            dragIconPos = new PointF(dragFrom.X + (to.X - dragFrom.X) * e, dragFrom.Y + (to.Y - dragFrom.Y) * e);
            // kopia maleje do rozmiaru kafelka w pasku i nabiera pełnego krycia razem z dojazdem – bez skoku na końcu
            var (kx, ky) = dragShrink;
            float o = DragIconWindow.LiftedOpacity;
            dragIcon.SetLook(1 + (kx - 1) * e, 1 + (ky - 1) * e, o + (1 - o) * e);
            if (dragAnimT >= 1 && settled)
            {
                CompleteDrag();
                return false;
            }
        }
        dragIcon.MoveCenterTo(dragIconPos);
        return true;
    }

    private void CompleteDrag()
    {
        var phase = dragPhase;
        int from = dragIndex;
        bool two = bar.HasTwoRows;
        int? to = dragGap is { } slot ? ListIndex(from, slot) : null;
        bool low = dragGap?.Row == 1;
        dragPhase = DragPhase.None;
        dragIndex = -1;
        Hold(HoldReason.Reorder, false);

        bool moved = phase == DragPhase.Landing && to is int at0 && (at0 != from || (two && low != settings.Items[from].SecondRow));
        bar.SecondRowOpen = false;
        if (moved && to is int at)
        {
            // bez przebudowy paska: te same kafelki w nowej kolejności (przebudowa = chwilowe zgaśnięcie, „mignięcie”)
            settings = settings with { Items = ItemRows.Move(settings.Items, from, at, two ? low : null) };
            bar.MoveSlot(from, at, settings.Items);
            scales = Reorder.Move(scales, from, at).ToArray();
            int n = bar.Count;
            targets = new float[n];
            restCenters = new float[n];
            Log.Info($"przesunięto z miejsca {from} na {at}");
        }
        else
        {
            Array.Fill(scales, 1f); // fala wraca od spoczynku
        }
        bar.RestCenters(restCenters);
        // najpierw klatka z kafelkiem z powrotem w pasku, dopiero potem znika unoszona kopia – nigdy żadnego
        bar.Apply(scales, slide.Position, -1);
        UpdateZone(); // po Apply: strefa ma szerokość nowego układu
        dragIcon.Hide();
        if (moved) SettingsChanged?.Invoke(settings);
    }

    /// <summary>Natychmiast przerwij przesuwanie (przebudowa listy, zmiana monitora) – bez animacji i bez zapisu.</summary>
    private void CancelDrag()
    {
        if (dragPhase == DragPhase.None) return;
        dragPhase = DragPhase.None;
        dragIndex = -1;
        CloseSecondRow();
        bar.AbortDrag();
        dragIcon.Hide();
        Hold(HoldReason.Reorder, false);
    }

    // ---------- GPU i monitory ----------

    private void CheckGraphics()
    {
        if (!Gfx.CheckDeviceLost()) return;
        GfxDevice? fresh = null;
        try
        {
            fresh = new GfxDevice(Gfx.Warp);
            bar.RecreateSurfaces(fresh);
        }
        catch (Exception ex)
        {
            // sterownik jeszcze się nie podniósł (aktualizacja, wybudzanie) – stare urządzenie zostaje, próba za 2 s
            Log.Error("odtworzenie GPU nie powiodło się", ex);
            fresh?.Dispose();
            bar.ScheduleGraphicsRecheck(2000);
            return;
        }
        GraphicsReplacing?.Invoke();
        Gfx.Dispose();
        Gfx = fresh;
        Log.Info("GPU device lost → recreated");
        if (dragIcon.IsShown) RecreateDragIcon();
    }

    private void OnDisplayChanged()
    {
        var all = Monitors.Enumerate();
        desktop = all.Select(m => m.Bounds).ToArray();
        if (MonitorPicker.Pick(all, settings.Monitor) is not MonitorInfo picked) return;
        var old = bar.Monitor;
        if (picked.DeviceName == old.DeviceName && picked.Bounds == old.Bounds && picked.Dpi == old.Dpi) return;

        CancelDrag();
        Log.Info($"monitor: {old.DeviceName} {old.Bounds} dpi {old.Dpi} → {picked.DeviceName} {picked.Bounds} dpi {picked.Dpi}");
        bar.MoveTo(picked);
        LoadItems(); // inne DPI = inny rozmiar ikon; strefa i środki spoczynkowe od nowa
        UpdateFullscreen();
        Wake();
    }

    public void Dispose()
    {
        mouse.Dispose();
        drop.Dispose();
        dragIcon.Dispose();
        fullscreen.Dispose();
        bar.KillWakeTimer();
        bar.StopIconPoll();
    }
}
