using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using AppBar.Core.Config;
using AppBar.Core.Localization;
using Kindtools.Common.Family;
using Kindtools.Common.Windows.Family;

namespace AppBar.Settings;

/// <summary>One row of "Other Kindtools apps" in the About window: icon, name, tagline, "Installed" or a website link.</summary>
public sealed partial class OtherAppRow(KindtoolsApp app, ImageSource? icon) : ObservableObject
{
    public KindtoolsApp App { get; } = app;

    public ImageSource? Icon { get; } = icon;

    public string Name => App.Name;

    public string Tagline => App.Tagline(Strings.Language);

    public string InstalledText => FamilyTexts.For(Strings.Language).Installed;

    public string LinkText => FamilyTexts.For(Strings.Language).SeeOnWebsite;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotInstalled))]
    private bool _installed;

    public bool NotInstalled => !Installed;

    public void RefreshTexts() => OnPropertyChanged(string.Empty);
}

/// <summary>The released Kindtools apps except App Bar itself. Built in, no network; "Installed" is checked locally.</summary>
public sealed class OtherApps
{
    public OtherApps()
    {
        Rows = KindtoolsCatalog.Others(DataFiles.RepositoryName).Select(a => new OtherAppRow(a, LoadIcon(a))).ToList();
    }

    public IReadOnlyList<OtherAppRow> Rows { get; }

    public bool Any => Rows.Count > 0;

    public string Header => FamilyTexts.For(Strings.Language).Header;

    /// <summary>Marks the installed apps; the check runs off the UI thread (package list) and never throws.</summary>
    public async Task DetectAsync()
    {
        IReadOnlyList<InstalledKindtoolsApp> found;
        try
        {
            found = await Task.Run(() => KindtoolsAppDetector.Detect(Rows.Select(r => r.App))).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return;
        }

        foreach (var row in Rows) row.Installed = found.Any(f => f.App.Id == row.App.Id);
    }

    public void RefreshTexts()
    {
        foreach (var row in Rows) row.RefreshTexts();
    }

    private static BitmapImage? LoadIcon(KindtoolsApp app)
    {
        using var stream = app.OpenIcon();
        if (stream is null) return null;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad; // the stream is closed right after
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
