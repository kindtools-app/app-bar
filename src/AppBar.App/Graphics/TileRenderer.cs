using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dxgi;

namespace AppBar.App.Graphics;

/// <summary>Rysowanie powierzchni: kafelki, separator, tło paska (9-slice), etykieta. Każda powierzchnia rysowana raz.</summary>
internal static unsafe partial class TileRenderer
{
    /// <summary>Kafelek o boku <paramref name="tilePx"/> z marginesem <paramref name="padPx"/> na cień. Powierzchnia: (tile + 2·pad)².</summary>
    public static IDCompositionSurface* Tile(GfxDevice g, int tilePx, int padPx, uint topArgb, uint bottomArgb, IconBitmap? icon, bool missing, char glyph = '\0', bool dimmed = false)
    {
        int size = tilePx + 2 * padPx;
        var surf = g.CreateSurface(size, size);
        var dc = g.BeginDraw(surf, out var ds, out var tgt);
        try
        {
            float t = tilePx, p = padPx, r = t * 0.23f;
            // cień: kilka miękkich warstw przesuniętych w dół
            for (int k = 3; k >= 1; k--)
            {
                float grow = k * p / 4f;
                using var sh = new Brush(g, 0, 0, 0, 0.09f);
                Fill(dc, p - grow, p - grow + p / 3f, t + 2 * grow, t + 2 * grow, r + grow, sh.Ptr);
            }

            // gradient kafelka 145°
            var stops = stackalloc D2D1_GRADIENT_STOP[2];
            stops[0] = new D2D1_GRADIENT_STOP { position = 0, color = GfxDevice.Argb(missing ? 0xFF555555 : topArgb) };
            stops[1] = new D2D1_GRADIENT_STOP { position = 1, color = GfxDevice.Argb(missing ? 0xFF333333 : bottomArgb) };
            ID2D1GradientStopCollection* coll;
            dc->CreateGradientStopCollection(stops, 2, D2D1_GAMMA.D2D1_GAMMA_2_2, D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, &coll);
            float cx = p + t / 2, cy = p + t / 2, vx = 0.574f * t / 2, vy = 0.819f * t / 2;
            var lp = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES
            {
                startPoint = new D2D_POINT_2F { x = cx - vx, y = cy - vy },
                endPoint = new D2D_POINT_2F { x = cx + vx, y = cy + vy },
            };
            ID2D1LinearGradientBrush* lg;
            dc->CreateLinearGradientBrush(&lp, null, coll, &lg);
            Fill(dc, p, p, t, t, r, (ID2D1Brush*)lg);
            lg->Release();
            coll->Release();

            // połysk górnej krawędzi
            var clip = new D2D_RECT_F { left = p, top = p, right = p + t, bottom = p + Math.Max(2f, t * 0.12f) };
            dc->PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
            using (var hl = new Brush(g, 1, 1, 1, 0.3f)) Stroke(dc, p + 0.5f, p + 0.5f, t - 1, t - 1, r, hl.Ptr, 1f);
            dc->PopAxisAlignedClip();

            float iconSize = t * 0.68f, ix = p + (t - iconSize) / 2, iy = p + (t - iconSize) / 2;
            if (glyph != '\0')
            {
                // kafelek akcji: znak z czcionki ikon Windows (Segoe MDL2 Assets jest w Windows 10 i 11)
                DrawCenteredText(g, dc, glyph.ToString(), p, p, t, t, t * 0.42f, 1, 1, 1, dimmed ? 0.4f : 0.95f, IconFont);
            }
            else if (icon != null && !missing)
            {
                DrawIcon(dc, icon, ix, iy, iconSize);
            }
            else
            {
                DrawCenteredText(g, dc, "?", p, p, t, t, t * 0.5f, 1, 1, 1, 0.85f);
            }
        }
        finally
        {
            g.EndDraw(surf, ds, tgt);
        }
        return surf;
    }

    private static void DrawIcon(ID2D1DeviceContext* dc, IconBitmap icon, float x, float y, float size)
    {
        var bmp = CreateBitmap(dc, icon.BgraPremul, icon.Width, icon.Height);
        var dst = new D2D_RECT_F { left = x, top = y, right = x + size, bottom = y + size };
        dc->DrawBitmap((ID2D1Bitmap*)bmp, &dst, 1f, D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_HIGH_QUALITY_CUBIC, null, null);
        bmp->Release();
    }

    /// <summary>Bitmapa D2D z pikseli BGRA (premnożona alfa, wiersze od góry). Zwalnia wywołujący.</summary>
    private static ID2D1Bitmap1* CreateBitmap(ID2D1DeviceContext* dc, byte[] bgraPremul, int width, int height)
    {
        var bp = new D2D1_BITMAP_PROPERTIES1
        {
            pixelFormat = new D2D1_PIXEL_FORMAT { format = Windows.Win32.Graphics.Dxgi.Common.DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED },
            dpiX = 96,
            dpiY = 96,
        };
        ID2D1Bitmap1* bmp;
        fixed (byte* src = bgraPremul)
        {
            dc->CreateBitmap(new D2D_SIZE_U { width = (uint)width, height = (uint)height }, src, (uint)(width * 4), &bp, &bmp);
        }
        return bmp;
    }

