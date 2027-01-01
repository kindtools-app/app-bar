using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AppBar.Core.Config;
using AppBar.Core.Display;
using AppBar.Core.Input;
using AppBar.Core.Localization;
using Kindtools.Common;
using Kindtools.Common.Windows;
using Kindtools.Common.Windows.Startup;

namespace AppBar.Settings;

/// <summary>
/// Ustawienia paska. Każda zmiana działa od razu: zapis do pliku (najwyżej co 100 ms, ostatnia wartość zawsze)
/// i sygnał do paska. Dopóki okno jest aktywne, pasek stoi wysunięty i pokazuje efekt.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>„Akcent Windows” + 12 gotowych kolorów (ARGB).</summary>
    private static readonly uint[] Colors =
    [
        0xFFE81123, 0xFFFF8C00, 0xFFFFB900, 0xFF107C10, 0xFF00B294, 0xFF0099BC,
        0xFF0078D4, 0xFF0063B1, 0xFF8764B8, 0xFF881798, 0xFFE3008C, 0xFF7A7574,
    ];

    private readonly SettingsStore store;
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly string barExe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, DataFiles.ExeName);
    private readonly bool packaged;
    private IStartupRegistration? startup;
    private readonly List<(Button Button, uint? Argb)> swatches = [];
    /// <summary>Stan, od którego okno liczy zmiany (ostatni wczytany albo zapisany).</summary>
    private AppSettings baseline;
    private AppSettings current;
    private readonly DispatcherTimer loadTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool loading = true, pending, previewOn, loaded;

    public MainWindow(SettingsStore store, bool packaged)
    {
        this.store = store;
        this.packaged = packaged;
        loaded = store.TryLoadCurrent(out current, attempts: 20);
        baseline = current;
        InitializeComponent();
        Theme.Register(this);

        saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        // plik zajęty przy otwieraniu: okno pokazuje domyślne wartości tylko do pierwszego udanego odczytu
        loadTimer.Tick += (_, _) => { if (!pending && store.TryLoadCurrent(out var s, attempts: 1)) ShowLoaded(s); };
        if (!loaded) loadTimer.Start();
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); SetPreview(false); };

        ShowValues();
        BuildPalette();
        LoadAutostart();
        LoadGeneral();
        UpdateTexts();
        Strings.CultureChanged += OnCultureChanged;
        // zmiany liczą się dopiero po narysowaniu okna: przy nakładaniu szablonów suwaki potrafią same zmienić wartość
        Loaded += (_, _) => FitToScreen(center: true);
        SizeChanged += (_, _) => { if (IsLoaded) FitToScreen(center: false); };
        ContentRendered += (_, _) =>
        {
            ShowValues(); // suwaki mogły się przesunąć przy nakładaniu szablonów – wracają do wartości z pliku
            loading = false;
        };

        Scale.ValueChanged += (_, e) => Change(current with { MaxScale = Math.Round(e.NewValue, 2) }, preview: true);
        Wave.ValueChanged += (_, e) => Change(current with { WaveRange = Math.Round(e.NewValue, 2) }, preview: true);
        Reveal.ValueChanged += (_, e) => Change(current with { RevealDelayMs = Step50(e.NewValue) });
        HideDelay.ValueChanged += (_, e) => Change(current with { HideDelayMs = Step50(e.NewValue) });
        GlassOpacity.ValueChanged += (_, e) => Change(current with { GlassOpacity = Math.Round(e.NewValue, 2) });
        Strength.ValueChanged += (_, e) => Change(current with { AccentStrength = Math.Round(e.NewValue, 2) });
        MonitorBox.SelectionChanged += (_, _) =>
        {
            if (!loading && MonitorBox.SelectedValue is string monitor) Change(current with { Monitor = monitor });
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Export.Click += (_, _) => ExportBar();
        Import.Click += (_, _) => ImportBar();
        FolderClickBox.SelectionChanged += (_, _) =>
        {
            if (!loading && FolderClickBox.SelectedValue is string v) Change(current with { FolderList = v == ListValue });
        };
        SecondRow.Click += (_, _) => Change(current with { SecondRow = SecondRow.IsChecked == true });
        OpenWithBox.SelectionChanged += (_, _) =>
        {
            if (loading || OpenWithBox.SelectedValue is not string v) return;
            bool hotkey = v == HotkeyValue;
            bool busy = hotkey && Hotkey.Parse(current.Hotkey) is { } h && !HotkeyProbe.IsFree(h);
            Change(current with { OpenByHotkey = hotkey });
            ShowOpenWith();
            if (busy) ShowHotkeyNote(Strings.Format("Hotkey_Busy", HotkeyText(current.Hotkey)), error: true);
        };
        HideAfterClick.Click += (_, _) => Change(current with { HideAfterClick = HideAfterClick.IsChecked == true });
        HotkeyField.Click += (_, _) => StartHotkey();
        HotkeyField.PreviewKeyDown += OnHotkeyKey;
        HotkeyField.LostKeyboardFocus += (_, _) => StopHotkey();
        Fullscreen.Click += (_, _) => Change(current with { HideInFullscreen = Fullscreen.IsChecked == true });
        Autostart.Click += (_, _) => SetAutostart(Autostart.IsChecked == true);
        Defaults.Click += (_, _) => RestoreDefaults();
        Updates.Click += (_, _) => Change(current with { CheckForUpdates = Updates.IsChecked == true });
        ThemeBox.SelectionChanged += (_, _) =>
        {
            if (loading || ThemeBox.SelectedValue is not string theme) return;
            Theme.Set(theme);
            Change(current with { Theme = theme });
        };
        LanguageBox.SelectionChanged += (_, _) =>
        {
            if (loading || LanguageBox.SelectedValue is not string language) return;
            Change(current with { Language = language });
            Strings.Culture = Strings.Resolve(language, CultureInfo.CurrentUICulture);
        };
        Support.Click += (_, _) => Shell.Open(KindtoolsLinks.Support);
        About.Click += (_, _) => AppBar.Settings.Updates.CreateAboutWindow(store, this).Show();

        SourceInitialized += (_, _) => BarLink.MarkSettingsWindow(Handle);
        Activated += (_, _) => BarLink.Active(Handle);
        Deactivated += (_, _) => { BarLink.Active(0); SetPreview(false); };
        StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) BarLink.Active(0); };
        Closing += (_, _) => SaveNow();
        Closed += (_, _) => { loadTimer.Stop(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged; Strings.CultureChanged -= OnCultureChanged; SetPreview(false); BarLink.Active(0); };
    }

    private nint Handle => new WindowInteropHelper(this).Handle;

    private static int Step50(double v) => (int)(Math.Round(v / 50) * 50);

    private void Change(AppSettings next, bool preview = false)
    {
        if (loading) return;
        current = next;
        UpdateTexts();
        pending = true;
        if (!saveTimer.IsEnabled) saveTimer.Start();
        if (preview)
        {
            SetPreview(true);
            previewTimer.Stop();
            previewTimer.Start(); // fala znika ok. 1 s po ostatniej zmianie
        }
    }

    private void Save()
    {
        if (!pending) return;
        pending = false;
        var (options, from) = (current, baseline);
        try
        {
            var saved = store.Update(f => SettingsMerge.WithOptions(f, from, options));
            if (loaded) baseline = current = saved;
            else ShowLoaded(saved);
            BarLink.SettingsChanged();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            pending = true; // plik chwilowo zajęty (pasek zapisuje ikony) – spróbuj za chwilę
            saveTimer.Start();
        }
    }

    /// <summary>Przy zamykaniu: zapis od razu, z ponowieniem – timer ponowienia już by nie zdążył.</summary>
    private void SaveNow()
    {
        saveTimer.Stop();
        if (!pending) return;
        pending = false;
        var (options, from) = (current, baseline);
        try
        {
            baseline = current = store.UpdateWithRetry(f => SettingsMerge.WithOptions(f, from, options), attempts: 20, delayMs: 50);
            BarLink.SettingsChanged();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, Strings.Get("Error_SaveLast"), Title);
        }
    }

    /// <summary>Suwaki na wartości domyślne jedną zmianą (jeden zapis, jeden sygnał), bez pytania.</summary>
    private void RestoreDefaults()
    {
        var next = SettingsMerge.SliderDefaults(current);
        bool wave = next.MaxScale != current.MaxScale || next.WaveRange != current.WaveRange;
        loading = true; // przestawianie suwaków nie wywołuje osobnych zmian
        current = next;
        ShowValues();
        loading = false;
        Change(next, preview: wave);
    }

    /// <summary>Wartości z pliku do okna, bez zapisywania ich z powrotem (pierwszy udany odczyt, import paska).</summary>
    private void ShowLoaded(AppSettings s)
    {
        loadTimer.Stop();
        bool was = loading;
        loading = true;
        loaded = true;
        baseline = current = s;
        ShowValues();
        LoadGeneral();
        Theme.Set(s.Theme);
        Strings.Culture = Strings.Resolve(s.Language, CultureInfo.CurrentUICulture);
        UpdateTexts();
        loading = was;
    }

    private void ShowValues()
    {
        Scale.Value = current.MaxScale;
        Wave.Value = current.WaveRange;
        Reveal.Value = current.RevealDelayMs;
        HideDelay.Value = current.HideDelayMs;
        GlassOpacity.Value = current.GlassOpacity;
        Strength.Value = current.AccentStrength;
        Fullscreen.IsChecked = current.HideInFullscreen;
        SecondRow.IsChecked = current.SecondRow;
        HideAfterClick.IsChecked = current.HideAfterClick;
        ShowOpenWith();
    }

    // ---------- skrót klawiszowy ----------

    private const string EdgeValue = "edge", HotkeyValue = "hotkey", ListValue = "list", ExplorerValue = "explorer";
    private bool capturing;

    /// <summary>Wiersze, które w danym trybie nic nie robią, są schowane.</summary>
    private void ShowOpenWith()
    {
        StopHotkey();
        var (hotkey, edge) = current.OpenByHotkey ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
        HotkeyRows.Visibility = hotkey;
        RevealRow.Visibility = HideRow.Visibility = Fullscreen.Visibility = edge;
        HotkeyField.Content = HotkeyText(current.Hotkey);
        ShowHotkeyNote(Strings.Get("Settings_HotkeyHint"));
    }

    private static string HotkeyText(string hotkey) => Hotkey.Parse(hotkey)?.Display(Strings.Get("Key_Space")) ?? hotkey;

    private void ShowHotkeyNote(string text, bool error = false)
    {
        HotkeyNote.Text = text;
        HotkeyNote.SetResourceReference(TextBlock.ForegroundProperty, error ? "Brush.Error" : "Brush.TextSecondary");
    }

    private void StartHotkey()
    {
        capturing = true;
        HotkeyField.Content = Strings.Get("Settings_HotkeyPress");
        ShowHotkeyNote(Strings.Get("Settings_HotkeyHint"));
    }

    private void StopHotkey()
    {
        if (!capturing) return;
        capturing = false;
        HotkeyField.Content = HotkeyText(current.Hotkey);
    }

    private void OnHotkeyKey(object sender, KeyEventArgs e)
    {
        if (!capturing) return;
        e.Handled = true; // Spacja i Enter nie klikają pola, Alt nie otwiera menu okna
        var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.DeadCharProcessed) return;
        var mods = Keyboard.Modifiers;
        if (key == Key.Escape && mods == ModifierKeys.None) { StopHotkey(); return; }
        var hotkey = new Hotkey(mods.HasFlag(ModifierKeys.Control), mods.HasFlag(ModifierKeys.Alt), mods.HasFlag(ModifierKeys.Shift), KeyInterop.VirtualKeyFromKey(key));
        string? problem = hotkey.Problem switch
        {
            HotkeyProblem.TooSimple => Strings.Format("Hotkey_TooSimple", HotkeyText(Hotkey.Default)),
            HotkeyProblem.WritesText => Strings.Get("Hotkey_WritesText"),
            HotkeyProblem.UnknownKey => Strings.Get("Hotkey_UnknownKey"),
            _ => hotkey.ToString() != current.Hotkey && !HotkeyProbe.IsFree(hotkey) ? Strings.Format("Hotkey_Busy", hotkey.Display(Strings.Get("Key_Space"))) : null,
        };
        if (problem is not null) { ShowHotkeyNote(problem, error: true); return; } // pole czeka na inny skrót
        capturing = false;
        if (hotkey.ToString() != current.Hotkey) Change(current with { Hotkey = hotkey.ToString() });
        HotkeyField.Content = HotkeyText(current.Hotkey);
        ShowHotkeyNote(Strings.Get("Settings_HotkeyHint"));
    }

    private void SetPreview(bool on)
    {
        if (on == previewOn) return;
        previewOn = on;
        BarLink.WavePreview(on);
    }

    private void UpdateTexts()
    {
        var c = Strings.Culture;
        ScaleText.Text = current.MaxScale.ToString("0.00", c) + "×";
        WaveText.Text = current.WaveRange.ToString("0.0", c);
        RevealText.Text = $"{current.RevealDelayMs} ms";
        HideText.Text = $"{current.HideDelayMs} ms";
        OpacityText.Text = $"{current.GlassOpacity * 100:0} %";
        StrengthText.Text = $"{current.AccentStrength * 100:0} %";
        foreach (var (button, argb) in swatches)
        {
            bool sel = argb == current.AccentArgb;
            button.BorderThickness = new Thickness(sel ? 2 : 1);
            button.SetResourceReference(Control.BorderBrushProperty, sel ? "Brush.Text" : "Brush.Border");
        }
    }

    // ---------- monitor ----------

    /// <summary>Okno mieści się między wysuniętym paskiem a paskiem zadań; reszta jest na przewijaniu.</summary>
    private void FitToScreen(bool center)
    {
        if (WindowState != WindowState.Normal || Screens.WorkAreaOf(new WindowInteropHelper(this).Handle) is not { } area) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY, top = area.Top / scale, bottom = area.Bottom / scale;
        double bar = (current.SecondRow ? 120 : 68) + 8;
        MaxHeight = WindowFit.MaxHeight(top, bottom, bar);
        if (center)
        {
            WindowStartupLocation = WindowStartupLocation.Manual; // inaczej WPF po zmianie wysokości wyśrodkuje okno jeszcze raz
            UpdateLayout();
        }
        double y = center ? WindowFit.Top(top, bottom, bar, ActualHeight) : WindowFit.KeepInside(top, bottom, bar, Top, ActualHeight);
        if (Math.Abs(y - Top) > 0.5) Top = y;
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(FillMonitors);

    /// <summary>„Główny” i podłączone monitory; wybrany, ale odłączony zostaje na liście, żeby wybór nie zniknął.</summary>
    private void FillMonitors()
    {
        bool was = loading;
        loading = true;
        var choices = new List<Choice> { new(Strings.Get("Monitor_Main"), "") };
        foreach (var m in Screens.All())
        {
            string text = Strings.Format("Monitor_Item", m.Number, m.Width, m.Height);
            choices.Add(new Choice(m.IsPrimary ? $"{text} · {Strings.Get("Monitor_Primary")}" : text, m.Id));
        }
        string selected = choices.FirstOrDefault(c => string.Equals(c.Value, current.Monitor, StringComparison.OrdinalIgnoreCase))?.Value ?? current.Monitor;
        if (choices.All(c => c.Value != selected)) choices.Add(new Choice(Strings.Get("Monitor_Disconnected"), selected));
        MonitorBox.SelectedValuePath = "Value";
        MonitorBox.ItemsSource = choices;
        MonitorBox.SelectedValue = selected;
        loading = was;
    }

    // ---------- eksport i import paska ----------

    private static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string FileFilter => Strings.Get("BarFile_Filter") + "|*" + BarFile.Extension;

    private void ExportBar()
    {
        SaveNow(); // suwak ruszony przed chwilą też ma trafić do pliku
        if (!store.TryLoadCurrent(out var s, attempts: 20)) { ShowBarFileNote(Strings.Get("BarFile_SettingsBusy")); return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = FileFilter, DefaultExt = BarFile.Extension, FileName = "App Bar" + BarFile.Extension };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, BarFile.Write(s, UserProfile));
            ShowBarFileNote(Strings.Format("BarFile_Exported", s.Items.Count, dialog.FileName));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowBarFileNote(Strings.Format("BarFile_WriteError", e.Message));
        }
    }

    private void ImportBar()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = FileFilter + "|" + Strings.Get("Edit_AllFiles") + "|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        AppSettings? imported;
        try
        {
            imported = BarFile.Read(File.ReadAllText(dialog.FileName), UserProfile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowBarFileNote(Strings.Format("BarFile_ReadError", e.Message));
            return;
        }
        if (imported is null) { ShowBarFileNote(Strings.Get("BarFile_NotBarFile")); return; }

        SaveNow();
        if (!store.TryLoadCurrent(out var before, attempts: 20)) { ShowBarFileNote(Strings.Get("BarFile_SettingsBusy")); return; }
        string question = Strings.Format("BarFile_Confirm", before.Items.Count, imported.Items.Count);
        if (MessageBox.Show(this, question, Title, MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        try
        {
            // dotychczasowy pasek w takim samym pliku – import tego pliku go przywraca
            string backup = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(store.FilePath))!, "before-import" + BarFile.Extension);
            AppSettings saved = store.UpdateWithRetry(f =>
            {
                File.WriteAllText(backup, BarFile.Write(f, UserProfile));
                return BarFile.Apply(f, imported);
            }, attempts: 20, delayMs: 50);
            ShowLoaded(saved);
            BarLink.SettingsChanged();
            ShowBarFileNote(Strings.Format("BarFile_Imported", saved.Items.Count, backup));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowBarFileNote(Strings.Get("BarFile_SettingsBusy"));
        }
    }

    private void ShowBarFileNote(string text)
    {
        BarFileNote.Text = text;
        BarFileNote.Visibility = Visibility.Visible;
    }

    // ---------- kolor akcentu ----------

    private void BuildPalette()
    {
        AddSwatch(null, Strings.Get("Settings_WindowsAccent"));
        foreach (uint c in Colors) AddSwatch(c, null);
    }

    private void AddSwatch(uint? argb, string? text)
    {
        var b = new Button
        {
            Style = (Style)FindResource("Swatch"),
            Margin = new Thickness(0, 0, 5, 5),
            Height = 24,
            MinWidth = text is null ? 24 : 0,
            Padding = text is null ? new Thickness(0) : new Thickness(10, 0, 10, 0),
            ToolTip = text ?? $"#{argb & 0xFFFFFF:X6}",
        };
        if (argb is uint c)
        {
            b.Background = new SolidColorBrush(Color.FromArgb(0xFF, (byte)(c >> 16), (byte)(c >> 8), (byte)c));
        }
        else
        {
            b.Content = text;
            b.SetResourceReference(Control.BackgroundProperty, "Brush.Surface");
        }
        b.Click += (_, _) =>
        {
            // wybór koloru przy zerowej sile nic by nie zmienił – podnieś ją, żeby było widać efekt
            var next = current with { AccentArgb = argb };
            if (next.AccentStrength == 0) { next = next with { AccentStrength = 0.5 }; loading = true; Strength.Value = 0.5; loading = false; }
            Change(next);
        };
        swatches.Add((b, argb));
        Palette.Children.Add(b);
    }

    // ---------- ogólne ----------

    private void LoadGeneral()
    {
        Updates.IsChecked = current.CheckForUpdates;
        Updates.Visibility = packaged ? Visibility.Collapsed : Visibility.Visible; // wersję ze Sklepu aktualizuje Sklep
        FillChoices();
    }

    /// <summary>Listy motywu i języka; po zmianie języka nazwy pozycji też się zmieniają.</summary>
    private void FillChoices()
    {
        bool was = loading;
        loading = true;
        ThemeBox.SelectedValuePath = LanguageBox.SelectedValuePath = FolderClickBox.SelectedValuePath = OpenWithBox.SelectedValuePath = "Value";
        FolderClickBox.ItemsSource = new[] { new Choice(Strings.Get("FolderClick_List"), ListValue), new Choice(Strings.Get("FolderClick_Explorer"), ExplorerValue) };
        FolderClickBox.SelectedValue = current.FolderList ? ListValue : ExplorerValue;
        OpenWithBox.ItemsSource = new[] { new Choice(Strings.Get("OpenWith_Edge"), EdgeValue), new Choice(Strings.Get("OpenWith_Hotkey"), HotkeyValue) };
        OpenWithBox.SelectedValue = current.OpenByHotkey ? HotkeyValue : EdgeValue;
        ThemeBox.ItemsSource = new[]
        {
            new Choice(Strings.Get("Theme_System"), ""),
            new Choice(Strings.Get("Theme_Light"), "light"),
            new Choice(Strings.Get("Theme_Dark"), "dark"),
        };
        ThemeBox.SelectedValue = current.Theme;
        LanguageBox.ItemsSource = new[] { new Choice(Strings.Get("Language_System"), "") }
            .Concat(Strings.SupportedLanguages.Select(code => new Choice(Strings.NativeName(code), code)))
            .ToArray();
        LanguageBox.SelectedValue = current.Language;
        FillMonitors();
        loading = was;
    }

    /// <summary>Pozycja listy: tekst do pokazania (ToString – szablon ComboBox.Flat pokazuje sam obiekt) i wartość do zapisu.</summary>
    private sealed record Choice(string Text, string Value)
    {
        public override string ToString() => Text;
    }

    private void OnCultureChanged(object? sender, EventArgs e)
    {
        FillChoices();
        ShowOpenWith();
        UpdateTexts();
        foreach (var (button, argb) in swatches)
            if (argb is null) button.Content = Strings.Get("Settings_WindowsAccent");
    }

    // ---------- autostart ----------

    private void LoadAutostart()
    {
        if (packaged)
        {
            startup = new PackagedStartupRegistration(DataFiles.StartupTaskId, Strings.Get);
        }
        else if (File.Exists(barExe))
        {
            startup = new RunKeyStartupRegistration(barExe, DataFiles.RunValueName, "", Strings.Get);
        }
        else
        {
            Autostart.IsEnabled = false;
            return;
        }
        Autostart.IsChecked = startup.IsEnabled;
    }

    private void SetAutostart(bool on)
    {
        if (startup is null) return;
        try
        {
            startup.SetEnabled(on);
            AutostartNote.Visibility = Visibility.Collapsed;
        }
        catch (InvalidOperationException e)
        {
            AutostartNote.Text = e.Message;
            AutostartNote.Visibility = Visibility.Visible;
        }
        Autostart.IsChecked = startup.IsEnabled;
    }
}
