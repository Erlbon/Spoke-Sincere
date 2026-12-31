using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Roda.Common;
using Sincere.Engine;

namespace Sincere.App;

// The disk test, on the Storage page: a card like the stress test's.
internal sealed partial class MainWindow
{
    private DiskTest? test;
    private bool testRunning, testRepeat;
    private readonly Dictionary<string, DiskTestResult> tested = [];
    private double? testPeak;
    private int? testEvents;
    private string testWords = "";
    private Func<Brush> testColour = () => Theme.TextDim;
    private TestCard testCard = null!;

    private static string TestKey(DiskHealth d) => $"{d.Number}|{d.Serial}|{d.Model}";

    /// <summary>The disk with its latest test.</summary>
    private DiskHealth WithTest(DiskHealth d) => tested.TryGetValue(TestKey(d), out var r) ? d with { Test = r } : d;

    private CheckReport WithTests(CheckReport r) => tested.Count == 0 ? r : r with { Disks = r.Disks.Select(WithTest).ToList() };

    private sealed class TestCard
    {
        public readonly TextBlock State = Make.Label("", dim: true);
        public readonly Drawn Graph;
        public readonly Table Facts = new(28, Theme.Slate, new Col(W: 170, Key: true), new Col());
        public readonly List<(StorageDisk Disk, LookButton Button)> Starts;
        public readonly LookButton Stop = new("Stop", width: 80), Repeat = new("Repeat: off", "refresh", width: 130), Admin = new("Restart as administrator", "refresh", amber: true);
        public readonly DecoBorder Box;

        public TestCard(IReadOnlyList<StorageDisk> disks, Action<DrawingContext, Drawn> paint)
        {
            Graph = new(130, paint) { Margin = new(0, 8, 0, 0) };
            Facts.Margin = new(0, 8, 0, 0);
            State.Margin = new(0, 8, 0, 0);
            Starts = [.. disks.Select(d => (d, new LookButton("Test disk " + d.Disk.Number, "badge:" + d.Disk.Badge, amber: true)))];
            var info = Make.Label("Reads every byte of a disk and changes nothing. A failing disk or slot shows up as read errors, slow answers, or a disk that disappears. "
                + "To find a bad slot, test the same disk in each slot and save a check after each. An SSD answers for its empty parts without reading them, so test one that has files on it.", dim: true, Theme.Small);
            var buttons = Make.Flow([Admin, .. Starts.Select(s => s.Button), Stop, Repeat]);
            buttons.Margin = new(0, 12, 0, 4);
            Box = Make.Box(new StackPanel { Children = { Make.Heading("storage", "Disk test", Theme.Amber), State, Graph, Facts, buttons, info } }, new(14, 12, 14, 12));
        }
    }

    private DecoBorder BuildDiskTest(IReadOnlyList<StorageDisk> disks)
    {
        testCard = new(disks, PaintTest);
        foreach (var (d, b) in testCard.Starts) b.Click += (_, _) => StartTest(d.Disk);
        testCard.Stop.Click += (_, _) => test?.Stop("Stopped by you.");
        testCard.Repeat.Click += (_, _) => { testRepeat = !testRepeat; ShowTest(); };
        testCard.Admin.Click += (_, _) => DriverAction();
        return testCard.Box;
    }

    private async void StartTest(DiskHealth disk)
    {
        if (sample || testRunning) return;
        if (MessageBox.Show(this, $"Read all of disk {disk.Number} ({disk.Model}, {ReportText.Size(disk.Size)})?\n\nNothing on it is changed. But if the disk or its slot is faulty, Windows may freeze or crash. Save your work in other programs first.",
            "Disk test", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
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
        if (closed) return;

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
    private double? TestCelsius() => test is null ? null : Hw.DiskTemp(test.Disk with { TemperatureC = null }, groups); // a reading from before the test says nothing

    private void TestTick()
    {
        if (test is not { } t || !testRunning) return;
        if (TestCelsius() is { } c)
        {
            testPeak = Math.Max(testPeak ?? c, c);
            var limit = t.Disk.Badge == "HDD" ? 65 : 85;
            if (c >= limit) t.Stop($"Stopped by itself: the disk reached {c:0} C.");
        }
        (testColour, testWords) = t.Finished.IsCompleted ? ((Func<Brush>)(() => Theme.TextDim), "Looking for errors in Windows ...")
            : t.Waiting.TotalSeconds >= 3 ? ((Func<Brush>)(() => Theme.Bad), $"The disk has not answered for {Span(t.Waiting)}.")
            : ((Func<Brush>)(() => Theme.Warn), $"Reading disk {t.Disk.Number} ({t.Disk.Model}) ... {Span(t.Elapsed)}");
    }

    /// <summary>The card's words and numbers.</summary>
    private void ShowTest()
    {
        var may = elevated || sample;
        var idle = may ? "Idle. It takes a few minutes for an SSD, and hours for a big hard disk." : "Reading a whole disk needs administrator.";
        (testCard.State.Text, testCard.State.Foreground) = test is null ? (idle, Theme.TextDim) : (testWords, testColour());
        foreach (var (_, b) in testCard.Starts) { (b.IsEnabled, b.Amber) = (!testRunning, !testRunning); b.Show(may); }
        (testCard.Stop.IsEnabled, testCard.Stop.Loud) = (testRunning, testRunning);
        testCard.Stop.Show(may);
        (testCard.Repeat.Words, testCard.Repeat.IsEnabled) = (testRepeat ? "Repeat: on" : "Repeat: off", !testRunning);
        testCard.Repeat.Show(may);
        testCard.Admin.Show(!may);
        testCard.Graph.Show(test is not null);
        testCard.Facts.Show(test is not null);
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
                new("Hottest", testPeak is { } c ? new Cell(Hw.Temp(c), Theme.Temp("storage", c)) : testRunning ? new Cell("No temperature sensor for this disk: the heat limit is off", Theme.Warn) : new Cell("Not available", Theme.TextDim)),
            ]);
            testCard.Graph.InvalidateVisual();
        }
    }

    private void PaintTest(DrawingContext g, Drawn on)
    {
        if (test is not { } t) return;
        var (w, h) = (on.ActualWidth, on.ActualHeight);
        var (speeds, bad, slow) = t.Map();
        var top = speeds.Max() is > 0 and var m ? m * 1.15 : 1;
        double X(double i) => 2 + i / DiskTest.Pieces * (w - 4);
        for (var i = 0; i < DiskTest.Pieces; i++)
            if (bad[i] || slow[i]) g.DrawRectangle(bad[i] ? Theme.Bad : Theme.Warn, null, new(X(i), 2, Math.Max(2, X(i + 1) - X(i)), h - 22));
        g.Curve(new(Theme.Amber, 2) { LineJoin = PenLineJoin.Round }, [.. speeds.Select((v, i) => (v, i)).Where(p => p.v is not null).Select(p => new Point(X(p.i + 0.5), h - 20 - p.v!.Value / top * (h - 28)))]);
        void Say(string text, double x, TextAlignment align, double y) => g.Write(text, Theme.Small, new(x, y, 190, 16), Theme.TextDim, on, align);
        Say("start of the disk", 6, TextAlignment.Left, h - 18);
        Say("end", w - 196, TextAlignment.Right, h - 18);
        if (speeds.Max() is { } best) Say($"fastest {best:0} MB/s", w - 196, TextAlignment.Right, 3);
    }
}
