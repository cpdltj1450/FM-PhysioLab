using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;

namespace FM27InjuryTuner;

[BepInPlugin(Guid, Name, Version)]
public sealed class Plugin : BasePlugin
{
    public const string Guid = "fm27.injurytuner";
    public const string Name = "FM27 Injury Tuner";
    public const string Version = "1.3.0";

    private ConfigEntry<bool> _enabled = null!, _resetCache = null!, _writeList = null!;
    private ConfigEntry<float> _poll = null!;
    private ConfigEntry<int> _shortMax = null!, _longMin = null!;
    private ConfigEntry<float> _gOcc = null!, _gDur = null!, _sOcc = null!, _sDur = null!, _mOcc = null!, _mDur = null!, _lOcc = null!, _lDur = null!;
    private ConfigEntry<string> _rules = null!;

    private Thread? _worker;
    private volatile bool _stop;

    public override void Load()
    {
        var acc = new AcceptableValueRange<float>(OccMinPct, OccMaxPct);
        var accDur = new AcceptableValueRange<float>(DurMinPct, DurMaxPct);

        _enabled = Config.Bind("1. General", "Enabled", true,
            "true = 아래 설정을 적용 / false = 게임 원래 값으로 되돌림 (플러그인을 지우기 전에 false로 두고 세이브를 한 번 불러와 저장하세요)");
        _resetCache = Config.Bind("1. General", "ResetEngineCache", true,
            "확률을 바꾼 뒤 엔진이 캐시해 둔 '부상 확률 합계'를 초기화해 새 값으로 다시 계산하게 합니다. (권장: true)");
        _writeList = Config.Bind("1. General", "WriteInjuryList", true,
            "BepInEx/config/fm27.injurytuner.injuries.csv 에 부상 유형 목록(이름, 분류, 원래/적용 값)을 기록합니다.");
        _poll = Config.Bind("1. General", "CheckIntervalSeconds", 3f,
            new ConfigDescription("게임 데이터를 다시 확인하는 주기(초). 설정 변경은 이와 관계없이 0.5초 안에 감지되어 바로 반영됩니다.", new AcceptableValueRange<float>(1f, 60f)));

        _shortMax = Config.Bind("2. Categories", "ShortTermMaxDays", 14,
            new ConfigDescription("평균 회복 기간(최소일 + 추가일/2)이 이 값 이하이면 '단기 부상'", new AcceptableValueRange<int>(1, 365)));
        _longMin = Config.Bind("2. Categories", "LongTermMinDays", 60,
            new ConfigDescription("평균 회복 기간이 이 값 이상이면 '장기 부상'. 그 사이는 '중기 부상'", new AcceptableValueRange<int>(2, 1000)));

        const string occDesc = "발생 확률(%). 게임 원래 값 = 100. 50 = 절반, 200 = 두 배, 0 = 이 종류는 발생하지 않음";
        const string durDesc = "회복 기간(%). 게임 원래 값 = 100. 50 = 절반, 200 = 두 배";
        _gOcc = Config.Bind("3. All injuries", "OccurrencePercent", 100f, new ConfigDescription("[모든 부상] " + occDesc, acc));
        _gDur = Config.Bind("3. All injuries", "DurationPercent", 100f, new ConfigDescription("[모든 부상] " + durDesc, accDur));
        _sOcc = Config.Bind("4. Short-term", "OccurrencePercent", 100f, new ConfigDescription("[단기 부상] " + occDesc + "\n전체·분류·종류별 값은 서로 곱해집니다 (예: 전체 80, 단기 50 → 40%)", acc));
        _sDur = Config.Bind("4. Short-term", "DurationPercent", 100f, new ConfigDescription("[단기 부상] " + durDesc, accDur));
        _mOcc = Config.Bind("5. Medium-term", "OccurrencePercent", 100f, new ConfigDescription("[중기 부상] " + occDesc, acc));
        _mDur = Config.Bind("5. Medium-term", "DurationPercent", 100f, new ConfigDescription("[중기 부상] " + durDesc, accDur));
        _lOcc = Config.Bind("6. Long-term", "OccurrencePercent", 100f, new ConfigDescription("[장기 부상] " + occDesc, acc));
        _lDur = Config.Bind("6. Long-term", "DurationPercent", 100f, new ConfigDescription("[장기 부상] " + durDesc, accDur));

        _rules = Config.Bind("7. Per-injury overrides", "Rules", "",
            "부상 이름(또는 #ID)별 개별 설정. 형식: 이름=발생%,기간% ; 로 구분 (원래 값 = 100). * 와일드카드 사용 가능. 비워 둔 값은 분류 설정을 그대로 씀.\n" +
            "보통은 편집 창에서 종류별로 정하면 됩니다. 이 규칙은 분류(단기/중기/장기) 값 대신 쓰이고, 전체 값과 편집 창의 종류별 값은 그대로 곱해집니다.\n" +
            "예: Rules = #27=30,80 ; #57=0,");

        Log.LogInfo($"{Name} {Version} 로드됨. 설정 파일: {Config.ConfigFilePath}");

        _worker = new Thread(Worker) { IsBackground = true, Name = "FM27InjuryTuner", Priority = ThreadPriority.BelowNormal };
        _worker.Start();
    }

