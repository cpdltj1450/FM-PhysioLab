using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FM27InjuryEditor;

/// <summary>All values are percent of the game's original value: 100 = unchanged, 50 = half, 200 = double.</summary>
internal static class Limits
{
    // Must match the plugin (Pct.OccMul / DurMul and Tuner.MultipliersFor / Scale).
    public const double OccMin = 0, OccMax = 2000, DurMin = 5, DurMax = 1000;
    public static double ClampOcc(double p) => Math.Clamp(p, OccMin, OccMax);
    public static double ClampDur(double p) => Math.Clamp(p, DurMin, DurMax);
    public static double FinalOccFactor(double f) => Math.Clamp(f, 0, 50);
    public static double FinalDurFactor(double f) => Math.Clamp(f, 0.05, 20);

    public static short Days(short v, double f, bool keepPositive)
    {
        if (v <= 0) return v;
        int r = (int)Math.Round(v * f, MidpointRounding.AwayFromZero);
        if (keepPositive && r < 1) r = 1;
        return (short)Math.Clamp(r, 0, 3000);
    }

    public static double? ParsePct(string? t)
    {
        t = (t ?? "").Trim().TrimEnd('%').Trim();
        if (t == "") return null;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    }

    public static string Fmt(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
}

internal static class AtomicFile
{
    public static void Write(string path, string text, bool bom = false)
    {
        var tmp = path + ".editor.tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(bom));
        File.Move(tmp, path, true);
    }

    public static string? ReadShared(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8, true);
            return sr.ReadToEnd();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static DateTime MTime(string p)
    {
        try { return File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue; } catch { return DateTime.MinValue; }
    }
}

/// <summary>Minimal reader/writer for the BepInEx .cfg (ini-like) file; only touches the lines it changes.</summary>
internal sealed class CfgFile
{
    public const string General = "1. General", Categories = "2. Categories";
    public static readonly string[] CatSections = { "3. All injuries", "4. Short-term", "5. Medium-term", "6. Long-term" };
    public const string OccKey = "OccurrencePercent", DurKey = "DurationPercent";
    /// <summary>Keys of older versions (v1.0 multipliers, v1.1 changes); removed when the editor saves.</summary>
    public static readonly string[] ObsoleteKeys = { "OccurrenceChangePercent", "DurationChangePercent", "OccurrenceMultiplier", "DurationMultiplier", "OpenEditorOnStart" };

    private readonly string _path;
    public CfgFile(string path) { _path = path; }
    public string Path => _path;

    public Dictionary<(string sec, string key), string> ReadAll()
    {
        var d = new Dictionary<(string, string), string>();
        var text = AtomicFile.ReadShared(_path);
        if (text == null) return d;
        string sec = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("#") || line == "") continue;
            if (line.StartsWith("[") && line.EndsWith("]")) { sec = line[1..^1].Trim(); continue; }
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            d[(sec, line[..eq].Trim())] = line[(eq + 1)..].Trim();
        }
        return d;
    }

    public void Set(IEnumerable<(string sec, string key, string value)> changes, IEnumerable<string>? removeKeys = null)
    {
        var text = File.Exists(_path) ? (AtomicFile.ReadShared(_path) ?? throw new IOException("설정 파일을 읽을 수 없습니다 (사용 중).")) : "";
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1] == "") lines.RemoveAt(lines.Count - 1);

        if (removeKeys != null)
            foreach (var key in removeKeys)
            {
                var rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=");
                for (int i = lines.Count - 1; i >= 0; i--)
                {
                    if (!rx.IsMatch(lines[i])) continue;
                    lines.RemoveAt(i);
                    // drop the description comments BepInEx wrote right above the key
                    while (i - 1 >= 0 && lines[i - 1].TrimStart().StartsWith("#")) { lines.RemoveAt(i - 1); i--; }
                    if (i - 1 >= 0 && i < lines.Count && lines[i - 1].Trim() == "" && lines[i].Trim() == "") lines.RemoveAt(i);
                }
            }

        foreach (var (sec, key, value) in changes)
        {
            int secStart = lines.FindIndex(l => l.Trim() == "[" + sec + "]");
            if (secStart < 0)
            {
                if (lines.Count > 0 && lines[^1].Trim() != "") lines.Add("");
                lines.Add("[" + sec + "]");
                lines.Add("");
                lines.Add($"{key} = {value}");
                continue;
            }
            int secEnd = lines.FindIndex(secStart + 1, l => l.TrimStart().StartsWith("["));
            if (secEnd < 0) secEnd = lines.Count;
            var keyRx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=");
            int at = -1;
            for (int i = secStart + 1; i < secEnd; i++) if (keyRx.IsMatch(lines[i])) { at = i; break; }
            if (at >= 0) lines[at] = $"{key} = {value}";
            else
            {
                int ins = secEnd;
                while (ins > secStart + 1 && lines[ins - 1].Trim() == "") ins--;
                lines.Insert(ins, $"{key} = {value}");
            }
        }
        AtomicFile.Write(_path, string.Join(Environment.NewLine, lines) + Environment.NewLine, bom: true);
    }
}

