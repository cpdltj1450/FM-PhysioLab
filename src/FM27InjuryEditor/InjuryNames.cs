namespace FM27InjuryEditor;

/// <summary>
/// FM27's own Korean injury names, exactly as the game shows them, for its 136 injury types.
/// Extracted from the game's database text (shared/data/database/db/2700/2700_fm/lang_db.dat, the Korean
/// injury table that sits next to the English one). The in-game injury id is the entry's position in those
/// tables (0..135). Each entry also carries the game's original min/extra days so a database update that
/// reorders injuries is detected instead of silently showing wrong names.
/// </summary>
internal static class InjuryNames
{
    public readonly record struct Entry(string En, string Ko, short Min, short Ext);

    public static readonly Entry[] ById =
    {
        new("cold", "감기", 1, 3),   // 0
        new("flu", "유행성 독감", 7, 5),
        new("virus", "바이러스 감염", 7, 7),
        new("food poisoning", "식중독", 3, 4),
        new("serious viral infection", "악성 바이러스 감염", 170, 20),
        new("twisted ankle", "접질린 발목", 5, 16),
        new("sprained ankle ligaments", "발목 인대 염좌", 7, 12),
        new("sprained foot", "삔 발", 10, 15),
        new("bruised toe", "발가락 타박상", 5, 5),
        new("bruised heel", "발꿈치 타박상", 5, 10),
        new("broken toe", "발가락뼈 골절", 45, 15),   // 10
        new("moderately sprained ankle ligaments", "중등도 발목 인대 염좌", 20, 20),
        new("partially torn Achilles tendon", "아킬레스건 부분 파열", 60, 60),
        new("partially torn ankle ligaments", "발목 인대 파열", 41, 29),
        new("fractured ankle", "발목 골절", 60, 60),
        new("foot stress fracture", "발 피로 골절", 42, 60),
        new("bruised shin", "정강이 타박상", 1, 3),
        new("calf strain", "종아리 염좌", 15, 15),
        new("partially torn calf muscle", "종아리 근육 부분 파열", 60, 60),
        new("cut leg", "다리 찰과상", 5, 12),
        new("shin splints", "정강이 염증", 14, 90),   // 20
        new("badly fractured lower leg", "중증 하퇴 골절", 120, 140),
        new("sprained knee ligaments", "무릎 인대 염좌", 15, 15),
        new("moderate knee ligament sprain", "중등도 무릎 인대 염좌", 30, 30),
        new("patellar fracture", "슬개골 골절", 30, 30),
        new("torn medial meniscus", "무릎 연골 파열", 60, 60),
        new("torn knee ligaments", "무릎 인대 파열", 60, 60),
        new("torn anterior cruciate ligament", "전방 십자 인대 파열", 180, 180),
        new("hamstring strain", "햄스트링 염좌", 8, 13),
        new("bruised thigh", "대퇴부 타박상", 3, 5),
        new("moderate thigh strain", "중등도 허벅지 염좌", 22, 23),   // 30
        new("partially torn hamstring", "햄스트링 부분 파열", 46, 44),
        new("gashed upper leg", "허벅지 찰과상", 5, 10),
        new("badly fractured femur", "중증 대퇴골 골절", 120, 240),
        new("moderate groin strain", "중등도 서혜부 염좌", 21, 25),
        new("partially torn groin", "서혜부 근육 부분 파열", 46, 44),
        new("hip injury", "엉덩이 부상", 50, 100),
        new("fractured pelvis", "골반뼈 골절", 90, 150),
        new("bruised ribs", "갈비뼈 타박상", 1, 3),
        new("strained pectoral muscle", "흉근 염좌", 7, 14),
        new("back strain", "등 근육 염좌", 14, 14),   // 40
        new("fractured ribs", "갈비뼈 골절", 14, 30),
        new("badly fractured ribs", "중증 늑골 골절", 30, 60),
        new("slipped disc", "허리 디스크 부상", 10, 30),
        new("damaged spine", "척추뼈 부상", 45, 290),
        new("stubbed finger", "손가락 접지름", 1, 3),
        new("cut hand", "손 찰과상", 3, 5),
        new("badly fractured finger", "중증 손가락 골절", 28, 28),
        new("fractured hand", "손 골절", 28, 28),
        new("sprained wrist ligaments", "손목 염좌", 7, 7),
        new("sprained elbow ligaments", "팔꿈치 인대 염좌", 20, 20),   // 50
        new("fractured wrist", "손목 골절", 14, 28),
        new("cut arm", "팔 찰과상", 3, 5),
        new("fractured lower arm", "팔 골절", 42, 42),
        new("badly fractured wrist", "심한 손목뼈 골절", 42, 28),
        new("badly fractured lower arm", "심한 전완 골절", 60, 60),
        new("damaged shoulder", "어깨 부상", 7, 21),
        new("dislocated shoulder", "어깨 탈구", 45, 45),
        new("neck strain", "목 근육 결림", 5, 15),
        new("damaged neck", "목 부상", 14, 21),
        new("fractured collarbone", "쇄골 골절", 42, 42),   // 60
        new("bruised head", "머리 타박상", 5, 5),
        new("facial laceration", "얼굴 열상", 3, 10),
        new("head laceration", "두피 열상", 3, 10),
        new("bruised jaw", "턱 타박상", 3, 5),
        new("concussion", "뇌진탕", 14, 5),
        new("fractured nose", "코뼈 골절", 5, 10),
        new("fractured jaw", "턱뼈 골절", 28, 14),
        new("dislocated jaw", "턱 탈구", 42, 42),
        new("fractured cheekbone", "광대뼈 골절", 14, 28),
        new("badly fractured cheekbone", "중증 광대뼈 골절", 42, 42),   // 70
        new("badly fractured jaw", "중증 턱뼈 골절", 42, 70),
        new("fractured skull", "두개골 골절", 60, 180),
        new("arthritis", "관절염", 14, 90),
        new("hernia", "탈장", 14, 28),
        new("double hernia", "이중 탈장", 40, 90),
        new("strained Achilles tendon", "아킬레스건 염좌", 15, 15),
        new("sports hernia", "스포츠 탈장", 25, 30),
        new("knee tendonitis", "무릎 건염", 10, 10),
        new("whiplash", "목 통증", 3, 5),
        new("lower back stress fracture", "요추 피로 골절", 35, 35),   // 80
        new("blood clot", "혈전", 50, 100),
        new("abdominal strain", "복부 근육 염좌", 14, 21),
        new("blisters", "물집", 3, 7),
        new("bruised ankle", "발목 타박상", 1, 3),
        new("Achilles tendonitis", "아킬레스건염", 1, 5),
        new("fractured toe", "발가락뼈 골절", 15, 45),
        new("bruised foot", "발 타박상", 1, 3),
        new("tight groin", "서혜부 긴장", 1, 3),
        new("groin strain", "서혜부 염좌", 8, 12),
        new("bruised knee", "무릎 타박상", 1, 3),   // 90
        new("twisted knee", "무릎 염좌", 3, 5),
        new("tight calf", "종아리근육 경직", 1, 3),
        new("moderate calf muscle strain", "중등도 종아리 근육 염좌", 30, 30),
        new("tight hamstring", "햄스트링 긴장", 1, 3),
        new("tight thigh", "허벅지 부상", 1, 3),
        new("moderate hamstring strain", "중등도 햄스트링 염좌", 22, 23),
        new("thigh strain", "허벅지 염좌", 4, 16),
        new("partially torn thigh", "허벅지 근육 부분 파열", 46, 45),
        new("moderate abdominal strain", "중등도 복부 근육 염좌", 7, 14),
        new("torn abdominal muscle", "복부근육 파열", 60, 30),   // 100
        new("back muscle strain", "등 근육 염좌", 7, 15),
        new("severe back muscle strain", "중증 등 근육 염좌", 21, 90),
        new("pectoral tendonitis", "대흉근 힘줄염", 3, 5),
        new("torn pectoral", "대흉근 파열", 30, 60),
        new("bruised hand", "손 타박상", 1, 3),
        new("fractured finger", "손가락 골절", 14, 14),
        new("wrist tendonitis", "손목 건염", 1, 3),
        new("torn wrist ligaments", "손목 인대 파열", 28, 28),
        new("fractured upper arm", "팔 골절", 42, 60),
        new("badly fractured upper arm", "심한 상완 골절", 60, 72),   // 110
        new("bruised shoulder", "어깨 타박상", 3, 5),
        new("fractured lower leg", "종아리 골절", 60, 60),
        new("fractured femur", "대퇴골 골절", 60, 120),
        new("plantar fasciitis", "족저근막염", 10, 30),
        new("moderately strained Achilles tendon", "중등도 아킬레스건 염좌", 31, 30),
        new("ruptured Achilles tendon", "아킬레스건 파열", 180, 180),
        new("displaced ankle fracture", "발목 골절 탈구", 90, 90),
        new("ruptured ankle ligaments", "발목 인대 파열", 71, 50),
        new("severe lower back stress fracture", "중증 하부 요추 골절", 70, 70),
        new("dislocated finger", "손가락 탈구", 14, 24),   // 120
        new("fractured metatarsal", "중족골 골절", 42, 20),
        new("ruptured groin", "서혜부 파열", 90, 30),
        new("ruptured hamstring", "햄스트링 파열", 90, 21),
        new("pelvic stress fracture", "골반 피로 골절", 42, 60),
        new("torn lateral meniscus", "무릎 연골 파열", 120, 120),
        new("ruptured patellar tendon", "슬개건 파열", 240, 240),
        new("torn posterior cruciate ligament", "후방 십자 인대 파열", 60, 90),
        new("patella dislocation", "슬개골 탈구", 80, 30),
        new("fractured displaced fibula", "종아리 골절 탈구", 90, 90),
        new("fractured displaced tibia", "정강이 골절 탈구", 120, 120),   // 130
        new("ruptured thigh", "허벅지 근육 파열", 91, 28),
        new("gluteal muscle strain", "소둔근 염좌", 10, 30),
        new("quad tendonitis", "대퇴 사두건염", 4, 10),
        new("quad strain", "대퇴 사두근 염좌", 15, 25),
        new("ruptured quad", "대퇴 사두근 파열", 60, 60),
    };

