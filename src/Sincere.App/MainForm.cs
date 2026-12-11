using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Sincere.Engine;

namespace Sincere.App;

/// <summary>Ianitor's Hardware window (ianitor-hardware.ps1), and the pages Sincere adds to it.</summary>
internal sealed partial class MainForm : Form
{
    private static readonly CultureInfo Ic = CultureInfo.InvariantCulture;

    private static readonly (string Key, string Text, string Icon)[] Nav =
    [
        ("Summary", "Summary", "summary"), ("Processor", "Processor", "cpu"), ("Memory", "Memory", "memory"), ("Motherboard", "Motherboard", "board"),
        ("SecureBoot", "Secure Boot", "shield"), ("Graphics", "Graphics", "gpu"), ("Storage", "Storage", "storage"), ("Network", "Network", "network"),
        ("Sensors", "Sensors and stress", "temp"),
        // new in Sincere
        ("Graph", "Sensor graph", "graph"), ("Check", "Health check", "pulse"), ("Compare", "Compare", "compare"), ("About", "About", "info"),
    ];

    private readonly bool sample;
    private readonly bool elevated = HealthCheck.IsElevated();
    private readonly SensorHub hub = new();
    private readonly SensorHistory history = new(TimeSpan.FromHours(1));
    private readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Theme.Slate };
    private readonly Dictionary<string, Button> navButtons = [];
    private readonly Dictionary<string, Page> pages = [];
    private readonly CancellationTokenSource stop = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };

    private readonly System.Windows.Forms.Timer themeTimer = new() { Interval = 1000 };

    private Panel side = null!;
    private MadeBy? madeBy;
    private string current = "Summary";
    private HardwareModel? model;
    private IReadOnlyList<SensorGroup> groups = [];
    private Dictionary<string, List<SummaryBar>> bars = [];
    private volatile CpuPerf? perf;
    private IReadOnlyList<(string Zone, double Celsius)> zones = [];
    private bool answered;
    private string? sensorProblem;

    public MainForm(bool sample)
    {
        this.sample = sample;
        Text = "Sincere";
        var area = Screen.PrimaryScreen?.WorkingArea ?? new(0, 0, 1920, 1080);
        ClientSize = new(Math.Min(1060, area.Width - 16), Math.Min(720, area.Height - 40));
        MinimumSize = new(820, 680);
        StartPosition = FormStartPosition.CenterScreen;
        (BackColor, ForeColor, Font) = (Theme.Slate, Theme.Text, Theme.Ui);
        using (var ico = typeof(MainForm).Assembly.GetManifestResourceStream("Sincere.ico")) Icon = new(ico!);
        MouseWheel += (_, e) => Wheel(e.Delta);
        Controls.Add(content);
        Controls.Add(side = Side());
        content.BringToFront();

        hub.Arrived += (time, readings) => Post(() =>
        {
            answered = true;
            history.Add(time, readings);
            groups = Hw.Groups(history.Tracks);
        });
        hub.Failed += problem => Post(() => sensorProblem = problem);
        hub.LogStopped += problem => Post(() => LogEnded("The log stopped: " + problem, () => Theme.Bad));
        timer.Tick += (_, _) => Tick();
        themeTimer.Tick += (_, _) => { if (Theme.Changed()) Recolour(); };
        themeTimer.Start();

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
        else
        {
            var wait = Make.Label("Reading this computer ...", dim: true);
            wait.Location = new(24, 16);
            content.Controls.Add(wait);
        }
    }

    /// <summary>Done when every page has its content.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ShowPage(current);
        ActiveControl = null;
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

    private void Post(Action a)
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); }
        catch (InvalidOperationException) { } // closing
    }

    // ---- the side bar ----

    private Panel Side()
    {
        var side = new Canvas { Dock = DockStyle.Left, Width = 180, BackColor = Theme.SlateDark };
        side.Paint += (_, e) => { using var p = new Pen(Theme.Line, 1); e.Graphics.DrawLine(p, side.Width - 1, 0, side.Width - 1, side.Height); };
        var y = 12;
        foreach (var (key, text, icon) in Nav)
        {
            var b = new NavButton
            {
                Text = "  " + text, Size = new(179, 40), Location = new(0, y), FlatStyle = FlatStyle.Flat, Font = Theme.Ui, TextAlign = ContentAlignment.MiddleLeft,
                ImageAlign = ContentAlignment.MiddleLeft, TextImageRelation = TextImageRelation.ImageBeforeText, Padding = new(16, 0, 0, 0), UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.SlateSel;
            b.FlatAppearance.MouseDownBackColor = Theme.SlateRise;
            b.Click += (_, _) => ShowPage(key);
            b.MouseWheel += (_, e) => Wheel(e.Delta);
            b.Paint += (_, e) =>
            {
                if (key != current) return;
                using var amber = new SolidBrush(Theme.Amber);
                e.Graphics.FillRectangle(amber, 0, 0, 3, b.Height);
            };
            side.Controls.Add(b);
            navButtons[key] = b;
            y += 42;
        }
        var close = new RoundButton("Close", width: 120) { Location = new(20, side.Height - 50), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        close.Click += (_, _) => Close();
        side.Controls.Add(close);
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
            b.BackColor = here ? Theme.SlateRise : Theme.SlateDark;
            b.ForeColor = stressing || logging ? Theme.Warn : here ? Theme.Text : Theme.TextDim;
            b.Image = Icons.Get(stressing ? "flame" : icon, 18, stressing || logging || here ? Theme.Amber : Theme.TextDim);
            b.Text = "  " + (stressing ? "Stress test running" : logging ? key == "Storage" ? "Disk test running" : "Log is running" : text);
            b.Invalidate();
        }
        Text = "Sincere - " + Nav.First(n => n.Key == current).Text + (stress is not null ? "  [Stress test is running]" : "");
    }

    public void ShowPage(string name)
    {
        current = name;
        PaintNav();
        foreach (var (key, page) in pages) page.Visible = key == name;
        if (!pages.TryGetValue(name, out var p)) return;
        madeBy!.Visible = name == "About";
        p.Update_?.Invoke();
        UpdateStrips();
        p.Arrange();
    }

    public IEnumerable<string> PageNames => Nav.Select(n => n.Key);

    private void Wheel(int delta)
    {
        if (pages.TryGetValue(current, out var p)) p.Wheel(delta);
    }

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
        if (WindowState == FormWindowState.Minimized) return;
        UpdateStrips();
        if (pages.TryGetValue(current, out var p)) p.Update_?.Invoke();
    }

    /// <summary>Roda's theme changed: everything is drawn anew in its colours. What is running goes on.</summary>
    private void Recolour()
    {
        SuspendLayout();
        (BackColor, ForeColor, content.BackColor) = (Theme.Slate, Theme.Text, Theme.Slate);
        side.Dispose();
        Controls.Add(side = Side());
        content.BringToFront();
        if (model is not null) BuildPages();
        else foreach (Control c in content.Controls) c.ForeColor = Theme.TextDim;
        ResumeLayout(true);
        ShowPage(current);
        ActiveControl = null;
    }

    private async Task Again()
    {
        UseWaitCursor = true;
        outsideAsked = false;
        try { model = await Task.Run(HardwareReader.Read); model = model with { Storage = model.Storage.Select(s => s with { Disk = WithTest(s.Disk) }).ToList() }; }
        finally { UseWaitCursor = false; }
        BuildPages();
        ShowPage(current);
        pages[current].Say($"Read again at {DateTime.Now:HH:mm}.", Theme.Good);
    }

    // ---- the driver strip ----

    private sealed class Strip : Canvas
    {
        public readonly Label Words = Make.Label("");
        public readonly RoundButton Act = new("", "refresh", amber: true) { Visible = false }, Why = new("Why?", width: 80) { Visible = false };
        public Color Dot = Theme.TextDim;

        public Strip()
        {
            (BackColor, Height) = (Theme.SlateRise, 46);
            Controls.AddRange([Words, Act, Why]);
            Resize += (_, _) => Arrange();
            Paint += (_, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var b = new SolidBrush(Dot);
                e.Graphics.FillEllipse(b, 15, (Height - 14) / 2 + 1, 11, 11);
            };
        }

        public bool WantAct, WantWhy;

        public void Arrange()
        {
            var x = Width - 12;
            foreach (var (b, wanted) in new[] { (Why, WantWhy), (Act, WantAct) })
            {
                b.Visible = wanted;
                if (!wanted) continue;
                x -= b.Width;
                b.Left = x;
                x -= 8;
            }
            Words.MaximumSize = new(Math.Max(200, x - 44), 0);
            Height = Math.Max(46, Words.PreferredHeight + 22);
            Words.Location = new(36, (Height - Words.Height) / 2);
            Act.Top = Why.Top = (Height - 32) / 2;
            Invalidate();
        }
    }

    private readonly List<Strip> strips = [];

    private Strip NewStrip()
    {
        var s = new Strip();
        s.Act.Click += (_, _) => DriverAction();
        s.Why.Click += (_, _) => ShowText("Why the sensor driver matters", Driver().Text
            + "\r\n\r\nWhy a driver? Windows hides most sensors from programs. PawnIO is a small signed driver that lets Sincere read them. It stays until you remove it in Apps."
            + "\r\n\r\nWithout it you still get the summary, the disk temperatures and the stress test.");
        strips.Add(s);
        return s;
    }

    private (bool Ready, Color Colour, string Text, string Act, bool Why) Driver()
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

    private string lastDriver = "";

    private void UpdateStrips()
    {
        var d = Driver();
        foreach (var s in strips)
        {
            if (s.Words.Text == d.Text && d.Text == lastDriver) continue;
            s.Words.Text = d.Text;
            s.Dot = d.Colour;
            (s.WantAct, s.WantWhy) = (d.Act.Length > 0, d.Why);
            s.Act.Text = d.Act;
            s.Act.Width = TextRenderer.MeasureText(d.Act, Theme.Ui).Width + 50;
            s.Arrange();
            (s.Parent as Page)?.Arrange();
        }
        lastDriver = d.Text;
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
        using var f = new Form
        {
            Text = "Sincere - " + title, BackColor = Theme.Slate, Font = Theme.Ui, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            FormBorderStyle = FormBorderStyle.FixedDialog, Icon = Icon,
        };
        var l = Make.Label(text);
        l.MaximumSize = new(510, 0);
        l.Location = new(22, 18);
        var ok = new RoundButton("OK", width: 90);
        ok.Click += (_, _) => f.Close();
        f.Controls.AddRange([l, ok]);
        f.ClientSize = new(560, l.PreferredHeight + 18 + 64);
        ok.Location = new(f.ClientSize.Width - 112, f.ClientSize.Height - 46);
        f.ShowDialog(this);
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
        using var ask = new SaveFileDialog { Filter = filter, FileName = name };
        if (ask.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            File.WriteAllText(ask.FileName, text());
            pages[current].Say($"{what} saved: {ask.FileName}", Theme.Good);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { pages[current].Say($"Could not save: {e.Message} Choose another place.", Theme.Bad); }
    }

    private void SaveReport() => Save("Text file (*.txt)|*.txt", $"hardware-{DateTime.Now:yyyyMMdd-HHmm}.txt", ReportWords, "Report");

    // ---- closing ----

    private bool MayStop(string what) =>
        (!testRunning || sample || MessageBox.Show(this, $"The disk test is running. Stop it and {what}?", "Sincere", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        && (!hub.IsLogging || MessageBox.Show(this, $"The sensor log is running. Stop it and {what}?", "Sincere", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Windows shutting down is not asked to wait.
        if (e.CloseReason == CloseReason.UserClosing) e.Cancel = !MayStop("close");
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        themeTimer.Stop();
        stop.Cancel();
        stress?.Dispose();
        test?.Dispose();
        hub.Dispose();
        base.OnFormClosed(e);
        Environment.Exit(0); // a check still waiting for a dying disk must not keep the program alive
    }
}
