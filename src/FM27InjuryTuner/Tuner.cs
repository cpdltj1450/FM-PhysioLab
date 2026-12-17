using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Logging;

namespace FM27InjuryTuner;

internal enum Category { Short, Medium, Long }

internal readonly record struct Vals(float OccM, float OccW, short MinM, short ExtM, short MinW, short ExtW)
{
    public bool SameAs(Vals o) =>
        BitConverter.SingleToInt32Bits(OccM) == BitConverter.SingleToInt32Bits(o.OccM) &&
        BitConverter.SingleToInt32Bits(OccW) == BitConverter.SingleToInt32Bits(o.OccW) &&
        MinM == o.MinM && ExtM == o.ExtM && MinW == o.MinW && ExtW == o.ExtW;

    public bool Plausible =>
        float.IsFinite(OccM) && float.IsFinite(OccW) && OccM >= 0 && OccW >= 0 && OccM < 1e7f && OccW < 1e7f &&
        MinM is >= 0 and <= 5000 && ExtM is >= 0 and <= 5000 && MinW is >= 0 and <= 5000 && ExtW is >= 0 and <= 5000;
}

internal sealed class Multipliers
{
    public float Occ = 1f, Dur = 1f;
}

internal sealed class Settings
{
    public bool Enabled;
    public bool ResetEngineCache;
    public bool WriteInjuryList;
    public int ShortMaxDays, LongMinDays;
    public Multipliers Global = new(), Short = new(), Medium = new(), Long = new();
    public List<(Regex? name, int? id, float? occ, float? dur, string text)> Overrides = new();
    /// <summary>Per-type factors set in the editor window (id → factor; null = use category). Highest priority.</summary>
    public Dictionary<int, (float? occ, float? dur)> Types = new();

    public Multipliers For(Category c) => c switch { Category.Short => Short, Category.Long => Long, _ => Medium };

    public static string Ko(Category c) => c switch { Category.Short => "단기", Category.Long => "장기", _ => "중기" };
}

/// <summary>Per-injury baseline (original game values) plus every set of values this plugin has written.</summary>
internal sealed class StoreEntry
{
    public string Name = "";
    public Vals Base;
    public List<Vals> Applied = new();
}

internal sealed class Tuner
{
    private readonly ManualLogSource _log;
    private readonly string _storePath, _csvPath;
    private GameLayout? _layout;
    private string _lastResolveError = "";
    private DateTime _nextResolve = DateTime.MinValue;

    private (IntPtr db, IntPtr list, IntPtr begin, long count) _key, _pendingKey;
    private bool _keyStable;
    private string _lastValidationError = "";

    private readonly Dictionary<int, StoreEntry> _store = new();
    private bool _storeDirty;
    private readonly Dictionary<IntPtr, string> _nameCache = new();

    private List<IntPtr> _managerGlobals = new();
    private DateTime _nextManagerScan = DateTime.MinValue;
    private bool _cacheResetPending;
    private bool _csvPending = true;
    private string _lastSummary = "";

    public Tuner(ManualLogSource log, string configDir)
    {
        _log = log;
        _storePath = Path.Combine(configDir, "fm27.injurytuner.state.tsv");
        _csvPath = Path.Combine(configDir, "fm27.injurytuner.injuries.csv");
        LoadStore();
    }

    public void RequestCsv() => _csvPending = true;

    // ---- status for the editor window ----
    public string State { get; private set; } = "엔진 확인 중";
    public int TypeCount { get; private set; }
    public int ChangedCount { get; private set; }
    public DateTime LastApplied { get; private set; }

