using System.IO;
using System.Windows;
using AppBar.Core.Config;
using AppBar.Core.Items;
using AppBar.Core.Localization;
using Microsoft.Win32;

namespace AppBar.Settings;

/// <summary>
/// Edycja jednej pozycji paska (prawy przycisk na ikonie → „Edytuj…”): nazwa, ikona, argumenty i „jako administrator”.
/// W odróżnieniu od okna ustawień zmiany idą do pliku dopiero po „Zapisz”.
/// </summary>
public partial class EditWindow : Window
{
    private readonly SettingsStore store;
    private readonly BarItem item;
    private string? iconPath;

    public EditWindow(SettingsStore store, BarItem item)
    {
        this.store = store;
        this.item = item;
        InitializeComponent();
        Theme.Register(this);

        HeaderName.Text = item.Label;
        HeaderPath.Text = item.ParsingName;
        HeaderPath.ToolTip = item.ParsingName;
        HeaderIcon.Source = ShellIcon.Get(item.ParsingName);

        NameBox.Text = item.Label;
        iconPath = item.CustomIconPath;
        ShowIcon();

        bool program = BarItem.CanTakeArguments(item.Kind, item.ParsingName);
        ProgramCard.Visibility = program ? Visibility.Visible : Visibility.Collapsed;
        ArgsBox.Text = item.Arguments ?? "";
        AdminBox.IsChecked = item.RunAsAdmin;

        IconPick.Click += (_, _) => PickIcon();
        IconDefault.Click += (_, _) => { iconPath = null; ShowIcon(); };
        SaveButton.Click += (_, _) => Save();
        // okno działa przez app.Run (nie ShowDialog), więc IsCancel samo go nie zamyka – także klawisz Esc
        CancelButton.Click += (_, _) => Close();
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    private void ShowIcon()
    {
        IconPreview.Source = ShellIcon.Get(iconPath ?? item.ParsingName);
        IconSource.Text = iconPath is null ? Strings.Get("Edit_IconFromItem") : Path.GetFileName(iconPath);
        IconSource.ToolTip = iconPath;
        IconDefault.IsEnabled = iconPath is not null;
    }

    private void PickIcon()
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.Get("Edit_IconPickTitle"),
            Filter = Strings.Get("Edit_IconFilter") + "|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.exe|" + Strings.Get("Edit_AllFiles") + "|*.*",
            CheckFileExists = true,
        };
        if (iconPath is not null && Path.GetDirectoryName(iconPath) is string dir && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        if (dialog.ShowDialog(this) == true)
        {
            iconPath = dialog.FileName;
            ShowIcon();
        }
    }

    private void Save()
    {
        try
        {
            store.UpdateWithRetry(
                f => SettingsMerge.WithItems(f, ItemEdits.Edit(f.Items, item.Id, NameBox.Text, iconPath, ArgsBox.Text, AdminBox.IsChecked == true)),
                attempts: 20, delayMs: 50);
            BarLink.SettingsChanged();
            Close();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorText.Text = Strings.Get("Edit_SaveError");
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