    /// <summary>Pasek szumu szkła 1:1 (środek tła; boki mają szum wpieczony w <see cref="Background"/>).</summary>
    public static IDCompositionSurface* NoiseStrip(GfxDevice g, byte[] noise, int widthPx, int heightPx)
    {
        var surf = g.CreateSurface(widthPx, heightPx);
        var dc = g.BeginDraw(surf, out var ds, out var tgt);
        try
        {
            var bmp = CreateBitmap(dc, noise, widthPx, heightPx);
            var dst = new D2D_RECT_F { left = 0, top = 0, right = widthPx, bottom = heightPx };
            dc->DrawBitmap((ID2D1Bitmap*)bmp, &dst, 1f, D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_NEAREST_NEIGHBOR, null, null);
            bmp->Release();
        }
        finally
        {
            g.EndDraw(surf, ds, tgt);
        }
        return surf;
    }

    /// <summary>Separator: pionowa linia 1 px.</summary>
    public static IDCompositionSurface* Separator(GfxDevice g, int widthPx, int heightPx)
    {
        var surf = g.CreateSurface(widthPx, heightPx);
        var dc = g.BeginDraw(surf, out var ds, out var tgt);
        try
        {
            using var br = new Brush(g, 1, 1, 1, 0.2f);
            var rc = new D2D_RECT_F { left = (widthPx - 1) / 2f, top = 0, right = (widthPx + 1) / 2f, bottom = heightPx };
            dc->FillRectangle(&rc, (ID2D1Brush*)br.Ptr);
        }
        finally
        {
            g.EndDraw(surf, ds, tgt);
        }
        return surf;
    }

    /// <summary>Tło paska do 9-slice: szerokość 2·cap + 1 (środkowa kolumna jest rozciągana), wysokość paska.</summary>
    public static IDCompositionSurface* Background(GfxDevice g, int capPx, int heightPx, float radiusPx, (float R, float G, float B) color, float opacity, byte[] noise, int noiseWidth)
    {
        var surf = g.CreateSurface(2 * capPx + 1, heightPx);
        DrawBackground(g, surf, capPx, heightPx, radiusPx, color, opacity, noise, noiseWidth);
        return surf;
    }

    /// <summary>
    /// Przemalowanie istniejącej powierzchni tła (zmiana barwy/krycia szkła) – bez przebudowy drzewa, które na jedną
    /// klatkę zostawia okno bez treści (prześwit).
    /// </summary>
    public static void DrawBackground(GfxDevice g, IDCompositionSurface* surf, int capPx, int heightPx, float radiusPx, (float R, float G, float B) color, float opacity, byte[] noise, int noiseWidth)
    {
        int w = 2 * capPx + 1;
        var dc = g.BeginDraw(surf, out var ds, out var tgt);
        try
        {
            using (var fill = new Brush(g, color.R, color.G, color.B, opacity)) Fill(dc, 0, 0, w, heightPx, radiusPx, fill.Ptr);

            // szum tylko w bokach: środkowa kolumna jest rozciągana, jej szum daje osobny pasek NoiseStrip
            var nb = CreateBitmap(dc, noise, noiseWidth, heightPx);
            ID2D1BitmapBrush1* nbr;
            dc->CreateBitmapBrush((ID2D1Bitmap*)nb, (D2D1_BITMAP_BRUSH_PROPERTIES1*)null, null, &nbr);
            foreach (var (l, r) in new[] { (0f, (float)capPx), (capPx + 1f, (float)w) })
            {
                var clip = new D2D_RECT_F { left = l, top = 0, right = r, bottom = heightPx };
                dc->PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
                Fill(dc, 0, 0, w, heightPx, radiusPx, (ID2D1Brush*)nbr);
                dc->PopAxisAlignedClip();
            }
            nbr->Release();
            nb->Release();
            using var border = new Brush(g, 1, 1, 1, 0.16f);
            Stroke(dc, 0.5f, 0.5f, w - 1, heightPx - 1, radiusPx - 0.5f, border.Ptr, 1f);
        }
        finally
        {
            g.EndDraw(surf, ds, tgt);
        }
    }

