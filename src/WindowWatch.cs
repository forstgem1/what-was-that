using static WhatWasThat.Native;
namespace WhatWasThat;

/// Watches windows appear, vanish and come to the front, and decides whether the person caused it.
static class WindowWatch
{
    static readonly Dictionary<IntPtr, Happening> open = [];
    static readonly WinEventProc proc = OnEvent;   // keep a reference so the GC does not collect it
    static IntPtr front;
    static Proc? frontProc, prevProc;
    static readonly HashSet<IntPtr> known = [];   // windows that already existed
    static DateTime lastGone;

    static readonly HashSet<string> boring = new(StringComparer.OrdinalIgnoreCase)
    {
        "tooltips_class32", "#32768", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "ForegroundStaging",
        "XamlExplorerHostIslandWindow", "TaskListThumbnailWnd", "MultitaskingViewFrame", "TopLevelWindowForOverflowXamlIsland",
        "MSCTFIME UI", "IME", "SysShadow", "Shell_InputSwitchTopLevelWindow", "NotifyIconOverflowWindow", "EdgeUiInputTopWndClass",
        "PseudoConsoleWindow", "CEF-OSC-WIDGET", "SysDragImage",
    };
    static readonly HashSet<string> shells = ["explorer", "searchhost", "startmenuexperiencehost", "shellexperiencehost", "shellhost", "textinputhost", "lockapp",
        "iluvrabar", "horizon", "orbitui", "iluvralauncher"];

    // When something was last pressed. Which keys they were is never stored.
    static readonly object inputGate = new();
    static readonly Queue<DateTime> inputs = new();
    static DateTime click, switchKey;
    static IntPtr clickRoot;

    public static void Start()
    {
        front = GetForegroundWindow();
        EnumWindows((h, _) => { known.Add(h); return true; }, 0);
        GetWindowThreadProcessId(front, out var pid); frontProc = Processes.Get(pid);
        new Thread(() =>
        {
            SetWinEventHook(3, 3, 0, proc, 0, 0, 2);
            SetWinEventHook(0x8001, 0x8003, 0, proc, 0, 0, 2);
            SetWinEventHook(0x8017, 0x8018, 0, proc, 0, 0, 2);
            while (GetMessage(out var m, 0, 0, 0) > 0) DispatchMessage(ref m);
        }) { IsBackground = true, Name = "windows", Priority = ThreadPriority.AboveNormal }.Start();
        new Thread(() =>
        {
            for (var i = 0; ; i++)
            {
                try { PollInput(); if (i % 5 == 0) Processes.Scan(); } catch { }
                Thread.Sleep(40);
            }
        }) { IsBackground = true, Name = "poll" }.Start();
    }

    static void PollInput()
    {
        static bool Hit(int k) => GetAsyncKeyState(k) != 0;
        bool mouse = Hit(1) | Hit(2) | Hit(4), sw = Hit(0x12) | Hit(0x5B) | Hit(0x5C), key = Hit(0x0D) | Hit(0x20) | Hit(0x1B) | Hit(0x11);
        if (!(mouse || sw || key)) return;
        lock (inputGate)
        {
            var now = DateTime.Now;
            inputs.Enqueue(now);
            while (now - inputs.Peek() > TimeSpan.FromSeconds(40)) inputs.Dequeue();
            if (sw) switchKey = now;
            if (mouse) { click = now; GetCursorPos(out var p); clickRoot = GetAncestor(WindowFromPoint(p), 2); }
        }
    }

    static bool ByUser(IntPtr hwnd, Proc? who)
    {
        lock (inputGate)
        {
            var now = DateTime.Now;
            bool Near(DateTime t, double s) => now - t < TimeSpan.FromSeconds(s);
            if (Near(switchKey, 1.5)) return true;                                   // Alt+Tab, Win
            if (Near(click, 1.2))
            {
                if (clickRoot == hwnd) return true;
                GetWindowThreadProcessId(clickRoot, out var cp);
                if (cp == Environment.ProcessId || Processes.Get(cp) is { } c && shells.Contains(c.Key)) return true;
            }
            var any = inputs.Count > 0 && Near(inputs.Last(), 1.2);
            if (who == null) return false;
            var chain = who.Chain();
            if (any && frontProc != null && (chain.Contains(frontProc) || frontProc.Key == who.Key)) return true;   // the active program reacted to input
            // Started by the person from Explorer, it was just slow to load
            if (now - who.Start < TimeSpan.FromSeconds(30) && chain.Skip(1).Any(p => shells.Contains(p.Key)))
            {
                var root = chain.TakeWhile(p => !shells.Contains(p.Key)).Last();
                return root.Pid != Environment.ProcessId && inputs.Any(t => (root.Start - t).TotalSeconds is > -.3 and < 2.5);
            }
            return false;
        }
    }

