using System.Drawing.Drawing2D;
using Sincere.Engine;

namespace Sincere.App;

// The disk test, on the Storage page: a card like the stress test's.
internal sealed partial class MainForm
{
    private DiskTest? test;
    private bool testRunning, testRepeat;
    private readonly Dictionary<string, DiskTestResult> tested = [];
    private double? testPeak;
    private int? testEvents;
    private string testWords = "";
    private Func<Color> testColour = () => Theme.TextDim;
    private TestCard testCard = null!;

    private static string TestKey(DiskHealth d) => $"{d.Number}|{d.Serial}|{d.Model}";

    /// <summary>The disk with its latest test.</summary>
    private DiskHealth WithTest(DiskHealth d) => tested.TryGetValue(TestKey(d), out var r) ? d with { Test = r } : d;

    private CheckReport WithTests(CheckReport r) => tested.Count == 0 ? r : r with { Disks = r.Disks.Select(WithTest).ToList() };

    private sealed class TestCard : Canvas
    {
        private readonly FlowLayoutPanel head = Make.Heading("storage", "Disk test", Theme.SlateRise, Theme.Amber), buttons;
        private readonly Label info = Make.Label("Reads every byte of a disk and changes nothing. A failing disk or slot shows up as read errors, slow answers, or a disk that disappears. "
            + "To find a bad slot, test the same disk in each slot and save a check after each. An SSD answers for its empty parts without reading them, so test one that has files on it.", dim: true);
        public readonly Label State = Make.Label("", dim: true);
        public readonly Canvas Graph = new() { Height = 130, BackColor = Theme.SlateDark, Visible = false };
        public readonly Grid Facts = new(28, new Col(W: 170, Key: true), new Col()) { BackColor = Theme.Slate, Visible = false };
        public readonly List<(StorageDisk Disk, RoundButton Button)> Starts = [];
        public readonly RoundButton Stop = new("Stop", width: 80) { Enabled = false }, Repeat = new("Repeat: off", "refresh", width: 130), Admin = new("Restart as administrator", "refresh", amber: true);
        private bool busy;

        public TestCard(IReadOnlyList<StorageDisk> disks)
        {
            BackColor = Theme.SlateRise;
            info.Font = Theme.Small;
            foreach (var d in disks) Starts.Add((d, new RoundButton("Test disk " + d.Disk.Number, "badge:" + d.Disk.Badge, amber: true, width: 160)));
            buttons = Make.Flow(Theme.SlateRise, true, [Admin, .. Starts.Select(s => s.Button), Stop, Repeat]);
            foreach (Control b in buttons.Controls) b.Margin = new(0, 0, 8, 6);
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
            Put(State, State.PreferredHeight, 8);
            if (Graph.Visible) Put(Graph, Graph.Height, 8);
            if (Facts.Visible) Put(Facts, Facts.Height, 12);
            Put(buttons, buttons.GetPreferredSize(new(w, 0)).Height, 4);
            Put(info, info.GetPreferredSize(new(w, 0)).Height, 12);
            Height = y;
            busy = false;
        }
    }

    private TestCard BuildDiskTest(IReadOnlyList<StorageDisk> disks)
    {
        testCard = new(disks);
        foreach (var (d, b) in testCard.Starts) b.Click += (_, _) => StartTest(d.Disk);
        testCard.Stop.Click += (_, _) => test?.Stop("Stopped by you.");
        testCard.Repeat.Click += (_, _) => { testRepeat = !testRepeat; ShowTest(); };
        testCard.Admin.Click += (_, _) => DriverAction();
        testCard.Graph.Paint += (_, e) => PaintTest(e.Graphics, testCard.Graph.ClientSize);
        return testCard;
    }