    /// <summary>Etykieta: pigułka z tekstem. Zwraca powierzchnię i jej rozmiar w px.</summary>
    public static IDCompositionSurface* Label(GfxDevice g, string text, float scale, out int width, out int height)
    {
        float fontPx = 11.5f * scale, padX = 8 * scale, padY = 3 * scale, radius = 6 * scale;
        var layout = CreateLayout(g, text, fontPx, 2000, 200, out var tm);
        try
        {
            width = (int)Math.Ceiling(tm.widthIncludingTrailingWhitespace + 2 * padX);
            height = (int)Math.Ceiling(tm.height + 2 * padY);
            var surf = g.CreateSurface(width, height);
            var dc = g.BeginDraw(surf, out var ds, out var tgt);
            try
            {
                using (var bg = new Brush(g, 20 / 255f, 20 / 255f, 26 / 255f, 0.85f)) Fill(dc, 0, 0, width, height, radius, bg.Ptr);
                using var fg = new Brush(g, 1, 1, 1, 1);
                dc->DrawTextLayout(new D2D_POINT_2F { x = padX, y = padY }, layout, (ID2D1Brush*)fg.Ptr, D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NONE);
            }
            finally
            {
                g.EndDraw(surf, ds, tgt);
            }
            return surf;
        }
        finally
        {
            layout->Release();
        }
    }

    /// <summary>Napis na pustym pasku (bez tła). Zwraca powierzchnię i jej rozmiar w px.</summary>
    public static IDCompositionSurface* Hint(GfxDevice g, string text, float scale, out int width, out int height)
    {
        var layout = CreateLayout(g, text, 12.5f * scale, 2000, 200, out var tm);
        try
        {
            width = (int)Math.Ceiling(tm.widthIncludingTrailingWhitespace);
            height = (int)Math.Ceiling(tm.height);
            var surf = g.CreateSurface(width, height);
            var dc = g.BeginDraw(surf, out var ds, out var tgt);
            try
            {
                using var fg = new Brush(g, 1, 1, 1, 0.7f);
                dc->DrawTextLayout(new D2D_POINT_2F { x = 0, y = 0 }, layout, (ID2D1Brush*)fg.Ptr, D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NONE);
            }
            finally
            {
                g.EndDraw(surf, ds, tgt);
            }
            return surf;
        }
        finally
        {
            layout->Release();
        }
    }

    private const string IconFont = "Segoe MDL2 Assets";

    public static void DrawCenteredText(GfxDevice g, ID2D1DeviceContext* dc, string text, float x, float y, float w, float h, float fontPx, float r, float gg, float b, float a, string font = "Segoe UI")
    {
        var layout = CreateLayout(g, text, fontPx, w, h, out _, font);
        try
        {
            layout->SetTextAlignment(DWRITE_TEXT_ALIGNMENT.DWRITE_TEXT_ALIGNMENT_CENTER);
            layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT.DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            using var fg = new Brush(g, r, gg, b, a);
            dc->DrawTextLayout(new D2D_POINT_2F { x = x, y = y }, layout, (ID2D1Brush*)fg.Ptr, D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_NONE);
        }
        finally
        {
            layout->Release();
        }
    }

    private static IDWriteTextLayout* CreateLayout(GfxDevice g, string text, float fontPx, float maxW, float maxH, out DWRITE_TEXT_METRICS metrics, string font = "Segoe UI", bool semibold = false)
    {
        IDWriteTextFormat* fmt;
        fixed (char* family = font)
        fixed (char* locale = "pl-pl")
        {
            g.DWrite->CreateTextFormat(family, null, semibold ? DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_SEMI_BOLD : DWRITE_FONT_WEIGHT.DWRITE_FONT_WEIGHT_NORMAL, DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH.DWRITE_FONT_STRETCH_NORMAL, fontPx, locale, &fmt);
        }
        IDWriteTextLayout* layout;
        try
        {
            fixed (char* s = text)
            {
                g.DWrite->CreateTextLayout(s, (uint)text.Length, fmt, maxW, maxH, &layout);
            }
        }
        finally
        {
            fmt->Release();
        }
        DWRITE_TEXT_METRICS tm;
        layout->GetMetrics(&tm);
        metrics = tm;
        return layout;
    }

    private static void Fill(ID2D1DeviceContext* dc, float x, float y, float w, float h, float r, ID2D1Brush* br)
    {
        var rr = new D2D1_ROUNDED_RECT { rect = new D2D_RECT_F { left = x, top = y, right = x + w, bottom = y + h }, radiusX = r, radiusY = r };
        dc->FillRoundedRectangle(&rr, br);
    }

    private static void Fill(ID2D1DeviceContext* dc, float x, float y, float w, float h, float r, ID2D1SolidColorBrush* br) =>
        Fill(dc, x, y, w, h, r, (ID2D1Brush*)br);

    private static void Stroke(ID2D1DeviceContext* dc, float x, float y, float w, float h, float r, ID2D1SolidColorBrush* br, float width)
    {
        var rr = new D2D1_ROUNDED_RECT { rect = new D2D_RECT_F { left = x, top = y, right = x + w, bottom = y + h }, radiusX = r, radiusY = r };
        dc->DrawRoundedRectangle(&rr, (ID2D1Brush*)br, width, null);
    }

    /// <summary>Pędzel zwalniany przez using.</summary>
    private readonly ref struct Brush(GfxDevice g, float r, float gg, float b, float a)
    {
        public ID2D1SolidColorBrush* Ptr { get; } = g.Brush(r, gg, b, a);
        public void Dispose() => Ptr->Release();
    }
}
