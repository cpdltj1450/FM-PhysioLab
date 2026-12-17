using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace FM27InjuryTuner;

/// <summary>
/// Locates, at runtime, everything the tuner needs inside the native FM27 engine (game_plugin.dll).
/// Nothing is hard-coded by address: vtables come from RTTI class names, the database global and
/// cache offsets come from a code signature, and the injury record layout is confirmed by checking
/// the engine's own field-setter code. If anything does not match (e.g. after a game update),
/// resolution fails and the tuner stays idle — the game is never modified on a guess.
/// </summary>
internal sealed class GameLayout
{
    public const string ModuleName = "game_plugin.dll";

    // db::INJURY record layout (FM27 27.x). Each one is verified against the engine's setter code.
    public const int OffVtable = 0x00;
    public const int OffId = 0x08;
    public const int OffName = 0x18;       // tag 'Inam' (string pointer)
    public const int OffShortName = 0x20;  // tag 'Isnm'
    public const int OffOccMen = 0x30;     // tag 'Iocr'  float: occurrence rate (men)
    public const int OffOccWomen = 0x34;   // tag 'Iocw'  float: occurrence rate (women)
    public const int OffMinMen = 0x38;     // tag 'Imnd'  int16: minimum days
    public const int OffExtMen = 0x3A;     // tag 'Iexd'  int16: extra (random) days
    public const int OffMinWomen = 0x4C;   // tag 'Wmnd'
    public const int OffExtWomen = 0x4E;   // tag 'Wexd'
    public const int OffCategory = 0x64;   // tag 'icla'  byte
    public const int RecordSize = 0x78;

    /// <summary>Offline test hook only (image mapped without executing it). Never set in game.</summary>
    internal static IntPtr TestModuleBase;

    public IntPtr ModuleBase;
    public long ModuleSize;
    public IntPtr DbGlobal;             // address of the global holding the database pointer
    public int InjuryListOffset;        // db + this -> pointer to std::vector<INJURY*> {begin, end}
    public int ManagerTotalOffset;      // INJURY_MANAGER + this -> cached float sum of occurrence rates
    public IntPtr InjuryVtable;         // db::INJURY
    public IntPtr ManagerVtable;        // INJURY_MANAGER (primary)
    public IntPtr ManagerVtable2;       // INJURY_MANAGER (secondary base at +8)

    private readonly List<(string name, long va, long size, uint ch)> _sections = new();

    private const uint SCN_EXEC = 0x20000000, SCN_WRITE = 0x80000000;

    public static GameLayout? TryResolve(out string error)
    {
        var l = new GameLayout();
        error = "";
        l.ModuleBase = TestModuleBase != IntPtr.Zero ? TestModuleBase : Native.ModuleHandle(ModuleName);
        if (l.ModuleBase == IntPtr.Zero) { error = $"{ModuleName} not loaded yet"; return null; }
        if (!l.ReadSections(out error)) return null;

        // 1) RTTI -> vtables
        var injVts = l.VtablesForClass(".?AVINJURY@db@@");
        if (injVts.Count != 1 || injVts[0].offset != 0) { error = $"RTTI: db::INJURY vtable not found uniquely ({injVts.Count})"; return null; }
        l.InjuryVtable = injVts[0].vtable;

        var mgrVts = l.VtablesForClass(".?AVINJURY_MANAGER@@");
        var v0 = mgrVts.Where(v => v.offset == 0).ToList();
        var v8 = mgrVts.Where(v => v.offset == 8).ToList();
        if (v0.Count != 1 || v8.Count != 1) { error = $"RTTI: INJURY_MANAGER vtables not found ({v0.Count}/{v8.Count})"; return null; }
        l.ManagerVtable = v0[0].vtable;
        l.ManagerVtable2 = v8[0].vtable;

        // 2) Code signature in the engine's random-injury check:
        //    movss xmm0,[rcx+TOTAL] / xorps / ucomiss / jne / jp / mov rax,[rip+DB] / mov rcx,[rax+LIST] / mov rax,[rcx] / mov rcx,[rcx+8]
        int?[] sig = Pat("F3 0F 10 81 ?? ?? ?? ?? 0F 57 C9 0F 2E C1 75 ?? 7A ?? 48 8B 05 ?? ?? ?? ?? 48 8B 88 ?? ?? ?? ?? 48 8B 01 48 8B 49 08");
        var hits = l.FindInCode(sig, 2);
        if (hits.Count != 1) { error = $"code signature matched {hits.Count} times (expected 1)"; return null; }
        long s = hits[0];
        Span<byte> code = stackalloc byte[0x90];
        if (!Native.Read((IntPtr)s, code)) { error = "cannot read signature bytes"; return null; }
        l.ManagerTotalOffset = BinaryPrimitives.ReadInt32LittleEndian(code.Slice(4));
        int rel = BinaryPrimitives.ReadInt32LittleEndian(code.Slice(21));
        l.DbGlobal = (IntPtr)(s + 25 + rel);
        l.InjuryListOffset = BinaryPrimitives.ReadInt32LittleEndian(code.Slice(28));
        // The same function must weight by [record + gender*4 + 0x30]  (mulss xmm2,[r8+r9+30h])
        if (IndexOf(code, Pat("F3 43 0F 59 54 08 30")) < 0) { error = "occurrence-rate offset check failed"; return null; }
        if (l.ManagerTotalOffset is < 0x10 or > 0x1000 || l.InjuryListOffset is < 0 or > 0x1000) { error = "implausible offsets from signature"; return null; }
        if (!l.InModule((long)l.DbGlobal)) { error = "database global outside module"; return null; }

        // 3) Verify record layout against db::INJURY's property setter (vtable slot 2).
        if (!Native.TryReadPtr(l.InjuryVtable + 2 * 8, out var setter) || !l.InModule((long)setter)) { error = "INJURY setter not found"; return null; }
        var setterBytes = new byte[0x600];
        if (!Native.Read(setter, setterBytes)) { error = "cannot read INJURY setter"; return null; }
        string[] mustHave =
        {
            "F3 0F 11 46 30", // movss [rsi+30h],xmm0   Iocr
            "F3 0F 11 46 34", // movss [rsi+34h],xmm0   Iocw
            "66 89 46 38",    // mov [rsi+38h],ax       Imnd
            "66 89 46 3A",    // mov [rsi+3Ah],ax       Iexd
            "66 89 46 4C",    // mov [rsi+4Ch],ax       Wmnd
            "66 89 46 4E",    // mov [rsi+4Eh],ax       Wexd
            "88 46 64",       // mov [rsi+64h],al       icla
            "48 83 C6 18",    // add rsi,18h            Inam
        };
        foreach (var m in mustHave)
            if (IndexOf(setterBytes, Pat(m)) < 0) { error = $"record layout check failed ({m})"; return null; }

        return l;
    }

