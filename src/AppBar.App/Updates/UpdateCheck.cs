using System.Diagnostics;
using AppBar.App.Diagnostics;
using AppBar.Core.Config;
using Kindtools.Common.Updates;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace AppBar.App.Updates;

/// <summary>
/// Sprawdzanie aktualizacji (tylko wersja exe / przenośna). Pasek nie łączy się z siecią sam: raz na godzinę sprawdza
/// w pliku ustawień, czy minęła doba od ostatniego sprawdzenia, i wtedy uruchamia krótki proces
/// „AppBar.exe --check-updates”. Ten pyta GitHub (jedno anonimowe GET), zapisuje czas sprawdzenia i – gdy jest nowsza,
/// niepominięta wersja – daje znać paskowi komunikatem; pasek pokazuje dymek. Pamięć HTTP/TLS nie zostaje w pasku.
/// </summary>
internal static class UpdateCheck
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(2), Every = TimeSpan.FromHours(1);

    /// <summary>Timer paska: pierwsze sprawdzenie 2 min po starcie, potem co godzinę (sam odczyt pliku, bez sieci).</summary>
    public static Timer Schedule(string settingsPath) =>
        new(_ => StartIfDue(settingsPath), null, FirstCheck, Every);

    private static void StartIfDue(string settingsPath)
    {
        try
        {
            var store = new SettingsStore(settingsPath, TimeProvider.System);
            var checker = new UpdateChecker(DataFiles.RepositoryName, _ => Task.FromResult<string?>(null), new StoredUpdateState(store), DataFiles.AppVersion);
            if (!checker.IsDue() || Environment.ProcessPath is not { } exe) return;
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add(BarMessages.CheckUpdatesFlag);
            psi.ArgumentList.Add("--settings");
            psi.ArgumentList.Add(settingsPath);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception e)
        {
            Log.Error("sprawdzanie aktualizacji", e);
        }
    }

    /// <summary>Proces „--check-updates”: jedno sprawdzenie, wynik do logu, dymek przez pasek.</summary>
    public static int Run(string settingsPath, bool packaged)
    {
        if (packaged) return 0; // Sklep aktualizuje sam
        try
        {
            var store = new SettingsStore(settingsPath, TimeProvider.System);
            using var http = UpdateChecker.CreateHttpClient("AppBar", DataFiles.AppVersion);
            var source = ReleaseSource.GitHub(DataFiles.RepositoryName);
            var checker = new UpdateChecker(source, ct => UpdateChecker.FetchLatestAsync(http, source, ct), new StoredUpdateState(store),
                DataFiles.AppVersion, DataFiles.ExeName);
            if (!checker.IsDue()) return 0;
            var result = checker.CheckAsync().GetAwaiter().GetResult();
            Log.Info($"sprawdzenie aktualizacji: {result.Status}{(result.Update is { } u ? " " + UpdateChecker.Format(u.Version) : "")}");
            if (result is { Status: UpdateCheckStatus.UpdateAvailable, Update: { } update }) NotifyBar(update.Version);
        }
        catch (Exception e)
        {
            Log.Error("sprawdzanie aktualizacji", e);
        }
        return 0;
    }

    private static unsafe void NotifyBar(Version version)
    {
        HWND tray;
        fixed (char* cls = BarMessages.TrayClass) tray = PInvoke.FindWindow(cls, null);
        if (tray.IsNull) return;
        uint msg;
        fixed (char* name = BarMessages.UpdateAvailable) msg = PInvoke.RegisterWindowMessage(name);
        PInvoke.PostMessage(tray, msg, new WPARAM((nuint)BarMessages.PackVersion(version)), default);
    }
}
