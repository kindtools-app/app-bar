using System.Globalization;
using System.Windows;
using AppBar.Core.Config;
using AppBar.Core.Localization;
using Kindtools.Common.Windows;

namespace AppBar.Settings;

/// <summary>
/// Okna ustawień, edycji pozycji i „O programie”, uruchamiane z tego samego AppBar.exe co pasek (flagi
/// <see cref="BarMessages.SettingsWindowFlag"/>, <see cref="BarMessages.EditFlag"/>, <see cref="BarMessages.AboutFlag"/>).
/// Osobny proces – pamięć WPF nie obciąża paska i znika po zamknięciu okna.
/// </summary>
public static class SettingsEntry
{
    /// <summary>Czy argumenty proszą o okno zamiast paska.</summary>
    public static bool Wants(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(BarMessages.SettingsWindowFlag) || CommandLine.Value(args, BarMessages.EditFlag) is not null;
    }

    public static int Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        string path = CommandLine.Value(args, "--settings") ?? SettingsStore.DefaultPath;
        var store = new SettingsStore(path, TimeProvider.System);
        store.TryLoadCurrent(out var settings, attempts: 20); // zajęty plik: poczekaj do sekundy
        Strings.Culture = Strings.Resolve(settings.Language, CultureInfo.CurrentUICulture);

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/AppBar.Settings;component/Themes/Controls.xaml", UriKind.Absolute),
        });
        Theme.Attach(app, settings.Theme, CommandLine.Value(args, "--theme"));

        if (CommandLine.Value(args, BarMessages.EditFlag) is string editId)
        {
            // okno edycji jednej pozycji (menu paska → „Edytuj…”); bez blokady jednej kopii – nie koliduje z oknem ustawień
            var item = settings.Items.FirstOrDefault(i => i.Id == editId && i.Kind != ItemKind.Separator);
            return item is null ? 0 : app.Run(new EditWindow(store, item));
        }

        if (args.Contains(BarMessages.AboutFlag))
        {
            // „O programie” z menu w zasobniku albo z dymka o aktualizacji
            using var aboutLock = new Mutex(initiallyOwned: true, @"Local\AppBar.About", out bool firstAbout);
            if (!firstAbout) return 0;
            return app.Run(Updates.CreateAboutWindow(store));
        }

        using var single = new Mutex(initiallyOwned: true, @"Local\AppBar.Settings", out bool first);
        if (!first)
        {
            BarLink.BringToFront(); // druga kopia: pokaż pierwszą i zakończ
            return 0;
        }
        return app.Run(new MainWindow(store, PackageInfo.IsPackaged));
    }
}
