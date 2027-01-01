using System.Drawing;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.DirectWrite;

namespace AppBar.App.Graphics;

/// <summary>Jeden wiersz listy folderu.</summary>
internal readonly record struct ListRow(string Name, string When, IconBitmap? Icon, bool Selected);

/// <summary>Co narysować: tytuł, przycisk, wiersze przesunięte o <paramref name="Scroll"/> px i stopka.</summary>
internal sealed record ListView(string Title, string Button, bool ButtonHot, IReadOnlyList<ListRow> Rows, int FirstRow, int Scroll, int TotalRows,
    string? Message, string Footer);

/// <summary>Wymiary listy (px).</summary>
internal readonly record struct ListMetrics(float Scale, int Width, int RowCount)
{
    private int Px(float dip) => (int)MathF.Round(dip * Scale);
    public int Row => Px(34);
    public int Pad => Px(8);
    public int HeaderBottom => Px(50);
    public int RowsTop => HeaderBottom + Px(6);
    public int RowsBottom => RowsTop + Math.Max(1, RowCount) * Row;
    public int Height => RowsBottom + Px(40);
    public int ButtonHeight => Px(32);
}

internal static unsafe partial class TileRenderer
{
    /// <summary>Rysuje listę folderu od nowa. Zwraca prostokąt przycisku w nagłówku.</summary>
    public static Rectangle List(GfxDevice g, IDCompositionSurface* surf, in ListMetrics m, ListView v, (float R, float G, float B) glass)
    {
        float s = m.Scale;
        Rectangle button;
        var dc = g.BeginDraw(surf, out var ds, out var tgt);
        try
        {
            using (var bg = new Brush(g, glass.R, glass.G, glass.B, 0.95f)) Fill(dc, 0, 0, m.Width, m.Height, 16 * s, bg.Ptr);
            using (var edge = new Brush(g, 1, 1, 1, 0.12f)) Stroke(dc, 0.5f, 0.5f, m.Width - 1, m.Height - 1, 16 * s, edge.Ptr, 1);
            using var line = new Brush(g, 1, 1, 1, 0.14f);
            using var hot = new Brush(g, 1, 1, 1, 0.2f);
            using var soft = new Brush(g, 1, 1, 1, 0.12f);
            using var white = new Brush(g, 1, 1, 1, 1);
            using var grey = new Brush(g, 0.77f, 0.77f, 0.77f, 1);

            // przycisk najpierw: tytuł dostaje resztę miejsca
            float bw = Measure(g, v.Button, 13 * s) + 24 * s;
            button = new Rectangle((int)(m.Width - m.Pad - bw), m.Pad, (int)bw, m.ButtonHeight);
            Fill(dc, button.X, button.Y, button.Width, button.Height, 8 * s, v.ButtonHot ? hot.Ptr : soft.Ptr);
            Text(g, dc, v.Button, 13 * s, button.X + 12 * s, button.Y, button.Width, button.Height, white.Ptr);
            Text(g, dc, v.Title, 14 * s, 18 * s, button.Y, button.X - 26 * s, button.Height, white.Ptr, semibold: true);
            Line(dc, m.Pad, m.HeaderBottom, m.Width - m.Pad, line.Ptr);

            if (v.Message is { } message)
            {
                Text(g, dc, message, 14 * s, 18 * s, m.RowsTop, m.Width - 36 * s, m.Row, grey.Ptr);
            }
            else
            {
                var clip = new D2D_RECT_F { left = 0, top = m.RowsTop, right = m.Width, bottom = m.RowsBottom };
                dc->PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
                for (int i = 0; i < v.Rows.Count; i++)
                {
                    var row = v.Rows[i];
                    float y = m.RowsTop + (v.FirstRow + i) * m.Row - v.Scroll;
                    if (row.Selected) Fill(dc, m.Pad, y, m.Width - 2 * m.Pad, m.Row, 8 * s, hot.Ptr);
                    if (row.Icon is { } icon) DrawIcon(dc, icon, 18 * s, y + (m.Row - 20 * s) / 2, 20 * s);
                    float ww = Measure(g, row.When, 12 * s), wx = m.Width - 20 * s - ww;
                    Text(g, dc, row.When, 12 * s, wx, y, ww + 2, m.Row, grey.Ptr);
                    Text(g, dc, row.Name, 14 * s, 48 * s, y, wx - 60 * s, m.Row, white.Ptr);
                }
                dc->PopAxisAlignedClip();
                int all = v.TotalRows * m.Row, view = m.RowsBottom - m.RowsTop;
                if (all > view)
                {
                    float thumb = Math.Max(24 * s, view * (float)view / all);
                    Fill(dc, m.Width - 6 * s, m.RowsTop + (view - thumb) * v.Scroll / (all - view), 3 * s, thumb, 1.5f * s, hot.Ptr);
                }
            }

            Line(dc, m.Pad, m.RowsBottom + 6 * s, m.Width - m.Pad, line.Ptr);
            Text(g, dc, v.Footer, 12 * s, 18 * s, m.RowsBottom + 7 * s, m.Width - 36 * s, 26 * s, grey.Ptr);
        }
        finally
        {
            g.EndDraw(surf, ds, tgt);
        }
        return button;
    }

    private static void Line(ID2D1DeviceContext* dc, float x, float y, float right, ID2D1SolidColorBrush* br)
    {
        var rc = new D2D_RECT_F { left = x, top = MathF.Round(y), right = right, bottom = MathF.Round(y) + 1 };
        dc->FillRectangle(&rc, (ID2D1Brush*)br);
    }

    private static float Measure(GfxDevice g, string text, float fontPx)
    {
        var layout = CreateLayout(g, text, fontPx, 4000, 100, out var tm);
        layout->Release();
        return MathF.Ceiling(tm.widthIncludingTrailingWhitespace);
    }

    /// <summary>Jedna linia tekstu, wyśrodkowana w pionie; za długa kończy się wielokropkiem.</summary>
    private static void Text(GfxDevice g, ID2D1DeviceContext* dc, string text, float fontPx, float x, float y, float w, float h, ID2D1SolidColorBrush* br, bool semibold = false)
    {
        var layout = CreateLayout(g, text, fontPx, Math.Max(1, w), h, out _, semibold: semibold);
        IDWriteInlineObject* dots = null;
        try
        {
            layout->SetWordWrapping(DWRITE_WORD_WRAPPING.DWRITE_WORD_WRAPPING_NO_WRAP);
            layout->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT.DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
            g.DWrite->CreateEllipsisTrimmingSign((IDWriteTextFormat*)layout, &dots);
            var trimming = new DWRITE_TRIMMING { granularity = DWRITE_TRIMMING_GRANULARITY.DWRITE_TRIMMING_GRANULARITY_CHARACTER };
            layout->SetTrimming(&trimming, dots);
            dc->DrawTextLayout(new D2D_POINT_2F { x = x, y = y }, layout, (ID2D1Brush*)br, D2D1_DRAW_TEXT_OPTIONS.D2D1_DRAW_TEXT_OPTIONS_CLIP);
        }
        finally
        {
            if (dots != null) dots->Release();
            layout->Release();
        }
    }
}
