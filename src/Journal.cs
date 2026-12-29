namespace WhatWasThat;

enum Kind { Window, Sound }

class Happening
{
    public required Kind Kind; public required DateTime At; public Proc? Who;
    public string Title = "";
    public bool ByUser, Opened, Stole, Unsure, Playing, SystemSound;
    public TimeSpan? Lived;          // how long the window or the sound lasted
    public string Before = "";       // what was in front before it
    public string? TaskPath;         // the scheduled task that started it, if any
    public string Hint = "";

    public bool Flash => Kind == Kind.Window && Opened && Lived is { TotalSeconds: < 3 };
    public string Name => SystemSound ? "Windows" : Who?.Name ?? L.T("Неизвестная программа", "Unknown program");

    public string Headline =>
        Kind == Kind.Sound ? (SystemSound ? L.T("Системный звук Windows", "Windows system sound") : Playing ? L.T("Сейчас звучит: ", "Playing now: ") + Name : L.T("Звук: ", "Sound: ") + Name)
        : Flash ? L.T("Мигнуло окно: ", "A window flashed: ") + Name
        : ByUser ? (Opened ? L.T("Открыто окно: ", "You opened: ") + Name : L.T("Переход в окно: ", "You switched to: ") + Name)
        : Opened ? L.T("Само открылось окно: ", "Opened by itself: ") + Name
        : L.T("Само вылезло вперёд: ", "Jumped to the front: ") + Name;

    /// How likely this is what the person is asking about.
    public double Suspicion(DateTime now)
    {
        var s = ByUser ? 0 : Kind == Kind.Sound ? (Playing || Lived?.TotalSeconds > 6 ? 15 : 55) : Flash ? 100 : Stole ? 85 : 60;
        return s == 0 ? 0 : s - (now - At).TotalSeconds / 2;
    }
}

static class Journal
{
    static readonly List<Happening> all = [];
    public static readonly TimeSpan Keep = TimeSpan.FromMinutes(10);
    public static event Action? Changed;
    public static Action<string>? Log;

    public static void Add(Happening h)
    {
        lock (all) { all.Add(h); all.RemoveAll(x => DateTime.Now - x.At > Keep); }
        Touch(h);
    }
    public static void Touch(Happening h)
    {
        Log?.Invoke($"{h.At:HH:mm:ss.fff} | {h.Headline} | user={h.ByUser} stole={h.Stole} lived={h.Lived?.TotalSeconds:0.00} unsure={h.Unsure} | {string.Join(" < ", h.Who?.Chain().Select(p => p.Name) ?? [])} | before={h.Before} | task={h.TaskPath} | title={h.Title} {h.Hint}");
        Changed?.Invoke();
    }
    public static List<Happening> Snapshot()
    {
        lock (all) return all.Where(x => x.Playing || DateTime.Now - x.At < Keep).OrderByDescending(x => x.At).ToList();
    }
    public static void Clear() { lock (all) all.Clear(); Changed?.Invoke(); }
}