    static bool Interesting(IntPtr h)
    {
        if (h == 0 || GetAncestor(h, 2) != h || !IsWindowVisible(h) || Cloaked(h)) return false;
        var cls = ClassOf(h);
        if (cls == "" || boring.Contains(cls)) return false;
        long style = GetWindowLongPtr(h, -16), ex = GetWindowLongPtr(h, -20);
        if ((ex & 0x08000080) != 0) return false;                       // tool and non-activating windows
        if ((ex & 0x20) != 0) return false;                             // click-through overlays
        if (GetWindow(h, 4) != 0 && (style & 0xC00000) != 0xC00000) return false;   // tooltips and menus of other windows
        return GetWindowRect(h, out var r) && r.R - r.L >= 80 && r.B - r.T >= 40;
    }

    static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0 || hwnd == 0) return;
        try
        {
            switch (ev)
            {
                case 3: Front(hwnd); break;
                case 0x8002 or 0x8018: Shown(hwnd); break;
                default: Gone(hwnd); if (ev == 0x8001) known.Remove(hwnd); break;
            }
        }
        catch (Exception e) { Journal.Log?.Invoke("error: " + e); }
    }

    static Happening? Make(IntPtr hwnd, bool opened)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        var h = new Happening { Kind = Kind.Window, At = DateTime.Now, Title = TextOf(hwnd), Who = Processes.Get(pid), Opened = opened };
        if (opened && h.Who?.Key is "windowsterminal" or "openconsole" or "conhost")
        {
            var (owner, sure) = Processes.ConsoleOwner(h.At, h.Title);
            if (owner != null) { h.Who = owner; h.Unsure = !sure; }
        }
        if (h.Who != null && h.Who.Key is "explorer" && opened == false) h.ByUser = true;
        else h.ByUser = ByUser(hwnd, h.Who);
        h.Before = frontProc?.Name ?? "";
        return h;
    }

    static void Shown(IntPtr hwnd)
    {
        if (open.ContainsKey(hwnd) || !Interesting(hwnd)) return;
        // The flashed window closed and Windows showed the previous one again: not a new window
        if (!known.Add(hwnd) && DateTime.Now - lastGone < TimeSpan.FromSeconds(1)) return;
        if (Make(hwnd, true) is not { } h) return;
        if (front == hwnd) { h.Before = prevProc?.Name ?? ""; h.Stole = !h.ByUser; }   // focus arrived before the window became visible
        open[hwnd] = h;
        Journal.Add(h);
        if (!h.ByUser) Scheduler.Explain(h);
    }

    static void Gone(IntPtr hwnd)
    {
        if (!open.Remove(hwnd, out var h)) return;
        h.Lived = DateTime.Now - h.At; lastGone = DateTime.Now;
        if (h.Flash) Journal.Touch(h);
    }

    static void Front(IntPtr hwnd)
    {
        var was = front; var wasProc = frontProc;
        if (hwnd == was) return;
        var wasGone = was == 0 || !IsWindowVisible(was) || IsIconic(was) || Cloaked(was);
        GetWindowThreadProcessId(hwnd, out var pid);
        if (Interesting(hwnd))
        {
            Shown(hwnd);
            if (open.TryGetValue(hwnd, out var h) && DateTime.Now - h.At < TimeSpan.FromSeconds(1.5))
            {
                if (!h.ByUser && !h.Stole) { h.Stole = true; Journal.Touch(h); }
            }
            // If the previous window closed, focus simply moved on: nobody stole it
            else if (!wasGone && wasProc?.Pid != Environment.ProcessId && Make(hwnd, false) is { } s && s.Who != wasProc)
            {
                s.Stole = !s.ByUser;
                Journal.Add(s);
            }
        }
        prevProc = wasProc; front = hwnd; frontProc = Processes.Get(pid);
    }
}
