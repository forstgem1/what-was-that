namespace WhatWasThat;

/// If Task Scheduler started the program, finds out which task it was.
static class Scheduler
{
    public static void Explain(Happening h)
    {
        var chain = h.Who?.Chain();
        if (chain == null || chain.Count < 2 || chain[^1].Pid != Processes.SchedulerPid) return;
        var started = chain[^2];
        Run(() =>
        {
            Thread.Sleep(700);
            dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
            s.Connect();
            string? best = null; var score = 0.0;
            void Walk(dynamic folder)
            {
                foreach (var t in folder.GetTasks(1))
                    try
                    {
                        var gap = Math.Abs(((DateTime)t.LastRunTime - started.Start).TotalSeconds);
                        if (gap > 4) continue;
                        var v = 5 - gap + (((string)t.Xml).Contains(started.Key, StringComparison.OrdinalIgnoreCase) ? 10 : 0);
                        if (v > score) { score = v; best = t.Path; }
                    }
                    catch { }
                foreach (var f in folder.GetFolders(0)) try { Walk(f); } catch { }
            }
            Walk(s.GetFolder("\\"));
            // Only the time matches, not the program: better to stay silent than to blame the wrong task
            if (score >= 10) { h.TaskPath = best; Journal.Touch(h); }
        }, null);
    }

    public static void Disable(string path, Action<string?> done) => Run(() =>
    {
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        s.Connect();
        s.GetFolder("\\").GetTask(path).Enabled = false;
        done(null);
    }, done);

    static void Run(Action a, Action<string?>? fail)
    {
        var t = new Thread(() => { try { a(); } catch (Exception e) { Journal.Log?.Invoke("scheduler: " + e.Message); fail?.Invoke(e.Message); } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }
}
