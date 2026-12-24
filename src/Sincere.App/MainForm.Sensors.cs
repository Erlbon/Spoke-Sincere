using System.Drawing.Drawing2D;
using Sincere.Engine;

namespace Sincere.App;

// "Sensors and stress", as Ianitor has it.
internal sealed partial class MainForm
{
    private volatile StressTest? stress;
    private readonly List<double> stressLine = [];
    private double? stressPeak, stressClock;
    private int throttles, hotThrottles;
    private bool wasHeld, stressed, stressAsking;
    private string stressResult = "", stressWords = $"Idle. When you start it, it loads all {Environment.ProcessorCount} threads at once and makes the CPU hot. Save your work first.";
    private Func<Color> stressColour = () => Theme.TextDim;
    private StressCard card = null!;

    private sealed class StressCard : Canvas
    {
        private readonly FlowLayoutPanel head = Make.Heading("flame", "CPU stress test", Theme.SlateRise, Theme.Amber), buttons;
        private readonly Label info = Make.Label("Stop any time. It stops by itself after 10 minutes, or when the CPU reaches 100 C. Without a CPU temperature, only the 10 minutes count. Closing the window stops it too.", dim: true);
        public readonly Label State = Make.Label("", dim: true);
        public readonly Canvas Graph = new() { Height = 130, BackColor = Theme.SlateDark };
        public readonly Grid Facts = new(28, new Col(W: 140, Key: true), new Col(Right: true, Mono: true)) { BackColor = Theme.SlateRise };
        public readonly RoundButton Start = new("Start stress test", "flame", amber: true, width: 170), Stop = new("Stop", width: 80) { Enabled = false }, Save = new("Save report...", "save", width: 140);
        private bool busy;

        public StressCard()
        {
            BackColor = Theme.SlateRise;
            info.Font = Theme.Small;
            Facts.BackColor = Theme.Slate;
            foreach (var b in new[] { Start, Stop, Save }) b.Margin = new(0, 0, 8, 6);
            buttons = Make.Flow(Theme.SlateRise, true, Start, Stop, Save);
            Controls.AddRange([head, State, Graph, Facts, buttons, info]);
            Paint += (_, e) => { using var p = new Pen(Theme.Line, 1); e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); };
            Graph.Resize += (_, _) => Graph.Invalidate();
            Resize += (_, _) => Arrange();
        }

