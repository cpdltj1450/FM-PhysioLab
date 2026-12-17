using System.Drawing;
using System.Drawing.Drawing2D;

namespace FM27InjuryEditor;

/// <summary>
/// Front-view footballer drawn from smooth splines with shading, in a 200 x 256 unit box.
/// Body regions (for highlight and clicks) are the silhouette cut into bands.
/// </summary>
internal static class PlayerFigure
{
    public const float W = 200, H = 256;

    private static readonly Color SkinDark = Color.FromArgb(0xA8, 0x74, 0x56), SkinMid = Color.FromArgb(0xD2, 0x9E, 0x7C), SkinLight = Color.FromArgb(0xF0, 0xC6, 0xA6);
    private static readonly Color KitDark = Color.FromArgb(0x4B, 0x22, 0xA8), KitMid = Color.FromArgb(0x6E, 0x3A, 0xDB), KitLight = Color.FromArgb(0x93, 0x63, 0xF7);
    private static readonly Color ShortDark = Color.FromArgb(0x12, 0x15, 0x33), ShortMid = Color.FromArgb(0x20, 0x26, 0x52), ShortLight = Color.FromArgb(0x33, 0x3B, 0x72);
    private static readonly Color BootDark = Color.FromArgb(0x0E, 0x0E, 0x14), BootLight = Color.FromArgb(0x3A, 0x3A, 0x48);
    private static readonly Color HairDark = Color.FromArgb(0x17, 0x11, 0x12), HairLight = Color.FromArgb(0x3E, 0x2E, 0x2A);

    // ---- outlines: right half top→bottom, mirrored to make the closed shape ----
    private static readonly float[] BodyRight =
    {
        106, 40,  107, 49,  117, 54,  129, 58,  137, 65,  140, 77,  142, 93,  144, 107,  146, 121,  147, 133,
        150, 140,  150, 150,  145, 154,  140, 147,  138, 134,  135, 119,  132, 101,  128, 83,
        126, 99,  123, 114,  125, 128,  127, 145,  126, 162,  124, 178,  122, 190,  122, 201,  124, 213,
        121, 228,  117, 239,  120, 246,  118, 252,  105, 252,  105, 244,  106, 230,  105, 213,  104, 199,
        105, 186,  104, 170,  102, 153,
    };
    private static readonly float[] JerseyRight =
    {
        106, 45,  117, 52,  129, 57,  137, 64,  141, 75,  143, 88,  133, 90,  129, 82,
        126, 98,  124, 113,  126, 127,  113, 130,  102, 131,
    };
    private static readonly float[] ShortsRight =
    {
        102, 122,  114, 122,  125, 124,  128, 139,  131, 157,  118, 161,  105, 159,  102, 149,
    };
    private static readonly float[] SockRight = { 106, 205, 123, 205, 124, 214, 121, 229, 117, 239, 106, 239, 106, 228, 105, 214 };
    private static readonly float[] BootRight = { 105, 238, 118, 237, 121, 243, 123, 250, 119, 253, 104, 253, 103, 246 };
    private static readonly float[] Head = { 100, 7, 109, 9, 114, 17, 115, 27, 112, 36, 106, 42, 100, 44, 94, 42, 88, 36, 85, 27, 86, 17, 91, 9 };
    private static readonly float[] Hair = { 85, 23, 86, 13, 92, 6, 100, 4, 108, 6, 114, 13, 115, 23, 111, 16, 104, 13, 96, 13, 89, 16 };