    private async void StartTest(DiskHealth disk)
    {
        if (sample || testRunning) return;
        if (MessageBox.Show(this, $"Read all of disk {disk.Number} ({disk.Model}, {ReportText.Size(disk.Size)})?\r\n\r\nNothing on it is changed. But if the disk or its slot is faulty, Windows may freeze or crash. Save your work in other programs first.",
            "Disk test", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        var t = new DiskTest(disk, testRepeat);
        (test, testRunning, testPeak, testEvents) = (t, true, null, null);
        t.Start();
        TestTick();
        PaintNav();
        ShowPage(current);

        while (!t.Finished.IsCompleted)
        {
            testEvents = await Task.Run(() => TestEvents(t)) ?? testEvents;
            await Task.WhenAny(t.Finished, Task.Delay(10000));
        }
        await Task.Delay(2000); // Windows writes its errors a little later
        testEvents = await Task.Run(() => TestEvents(t)) ?? testEvents;
        if (IsDisposed) return;

        testRunning = false;
        var r = t.Result(testPeak, testEvents);
        if (r.BytesRead > 0 || r.Failed)
        {
            tested[TestKey(disk)] = r;
            model = model! with { Storage = model.Storage.Select(s => s with { Disk = WithTest(s.Disk) }).ToList() };
            if (report is not null) report = WithTests(report);
        }
        var well = !r.Failed && r.Ended.Length == 0 && r.Slow == 0 && r.WindowsErrors is 0;
        (testColour, testWords) = (() => r.Failed ? Theme.Bad : well ? Theme.Good : Theme.Warn,
            r.Ended.Length > 0 ? r.Ended : $"Disk {disk.Number} is read to its end in {Span(t.Elapsed)}. " + (well ? "No problem found." : "See below."));
        PaintNav();
        ShowPage(r.Failed ? "Storage" : current);
        ShowTest();
    }

    private static int? TestEvents(DiskTest t)
    {
        try
        {
            return EventGrouper.Group(EventReader.Read(new(t.StartedAt, DateTime.Now))).Where(e => e.Category is EventCategory.Storage or EventCategory.Whea or EventCategory.FileSystem).Sum(e => e.Count);
        }
        catch (Exception e) when (e is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The tested disk's own sensor. Two disks of the same model cannot be told apart: then none.</summary>
    private double? TestCelsius()
    {
        if (test is null) return null;
        var mine = groups.Where(g => g.Kind == "storage" && test.Disk.Model.Contains(g.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mine.Count != 1) return null;
        return mine[0].Sensors.Where(s => s.Type == "Temperature" && s.Value > 0 && !new SensorReading("", "", "", s.Name, "", null).IsLimit).Select(s => s.Value).Max();
    }

    private void TestTick()
    {
        if (test is not { } t || !testRunning) return;
        if (TestCelsius() is { } c)
        {
            testPeak = Math.Max(testPeak ?? c, c);
            var limit = t.Disk.Badge == "HDD" ? 65 : 85;
            if (c >= limit) t.Stop($"Stopped by itself: the disk reached {c:0} C.");
        }
        (testColour, testWords) = t.Finished.IsCompleted ? ((Func<Color>)(() => Theme.TextDim), "Looking for errors in Windows ...")
            : t.Waiting.TotalSeconds >= 3 ? ((Func<Color>)(() => Theme.Bad), $"The disk has not answered for {Span(t.Waiting)}.")
            : ((Func<Color>)(() => Theme.Warn), $"Reading disk {t.Disk.Number} ({t.Disk.Model}) ... {Span(t.Elapsed)}");
    }

    /// <summary>The card's words and numbers. True when its height changed.</summary>
    private bool ShowTest()
    {
        var before = testCard.Height;
        var may = elevated || sample;
        var idle = may ? "Idle. It takes a few minutes for an SSD, and hours for a big hard disk." : "Reading a whole disk needs administrator.";
        (testCard.State.Text, testCard.State.ForeColor) = test is null ? (idle, Theme.TextDim) : (testWords, testColour());
        foreach (var (_, b) in testCard.Starts) (b.Enabled, b.Amber, b.Visible) = (!testRunning, !testRunning, may);
        (testCard.Stop.Enabled, testCard.Stop.Amber, testCard.Stop.Visible) = (testRunning, testRunning, may);
        (testCard.Repeat.Text, testCard.Repeat.Enabled, testCard.Repeat.Visible) = (testRepeat ? "Repeat: on" : "Repeat: off", !testRunning, may);
        testCard.Admin.Visible = !may;
        testCard.Graph.Visible = testCard.Facts.Visible = test is not null;
        if (test is { } t)
        {
            static Cell Number(int n) => n == 0 ? new Cell("None", Theme.Good) : new Cell(n.ToString(Ic), Theme.Bad);
            var all = t.Size > 0 ? t.Size : 1;
            var pass = t.BytesRead % all;
            testCard.Facts.Set(
            [
                new("Read", $"{ReportText.Size(t.BytesRead)} of {ReportText.Size(t.Size)}" + (t.Passes == 0 ? $" ({pass * 100 / all} %)" : t.Passes > 1 || pass > 0 ? $", {t.Passes} time{Hw.S(t.Passes)} to the end" : "")) { Icon = "badge:" + t.Disk.Badge },
                new("Speed", t.MbPerSecond > 0 ? $"{t.MbPerSecond.ToString("0", Ic)} MB/s on average" : "-"),
                new("Read errors", Number(t.Errors)),
                new("Slow answers", t.Slow == 0 ? new Cell("None over 1 second", Theme.Good) : new Cell($"{t.Slow} over 1 second", Theme.Warn)),
                new("Errors in Windows", testEvents is { } n ? Number(n) : new Cell("-", Theme.TextDim)),
                new("Hottest", testPeak is { } c ? new Cell(Hw.Temp(c), Theme.Temp("storage", c)) : new Cell("Not available", Theme.TextDim)),
            ]);
            testCard.Graph.Invalidate();
        }
        testCard.Arrange();
        return testCard.Height != before;
    }

    private void PaintTest(Graphics g, Size size)
    {
        var (w, h) = (size.Width, size.Height);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var edge = new Pen(Theme.Line, 1)) g.DrawRectangle(edge, 0, 0, w - 1, h - 1);
        if (test is not { } t) return;
        var (speeds, bad, slow) = t.Map();
        var top = speeds.Max() is > 0 and var m ? m * 1.15 : 1;
        float X(double i) => 2 + (float)(i / DiskTest.Pieces * (w - 4));
        for (var i = 0; i < DiskTest.Pieces; i++)
        {
            if (!bad[i] && !slow[i]) continue;
            using var mark = new SolidBrush(bad[i] ? Theme.Bad : Theme.Warn);
            g.FillRectangle(mark, X(i), 2, Math.Max(2, X(i + 1) - X(i)), h - 22);
        }
        var line = speeds.Select((v, i) => (v, i)).Where(p => p.v is not null).Select(p => new PointF(X(p.i + 0.5), (float)(h - 20 - p.v!.Value / top * (h - 28)))).ToArray();
        using (var pen = new Pen(Theme.Amber, 2) { LineJoin = LineJoin.Round }) if (line.Length > 1) g.DrawLines(pen, line);
        void Say(string text, int x, TextFormatFlags f, int y) => TextRenderer.DrawText(g, text, Theme.Small, new Rectangle(x, y, 190, 16), Theme.TextDim, f);
        Say("start of the disk", 6, Grid.Left_, h - 18);
        Say("end", w - 196, Grid.Right_, h - 18);
        if (speeds.Max() is { } best) Say($"fastest {best:0} MB/s", w - 196, Grid.Right_, 3);
    }
}
