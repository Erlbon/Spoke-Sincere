using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Roda.Common;
using Sincere.Engine;

namespace Sincere.App;

// The sensor graph and log, the health check, and the comparison.
internal sealed partial class MainWindow
{
    // ---- sensor graph ----

    // Checked for colour-blind readers, on dark and on light ground; a sensor keeps its place in the order.
    private static readonly Brush[] OnDark = [.. new uint[] { 0xFF338CED, 0xFFE76624, 0xFF00A888, 0xFFD28E05, 0xFFE24D8B, 0xFF0AAC23, 0xFF9887EF, 0xFFEB6263 }.Select(Palette.Plain)];
    private static readonly Brush[] OnLight = [.. new uint[] { 0xFF1F6FCB, 0xFFC4510F, 0xFF007F68, 0xFF946300, 0xFFC4357A, 0xFF107A1C, 0xFF6A4CE2, 0xFFB8323A }.Select(Palette.Plain)];

    private static Brush[] Colours => Theme.IsLight ? OnLight : OnDark;

    private readonly Dictionary<string, int> drawn = [];
    private string graphKind = "Temperature", logFile = "", logWords = "";
    private Func<Brush> logColour = () => Theme.TextDim;
    private int graphMinutes = 15;
    private Point? mouse;

    private void BuildGraph()
    {
        var p = NewPage("Graph");
        p.Header("Sensor graph", "One kind of sensor over time. Click a sensor in the table to draw it or take it away.");
        var kinds = SensorReader.Kinds.Select(k => (Key: k, Button: Button(k, "", () => ShowKind(k), view: true))).ToList();
        var times = new[] { 15, 60 }.Select(m => (Key: m, Button: Button(m == 60 ? "1 hour" : $"{m} min", "", () => { graphMinutes = m; p.Update_!(); }, view: true))).ToList();
        foreach (var b in kinds.Select(k => k.Button).Concat(times.Select(t => t.Button))) b.Margin = new(0, 0, 4, 4);
        times[0].Button.Margin = new(20, 0, 4, 4);
        p.Add(Make.Flow([.. kinds.Select(k => k.Button), .. times.Select(t => t.Button)]), 8);
        var graph = p.Add(new Drawn(250, PaintGraph), 10);
        graph.MouseMove += (_, e) => { mouse = e.GetPosition(graph); graph.InvalidateVisual(); };
        graph.MouseLeave += (_, _) => { mouse = null; graph.InvalidateVisual(); };
        var g = p.Add(new Table(new Col("", 34), new Col("Part"), new Col("Sensor"), new Col("Now", 100, Right: true, Mono: true), new Col("Min", 100, Right: true, Mono: true), new Col("Max", 100, Right: true, Mono: true)), 14);
        var start = Button("Start log...", "save", StartLog, amber: true);
        var end = Button("Stop log", "", () => { hub.StopLog(); LogEnded("Log saved: " + logFile, () => Theme.Good); });
        p.Buttons(start, end);

        void ShowKind(string kind)
        {
            graphKind = kind;
            drawn.Clear();
            foreach (var t in OfKind().Where(t => !t.Latest.IsLimit).Take(Colours.Length)) Toggle(t);
            p.Update_!();
        }
        void Toggle(SensorTrack t)
        {
            if (drawn.Remove(t.Latest.Id)) return;
            if (Enumerable.Range(0, Colours.Length).Except(drawn.Values).Select(c => (int?)c).FirstOrDefault() is { } free) drawn[t.Latest.Id] = free;
        }
        var chosen = drawn.Count > 0;
        p.Update_ = () =>
        {
            if (!chosen && OfKind().Any()) { chosen = true; ShowKind(graphKind); return; }
            foreach (var (key, b) in kinds)
            {
                b.Show(key == graphKind || history.Tracks.Any(t => t.Latest.Kind == key));
                b.Chosen = key == graphKind;
            }
            foreach (var (key, b) in times) b.Chosen = key == graphMinutes;
            var rows = OfKind().Select(t => new Row(drawn.TryGetValue(t.Latest.Id, out var c) ? new Cell("■", Colours[c]) : new Cell("□", Theme.TextFaint), t.Latest.Hardware, t.Latest.Name,
                Hw.SensorValue(graphKind, t.Latest.Value), new Cell(Hw.SensorValue(graphKind, t.Min), Theme.TextDim), new Cell(Hw.SensorValue(graphKind, t.Max), Theme.TextDim))
                { Click = () => { Toggle(t); p.Update_!(); } }).ToList();
            if (rows.Count == 0) rows.Add(new(answered ? "No sensor of this kind can be read here." : "Starting the sensors ...") { Note = true });
            var logging = hub.IsLogging;
            (start.IsEnabled, start.Amber, end.IsEnabled, end.Loud) = (!logging, !logging, logging, logging);
            if (p.Status!.Text != logWords) p.Say(logWords, logColour());
            graph.InvalidateVisual();
            g.Set(rows);
        };
    }

