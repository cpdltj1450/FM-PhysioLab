using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace FM27InjuryEditor;

/// <summary>Colors, fonts and drawing helpers for the dark "medical settings" look.</summary>
internal static class Theme
{
    private static Color C(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    public static readonly Color Bg = C(0x131122);
    public static readonly Color Panel = C(0x1A182E);
    public static readonly Color FigureBg = C(0x151327);
    public static readonly Color TableHeader = C(0x24213F);
    public static readonly Color Border = C(0x34304F);
    public static readonly Color RowLine = C(0x2A2743);
    public static readonly Color RowHover = C(0x201D38);
    public static readonly Color RowSelected = C(0x252046);
    public static readonly Color Accent = C(0x8B5CF6);
    public static readonly Color AccentHi = C(0x9F78FF);
    public static readonly Color AccentDarkish = C(0x7444E0);
    public static readonly Color AccentText = C(0xB794FF);
    public static readonly Color AccentSoft = C(0x2E2360);
    public static readonly Color CardBg = C(0x1E1840);
    public static readonly Color CardBorder = C(0x6C46D9);
    public static readonly Color Text = C(0xF2EFFC);
    public static readonly Color Muted = C(0x9D97BC);
    public static readonly Color Faint = C(0x6A6589);
    public static readonly Color Track = C(0x3B375B);
    public static readonly Color Input = C(0x110F1F);
    public static readonly Color InputBorder = C(0x4A4570);
    public static readonly Color Down = C(0x4ADE80);
    public static readonly Color Base = C(0xB08CFF);
    public static readonly Color Up = C(0xF88A8A);
    public static readonly Color Warn = C(0xF5C26B);

    /// <summary>Green below 100 % (decrease), purple at 100 % (game default), red above (increase).</summary>
    public static Color ForValue(double pct) => pct < 99.995 ? Down : pct > 100.005 ? Up : Base;

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));

    public static Color Alpha(Color c, int a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static readonly Dictionary<(int, float, bool), Font> Fonts = new();

    /// <summary>Font sized in 96-dpi pixels, scaled to the given dpi.</summary>
    public static Font F(int dpi, float px, bool bold = false)
    {
        var k = (dpi, px, bold);
        if (!Fonts.TryGetValue(k, out var f))
            Fonts[k] = f = new Font("Malgun Gothic", px * dpi / 96f, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        return f;
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
        if (rad <= 0.5f) { p.AddRectangle(r); return p; }
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var p = Round(r, rad); using var b = new SolidBrush(c); g.FillPath(b, p);
    }

    public static void DrawRound(Graphics g, Color c, RectangleF r, float rad, float w = 1)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var p = Round(r, rad); using var pen = new Pen(c, w); g.DrawPath(pen, p);
    }

    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    private const TextFormatFlags Base1 = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;

    public static void Txt(Graphics g, string s, Font f, Color c, RectangleF r, TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter)
        => TextRenderer.DrawText(g, s, f, Rectangle.Round(r), c, flags | Base1);

    public static Size Measure(string s, Font f) =>
        TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

    // ---- window frame ----
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Dark Windows 11 title bar in the window's own colors (ignored on older Windows).</summary>
    public static void DarkTitleBar(Form f)
    {
        try
        {
            int one = 1; DwmSetWindowAttribute(f.Handle, 20, ref one, 4);               // immersive dark mode
            int cap = ColorTranslator.ToWin32(Bg); DwmSetWindowAttribute(f.Handle, 35, ref cap, 4);     // caption color
            int txt = ColorTranslator.ToWin32(Text); DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);   // caption text
            int brd = ColorTranslator.ToWin32(Border); DwmSetWindowAttribute(f.Handle, 34, ref brd, 4); // border
        }
        catch { /* not supported */ }
    }

    private static Icon? _icon;
    public static Icon AppIcon()
    {
        if (_icon != null) return _icon;
        using var bmp = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bmp))
        {
            Smooth(g);
            g.Clear(Color.Transparent);
            FillRound(g, C(0x221A46), new RectangleF(2, 2, 60, 60), 14);
            Glyph.Pulse(g, new RectangleF(10, 14, 44, 36), AccentHi, 5.5f);
        }
        _icon = Icon.FromHandle(bmp.GetHicon());
        return _icon;
    }
}

