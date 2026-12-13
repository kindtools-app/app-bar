using AppBar.Core.Items;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;

namespace AppBar.App.Graphics;

/// <summary>Ikona w pamięci: BGRA z premnożoną alfą, wiersze od góry.</summary>
internal sealed record IconBitmap(int Width, int Height, byte[] BgraPremul);

internal static unsafe class IconLoader
{
    /// <summary>
    /// Ikona elementu powłoki (program, skrót, folder, <c>shell:AppsFolder\…</c>) w rozmiarze ≥ <paramref name="px"/>.
    /// Gdy podano własną ikonę (plik .ico/.png/.exe), ma pierwszeństwo. Zwraca null, gdy elementu nie ma.
    /// </summary>
    public static IconBitmap? Load(string parsingName, string? customIconPath, int px)
    {
        if (!string.IsNullOrEmpty(customIconPath))
        {
            // dla obrazów miniatura = sam obraz; dla .ico/.exe – ikona
            var custom = Get(customIconPath, px, SIIGBF.SIIGBF_BIGGERSIZEOK);
            if (custom != null) return custom;
        }
        // aplikacje ze Sklepu: Windows daje małe logo na kolorowym kwadracie – bierzemy plik logo z paczki
        if (PackageLogoFile(parsingName, px) is { } logo && Get(logo, px, SIIGBF.SIIGBF_BIGGERSIZEOK) is { } packaged)
            return packaged;
        return Get(parsingName, px, SIIGBF.SIIGBF_BIGGERSIZEOK | SIIGBF.SIIGBF_ICONONLY);
    }

    /// <summary>Pełna ścieżka najlepszego pliku logo paczki dla <c>shell:AppsFolder\…</c>, albo null (zwykły program, brak pliku).</summary>
    internal static string? PackageLogoFile(string parsingName, int px)
    {
        if (!parsingName.StartsWith(ShellNames.AppsFolderPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        IShellItem2* si = null;
        try
        {
            var iid = typeof(IShellItem2).GUID;
            fixed (char* p = parsingName)
            {
                if (PInvoke.SHCreateItemFromParsingName(p, null, &iid, (void**)&si).Failed) return null;
            }
            string? install = GetString(si, "System.AppUserModel.PackageInstallPath");
            string? logo = GetString(si, "System.Tile.SmallLogoPath");
            if (string.IsNullOrEmpty(install) || string.IsNullOrEmpty(logo) || Path.IsPathRooted(logo)) return null;

            string dir = Path.Combine(install, Path.GetDirectoryName(logo) ?? "");
            if (!Directory.Exists(dir)) return null;
            var names = Directory.EnumerateFiles(dir, Path.GetFileNameWithoutExtension(logo) + "*").Select(Path.GetFileName).OfType<string>();
            return PackageLogo.Pick(names, logo, px) is { } best ? Path.Combine(dir, best) : null;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (si != null) si->Release();
        }
    }

    private static string? GetString(IShellItem2* si, string propertyName)
    {
        if (PInvoke.PSGetPropertyKeyFromName(propertyName, out var key).Failed) return null;
        try
        {
            si->GetString(in key, out PWSTR value);
            try { return value.ToString(); }
            finally { PInvoke.CoTaskMemFree(value.Value); }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null; // właściwość nieustawiona
        }
    }

    private static IconBitmap? Get(string path, int px, SIIGBF flags)
    {
        IShellItemImageFactory* f = null;
        HBITMAP hbm = default;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            fixed (char* p = path)
            {
                if (PInvoke.SHCreateItemFromParsingName(p, null, &iid, (void**)&f).Failed) return null;
            }
            f->GetImage(new SIZE { cx = px, cy = px }, flags, &hbm);
            return Read(hbm);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        finally
        {
            if (!hbm.IsNull) PInvoke.DeleteObject((HGDIOBJ)hbm.Value);
            if (f != null) f->Release();
        }
    }

    private static IconBitmap? Read(HBITMAP hbm)
    {
        BITMAP info;
        if (PInvoke.GetObject((HGDIOBJ)hbm.Value, sizeof(BITMAP), &info) == 0) return null;
        int w = info.bmWidth, h = Math.Abs(info.bmHeight);
        if (w <= 0 || h <= 0) return null;

        var bmi = new BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = w;
        bmi.bmiHeader.biHeight = -h; // od góry
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0; // BI_RGB

        var data = new byte[w * h * 4];
        var hdc = PInvoke.CreateCompatibleDC(HDC.Null);
        try
        {
            fixed (byte* d = data)
            {
                if (PInvoke.GetDIBits(hdc, hbm, 0, (uint)h, d, &bmi, DIB_USAGE.DIB_RGB_COLORS) == 0) return null;
            }
        }
        finally
        {
            PInvoke.DeleteDC(hdc);
        }

        // obraz bez kanału alfa (same zera) – traktuj jako nieprzezroczysty
        bool anyAlpha = false;
        for (int i = 3; i < data.Length; i += 4) if (data[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha) for (int i = 3; i < data.Length; i += 4) data[i] = 255;

        return new IconBitmap(w, h, data);
    }
}
