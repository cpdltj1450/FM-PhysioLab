using System.Drawing;
using System.Drawing.Drawing2D;

namespace FM27InjuryEditor;

/// <summary>Left panel: a player figure (click a body part) and the list of body regions with injury counts.</summary>
internal sealed class BodyPanel : DarkControl
{
    private int _sel, _hoverItem = -1, _hoverPart = -1;
    public int[] Counts = new int[BodyRegions.Names.Length];
    public bool[] Changed = new bool[BodyRegions.Names.Length];
    public event Action? SelectedChanged;

    public int Selected { get => _sel; set { _sel = value; Invalidate(); } }

    public BodyPanel() { BackColor = Theme.Panel; }

    private float HeaderH => S(52);
    // On short windows the list rows shrink first, then the figure; below ~70 px the figure is left out.
    private float Avail => Height - HeaderH - S(10) - S(28);
    private float ItemH => Math.Clamp((Avail - S(150)) / BodyRegions.Names.Length, S(25), S(31));
    private bool ShowFigure => Avail - BodyRegions.Names.Length * ItemH >= S(70);
    private RectangleF FigureRect
    {
        get
        {
            float top = HeaderH + S(10);
            float h = ShowFigure ? Avail - BodyRegions.Names.Length * ItemH : -S(12);
            return new RectangleF(S(12), top, Width - S(24), h);
        }
    }
    private RectangleF ItemRect(int i) => new(S(10), FigureRect.Bottom + S(12) + i * ItemH, Width - S(20), ItemH - S(3));

    private Matrix FigureMatrix()
    {
        var fr = FigureRect;
        float sc = Math.Min((fr.Width - S(16)) / PlayerFigure.W, (fr.Height - S(14)) / PlayerFigure.H);
        var m = new Matrix();
        m.Translate(fr.X + (fr.Width - PlayerFigure.W * sc) / 2, fr.Y + (fr.Height - PlayerFigure.H * sc) / 2);
        m.Scale(sc, sc);
        return m;
    }

    private int PartRegionAt(Point p)
    {
        using var m = FigureMatrix();
        m.Invert();
        var pts = new[] { new PointF(p.X, p.Y) };
        m.TransformPoints(pts);
        return PlayerFigure.RegionAt(pts[0]);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Theme.Bg);
        var all = new RectangleF(S(0.5f), S(0.5f), Width - S(1.5f), Height - S(1.5f));
        Theme.FillRound(g, Theme.Panel, all, S(10));
        Theme.DrawRound(g, Theme.Border, all, S(10), S(1.2f));
        Theme.Txt(g, "신체 부위", F(20, true), Theme.Text, new RectangleF(S(20), 0, Width - S(40), HeaderH));
        using (var line = new Pen(Theme.Border, S(1))) g.DrawLine(line, S(1), HeaderH, Width - S(2), HeaderH);

        // figure area with a faint grid
        var fr = FigureRect;
        if (ShowFigure) PaintFigureArea(g, fr);
        PaintRegionList(g);
    }

    private void PaintFigureArea(Graphics g, RectangleF fr)
    {
        Theme.FillRound(g, Theme.FigureBg, fr, S(8));
        var oldClip = g.Clip;
        using (var clip = Theme.Round(fr, S(8))) g.SetClip(clip);
        using (var grid = new Pen(Color.FromArgb(22, 160, 150, 220), 1))
        {
            for (float x = fr.X + S(14); x < fr.Right; x += S(16)) g.DrawLine(grid, x, fr.Y, x, fr.Bottom);
            for (float y = fr.Y + S(10); y < fr.Bottom; y += S(16)) g.DrawLine(grid, fr.X, y, fr.Right, y);
        }
        using (var glow = new GraphicsPath())
        {
            glow.AddEllipse(fr.X + fr.Width * 0.15f, fr.Bottom - S(30), fr.Width * 0.7f, S(26));
            using var pb = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(70, 139, 92, 246), SurroundColors = new[] { Color.FromArgb(0, 139, 92, 246) } };
            g.FillPath(pb, glow);
        }
        DrawFigure(g);
        g.Clip = oldClip;
    }

    private void PaintRegionList(Graphics g)
    {
        for (int i = 0; i < BodyRegions.Names.Length; i++)
        {
            var r = ItemRect(i);
            bool sel = i == _sel, hov = i == _hoverItem || (_hoverPart == i && i != 0);
            if (sel) { Theme.FillRound(g, Theme.AccentSoft, r, S(6)); Theme.DrawRound(g, Theme.Alpha(Theme.Accent, 200), r, S(6), S(1.2f)); }
            else if (hov) Theme.FillRound(g, Theme.RowHover, r, S(6));
            float dot = S(5);
            using (var b = new SolidBrush(sel ? Theme.AccentHi : Theme.Faint)) g.FillEllipse(b, r.X + S(14) - dot, r.Y + r.Height / 2 - dot, dot * 2, dot * 2);
            var font = F(15, sel);
            var name = BodyRegions.Names[i];
            Theme.Txt(g, name, font, sel ? Theme.Text : Theme.Mix(Theme.Text, Theme.Muted, 0.25), new RectangleF(r.X + S(30), r.Y, r.Width - S(80), r.Height));
            if (Changed[i])
            {
                float nx = r.X + S(30) + Theme.Measure(name, font).Width + S(8);
                using var b = new SolidBrush(Theme.AccentText);
                g.FillEllipse(b, nx, r.Y + r.Height / 2 - S(3), S(6), S(6));
            }
            Theme.Txt(g, Counts[i].ToString(), F(15, sel), sel ? Theme.Text : Theme.Muted, new RectangleF(r.Right - S(60), r.Y, S(48), r.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    private void DrawFigure(Graphics g)
    {
        var state = g.Save();
        using (var m = FigureMatrix()) g.MultiplyTransform(m);
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        PlayerFigure.Draw(g, _sel, _hoverPart);
        g.Restore(state);
    }
    private void Select(int i)
    {
        if (i < 0) return;
        if (i == _sel && i != BodyRegions.All) i = BodyRegions.All; // clicking the selected part again shows everything
        _sel = i; Invalidate();
        SelectedChanged?.Invoke();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int item = -1;
        for (int i = 0; i < BodyRegions.Names.Length; i++) if (ItemRect(i).Contains(e.Location)) item = i;
        int part = FigureRect.Contains(e.Location) ? PartRegionAt(e.Location) : -1;
        if (item != _hoverItem || part != _hoverPart) { _hoverItem = item; _hoverPart = part; Invalidate(); }
        Cursor = item >= 0 || part >= 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverItem = _hoverPart = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (_hoverItem >= 0) { _sel = -1; Select(_hoverItem); }
        else if (_hoverPart >= 0) Select(_hoverPart);
        base.OnMouseDown(e);
    }
}