    private static PointF[] Pts(float[] xy) { var p = new PointF[xy.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new PointF(xy[2 * i], xy[2 * i + 1]); return p; }
    private static PointF[] Mirror(PointF[] p) => p.Select(q => new PointF(W - q.X, q.Y)).ToArray();

    /// <summary>Right half plus its mirror (reversed) as one closed spline.</summary>
    private static GraphicsPath Sym(float[] right, float tension = 0.45f)
    {
        var r = Pts(right);
        var all = r.Concat(Mirror(r).Reverse()).ToArray();
        var p = new GraphicsPath(); p.AddClosedCurve(all, tension); return p;
    }
    private static GraphicsPath Closed(PointF[] pts, float tension = 0.45f) { var p = new GraphicsPath(); p.AddClosedCurve(pts, tension); return p; }

    private static readonly GraphicsPath Body = Sym(BodyRight);
    private static readonly GraphicsPath Jersey = Sym(JerseyRight, 0.4f);
    private static readonly GraphicsPath ShortsP = Sym(ShortsRight, 0.35f);
    private static readonly GraphicsPath SockR = Closed(Pts(SockRight)), SockL = Closed(Mirror(Pts(SockRight)));
    private static readonly GraphicsPath BootR = Closed(Pts(BootRight), 0.35f), BootL = Closed(Mirror(Pts(BootRight)), 0.35f);
    private static readonly GraphicsPath HeadP = Closed(Pts(Head), 0.5f);
    private static readonly GraphicsPath HairP = Closed(Pts(Hair), 0.5f);

    // ---- regions: silhouette cut into bands; arms (outside the torso) belong to the upper body ----
    private static readonly Region Silhouette = BuildSilhouette();
    private static Region BuildSilhouette()
    {
        var r = new Region(Body);
        foreach (var p in new[] { Jersey, ShortsP, SockR, SockL, BootR, BootL, HeadP, HairP }) r.Union(p);
        return r;
    }

    private static readonly Dictionary<int, Region> Regions = BuildRegions();
    private static Dictionary<int, Region> BuildRegions()
    {
        Region Cut(params RectangleF[] rects)
        {
            var mask = new Region(RectangleF.Empty);
            foreach (var r in rects) mask.Union(r);
            var res = Silhouette.Clone(); res.Intersect(mask); return res;
        }
        const float tx = 69, tw = 62; // torso / legs column
        return new Dictionary<int, Region>
        {
            [BodyRegions.HeadNeck] = Cut(new RectangleF(70, 0, 60, 51)),
            [BodyRegions.UpperArm] = Cut(new RectangleF(tx, 51, tw, 48), new RectangleF(0, 51, tx, 110), new RectangleF(tx + tw, 51, W - tx - tw, 110)),
            [BodyRegions.BackPelvis] = Cut(new RectangleF(tx, 99, tw, 45)),
            [BodyRegions.Thigh] = Cut(new RectangleF(tx, 144, tw, 40)),
            [BodyRegions.Knee] = Cut(new RectangleF(tx, 184, tw, 19)),
            [BodyRegions.LowerLegFoot] = Cut(new RectangleF(tx, 203, tw, 60)),
        };
    }

    public static int RegionAt(PointF unit)
    {
        foreach (var (id, r) in Regions) if (r.IsVisible(unit)) return id;
        return -1;
    }

    private static void Shade(Graphics g, GraphicsPath p, Color dark, Color mid, Color light, float edge = 0.14f)
    {
        var b = p.GetBounds(); b.Inflate(1, 1);
        using var br = new LinearGradientBrush(b, dark, dark, LinearGradientMode.Horizontal)
        {
            InterpolationColors = new ColorBlend { Colors = new[] { dark, mid, light, mid, dark }, Positions = new[] { 0f, edge, 0.42f, 1 - edge, 1f } },
        };
        g.FillPath(br, p);
    }

    private static void Outline(Graphics g, GraphicsPath p, int alpha = 110, float w = 0.9f)
    {
        using var pen = new Pen(Color.FromArgb(alpha, 8, 6, 20), w) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, p);
    }

    /// <summary>Draws the figure in unit coordinates (the caller sets the transform).</summary>
    public static void Draw(Graphics g, int selected, int hover)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // skin: body, then a soft top-light on the torso area
        Shade(g, Body, SkinDark, SkinMid, SkinLight, 0.2f);
        Outline(g, Body, 120);
        // knee caps and shin lines
        using (var kb = new SolidBrush(Color.FromArgb(55, 255, 235, 215)))
            foreach (float x in new[] { 113.5f, W - 113.5f }) g.FillEllipse(kb, x - 6, 186, 12, 13);
        using (var kl = new Pen(Color.FromArgb(70, 120, 70, 50), 0.9f))
            foreach (float x in new[] { 113.5f, W - 113.5f }) g.DrawArc(kl, x - 6.5f, 185, 13, 15, 20, 140);