/// <summary>Per-type settings shared with the plugin: "id TAB occurrence% TAB duration%" (100 = unchanged).</summary>
internal static class TypesFile
{
    public const string FormatMarker = "# format: percent-of-original"; // same as the plugin's Pct.TypesFormatMarker

    public static Dictionary<int, (double occ, double dur)> Read(string path)
    {
        var d = new Dictionary<int, (double, double)>();
        var text = AtomicFile.ReadShared(path);
        if (text == null) return d;
        bool pct = text.Contains(FormatMarker);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("#") || line.Trim() == "") continue;
            var f = line.Split('\t');
            if (!int.TryParse(f[0].Trim(), out var id) || id < 0) continue;
            double? o = f.Length > 1 ? Limits.ParsePct(f[1]) : null, u = f.Length > 2 ? Limits.ParsePct(f[2]) : null;
            if (!pct) { if (o.HasValue) o += 100; if (u.HasValue) u += 100; } // v1.1 file: changes, 0 = unchanged
            var v = (Limits.ClampOcc(o ?? 100), Limits.ClampDur(u ?? 100));
            if (v.Item1 != 100 || v.Item2 != 100) d[id] = v;
        }
        return d;
    }

    public static void Write(string path, Dictionary<int, (double occ, double dur)> d, IReadOnlyDictionary<int, string> names)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# FM27 Injury Tuner - 부상 종류별 설정 (편집 창이 관리합니다)");
        sb.AppendLine(FormatMarker);
        sb.AppendLine("# id<TAB>발생 확률 %<TAB>회복 기간 %   (게임 원래 값 = 100, 빈칸 = 100)");
        foreach (var (id, v) in d.OrderBy(k => k.Key))
        {
            if (v.occ == 100 && v.dur == 100) continue;
            sb.Append(id).Append('\t')
              .Append(v.occ != 100 ? Limits.Fmt(v.occ) : "").Append('\t')
              .Append(v.dur != 100 ? Limits.Fmt(v.dur) : "");
            if (names.TryGetValue(id, out var n) && n != "") sb.Append("\t# ").Append(n.Replace('\t', ' '));
            sb.AppendLine();
        }
        AtomicFile.Write(path, sb.ToString());
    }
}

/// <summary>Everything the editor edits. Percent of original everywhere (100 = unchanged).</summary>
internal sealed class EditorSettings
{
    public bool Enabled = true;
    public int ShortMax = 14, LongMin = 60;
    /// <summary>index 0 = all injuries, 1 = short, 2 = medium, 3 = long</summary>
    public double[] Occ = { 100, 100, 100, 100 }, Dur = { 100, 100, 100, 100 };
    public Dictionary<int, (double occ, double dur)> Types = new();

    public EditorSettings Clone() => new()
    {
        Enabled = Enabled, ShortMax = ShortMax, LongMin = LongMin,
        Occ = (double[])Occ.Clone(), Dur = (double[])Dur.Clone(), Types = new(Types),
    };

    public bool SameAs(EditorSettings o) =>
        Enabled == o.Enabled && ShortMax == o.ShortMax && LongMin == o.LongMin &&
        Occ.SequenceEqual(o.Occ) && Dur.SequenceEqual(o.Dur) &&
        Types.Count == o.Types.Count && Types.All(kv => o.Types.TryGetValue(kv.Key, out var v) && v == kv.Value);

    public int ChangeCount(EditorSettings o)
    {
        int n = (Enabled != o.Enabled ? 1 : 0) + (ShortMax != o.ShortMax ? 1 : 0) + (LongMin != o.LongMin ? 1 : 0);
        for (int i = 0; i < 4; i++) n += (Occ[i] != o.Occ[i] ? 1 : 0) + (Dur[i] != o.Dur[i] ? 1 : 0);
        foreach (var id in Types.Keys.Union(o.Types.Keys)) if (TypeOf(id) != o.TypeOf(id)) n++;
        return n;
    }

    public (double occ, double dur) TypeOf(int id) => Types.TryGetValue(id, out var v) ? v : (100, 100);

    public void SetType(int id, double? occ = null, double? dur = null)
    {
        var v = TypeOf(id);
        if (occ.HasValue) v.occ = Limits.ClampOcc(Math.Round(occ.Value, 2));
        if (dur.HasValue) v.dur = Limits.ClampDur(Math.Round(dur.Value, 2));
        if (v.occ == 100 && v.dur == 100) Types.Remove(id); else Types[id] = v;
    }

