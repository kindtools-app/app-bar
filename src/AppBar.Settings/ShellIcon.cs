using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AppBar.Settings;

/// <summary>Ikona pliku, folderu albo aplikacji (<c>shell:AppsFolder\…</c>) do podglądu w oknie edycji – przez powłokę.</summary>
internal static unsafe class ShellIcon
{
    private const uint ShgfiIcon = 0x100, ShgfiLargeIcon = 0x0, ShgfiPidl = 0x8;

    public static ImageSource? Get(string? parsingName)
    {
        if (string.IsNullOrWhiteSpace(parsingName)) return null;
        nint pidl = 0;
        try
        {
            if (SHParseDisplayName(parsingName, 0, out pidl, 0, out _) != 0 || pidl == 0) return null;
            var info = default(SHFILEINFOW);
            if (SHGetFileInfoW(pidl, 0, ref info, (uint)sizeof(SHFILEINFOW), ShgfiIcon | ShgfiLargeIcon | ShgfiPidl) == 0 || info.hIcon == 0)
                return null;
            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DestroyIcon(info.hIcon);
            }
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return null;
        }
        finally
        {
            if (pidl != 0) Marshal.FreeCoTaskMem(pidl);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public nint hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, nint bindCtx, out nint pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfoW(nint pidl, uint attributes, ref SHFILEINFOW info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);
}
