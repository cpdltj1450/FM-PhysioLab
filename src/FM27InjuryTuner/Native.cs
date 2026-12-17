using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FM27InjuryTuner;

/// <summary>
/// Crash-safe access to the game's own memory.
/// Every read/write goes through Read/WriteProcessMemory on the current process, so an invalid
/// address returns false instead of raising an access violation (which .NET cannot catch).
/// Writes are only performed on committed, private/heap pages that are already PAGE_READWRITE,
/// so code pages are never touched.
/// </summary>
internal static unsafe class Native
{
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_PRIVATE = 0x20000;
    private const uint PAGE_NOACCESS = 0x01;
    private const uint PAGE_READONLY = 0x02;
    private const uint PAGE_READWRITE = 0x04;
    private const uint PAGE_WRITECOPY = 0x08;
    private const uint PAGE_EXECUTE_READ = 0x20;
    private const uint PAGE_EXECUTE_READWRITE = 0x40;
    private const uint PAGE_EXECUTE_WRITECOPY = 0x80;
    private const uint PAGE_GUARD = 0x100;

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string lpModuleName);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, void* lpBuffer, nuint nSize, out nuint lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, void* lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);

    [DllImport("kernel32.dll")]
    private static extern nuint VirtualQuery(IntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer, nuint dwLength);

    private static readonly IntPtr Self = GetCurrentProcess();

    public static IntPtr ModuleHandle(string name) => GetModuleHandleW(name);

    /// <summary>
    /// True if every byte of [addr, addr+size) is committed, readable and NOT a guard page.
    /// (Touching a guard page — e.g. a thread's stack guard — would disarm it, so we never read one.)
    /// </summary>
    public static bool IsReadableRange(IntPtr addr, long size)
    {
        long a = (long)addr, end = a + size;
        if (a < 0x10000 || end > 0x7FFF_FFFF_FFFF || size <= 0) return false;
        while (a < end)
        {
            if (VirtualQuery((IntPtr)a, out var mbi, (nuint)sizeof(MEMORY_BASIC_INFORMATION)) == 0) return false;
            if (mbi.State != MEM_COMMIT || !IsReadable(mbi.Protect)) return false;
            long re = (long)mbi.BaseAddress + (long)mbi.RegionSize;
            if (re <= a) return false;
            a = re;
        }
        return true;
    }

    public static bool Read(IntPtr addr, Span<byte> dst)
    {
        if (addr == IntPtr.Zero || dst.Length == 0 || !IsReadableRange(addr, dst.Length)) return false;
        fixed (byte* p = dst)
            return ReadProcessMemory(Self, addr, p, (nuint)dst.Length, out var n) && n == (nuint)dst.Length;
    }

    public static bool TryRead<T>(IntPtr addr, out T value) where T : unmanaged
    {
        T v = default;
        bool ok = addr != IntPtr.Zero && IsReadableRange(addr, sizeof(T)) &&
                  ReadProcessMemory(Self, addr, &v, (nuint)sizeof(T), out var n) && n == (nuint)sizeof(T);
        value = v;
        return ok;
    }

    public static bool TryReadPtr(IntPtr addr, out IntPtr value)
    {
        bool ok = TryRead<long>(addr, out var v);
        value = ok ? (IntPtr)v : IntPtr.Zero;
        return ok;
    }

    /// <summary>True if [addr, addr+size) lies in committed memory that is plainly read/write (not code, not guard).</summary>
    public static bool IsWritableData(IntPtr addr, int size)
    {
        if (VirtualQuery(addr, out var mbi, (nuint)sizeof(MEMORY_BASIC_INFORMATION)) == 0) return false;
        if (mbi.State != MEM_COMMIT) return false;
        if ((mbi.Protect & PAGE_GUARD) != 0) return false;
        uint prot = mbi.Protect & 0xFF;
        if (prot != PAGE_READWRITE && prot != PAGE_WRITECOPY) return false;
        long end = (long)mbi.BaseAddress + (long)mbi.RegionSize;
        return (long)addr + size <= end;
    }

    public static bool TryWrite<T>(IntPtr addr, T value) where T : unmanaged
    {
        if (addr == IntPtr.Zero || !IsWritableData(addr, sizeof(T))) return false;
        return WriteProcessMemory(Self, addr, &value, (nuint)sizeof(T), out var n) && n == (nuint)sizeof(T);
    }

    public static bool IsReadable(uint protect)
    {
        if ((protect & PAGE_GUARD) != 0) return false;
        uint p = protect & 0xFF;
        return p is PAGE_READONLY or PAGE_READWRITE or PAGE_WRITECOPY or PAGE_EXECUTE_READ or PAGE_EXECUTE_READWRITE or PAGE_EXECUTE_WRITECOPY;
    }

    /// <summary>Enumerate committed, readable regions intersecting [start, end).</summary>
    public static List<(IntPtr start, long size)> ReadableRegions(long start, long end)
    {
        var res = new List<(IntPtr, long)>();
        long a = start;
        while (a < end)
        {
            if (VirtualQuery((IntPtr)a, out var mbi, (nuint)sizeof(MEMORY_BASIC_INFORMATION)) == 0) break;
            long rb = (long)mbi.BaseAddress, rs = (long)mbi.RegionSize;
            if (rs <= 0) break;
            long re = rb + rs;
            if (mbi.State == MEM_COMMIT && IsReadable(mbi.Protect))
            {
                long s = Math.Max(rb, start), e = Math.Min(re, end);
                if (e > s) res.Add(((IntPtr)s, e - s));
            }
            a = re;
        }
        return res;
    }

}