    public void Tick(Settings st)
    {
        if (_layout == null)
        {
            if (DateTime.UtcNow < _nextResolve) return;
            _nextResolve = DateTime.UtcNow.AddSeconds(10);
            _layout = GameLayout.TryResolve(out var err);
            if (_layout == null)
            {
                if (err != _lastResolveError) { _log.LogInfo($"엔진 탐색 대기/실패: {err}"); _lastResolveError = err; }
                State = err.Contains("not loaded") ? "엔진 로딩 대기" : "엔진 구조 불일치 (게임 버전 변경?) — 아무것도 바꾸지 않음";
                return;
            }
            State = "세이브 불러오기 대기";
            _log.LogInfo($"엔진 구조 확인 완료 (db global +0x{(long)_layout.DbGlobal - (long)_layout.ModuleBase:X}, list +0x{_layout.InjuryListOffset:X}, cache +0x{_layout.ManagerTotalOffset:X}). 게임을 불러오면 부상 설정이 적용됩니다.");
        }
        var L = _layout;

        // ---- locate the injury list of the currently loaded database ----
        if (!Native.TryReadPtr(L.DbGlobal, out var db) || db == IntPtr.Zero) { ResetSession(); return; }
        if (!Native.TryReadPtr(db + L.InjuryListOffset, out var list) || list == IntPtr.Zero) { ResetSession(); return; }
        if (!Native.TryReadPtr(list, out var begin) || !Native.TryReadPtr(list + 8, out var end)) { ResetSession(); return; }
        long bytes = (long)end - (long)begin;
        if (begin == IntPtr.Zero || bytes <= 0 || bytes % 8 != 0) { ResetSession(); return; }
        long count = bytes / 8;
        if (count is < 10 or > 20000) { ResetSession(); return; }

        var key = (db, list, begin, count);
        if (key != _key)
        {
            // require the same list on two consecutive ticks (database finished loading)
            if (key != _pendingKey) { _pendingKey = key; return; }
            _key = key; _keyStable = true;
            _nextManagerScan = DateTime.MinValue; _nameCache.Clear();
            _csvPending = true;
            _log.LogInfo($"부상 데이터베이스 감지: 부상 유형 {count}개");
        }
        if (!_keyStable) return;

        // ---- read and validate every record ----
        var ptrs = new byte[count * 8];
        if (!Native.Read(begin, ptrs)) return;
        var recs = new List<(IntPtr addr, int id, Vals cur, byte cat)>((int)count);
        var rec = new byte[GameLayout.RecordSize];
        var ids = new HashSet<int>();
        string verr = "";
        for (int i = 0; i < count; i++)
        {
            var p = (IntPtr)BitConverter.ToInt64(ptrs, i * 8);
            if (p == IntPtr.Zero) continue;
            if (!Native.Read(p, rec)) { verr = $"record {i} unreadable"; break; }
            if ((IntPtr)BitConverter.ToInt64(rec, GameLayout.OffVtable) != L.InjuryVtable) { verr = $"record {i} has wrong type"; break; }
            int id = BitConverter.ToInt32(rec, GameLayout.OffId);
            var v = new Vals(
                BitConverter.ToSingle(rec, GameLayout.OffOccMen), BitConverter.ToSingle(rec, GameLayout.OffOccWomen),
                BitConverter.ToInt16(rec, GameLayout.OffMinMen), BitConverter.ToInt16(rec, GameLayout.OffExtMen),
                BitConverter.ToInt16(rec, GameLayout.OffMinWomen), BitConverter.ToInt16(rec, GameLayout.OffExtWomen));
            if (!v.Plausible) { verr = $"record {i} (id {id}) has implausible values"; break; }
            if (id < 0 || !ids.Add(id)) { verr = $"record {i} has invalid/duplicate id {id}"; break; }
            recs.Add((p, id, v, rec[GameLayout.OffCategory]));
        }
        if (verr != "" || recs.Count < 10)
        {
            if (verr != _lastValidationError) { _log.LogWarning($"부상 데이터 검증 실패 — 이번엔 아무것도 바꾸지 않습니다: {verr}"); _lastValidationError = verr; }
            State = "부상 데이터 검증 실패 — 아무것도 바꾸지 않음";
            return;
        }
        _lastValidationError = "";
        int namedCount = 0;

        // ---- compute targets and write differences ----
        int written = 0, failed = 0;
        bool occChanged = false;
        var counts = new int[3];
        var rows = st.WriteInjuryList && _csvPending ? new List<string>() : null;
        foreach (var (addr, id, cur, bodyGroup) in recs)
        {
            string name = NameOf(addr, GameLayout.OffName);
            if (name != "") namedCount++;
            if (!_store.TryGetValue(id, out var e) || !(cur.SameAs(e.Base) || e.Applied.Any(a => a.SameAs(cur))))
            {
                // values we have never seen nor written: treat them as the game's originals
                e = new StoreEntry { Name = name, Base = cur };
                _store[id] = e; _storeDirty = true;
            }
            else if (e.Name != name && name != "") { e.Name = name; _storeDirty = true; }

            var cat = Categorize(e.Base, st);
            counts[(int)cat]++;
            var (occMul, durMul, ovr) = MultipliersFor(st, cat, id, name, NameOf(addr, GameLayout.OffShortName));
            var target = st.Enabled ? Scale(e.Base, occMul, durMul) : e.Base;

            if (!target.SameAs(cur))
            {
                if (WriteVals(addr, cur, target))
                {
                    written++;
                    if (!e.Applied.Any(a => a.SameAs(target))) { e.Applied.Add(target); if (e.Applied.Count > 32) e.Applied.RemoveAt(0); _storeDirty = true; }
                    if (BitConverter.SingleToInt32Bits(target.OccM) != BitConverter.SingleToInt32Bits(cur.OccM) ||
                        BitConverter.SingleToInt32Bits(target.OccW) != BitConverter.SingleToInt32Bits(cur.OccW)) occChanged = true;
                }
                else failed++;
            }

            rows?.Add(string.Join(",", id, Csv(name), Csv(NameOf(addr, GameLayout.OffShortName)), Settings.Ko(cat), bodyGroup,
                e.Base.MinM, e.Base.ExtM, F(e.Base.OccM), F(e.Base.OccW), target.MinM, target.ExtM, F(target.OccM), F(target.OccW),
                PctOf(st.Enabled ? occMul : 1f), PctOf(st.Enabled ? durMul : 1f), Csv(ovr)));
        }

        if (written > 0 || failed > 0)
        {
            string summary = st.Enabled
                ? $"부상 설정 적용: {written}개 유형 변경 (단기 {counts[0]} / 중기 {counts[1]} / 장기 {counts[2]})" + (failed > 0 ? $", 쓰기 실패 {failed}" : "")
                : $"플러그인 비활성화: 원래 값으로 {written}개 복원" + (failed > 0 ? $", 실패 {failed}" : "");
            if (summary != _lastSummary || failed > 0) _log.LogInfo(summary);
            _lastSummary = summary;
            if (written > 0) LastApplied = DateTime.Now;
        }
        TypeCount = recs.Count;
        ChangedCount = 0;
        foreach (var r in recs) if (_store.TryGetValue(r.id, out var se) && !se.Base.SameAs(r.cur)) ChangedCount++;
        State = !st.Enabled ? "꺼짐 (원래 값 사용 중)" : failed > 0 ? "적용 중 (일부 쓰기 실패)" : "적용 중";
        if (namedCount == 0) NameDiagnostics(recs);
        if (occChanged) _cacheResetPending = true;
        if (_cacheResetPending && st.ResetEngineCache) TryResetEngineCache();

        if (_storeDirty) SaveStore();
        if (rows != null) { WriteCsv(rows); _csvPending = false; }
    }