    public int CategoryOf(Injury i)
    {
        if (i.BaseMin == 0 && i.BaseExt == 0) return i.CsvCategory switch { "단기" => 1, "장기" => 3, _ => 2 };
        double avg = i.BaseMin + i.BaseExt / 2.0;
        if (avg <= ShortMax) return 1;
        if (avg >= LongMin) return 3;
        return 2;
    }

    /// <summary>Final factors exactly as the plugin computes them: all × category × type (cfg rules aside).</summary>
    public (double occ, double dur) Final(Injury i)
    {
        if (!Enabled) return (1, 1);
        int c = CategoryOf(i);
        var t = TypeOf(i.Id);
        return (Limits.FinalOccFactor(Occ[0] / 100 * (Occ[c] / 100) * (t.occ / 100)),
                Limits.FinalDurFactor(Dur[0] / 100 * (Dur[c] / 100) * (t.dur / 100)));
    }

    // ---- files ----
    public static EditorSettings Load(CfgFile cfg, string typesPath)
    {
        var s = new EditorSettings();
        var d = cfg.ReadAll();
        var inv = CultureInfo.InvariantCulture;
        bool B(string sec, string key, bool def) => d.TryGetValue((sec, key), out var v) ? !v.Equals("false", StringComparison.OrdinalIgnoreCase) : def;
        int I(string sec, string key, int def) => d.TryGetValue((sec, key), out var v) && int.TryParse(v, NumberStyles.Integer, inv, out var r) ? r : def;
        double P(string sec, string key, string oldChange, string oldMul, double min, double max)
        {
            if (d.TryGetValue((sec, key), out var v) && double.TryParse(v, NumberStyles.Float, inv, out var r)) return Math.Clamp(r, min, max);
            if (d.TryGetValue((sec, oldChange), out v) && double.TryParse(v, NumberStyles.Float, inv, out r)) return Math.Clamp(100 + r, min, max); // v1.1
            if (d.TryGetValue((sec, oldMul), out v) && double.TryParse(v, NumberStyles.Float, inv, out r)) return Math.Clamp(r * 100, min, max);    // v1.0
            return 100;
        }
        s.Enabled = B(CfgFile.General, "Enabled", true);

        s.ShortMax = Math.Clamp(I(CfgFile.Categories, "ShortTermMaxDays", 14), 1, 365);
        s.LongMin = Math.Clamp(I(CfgFile.Categories, "LongTermMinDays", 60), s.ShortMax + 1, 1000);
        for (int i = 0; i < 4; i++)
        {
            s.Occ[i] = P(CfgFile.CatSections[i], CfgFile.OccKey, "OccurrenceChangePercent", "OccurrenceMultiplier", Limits.OccMin, Limits.OccMax);
            s.Dur[i] = P(CfgFile.CatSections[i], CfgFile.DurKey, "DurationChangePercent", "DurationMultiplier", Limits.DurMin, Limits.DurMax);
        }
        s.Types = TypesFile.Read(typesPath);
        return s;
    }

    public void SaveCfg(CfgFile cfg)
    {
        var inv = CultureInfo.InvariantCulture;
        var ch = new List<(string, string, string)>
        {
            (CfgFile.General, "Enabled", Enabled ? "true" : "false"),

            (CfgFile.Categories, "ShortTermMaxDays", ShortMax.ToString(inv)),
            (CfgFile.Categories, "LongTermMinDays", LongMin.ToString(inv)),
        };
        for (int i = 0; i < 4; i++)
        {
            ch.Add((CfgFile.CatSections[i], CfgFile.OccKey, Limits.Fmt(Occ[i])));
            ch.Add((CfgFile.CatSections[i], CfgFile.DurKey, Limits.Fmt(Dur[i])));
        }
        cfg.Set(ch, CfgFile.ObsoleteKeys);
    }
}

/// <summary>Ready-made settings for the preset menu (global + category values; per-type values are kept).</summary>
internal static class Presets
{
    public sealed record Preset(string Name, double[] Occ, double[] Dur);

    public static readonly Preset[] All =
    {
        new("게임 기본값", new double[] { 100, 100, 100, 100 }, new double[] { 100, 100, 100, 100 }),
        new("부상 조금 적게", new double[] { 75, 100, 100, 100 }, new double[] { 100, 100, 100, 100 }),
        new("부상 적게", new double[] { 50, 100, 100, 100 }, new double[] { 100, 100, 100, 100 }),
        new("부상 거의 없음", new double[] { 10, 100, 100, 100 }, new double[] { 100, 100, 100, 100 }),
        new("부상 많게", new double[] { 150, 100, 100, 100 }, new double[] { 100, 100, 100, 100 }),
        new("장기 부상 줄이기", new double[] { 100, 100, 100, 50 }, new double[] { 100, 100, 100, 75 }),
        new("빠른 회복", new double[] { 100, 100, 100, 100 }, new double[] { 70, 100, 100, 100 }),
        new("현실적 (단기↑ 장기↓)", new double[] { 100, 120, 100, 70 }, new double[] { 100, 100, 100, 85 }),
    };