    public bool InModule(long va) => va >= (long)ModuleBase && va < (long)ModuleBase + ModuleSize;

    /// <summary>True if <paramref name="obj"/> is a live INJURY_MANAGER (both vtables + sane cached total).</summary>
    public bool IsManager(IntPtr obj)
    {
        if (obj == IntPtr.Zero || InModule((long)obj)) return false;
        return Native.TryReadPtr(obj, out var v0) && v0 == ManagerVtable &&
               Native.TryReadPtr(obj + 8, out var v1) && v1 == ManagerVtable2 &&
               Native.TryRead<float>(obj + ManagerTotalOffset, out var t) && float.IsFinite(t) && t >= 0 && t < 1e12f;
    }

    /// <summary>
    /// Finds the engine's global that points to the INJURY_MANAGER singleton by scanning only this module's
    /// own data sections (never the heap, so copies of the vtable values elsewhere can't be mistaken for it).
    /// Returns every global that currently points to a valid manager.
    /// </summary>
    public List<IntPtr> FindManagerGlobals()
    {
        var res = new List<IntPtr>();
        const int Chunk = 1 << 20;
        var buf = new byte[Chunk];
        long modLo = (long)ModuleBase, modHi = modLo + ModuleSize;
        foreach (var (va, size) in DataSections())
            foreach (var (rs, rlen) in Native.ReadableRegions(va, va + size))
                for (long off = 0; off < rlen; off += Chunk)
                {
                    int n = (int)Math.Min(Chunk, rlen - off) & ~7;
                    if (n <= 0 || !Native.Read(rs + (nint)off, buf.AsSpan(0, n))) continue;
                    for (int i = 0; i < n; i += 8)
                    {
                        long q = BitConverter.ToInt64(buf, i);
                        if (q < 0x10000 || q > 0x7FFF_FFFF_FFF0 || (q & 7) != 0 || (q >= modLo && q < modHi)) continue;
                        if (IsManager((IntPtr)q)) res.Add(rs + (nint)(off + i));
                    }
                }
        return res;
    }

