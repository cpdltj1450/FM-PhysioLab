using System.Drawing;

namespace FM27InjuryEditor;

/// <summary>Base for the custom-painted controls: double buffered, sizes in 96-dpi units via <see cref="S"/>.</summary>
internal abstract class DarkControl : Control
{
    protected DarkControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        ForeColor = Theme.Text;
    }

    protected float S(float v) => v * DeviceDpi / 96f;
    protected Font F(float px, bool bold = false) => Theme.F(DeviceDpi, px, bold);

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(BackColor);
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
}

internal enum ButtonStyle { Primary, Secondary, Ghost }

internal sealed class FlatButton : DarkControl
{
    public ButtonStyle Style = ButtonStyle.Secondary;
    public string IconName = "";   // "", "reset", "gear"
    private bool _hover, _down;

    public FlatButton() { Cursor = Cursors.Hand; TabStop = true; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        var r = new RectangleF(S(1), S(1), Width - S(2), Height - S(2));
        bool on = Enabled;
        switch (Style)
        {
            case ButtonStyle.Primary:
                var fill = !on ? Theme.Mix(Theme.Accent, BackColor, 0.6) : _down ? Theme.AccentDarkish : _hover ? Theme.AccentHi : Theme.Accent;
                Theme.FillRound(g, fill, r, S(8));
                break;
            case ButtonStyle.Secondary:
                if (_hover && on) Theme.FillRound(g, Theme.RowHover, r, S(8));
                Theme.DrawRound(g, on ? (_hover ? Theme.Muted : Theme.InputBorder) : Theme.Border, r, S(8), S(1.3f));
                break;
            default:
                if (_hover && on) Theme.FillRound(g, Theme.Alpha(Theme.Accent, 40), r, S(10));
                break;
        }
        var fg = !on ? Theme.Faint : Style == ButtonStyle.Primary ? Color.White : Theme.Text;
        var font = F(16, true);
        float iconW = IconName == "" || Text == "" ? 0 : S(26);
        var ts = Theme.Measure(Text, font);
        float x = (Width - ts.Width - iconW) / 2f;
        if (IconName != "")
        {
            var c = Text == "" ? new PointF(Width / 2f, Height / 2f) : new PointF(x + S(9), Height / 2f);
            if (IconName == "reset") Glyph.Reset(g, c, S(8), fg, S(2));
            else if (IconName == "gear") Glyph.Gear(g, c, S(15), _hover ? Theme.AccentHi : Theme.AccentText, S(2.2f));
        }
        if (Text != "") Theme.Txt(g, Text, font, fg, new RectangleF(x + iconW, 0, ts.Width + S(4), Height));
        if (Focused && ShowFocusCues) Theme.DrawRound(g, Theme.Alpha(Theme.AccentText, 140), new RectangleF(S(3), S(3), Width - S(6), Height - S(6)), S(6));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }
}

internal sealed class DarkCheck : DarkControl
{
    private bool _checked, _hover;
    public event Action? CheckedChanged;
    public bool Checked { get => _checked; set { if (_checked == value) return; _checked = value; Invalidate(); } }
    public float FontPx = 15;

    public DarkCheck() { Cursor = Cursors.Hand; TabStop = true; }

