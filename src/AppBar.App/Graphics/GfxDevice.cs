using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;

namespace AppBar.App.Graphics;

/// <summary>
/// Urządzenia graficzne: D3D11 (sprzętowe albo WARP), D2D, DirectWrite i DirectComposition.
/// Utrata urządzenia (uśpienie, aktualizacja sterownika) jest wykrywana przez <see cref="IsLostError"/> / <see cref="CheckDeviceLost"/>.
/// </summary>
internal sealed unsafe class GfxDevice : IDisposable
{
    public ID3D11Device* D3D { get; private set; }
    public IDXGIDevice* Dxgi { get; private set; }
    public ID2D1Device* D2D { get; private set; }
    public ID2D1DeviceContext* Dc { get; private set; }
    public IDWriteFactory* DWrite { get; private set; }
    public IDCompositionDevice* DComp { get; private set; }

    /// <summary>Programowy renderer WARP zamiast karty (do porównań pamięci).</summary>
    public bool Warp { get; }

    public GfxDevice(bool warp)
    {
        Warp = warp;
        ID3D11Device* d3d;
        var levels = stackalloc D3D_FEATURE_LEVEL[] { D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_10_1, D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_10_0 };
        PInvoke.D3D11CreateDevice(null, warp ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE, HMODULE.Null,
            D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels, 3, PInvoke.D3D11_SDK_VERSION, &d3d, null, null).ThrowOnFailure();
        D3D = d3d;

        IDXGIDevice* dxgi;
        var iid = typeof(IDXGIDevice).GUID;
        d3d->QueryInterface(&iid, (void**)&dxgi).ThrowOnFailure();
        Dxgi = dxgi;

        ID2D1Device* d2d;
        PInvoke.D2D1CreateDevice(dxgi, null, &d2d).ThrowOnFailure();
        D2D = d2d;
        ID2D1DeviceContext* dc;
        d2d->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &dc);
        Dc = dc;

        IDWriteFactory* dw;
        var iidDw = typeof(IDWriteFactory).GUID;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &iidDw, (void**)&dw).ThrowOnFailure();
        DWrite = dw;

        IDCompositionDevice* dcomp;
        var iidDc = typeof(IDCompositionDevice).GUID;
        PInvoke.DCompositionCreateDevice(dxgi, &iidDc, (void**)&dcomp).ThrowOnFailure();
        DComp = dcomp;
    }

    public static bool IsLostError(int hr) =>
        hr == HRESULT.D2DERR_RECREATE_TARGET.Value || hr == HRESULT.DXGI_ERROR_DEVICE_REMOVED.Value || hr == HRESULT.DXGI_ERROR_DEVICE_RESET.Value;

    public static bool IsLost(Exception ex) => ex is COMException c && IsLostError(c.HResult);

    /// <summary>True, gdy urządzenie D3D zostało usunięte (trzeba odtworzyć wszystko).</summary>
    public bool CheckDeviceLost()
    {
        try
        {
            D3D->GetDeviceRemovedReason();
            return false;
        }
        catch (COMException)
        {
            return true;
        }
    }

    public IDCompositionSurface* CreateSurface(int width, int height)
    {
        IDCompositionSurface* s;
        DComp->CreateSurface((uint)Math.Max(1, width), (uint)Math.Max(1, height),
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED, &s);
        return s;
    }

    /// <summary>Rozpoczyna rysowanie po całej powierzchni; współrzędne rysowania od (0,0), wyczyszczone na przezroczysto.</summary>
    public ID2D1DeviceContext* BeginDraw(IDCompositionSurface* surface, out IDXGISurface* dxgiSurface, out ID2D1Bitmap1* target)
    {
        var iid = typeof(IDXGISurface).GUID;
        IDXGISurface* ds;
        System.Drawing.Point off;
        surface->BeginDraw(null, &iid, (void**)&ds, &off);
        var bp = new D2D1_BITMAP_PROPERTIES1
        {
            pixelFormat = new D2D1_PIXEL_FORMAT { format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED },
            dpiX = 96,
            dpiY = 96,
            bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
        };
        ID2D1Bitmap1* bmp;
        Dc->CreateBitmapFromDxgiSurface(ds, &bp, &bmp);
        Dc->SetTarget((ID2D1Image*)bmp);
        Dc->BeginDraw();
        var m = new D2D_MATRIX_3X2_F { Anonymous = new() { m11 = 1, m22 = 1, dx = off.X, dy = off.Y } };
        Dc->SetTransform(&m);
        var clear = default(D2D1_COLOR_F);
        Dc->Clear(&clear);
        dxgiSurface = ds;
        target = bmp;
        return Dc;
    }

    public void EndDraw(IDCompositionSurface* surface, IDXGISurface* dxgiSurface, ID2D1Bitmap1* target)
    {
        try
        {
            Dc->EndDraw(null, null);
        }
        finally
        {
            Dc->SetTarget(null);
            target->Release();
            dxgiSurface->Release();
            surface->EndDraw();
        }
    }

    public ID2D1SolidColorBrush* Brush(float r, float g, float b, float a)
    {
        var c = new D2D1_COLOR_F { r = r, g = g, b = b, a = a };
        ID2D1SolidColorBrush* br;
        Dc->CreateSolidColorBrush(&c, null, &br);
        return br;
    }

    public static D2D1_COLOR_F Argb(uint argb, float alpha = 1f) => new()
    {
        r = ((argb >> 16) & 255) / 255f,
        g = ((argb >> 8) & 255) / 255f,
        b = (argb & 255) / 255f,
        a = alpha,
    };

    public void Dispose()
    {
        if (DComp != null) { DComp->Release(); DComp = null; }
        if (DWrite != null) { DWrite->Release(); DWrite = null; }
        if (Dc != null) { Dc->Release(); Dc = null; }
        if (D2D != null) { D2D->Release(); D2D = null; }
        if (Dxgi != null) { Dxgi->Release(); Dxgi = null; }
        if (D3D != null) { D3D->Release(); D3D = null; }
    }
}
