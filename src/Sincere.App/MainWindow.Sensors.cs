using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Roda.Common;
using Sincere.Engine;

namespace Sincere.App;

// "Sensors and stress".
internal sealed partial class MainWindow
{
    private volatile StressTest? stress;
    private readonly List<double> stressLine = [];
    private double? stressPeak, stressClock;
    private int throttles, hotThrottles;
    private bool wasHeld, stressed, stressAsking;
    private string stressResult = "", stressWords = $"Idle. When you start it, it loads all {Environment.ProcessorCount} threads at once and makes the CPU hot. Save your work first.";
    private Func<Brush> stressColour = () => Theme.TextDim;
    private StressCard card = null!;

    private sealed class StressCard
    {
        public readonly TextBlock State = Make.Label("", dim: true);
        public readonly Drawn Graph;
        public readonly Table Facts = new(28, Theme.Slate, new Col(W: 162, Key: true), new Col(Right: true, Mono: true));
        public readonly LookButton Start = new("Start stress test", "flame", amber: true), Stop = new("Stop", width: 80), Save = new("Save report...", "save");
        public readonly DecoBorder Box;

        public StressCard(Action<DrawingContext, Drawn> paint)
        {
            Graph = new(130, paint) { Margin = new(0, 8, 0, 8) };
            State.Margin = new(0, 8, 0, 0);
            var info = Make.Label("Stop any time. It stops by itself after 10 minutes, or when the CPU reaches 100 C. Without a CPU temperature, only the 10 minutes count. Closing the window stops it too.", dim: true, Theme.Small);
            var buttons = Make.Flow(Start, Stop, Save);
            buttons.Margin = new(0, 12, 0, 4);
            Box = Make.Box(new StackPanel { Children = { Make.Heading("flame", "CPU stress test", Theme.Amber), State, Graph, Facts, buttons, info } }, new(14, 12, 14, 12));
        }
    }

    private void BuildSensors()
    {
        var p = NewPage("Sensors");
        p.Header("Sensors and stress", "Live temperatures, fan speeds, voltages and clock speeds, plus a CPU stress test. Basic temperatures need no driver. Detailed sensors need the PawnIO driver.");
        p.Add(NewStrip(), 14);
        var g = new Table(new Col("Sensor"), new Col("Now", 92, Right: true, Mono: true), new Col("Min", 92, Right: true, Mono: true, DropBelow: 440), new Col("Max", 92, Right: true, Mono: true));
        card = new(PaintStress);
        card.Start.Click += (_, _) => StartStress();
        card.Stop.Click += (_, _) => StopStress(null);
        card.Save.Click += (_, _) => SaveReport();
        if (sample) (stressColour, stressWords) = (() => Theme.Warn, "Running on 16 threads, 2 min 14 s. It stops by itself after 10 minutes or at 100 C.");
        ShowStressButtons();
        p.Add(new Beside(g, card.Box, 390), 10);
        var note = p.Add(Make.Label("Storage temperatures still show without the driver: they come from SMART. Thermal zones come from the firmware (ACPI) through Windows.", dim: true, Theme.Small), 12);
        p.Buttons(Refresh_(), CopyText());
        p.Add(Make.Label("Detailed sensors: LibreHardwareMonitorLib 0.9.6 (MPL-2.0, github.com/LibreHardwareMonitor) with the PawnIO driver (GPL-2.0, pawnio.eu). Thermal zones: ACPI via Windows. Disk temperatures: SMART. Stress: user-mode worker threads.", dim: true, Theme.Credit), 16);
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
            g.Set(rows);
            ShowStress();
            note.Show(!Driver().Ready);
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
            if (closed || MessageBox.Show(this, StressTest.Question(CpuNow()), "CPU stress test", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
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
        (card.Start.IsEnabled, card.Stop.IsEnabled, card.Start.Amber, card.Stop.Loud) = (!on, on, !on, on);
    }

    /// <summary>The panel's words and numbers.</summary>
    private void ShowStress()
    {
        (card.State.Text, card.State.Foreground) = (stressWords, stressColour());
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
        card.Graph.InvalidateVisual();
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
        if (why is not null) Post(() => MessageBox.Show(this, why, "Stress test stopped"));
    }

    private void PaintStress(DrawingContext g, Drawn on)
    {
        var (w, h) = (on.ActualWidth, on.ActualHeight);
        if (stressLine.Count < 2)
        {
            var none = CpuNow() is null && (answered || stressed);
            var words = Paint.Words(none ? "No CPU temperature is available (no sensor), but the test still loads the CPU." : "The CPU temperature graph appears here while the test runs.", Theme.Small, Theme.TextDim, on, w - 20,
                wrap: true, TextAlignment.Center);
            g.DrawText(words, new(10, (h - words.Height) / 2));
            return;
        }
        var (lo, hi) = (Math.Min(30, stressLine.Min() - 5), Math.Max(100, stressLine.Max() + 5));
        double Y(double v) => h - 20 - (v - lo) / (hi - lo) * (h - 28);
        g.DrawLine(new(Theme.Bad, 1) { DashStyle = DashStyles.Dash }, new(1, Y(90)), new(w - 1, Y(90)));
        g.Write("90 C", Theme.Small, new(w - 60, Y(90) - 18, 54, 16), Theme.Bad, on, TextAlignment.Right);
        g.Curve(new(Theme.Amber, 2), [.. stressLine.Select((v, i) => new Point(2 + i * (w - 4) / (stressLine.Count - 1), Y(v)))]);
        g.Write("start", Theme.Small, new(6, h - 18, 60, 16), Theme.TextDim, on);
        g.Write("now", Theme.Small, new(w - 66, h - 18, 60, 16), Theme.TextDim, on, TextAlignment.Right);
    }
}