    private void ResetSession()
    {
        if (_keyStable) _log.LogInfo("부상 데이터베이스가 내려갔습니다 (메인 메뉴 등). 다음 로드 때 다시 적용합니다.");
        _key = default; _pendingKey = default; _keyStable = false; _nameCache.Clear();
        State = "세이브 불러오기 대기"; TypeCount = 0; ChangedCount = 0;
    }

    private static Category Categorize(Vals b, Settings st)
    {
        double avg = b.MinM + b.ExtM / 2.0;
        if (b.MinM == 0 && b.ExtM == 0) avg = b.MinW + b.ExtW / 2.0;
        if (avg <= st.ShortMaxDays) return Category.Short;
        if (avg >= st.LongMinDays) return Category.Long;
        return Category.Medium;
    }

    private static (float occ, float dur, string ovr) MultipliersFor(Settings st, Category cat, int id, string name, string shortName)
    {
        // final = global × (category, or a cfg rule that replaces it) × per-type value from the editor window
        var m = st.For(cat);
        float occ = m.Occ, dur = m.Dur; string used = "";
        foreach (var o in st.Overrides)
        {
            bool hit = o.id.HasValue ? o.id.Value == id : o.name != null && ((name != "" && o.name.IsMatch(name)) || (shortName != "" && o.name.IsMatch(shortName)));
            if (!hit) continue;
            if (o.occ.HasValue) occ = o.occ.Value;
            if (o.dur.HasValue) dur = o.dur.Value;
            used = o.text;
            break; // first matching rule wins
        }
        if (st.Types.TryGetValue(id, out var ty))
        {
            if (ty.occ.HasValue) occ *= ty.occ.Value;
            if (ty.dur.HasValue) dur *= ty.dur.Value;
            if (ty.occ.HasValue || ty.dur.HasValue) used = used == "" ? "편집 창" : used + " + 편집 창";
        }
        return (Math.Clamp(occ * st.Global.Occ, 0f, 50f), Math.Clamp(dur * st.Global.Dur, 0.05f, 20f), used);
    }

