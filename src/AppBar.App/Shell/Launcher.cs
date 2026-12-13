using AppBar.App.Diagnostics;
using AppBar.Core.Config;
using AppBar.Core.Items;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Shell;

internal enum LaunchResult
{
    Ok,
    NotFound,
    Failed,
}

/// <summary>Uruchamia program (zawsze nowa kopia, z argumentami / jako administrator z okna edycji) albo otwiera folder w Eksploratorze – przez powłokę, z PIDL.</summary>
internal static unsafe class Launcher
{
    private const int ErrorCancelled = 1223;
    private const uint SeeMaskInvokeIdList = 0x0000000C, SeeMaskFlagNoUi = 0x00000400;

    public static LaunchResult Launch(BarItem item)
    {
        if (item.Kind == ItemKind.Separator) return LaunchResult.Ok;

        ITEMIDLIST* pidl = null;
        try
        {
            HRESULT hr;
            fixed (char* name = item.ParsingName)
            {
                hr = PInvoke.SHParseDisplayName(name, null, &pidl, 0, null);
            }
            if (hr.Failed)
            {
                Log.Info($"nie znaleziono {item.ParsingName}: 0x{hr.Value:X8}");
                return LaunchErrors.IsNotFound(hr.Value) ? LaunchResult.NotFound : LaunchResult.Failed;
            }

            // katalog roboczy = katalog programu (tylko .exe; skróty mają własny)
            string? dir = item.Kind == ItemKind.Program && item.ParsingName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(item.ParsingName)
                : null;

            // argumenty i „jako administrator” z okna edycji – tylko dla .exe i skrótów .lnk
            bool program = BarItem.CanTakeArguments(item.Kind, item.ParsingName);
            string? args = program ? item.Arguments : null;
            string? verb = program && item.RunAsAdmin ? "runas" : null;

            fixed (char* pdir = dir)
            fixed (char* pargs = args)
            fixed (char* pverb = verb)
            {
                var sei = new SHELLEXECUTEINFOW
                {
                    cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                    fMask = SeeMaskInvokeIdList | SeeMaskFlagNoUi,
                    lpIDList = pidl,
                    lpDirectory = pdir,
                    lpParameters = pargs,
                    lpVerb = pverb,
                    nShow = (int)SHOW_WINDOW_CMD.SW_SHOWNORMAL,
                };
                if (PInvoke.ShellExecuteEx(ref sei)) return LaunchResult.Ok;
            }

            int err = System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
            if (err == ErrorCancelled) return LaunchResult.Ok; // np. anulowane okno UAC
            Log.Info($"ShellExecuteEx {item.ParsingName}: błąd {err}");
            return LaunchErrors.IsNotFoundWin32(err) ? LaunchResult.NotFound : LaunchResult.Failed;
        }
        finally
        {
            if (pidl != null) PInvoke.ILFree(pidl);
        }
    }
}