    private bool ReadSections(out string error)
    {
        error = "";
        var hdr = new byte[0x1000];
        if (!Native.Read(ModuleBase, hdr)) { error = "cannot read PE header"; return false; }
        int pe = BinaryPrimitives.ReadInt32LittleEndian(hdr.AsSpan(0x3C));
        if (pe <= 0 || pe > 0xE00 || hdr[pe] != 'P' || hdr[pe + 1] != 'E') { error = "bad PE header"; return false; }
        int nsec = BinaryPrimitives.ReadUInt16LittleEndian(hdr.AsSpan(pe + 6));
        int optSize = BinaryPrimitives.ReadUInt16LittleEndian(hdr.AsSpan(pe + 20));
        int opt = pe + 24;
        ModuleSize = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(opt + 56));
        int so = opt + optSize;
        for (int i = 0; i < nsec && so + i * 40 + 40 <= hdr.Length; i++)
        {
            int p = so + i * 40;
            string n = Encoding.ASCII.GetString(hdr, p, 8).TrimEnd('\0');
            uint vs = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(p + 8));
            uint va = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(p + 12));
            uint ch = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(p + 36));
            _sections.Add((n, (long)ModuleBase + va, vs, ch));
        }
        if (_sections.Count == 0) { error = "no sections"; return false; }
        return true;
    }

    private IEnumerable<(long va, long size)> DataSections() => _sections.Where(s => (s.ch & SCN_EXEC) == 0).Select(s => (s.va, s.size));
    // Plain code only (execute, not writable). Self-modifying/protected regions (RWX) are skipped.
    private IEnumerable<(long va, long size)> CodeSections() => _sections.Where(s => (s.ch & SCN_EXEC) != 0 && (s.ch & SCN_WRITE) == 0).Select(s => (s.va, s.size));

    // ---------- RTTI ----------
    private List<(IntPtr vtable, int offset)> VtablesForClass(string mangled)
    {
        var res = new List<(IntPtr, int)>();
        var nameBytes = Encoding.ASCII.GetBytes(mangled + "\0").Select(b => (int?)b).ToArray();
        foreach (long strVa in Find(DataSections(), nameBytes, 1, 4))
        {
            uint tdRva = (uint)(strVa - 16 - (long)ModuleBase);
            // CompleteObjectLocator: {sig=1, offset, cdOffset, pTypeDescriptor, pClassDescriptor, pSelf} (RVAs)
            var tdPat = new int?[4];
            for (int i = 0; i < 4; i++) tdPat[i] = (int)((tdRva >> (8 * i)) & 0xFF);
            foreach (long tdRef in Find(DataSections(), tdPat, 4, 64))
            {
                long col = tdRef - 12;
                if (!Native.TryRead<uint>((IntPtr)col, out var sigv) || sigv != 1) continue;
                if (!Native.TryRead<uint>((IntPtr)(col + 20), out var self) || self != (uint)(col - (long)ModuleBase)) continue;
                Native.TryRead<int>((IntPtr)(col + 4), out var off);
                long colVa = col;
                var qp = new int?[8];
                for (int i = 0; i < 8; i++) qp[i] = (int)((colVa >> (8 * i)) & 0xFF);
                foreach (long meta in Find(DataSections(), qp, 8, 8))
                    res.Add(((IntPtr)(meta + 8), off));
            }
        }
        return res;
    }

    // ---------- pattern search ----------
    private List<long> FindInCode(int?[] pat, int max) => Find(CodeSections(), pat, 1, max).ToList();

    private static List<long> Find(IEnumerable<(long va, long size)> ranges, int?[] pat, int align, int max)
    {
        var results = new List<long>();
        int found = 0;
        // anchor: first run of fixed bytes
        int a0 = Array.FindIndex(pat, b => b.HasValue);
        int a1 = a0; while (a1 < pat.Length && pat[a1].HasValue) a1++;
        var anchor = pat.Skip(a0).Take(a1 - a0).Select(b => (byte)b!.Value).ToArray();
        const int Chunk = 4 << 20;
        var buf = new byte[Chunk + pat.Length];
        foreach (var (rva, rsize) in ranges)
        {
            foreach (var (rs, rlen) in Native.ReadableRegions(rva, rva + rsize))
            {
                for (long off = 0; off < rlen; off += Chunk)
                {
                    int want = (int)Math.Min(Chunk + pat.Length - 1, rlen - off);
                    if (want < pat.Length) break;
                    var span = buf.AsSpan(0, want);
                    if (!Native.Read(rs + (nint)off, span)) continue;
                    int pos = 0;
                    while (pos <= want - anchor.Length)
                    {
                        int i = span.Slice(pos).IndexOf(anchor);
                        if (i < 0) break;
                        int start = pos + i - a0;
                        pos += i + 1;
                        if (start < 0 || start + pat.Length > want) continue;
                        if (start >= Chunk) continue; // handled by next chunk
                        long va = (long)rs + off + start;
                        if (va % align != 0) continue;
                        if (!Match(span, start, pat)) continue;
                        results.Add(va);
                        if (++found >= max) return results;
                    }
                }
            }
        }
        return results;
    }

    private static bool Match(ReadOnlySpan<byte> s, int at, int?[] pat)
    {
        for (int k = 0; k < pat.Length; k++) if (pat[k].HasValue && s[at + k] != pat[k]!.Value) return false;
        return true;
    }

    private static int IndexOf(ReadOnlySpan<byte> s, int?[] pat)
    {
        for (int i = 0; i + pat.Length <= s.Length; i++) if (Match(s, i, pat)) return i;
        return -1;
    }

    private static int?[] Pat(string hex) =>
        hex.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => t == "??" ? (int?)null : Convert.ToInt32(t, 16)).ToArray();
}
