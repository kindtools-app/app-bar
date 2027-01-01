using System.Diagnostics;
using System.Globalization;
using AppBar.App.Bar;
using AppBar.App.Diagnostics;
using AppBar.App.Graphics;
using AppBar.App.Input;
using AppBar.App.Shell;
using AppBar.App.Tray;
using AppBar.Core.Config;
using AppBar.Core.Input;
using AppBar.Core.Items;
using AppBar.Core.Display;
using AppBar.Core.Localization;
using AppBar.App.Updates;
using Kindtools.Common.Storage;
using Kindtools.Common.Updates;
using Kindtools.Common.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AppBar.App;

internal static unsafe class Program
{
    /// <summary>Jak długo pasek stoi wysunięty przy pierwszym uruchomieniu.</summary>
    private const uint WelcomeMs = 8000;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int RunSettings(string[] args) => AppBar.Settings.SettingsEntry.Run(args);

    [STAThread]
    private static int Main(string[] args)
    {
        // ten sam exe otwiera okno ustawień / edycji (osobny proces); osobna metoda, żeby pasek nie ładował WPF
        if (AppBar.Settings.SettingsEntry.Wants(args)) return RunSettings(args);

        var startClock = Stopwatch.StartNew();
        bool pinned = args.Contains("--pinned"), warp = args.Contains("--warp");
        FrameClock.DebugFps = args.Contains("--debug-fps");
        bool memoryReport = args.Contains("--memory-report");

        // dane: folder Data obok exe (wersja przenośna), pakiet (Sklep) albo profil użytkownika; --settings wygrywa
        bool packaged = PackageInfo.IsPackaged;
        var location = DataLocation.ForCurrentProcess(DataFiles.Options, packaged);
        Log.FilePath = location.LogPath(DataFiles.Log);
        // awaria, której nic nie złapało (np. w wątku tła): przyczyna zostaje w logu, nie tylko w dzienniku Windows
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Error("nieobsłużony błąd" + (e.IsTerminating ? " (koniec programu)" : ""), e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("nieobsłużony błąd zadania", e.Exception.GetBaseException());
        string settingsPath = CommandLine.Value(args, "--settings") ?? location.SettingsPath(DataFiles.Settings);

        // proces sprawdzający aktualizację (uruchamiany przez pasek raz dziennie): bez okna, bez blokady jednej kopii
        if (args.Contains(BarMessages.CheckUpdatesFlag)) return UpdateCheck.Run(settingsPath, packaged);

        // po aktualizacji stary pasek może się jeszcze zamykać – poczekaj na jego blokadę zamiast od razu się wycofać
        bool updated = UpdateInstaller.TryGetUpdatedFrom(args, out string updatedFrom);
        // nazwa z marką: ogólne „AppBar” mogłoby zderzyć się z blokadą innego programu (wtedy pasek by nie wystartował)
        using var mutex = new Mutex(initiallyOwned: false, @"Local\Kindtools.AppBar.SingleInstance");
        bool first;
        try { first = mutex.WaitOne(updated ? TimeSpan.FromSeconds(20) : TimeSpan.Zero); }
        catch (AbandonedMutexException) { first = true; }
        if (!first) return 0; // druga kopia kończy się po cichu

        Log.Info($"start {UpdateChecker.Format(DataFiles.AppVersion)} {string.Join(' ', args)} (dane: {location.SettingsDirectory}{(location.IsPortable ? ", przenośna" : "")}{(packaged ? ", Sklep" : "")})");
        if (!packaged && Environment.ProcessPath is { } exePath) _ = UpdateInstaller.CleanUpAsync(exePath);
        PInvoke.OleInitialize(null);
        try
        {
            var store = new SettingsStore(settingsPath, TimeProvider.System);
            bool firstRun = !File.Exists(settingsPath);
            var session = new BarSession(store);
            var settings = session.Start();
            if (!session.Loaded) Log.Info("plik ustawień zajęty przy starcie – próby co 2 s");
            Strings.Culture = Strings.Resolve(settings.Language, CultureInfo.CurrentUICulture);
            var monitor = MonitorPicker.Pick(Monitors.Enumerate(), settings.Monitor) ?? throw new InvalidOperationException("Brak monitora");

            var gfx = new GfxDevice(warp);
            using var bar = new BarWindow(gfx, monitor, settings.MaxScale);
            using var controller = new BarController(bar, settings, gfx);
            using var tray = new TrayIcon();
            tray.ExitRequested += () =>
            {
                Log.Info("zamknięcie: menu w zasobniku albo prośba okna „O programie”");
                PInvoke.PostQuitMessage(0);
            };

            // skrót zajęty przez inny program: pasek otwiera krawędź, dopóki skrót się nie zwolni – inaczej nie dałoby się go otworzyć
            string? busyHotkey = null;
            void ApplyHotkey(AppSettings s)
            {
                var hotkey = s.OpenByHotkey ? Hotkey.Parse(s.Hotkey) : null;
                bool free = tray.SetHotkey(hotkey);
                controller.HotkeyActive = hotkey is not null && free;
                if (free) { busyHotkey = null; return; }
                if (busyHotkey == s.Hotkey) return;
                busyHotkey = s.Hotkey;
                Log.Info($"skrót {s.Hotkey} zajęty – pasek otwiera krawędź ekranu");
                tray.ShowBalloon(Strings.Get("Balloon_HotkeyTitle"), Strings.Format("Balloon_HotkeyText", hotkey!.Value.Display(Strings.Get("Key_Space"))));
            }
            void RetryHotkey()
            {
                if (busyHotkey is not null) ApplyHotkey(controller.Settings);
                tray.After(10_000, RetryHotkey);
            }

            void Show(AppSettings s)
            {
                Strings.Culture = Strings.Resolve(s.Language, CultureInfo.CurrentUICulture);
                controller.Reload(s);
                ApplyHotkey(s);
            }
            void Recover()
            {
                if (session.Loaded) return;
                if (session.TryRecover(out var s)) { Log.Info($"plik ustawień wczytany: {s.Items.Count} pozycji"); Show(s); }
                else tray.After(2000, Recover);
            }
            if (!session.Loaded) tray.After(2000, Recover);

            controller.SettingsChanged += s =>
            {
                try
                {
                    if (session.SaveItems(s.Items) is { } full) Show(full); // opcje w pliku zostają (okno ustawień)
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Error("zapis ustawień", e);
                    tray.ShowBalloon("App Bar", Strings.Get("Error_SaveBar"));
                }
            };
            // apki Kindtools na tym komputerze (do menu „Dodaj kafelek”): sprawdzane w tle, odświeżane przy każdym menu
            var kindtools = new KindtoolsApps();
            kindtools.Refresh();

            using var folderList = new FolderListWindow(() => controller.Gfx);
            controller.GraphicsReplacing += folderList.Close;
            controller.ItemsMoving += folderList.Close;
            folderList.Closed += () => controller.HoldForFolderList(false);
            folderList.OpenRequested += item => Open(item);
            controller.ButtonDown += () =>
            {
                // klik obok listy; klik na pasku obsługuje sam pasek (ten sam folder = zamknij, inna ikona = uruchom)
                if (folderList.IsOpen && PInvoke.GetCursorPos(out var p) && !folderList.Contains(p) && !controller.IsOverBarNow(p)) folderList.CloseSoon();
            };
            tray.HotkeyPressed += () =>
            {
                folderList.Close(); // skrót przy otwartej liście chowa ją razem z paskiem
                controller.Toggle();
            };

            void HideAfterLaunch()
            {
                if (!controller.HotkeyActive || controller.Settings.HideAfterClick) controller.HideNow();
            }
            void Open(BarItem item)
            {
                var result = Launcher.Launch(item);
                controller.AfterBlockingWork();
                HideAfterLaunch();
                if (result == LaunchResult.NotFound)
                {
                    tray.ShowBalloon("App Bar", Strings.Format("Error_NotFound", item.Label));
                    controller.RefreshIcons(); // kafelek ze znakiem zapytania
                }
                else if (result == LaunchResult.Failed)
                {
                    tray.ShowBalloon("App Bar", Strings.Format("Error_Launch", item.Label));
                }
            }

            controller.ItemClicked += item =>
            {
                string? openFolder = folderList.FolderId;
                folderList.Close();
                if (openFolder == item.Id) return; // drugi klik w ten sam folder zamyka listę
                if (item.Kind == ItemKind.Folder && controller.Settings.FolderList && FolderListing.CanList(item.ParsingName))
                {
                    var (anchor, scale, screen) = controller.AnchorOf(item);
                    controller.HoldForFolderList(true);
                    folderList.Open(item, anchor, scale, screen);
                    return;
                }
                if (item.Kind == ItemKind.Action)
                {
                    // akcja: pasek zostaje wysunięty (np. kilka razy „następny”), kafelek pokazuje nowy stan
                    // brak urządzenia (np. mikrofonu) bez dymka: kafelek sam pokazuje „Brak mikrofonu”
                    if (BarActions.Find(item.ParsingName) is { } action) ActionRunner.Run(action);
                    controller.AfterAction();
                    return;
                }
                Open(item);
            };
            void Opened(bool ok)
            {
                if (!ok) tray.ShowBalloon("App Bar", Strings.Get("Error_SettingsWindow"));
            }
            void OpenSettings() => Opened(SettingsLauncher.Open(store.FilePath));
            // „Dodaj kafelek”: akcje i zainstalowane apki Kindtools; tylko ręcznie, nic nie dodaje się samo
            MenuEntry AddTileMenu(int at)
            {
                var items = controller.Items;
                var entries = new List<MenuEntry> { MenuEntry.Title(Strings.Get("Menu_TileControls")) };
                foreach (var action in BarActions.All)
                {
                    bool added = BarActions.IsOnBar(items, action);
                    entries.Add(new MenuEntry(Strings.Get(action.LabelKey), () => controller.AddItem(BarActions.NewItem(action), at), Enabled: !added, Checked: added));
                }
                var apps = kindtools.Installed;
                if (apps.Count > 0)
                {
                    entries.Add(MenuEntry.Separator);
                    entries.Add(MenuEntry.Title(Strings.Get("Menu_TileKindtools")));
                    foreach (var app in apps)
                    {
                        bool added = KindtoolsApps.IsOnBar(items, app);
                        entries.Add(new MenuEntry(app.App.Name, () => controller.AddItem(KindtoolsApps.NewItem(app), at), Enabled: !added, Checked: added));
                    }
                }
                kindtools.Refresh(); // na następny raz (np. apka zainstalowana przed chwilą)
                return new MenuEntry(Strings.Get("Menu_AddTile"), Children: entries);
            }

            void ShowBarMenu(System.Drawing.Point at, List<MenuEntry> entries)
            {
                controller.SetMenuOpen(true);
                var choice = TrayIcon.ShowMenu(tray.Hwnd, at, entries);
                controller.SetMenuOpen(false);
                choice?.Act?.Invoke();
            }

            controller.ItemRightClicked += (item, at) =>
            {
                int after = controller.IndexOf(item) + 1; // nowe pozycje za tą ikoną
                var entries = item.Kind switch
                {
                    ItemKind.Separator => new List<MenuEntry>
                    {
                        new(Strings.Get("Menu_RemoveSeparator"), () => controller.Remove(item)),
                        new(Strings.Get("Menu_Settings"), OpenSettings),
                    },
                    // kafelek akcji nie ma okna edycji (nazwa i znak są stałe, w języku aplikacji)
                    ItemKind.Action => new List<MenuEntry>
                    {
                        AddTileMenu(after),
                        new(Strings.Get("Menu_AddSeparator"), () => controller.AddSeparator(after)),
                        new(Strings.Get("Menu_Remove"), () => controller.Remove(item)),
                        new(Strings.Get("Menu_Settings"), OpenSettings),
                    },
                    _ => new List<MenuEntry>
                    {
                        new(Strings.Get("Menu_Edit"), () => Opened(SettingsLauncher.OpenEdit(store.FilePath, item.Id))),
                        AddTileMenu(after),
                        new(Strings.Get("Menu_AddSeparator"), () => controller.AddSeparator(after)),
                        new(Strings.Get("Menu_Remove"), () => controller.Remove(item)),
                        new(Strings.Get("Menu_Settings"), OpenSettings),
                    },
                };
                ShowBarMenu(at, entries);
            };
            controller.EmptyRightClicked += at => ShowBarMenu(at,
            [
                AddTileMenu(int.MaxValue), // na końcu
                new(Strings.Get("Menu_AddSeparator"), () => controller.AddSeparator(int.MaxValue)),
                new(Strings.Get("Menu_Settings"), OpenSettings),
            ]);
            tray.AboutRequested += () => Opened(SettingsLauncher.OpenAbout(store.FilePath));

            // aktualizacje (tylko wersja exe / przenośna): osobny krótki proces raz dziennie, pasek tylko pokazuje dymek
            using var updateTimer = packaged ? null : UpdateCheck.Schedule(store.FilePath);
            tray.UpdateAvailable += packed =>
            {
                string version = UpdateChecker.Format(BarMessages.UnpackVersion(packed));
                tray.ShowBalloon(Strings.Format("Balloon_UpdateTitle", version), Strings.Get("Balloon_UpdateText"),
                    () => Opened(SettingsLauncher.OpenAbout(store.FilePath)));
            };
            if (updated && !packaged)
            {
                tray.ShowBalloon(Strings.Get("Balloon_UpdatedTitle"), Strings.Format("Balloon_UpdatedText", UpdateChecker.Format(DataFiles.AppVersion)),
                    () => Opened(SettingsLauncher.OpenAbout(store.FilePath)));
                Log.Info($"zaktualizowano z {updatedFrom}");
            }

            // okno ustawień: zapis pliku → wczytaj; aktywne → pasek stoi wysunięty (z zabezpieczeniem co 1 s)
            HWND settingsWindow = HWND.Null;
            void ReleaseSettings()
            {
                settingsWindow = HWND.Null;
                tray.StopWatch();
                controller.SetWavePreview(false);
                controller.HoldForSettings(false);
            }
            tray.SettingsRequested += OpenSettings;
            tray.SettingsFileChanged += () => { if (session.TryRead(out var s)) Show(s); }; // niedostępny – zostaje stan sprzed
            tray.SettingsActive += h =>
            {
                if (h == 0) { ReleaseSettings(); return; }
                settingsWindow = (HWND)h;
                controller.HoldForSettings(true);
                tray.StartWatch();
            };
            tray.WatchTick += () =>
            {
                var w = settingsWindow;
                if (w.IsNull || !PInvoke.IsWindow(w) || PInvoke.IsIconic(w) || PInvoke.GetForegroundWindow() != w) ReleaseSettings();
            };
            tray.WavePreview += on => controller.SetWavePreview(on && !settingsWindow.IsNull);
            tray.AccentChanged += controller.WindowsAccentChanged;
            if (pinned) controller.SetPinned(true);
            ApplyHotkey(settings);
            tray.After(10_000, RetryHotkey);

            // pierwsze uruchomienie: pasek sam się pokazuje na kilka sekund, a dymek mówi, jak go potem wysunąć
            if (firstRun && !updated)
            {
                controller.HoldForWelcome(true);
                tray.After(WelcomeMs, () => controller.HoldForWelcome(false));
                tray.ShowBalloon(Strings.Get("Balloon_WelcomeTitle"), Strings.Get("Balloon_WelcomeText"), info: true);
                try { store.Update(f => f); } // plik powstaje od razu, więc następnym razem bez powitania
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("zapis ustawień", e); }
            }

            // raport po minucie spoczynku – na wątku puli, tylko na żądanie
            using var reportTimer = memoryReport
                ? new Timer(_ => Log.Info(MemoryReport.Build()), null, 60_000, Timeout.Infinite)
                : null;

            Log.Info($"gotowy po {startClock.ElapsedMilliseconds} ms: {settings.Items.Count} pozycji, monitor {monitor.DeviceName} {monitor.Bounds} dpi {monitor.Dpi}");
            while (PInvoke.GetMessage(out var m, HWND.Null, 0, 0))
            {
                PInvoke.TranslateMessage(&m);
                PInvoke.DispatchMessage(&m);
            }
            // kolejność: haki, okno z drzewem DComp, na końcu urządzenie (using niżej zrobi to drugi raz – bezpiecznie)
            folderList.Dispose();
            controller.Dispose();
            bar.Dispose();
            controller.Gfx.Dispose();
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("awaria", ex);
            throw;
        }
        finally
        {
            PInvoke.OleUninitialize();
            Log.Info("koniec");
        }
    }
}