    public const string Custom = "사용자 설정";

    public static string NameFor(EditorSettings s)
    {
        foreach (var p in All)
            if (p.Occ.SequenceEqual(s.Occ) && p.Dur.SequenceEqual(s.Dur) && s.Types.Count == 0) return p.Name;
        return Custom;
    }
}

internal sealed class Injury
{
    public int Id;
    public string Name = "", Short = "", CsvCategory = "";
    public short BaseMin, BaseExt;
    public double BaseOcc;
    public double? AppliedOccPct, AppliedDurPct; // as written by the plugin: percent of original
    public string Korean = "", English = "";
    public int Region = BodyRegions.Other;
    public string Label => Korean != "" ? Korean : Ok(Name) ? Name.Trim() : Ok(Short) ? Short.Trim() : $"(이름 미확인 #{Id})";
    private static bool Ok(string s) => s.Trim().Length >= 2 && s.Any(char.IsLetter);
}

internal static class InjuryCsv
{
    public static List<Injury>? Read(string path)
    {
        var text = AtomicFile.ReadShared(path);
        if (text == null) return null;
        var lines = text.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim() != "").ToList();
        if (lines.Count < 2) return new List<Injury>();
        var head = Split(lines[0]);
        int Col(string n) => head.FindIndex(h => h.Trim().TrimStart('﻿') == n);
        int cId = Col("id"), cName = Col("name"), cShort = Col("short_name"), cCat = Col("category"),
            cMin = Col("base_min_days"), cExt = Col("base_extra_days"), cOcc = Col("base_occ_men"),
            cAo = Col("occ_pct"), cAd = Col("duration_pct"), cAoOld = Col("occ_change_pct"), cAdOld = Col("duration_change_pct");
        if (cId < 0 || cMin < 0 || cExt < 0 || cOcc < 0) return null;
        var res = new List<Injury>();
        var inv = CultureInfo.InvariantCulture;
        foreach (var l in lines.Skip(1))
        {
            var f = Split(l);
            string F(int i) => i >= 0 && i < f.Count ? f[i] : "";
            if (!int.TryParse(F(cId), out var id)) continue;
            short.TryParse(F(cMin), out var mn); short.TryParse(F(cExt), out var ex);
            double.TryParse(F(cOcc), NumberStyles.Float, inv, out var occ);
            double? ao = cAo >= 0 ? Limits.ParsePct(F(cAo)) : Limits.ParsePct(F(cAoOld)) + 100;
            double? ad = cAd >= 0 ? Limits.ParsePct(F(cAd)) : Limits.ParsePct(F(cAdOld)) + 100;
            res.Add(new Injury
            {
                Id = id, Name = F(cName), Short = F(cShort), CsvCategory = F(cCat),
                BaseMin = mn, BaseExt = ex, BaseOcc = occ, AppliedOccPct = ao, AppliedDurPct = ad,
            });
        }
        return res;
    }

    private static List<string> Split(string line)
    {
        var r = new List<string>(); var sb = new StringBuilder(); bool q = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (q) { if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; } else sb.Append(c); }
            else if (c == '"') q = true;
            else if (c == ',') { r.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        r.Add(sb.ToString());
        return r;
    }
}

internal sealed class PluginStatus
{
    public bool Connected;
    public string State = "", Version = "", LastApplied = "";
    public int Types, Changed;

    public static PluginStatus Read(string path)
    {
        var s = new PluginStatus();
        var text = AtomicFile.ReadShared(path);
        if (text == null) return s;
        var d = new Dictionary<string, string>();
        foreach (var l in text.Split('\n')) { var f = l.TrimEnd('\r').Split('\t', 2); if (f.Length == 2) d[f[0]] = f[1]; }
        s.State = d.GetValueOrDefault("state", "");
        s.Version = d.GetValueOrDefault("version", "");
        s.LastApplied = d.GetValueOrDefault("last_applied", "");
        if (d.TryGetValue("types", out var t)) int.TryParse(t, out s.Types);
        if (d.TryGetValue("changed", out var c)) int.TryParse(c, out s.Changed);
        bool fresh = d.TryGetValue("heartbeat", out var hb) &&
                     DateTime.TryParse(hb, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when) &&
                     (DateTime.UtcNow - when.ToUniversalTime()).TotalSeconds < 5;
        bool alive = false;
        if (d.TryGetValue("pid", out var ps) && int.TryParse(ps, out var pid))
        {
            try { using var p = System.Diagnostics.Process.GetProcessById(pid); alive = !p.HasExited; } catch { alive = false; }
        }
        s.Connected = fresh && alive;
        return s;
    }
}
