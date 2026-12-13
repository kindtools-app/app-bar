using System.Net.Http;
using System.Diagnostics;
using System.Windows;
using AppBar.Core.Config;
using Kindtools.Common.Storage;
using Kindtools.Common.Updates;
using Kindtools.Common.Windows;

namespace AppBar.Settings;

/// <summary>Okno „O programie” z ręcznym sprawdzaniem aktualizacji i „Zainstaluj i uruchom ponownie” (tylko exe / przenośna).</summary>
internal static class Updates
{
    public static AboutWindow CreateAboutWindow(SettingsStore store, Window? owner = null)
    {
        bool packaged = PackageInfo.IsPackaged;
        bool portable = !packaged && DataLocation.ForCurrentProcess(DataFiles.Options, packaged).IsPortable;
        UpdateChecker? checker = null;
        HttpClient? http = null;
        if (!packaged)
        {
            http = UpdateChecker.CreateHttpClient("AppBar", DataFiles.AppVersion);
            var client = http;
            var source = ReleaseSource.GitHub(DataFiles.RepositoryName);
            checker = new UpdateChecker(source, ct => UpdateChecker.FetchLatestAsync(client, source, ct), new StoredUpdateState(store),
                DataFiles.AppVersion, DataFiles.ExeName);
        }
        var viewModel = new AboutViewModel(DataFiles.AppVersion, PackageInfo.EditionFor(portable), checker, null,
            checker is null ? null : (update, progress, ct) => InstallAsync(checker, update, progress, ct));
        var window = new AboutWindow(viewModel) { Owner = owner };
        if (owner is not null) window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.Closed += (_, _) => http?.Dispose();
        return window;
    }

    /// <summary>
    /// Pobranie i sprawdzenie nowego exe, potem: pasek się zamyka (żeby nowy mógł wystartować), exe zostaje podmienione,
    /// nowy pasek startuje z „--updated-from”, a to okno się zamyka. Każdy błąd przed podmianą zostawia stary pasek.
    /// </summary>
    private static async Task<UpdateInstallResult> InstallAsync(UpdateChecker checker, UpdateInfo update, IProgress<double> progress, CancellationToken ct)
    {
        if (Environment.ProcessPath is not { } exe) return new UpdateInstallResult(UpdateInstallError.NotAvailable);
        using var http = UpdateInstaller.CreateHttpClient("AppBar", DataFiles.AppVersion);
        var installer = new UpdateInstaller(update, checker.Source, exe, DataFiles.AppVersion, PackageInfo.IsPackaged, http);
        var result = await installer.DownloadAndVerifyAsync(progress, ct).ConfigureAwait(true);
        if (!result.Succeeded) return result;

        BarLink.CloseBar(TimeSpan.FromSeconds(10)); // pasek trzyma blokadę jednej kopii; nowy i tak poczeka na nią do 20 s
        result = installer.ApplyAndRestart();
        if (result.Succeeded) Application.Current.Shutdown();
        return result;
    }
}
