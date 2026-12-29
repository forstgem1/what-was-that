using System.IO;
using System.Windows;
using Forms = System.Windows.Forms;
namespace WhatWasThat;

public partial class App : System.Windows.Application
{
    static Mutex? one;
    Forms.NotifyIcon? tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // For checks only. --log FILE: write events to a file; --shot FILE SECONDS: save a picture of the window and exit.
        string? Arg(string n, int k = 1) { var i = Array.IndexOf(e.Args, n); return i >= 0 && i + k < e.Args.Length ? e.Args[i + k] : null; }
        if (Arg("--lang") is { } lang) L.Ru = lang == "ru";
        if (!L.Ru) System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        var test = Arg("--log") != null || Arg("--shot") != null;
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WhatWasThat.Show");
        one = new Mutex(true, @"Local\WhatWasThat", out var first);
        if (!first && !test) { show.Set(); Shutdown(); return; }

        if (Arg("--log") is { } log) { var g = new object(); Journal.Log = s => { lock (g) File.AppendAllText(log, s + "\n"); }; }
        Processes.Init();
        var w = new MainWindow();
        w.Listen(test);
        WindowWatch.Start();
        SoundWatch.Start();
        if (test)
        {
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(Arg("--shot", 2) ?? "30")) };
            t.Tick += (_, _) => { t.Stop(); if (Arg("--shot") is { } f) { w.ShowActivated = false; w.Fill(); w.Show(); w.Shot(f); } Shutdown(); };
            t.Start();
            return;
        }

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(L.App, null, (_, _) => w.Ask());
        menu.Items.Add(L.T("Другие программы Iluvra", "More apps by Iluvra"), null, (_, _) => WhatWasThat.MainWindow.OpenSite());
        menu.Items.Add(L.T("Выйти", "Exit"), null, (_, _) => { tray!.Visible = false; Shutdown(); });
        tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Text = L.App + " " + w.HotKey, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) w.Ask(); };
        new Thread(() => { while (show.WaitOne()) Dispatcher.Invoke(w.Ask); }) { IsBackground = true }.Start();
        w.Ask();
    }
}