    public override bool Unload()
    {
        _stop = true;
        return true;
    }

    private void Worker()
    {
        Tuner tuner;
        string dir = Path.GetDirectoryName(Config.ConfigFilePath)!;
        _typesPath = Path.Combine(dir, TypesFileName);
        _statusPath = Path.Combine(dir, StatusFileName);
        try { tuner = new Tuner(Log, dir); }
        catch (Exception ex) { Log.LogError($"초기화 실패, 플러그인을 멈춥니다: {ex}"); return; }


        DateTime cfgTime = MTime(Config.ConfigFilePath), typesTime = DateTime.MinValue;
        LoadTypes(tuner);
        typesTime = MTime(_typesPath);
        int failures = 0;
        var nextTick = DateTime.UtcNow.AddSeconds(5); // let the game finish starting up
        var nextStatus = DateTime.MinValue;
        while (!_stop)
        {
            try
            {
                // Settings files are checked twice a second so edits from the editor window apply almost at once.
                bool changed = false;
                var t = MTime(Config.ConfigFilePath);
                if (t != cfgTime)
                {
                    cfgTime = t;
                    Config.Reload();
                    Log.LogInfo("설정 파일 변경을 감지해 다시 불러왔습니다.");
                    changed = true;
                }
                var tt = MTime(_typesPath);
                if (tt != typesTime)
                {
                    if (LoadTypes(tuner)) { typesTime = tt; changed = true; }
                }
                if (changed) { tuner.RequestCsv(); if (DateTime.UtcNow < nextTick && nextTick - DateTime.UtcNow < TimeSpan.FromSeconds(60)) nextTick = DateTime.UtcNow; }

                if (DateTime.UtcNow >= nextTick)
                {
                    tuner.Tick(Snapshot());
                    failures = 0;
                    nextTick = DateTime.UtcNow.AddSeconds(Math.Clamp(_poll.Value, 1f, 60f));
                }
                if (DateTime.UtcNow >= nextStatus) { WriteStatus(tuner); nextStatus = DateTime.UtcNow.AddSeconds(1); }
            }
            catch (Exception ex)
            {
                failures++;
                Log.LogError($"처리 중 오류 ({failures}/10): {ex.Message}");
                if (failures >= 10) { Log.LogError("오류가 반복되어 플러그인 동작을 멈춥니다. 게임은 계속 정상 진행됩니다."); WriteStatus(tuner, "오류로 멈춤 — LogOutput.log 확인"); return; }
                nextTick = DateTime.UtcNow.AddSeconds(Math.Clamp(_poll.Value, 1f, 60f));
            }
            Thread.Sleep(500);
        }
    }

    // ---- editor window link ----
    public const string TypesFileName = "fm27.injurytuner.types.tsv";
    public const string StatusFileName = "fm27.injurytuner.status.txt";
    private string _typesPath = "", _statusPath = "";
    private Dictionary<int, (float? occ, float? dur)> _types = new();