    private static Vals Scale(Vals b, float occMul, float durMul)
    {
        static float O(float v, float m) { float r = v * m; return float.IsFinite(r) ? Math.Clamp(r, 0f, 1e6f) : v; }
        static short D(short v, float m, bool keepPositive)
        {
            if (v <= 0) return v;
            int r = (int)Math.Round(v * (double)m, MidpointRounding.AwayFromZero);
            if (keepPositive && r < 1) r = 1;
            return (short)Math.Clamp(r, 0, 3000);
        }
        return new Vals(O(b.OccM, occMul), O(b.OccW, occMul), D(b.MinM, durMul, true), D(b.ExtM, durMul, false), D(b.MinW, durMul, true), D(b.ExtW, durMul, false));
    }

    private static bool WriteVals(IntPtr a, Vals cur, Vals t)
    {
        bool ok = true;
        if (BitConverter.SingleToInt32Bits(cur.OccM) != BitConverter.SingleToInt32Bits(t.OccM)) ok &= Native.TryWrite(a + GameLayout.OffOccMen, t.OccM);
        if (BitConverter.SingleToInt32Bits(cur.OccW) != BitConverter.SingleToInt32Bits(t.OccW)) ok &= Native.TryWrite(a + GameLayout.OffOccWomen, t.OccW);
        if (cur.MinM != t.MinM) ok &= Native.TryWrite(a + GameLayout.OffMinMen, t.MinM);
        if (cur.ExtM != t.ExtM) ok &= Native.TryWrite(a + GameLayout.OffExtMen, t.ExtM);
        if (cur.MinW != t.MinW) ok &= Native.TryWrite(a + GameLayout.OffMinWomen, t.MinW);
        if (cur.ExtW != t.ExtW) ok &= Native.TryWrite(a + GameLayout.OffExtWomen, t.ExtW);
        return ok;
    }

    // ---- engine cache (cached sum of occurrence rates inside INJURY_MANAGER) ----
    // The manager is reached only through the engine's own global pointer (found once in the module's data
    // sections) and is re-validated (both vtables) right before every write.
    private void TryResetEngineCache()
    {
        var L = _layout!;
        if (_managerGlobals.Count == 0)
        {
            if (DateTime.UtcNow < _nextManagerScan) return;
            _nextManagerScan = DateTime.UtcNow.AddSeconds(30);
            var t0 = DateTime.UtcNow;
            _managerGlobals = L.FindManagerGlobals();
            _log.LogDebug($"INJURY_MANAGER global search: {_managerGlobals.Count} found in {(DateTime.UtcNow - t0).TotalMilliseconds:F0} ms");
            if (_managerGlobals.Count == 0) { _log.LogDebug("INJURY_MANAGER 인스턴스를 아직 찾지 못했습니다 (나중에 재시도)."); return; }
            if (_managerGlobals.Count > 4) { _log.LogWarning($"INJURY_MANAGER 후보가 너무 많아({_managerGlobals.Count}) 캐시 초기화를 건너뜁니다."); _managerGlobals.Clear(); _cacheResetPending = false; return; }
        }
        int reset = 0;
        var seen = new HashSet<IntPtr>();
        foreach (var g in _managerGlobals)
        {
            if (!Native.TryReadPtr(g, out var m) || !seen.Add(m) || !L.IsManager(m)) continue;
            var at = m + L.ManagerTotalOffset;
            if (!Native.TryRead<float>(at, out var total)) continue;
            if (total == 0f || Native.TryWrite(at, 0f)) reset++;
        }
        if (reset > 0) { _cacheResetPending = false; _log.LogInfo("엔진의 부상 확률 합계 캐시를 초기화했습니다 (새 확률로 다시 계산됨)."); }
        else if (seen.Count == 0) _managerGlobals.Clear(); // globals no longer point to a manager: search again later
    }

