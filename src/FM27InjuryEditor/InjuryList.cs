using System.Drawing;

namespace FM27InjuryEditor;

internal interface IListHost
{
    bool DurationMode { get; }
    bool AdjustEnabled { get; }
    /// <summary>key ≥ 0: injury id; key &lt; 0: whole category -key (1 short, 2 medium, 3 long).</summary>
    double OwnValue(int key);
    void SetOwnValue(int key, double pct, bool final);
    string SubText(Injury i);
    string GroupTitle(int cat);
    string GroupSub(int cat);
}

/// <summary>The injury table: name, slider, percent badge (click to type) and restore button per row.</summary>
internal sealed class InjuryList : DarkControl
{
    public IListHost? Host;
    private List<Injury> _items = new();
    private int _groupCat;
    private int _scroll;
    private int? _selKey;
    private int _hoverRow = -1; private string _hoverPart = "";
    private int _dragKey = int.MinValue; private bool _dragScroll; private int _dragScrollStart, _dragMouseStart;
    private readonly TextBox _edit = new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, BackColor = Theme.Input, ForeColor = Theme.Text, Visible = false };
    private int _editKey = int.MinValue;
    private readonly ToolTip _tip = new() { OwnerDraw = true, InitialDelay = 500, ReshowDelay = 200 };
    private string _tipText = "";
    public string EmptyText = "";

    public InjuryList()
    {
        BackColor = Theme.Panel; TabStop = true;
        Controls.Add(_edit);
        _edit.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { CommitEdit(); Focus(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { CancelEdit(); Focus(); e.SuppressKeyPress = true; }
            else if (e.KeyCode is Keys.Up or Keys.Down) { int k = _editKey; CommitEdit(); MoveSel(k, e.KeyCode == Keys.Down ? 1 : -1); BeginEditKey(_selKey); e.SuppressKeyPress = true; }
        };
        _edit.Leave += (_, _) => CommitEdit();
        _tip.Draw += (_, e) =>
        {
            e.Graphics.Clear(Theme.TableHeader);
            using (var p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, F(13), new Rectangle(0, 0, e.Bounds.Width, e.Bounds.Height), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        _tip.Popup += (_, e) => { var s = Theme.Measure(_tipText, F(13)); e.ToolTipSize = new Size(s.Width + (int)S(20), s.Height + (int)S(12)); };
    }

    public void SetItems(List<Injury> items, int groupCat)
    {
        if (_edit.Visible) CommitEdit();
        _items = items; _groupCat = groupCat;
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        Invalidate();
    }

    public void ScrollToTop() { _scroll = 0; Invalidate(); }

    // ---- geometry ----
    private int HeaderH => (int)S(44);
    private int RowH => (int)S(58);
    private int RowCount => _items.Count + (_groupCat > 0 ? 1 : 0);
    private int KeyAt(int row) => _groupCat > 0 ? (row == 0 ? -_groupCat : _items[row - 1].Id) : _items[row].Id;
    private Injury? InjAt(int row) => _groupCat > 0 ? (row == 0 ? null : _items[row - 1]) : _items[row];
    private int RowOfKey(int key) { for (int r = 0; r < RowCount; r++) if (KeyAt(r) == key) return r; return -1; }
    private int ViewH => Height - HeaderH - 2;
    private int MaxScroll => Math.Max(0, RowCount * RowH - ViewH);
    private int RowTop(int row) => HeaderH + row * RowH - _scroll;
    private int RowAtY(int y) { if (y < HeaderH) return -1; int r = (y - HeaderH + _scroll) / RowH; return r >= 0 && r < RowCount ? r : -1; }

    private float ScrollW => S(12);
    private float ResetW => S(76);
    private float BadgeW => S(104);
    private float ResetX => Width - ScrollW - ResetW;
    private float BadgeX => ResetX - S(26) - BadgeW;
    private float SliderX1 => Math.Max(S(230), (Width - ScrollW) * 0.31f);
    private float SliderX2 => BadgeX - S(48);
    private RectangleF BadgeRect(int top) => new(BadgeX, top + (RowH - S(38)) / 2f, BadgeW, S(38));
    private PointF ResetCenter(int top) => new(ResetX + ResetW / 2, top + RowH / 2f);

    private string PartAt(int row, Point p)
    {
        if (row < 0) return "";
        int top = RowTop(row);
        if (p.X >= SliderX1 - S(14) && p.X <= SliderX2 + S(14) && Math.Abs(p.Y - (top + RowH / 2f)) <= S(16)) return "slider";
        var b = BadgeRect(top); b.Inflate(S(4), S(4));
        if (b.Contains(p)) return "badge";
        var c = ResetCenter(top);
        if (Math.Abs(p.X - c.X) <= S(20) && Math.Abs(p.Y - c.Y) <= S(20)) return "reset";
        return "row";
    }

    private RectangleF ScrollThumb()
    {
        if (MaxScroll <= 0) return RectangleF.Empty;
        float track = ViewH - S(8);
        float th = Math.Max(S(36), track * ViewH / (RowCount * RowH));
        float y = HeaderH + S(4) + (track - th) * _scroll / MaxScroll;
        return new RectangleF(Width - ScrollW + S(2), y, S(6), th);
    }

    // ---- painting ----
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        var outer = new RectangleF(S(0.5f), S(0.5f), Width - S(1.5f), Height - S(1.5f));
        using var outerPath = Theme.Round(outer, S(8));
        using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, outerPath);
        var saved = g.Save();
        g.SetClip(outerPath);

        bool dur = Host?.DurationMode ?? false;
        bool enabled = Host?.AdjustEnabled ?? true;
        float s = DeviceDpi / 96f;

        // rows
        var oldClip = g.Clip;
        g.SetClip(new RectangleF(0, HeaderH, Width, Height - HeaderH), System.Drawing.Drawing2D.CombineMode.Intersect);
        int first = Math.Max(0, _scroll / RowH), last = Math.Min(RowCount - 1, (_scroll + ViewH) / RowH + 1);
        using var linePen = new Pen(Theme.RowLine, S(1));
        for (int row = first; row <= last; row++)
        {
            int top = RowTop(row);
            int key = KeyAt(row);
            var inj = InjAt(row);
            bool group = inj == null;
            bool sel = _selKey == key, hov = _hoverRow == row;
            var rr = new RectangleF(0, top, Width - ScrollW, RowH);
            if (group) { using var b = new SolidBrush(Theme.Mix(Theme.Panel, Theme.AccentSoft, 0.85)); g.FillRectangle(b, rr); }
            else if (sel) { using var b = new SolidBrush(Theme.RowSelected); g.FillRectangle(b, rr); }
            else if (hov) { using var b = new SolidBrush(Theme.RowHover); g.FillRectangle(b, rr); }
            if (sel || group) { using var b = new SolidBrush(group ? Theme.Accent : Theme.AccentText); g.FillRectangle(b, 0, top + S(10), S(3), RowH - S(20)); }
            g.DrawLine(linePen, 0, top + RowH - 1, Width, top + RowH - 1);

            double v = Host?.OwnValue(key) ?? 100;
            string title = group ? Host?.GroupTitle(-key) ?? "" : inj!.Label;
            string sub = group ? Host?.GroupSub(-key) ?? "" : Host?.SubText(inj!) ?? "";
            float nameW = SliderX1 - S(24) - S(28);
            Theme.Txt(g, title, F(16, true), Theme.Text, new RectangleF(S(22), top + S(8), nameW, S(24)));
            Theme.Txt(g, sub, F(12.5f), Theme.Muted, new RectangleF(S(22), top + S(32), nameW, S(18)));

            bool hotSlider = (_dragKey == key) || (hov && _hoverPart == "slider");
            SliderPaint.Draw(g, SliderX1, SliderX2, top + RowH / 2f, v, s, hotSlider, enabled);

            var col = enabled ? Theme.ForValue(v) : Theme.Faint;
            var br = BadgeRect(top);
            bool editing = _edit.Visible && _editKey == key;
            Theme.FillRound(g, editing ? Theme.Input : hov && _hoverPart == "badge" ? Theme.Mix(Theme.Input, col, 0.12) : Theme.Mix(Theme.Panel, Theme.Input, 0.6), br, S(6));
            Theme.DrawRound(g, editing ? Theme.AccentText : Theme.Alpha(col, 200), br, S(6), S(1.3f));
            if (!editing) Theme.Txt(g, Limits.Fmt(v) + "%", F(18, true), col, br, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            var rc = ResetCenter(top);
            bool changed = Math.Abs(v - 100) > 0.004;
            var rcol = hov && _hoverPart == "reset" && changed ? Theme.AccentText : changed ? Theme.Text : Theme.Faint;
            Glyph.Reset(g, rc, S(9), rcol, S(2));
        }
        g.Clip = oldClip;

        if (RowCount == 0 && EmptyText != "")
            TextRenderer.DrawText(g, EmptyText, F(15), new Rectangle((int)S(30), HeaderH, Width - (int)S(60), Height - HeaderH), Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

        // header
        using (var hb = new SolidBrush(Theme.TableHeader)) g.FillRectangle(hb, 0, 0, Width, HeaderH);
        g.DrawLine(linePen, 0, HeaderH - 1, Width, HeaderH - 1);
        var hf = F(15, true);
        Theme.Txt(g, "부상 종류", hf, Theme.Text, new RectangleF(S(22), 0, S(200), HeaderH));
        Theme.Txt(g, dur ? "회복 기간 조정" : "발생률 조정", hf, Theme.Text, new RectangleF(SliderX1 - S(4), 0, S(220), HeaderH));
        Theme.Txt(g, dur ? "회복 기간" : "적용 비율", hf, Theme.Text, new RectangleF(BadgeX - S(20), 0, BadgeW + S(40), HeaderH), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        Theme.Txt(g, "복원", hf, Theme.Text, new RectangleF(ResetX, 0, ResetW, HeaderH), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        // scrollbar
        var th = ScrollThumb();
        if (!th.IsEmpty) Theme.FillRound(g, _dragScroll || _hoverPart == "scroll" ? Theme.Muted : Theme.Track, th, S(3));

        g.Restore(saved);
        Theme.DrawRound(g, Theme.Border, outer, S(8), S(1.2f));
    }

    // ---- mouse ----
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragKey != int.MinValue) { SetFromX(_dragKey, e.X, false); return; }
        if (_dragScroll)
        {
            var th = ScrollThumb();
            float track = ViewH - S(8) - th.Height;
            if (track > 0) { _scroll = Math.Clamp(_dragScrollStart + (int)((e.Y - _dragMouseStart) * MaxScroll / track), 0, MaxScroll); Invalidate(); }
            return;
        }
        int row = RowAtY(e.Y);
        string part = e.X >= Width - ScrollW && MaxScroll > 0 ? "scroll" : PartAt(row, e.Location);
        if (row != _hoverRow || part != _hoverPart)
        {
            if (row != _hoverRow) UpdateTip(row);
            _hoverRow = row; _hoverPart = part; Invalidate();
        }
        Cursor = part is "slider" or "reset" or "scroll" ? Cursors.Hand : part == "badge" ? Cursors.IBeam : Cursors.Default;
        base.OnMouseMove(e);
    }

    private void UpdateTip(int row)
    {
        var inj = row >= 0 ? InjAt(row) : null;
        string t = inj == null ? "" : inj.English != "" ? $"영문: {inj.English}   ·   ID {inj.Id}" : $"ID {inj.Id}";
        if (t == _tipText) return;
        _tipText = t;
        _tip.SetToolTip(this, t);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverRow = -1; _hoverPart = ""; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (_edit.Visible) CommitEdit();
        Focus();
        if (e.X >= Width - ScrollW && MaxScroll > 0)
        {
            var th = ScrollThumb();
            if (!th.Contains(e.X, e.Y)) { _scroll = Math.Clamp(_scroll + (e.Y < th.Y ? -ViewH : ViewH), 0, MaxScroll); Invalidate(); return; }
            _dragScroll = true; _dragScrollStart = _scroll; _dragMouseStart = e.Y; Capture = true; Invalidate();
            return;
        }
        int row = RowAtY(e.Y);
        if (row < 0) return;
        int key = KeyAt(row);
        _selKey = key;
        switch (PartAt(row, e.Location))
        {
            case "slider": _dragKey = key; Capture = true; SetFromX(key, e.X, false); break;
            case "badge": BeginEditKey(key); break;
            case "reset": Host?.SetOwnValue(key, 100, true); break;
        }
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragKey != int.MinValue) { int k = _dragKey; _dragKey = int.MinValue; Capture = false; SetFromX(k, e.X, true); }
        if (_dragScroll) { _dragScroll = false; Capture = false; Invalidate(); }
        base.OnMouseUp(e);
    }

    private void SetFromX(int key, int x, bool final)
    {
        Host?.SetOwnValue(key, SliderPaint.ValueAt(x, SliderX1, SliderX2), final);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (_edit.Visible) CommitEdit();
        _scroll = Math.Clamp(_scroll - e.Delta * RowH * 3 / 2 / 120, 0, MaxScroll);
        Invalidate();
        base.OnMouseWheel(e);
    }

    // ---- keyboard ----
    protected override bool IsInputKey(Keys k) => (k & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (RowCount == 0) return;
        _selKey ??= KeyAt(0);
        int key = _selKey.Value;
        switch (e.KeyCode)
        {
            case Keys.Down: MoveSel(key, 1); break;
            case Keys.Up: MoveSel(key, -1); break;
            case Keys.PageDown: MoveSel(key, Math.Max(1, ViewH / RowH)); break;
            case Keys.PageUp: MoveSel(key, -Math.Max(1, ViewH / RowH)); break;
            case Keys.Left or Keys.Right:
                double v = Host?.OwnValue(key) ?? 100;
                Host?.SetOwnValue(key, Math.Max(0, Math.Round(v) + (e.KeyCode == Keys.Right ? 1 : -1) * (e.Shift ? 10 : 1)), true);
                break;
            case Keys.Delete or Keys.Back: Host?.SetOwnValue(key, 100, true); break;
            case Keys.Enter or Keys.F2: BeginEditKey(key); break;
            default: return;
        }
        e.Handled = true;
        Invalidate();
    }

    private void MoveSel(int fromKey, int delta)
    {
        if (RowCount == 0) return;
        int row = RowOfKey(fromKey);
        row = Math.Clamp(row < 0 ? 0 : row + delta, 0, RowCount - 1);
        _selKey = KeyAt(row);
        EnsureVisible(row);
        Invalidate();
    }

    private void EnsureVisible(int row)
    {
        int top = row * RowH;
        if (top < _scroll) _scroll = top;
        else if (top + RowH > _scroll + ViewH) _scroll = top + RowH - ViewH;
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
    }

    // ---- inline editing of the percent badge ----
    private void BeginEditKey(int? key)
    {
        if (key == null || Host == null) return;
        int row = RowOfKey(key.Value);
        if (row < 0) return;
        EnsureVisible(row);
        _editKey = key.Value;
        var br = BadgeRect(RowTop(row));
        _edit.Font = F(18, true);
        int h = _edit.PreferredHeight;
        _edit.SetBounds((int)(br.X + S(8)), (int)(br.Y + (br.Height - h) / 2 + 1), (int)(br.Width - S(16)), h);
        _edit.Text = Limits.Fmt(Host.OwnValue(_editKey));
        _edit.Visible = true;
        _edit.Focus(); _edit.SelectAll();
        Invalidate();
    }

    private void CommitEdit()
    {
        if (!_edit.Visible) return;
        int key = _editKey;
        _edit.Visible = false; _editKey = int.MinValue;
        var p = Limits.ParsePct(_edit.Text);
        if (p != null) Host?.SetOwnValue(key, p.Value, true);
        Invalidate();
    }

    private void CancelEdit() { _edit.Visible = false; _editKey = int.MinValue; Invalidate(); }

    protected override void OnResize(EventArgs e) { base.OnResize(e); if (_edit.Visible) CommitEdit(); _scroll = Math.Clamp(_scroll, 0, MaxScroll); }
}
