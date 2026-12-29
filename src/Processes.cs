using System.Diagnostics;
using System.IO;
namespace WhatWasThat;

/// A program we have seen. Stays in memory after it exits.
class Proc
{
    public int Pid, ParentPid;
    public string Exe = "", Path = "", Command = "";
    public DateTime Start;
    public Proc? Parent;
    string? name;

    public string Key => System.IO.Path.GetFileNameWithoutExtension(Exe).ToLowerInvariant();

    public string Name => name ??= FindName();
    string FindName()
    {
        if (Pid == Processes.SchedulerPid) return L.T("Планировщик заданий", "Task Scheduler");
        if (Pid == Processes.DcomPid) return L.T("Служба Windows", "Windows service");
        switch (Key)
        {
            case "explorer": return L.T("Проводник", "File Explorer");
            case "cmd": return L.T("Командная строка", "Command Prompt");
            case "powershell" or "pwsh": return "PowerShell";
            case "svchost" or "services": return L.T("Служба Windows", "Windows service");
            case "windowsterminal": return L.T("Терминал", "Terminal");
        }
        try
        {
            if (Path != "" && FileVersionInfo.GetVersionInfo(Path).FileDescription?.Trim() is { Length: > 1 and < 60 } d) return d;
        }
        catch { }
        return System.IO.Path.GetFileNameWithoutExtension(Exe) is { Length: > 0 } n ? n : L.T("Неизвестная программа", "Unknown program");
    }

    /// From the program itself up to Explorer or a service.
    public List<Proc> Chain()
    {
        var list = new List<Proc>();
        for (var p = this; p != null && list.Count < 8; p = p.Parent)
        {
            list.Add(p);
            if (p.Key is "explorer" or "svchost" or "services" or "wininit" or "winlogon") break;
        }
        return list;
    }
}

static class Processes
{
    static readonly object gate = new();
    static Dictionary<int, Proc> alive = [];
    static readonly List<Proc> recent = [];
    static bool primed;
    public static int SchedulerPid { get; private set; } = -1;
    public static int DcomPid { get; private set; } = -1;

    public static void Init()
    {
        SchedulerPid = Native.ServicePid("Schedule");
        DcomPid = Native.ServicePid("DcomLaunch");
        Scan();
    }

    public static void Scan()
    {
        lock (gate)
        {
            var now = DateTime.Now;
            var next = new Dictionary<int, Proc>();
            var fresh = new List<Proc>();
            foreach (var (pid, parent, exe) in Native.Processes())
            {
                if (alive.TryGetValue(pid, out var old) && old.ParentPid == parent && old.Exe == exe) { next[pid] = old; continue; }
                var (path, cmd, start) = Native.Describe(pid);
                var p = new Proc { Pid = pid, ParentPid = parent, Exe = exe, Path = path, Command = cmd, Start = start ?? (primed ? now : DateTime.MinValue) };
                next[pid] = p; fresh.Add(p);
            }
            foreach (var p in fresh)
            {
                // Process ids get reused, so a real parent must be older than its child
                if (next.TryGetValue(p.ParentPid, out var q) && q != p && q.Start <= p.Start) p.Parent = q;
                else if (alive.TryGetValue(p.ParentPid, out q) && q.Start <= p.Start) p.Parent = q;
                else p.Parent = recent.LastOrDefault(r => r.Pid == p.ParentPid && r.Start <= p.Start);
                if (primed) recent.Add(p);
            }
            recent.RemoveAll(p => now - p.Start > TimeSpan.FromMinutes(5));
            alive = next; primed = true;
        }
    }

    public static Proc? Get(int pid)
    {
        lock (gate) if (alive.TryGetValue(pid, out var p)) return p;
        Scan();
        lock (gate) return alive.GetValueOrDefault(pid) ?? recent.LastOrDefault(r => r.Pid == pid);
    }

    /// Windows Terminal hosts other programs' windows: find the one it was opened for.
    /// Every console program has a conhost child, and that gives it away.
    public static (Proc? who, bool sure) ConsoleOwner(DateTime shown, string title)
    {
        Scan();
        lock (gate)
        {
            var c = recent.Where(p => p.Key == "conhost" && p.Parent != null && shown - p.Start < TimeSpan.FromSeconds(4) && p.Start <= shown.AddSeconds(.3))
                .Select(p => p.Parent!).Distinct().ToList();
            var byTitle = c.LastOrDefault(p => title != "" && (p.Path != "" && title.Contains(p.Path, StringComparison.OrdinalIgnoreCase) || title.Contains(p.Exe, StringComparison.OrdinalIgnoreCase)));
            return byTitle != null ? (byTitle, true) : (c.LastOrDefault(), c.Count == 1);
        }
    }
}