    // ---- names ----
    // The engine stores names as ref-counted strings (refcount at ptr-4). The exact character layout could not be
    // confirmed offline, so several common layouts are tried and the first that yields clean text wins.
    private string NameOf(IntPtr rec, int off)
    {
        var key = rec + off;
        if (_nameCache.TryGetValue(key, out var s)) return s;
        s = "";
        if (Native.TryReadPtr(key, out var p) && (long)p > 0x10000)
        {
            var b = new byte[16 + 256];
            int got = Native.Read(p - 16, b) ? b.Length : Native.Read(p - 16, b.AsSpan(0, 16 + 64)) ? 16 + 64 : 0;
            if (got > 0) s = DecodeName(b, got);
        }
        _nameCache[key] = s;
        return s;
    }

    internal static string DecodeName(byte[] b, int got)
    {
        const int P = 16; // index of the string pointer inside b
        foreach (int start in new[] { P, P + 4, P + 8, P + 16 })
        {
            if (start >= got) break;
            // UTF-8 first: UTF-8 text read as UTF-16 would turn into plausible-looking CJK letters,
            // while UTF-16 ASCII read as UTF-8 stops after one character and is rejected.
            var t = Clean(Utf8Z(b, start, got)); if (t != "") return t;
            t = Clean(Utf16Z(b, start, got)); if (t != "") return t;
        }
        // explicit length stored in the header (ptr-8 or ptr-12), in characters or bytes
        foreach (int lenAt in new[] { P - 8, P - 12, P })
        {
            int len = BitConverter.ToInt32(b, lenAt);
            int data = lenAt == P ? P + 4 : P;
            if (len is < 2 or > 120) continue;
            if (data + len <= got) { var t = Clean(Encoding.UTF8.GetString(b, data, len)); if (t != "") return t; }
            if (data + len * 2 <= got) { var t = Clean(Encoding.Unicode.GetString(b, data, len * 2)); if (t != "") return t; }
        }
        return "";

        static string Utf16Z(byte[] b, int i, int got) { int n = 0; while (i + n + 1 < got && (b[i + n] | b[i + n + 1]) != 0) n += 2; return Encoding.Unicode.GetString(b, i, n); }
        static string Utf8Z(byte[] b, int i, int got) { int n = 0; while (i + n < got && b[i + n] != 0) n++; return Encoding.UTF8.GetString(b, i, n); }
        static string Clean(string t)
        {
            t = t.Trim();
            if (t.Length < 2 || t.Length > 120) return "";
            int letters = 0;
            foreach (var ch in t)
            {
                if (char.IsControl(ch) || ch == '�' || char.IsSurrogate(ch)) return "";
                if (char.IsLetter(ch)) letters++;
                else if (!(char.IsWhiteSpace(ch) || char.IsDigit(ch) || char.IsPunctuation(ch) || char.IsSymbol(ch))) return "";
            }
            return letters * 2 >= t.Length ? t : "";
        }
    }

