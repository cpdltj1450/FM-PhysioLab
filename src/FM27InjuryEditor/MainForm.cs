using System.Drawing;
using System.Globalization;

namespace FM27InjuryEditor;

/// <summary>
/// Editor window. Every value is a percent of the game's original (100 % = untouched).
/// Changes are staged; "설정 적용" writes the files, and a running game picks them up within a second.
/// </summary>
internal sealed class MainForm : Form, IListHost
{
    private readonly string _typesPath, _csvPath, _statusPath;
    private readonly CfgFile _cfg;

    private List<Injury> _all = new();
    private double _baseTotal;
    private EditorSettings _saved = new(), _cur = new();
    private PluginStatus _status = new();
    private DateTime _csvTime, _cfgTime, _typesTime;
    private string _error = "";
    private bool _durMode;

    // controls
    private readonly Segmented _mode = new() { Items = new[] { "발생률", "회복 기간" }, FontPx = 15 };
    private readonly DropButton _preset = new();
    private readonly FlatButton _gear = new() { Style = ButtonStyle.Ghost, IconName = "gear", BackColor = Theme.CardBg };
    private readonly PctSlider _globalSlider = new() { BackColor = Theme.CardBg };
    private readonly NumBox _globalBox = new() { Min = Limits.OccMin, Max = Limits.OccMax, Step = 5, FontPx = 22 };
    private readonly BodyPanel _body = new();
    private readonly DarkCheck _onlyChanged = new() { Text = "변경 항목만", BackColor = Theme.Panel, FontPx = 15 };
    private readonly SearchBox _search = new();
    private readonly Segmented _cat = new() { Items = new[] { "전체 기간", "단기", "중기", "장기" }, FontPx = 14 };
    private readonly InjuryList _list = new();
    private readonly FlatButton _resetAll = new() { Text = "전체 초기화", IconName = "reset", BackColor = Theme.Bg };
    private readonly FlatButton _cancel = new() { Text = "취소", BackColor = Theme.Bg };
    private readonly FlatButton _apply = new() { Text = "설정 적용", Style = ButtonStyle.Primary, BackColor = Theme.Bg };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 700 };
    private readonly ToolTip _tips = new();

    private static readonly string[] CatNames = { "전체", "단기", "중기", "장기" };

    public MainForm(string configDir)
    {
        _cfg = new CfgFile(Path.Combine(configDir, "fm27.injurytuner.cfg"));
        _typesPath = Path.Combine(configDir, "fm27.injurytuner.types.tsv");
        _csvPath = Path.Combine(configDir, "fm27.injurytuner.injuries.csv");
        _statusPath = Path.Combine(configDir, "fm27.injurytuner.status.txt");

        Text = Program.AppName;
        Icon = Theme.AppIcon();
        BackColor = Theme.Bg; ForeColor = Theme.Text;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);

        _list.Host = this;
        _globalBox.BackColor = Theme.CardBg;
        foreach (var c in new Control[] { _mode, _preset }) c.BackColor = Theme.Bg;
        foreach (var c in new Control[] { _search, _cat }) c.BackColor = Theme.Panel;
        Controls.AddRange(new Control[] { _mode, _preset, _gear, _globalSlider, _globalBox, _body, _onlyChanged, _search, _cat, _list, _resetAll, _cancel, _apply });

        _tips.SetToolTip(_gear, "설정 — 조정 켜기/끄기, 단기·장기 부상 기준");
        _tips.SetToolTip(_mode, "슬라이더로 조정할 값: 부상이 생기는 확률 또는 다쳤을 때 회복에 걸리는 기간");
        _tips.SetToolTip(_apply, "저장하고 게임에 바로 반영합니다 (Ctrl+S)");
        _tips.SetToolTip(_cancel, "적용하지 않은 변경을 모두 되돌립니다");
        _tips.SetToolTip(_resetAll, "모든 값을 100% (게임 원래 값)로 되돌립니다. '설정 적용'을 눌러야 저장됩니다");

        _preset.Choices = () => Presets.All.Select(p => p.Name).Append(Presets.Custom);
        _preset.Picked += PickPreset;
        _mode.SelectedChanged += () => { _durMode = _mode.Selected == 1; RefreshAll(); };
        _gear.Click += (_, _) => OpenSettings();
        _globalSlider.ValueChanged += (v, final) => SetGlobal(v);
        _globalBox.ValueChanged += () => SetGlobal(_globalBox.Value);
        _body.SelectedChanged += () => { _list.ScrollToTop(); RefreshAll(); };
        _onlyChanged.CheckedChanged += () => { _list.ScrollToTop(); RefreshAll(); };
        _search.QueryChanged += () => { _list.ScrollToTop(); RefreshAll(); };
        _cat.SelectedChanged += () => { _list.ScrollToTop(); RefreshAll(); };
        _resetAll.Click += (_, _) => ResetAll();
        _cancel.Click += (_, _) => { _cur = _saved.Clone(); _error = ""; RefreshAll(); };
        _apply.Click += (_, _) => Apply();
        _poll.Tick += (_, _) => Poll();
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.S) { Apply(); e.SuppressKeyPress = true; }
            else if (e.Control && e.KeyCode == Keys.F) { _search.FocusBox(); e.SuppressKeyPress = true; }
        };
        FormClosing += OnClosingAsk;
    }

    // =====================================================================================================
    // layout & painting
    // =====================================================================================================
    private float S(float v) => v * DeviceDpi / 96f;
    private int I(float v) => (int)Math.Round(S(v));
    private Font F(float px, bool bold = false) => Theme.F(DeviceDpi, px, bold);

    private const float M = 24;
    // small screens (1366x768 laptops, 150 % scaling on 1080p): tighter header, card and footer, narrower left panel
    private float Logical(int px) => px * 96f / DeviceDpi;
    private bool Compact => Logical(ClientSize.Height) < 800;
    private bool Narrow => Logical(ClientSize.Width) < 1180;
    private float HeaderH => Compact ? 84 : 98;
    private float CardH => Compact ? 72 : 86;
    private float LeftW => Narrow ? 250 : 292;
    private float FooterH => Compact ? 66 : 78;
    private RectangleF CardRect => new(S(M), S(HeaderH), ClientSize.Width - S(2 * M), S(CardH));
    private float MainTop => S(HeaderH + CardH + 16);
    private float MainBottom => ClientSize.Height - S(FooterH);
    private RectangleF LeftRect => new(S(M), MainTop, S(LeftW), MainBottom - MainTop);
    private RectangleF RightRect { get { float x = S(M + LeftW + 16); return new(x, MainTop, ClientSize.Width - S(M) - x, MainBottom - MainTop); } }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(this);
        var wa = Screen.FromHandle(Handle).WorkingArea;
        MinimumSize = SizeFromClientSize(new Size(I(1000), I(600)));
        var want = SizeFromClientSize(new Size(I(1260), I(900)));
        Size = new Size(Math.Min(want.Width, wa.Width - 40), Math.Min(want.Height, wa.Height - 40));
        Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        LoadSaved(resetCurrent: true);
        ReloadCsv();
        _status = PluginStatus.Read(_statusPath);
        RefreshAll();
        _poll.Start();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); PerformLayout(); Invalidate(); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (ClientSize.Width < 10) return;
        int W = ClientSize.Width, H = ClientSize.Height;

        // header: mode switch, preset
        _preset.SetBounds(W - I(M + 250), I(Compact ? 14 : 22), I(250), I(40));
        int presetLabelW = Theme.Measure("프리셋", F(16)).Width;
        _mode.SetBounds(_preset.Left - I(14) - presetLabelW - I(28) - I(210), _preset.Top, I(210), I(40));

        // global card
        var card = CardRect;
        _gear.SetBounds((int)(card.X + S(16)), (int)(card.Y + (card.Height - S(48)) / 2), I(48), I(48));
        _globalBox.SetBounds((int)(card.Right - S(24 + 28 + 120)), (int)(card.Y + (card.Height - S(44)) / 2), I(120), I(44));
        float sx = card.X + S(96) + S(250);
        _globalSlider.SetBounds((int)sx, (int)(card.Y + S(Compact ? 7 : 14)), (int)(_globalBox.Left - S(56) - sx), I(60));

        // left / right panels
        var l = LeftRect;
        _body.SetBounds((int)l.X, (int)l.Y, (int)l.Width, (int)l.Height);
        var r = RightRect;
        int sw = Narrow ? 210 : 270;
        _search.SetBounds((int)(r.Right - S(20 + sw)), (int)(r.Y + S(16)), I(sw), I(40));
        _onlyChanged.SetBounds(_search.Left - I(20) - _onlyChanged.PreferredWidth, (int)(r.Y + S(21)), _onlyChanged.PreferredWidth, I(30));
        _cat.SetBounds((int)(r.X + S(20)), (int)(r.Y + S(Compact ? 64 : 70)), I(Narrow ? 320 : 380), I(36));
        float listTop = r.Y + S(Compact ? 110 : 120), listBottom = r.Bottom - S(Compact ? 44 : 50);
        _list.SetBounds((int)(r.X + S(18)), (int)listTop, (int)(r.Width - S(36)), (int)(listBottom - listTop));

        // footer
        int fy = H - I(FooterH) + I(Compact ? 12 : 18);
        _resetAll.SetBounds(I(M), fy, I(160), I(46));
        _apply.SetBounds(W - I(M + 170), fy, I(170), I(46));
        _cancel.SetBounds(_apply.Left - I(14 + 120), fy, I(120), I(46));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Smooth(g);
        int W = ClientSize.Width;

        // header
        Theme.Txt(g, "MEDICAL SETTINGS", F(13, true), Theme.AccentText, new RectangleF(S(M), S(Compact ? 8 : 12), S(400), S(22)));
        Theme.Txt(g, "부상 발생 확률 설정", F(Compact ? 26 : 30, true), Theme.Text, new RectangleF(S(M), S(Compact ? 28 : 34), S(520), S(Compact ? 42 : 48)));
        Theme.Txt(g, "프리셋", F(16), Theme.Text, new RectangleF(_mode.Right + S(28), _preset.Top, S(80), _preset.Height));
        DrawStatusLine(g, new RectangleF(S(420), S(Compact ? 60 : 68), W - S(M) - S(420), S(24)));

        // global card
        var card = CardRect;
        Theme.FillRound(g, Theme.CardBg, card, S(12));
        Theme.DrawRound(g, Theme.CardBorder, card, S(12), S(1.5f));
        using (var p = new Pen(Theme.Alpha(Theme.CardBorder, 160), S(1.2f))) g.DrawLine(p, card.X + S(78), card.Y + S(22), card.X + S(78), card.Bottom - S(22));
        Theme.Txt(g, _durMode ? "전체 회복 기간" : "전체 부상 발생률", F(22, true), Theme.Text, new RectangleF(card.X + S(98), card.Y, S(250), card.Height));
        Theme.Txt(g, "%", F(22), Theme.Text, new RectangleF(_globalBox.Right + S(10), card.Y, S(30), card.Height));

        // right panel frame + title row
        var r = RightRect;
        Theme.FillRound(g, Theme.Panel, r, S(10));
        Theme.DrawRound(g, Theme.Border, r, S(10), S(1.2f));
        string title = _body.Selected == BodyRegions.All ? "전체 부상" : BodyRegions.Names[_body.Selected];
        var tf = F(24, true);
        var tsz = Theme.Measure(title, tf);
        Theme.Txt(g, title, tf, Theme.Text, new RectangleF(r.X + S(22), r.Y + S(14), tsz.Width + S(4), S(44)));
        string cnt = _visibleCount.ToString(CultureInfo.InvariantCulture);
        var cf = F(16, true);
        var csz = Theme.Measure(cnt, cf);
        var pill = new RectangleF(r.X + S(22) + tsz.Width + S(14), r.Y + S(22), Math.Max(S(40), csz.Width + S(22)), S(28));
        Theme.FillRound(g, Theme.Accent, pill, S(14));
        Theme.Txt(g, cnt, cf, Color.White, pill, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        Theme.Txt(g, CatHint(), F(13), Theme.Muted, new RectangleF(_cat.Right + S(16), _cat.Top, r.Right - _cat.Right - S(36), _cat.Height));

        // legend
        float ly = _list.Bottom + S(12);
        float lx = r.X + S(26);
        foreach (var (col, text) in new[] { (Theme.Down, "감소 (100% 미만)"), (Theme.Base, "기본 (100%)"), (Theme.Up, "증가 (100% 초과)") })
        {
            using (var b = new SolidBrush(col)) g.FillEllipse(b, lx, ly + S(7), S(13), S(13));
            var lf = F(14);
            Theme.Txt(g, text, lf, Theme.Text, new RectangleF(lx + S(20), ly, S(200), S(28)));
            lx += S(20) + Theme.Measure(text, lf).Width + S(32);
        }
        Theme.Txt(g, "슬라이더를 끌거나 % 칸을 눌러 직접 입력 · 100% = 게임 원래 값", F(13), Theme.Muted,
            new RectangleF(lx, ly, r.Right - S(24) - lx, S(28)), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

        // footer
        float fy = ClientSize.Height - S(FooterH);
        using (var p = new Pen(Theme.Border, S(1))) g.DrawLine(p, 0, fy, W, fy);
        DrawFooterStatus(g, new RectangleF(_resetAll.Right + S(24), _resetAll.Top, _cancel.Left - _resetAll.Right - S(48), _resetAll.Height));
    }

    private void DrawStatusLine(Graphics g, RectangleF r)
    {
        string text; Color col;
        if (!_status.Connected) { text = "○ 게임 꺼짐 — 적용한 설정은 다음에 게임을 켤 때 반영됩니다"; col = Theme.Muted; }
        else
        {
            col = _status.State.StartsWith("적용 중") ? Theme.Down : _status.State.Contains("불일치") || _status.State.Contains("실패") || _status.State.Contains("오류") ? Theme.Up : Theme.Warn;
            text = $"● 게임 연결됨 · {_status.State}";
            if (_status.Types > 0) text += $" · {_status.Types}종 중 {_status.Changed}종 조정";
        }
        if (!_cur.Enabled) { text = "부상 조정 꺼짐 (게임 원래 값 사용) · " + text; col = Theme.Warn; }
        Theme.Txt(g, text, F(13), col, r, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }

    private void DrawFooterStatus(Graphics g, RectangleF r)
    {
        string text; Color col;
        int pending = _cur.ChangeCount(_saved);
        if (_error != "") { text = _error; col = Theme.Up; }
        else if (pending > 0) { text = $"적용하지 않은 변경 {pending}건 — '설정 적용'을 누르거나 창을 닫으면 저장됩니다"; col = Theme.Warn; }
        else if (_all.Count == 0) { text = "부상 목록이 아직 없습니다 — 게임에서 세이브를 한 번 불러오면 나타납니다"; col = Theme.Muted; }
        else if (!_status.Connected) { text = "저장됨 · 게임을 켜면 적용됩니다"; col = Theme.Muted; }
        else if (AllApplied()) { text = "✔ 게임에 반영됨" + (_status.LastApplied != "" ? $" · {_status.LastApplied}" : ""); col = Theme.Down; }
        else { text = "게임에 반영하는 중…"; col = Theme.Warn; }
        Theme.Txt(g, text, F(14), col, r);
    }

    private string CatHint() => _cat.Selected switch
    {
        1 => $"평균 회복 {_cur.ShortMax}일 이하",
        2 => $"평균 회복 {_cur.ShortMax + 1}~{_cur.LongMin - 1}일",
        3 => $"평균 회복 {_cur.LongMin}일 이상",
        _ => "",
    };

    // =====================================================================================================
    // state
    // =====================================================================================================
    private int _visibleCount;

    private void RefreshAll()
    {
        // global
        double gv = _durMode ? _cur.Dur[0] : _cur.Occ[0];
        _globalSlider.Value = gv;
        _globalBox.Min = _durMode ? Limits.DurMin : Limits.OccMin;
        _globalBox.Max = _durMode ? Limits.DurMax : Limits.OccMax;
        _globalBox.Value = gv;
        _globalSlider.Enabled = _globalBox.Enabled = true;
        _preset.Text = Presets.NameFor(_cur);
        _preset.Invalidate();

        // body regions
        var counts = new int[BodyRegions.Names.Length];
        var changed = new bool[BodyRegions.Names.Length];
        foreach (var i in _all)
        {
            counts[0]++; counts[i.Region]++;
            if (_cur.Types.ContainsKey(i.Id)) changed[0] = changed[i.Region] = true;
        }
        _body.Counts = counts; _body.Changed = changed; _body.Invalidate();

        RefilterList();

        int pending = _cur.ChangeCount(_saved);
        _apply.Enabled = pending > 0;
        _cancel.Enabled = pending > 0;
        _resetAll.Enabled = !IsAllDefault(_cur);
        Invalidate(false);
    }

    private void RefilterList()
    {
        string q = _search.Query;
        int region = _body.Selected, cat = _cat.Selected;
        var items = _all.Where(i =>
            (region == BodyRegions.All || i.Region == region) &&
            (cat == 0 || _cur.CategoryOf(i) == cat) &&
            (!_onlyChanged.Checked || _cur.Types.ContainsKey(i.Id)) &&
            (q == "" || i.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || i.English.Contains(q, StringComparison.OrdinalIgnoreCase)
                     || i.Id.ToString(CultureInfo.InvariantCulture) == q.TrimStart('#'))).ToList();
        _visibleCount = items.Count;
        _list.EmptyText = _all.Count == 0
            ? "부상 목록이 아직 없습니다.\n게임에서 세이브를 한 번 불러오면 목록이 나타납니다."
            : "조건에 맞는 부상이 없습니다.";
        _list.SetItems(items, cat);
    }

    private static bool IsAllDefault(EditorSettings s) => s.Occ.All(v => v == 100) && s.Dur.All(v => v == 100) && s.Types.Count == 0;

    private void SetGlobal(double v)
    {
        if (_durMode) _cur.Dur[0] = Limits.ClampDur(Math.Round(v, 2)); else _cur.Occ[0] = Limits.ClampOcc(Math.Round(v, 2));
        RefreshAll();
    }

    private void PickPreset(string name)
    {
        var p = Presets.All.FirstOrDefault(x => x.Name == name);
        if (p == null) return; // "사용자 설정": nothing to load
        _cur.Occ = (double[])p.Occ.Clone();
        _cur.Dur = (double[])p.Dur.Clone();
        if (p == Presets.All[0]) _cur.Types.Clear();
        RefreshAll();
    }

    private void ResetAll()
    {
        _cur.Occ = new double[] { 100, 100, 100, 100 };
        _cur.Dur = new double[] { 100, 100, 100, 100 };
        _cur.Types.Clear();
        RefreshAll();
    }

    private void OpenSettings()
    {
        using var dlg = new SettingsDialog(_cur);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        dlg.ApplyTo(_cur);
        RefreshAll();
    }

    // ---- IListHost ----
    public bool DurationMode => _durMode;
    public bool AdjustEnabled => _cur.Enabled;

    public double OwnValue(int key)
    {
        if (key < 0) return _durMode ? _cur.Dur[-key] : _cur.Occ[-key];
        var t = _cur.TypeOf(key);
        return _durMode ? t.dur : t.occ;
    }

    public void SetOwnValue(int key, double pct, bool final)
    {
        if (key < 0)
        {
            if (_durMode) _cur.Dur[-key] = Limits.ClampDur(Math.Round(pct, 2)); else _cur.Occ[-key] = Limits.ClampOcc(Math.Round(pct, 2));
        }
        else if (_durMode) _cur.SetType(key, dur: pct);
        else _cur.SetType(key, occ: pct);

        if (final) RefreshAll();
        else
        {
            // while dragging: keep the list as it is (a filtered row must not disappear under the mouse)
            _preset.Text = Presets.NameFor(_cur); _preset.Invalidate();
            int pending = _cur.ChangeCount(_saved);
            _apply.Enabled = _cancel.Enabled = pending > 0;
            _resetAll.Enabled = !IsAllDefault(_cur);
            _list.Invalidate();
            Invalidate(false);
        }
    }

    public string SubText(Injury i)
    {
        int cat = _cur.CategoryOf(i);
        string days = DaysText(i.BaseMin, i.BaseExt);
        var f = _cur.Final(i);
        var own = _cur.TypeOf(i.Id);
        if (_durMode)
        {
            string s = $"{CatNames[cat]} · 회복 {days}일";
            if (Math.Abs(f.dur - 1) > 0.0001) s += $"  →  {DaysText(Limits.Days(i.BaseMin, f.dur, true), Limits.Days(i.BaseExt, f.dur, false))}일";
            if (Math.Abs(f.dur * 100 - own.dur) > 0.01) s += $" (최종 {Limits.Fmt(f.dur * 100)}%)";
            return s;
        }
        string share = _baseTotal > 0 ? (i.BaseOcc / _baseTotal * 100).ToString("0.00", CultureInfo.InvariantCulture) : "0";
        string t = $"{CatNames[cat]} · 회복 {days}일 · 비중 {share}%";
        if (Math.Abs(f.occ * 100 - own.occ) > 0.01) t += f.occ == 0 ? " · 최종 발생 안 함" : $" · 최종 {Limits.Fmt(f.occ * 100)}%";
        return t;
    }

    public string GroupTitle(int cat) => $"{CatNames[cat]} 부상 전체";

    public string GroupSub(int cat)
    {
        int n = _all.Count(i => _cur.CategoryOf(i) == cat);
        return $"{n}종 전체에 곱해짐";
    }

    private static string DaysText(short min, short ext) => ext > 0 ? $"{min}–{min + ext}" : $"{min}";

    // =====================================================================================================
    // files
    // =====================================================================================================
    private void LoadSaved(bool resetCurrent)
    {
        _saved = EditorSettings.Load(_cfg, _typesPath);
        _cfgTime = AtomicFile.MTime(_cfg.Path);
        _typesTime = AtomicFile.MTime(_typesPath);
        if (resetCurrent) _cur = _saved.Clone();
    }

    private void ReloadCsv()
    {
        var t = AtomicFile.MTime(_csvPath);
        var list = InjuryCsv.Read(_csvPath);
        if (list == null) return; // missing or busy: try again on the next poll
        _csvTime = t;
        InjuryNames.Apply(list);
        _all = list;
        _baseTotal = list.Sum(i => Math.Max(0, i.BaseOcc));
    }

    private void Poll()
    {
        _status = PluginStatus.Read(_statusPath);
        bool changed = false;
        if (AtomicFile.MTime(_cfg.Path) != _cfgTime || AtomicFile.MTime(_typesPath) != _typesTime)
        {
            bool clean = _cur.SameAs(_saved);
            LoadSaved(resetCurrent: clean); // edited outside the window: follow it unless there are unapplied changes here
            changed = true;
        }
        if (AtomicFile.MTime(_csvPath) != _csvTime) { ReloadCsv(); changed = true; }
        if (changed) RefreshAll(); else Invalidate(false);
    }

    private void Apply()
    {
        if (_cur.SameAs(_saved)) return;
        try
        {
            _cur.SaveCfg(_cfg);
            TypesFile.Write(_typesPath, _cur.Types, _all.ToDictionary(i => i.Id, i => i.Label));
            _saved = _cur.Clone();
            _cfgTime = AtomicFile.MTime(_cfg.Path);
            _typesTime = AtomicFile.MTime(_typesPath);
            _error = "";
        }
        catch (Exception ex)
        {
            _error = "저장하지 못했습니다 — " + ex.Message;
        }
        RefreshAll();
    }

    private bool AllApplied()
    {
        if (!_status.Connected || _all.Count == 0) return false;
        foreach (var i in _all)
        {
            var f = _saved.Final(i);
            if (i.AppliedOccPct is not { } o || i.AppliedDurPct is not { } d) return false;
            if (Math.Abs(o - f.occ * 100) > 0.02 || Math.Abs(d - f.dur * 100) > 0.02) return false;
        }
        return true;
    }

    private void OnClosingAsk(object? sender, FormClosingEventArgs e)
    {
        // Closing keeps everything: changes not yet applied are saved now, and the game keeps using the saved files.
        if (_cur.SameAs(_saved)) return;
        Apply();
        if (_error == "") return;
        var r = MessageBox.Show(this, $"변경 내용을 저장하지 못했습니다.\n{_error}\n\n저장하지 않고 닫을까요?", Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (r != DialogResult.Yes) e.Cancel = true;
    }
}