    /// <summary>Body region of each injury id (see <see cref="BodyRegions"/>).</summary>
    private static readonly byte[] RegionById =
    {
        7, 7, 7, 7, 7, 6, 6, 6, 6, 6,   //   0 감기 … 발꿈치 타박상
        6, 6, 6, 6, 6, 6, 6, 6, 6, 6,   //  10 발가락뼈 골절 … 다리 찰과상
        6, 6, 5, 5, 5, 5, 5, 5, 4, 4,   //  20 정강이 염증 … 대퇴부 타박상
        4, 4, 4, 4, 3, 3, 3, 3, 2, 2,   //  30 허벅지 염좌 … 흉근 염좌
        3, 2, 2, 3, 3, 2, 2, 2, 2, 2,   //  40 등 근육 염좌 … 손목 염좌
        2, 2, 2, 2, 2, 2, 2, 2, 1, 1,   //  50 팔꿈치 … 목 부상
        2, 1, 1, 1, 1, 1, 1, 1, 1, 1,   //  60 쇄골 골절 … 광대뼈 골절
        1, 1, 1, 7, 3, 3, 6, 3, 5, 1,   //  70 중증 광대뼈 … 목 통증
        3, 7, 3, 6, 6, 6, 6, 6, 3, 3,   //  80 요추 피로 골절 … 서혜부 염좌
        5, 5, 6, 6, 4, 4, 4, 4, 4, 3,   //  90 무릎 타박상 … 중등도 복부 근육 염좌
        3, 3, 3, 2, 2, 2, 2, 2, 2, 2,   // 100 복부근육 파열 … 팔 골절(위팔)
        2, 2, 6, 4, 6, 6, 6, 6, 6, 3,   // 110 심한 상완 골절 … 중증 하부 요추 골절
        2, 6, 3, 4, 3, 5, 5, 5, 5, 6,   // 120 손가락 탈구 … 종아리 골절 탈구
        6, 4, 3, 4, 4, 4,               // 130 정강이 골절 탈구 … 대퇴 사두근 파열
    };