    private bool _nameDiagDone;
    private void NameDiagnostics(List<(IntPtr addr, int id, Vals cur, byte cat)> recs)
    {
        if (_nameDiagDone) return;
        _nameDiagDone = true;
        var sb = new StringBuilder("부상 이름을 읽지 못했습니다. 개발자 확인용 진단 정보:");
        foreach (var r in recs.Take(3))
        {
            if (!Native.TryReadPtr(r.addr + GameLayout.OffName, out var p) || p == IntPtr.Zero) { sb.Append($" [id {r.id}: 이름 포인터 없음]"); continue; }
            var b = new byte[64];
            sb.Append($" [id {r.id} @-16: ").Append(Native.Read(p - 16, b) ? BitConverter.ToString(b) : "읽기 실패").Append(']');
        }
        _log.LogInfo(sb.ToString());
    }

    // ---- persistence ----
    private void LoadStore()
    {
        try
        {
            if (!File.Exists(_storePath)) return;
            foreach (var line in File.ReadAllLines(_storePath))
            {
                if (line.StartsWith("#") || line.Trim() == "") continue;
                var f = line.Split('\t');
                if (f.Length < 9 || !int.TryParse(f[1], out var id)) continue;
                var v = ParseVals(f, 3);
                if (v == null) continue;
                if (f[0] == "B") _store[id] = new StoreEntry { Name = f[2], Base = v.Value };
                else if (f[0] == "A" && _store.TryGetValue(id, out var e)) e.Applied.Add(v.Value);
            }
            _log.LogInfo($"저장된 원본 값 {_store.Count}개를 불러왔습니다.");
        }
        catch (Exception ex) { _log.LogWarning($"상태 파일을 읽지 못했습니다 ({ex.Message}). 새로 만듭니다."); _store.Clear(); }
    }

    private static Vals? ParseVals(string[] f, int i)
    {
        var c = CultureInfo.InvariantCulture;
        if (f.Length < i + 6) return null;
        if (!float.TryParse(f[i], NumberStyles.Float, c, out var a) || !float.TryParse(f[i + 1], NumberStyles.Float, c, out var b)) return null;
        if (!short.TryParse(f[i + 2], out var d) || !short.TryParse(f[i + 3], out var e) || !short.TryParse(f[i + 4], out var g) || !short.TryParse(f[i + 5], out var h)) return null;
        return new Vals(a, b, d, e, g, h);
    }

    private void SaveStore()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("# FM27 Injury Tuner state. B = original game values, A = values written by the plugin. Do not edit.");
            static string V(Vals v) => string.Join("\t", v.OccM.ToString("R", CultureInfo.InvariantCulture), v.OccW.ToString("R", CultureInfo.InvariantCulture), v.MinM, v.ExtM, v.MinW, v.ExtW);
            foreach (var (id, e) in _store.OrderBy(k => k.Key))
            {
                string nm = e.Name.Replace('\t', ' ');
                sb.Append("B\t").Append(id).Append('\t').Append(nm).Append('\t').AppendLine(V(e.Base));
                foreach (var a in e.Applied) sb.Append("A\t").Append(id).Append('\t').Append(nm).Append('\t').AppendLine(V(a));
            }
            var tmp = _storePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            File.Move(tmp, _storePath, true);
            _storeDirty = false;
        }
        catch (Exception ex) { _log.LogWarning($"상태 파일 저장 실패: {ex.Message}"); }
    }

    private void WriteCsv(List<string> rows)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("id,name,short_name,category,body_group,base_min_days,base_extra_days,base_occ_men,base_occ_women,new_min_days,new_extra_days,new_occ_men,new_occ_women,occ_pct,duration_pct,override_rule");
            foreach (var r in rows) sb.AppendLine(r);
            File.WriteAllText(_csvPath, sb.ToString(), new UTF8Encoding(true));
        }
        catch (Exception ex) { _log.LogWarning($"부상 목록 CSV 저장 실패: {ex.Message}"); }
    }

    private static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
    /// <summary>Applied factor as percent of the original value (100 = unchanged).</summary>
    private static string PctOf(float factor) => (factor * 100f).ToString("0.##", CultureInfo.InvariantCulture);
    private static string Csv(string s) => s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
