using System.Runtime.InteropServices;
namespace WhatWasThat;

/// Reads each program's volume meter. Never captures or records the audio itself.
static class SoundWatch
{
    class Line { public required IAudioMeterInformation Meter; public required ISimpleAudioVolume Volume; public int Pid; public bool System; public Happening? Now; public DateTime Loud; }
    class Device { public required IAudioSessionManager2 Manager; public required Notify Notify; }
    static readonly Dictionary<string, Line> lines = [];
    static readonly Dictionary<string, Device> devices = [];
    static readonly HashSet<string> ignored = [];
    static volatile bool changed = true;

    public static void Start()
    {
        var t = new Thread(() =>
        {
            var last = DateTime.MinValue; var lastDevices = DateTime.MinValue;
            while (true)
            {
                try
                {
                    var now = DateTime.Now;
                    if (now - lastDevices > TimeSpan.FromSeconds(5)) { lastDevices = now; FindDevices(); }
                    if (changed || now - last > TimeSpan.FromSeconds(1.5)) { changed = false; last = now; FindSessions(); }
                    foreach (var l in lines.Values) Measure(l, now);
                }
                catch (Exception e) { Journal.Log?.Invoke("sound: " + e.Message); Thread.Sleep(1000); }
                Thread.Sleep(30);
            }
        }) { IsBackground = true, Name = "sound" };
        t.SetApartmentState(ApartmentState.MTA); t.Start();
    }

    static void FindDevices()
    {
        var e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        e.EnumAudioEndpoints(0, 1, out var col); col.GetCount(out var n);
        var seen = new HashSet<string>();
        for (var i = 0; i < n; i++)
        {
            col.Item(i, out var d); d.GetId(out var id); seen.Add(id);
            if (devices.ContainsKey(id)) continue;
            var iid = typeof(IAudioSessionManager2).GUID;
            if (d.Activate(ref iid, 23, 0, out var o) != 0) continue;
            var dev = new Device { Manager = (IAudioSessionManager2)o, Notify = new Notify() };
            dev.Manager.RegisterSessionNotification(dev.Notify);
            devices[id] = dev; changed = true;
        }
        foreach (var gone in devices.Keys.Except(seen).ToList()) devices.Remove(gone);
    }

    static void FindSessions()
    {
        var seen = new HashSet<string>();
        foreach (var d in devices.Values)
        {
            if (d.Manager.GetSessionEnumerator(out var list) != 0) continue;
            list.GetCount(out var n);
            for (var i = 0; i < n; i++)
            {
                if (list.GetSession(i, out var c) != 0) continue;
                c.GetSessionInstanceIdentifier(out var id);
                seen.Add(id);
                if (lines.ContainsKey(id) || ignored.Contains(id)) continue;
                c.GetProcessId(out var pid);
                if (Processes.Get(pid)?.Key == "audiodg") { ignored.Add(id); continue; }   // the Windows audio engine mirrors other programs' sound
                lines[id] = new Line { Meter = (IAudioMeterInformation)c, Volume = (ISimpleAudioVolume)c, Pid = pid, System = c.IsSystemSoundsSession() == 0 };
            }
        }
        foreach (var id in lines.Keys.Except(seen).ToList()) { if (lines.Remove(id, out var l)) End(l); }
    }

    static void Measure(Line l, DateTime now)
    {
        if (l.Meter.GetPeakValue(out var peak) != 0) return;
        if (peak > .002f)
        {
            if (l.Now == null)
            {
                l.Volume.GetMute(out var mute);
                l.Volume.GetMasterVolume(out var vol);
                if (mute || vol < .005f || l.Pid == Environment.ProcessId) return;
                l.Now = new Happening { Kind = Kind.Sound, At = now, Playing = true, SystemSound = l.System, Who = l.System ? null : Processes.Get(l.Pid) };
                if (l.System)
                {
                    // Windows does not say who asked for a system sound. Hint at a window that appeared at the same moment.
                    var near = Journal.Snapshot().FirstOrDefault(h => h.Kind == Kind.Window && Math.Abs((h.At - now).TotalSeconds) < 1);
                    if (near != null) l.Now.Hint = near.Name;
                }
                Journal.Add(l.Now);
            }
            l.Loud = now;
        }
        else if (l.Now != null && now - l.Loud > TimeSpan.FromSeconds(1.2)) End(l);
    }

    static void End(Line l)
    {
        if (l.Now is not { } h) return;
        h.Playing = false; h.Lived = l.Loud - h.At; l.Now = null;
        Journal.Touch(h);
    }

    [ComVisible(true)]
    class Notify : IAudioSessionNotification { public int OnSessionCreated(IntPtr s) { changed = true; return 0; } }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection c); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int a, out IntPtr p);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr a, int b, out IntPtr c);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr a, int b, out IntPtr c);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
        [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification n);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, out IAudioSessionControl2 c); }
    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionNotification { [PreserveSig] int OnSessionCreated(IntPtr s); }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int s); [PreserveSig] int GetDisplayName(out IntPtr s); [PreserveSig] int SetDisplayName(IntPtr s, IntPtr g);
        [PreserveSig] int GetIconPath(out IntPtr s); [PreserveSig] int SetIconPath(IntPtr s, IntPtr g); [PreserveSig] int GetGroupingParam(out Guid g);
        [PreserveSig] int SetGroupingParam(IntPtr a, IntPtr b); [PreserveSig] int Register(IntPtr n); [PreserveSig] int Unregister(IntPtr n);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s);
        [PreserveSig] int GetProcessId(out int pid); [PreserveSig] int IsSystemSoundsSession();
    }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float p); }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float v, IntPtr g); [PreserveSig] int GetMasterVolume(out float v);
        [PreserveSig] int SetMute(bool m, IntPtr g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
}