/// <summary>Small vector icons.</summary>
internal static class Glyph
{
    public static void Pulse(Graphics g, RectangleF r, Color c, float w)
    {
        PointF P(float x, float y) => new(r.X + x * r.Width, r.Y + y * r.Height);
        using var pen = new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, new[] { P(0, .55f), P(.28f, .55f), P(.4f, .1f), P(.56f, .95f), P(.68f, .45f), P(1, .45f) });
    }

    /// <summary>Counter-clockwise "restore" arrow.</summary>
    public static void Reset(Graphics g, PointF c, float r, Color col, float w)
    {
        using var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, c.X - r, c.Y - r, 2 * r, 2 * r, 250, 290);
        double a = 250 * Math.PI / 180;
        var p = new PointF(c.X + r * (float)Math.Cos(a), c.Y + r * (float)Math.Sin(a));
        var d = new PointF((float)Math.Sin(a), -(float)Math.Cos(a));       // counter-clockwise tangent
        var n = new PointF(-d.Y, d.X);
        float s = r * 0.6f;
        using var b = new SolidBrush(col);
        g.FillPolygon(b, new[]
        {
            new PointF(p.X + d.X * s * 0.9f, p.Y + d.Y * s * 0.9f),
            new PointF(p.X - d.X * s * 0.35f + n.X * s * 0.75f, p.Y - d.Y * s * 0.35f + n.Y * s * 0.75f),
            new PointF(p.X - d.X * s * 0.35f - n.X * s * 0.75f, p.Y - d.Y * s * 0.35f - n.Y * s * 0.75f),
        });
    }

    public static void Gear(Graphics g, PointF c, float r, Color col, float w)
    {
        const int teeth = 8;
        var pts = new List<PointF>();
        for (int k = 0; k < teeth; k++)
        {
            double a0 = k * 2 * Math.PI / teeth;
            foreach (var (da, rr) in new[] { (-0.36, 0.74), (-0.2, 1.0), (0.2, 1.0), (0.36, 0.74) })
                pts.Add(new PointF(c.X + r * (float)(rr * Math.Cos(a0 + da)), c.Y + r * (float)(rr * Math.Sin(a0 + da))));
        }
        using var pen = new Pen(col, w) { LineJoin = LineJoin.Round };
        g.DrawPolygon(pen, pts.ToArray());
        g.DrawEllipse(pen, c.X - r * 0.32f, c.Y - r * 0.32f, r * 0.64f, r * 0.64f);
    }

    public static void Search(Graphics g, PointF c, float r, Color col, float w)
    {
        using var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);
        g.DrawLine(pen, c.X + r * 0.72f, c.Y + r * 0.72f, c.X + r * 1.55f, c.Y + r * 1.55f);
    }

    public static void Chevron(Graphics g, PointF c, float s, Color col, float w, bool up)
    {
        using var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float k = up ? -1 : 1;
        g.DrawLines(pen, new[] { new PointF(c.X - s, c.Y - k * s / 2), new PointF(c.X, c.Y + k * s / 2), new PointF(c.X + s, c.Y - k * s / 2) });
    }

    public static void Check(Graphics g, RectangleF r, Color col, float w)
    {
        using var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[] { new PointF(r.X + r.Width * .22f, r.Y + r.Height * .52f), new PointF(r.X + r.Width * .43f, r.Y + r.Height * .72f), new PointF(r.X + r.Width * .78f, r.Y + r.Height * .3f) });
    }
}

/// <summary>Shared painting/maths for the 0–200 % sliders.</summary>
internal static class SliderPaint
{
    public const double VisualMax = 200;

    public static float XFor(double v, float x1, float x2) => x1 + (float)(Math.Clamp(v, 0, VisualMax) / VisualMax) * (x2 - x1);

    /// <summary>Slider position to a whole percent; snaps to 100 near the middle so the default is easy to hit.</summary>
    public static double ValueAt(float x, float x1, float x2)
    {
        double v = Math.Round(Math.Clamp((x - x1) / Math.Max(1, x2 - x1), 0, 1) * VisualMax);
        return Math.Abs(v - 100) <= 2 ? 100 : v;
    }

    public static void Draw(Graphics g, float x1, float x2, float y, double v, float s, bool hot, bool enabled = true)
    {
        float h = 6 * s;
        var col = enabled ? Theme.ForValue(v) : Theme.Faint;
        Theme.FillRound(g, Theme.Track, new RectangleF(x1, y - h / 2, x2 - x1, h), h / 2);
        float xv = XFor(v, x1, x2);
        if (xv - x1 > 0.5f) Theme.FillRound(g, col, new RectangleF(x1, y - h / 2, xv - x1, h), h / 2);
        float tr = (hot ? 10.5f : 9f) * s;
        using (var sh = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillEllipse(sh, xv - tr, y - tr + 1.5f * s, tr * 2, tr * 2);
        using (var b = new SolidBrush(enabled ? Color.FromArgb(0xF6, 0xF4, 0xFF) : Theme.Muted)) g.FillEllipse(b, xv - tr, y - tr, tr * 2, tr * 2);
        if (hot) using (var pen = new Pen(Theme.Alpha(col, 160), 2 * s)) g.DrawEllipse(pen, xv - tr - 2 * s, y - tr - 2 * s, tr * 2 + 4 * s, tr * 2 + 4 * s);
    }
}
