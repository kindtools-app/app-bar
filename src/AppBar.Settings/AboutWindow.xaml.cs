using System.IO;
using System.Windows;
using System.Windows.Controls;
using AppBar.Core.Config;
using AppBar.Core.Localization;
using Kindtools.Common;
using Kindtools.Common.Windows;

namespace AppBar.Settings;

/// <summary>„O programie”: wersja, wydanie, aktualizacje (exe / przenośna), Ko-fi, linki, licencja i prywatność.</summary>
public partial class AboutWindow : Window
{
    private readonly AboutViewModel viewModel;

    internal AboutWindow(AboutViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        DataContext = viewModel;
        Theme.Register(this);
        Strings.CultureChanged += OnCultureChanged;
        Closed += (_, _) => Strings.CultureChanged -= OnCultureChanged;
        Loaded += async (_, _) => await viewModel.OtherApps.DetectAsync().ConfigureAwait(true);
    }

    private void OnOtherAppPage(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: OtherAppRow row }) Shell.Open(row.App.PageUrl);
    }

    private void OnCultureChanged(object? sender, EventArgs e) => viewModel.RefreshTexts();

    private void OnDownload(object sender, RoutedEventArgs e) =>
        Shell.Open(viewModel.AvailableUpdate?.PageUrl ?? KindtoolsLinks.Releases(DataFiles.RepositoryName));

    private void OnSupport(object sender, RoutedEventArgs e) => Shell.Open(KindtoolsLinks.Support);

    private void OnWebsite(object sender, RoutedEventArgs e) => Shell.Open(KindtoolsLinks.Website);

    private void OnIssues(object sender, RoutedEventArgs e) => Shell.Open(KindtoolsLinks.Issues(DataFiles.RepositoryName));

    private void OnLicense(object sender, RoutedEventArgs e) => ShowDocument("About_License", "LICENSE.txt");

    private void OnPrivacy(object sender, RoutedEventArgs e) => ShowDocument("About_Privacy", "PRIVACY.md");

    /// <summary>Licencja i polityka prywatności są w exe – do przeczytania bez internetu.</summary>
    private void ShowDocument(string titleKey, string resource)
    {
        string text;
        try
        {
            var info = Application.GetResourceStream(new Uri($"pack://application:,,,/AppBar.Settings;component/Assets/{resource}"));
            using var reader = new StreamReader(info.Stream);
            text = reader.ReadToEnd();
        }
        catch (IOException)
        {
            return;
        }

        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16),
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12.5,
        };
        box.SetResourceReference(BackgroundProperty, "Brush.Surface");
        box.SetResourceReference(ForegroundProperty, "Brush.Text");
        var window = new Window
        {
            Title = $"{Strings.Get(titleKey)} – App Bar",
            Width = 640,
            Height = 600,
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = box,
            Icon = Icon,
        };
        Theme.Register(window);
        window.Show();
    }
}