    private IEnumerable<SensorTrack> OfKind() => history.Tracks.Where(t => t.Latest.Kind == graphKind);

    private async void StartLog()
    {
        var ask = new SaveFileDialog
        {
            Title = RodaLanguage.Text("Log all sensors to a new file, on a disk you trust"), Filter = RodaLanguage.Text("CSV file (*.csv)|*.csv"),
            FileName = $"sensors-{Environment.MachineName.ToLowerInvariant()}-{DateTime.Now:yyyy-MM-dd-HHmm}.csv",
            OverwritePrompt = false, // an older log is never written over
        };
        if (ask.ShowDialog(this) != true) return;
        try
        {
            logFile = ask.FileName;
            await Task.Run(() => hub.StartLog(logFile));
            LogEnded("Logging all sensors to " + logFile, () => Theme.Warn);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { LogEnded("The log did not start: " + x.Message, () => Theme.Bad); }
    }

    private void LogEnded(string words, Func<Brush> colour)
    {
        (logWords, logColour) = (words, colour);
        PaintNav();
        if (pages.TryGetValue("Graph", out var p)) p.Update_!();
    }

    private void PaintGraph(DrawingContext g, Drawn on)
    {
        var (w, h) = (on.ActualWidth, on.ActualHeight);
        void Say(string text, double x, double y, double width, Brush b, TextAlignment align = TextAlignment.Left) => g.Write(text, Theme.Small, new(x, y, width, 18), b, on, align);

        var lines = history.Tracks.Where(t => drawn.ContainsKey(t.Latest.Id)).ToList();
        var end = lines.SelectMany(t => t.Samples.TakeLast(1)).Select(s => s.Time).DefaultIfEmpty(DateTime.Now).Max();
        var start = end - TimeSpan.FromMinutes(graphMinutes);
        var values = lines.SelectMany(t => t.Samples).Where(s => s.Time >= start && s.Value is not null).Select(s => s.Value!.Value).ToList();
        if (values.Count == 0)
        {
            Say(lines.Count == 0 ? "Click a sensor below to draw it." : "No readings yet.", 0, h / 2 - 9, w, Theme.TextDim, TextAlignment.Center);
            return;
        }
        var (from, to, step) = GraphScale.Nice(values.Min(), values.Max());
        var plot = new Rect(new Point(78, 16), new Point(w - 16, h - 26));
        double X(DateTime t) => plot.Left + (t - start) / (end - start) * plot.Width;
        double Y(double v) => plot.Bottom - (v - from) / (to - from) * plot.Height;
        for (var v = from; v <= to + step / 2; v += step)
        {
            g.Fill(Theme.SlateRise, new(plot.Left, Math.Round(Y(v)), plot.Width, 1));
            Say(Hw.SensorValue(graphKind, Math.Round(v, 3)), 4, Y(v) - 9, 68, Theme.TextDim, TextAlignment.Right);
        }
        for (var i = 0; i <= 3; i++)
            Say((start + (end - start) * (i / 3.0)).ToString("HH:mm", Ic), Math.Clamp(plot.Left + plot.Width * i / 3 - 30, plot.Left, plot.Right - 60), plot.Bottom + 5, 60, Theme.TextDim,
                i == 0 ? TextAlignment.Left : i == 3 ? TextAlignment.Right : TextAlignment.Center);

        foreach (var t in lines)
        {
            var brush = Colours[drawn[t.Latest.Id]];
            var pen = new Pen(brush, 2) { LineJoin = PenLineJoin.Round };
            var run = new List<Point>();
            void Flush() { g.Curve(pen, run); run.Clear(); }
            foreach (var (time, value) in t.Samples.Where(s => s.Time >= start))
                if (value is { } v) run.Add(new(X(time), Y(v)));
                else Flush(); // a missing reading is a gap
            Flush();
            if (t.Samples.LastOrDefault(s => s.Value is not null && s.Time >= start) is { Value: { } last } at) g.DrawEllipse(brush, null, new(X(at.Time), Y(last)), 4, 4);
        }

        if (mouse is not { } m || m.X < plot.Left || m.X > plot.Right) return;
        var wanted = start + (end - start) * ((m.X - plot.Left) / plot.Width);
        var near = lines.SelectMany(t => t.Samples).MinBy(s => (s.Time - wanted).Duration()).Time;
        if (near < start) return;
        var nx = Math.Round(X(near));
        g.Fill(Theme.Line, new(nx, plot.Top, 1, plot.Height));
        var rows = lines.Select(t => (Colour: Colours[drawn[t.Latest.Id]], Value: t.Samples.FirstOrDefault(s => s.Time == near).Value, t.Latest)).OrderByDescending(r => r.Value ?? double.MinValue)
            .Select(r => (r.Colour, Text: $"{Hw.SensorValue(graphKind, r.Value)}   {r.Latest.Hardware}: {r.Latest.Name}")).ToList();
        var bw = Math.Min(360, Math.Ceiling(rows.Max(r => Paint.Words(r.Text, Theme.Small, Theme.Text, on).Width)) + 40);
        var box = new Rect(nx + 12 + bw > w ? Math.Max(2, nx - 12 - bw) : nx + 12, 8, bw, 14 + 18 * (rows.Count + 1));
        g.DrawGeometry(Theme.Line, null, DecoGeometry.Chamfer(box, new(4), new(0)));
        g.DrawGeometry(Theme.SlateRise, null, DecoGeometry.Chamfer(box, new(4), new(1)));
        Say(near.ToString("HH:mm:ss", Ic), box.X + 10, box.Y + 5, bw - 20, Theme.TextDim);
        for (var i = 0; i < rows.Count; i++)
        {
            var y = box.Y + 5 + 18 * (i + 1);
            g.Fill(rows[i].Colour, new(box.X + 10, y + 5, 8, 8));
            Say(rows[i].Text, box.X + 24, y, bw - 30, Theme.Text);
        }
    }

    // ---- health check ----

    private CheckReport? report;
    private int checkDays = 30;
    private bool checking;
    private string checkProblem = "";

    private void BuildCheck()
    {
        var p = NewPage("Check");
        var sub = p.Header("Health check", "Looking ...");
        var spans = new[] { (1, "1 day"), (7, "7 days"), (30, "30 days"), (365, "1 year"), (3650, "All") }
            .Select(s => (Days: s.Item1, Button: Button(s.Item2, "", async () => { checkDays = s.Item1; await RunCheck(); }, view: true))).ToList();
        foreach (var (_, b) in spans) b.Margin = new(0, 0, 4, 4);
        p.Add(Make.Flow([.. spans.Select(s => s.Button)]), 14);
        var notes = p.Add(Make.Label("", dim: true), 14);
        p.Section("pulse", "Found");
        var found = p.Add(new Table(new Col(W: 230, Key: true), new Col()), 16);
        p.Section("windows", "Events and crash dumps");
        var events = p.Add(new Table(new Col("Times", 60, Right: true, Mono: true), new Col("What happened"), new Col("First", 140), new Col("Last", 140)), 16);
        p.Section("storage", "Disks");
        var disks = p.Add(new Table(new Col(W: 270, Key: true), new Col()), 18);
        var save = Button("Save check...", "save", () => Save("Saved check (*.json)|*.json", $"{report!.Machine.ToLowerInvariant()}-{report.TakenAt:yyyy-MM-dd-HHmm}.json", () => ReportFile.ToJson(report), "Check"));
        var copy = Button("Copy as text", "copy", () => Copy(() => ReportText.Report(report!)));
        p.Buttons(Button("Check again", "refresh", async () => await RunCheck()), save, copy, Opens("Reliability history", "perfmon.exe", "/rel"));

        CheckReport? shown = null;
        p.Update_ = () =>
        {
            foreach (var (days, b) in spans) (b.Chosen, b.IsEnabled) = (days == checkDays, !checking);
            (save.IsEnabled, copy.IsEnabled) = (report is not null, report is not null);
            sub.Text = checking ? "Checking ..." : checkProblem.Length > 0 ? checkProblem
                : report is null ? "" : $"{report.Machine}, {ReportText.When(report.Window.From)} to {ReportText.When(report.Window.To)}. Red and amber need a look.";
            if (report is not { } r || shown == r) return;
            shown = r;
            notes.Text = string.Join("\n", r.Notes);
            notes.Show(r.Notes.Count > 0);

            var noEvents = r.Unread.Contains("the event log");
            static Cell Number(int n, bool unread) => unread ? new Cell("Not read", Theme.Warn) : n == 0 ? new Cell("None", Theme.Good) : new Cell(n.ToString(Ic), Theme.Bad);
            found.Set([.. Enum.GetValues<EventCategory>().Select((c, i) => new Row(ReportText.Title(c), Number(r.Count(c), noEvents)) { Icon = i == 0 ? "pulse" : null }),
                new("Crash dumps", Number(r.Dumps.Count, r.Unread.Contains("crash dumps"))), new("Disks not well", Number(r.Disks.Count(d => d.IsConcern), r.Unread.Contains("the disks")))]);

            List<Row> rows =
            [
                .. r.Events.OrderByDescending(e => e.Last).Select(e => new Row(e.Count.ToString(Ic), new Cell(e.Meaning,
                    Sub: string.Join(", ", e.Details.Take(3).Select(d => $"{d.Value} x {d.Key}").Prepend($"{e.Source.Replace("Microsoft-Windows-", "")} {e.Id}"))), ReportText.When(e.First), ReportText.When(e.Last)) { H = 48 }),
                .. r.Dumps.Select(d => new Row("1", new Cell("Crash dump: " + (d.Code is { } c ? $"0x{c:X} " : "") + d.Name, Sub: Hw.Join(" - ", d.File, d.Likely)), ReportText.When(d.When), ReportText.When(d.When)) { H = 48 }),
            ];
            events.Set(rows.Count > 0 ? rows : [new(noEvents ? "The event log could not be read." : "No hardware events in this time.") { Note = true }]);

            disks.Set(r.Unread.Contains("the disks") ? [new("The disks could not be read.") { Note = true }] : r.Disks.Select(d => new Row(d.Model,
                new Cell($"{Hw.Health(d.Health)}, {ReportText.Size(d.Size)} {d.Bus}{(d.Link is { } l ? ", " + l.Short : "")}{(d.Test is { } t ? "\n" + t.Words : "")}", d.IsConcern ? d.Health == "Warning" ? Theme.Warn : Theme.Bad : Theme.Good,
                    d.CountersRead ? ReportText.Counters(d) : "Temperature, wear, errors and hours need administrator", Wrap: true)) { H = 48, Icon = "badge:" + d.Badge }).ToList());
        };
    }

    private async Task RunCheck()
    {
        if (checking || sample) return;
        (checking, checkProblem) = (true, "");
        pages["Check"].Update_!();
        try
        {
            var now = DateTime.Now;
            var days = checkDays;
            report = WithTests(await Task.Run(() => HealthCheck.Run(new(now.AddDays(-days), now), hub.ReadNow)));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { checkProblem = "The check failed: " + e.Message; }
        checking = false;
        pages["Check"].Update_!();
    }

    // ---- compare ----

    private readonly List<CheckReport> reports = [];
    private string compareWords = "";

    private void BuildCompare()
    {
        var p = NewPage("Compare");
        var sub = p.Header("Compare", "Save a check on each PC (or before and after a change), then add them here. Amber: the checks differ.");
        var table = p.Add(new Table(new Col()), 16);
        p.Section("storage", "Disks");
        var disks = p.Add(new Table(new Col(W: 270, Key: true), new Col()), 18);
        p.AllowDrop = true;
        p.DragOver += (_, e) => (e.Effects, e.Handled) = (e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None, true);
        p.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddSaved(files); };
        p.Buttons(
            Button("Add saved checks...", "copy", () =>
            {
                var ask = new OpenFileDialog { Filter = RodaLanguage.Text("Saved checks (*.json)|*.json"), Multiselect = true };
                if (ask.ShowDialog(this) == true) AddSaved(ask.FileNames);
            }, amber: true),
            Button("Add this PC's check", "pulse", () => { if (report is null) p.Say("The check of this PC is not finished yet."); else { Keep(report); compareWords = ""; Fill(); } }),
            Button("Clear", "", () => { reports.Clear(); compareWords = ""; Fill(); }));

        void Fill()
        {
            p.Say(compareWords, Theme.Warn);
            if (reports.Count == 0)
            {
                table.Cols = [new Col()];
                table.Set([new("No checks added yet.") { Note = true }]);
                disks.Set([new("No checks added yet.") { Note = true }]);
                return;
            }
            var rows = ReportText.CompareRows(reports);
            table.Cols = [new Col("", 230), .. rows[0].Skip(1).Select(h => new Col(h))];
            table.Set(rows.Skip(1).Select(r =>
            {
                var differs = r[0] is not ("Taken" or "Window" or "Administrator") && r.Skip(1).Distinct().Count() > 1;
                return new Row([new Cell(r[0], Theme.TextDim), .. r.Skip(1).Select(v => (Cell?)new Cell(v, differs ? Theme.Warn : Theme.Text))]);
            }).ToList());

            var list = new List<Row>();
            foreach (var disk in ReportText.SameDisks(reports))
            {
                var machines = disk.Select(x => x.Report.Machine).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                list.Add(new(disk[0].Disk.Model + (machines.Count > 1 ? "  (the same disk in " + string.Join(" and ", machines) + ")" : "")) { Group = true, Icon = "badge:" + disk[0].Disk.Badge });
                list.AddRange(disk.Select(x => new Row(x.Report.Machine + "  " + ReportText.When(x.Report.TakenAt), new Cell(ReportText.Disk(x.Disk, Hw.Health(x.Disk.Health)),
                    x.Disk.IsConcern ? Theme.Bad : Theme.Text, Wrap: true))));
            }
            disks.Set(list);
        }
        CheckReport[]? shown = null;
        p.Update_ = () =>
        {
            if (shown is not null && shown.SequenceEqual(reports)) return;
            shown = [.. reports];
            Fill();
        };
    }

    /// <summary>The same check twice says nothing.</summary>
    private void Keep(CheckReport r)
    {
        if (!reports.Any(x => x.Machine == r.Machine && x.TakenAt == r.TakenAt)) reports.Add(r);
    }

    public void AddSaved(IEnumerable<string> files)
    {
        var problems = new List<string>();
        foreach (var f in files)
        {
            try { Keep(ReportFile.FromJson(File.ReadAllText(f))); }
            catch (JsonException) { problems.Add($"{Path.GetFileName(f)} is not a saved check."); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problems.Add(e.Message); }
        }
        compareWords = string.Join(" ", reports.Count > 0 ? problems.Concat(ReportText.CompareNotes(reports)) : problems);
        if (pages.TryGetValue("Compare", out var p)) { p.Update_!(); p.Say(compareWords, Theme.Warn); }
    }
}