        public void Arrange()
        {
            if (busy) return;
            busy = true;
            var (w, y) = (Width - 28, 12);
            void Put(Control c, int height, int gap) { c.Location = new(14, y); y += height + gap; }
            Put(head, head.GetPreferredSize(Size.Empty).Height, 6);
            State.MaximumSize = info.MaximumSize = buttons.MaximumSize = new(w, 0);
            Graph.Width = Facts.Width = w;
            Put(State, State.Height, 8);
            Put(Graph, Graph.Height, 8);
            Put(Facts, Facts.Height, 12);
            Put(buttons, buttons.GetPreferredSize(new(w, 0)).Height, 4);
            Put(info, info.Height, 12);
            Height = y;
            busy = false;
        }
    }

    private void BuildSensors()
    {
        var p = NewPage("Sensors");
        p.Header("Sensors and stress", "Live temperatures, fan speeds, voltages and clock speeds, plus a CPU stress test. Basic temperatures need no driver. Detailed sensors need the PawnIO driver.");
        p.Add(NewStrip(), 14);
        var g = new Grid(new Col("Sensor"), new Col("Now", 92, Right: true, Mono: true), new Col("Min", 92, Right: true, Mono: true, DropBelow: 440), new Col("Max", 92, Right: true, Mono: true));
        card = new();
        card.Start.Click += (_, _) => StartStress();
        card.Stop.Click += (_, _) => StopStress(null);
        card.Save.Click += (_, _) => SaveReport();
        card.Graph.Paint += (_, e) => PaintStress(e.Graphics, card.Graph.ClientSize);
        if (sample) (stressColour, stressWords) = (() => Theme.Warn, "Running on 16 threads, 2 min 14 s. It stops by itself after 10 minutes or at 100 C.");
        ShowStressButtons();
        p.Add(g, 10, right: card, rightW: 370);
        var note = p.Add(Make.Label("Storage temperatures still show without the driver: they come from SMART. Thermal zones come from the firmware (ACPI) through Windows.", dim: true), 12);
        note.Font = Theme.Small;
        p.Buttons(Refresh_(), CopyText());
        p.Add(Make.Credit("Detailed sensors: LibreHardwareMonitorLib 0.9.6 (MPL-2.0, github.com/LibreHardwareMonitor) with the PawnIO driver (GPL-2.0, pawnio.eu). Thermal zones: ACPI via Windows. Disk temperatures: SMART. Stress: user-mode worker threads."), 16);
        p.Update_ = () =>
        {
            var rows = new List<Row>();
            foreach (var part in groups)
            {
                rows.Add(new(part.Name) { Group = true, Icon = part.Kind });
                rows.AddRange(part.Sensors.Select(s => SensorRow(s, part.Kind)));
            }
            if (zones.Count > 0)
            {
                rows.Add(new("Thermal zones (ACPI, no driver)") { Group = true, Icon = "temp" });
                rows.AddRange(zones.Select(z => new Row(z.Zone.Replace(@"\_TZ.", "Thermal zone "), new Cell(Hw.Temp(z.Celsius), Theme.Temp("cpu", z.Celsius)), new Cell("-", Theme.TextDim), new Cell("-", Theme.TextDim))));
            }
            if (groups.All(x => x.Kind != "storage") && SmartRows("", "").ToList() is { Count: > 0 } disks)
            {
                rows.Add(new("Disks (SMART, no driver)") { Group = true, Icon = "storage" });
                rows.AddRange(disks);
            }
            if (rows.Count == 0)
                rows.Add(new(answered ? "No sensor can be read here. In a virtual machine this is normal." : "Starting the sensors ...") { Note = true, H = 48 });
            var changed = g.Set(rows) | ShowStress() | note.Visible == Driver().Ready;
            note.Visible = !Driver().Ready;
            if (changed) p.Arrange();
        };
    }

    private double? CpuNow() => Hw.Hottest(groups, "cpu") ?? zones.Select(z => (double?)z.Celsius).Max();

    private async void StartStress()
    {
        if (sample || stress is not null || stressAsking) return;
        stressAsking = true;
        try
        {
            // The thermal zones are read only on this page: look now, so that the question is right about the heat limit.
            if (CpuNow() is null) zones = await Task.Run(HardwareReader.ThermalZones);
            if (IsDisposed || MessageBox.Show(this, StressTest.Question(CpuNow()), "CPU stress test", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }
        finally { stressAsking = false; }
        stressLine.Clear();
        (stressPeak, stressClock, throttles, hotThrottles, wasHeld, stressed, stressResult) = (null, null, 0, 0, false, true, "");
        stress = new();
        (stressColour, stressWords) = (() => Theme.Warn, "Starting ...");
        ShowStressButtons();
        pages["Sensors"].Update_!();
        PaintNav();
    }

    private void ShowStressButtons()
    {
        var on = sample || stress is not null;
        (card.Start.Enabled, card.Stop.Enabled, card.Start.Amber, card.Stop.Loud) = (!on, on, !on, on);
    }

    /// <summary>The panel's words and numbers. True when its height changed.</summary>
    private bool ShowStress()
    {
        var before = card.Height;
        (card.State.Text, card.State.ForeColor) = (stressWords, stressColour());
        var words = ThrottleWords();
        var dim = Theme.TextDim;
        Cell Heat(double? t, string none) => t is { } v ? new Cell(Hw.Temp(v), Theme.Temp("cpu", v)) : new Cell(none, dim);
        card.Facts.Set(
        [
            new(zones.Count > 0 && Hw.Hottest(groups, "cpu") is null ? "Thermal zone now" : "Package now", Heat(CpuNow(), "Not available")) { Icon = "temp" },
            new("Peak", Heat(stressPeak, "-")),
            new("Clock under load", stressClock is { } k ? Hw.Mhz(k) : new Cell("-", dim)),
            new("Throttling", new Cell(words, words.StartsWith("Yes") ? Theme.Warn : words == "None" ? Theme.Good : dim)),
        ]);
        card.Arrange();
        card.Graph.Invalidate();
        return card.Height != before;
    }

    private string ThrottleWords() => sample ? "Yes, 3 times (thermal)" : perf?.LimitPercent is null ? "Not available" : throttles == 0 ? "None"
        : $"Yes, {throttles} time{Hw.S(throttles)} ({(hotThrottles * 2 >= throttles ? "thermal" : "power or firmware limit")})";

    private static string Span(TimeSpan t) => t.TotalSeconds >= 60 ? $"{(int)t.TotalMinutes} min {t.Seconds} s" : $"{t.Seconds} s";

    private void StressTick()
    {
        var running = stress!;
        var now = CpuNow();
        if (now is { } v)
        {
            stressLine.Add(v);
            if (stressLine.Count > StressTest.MaxSeconds) stressLine.RemoveAt(0);
            stressPeak = Math.Max(stressPeak ?? v, v);
        }
        stressClock = Hw.Pick(groups, "cpu", "Clock", ["Core #"], highest: true) ?? perf?.ClockMhz ?? stressClock;
        if (perf?.LimitPercent is { } limit)
        {
            if (limit < 100 && !wasHeld) { throttles++; if (now >= 90) hotThrottles++; }
            wasHeld = limit < 100;
        }
        stressWords = $"Running on {running.Threads} threads, {(running.Elapsed.TotalSeconds < 60 ? $"{running.Elapsed.Seconds} second{Hw.S(running.Elapsed.Seconds)}" : Span(running.Elapsed))}. It stops by itself after 10 minutes{(now is null ? ", but not when it is too hot: there is no CPU temperature" : " or at 100 C")}.";
        if (StressTest.LimitReached(running.Elapsed, now) is { } why) StopStress(why);
    }

    private void StopStress(string? why)
    {
        if (stress is not { } s) return;
        var time = Span(s.Elapsed);
        stress = null;
        s.Dispose();
        stressResult = $"Stress test: {s.Threads} threads for {time}. Peak CPU temperature: {(stressPeak is { } p ? Hw.Temp(p) : "Not available")}. Throttling: {ThrottleWords()}.";
        (stressColour, stressWords) = (() => Theme.TextDim, $"Stopped after {time}.{(stressPeak is { } top ? $" Peak was {Hw.Temp(top)}." : "")}");
        if (why is not null) { stressResult += " " + why; (stressColour, stressWords) = (() => Theme.Bad, why + " " + stressWords); }
        ShowStressButtons();
        ShowPage(why is null ? current : "Sensors");
        // Not from inside the timer's own turn: the box would hold up the next reading.
        if (why is not null) BeginInvoke(() => MessageBox.Show(this, why, "Stress test stopped"));
    }

    private void PaintStress(Graphics g, Size size)
    {
        var (w, h) = (size.Width, size.Height);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var edge = new Pen(Theme.Line, 1)) g.DrawRectangle(edge, 0, 0, w - 1, h - 1);
        if (stressLine.Count < 2)
        {
            var none = CpuNow() is null && (answered || stressed);
            TextRenderer.DrawText(g, none ? "No CPU temperature is available (no sensor), but the test still loads the CPU." : "The CPU temperature graph appears here while the test runs.", Theme.Small,
                new Rectangle(10, 0, w - 20, h), Theme.TextDim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        var (lo, hi) = (Math.Min(30, stressLine.Min() - 5), Math.Max(100, stressLine.Max() + 5));
        float Y(double v) => (float)(h - 20 - (v - lo) / (hi - lo) * (h - 28));
        using (var red = new Pen(Theme.Bad, 1) { DashStyle = DashStyle.Dash }) g.DrawLine(red, 0, Y(90), w, Y(90));
        TextRenderer.DrawText(g, "90 C", Theme.Small, new Rectangle(w - 60, (int)Y(90) - 18, 54, 16), Theme.Bad, Grid.Right_);
        using (var line = new Pen(Theme.Amber, 2)) g.DrawLines(line, stressLine.Select((v, i) => new PointF(2 + i * (w - 4f) / (stressLine.Count - 1), Y(v))).ToArray());
        TextRenderer.DrawText(g, "start", Theme.Small, new Rectangle(6, h - 18, 60, 16), Theme.TextDim, Grid.Left_);
        TextRenderer.DrawText(g, "now", Theme.Small, new Rectangle(w - 66, h - 18, 60, 16), Theme.TextDim, Grid.Right_);
    }
}
