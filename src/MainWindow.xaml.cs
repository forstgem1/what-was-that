using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace WhatWasThat;

record Row(Happening It, string Time, string Text, string Side, ImageSource? Icon);

public partial class MainWindow : Window
{
    static readonly Dictionary<string, ImageSource?> icons = [];
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    volatile bool dirty = true;
    bool filling, asking, picked;
    Happening? chosen;
    public string HotKey { get; private set; } = "";

    public MainWindow()
    {
        InitializeComponent();
        Title = Title1.Text = L.App;
        CloseButton.Content = L.T("Спрятать", "Hide");
        ClearButton.Content = L.T("Стереть всё", "Clear all");
        TryButton.Content = L.T("Устроить пробу", "Try it");
        AllBox.Content = L.T("Показывать и то, что делаю я", "Also show what I do myself");
        FileButton.Content = L.T("Показать файл", "Show file");
        ListTitle.Text = L.T("За последние 10 минут", "Last 10 minutes");
        ByText.Text = L.T("Сделано в ", "Made by ");
        ByMore.Text = L.T(": панель задач, кольцо действий и живые обои для Windows 11", ": a taskbar, an action ring and live wallpapers for Windows 11");
        SiteLink.Click += (_, _) => OpenSite();
        Journal.Changed += () => dirty = true;
        timer.Tick += (_, _) => { if (dirty) Fill(); };
        CloseButton.Click += (_, _) => Hide();
        ClearButton.Click += (_, _) => { chosen = null; Journal.Clear(); Fill(); };
        AllBox.Click += (_, _) => Fill();
        TryButton.Click += (_, _) => Try();
        FileButton.Click += (_, _) => { if (chosen?.Who?.Path is { Length: > 0 } p) { Process.Start("explorer.exe", $"/select,\"{p}\""); Hide(); } };
        TaskButton.Click += (_, _) => StopTask();
        Rows.SelectionChanged += (_, _) => { if (!filling && Rows.SelectedItem is Row r) { picked = true; chosen = r.It; ShowChosen(); } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Hide(); };
        Bar.MouseLeftButtonDown += (_, _) => DragMove();
        Deactivated += (_, _) => { if (!asking) Hide(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) timer.Start(); else timer.Stop(); };
        Closing += (_, e) => { e.Cancel = true; Hide(); };
    }

    public static void OpenSite() { try { Process.Start(new ProcessStartInfo(L.Site) { UseShellExecute = true })?.Dispose(); } catch { } }

    public void Listen(bool test)
    {
        if (test) { KeyText.Text = HotKey = "Ctrl+Alt+W"; return; }   // the working copy keeps its hotkey
        var h = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(h).AddHook((IntPtr _, int m, IntPtr w, IntPtr _, ref bool done) =>
        {
            if (m == 0x0312) { done = true; if (IsVisible) Hide(); else Ask(); }
            return 0;
        });
        foreach (var (vk, name) in new[] { ('W', "Ctrl+Alt+W"), ('Q', "Ctrl+Alt+Q"), ('Z', "Ctrl+Alt+Z") })
            if (Native.RegisterHotKey(h, 1, 0x4003, vk)) { HotKey = name; break; }
        KeyText.Text = HotKey;
    }