    private static readonly Dictionary<string, int> ByEnglish =
        ById.Select((e, i) => (e, i)).GroupBy(t => t.e.En.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().i);

    /// <summary>
    /// Fills Korean/English names and body regions. An English name read from the game wins;
    /// otherwise the id is used, but only when the game's original recovery days confirm that the table lines up.
    /// </summary>
    public static void Apply(List<Injury> list)
    {
        int idMatches = list.Count(i => i.Id >= 0 && i.Id < ById.Length && ById[i.Id].Min == i.BaseMin && ById[i.Id].Ext == i.BaseExt);
        // most entries agree → the table is in the same order (single values may differ after a balance patch)
        bool trustIds = list.Count > 0 && idMatches >= list.Count * 0.9;
        foreach (var i in list)
        {
            i.Korean = ""; i.English = ""; i.Region = BodyRegions.Other;
            int at = -1;
            var en = (i.Name ?? "").Trim();
            if (en != "" && ByEnglish.TryGetValue(en.ToLowerInvariant(), out var byName)) at = byName;
            // a single row matching by chance (many injuries share e.g. 1–4 days) is not proof, so ids are only
            // used when the whole table lines up
            else if (trustIds && i.Id >= 0 && i.Id < ById.Length) at = i.Id;
            if (at < 0) continue;
            i.Korean = ById[at].Ko; i.English = ById[at].En; i.Region = RegionById[at];
        }
    }

    public static int TableSize => ById.Length;
    public static int RegionTableSize => RegionById.Length;
}

internal static class BodyRegions
{
    public const int All = 0, HeadNeck = 1, UpperArm = 2, BackPelvis = 3, Thigh = 4, Knee = 5, LowerLegFoot = 6, Other = 7;
    public static readonly string[] Names = { "전체 부상", "머리·목", "상체·팔", "허리·골반", "허벅지", "무릎", "종아리·발목·발", "질병·기타" };
}
