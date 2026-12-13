using System.Diagnostics;
using AppBar.App.Diagnostics;
using AppBar.Core.Config;

namespace AppBar.App.Shell;

/// <summary>
/// Otwiera okno ustawień albo edycji pozycji: ten sam AppBar.exe z flagą, w osobnym procesie (pamięć WPF nie obciąża paska).
/// Gdy okno ustawień już jest otwarte, nowa kopia wyciąga je na wierzch i kończy się.
/// </summary>
internal static class SettingsLauncher
{
    /// <summary>False, gdy nie dało się uruchomić okna.</summary>
    public static bool Open(string settingsPath) => Start(settingsPath, BarMessages.SettingsWindowFlag);

    /// <summary>Okno edycji pozycji <paramref name="itemId"/> (nazwa, ikona, argumenty, administrator). False jak <see cref="Open"/>.</summary>
    public static bool OpenEdit(string settingsPath, string itemId) => Start(settingsPath, BarMessages.EditFlag, itemId);

    /// <summary>Okno „O programie” (wersja, aktualizacje, licencja).</summary>
    public static bool OpenAbout(string settingsPath) => Start(settingsPath, BarMessages.SettingsWindowFlag, BarMessages.AboutFlag);

    private static bool Start(string settingsPath, params string[] extra)
    {
        string? exe = Environment.ProcessPath;
        if (exe is null) return false;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (string a in extra) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add("--settings");
            psi.ArgumentList.Add(settingsPath);
            Process.Start(psi)?.Dispose();
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error("okno ustawień", e);
            return false;
        }
    }
}
