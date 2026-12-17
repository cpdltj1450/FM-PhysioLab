using System;
using System.Collections.Generic;
using System.Globalization;

namespace FM27InjuryTuner;

/// <summary>
/// Settings are percentages of the game's original value (100 = unchanged, 50 = half, 200 = double).
/// Also parses the per-type file written by the editor window.
/// </summary>
internal static class Pct
{
    public const float OccMinPct = 0f, OccMaxPct = 2000f, DurMinPct = 5f, DurMaxPct = 1000f;
    public static float OccMul(float pct) => Math.Clamp(pct, OccMinPct, OccMaxPct) / 100f;
    public static float DurMul(float pct) => Math.Clamp(pct, DurMinPct, DurMaxPct) / 100f;

    /// <summary>Marker in the per-type file: values are percent of original (100 = unchanged).</summary>
    public const string TypesFormatMarker = "# format: percent-of-original";

    // Accepts "70", "150%", " 80 % ".
    public static float? Parse(string t)
    {
        t = t.Trim().TrimEnd('%').Trim();
        return float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && float.IsFinite(v) ? v : null;
    }

    /// <summary>
    /// Parses "id TAB occurrence% TAB duration% [TAB # comment]" lines into factors (null = 100%, no change).
    /// Files without the format marker come from v1.1 and hold changes (0 = unchanged); they are converted.
    /// </summary>
    public static Dictionary<int, (float? occ, float? dur)> ParseTypes(string text)
    {
        bool percentOfOriginal = text.Contains(TypesFormatMarker);
        var d = new Dictionary<int, (float? occ, float? dur)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("#") || line.Trim() == "") continue;
            var f = line.Split('\t');
            if (!int.TryParse(f[0].Trim(), out var id) || id < 0) continue;
            float? occ = f.Length > 1 ? Parse(f[1]) : null, dur = f.Length > 2 ? Parse(f[2]) : null;
            if (!percentOfOriginal) { if (occ.HasValue) occ += 100f; if (dur.HasValue) dur += 100f; }
            if (occ == null && dur == null) continue;
            d[id] = (occ.HasValue ? OccMul(occ.Value) : null, dur.HasValue ? DurMul(dur.Value) : null);
        }
        return d;
    }
}
