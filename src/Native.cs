using System.Runtime.InteropServices;
using System.Text;
namespace WhatWasThat;

static unsafe class Native
{
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32")] public static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);

    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint a, bool i, int pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref int n);
    [DllImport("kernel32")] static extern bool GetProcessTimes(IntPtr h, out long c, out long e, out long k, out long u);
    [DllImport("ntdll")] static extern int NtQueryInformationProcess(IntPtr h, int c, byte* buf, int n, out int need);
    [DllImport("kernel32")] static extern IntPtr CreateToolhelp32Snapshot(uint f, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool First(IntPtr s, ref PROCESSENTRY32 e);
    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Next(IntPtr s, ref PROCESSENTRY32 e);

    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManager(string? m, string? d, uint a);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern IntPtr OpenService(IntPtr m, string n, uint a);
    [DllImport("advapi32")] static extern bool QueryServiceStatusEx(IntPtr s, int l, uint* b, int n, out int need);
    [DllImport("advapi32")] static extern bool CloseServiceHandle(IntPtr h);

    public struct POINT { public int X, Y; }
    public struct RECT { public int L, T, R, B; }
    public struct MSG { public IntPtr hwnd; public uint msg; public IntPtr w, l; public uint time; public POINT pt; public uint priv; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32
    {
        public int Size, Usage, Pid; public IntPtr Heap; public int Module, Threads, Parent, Pri, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe;
    }

    public static string ClassOf(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    public static string TextOf(IntPtr h) { var s = new StringBuilder(512); InternalGetWindowText(h, s, 512); return s.ToString(); }
    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out var v, 4) == 0 && v != 0;

    public static List<(int pid, int parent, string exe)> Processes()
    {
        var list = new List<(int, int, string)>(400);
        var snap = CreateToolhelp32Snapshot(2, 0);
        if (snap == -1) return list;
        var e = new PROCESSENTRY32 { Size = Marshal.SizeOf<PROCESSENTRY32>() };
        for (var ok = First(snap, ref e); ok; ok = Next(snap, ref e)) list.Add((e.Pid, e.Parent, e.Exe));
        CloseHandle(snap);
        return list;
    }

    public static (string path, string cmd, DateTime? start) Describe(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == 0) return ("", "", null);
        try
        {
            var s = new StringBuilder(1024); var n = 1024;
            var path = QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : "";
            DateTime? start = GetProcessTimes(h, out var c, out _, out _, out _) ? DateTime.FromFileTime(c) : null;
            var cmd = "";
            NtQueryInformationProcess(h, 60, null, 0, out var need);
            if (need is > 0 and < 1 << 20)
            {
                var buf = new byte[need];
                fixed (byte* p = buf)
                    if (NtQueryInformationProcess(h, 60, p, need, out _) == 0)
                        cmd = new string(*(char**)(p + 8), 0, *(ushort*)p / 2);
            }
            return (path, cmd, start);
        }
        finally { CloseHandle(h); }
    }

    public static int ServicePid(string name)
    {
        var m = OpenSCManager(null, null, 1);
        if (m == 0) return -1;
        var s = OpenService(m, name, 4);
        var b = stackalloc uint[9];
        var pid = s != 0 && QueryServiceStatusEx(s, 0, b, 36, out _) ? (int)b[7] : -1;
        if (s != 0) CloseServiceHandle(s);
        CloseServiceHandle(m);
        return pid;
    }
}
