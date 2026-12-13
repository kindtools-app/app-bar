using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AppBar.Core.Config;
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
    private AppSettings current;
    private bool loading = true, pending, previewOn;

    public MainWindow(SettingsStore store, bool packaged)
    {
        this.store = store;
        this.packaged = packaged;
        current = store.Load();
        InitializeComponent();
        Theme.Register(this);

        saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); SetPreview(false); };

        ShowValues();
        BuildPalette();
        LoadAutostart();
        LoadGeneral();
        UpdateTexts();
        Strings.CultureChanged += OnCultureChanged;
        // zmiany liczą się dopiero po narysowaniu okna: przy nakładaniu szablonów suwaki potrafią same zmienić wartość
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
        Closed += (_, _) => { Strings.CultureChanged -= OnCultureChanged; SetPreview(false); BarLink.Active(0); };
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
        var options = current;
        try
        {
            current = store.Update(f => SettingsMerge.WithOptions(f, options));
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
        var options = current;
        try
        {
            store.UpdateWithRetry(f => SettingsMerge.WithOptions(f, options), attempts: 20, delayMs: 50);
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

    private void ShowValues()
    {
        Scale.Value = current.MaxScale;
        Wave.Value = current.WaveRange;
        Reveal.Value = current.RevealDelayMs;
        HideDelay.Value = current.HideDelayMs;
        GlassOpacity.Value = current.GlassOpacity;
        Strength.Value = current.AccentStrength;
        Fullscreen.IsChecked = current.HideInFullscreen;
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
                ThemeBox.SelectedValuePath = LanguageBox.SelectedValuePath = "Value";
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
