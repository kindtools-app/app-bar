using AppBar.App.Diagnostics;
using AppBar.Core.Config;
using Kindtools.Common.Family;
using Kindtools.Common.Windows.Family;

namespace AppBar.App.Shell;

/// <summary>
/// Kindtools apps installed on this PC, for "Add tile". Found in the background (package list, running apps,
/// "Start with Windows" entries; nothing leaves the PC). A tile of an app is an ordinary program tile.
/// </summary>
internal sealed class KindtoolsApps
{
    private IReadOnlyList<InstalledKindtoolsApp> installed = [];
    private int running;

    /// <summary>Last result; empty until the first check ends (a fraction of a second after start).</summary>
    public IReadOnlyList<InstalledKindtoolsApp> Installed => Volatile.Read(ref installed);

    public void Refresh()
    {
        if (Interlocked.Exchange(ref running, 1) == 1) return;
        _ = Task.Run(() =>
        {
            try
            {
                Volatile.Write(ref installed, KindtoolsAppDetector.Detect(KindtoolsCatalog.Released, Log.Info));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                Log.Info("apki Kindtools: " + e.Message);
            }
            finally
            {
                Volatile.Write(ref running, 0);
            }
        });
    }

    public static BarItem NewItem(InstalledKindtoolsApp app) =>
        new(BarItem.NewId(), ItemKind.Program, app.LaunchTarget, app.App.Name);

    /// <summary>The app already has a tile: the same target, its exe anywhere, or its Store package.</summary>
    public static bool IsOnBar(IEnumerable<BarItem> items, InstalledKindtoolsApp app) =>
        items.Any(i => i.Kind == ItemKind.Program && (
            string.Equals(i.ParsingName, app.LaunchTarget, StringComparison.OrdinalIgnoreCase) ||
            i.ParsingName.EndsWith(@"\" + app.App.ExeName, StringComparison.OrdinalIgnoreCase) ||
            i.ParsingName.Contains("." + app.App.PackageName + "_", StringComparison.OrdinalIgnoreCase)));
}