    public int PreferredWidth => (int)(S(32) + Theme.Measure(Text, F(FontPx)).Width + S(4));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        float b = S(20);
        var box = new RectangleF(S(1), (Height - b) / 2, b, b);
        if (_checked)
        {
            Theme.FillRound(g, _hover ? Theme.AccentHi : Theme.Accent, box, S(5));
            Glyph.Check(g, box, Color.White, S(2.2f));
        }
        else Theme.DrawRound(g, _hover ? Theme.Text : Theme.Muted, box, S(5), S(1.6f));
        Theme.Txt(g, Text, F(FontPx), Enabled ? Theme.Text : Theme.Faint, new RectangleF(b + S(11), 0, Width - b - S(11), Height));
        if (Focused && ShowFocusCues) Theme.DrawRound(g, Theme.Alpha(Theme.AccentText, 120), new RectangleF(0, 0, Width - 1, Height - 1), S(4));
    }

    private void Toggle() { _checked = !_checked; Invalidate(); CheckedChanged?.Invoke(); }
    protected override void OnClick(EventArgs e) { Focus(); Toggle(); base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { Toggle(); e.Handled = true; } base.OnKeyDown(e); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

/// <summary>Number box with up/down arrows. <see cref="ValueChanged"/> fires only for user edits.</summary>
internal sealed class NumBox : DarkControl
{
    private readonly TextBox _tb = new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Right, BackColor = Theme.Input, ForeColor = Theme.Text };
    private double _v;
    private int _hoverArrow; // -1 down, 1 up
    public double Min, Max = 100, Step = 1;
    public float FontPx = 20;
    public event Action? ValueChanged;

    public NumBox()
    {
        BackColor = Theme.Input;
        Controls.Add(_tb);
        _tb.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { Commit(); _tb.SelectAll(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { _tb.Text = Limits.Fmt(_v); _tb.SelectAll(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Up) { Commit(); Bump(e.Shift ? 10 : 1); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down) { Commit(); Bump(e.Shift ? -10 : -1); e.SuppressKeyPress = true; }
        };
        _tb.Leave += (_, _) => Commit();
        _tb.GotFocus += (_, _) => { Invalidate(); BeginInvoke(_tb.SelectAll); };
        _tb.LostFocus += (_, _) => Invalidate();
        _tb.MouseWheel += (_, e) => { Commit(); Bump(e.Delta > 0 ? 1 : -1); };
    }

    public double Value
    {
        get => _v;
        set { _v = Math.Clamp(value, Min, Max); if (!_tb.Focused || _tb.Text.Trim() == "") _tb.Text = Limits.Fmt(_v); else _tb.Text = Limits.Fmt(_v); Invalidate(); }
    }

    private void Bump(int steps)
    {
        double nv = Math.Clamp(Math.Round(_v / Step) * Step + steps * Step, Min, Max);
        if (nv == _v) return;
        Value = nv; _tb.SelectAll();
        ValueChanged?.Invoke();
    }

    private void Commit()
    {
        var p = Limits.ParsePct(_tb.Text);
        if (p == null) { _tb.Text = Limits.Fmt(_v); return; }
        double nv = Math.Clamp(Math.Round(p.Value, 2), Min, Max);
        _tb.Text = Limits.Fmt(nv);
        if (nv == _v) return;
        _v = nv; Invalidate();
        ValueChanged?.Invoke();
    }

    private float ArrowW => S(24);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _tb.Font = F(FontPx, true);
        int h = _tb.PreferredHeight;
        _tb.SetBounds((int)S(8), (Height - h) / 2 + 1, (int)(Width - S(8) - ArrowW - S(4)), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(S(1), S(1), Width - S(2), Height - S(2));
        Theme.FillRound(g, Theme.Input, r, S(7));
        Theme.DrawRound(g, _tb.Focused ? Theme.Accent : Theme.InputBorder, r, S(7), S(1.4f));
        float cx = Width - ArrowW / 2 - S(4);
        Glyph.Chevron(g, new PointF(cx, Height / 2f - S(6)), S(4.5f), _hoverArrow == 1 ? Theme.AccentText : Theme.Muted, S(1.8f), true);
        Glyph.Chevron(g, new PointF(cx, Height / 2f + S(6)), S(4.5f), _hoverArrow == -1 ? Theme.AccentText : Theme.Muted, S(1.8f), false);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = e.X >= Width - ArrowW - S(6) ? (e.Y < Height / 2 ? 1 : -1) : 0;
        Cursor = h != 0 ? Cursors.Hand : Cursors.IBeam;
        if (h != _hoverArrow) { _hoverArrow = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverArrow = 0; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (_hoverArrow != 0) { Commit(); Bump(_hoverArrow); }
        else _tb.Focus();
        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e) { Commit(); Bump(e.Delta > 0 ? 1 : -1); base.OnMouseWheel(e); }
}

internal sealed class SearchBox : DarkControl
{
    private readonly TextBox _tb = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Input, ForeColor = Theme.Text, PlaceholderText = "부상명 검색" };
    public event Action? QueryChanged;
    public string Query => _tb.Text.Trim();

    public SearchBox()
    {
        BackColor = Theme.Input; Cursor = Cursors.IBeam;
        Controls.Add(_tb);
        _tb.TextChanged += (_, _) => QueryChanged?.Invoke();
        _tb.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { _tb.Clear(); e.SuppressKeyPress = true; } };
        _tb.GotFocus += (_, _) => Invalidate();
        _tb.LostFocus += (_, _) => Invalidate();
    }

    public void FocusBox() { _tb.Focus(); _tb.SelectAll(); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _tb.Font = F(15);
        int h = _tb.PreferredHeight;
        _tb.SetBounds((int)S(44), (Height - h) / 2 + 1, (int)(Width - S(56)), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(S(1), S(1), Width - S(2), Height - S(2));
        Theme.FillRound(g, Theme.Input, r, S(8));
        Theme.DrawRound(g, _tb.Focused ? Theme.Accent : Theme.InputBorder, r, S(8), S(1.4f));
        Glyph.Search(g, new PointF(S(22), Height / 2f - S(1.5f)), S(7), Theme.Muted, S(2));
    }

    protected override void OnMouseDown(MouseEventArgs e) { _tb.Focus(); base.OnMouseDown(e); }
}

internal sealed class Segmented : DarkControl
{
    public string[] Items = Array.Empty<string>();
    private int _sel, _hover = -1;
    public event Action? SelectedChanged;
    public float FontPx = 14;
    public int Selected { get => _sel; set { if (_sel == value) return; _sel = value; Invalidate(); } }

    public Segmented() { Cursor = Cursors.Hand; TabStop = true; }

    private int At(int x) => Items.Length == 0 ? -1 : Math.Clamp((int)(x / (Width / (float)Items.Length)), 0, Items.Length - 1);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(S(1), S(1), Width - S(2), Height - S(2));
        Theme.FillRound(g, Theme.Input, r, S(8));
        Theme.DrawRound(g, Theme.InputBorder, r, S(8), S(1.2f));
        float w = (Width - S(6)) / Math.Max(1, Items.Length);
        for (int i = 0; i < Items.Length; i++)
        {
            var seg = new RectangleF(S(3) + i * w, S(3), w, Height - S(6));
            if (i == _sel) Theme.FillRound(g, Theme.Accent, seg, S(6));
            else if (i == _hover) Theme.FillRound(g, Theme.Alpha(Theme.Accent, 35), seg, S(6));
            var col = i == _sel ? Color.White : i == _hover ? Theme.Text : Theme.Muted;
            Theme.Txt(g, Items[i], F(FontPx, i == _sel), col, seg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (Focused && ShowFocusCues) Theme.DrawRound(g, Theme.Alpha(Theme.AccentText, 140), r, S(8), S(1.2f));
    }

    private void Pick(int i)
    {
        if (i < 0 || i >= Items.Length || i == _sel) return;
        _sel = i; Invalidate(); SelectedChanged?.Invoke();
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); Pick(At(e.X)); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) Pick(_sel - 1); else if (e.KeyCode == Keys.Right) Pick(_sel + 1);
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

/// <summary>Dropdown-looking button that opens a dark menu of choices.</summary>
internal sealed class DropButton : DarkControl
{
    private bool _hover, _open;
    public Func<IEnumerable<string>>? Choices;
    public event Action<string>? Picked;

    public DropButton() { Cursor = Cursors.Hand; TabStop = true; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        var r = new RectangleF(S(1), S(1), Width - S(2), Height - S(2));
        Theme.FillRound(g, _hover ? Theme.RowHover : Theme.Input, r, S(8));
        Theme.DrawRound(g, _open || Focused ? Theme.Accent : _hover ? Theme.Muted : Theme.InputBorder, r, S(8), S(1.4f));
        Theme.Txt(g, Text, F(16), Theme.Text, new RectangleF(S(16), 0, Width - S(50), Height));
        Glyph.Chevron(g, new PointF(Width - S(24), Height / 2f), S(6), Theme.Text, S(2), _open);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); Open(); base.OnMouseDown(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Enter or Keys.Space or Keys.Down) { Open(); e.Handled = true; } base.OnKeyDown(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    private void Open()
    {
        if (Choices == null) return;
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false, ShowCheckMargin = true, Font = F(15), BackColor = Theme.Panel, ForeColor = Theme.Text };
        foreach (var c in Choices())
        {
            var item = new ToolStripMenuItem(c) { Checked = c == Text, ForeColor = Theme.Text, Padding = new Padding(0, (int)S(5), 0, (int)S(5)) };
            item.Click += (_, _) => Picked?.Invoke(c);
            menu.Items.Add(item);
        }
        menu.MinimumSize = new Size(Width, 0);
        foreach (ToolStripItem i in menu.Items) i.AutoSize = true;
        menu.Closed += (_, _) => { _open = false; Invalidate(); BeginInvoke(menu.Dispose); };
        _open = true; Invalidate();
        menu.Show(this, new Point(0, Height + (int)S(4)));
    }
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new Colors()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Selected ? Color.White : Theme.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        var r = e.ImageRectangle; r.Inflate(-2, -2);
        Glyph.Check(g, r, Theme.AccentText, Math.Max(2f, r.Width / 7f));
    }

    private sealed class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Panel;
        public override Color MenuBorder => Theme.Border;
        public override Color MenuItemBorder => Theme.Accent;
        public override Color MenuItemSelected => Theme.AccentSoft;
        public override Color MenuItemSelectedGradientBegin => Theme.AccentSoft;
        public override Color MenuItemSelectedGradientEnd => Theme.AccentSoft;
        public override Color ImageMarginGradientBegin => Theme.Panel;
        public override Color ImageMarginGradientMiddle => Theme.Panel;
        public override Color ImageMarginGradientEnd => Theme.Panel;
        public override Color CheckBackground => Theme.Panel;
        public override Color CheckSelectedBackground => Theme.AccentSoft;
        public override Color CheckPressedBackground => Theme.AccentSoft;
        public override Color SeparatorDark => Theme.Border;
    }
}

/// <summary>The big 0–200 % slider with tick labels (global value).</summary>
internal sealed class PctSlider : DarkControl
{
    private double _v = 100;
    private bool _drag, _hover;
    /// <summary>(value, final): final is false while dragging.</summary>
    public event Action<double, bool>? ValueChanged;
    public double Value { get => _v; set { _v = value; Invalidate(); } }

    public PctSlider() { Cursor = Cursors.Hand; TabStop = true; }

    private float X1 => S(26);
    private float X2 => Width - S(26);
    private float TrackY => S(20);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        using (var tick = new Pen(Theme.Faint, S(1.4f)))
            foreach (var t in new[] { 0, 50, 100, 150, 200 })
            {
                float x = SliderPaint.XFor(t, X1, X2);
                g.DrawLine(tick, x, TrackY + S(9), x, TrackY + S(15));
                bool near = Math.Abs(Math.Min(_v, 200) - t) < 25;
                Theme.Txt(g, t + "%", F(14, near), near ? Theme.Text : Theme.Muted, new RectangleF(x - S(40), TrackY + S(17), S(80), S(22)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        SliderPaint.Draw(g, X1, X2, TrackY, _v, DeviceDpi / 96f, _hover || _drag || Focused, Enabled);
    }

    private void SetFromX(int x, bool final)
    {
        _v = SliderPaint.ValueAt(x, X1, X2); Invalidate();
        ValueChanged?.Invoke(_v, final);
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); _drag = true; Capture = true; SetFromX(e.X, false); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) SetFromX(e.X, false); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (_drag) { _drag = false; Capture = false; SetFromX(e.X, true); } base.OnMouseUp(e); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        int d = e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0;
        if (d != 0) { _v = Math.Max(0, Math.Round(_v) + d * (e.Shift ? 10 : 1)); Invalidate(); ValueChanged?.Invoke(_v, true); e.Handled = true; }
        base.OnKeyDown(e);
    }
}
