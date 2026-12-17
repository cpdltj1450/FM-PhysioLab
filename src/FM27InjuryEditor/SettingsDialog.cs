using System.Drawing;

namespace FM27InjuryEditor;

/// <summary>Gear menu: on/off, auto-open, and the day limits that sort injuries into short/medium/long-term.</summary>
internal sealed class SettingsDialog : Form
{
    private readonly DarkCheck _enabled = new() { Text = "부상 조정 사용  (끄면 모든 부상이 게임 원래 값으로 돌아갑니다)", BackColor = Theme.Bg };

    private readonly NumBox _short = new() { Min = 1, Max = 365, Step = 1, FontPx = 17 }, _long = new() { Min = 2, Max = 1000, Step = 5, FontPx = 17 };
    private readonly FlatButton _ok = new() { Text = "확인", Style = ButtonStyle.Primary, BackColor = Theme.Bg }, _cancel = new() { Text = "취소", BackColor = Theme.Bg };

    public SettingsDialog(EditorSettings s)
    {
        Text = "설정";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Bg; ForeColor = Theme.Text; AutoScaleMode = AutoScaleMode.None;
        Icon = Theme.AppIcon();
        _enabled.Checked = s.Enabled;
        _short.Value = s.ShortMax; _long.Value = s.LongMin;
        Controls.AddRange(new Control[] { _enabled, _short, _long, _ok, _cancel });
        _short.ValueChanged += () => { if (_long.Value <= _short.Value) _long.Value = _short.Value + 1; };
        _long.ValueChanged += () => { if (_long.Value <= _short.Value) _short.Value = Math.Max(1, _long.Value - 1); };
        _ok.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        _cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = null; CancelButton = null;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void ApplyTo(EditorSettings s)
    {
        s.Enabled = _enabled.Checked;
        s.ShortMax = (int)_short.Value; s.LongMin = Math.Max((int)_long.Value, s.ShortMax + 1);
    }

    private float S(float v) => v * DeviceDpi / 96f;
    private int I(float v) => (int)Math.Round(S(v));

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(this);
        ClientSize = new Size(I(560), I(322));
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _enabled.SetBounds(I(28), I(24), I(500), I(30));

        _short.SetBounds(I(240), I(112), I(110), I(40));
        _long.SetBounds(I(240), I(160), I(110), I(40));
        _cancel.SetBounds(ClientSize.Width - I(28 + 110 + 12 + 110), ClientSize.Height - I(68), I(110), I(44));
        _ok.SetBounds(ClientSize.Width - I(28 + 110), ClientSize.Height - I(68), I(110), I(44));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int dpi = DeviceDpi;
        using (var p = new Pen(Theme.Border, S(1))) g.DrawLine(p, I(28), I(68), ClientSize.Width - I(28), I(68));
        Theme.Txt(g, "회복 기간 분류 기준", Theme.F(dpi, 16, true), Theme.Text, new RectangleF(S(28), S(76), S(400), S(28)));
        Theme.Txt(g, "단기 부상: 평균 회복", Theme.F(dpi, 15), Theme.Text, new RectangleF(S(28), S(112), S(210), S(40)));
        Theme.Txt(g, "일 이하", Theme.F(dpi, 15), Theme.Text, new RectangleF(S(362), S(112), S(112), S(40)));
        Theme.Txt(g, "장기 부상: 평균 회복", Theme.F(dpi, 15), Theme.Text, new RectangleF(S(28), S(160), S(210), S(40)));
        Theme.Txt(g, "일 이상", Theme.F(dpi, 15), Theme.Text, new RectangleF(S(362), S(160), S(112), S(40)));
        Theme.Txt(g, "그 사이는 중기 부상 · 평균 회복 = 최소 일수 + 추가 일수 ÷ 2", Theme.F(dpi, 13), Theme.Muted, new RectangleF(S(28), S(206), S(520), S(24)));
    }
}
