using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.App.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.UI.WindowsAndMessaging;

namespace AppBar.App.Bar;

/// <summary>
/// Małe okienko z unoszoną ikoną – jedzie za kursorem po całym ekranie w trakcie przesuwania (okno paska jest za niskie).
/// Zawsze na wierzchu, nie zabiera fokusu, nie łapie kliknięć. Poza przeciąganiem ukryte i bez żadnych obiektów DComp.
/// </summary>
internal sealed unsafe class DragIconWindow : IDisposable
{
    private const string ClassName = "AppBar.DragIcon";
    private const float Opacity = 0.85f;

    private HWND hwnd;
    private IDCompositionTarget* target;
    private IDCompositionVisual* visual;
    private IDCompositionEffectGroup* effect;
    private IDCompositionSurface* surface;
    private int width, height;
    private GfxDevice? gfx;

    public bool IsShown => surface != null;

    public DragIconWindow()
    {
        fixed (char* cls = ClassName)
        {
            var hinst = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = hinst,
                lpszClassName = cls,
            };
            PInvoke.RegisterClassEx(&wc);
            var ex = WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE |
                     WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP;
            hwnd = PInvoke.CreateWindowEx(ex, cls, (PCWSTR)null, WINDOW_STYLE.WS_POPUP, 0, 0, 1, 1, HWND.Null, HMENU.Null, hinst, null);
        }
    }

    /// <summary>Pokaż ikonę. Przejmuje <paramref name="content"/> (zwolni ją przy <see cref="Hide"/>).</summary>
    public void Show(GfxDevice g, IDCompositionSurface* content, int w, int h, PointF center)
    {
        Hide();
        surface = content;
        gfx = g;
        width = w;
        height = h;
        IDCompositionTarget* t;
        g.DComp->CreateTargetForHwnd(hwnd, true, &t);
        target = t;
        IDCompositionVisual* v;
        g.DComp->CreateVisual(&v);
        visual = v;
        // przy kurczeniu w lądowaniu: wygładzanie jak w kafelkach paska (domyślne „najbliższy piksel” gubi
        // rzędy pikseli – górna krawędź z połyskiem wyglądała na nadgryzioną)
        visual->SetBitmapInterpolationMode(DCOMPOSITION_BITMAP_INTERPOLATION_MODE.DCOMPOSITION_BITMAP_INTERPOLATION_MODE_LINEAR);
        IDCompositionEffectGroup* e;
        g.DComp->CreateEffectGroup(&e);
        effect = e;
        effect->SetOpacity(Opacity);
        visual->SetEffect((IDCompositionEffect*)effect);
        visual->SetContent((Windows.Win32.System.Com.IUnknown*)surface);
        target->SetRoot(visual);
        g.DComp->Commit();

        var (x, y) = TopLeft(center);
        PInvoke.SetWindowPos(hwnd, HWND.HWND_TOPMOST, x, y, width, height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
    }

    public void MoveCenterTo(PointF center)
    {
        if (!IsShown) return;
        var (x, y) = TopLeft(center);
        PInvoke.SetWindowPos(hwnd, HWND.Null, x, y, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);
    }

    /// <summary>
    /// Lądowanie: kopia kurczy się do rozmiaru kafelka w pasku (<paramref name="kx"/>, <paramref name="ky"/> względem
    /// środka) i nabiera pełnego krycia, żeby po jej zniknięciu kafelek w pasku wyglądał tak samo – bez skoku.
    /// </summary>
    public void SetLook(float kx, float ky, float opacity)
    {
        if (!IsShown || gfx is null) return;
        var m = new Windows.Win32.Graphics.Direct2D.Common.D2D_MATRIX_3X2_F
        {
            Anonymous = new() { m11 = kx, m22 = ky, dx = width / 2f * (1 - kx), dy = height / 2f * (1 - ky) },
        };
        visual->SetTransform(&m);
        effect->SetOpacity(Math.Clamp(opacity, 0, 1));
        gfx.DComp->Commit();
    }

    /// <summary>Krycie unoszonej kopii (w trakcie przeciągania).</summary>
    public const float LiftedOpacity = Opacity;

    /// <summary>Schowaj i zwolnij wszystko – w spoczynku okienko nie trzyma pamięci GPU.</summary>
    public void Hide()
    {
        if (!hwnd.IsNull) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_HIDE);
        if (visual != null) { visual->Release(); visual = null; }
        if (effect != null) { effect->Release(); effect = null; }
        if (target != null) { target->Release(); target = null; }
        if (surface != null) { surface->Release(); surface = null; }
        gfx = null;
    }

    private (int X, int Y) TopLeft(PointF center) =>
        ((int)Math.Round(center.X - width / 2f), (int)Math.Round(center.Y - height / 2f));

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static LRESULT WndProc(HWND h, uint msg, WPARAM w, LPARAM l)
    {
        const int MaNoActivate = 3, HtTransparent = -1;
        return msg switch
        {
            PInvoke.WM_MOUSEACTIVATE => (LRESULT)MaNoActivate,
            PInvoke.WM_NCHITTEST => (LRESULT)HtTransparent,
            _ => PInvoke.DefWindowProc(h, msg, w, l),
        };
    }

    public void Dispose()
    {
        Hide();
        if (!hwnd.IsNull) { PInvoke.DestroyWindow(hwnd); hwnd = HWND.Null; }
    }
}