    private static DateTime MTime(string p)
    {
        try { return File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue; } catch { return DateTime.MinValue; }
    }

    /// <summary>Reads per-type settings written by the editor ("id TAB occ% TAB dur%"). Returns false if the file is busy.</summary>
    private bool LoadTypes(Tuner tuner)
    {
        var d = new Dictionary<int, (float? occ, float? dur)>();
        if (File.Exists(_typesPath))
        {
            string text;
            try
            {
                using var fs = new FileStream(_typesPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, System.Text.Encoding.UTF8);
                text = sr.ReadToEnd();
            }
            catch (IOException) { return false; } // being written right now: try again in 0.5 s
            d = Pct.ParseTypes(text);
        }
        bool first = _types.Count == 0 && d.Count == 0;
        _types = d;
        if (!first) Log.LogInfo($"편집 창의 부상 유형별 설정을 불러왔습니다 ({d.Count}개 유형).");
        return true;
    }

    private void WriteStatus(Tuner tuner, string? overrideState = null)
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("heartbeat\t").AppendLine(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            sb.Append("pid\t").AppendLine(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            sb.Append("version\t").AppendLine(Version);
            sb.Append("state\t").AppendLine(overrideState ?? tuner.State);
            sb.Append("types\t").AppendLine(tuner.TypeCount.ToString(CultureInfo.InvariantCulture));
            sb.Append("changed\t").AppendLine(tuner.ChangedCount.ToString(CultureInfo.InvariantCulture));
            sb.Append("last_applied\t").AppendLine(tuner.LastApplied == default ? "" : tuner.LastApplied.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            var tmp = _statusPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new System.Text.UTF8Encoding(false));
            File.Move(tmp, _statusPath, true);
        }
        catch { /* the editor just shows "no signal"; never disturb the game for this */ }
    }

    private Settings Snapshot()
    {
        var s = new Settings
        {
            Enabled = _enabled.Value,
            ResetEngineCache = _resetCache.Value,
            WriteInjuryList = _writeList.Value,
            ShortMaxDays = _shortMax.Value,
            LongMinDays = Math.Max(_longMin.Value, _shortMax.Value + 1),
        };
        s.Global.Occ = OccMul(_gOcc.Value); s.Global.Dur = DurMul(_gDur.Value);
        s.Short.Occ = OccMul(_sOcc.Value); s.Short.Dur = DurMul(_sDur.Value);
        s.Medium.Occ = OccMul(_mOcc.Value); s.Medium.Dur = DurMul(_mDur.Value);
        s.Long.Occ = OccMul(_lOcc.Value); s.Long.Dur = DurMul(_lDur.Value);
        s.Types = _types;

        foreach (var raw in (_rules.Value ?? "").Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var part = raw.Trim();
            int eq = part.LastIndexOf('=');
            if (eq <= 0) continue;
            string pat = part[..eq].Trim();
            var nums = part[(eq + 1)..].Split(',');
            float? occ = ParseF(nums.Length > 0 ? nums[0] : ""), dur = ParseF(nums.Length > 1 ? nums[1] : "");
            if (occ.HasValue) occ = OccMul(occ.Value);
            if (dur.HasValue) dur = DurMul(dur.Value);
            if (pat.StartsWith("#") && int.TryParse(pat[1..], out var id))
                s.Overrides.Add((null, id, occ, dur, part));
            else if (pat.Length > 0)
                s.Overrides.Add((new Regex("^" + Regex.Escape(pat).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), null, occ, dur, part));
        }
        return s;
    }

    // Settings are percent changes from the game's original value (0 = unchanged); the tuner works with factors.
    private const float OccMinPct = Pct.OccMinPct, OccMaxPct = Pct.OccMaxPct, DurMinPct = Pct.DurMinPct, DurMaxPct = Pct.DurMaxPct;
    private static float OccMul(float pct) => Pct.OccMul(pct);
    private static float DurMul(float pct) => Pct.DurMul(pct);
    private static float? ParseF(string t) => Pct.Parse(t);
}

