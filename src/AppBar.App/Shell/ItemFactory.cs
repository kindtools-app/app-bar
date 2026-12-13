using System.Runtime.InteropServices;
using AppBar.App.Graphics;
using AppBar.Core.Config;
using AppBar.Core.Items;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;

namespace AppBar.App.Shell;

/// <summary>Nowa pozycja paska z elementu powłoki (ścieżka, skrót, <c>shell:AppsFolder\…</c>); null, gdy się nie nadaje.</summary>
internal static unsafe class ItemFactory
{
    private const string AppsFolderGuidPrefix = @"::{4234D49B-0245-4DF3-B780-3893943456E1}\";
    private const string AppsFolderPrefix = @"shell:AppsFolder\";
    private static readonly string[] HiddenExtensions = [".exe", ".lnk", ".url", ".appref-ms"];

    public static BarItem? Create(string parsingName, int iconPx)
    {
        string name = ShellNames.Normalize(parsingName, null);
        IShellItem* si = null;
        try
        {
            var iid = typeof(IShellItem).GUID;
            fixed (char* p = name)
            {
                if (PInvoke.SHCreateItemFromParsingName(p, null, &iid, (void**)&si).Failed) return null;
            }
            return Create(si, name, iconPx);
        }
        finally
        {
            if (si != null) si->Release();
        }
    }

    /// <summary>Z elementu powłoki (np. z przeciągania).</summary>
    public static BarItem? Create(IShellItem* si, int iconPx)
    {
        string? parsing = DisplayName(si, SIGDN.SIGDN_DESKTOPABSOLUTEPARSING);
        return parsing is null ? null : Create(si, ShellNames.Normalize(parsing, ParentName(si)), iconPx);
    }

    /// <summary>Nazwa folderu nadrzędnego (np. lista aplikacji dla ikon z paska zadań) albo null.</summary>
    private static string? ParentName(IShellItem* si)
    {
        IShellItem* parent = null;
        try
        {
            si->GetParent(&parent);
            return parent == null ? null : DisplayName(parent, SIGDN.SIGDN_DESKTOPABSOLUTEPARSING);
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            if (parent != null) parent->Release();
        }
    }

    private static BarItem? Create(IShellItem* si, string parsingName, int iconPx)
    {
        bool isFolder = IsFolder(si);
        string display = DisplayName(si, SIGDN.SIGDN_NORMALDISPLAY) ?? Path.GetFileName(parsingName);

        // skrót do folderu = folder (panel folderu w etapie 2 potrzebuje prawdziwej ścieżki)
        if (!isFolder && parsingName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
            ResolveLinkToFolder(parsingName) is { } target)
        {
            parsingName = target;
            isFolder = true;
        }

        var kind = ItemClassifier.Classify(parsingName, isFolder);
        if (kind is null) return null;

        foreach (var ext in HiddenExtensions)
            if (display.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) { display = display[..^ext.Length]; break; }
        // dokument: nazwa bez rozszerzenia (tylko prawdziwego – „Raport v1.2” bez widocznego rozszerzenia zostaje cały)
        string fileExt = Path.GetExtension(parsingName);
        if (kind == ItemKind.File && fileExt.Length > 1 && display.EndsWith(fileExt, StringComparison.OrdinalIgnoreCase))
            display = display[..^fileExt.Length];

        uint? top = null, bottom = null;
        if (IconLoader.Load(parsingName, null, iconPx) is { } icon)
            (top, bottom) = TileColor.Compute(icon.BgraPremul, icon.Width, icon.Height, icon.Width * 4);

        return new BarItem(BarItem.NewId(), kind.Value, parsingName, display, null, top, bottom);
    }

    private static string Normalize(string parsingName) =>
        parsingName.StartsWith(AppsFolderGuidPrefix, StringComparison.OrdinalIgnoreCase)
            ? AppsFolderPrefix + parsingName[AppsFolderGuidPrefix.Length..]
            : parsingName;

    private static bool IsFolder(IShellItem* si)
    {
        SFGAO_FLAGS attrs;
        try
        {
            si->GetAttributes(SFGAO_FLAGS.SFGAO_FOLDER | SFGAO_FLAGS.SFGAO_STREAM, &attrs);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
        // .zip ma FOLDER i STREAM – to plik, nie folder
        return (attrs & SFGAO_FLAGS.SFGAO_FOLDER) != 0 && (attrs & SFGAO_FLAGS.SFGAO_STREAM) == 0;
    }

    internal static string? DisplayName(IShellItem* si, SIGDN kind)
    {
        PWSTR s = default;
        try
        {
            si->GetDisplayName(kind, &s);
            return s.ToString();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        finally
        {
            if (s.Value != null) PInvoke.CoTaskMemFree(s.Value);
        }
    }

    /// <summary>Ścieżka folderu, na który wskazuje skrót, albo null.</summary>
    private static string? ResolveLinkToFolder(string lnkPath)
    {
        IShellLinkW* link = null;
        IPersistFile* file = null;
        ITEMIDLIST* pidl = null;
        IShellItem* target = null;
        try
        {
            var clsid = typeof(ShellLink).GUID;
            var iidLink = typeof(IShellLinkW).GUID;
            if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iidLink, (void**)&link).Failed) return null;
            var iidFile = typeof(IPersistFile).GUID;
            if (link->QueryInterface(&iidFile, (void**)&file).Failed) return null;
            fixed (char* p = lnkPath) file->Load(p, STGM.STGM_READ);
            link->GetIDList(&pidl);
            if (pidl == null) return null;
            var iidItem = typeof(IShellItem).GUID;
            if (PInvoke.SHCreateItemFromIDList(pidl, &iidItem, (void**)&target).Failed) return null;
            return IsFolder(target) ? DisplayName(target, SIGDN.SIGDN_DESKTOPABSOLUTEPARSING) : null;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        finally
        {
            if (target != null) target->Release();
            if (pidl != null) PInvoke.ILFree(pidl);
            if (file != null) file->Release();
            if (link != null) link->Release();
        }
    }
}