        // shorts, jersey
        Shade(g, ShortsP, ShortDark, ShortMid, ShortLight);
        using (var sp = new Pen(Color.FromArgb(170, 255, 255, 255), 1.3f))
        {
            var st = g.Save(); g.SetClip(ShortsP, CombineMode.Intersect);
            foreach (float s in new[] { 1f, -1f }) g.DrawLine(sp, 100 + s * 23.5f, 123, 100 + s * 27.5f, 160); // side stripe
            g.Restore(st);
        }
        Outline(g, ShortsP);
        Shade(g, Jersey, KitDark, KitMid, KitLight);
        // jersey folds
        using (var fold = new Pen(Color.FromArgb(60, 30, 10, 80), 1.2f))
        {
            g.DrawBezier(fold, 84, 96, 88, 108, 87, 118, 85, 126);
            g.DrawBezier(fold, 116, 96, 112, 108, 113, 118, 115, 126);
        }
        // collar (V) and sleeve cuffs
        using (var trim = new Pen(Color.FromArgb(235, 255, 255, 255), 2.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLines(trim, new[] { new PointF(93.5f, 46.5f), new PointF(100, 57), new PointF(106.5f, 46.5f) });
            g.DrawLine(trim, 133.5f, 89, 142.5f, 87.5f);
            g.DrawLine(trim, W - 133.5f, 89, W - 142.5f, 87.5f);
        }
        Outline(g, Jersey);
        using (var num = new Font("Arial", 19, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            using (var sh = new SolidBrush(Color.FromArgb(90, 20, 0, 60))) g.DrawString("27", num, sh, new RectangleF(81, 70.5f, 40, 26), sf);
            g.DrawString("27", num, Brushes.White, new RectangleF(80, 69, 40, 26), sf);
        }
        using (var crest = new Pen(Color.FromArgb(220, 255, 255, 255), 0.9f)) g.DrawEllipse(crest, 110, 60, 6, 7);

        // socks with stripes, boots
        foreach (var sock in new[] { SockR, SockL })
        {
            Shade(g, sock, KitDark, KitMid, KitLight, 0.25f);
            var b = sock.GetBounds();
            using (var st = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
            {
                var save = g.Save(); g.SetClip(sock, CombineMode.Intersect);
                g.FillRectangle(st, b.X, 210, b.Width, 2.2f); g.FillRectangle(st, b.X, 214.5f, b.Width, 2.2f);
                g.Restore(save);
            }
            Outline(g, sock);
        }
        foreach (var boot in new[] { BootR, BootL })
        {
            Shade(g, boot, BootDark, BootLight, BootLight, 0.3f);
            Outline(g, boot, 160);
        }
        using (var sole = new Pen(Color.FromArgb(200, 139, 92, 246), 1.4f))
        {
            g.DrawLine(sole, 106, 251.5f, 119, 251.5f); g.DrawLine(sole, W - 106, 251.5f, W - 119, 251.5f);
        }

        // head: ears, face, hair, neck shadow
        using (var ear = new SolidBrush(SkinMid)) { g.FillEllipse(ear, 82.5f, 21, 5, 10); g.FillEllipse(ear, W - 87.5f, 21, 5, 10); }
        Shade(g, HeadP, SkinDark, SkinMid, SkinLight, 0.22f);
        Outline(g, HeadP, 110);
        Shade(g, HairP, HairDark, HairLight, HairLight, 0.3f);
        using (var neck = new SolidBrush(Color.FromArgb(55, 80, 40, 20))) g.FillEllipse(neck, 93, 41, 14, 6);

        // highlight of the hovered / selected region
        if (hover > 0 && hover != selected && Regions.TryGetValue(hover, out var hr))
            using (var b = new SolidBrush(Color.FromArgb(55, 200, 175, 255))) g.FillRegion(b, hr);
        if (selected == BodyRegions.Other)
            using (var b = new SolidBrush(Color.FromArgb(45, 190, 160, 255))) g.FillRegion(b, Silhouette);
        else if (Regions.TryGetValue(selected, out var sr))
        {
            using (var glow = new SolidBrush(Color.FromArgb(130, 160, 120, 255))) g.FillRegion(glow, sr);
            using (var shine = new SolidBrush(Color.FromArgb(60, 255, 255, 255))) g.FillRegion(shine, sr);
        }
    }
}
