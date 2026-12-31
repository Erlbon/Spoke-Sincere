using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Roda.Common;
using Sincere.Engine;

namespace Sincere.App;

internal sealed partial class MainWindow : Window
{
    private static readonly CultureInfo Ic = CultureInfo.InvariantCulture;

    private static readonly (string Key, string Text, string Icon)[] Nav =
    [
        ("Summary", "Summary", "summary"), ("Processor", "Processor", "cpu"), ("Memory", "Memory", "memory"), ("Motherboard", "Motherboard", "board"),
        ("SecureBoot", "Secure Boot", "shield"), ("Graphics", "Graphics", "gpu"), ("Storage", "Storage", "storage"), ("Network", "Network", "network"),
        ("Sensors", "Sensors and stress", "temp"), ("Graph", "Sensor graph", "graph"), ("Check", "Health check", "pulse"), ("Compare", "Compare", "compare"), ("About", "About", "info"),
    ];

    private readonly bool sample;
    private readonly bool elevated = HealthCheck.IsElevated();
    private readonly SensorHub hub = new();
    private readonly SensorHistory history = new(TimeSpan.FromHours(1));
    private readonly DockPanel all = new();
    private readonly Grid content = new();
    private readonly Dictionary<string, LookButton> navButtons = [];
    private readonly Dictionary<string, Page> pages = [];
    private readonly CancellationTokenSource stop = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) }, themeTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private readonly WindowIcon icon = new();
    private string current = "Summary";
    private HardwareModel? model;
    private IReadOnlyList<SensorGroup> groups = [];
    private Dictionary<string, List<SummaryBar>> bars = [];
    private volatile CpuPerf? perf;
    private IReadOnlyList<(string Zone, double Celsius)> zones = [];
    private bool answered, closed;
    private string? sensorProblem;

    public MainWindow(bool sample)
    {
        this.sample = sample;
        Title = "Sincere";
        var area = SystemParameters.WorkArea;
        (Width, Height, MinWidth, MinHeight) = (Math.Min(1076, area.Width), Math.Min(759, area.Height), 836, 719);
        (WindowStartupLocation, UseLayoutRounding, Content) = (WindowStartupLocation.CenterScreen, true, all);
        Colour();

        hub.Arrived += (time, readings) => Post(() =>
        {
            answered = true;
            history.Add(time, readings);
            groups = Hw.Groups(history.Tracks);
        });
        hub.Failed += problem => Post(() => sensorProblem = problem);
        hub.LogStopped += problem => Post(() => LogEnded("The log stopped: " + problem, () => Theme.Bad));
        timer.Tick += (_, _) => Tick();
        themeTimer.Tick += (_, _) => { if (Theme.Changed()) Recolour(); icon.Follow(this); };
        themeTimer.Start();
        SourceInitialized += (_, _) => icon.Follow(this);
        Loaded += (_, _) => Begin();

        if (sample)
        {
            model = Sample.Model();
            groups = Sample.Groups();
            bars = Sample.Bars(model);
            answered = true;
            foreach (var v in new[] { 52, 53, 60, 68, 74, 78, 80, 81, 82, 83, 83, 84, 84, 85, 86, 87, 85, 84, 84, 84 }) stressLine.Add(v);
            (stressPeak, stressClock, stressed) = (87, 3400, true);
            (test, testRunning, testPeak, testEvents) = (Sample.Test(model.Storage[0].Disk), true, 66, 0);
            (testColour, testWords) = (() => Theme.Warn, "Reading disk 0 (sample) ... 3 min 12 s");
            BuildPages();
        }
        else Wait();
    }

    private void Wait()
    {
        var wait = Make.Label("Reading this computer ...", dim: true);
        wait.Margin = new(24, 16, 24, 16);
        content.Children.Add(wait);
    }

    /// <summary>Done when every page has its content.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    private void Begin()
    {
        ShowPage(current);
        if (sample) return;
        hub.Start();
        _ = Task.Run(Watch);
        Ready = Start();
    }

    private async Task Start()
    {
        model = await Task.Run(HardwareReader.Read);
        BuildPages();
        ShowPage(current);
        timer.Start();
        await RunCheck();
    }

    private void Post(Action a) => Dispatcher.BeginInvoke(a);

    // ---- the side bar ----

    /// <summary>The window's own colours, and a side bar in them.</summary>
    private void Colour()
    {
        Theme.Give(Application.Current.Resources);
        (Background, Foreground, content.Background) = (Theme.Slate, Theme.Text, Theme.Slate);
        all.Children.Clear();
        all.Children.Add(Side());
        all.Children.Add(content);
    }

    private DecoBorder Side()
    {
        var list = new StackPanel();
        foreach (var (key, text, icon) in Nav)
        {
            var b = new LookButton(text, icon, view: true) { HorizontalContentAlignment = HorizontalAlignment.Left, MinHeight = 38, Margin = new(0, 0, 0, 3), Padding = new(12, 3, 6, 3) };
            b.Click += (_, _) => ShowPage(key);
            list.Children.Add(navButtons[key] = b);
        }
        var close = new LookButton("Close") { Margin = new(0, 8, 0, 0) };
        close.Click += (_, _) => Close();
        var inside = new DockPanel();
        DockPanel.SetDock(close, Dock.Bottom);
        inside.Children.Add(close);
        inside.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        var side = new DecoBorder { Width = 188, Background = Theme.SlateDark, BorderBrush = Theme.Line, BorderThickness = new(0, 0, 1, 0), Rule = Theme.Line, RuleEdge = Dock.Right, Padding = new(8, 12, 11, 12), Child = inside };
        DockPanel.SetDock(side, Dock.Left);
        return side;
    }

    private void PaintNav()
    {
        foreach (var (key, text, icon) in Nav)
        {
            var b = navButtons[key];
            var here = key == current;
            var stressing = key == "Sensors" && stress is not null;
            var logging = (key == "Graph" && hub.IsLogging) || (key == "Storage" && testRunning);
            b.Chosen = here;
            b.Foreground = stressing || logging ? Theme.Warn : here ? Theme.Text : Theme.TextDim;
            b.Picture(stressing ? "flame" : icon, stressing || logging || here ? Theme.Amber : Theme.TextDim);
            b.Words = stressing ? "Stress test running" : logging ? key == "Storage" ? "Disk test running" : "Log is running" : text;
        }
        Title = "Sincere - " + Nav.First(n => n.Key == current).Text + (stress is not null ? "  [Stress test is running]" : "");
    }

    public void ShowPage(string name)
    {
        current = name;
        PaintNav();
        foreach (var (key, page) in pages) page.Show(key == name);
        if (!pages.TryGetValue(name, out var p)) return;
        madeBy.Show(name == "About");
        p.Update_?.Invoke();
        UpdateStrips();
    }

    public IEnumerable<string> PageNames => Nav.Select(n => n.Key);

    // ---- live values ----

    /// <summary>Windows' own counters, in the background: some answer slowly.</summary>
    private async Task Watch()
    {
        using var cpu = new CpuCounters();
        var net = new NetworkRates();
        IReadOnlyList<DriveSpace> drives = [];
        int? battery = null;
        var slow = DateTime.MinValue;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                perf = cpu.Read();
                if (model is { } m)
                {
                    if (DateTime.Now - slow > TimeSpan.FromSeconds(30)) (drives, battery, slow) = (HardwareReader.Drives(), HardwareReader.BatteryPercent(), DateTime.Now);
                    var rates = net.Read(m.Network);
                    var memory = HardwareReader.MemoryUse();
                    var now = drives;
                    var charge = battery;
                    Post(() => bars = Hw.Bars(m, groups, perf, memory, now, charge, rates));
                    if (current == "Sensors" || stress is not null)
                    {
                        var z = HardwareReader.ThermalZones();
                        Post(() => zones = z);
                    }
                }
                await Task.Delay(stress is null ? 2000 : 1000, stop.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Tick()
    {
        if (stress is not null) StressTick();
        TestTick();
        if (WindowState == WindowState.Minimized) return;
        UpdateStrips();
        if (pages.TryGetValue(current, out var p)) p.Update_?.Invoke();
    }

    /// <summary>The theme changed: everything is drawn anew in its colours. What is running goes on.</summary>
    private void Recolour()
    {
        Colour();
        if (model is not null) BuildPages();
        else { content.Children.Clear(); Wait(); }
        ShowPage(current);
    }

    private async Task Again()
    {
        Mouse.OverrideCursor = Cursors.Wait;
        outsideAsked = false;
        try { model = await Task.Run(HardwareReader.Read); model = model with { Storage = model.Storage.Select(s => s with { Disk = WithTest(s.Disk) }).ToList() }; }
        finally { Mouse.OverrideCursor = null; }
        BuildPages();
        ShowPage(current);
        pages[current].Say($"Read again at {DateTime.Now:HH:mm}.", Theme.Good);
    }

    // ---- the driver strip ----

    private sealed class Strip
    {
        public readonly TextBlock Words = Make.Label("");
        public readonly LookButton Act = new("", "refresh", amber: true) { Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }, Why = new("Why?") { Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        public readonly Ellipse Dot = new() { Width = 11, Height = 11, Margin = new(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center };
        public readonly DecoBorder Box;

        public Strip()
        {
            Words.VerticalAlignment = VerticalAlignment.Center;
            var inside = new DockPanel { MinHeight = 32 };
            foreach (var (part, side) in new (UIElement, Dock)[] { (Dot, Dock.Left), (Why, Dock.Right), (Act, Dock.Right), (Words, Dock.Left) })
            {
                DockPanel.SetDock(part, side);
                inside.Children.Add(part);
            }
            Box = Make.Box(inside, new(14, 6, 12, 6));
        }
    }

    private readonly List<Strip> strips = [];

    private DecoBorder NewStrip()
    {
        var s = new Strip();
        s.Act.Click += (_, _) => DriverAction();
        s.Why.Click += (_, _) => ShowText("Why the sensor driver matters", Driver().Text
            + "\n\nWhy a driver? Windows hides most sensors from programs. PawnIO is a small signed driver that lets Sincere read them. It stays until you remove it in Apps."
            + "\n\nWithout it you still get the summary, the disk temperatures and the stress test.");
        strips.Add(s);
        return s.Box;
    }

    private (bool Ready, Brush Colour, string Text, string Act, bool Why) Driver()
    {
        const string rest = " Temperatures, clocks and fans are off. The rest of the tool still works.";
        if (sample) return (true, Theme.Good, "Sensor driver loaded (PawnIO 2.2.0, sample). Live temperatures, clocks and fans are on.", "", false);
        if (sensorProblem is not null) return (false, Theme.Bad, $"The sensor program did not start: {sensorProblem}.{rest}", "", true);
        if (!answered) return (false, Theme.TextDim, "Looking for the sensor driver ...", "", false);
        var version = SensorReader.DriverVersion();
        if (!elevated) return (false, Theme.Warn, "Sincere is not running as administrator, so most sensors and the disks' details are missing.", "Restart as administrator", true);
        if (version is null) return (false, Theme.Warn, "The PawnIO sensor driver is not installed on this Windows." + rest, "Get sensor driver", true);
        return (true, Theme.Good, $"Sensor driver loaded (PawnIO {version}). Live temperatures, clocks and fans are on.", "", false);
    }

    private void UpdateStrips()
    {
        var d = Driver();
        foreach (var s in strips)
        {
            (s.Words.Text, s.Dot.Fill, s.Act.Words) = (d.Text, d.Colour, d.Act);
            s.Act.Show(d.Act.Length > 0);
            s.Why.Show(d.Why);
        }
    }

    private void DriverAction()
    {
        if (sample) return;
        if (elevated)
        {
            // Sincere never installs the driver by itself.
            Process.Start(new ProcessStartInfo("https://pawnio.eu") { UseShellExecute = true });
            return;
        }
        if (!MayStop("restart")) return;
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" }); }
        catch (Win32Exception x) when (x.NativeErrorCode == 1223) { return; } // the user said no
        hub.StopLog();
        Close();
    }

    private void ShowText(string title, string text)
    {
        var words = Make.Label(text);
        words.Margin = new(0, 0, 0, 18);
        var ok = new LookButton("OK", width: 90) { IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0) };
        var f = new Window
        {
            Title = "Sincere - " + title, Background = Theme.Slate, Owner = this, Icon = Icon, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Width = 576, SizeToContent = SizeToContent.Height, UseLayoutRounding = true, ShowInTaskbar = false, Content = new StackPanel { Margin = new(22, 18, 22, 14), Children = { words, ok } },
        };
        ok.Click += (_, _) => f.Close();
        f.ShowDialog();
    }

    // ---- report ----

    private string ReportWords()
    {
        var text = Hw.Report(model!, groups, bars, Driver().Text);
        if (stressResult.Length > 0) text += Environment.NewLine + stressResult + Environment.NewLine;
        if (zones.Count > 0) text += Environment.NewLine + "Thermal zones (ACPI, no driver):" + Environment.NewLine + string.Concat(zones.Select(z => $"   {z.Zone}: {Hw.Temp(z.Celsius)}{Environment.NewLine}"));
        return text;
    }

    private void Copy(Func<string> text)
    {
        try
        {
            Clipboard.SetText(text());
            pages[current].Say("Report copied.", Theme.Good);
        }
        catch (ExternalException) { pages[current].Say("Copying failed. Use Save instead.", Theme.Warn); }
    }

    private void Save(string filter, string name, Func<string> text, string what)
    {
        var ask = new SaveFileDialog { Filter = filter, FileName = name };
        if (ask.ShowDialog(this) != true) return;
        try
        {
            ReportFile.SaveText(ask.FileName, text());
            pages[current].Say($"{what} saved: {ask.FileName}", Theme.Good);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { pages[current].Say($"Could not save: {e.Message} Choose another place.", Theme.Bad); }
    }

    private void SaveReport() => Save("Text file (*.txt)|*.txt", $"hardware-{DateTime.Now:yyyyMMdd-HHmm}.txt", ReportWords, "Report");

    // ---- closing ----

    /// <summary>Windows shutting down is not asked to wait.</summary>
    public bool WindowsEnds { get; set; }

    private bool MayStop(string what) =>
        (!testRunning || sample || MessageBox.Show(this, $"The disk test is running. Stop it and {what}?", "Sincere", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        && (!hub.IsLogging || MessageBox.Show(this, $"The sensor log is running. Stop it and {what}?", "Sincere", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = !WindowsEnds && !MayStop("close");
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        timer.Stop();
        themeTimer.Stop();
        stop.Cancel();
        stress?.Dispose();
        test?.Dispose();
        hub.Dispose();
        base.OnClosed(e);
        Environment.Exit(0); // a check still waiting for a dying disk must not keep the program alive
    }
}
