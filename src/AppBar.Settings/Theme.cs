using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace AppBar.Settings;

/// <summary>
/// Paleta Kindtools (jak Quick Pair / Volume Leveler): jasna albo ciemna według motywu aplikacji w Windows, akcent z Windows.
/// Zasoby „Brush.*” podmieniane przy starcie i przy każdej zmianie motywu lub akcentu; pasek tytułu okna w tym samym motywie.
/// </summary>
internal static class Theme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

    private static readonly List<WeakReference<Window>> Windows = [];
    private static Application? app;
    private static bool? forcedLight;
    private static string mode = "";

    /// <summary>Paleta dla aplikacji; motyw z ustawień ("" = Windows, "light", "dark"), flaga --theme wygrywa (zrzuty, testy).</summary>
    public static void Attach(Application application, string? setting, string? forced = null)
    {
        app = application;
        forcedLight = forced switch { "light" => true, "dark" => false, _ => null };
        mode = setting ?? "";
        Apply(application.Resources);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
                application.Dispatcher.BeginInvoke(Refresh);
        };
    }

    /// <summary>Zmiana motywu w oknie ustawień – od razu, we wszystkich oknach.</summary>
    public static void Set(string? setting)
    {
        mode = setting ?? "";
        Refresh();
    }

    /// <summary>Pasek tytułu okna w motywie (ciemny / jasny), także po zmianie.</summary>
    public static void Register(Window window)
    {
        Windows.Add(new WeakReference<Window>(window));
        window.SourceInitialized += (_, _) => TitleBar(window);
    }

    private static void Refresh()
    {
        if (app is null) return;
        Apply(app.Resources);
        foreach (var w in Windows) if (w.TryGetTarget(out var window)) TitleBar(window);
    }

    private static bool IsLight()
    {
        if (forcedLight is bool f) return f;
        if (mode == "light") return true;
        if (mode == "dark") return false;
        return SystemLight();
    }

    private static bool SystemLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
    }

    private static void Apply(ResourceDictionary r)
    {
        void S(string k, Color c) => r[k] = new SolidColorBrush(c);
        if (SystemParameters.HighContrast)
        {
            S("Brush.Background", SystemColors.WindowColor); S("Brush.Surface", SystemColors.WindowColor);
            S("Brush.Hover", SystemColors.HighlightColor); S("Brush.Pressed", SystemColors.HighlightColor);
            S("Brush.Border", SystemColors.WindowTextColor); S("Brush.Text", SystemColors.WindowTextColor);
            S("Brush.TextSecondary", SystemColors.GrayTextColor); S("Brush.Separator", SystemColors.WindowTextColor);
            S("Brush.Track", SystemColors.GrayTextColor); S("Brush.Accent", SystemColors.HighlightColor);
            S("Brush.AccentText", SystemColors.HighlightTextColor); S("Brush.Error", SystemColors.WindowTextColor);
            S("Brush.Notice", SystemColors.InfoColor); S("Brush.NoticeText", SystemColors.InfoTextColor);
            return;
        }
        if (IsLight())
        {
            S("Brush.Background", Color.FromRgb(0xF3, 0xF3, 0xF3)); S("Brush.Surface", Colors.White);
            S("Brush.Hover", Color.FromArgb(0x0F, 0, 0, 0)); S("Brush.Pressed", Color.FromArgb(0x08, 0, 0, 0));
            S("Brush.Border", Color.FromRgb(0xD5, 0xD5, 0xD5)); S("Brush.Text", Color.FromRgb(0x1A, 0x1A, 0x1A));
            S("Brush.TextSecondary", Color.FromRgb(0x5C, 0x5C, 0x5C)); S("Brush.Separator", Color.FromArgb(0x1A, 0, 0, 0));
            S("Brush.Track", Color.FromArgb(0x72, 0, 0, 0)); S("Brush.Error", Color.FromRgb(0xC4, 0x2B, 0x1C));
            S("Brush.Notice", Color.FromRgb(0xE6, 0xE6, 0xE6)); S("Brush.NoticeText", Color.FromRgb(0x1A, 0x1A, 0x1A));
            S("Brush.Accent", Accent(4, Color.FromRgb(0x00, 0x5F, 0xB8))); // AccentDark1
            S("Brush.AccentText", Colors.White);
        }
        else
        {
            S("Brush.Background", Color.FromRgb(0x24, 0x24, 0x24)); S("Brush.Surface", Color.FromRgb(0x2E, 0x2E, 0x2E));
            S("Brush.Hover", Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)); S("Brush.Pressed", Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF));
            S("Brush.Border", Color.FromRgb(0x3C, 0x3C, 0x3C)); S("Brush.Text", Colors.White);
            S("Brush.TextSecondary", Color.FromRgb(0xC5, 0xC5, 0xC5)); S("Brush.Separator", Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
            S("Brush.Track", Color.FromArgb(0x8B, 0xFF, 0xFF, 0xFF)); S("Brush.Error", Color.FromRgb(0xFF, 0x99, 0xA4));
            S("Brush.Notice", Color.FromRgb(0x3A, 0x3A, 0x3A)); S("Brush.NoticeText", Colors.White);
            S("Brush.Accent", Accent(1, Color.FromRgb(0x60, 0xCD, 0xFF))); // AccentLight2
            S("Brush.AccentText", Colors.Black);
        }
    }

    /// <summary>
    /// Odcień akcentu Windows z <c>AccentPalette</c> (8 kolorów RGBA: Light3, Light2, Light1, akcent, Dark1, Dark2, Dark3, …);
    /// to te same odcienie, które Quick Pair bierze z UISettings.
    /// </summary>
    private static Color Accent(int index, Color fallback)
    {
        using var key = Registry.CurrentUser.OpenSubKey(AccentKey);
        if (key?.GetValue("AccentPalette") is byte[] p && p.Length >= (index + 1) * 4)
            return Color.FromRgb(p[index * 4], p[index * 4 + 1], p[index * 4 + 2]);
        return fallback;
    }

    private static void TitleBar(Window window)
    {
        nint hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0) return;
        int dark = IsLight() || SystemParameters.HighContrast ? 0 : 1;
        _ = DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