    /// The person asked "what was that?": show the most suspicious event right away.
    public void Ask()
    {
        picked = false; chosen = null;
        Fill();
        picked = chosen != null;   // do not swap the card while it is being read
        Show(); Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    public void Fill()
    {
        dirty = false; filling = true;
        var now = DateTime.Now;
        var list = Journal.Snapshot().Where(h => AllBox.IsChecked == true || !h.ByUser).ToList();
        if (chosen == null || !picked || !list.Contains(chosen)) chosen = list.MaxBy(h => h.Suspicion(now));
        Rows.ItemsSource = list.Select(h => new Row(h, h.At.ToString("HH:mm:ss"), h.Headline, Side(h), IconOf(h))).ToList();
        Rows.SelectedItem = Rows.Items.Cast<Row>().FirstOrDefault(r => r.It == chosen);
        ListTitle.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        filling = false;
        ShowChosen();
    }

    static string Side(Happening h) => h.Playing ? L.T("звучит", "playing") : h.Lived is { } t && (h.Flash || h.Kind == Kind.Sound) ? Span(t) : h.Stole ? L.T("забрало фокус", "took focus") : "";
    static string Sec => L.T("с", "s");
    static string Min => L.T("мин", "min");
    static string Span(TimeSpan t) => t.TotalSeconds < 10 ? $"{Math.Max(.1, t.TotalSeconds):0.0} {Sec}" : t.TotalSeconds < 60 ? $"{t.TotalSeconds:0} {Sec}" : $"{(int)t.TotalMinutes} {Min} {t.Seconds} {Sec}";
    static string Ago(DateTime at)
    {
        var s = (int)(DateTime.Now - at).TotalSeconds;
        return s < 2 ? L.T("только что", "just now") : s < 60 ? $"{s} {Sec}" + L.T(" назад", " ago") : $"{s / 60} {Min} {s % 60} {Sec}" + L.T(" назад", " ago");
    }

    void ShowChosen()
    {
        var h = chosen;
        BigIcon.Source = h == null ? null : IconOf(h);
        BigIcon.Visibility = BigIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
        FileButton.Visibility = h?.Who?.Path is { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        TaskButton.Visibility = h?.TaskPath != null ? Visibility.Visible : Visibility.Collapsed;
        TaskButton.IsEnabled = true; TaskButton.Content = L.T("Больше так не делай", "Don't do that again");
        Command.Text = h?.Who?.Command ?? "";
        Command.Visibility = Command.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        if (h == null)
        {
            Head.Text = L.T("Пока ничего странного", "Nothing strange so far");
            When.Text = "";
            Story.Text = L.T("Когда мигнёт окно, что-то пикнет или само вылезет вперёд, нажми ", "When a window flashes, something beeps or jumps to the front, press ") + (HotKey == "" ? L.T("на значок в трее", "the tray icon") : HotKey)
                + L.T(". Чтобы увидеть, как это выглядит, нажми «Устроить пробу».", ". To see how it looks, click “Try it”.");
            return;
        }
        Head.Text = h.Headline;
        When.Text = $"{h.At:HH:mm:ss}, {Ago(h.At)}";
        Story.Text = Tell(h);
    }

    static string Tell(Happening h)
    {
        var s = new List<string>();
        if (h.Kind == Kind.Sound)
        {
            if (h.Lived is { } t) s.Add(L.T($"Звук длился {Span(t)}.", $"The sound lasted {Span(t)}."));
            if (h.SystemSound) s.Add(h.Hint != "" ? L.T($"Windows не говорит, кто попросил этот звук. В ту же секунду появилось окно «{h.Hint}», возможно, это из-за него.", $"Windows does not say who asked for this sound. A window of “{h.Hint}” appeared at the same moment, so it may be the reason.") : L.T("Windows не говорит, какая программа попросила этот звук.", "Windows does not say which program asked for this sound."));
        }
        else
        {
            if (h.Flash) s.Add(L.T($"Окно продержалось {Span(h.Lived!.Value)}.", $"The window lasted {Span(h.Lived!.Value)}."));
            if (h.Stole) s.Add(h.Before != "" ? L.T($"Забрало фокус у окна «{h.Before}».", $"It took focus from “{h.Before}”.") : L.T("Забрало фокус.", "It took focus."));
            if (h.Title is not ("" or "Windows Terminal") && !h.Title.Equals(h.Name, StringComparison.OrdinalIgnoreCase)) s.Add(L.T("Заголовок: «", "Title: “") + (h.Title.Length > 90 ? h.Title[..90] + "…" : h.Title) + L.T("».", "”."));
        }
        if (h.Unsure) s.Add(L.T("Программу определил по времени запуска, могу ошибаться.", "The program was matched by its start time, so this may be wrong."));
        var chain = h.Who?.Chain() ?? [];
        if (h.TaskPath != null) s.Add("\n" + L.T("Запустил Планировщик, задание «", "Started by Task Scheduler, task “") + h.TaskPath.TrimStart('\\') + L.T("».", "”."));
        else if (chain.Count > 1) s.Add("\n" + L.T("Кто запустил: ", "Started by: ") + string.Join(" → ", Enumerable.Reverse(chain).Select(p => p.Name)));
        return string.Join(" ", s).Replace(" \n", "\n").TrimStart('\n');
    }

    static ImageSource? IconOf(Happening h)
    {
        var path = h.Who?.Path ?? "";
        if (icons.TryGetValue(path, out var i)) return i;
        try
        {
            if (path != "")
            {
                using var ico = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (ico != null) { i = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); i.Freeze(); }
            }
        }
        catch { }
        return icons[path] = i;
    }

    void StopTask()
    {
        if (chosen?.TaskPath is not { } path) return;
        asking = true;
        var ok = System.Windows.MessageBox.Show(this, L.T("Отключить задание «", "Disable the task “") + path.TrimStart('\\') + L.T("»?\n\nОно перестанет запускаться по расписанию. Если это обновление программы, она перестанет обновляться сама. Включить обратно можно в «Планировщике заданий».",
            "”?\n\nIt will stop running on schedule. If it updates a program, that program will no longer update itself. You can turn it back on in Task Scheduler."),
            L.App, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        asking = false;
        if (!ok) return;
        TaskButton.IsEnabled = false;
        Scheduler.Disable(path, err => Dispatcher.Invoke(() => TaskButton.Content = err == null ? L.T("Задание отключено", "Task disabled") : L.T("Не вышло: нужны права администратора", "Failed: needs administrator rights")));
    }

    /// Flashes a real console window after a couple of seconds, so there is something to catch.
    async void Try()
    {
        Hide();
        await Task.Delay(2500);
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 2 127.0.0.1 >nul") { UseShellExecute = true });
        await Task.Delay(4000);
        if (!IsVisible) Ask();
    }

    public void Shot(string file)
    {
        UpdateLayout();
        var b = new RenderTargetBitmap((int)(Root.ActualWidth * 1.5), (int)(Root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        b.Render(Root);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b));
        using var f = File.Create(file); e.Save(f);
    }
}
