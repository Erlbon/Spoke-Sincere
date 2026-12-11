using System.ComponentModel;
using System.Diagnostics;
using Sincere.Engine;

namespace Sincere.App;

// Ianitor's own pages.
internal sealed partial class MainForm
{
    private void BuildPages()
    {
        content.SuspendLayout();
        foreach (var c in content.Controls.Cast<Control>().ToList()) c.Dispose();
        pages.Clear();
        strips.Clear();
        BuildSummary();
        BuildProcessor();
        BuildMemory();
        BuildBoard();
        BuildSecureBoot();
        BuildGraphics();
        BuildStorage();
        BuildNetwork();
        BuildSensors();
        BuildGraph();
        BuildCheck();
        BuildCompare();
        BuildAbout();
        content.ResumeLayout();
    }

    private Page NewPage(string name)
    {
        var p = new Page(name);
        content.Controls.Add(p);
        pages[name] = p;
        if (sample)
        {
            var l = Make.Label("SAMPLE VALUES for the layout only (render with --sample). These are not readings from any machine.");
            (l.ForeColor, l.BorderStyle, l.Padding) = (Theme.Amber, BorderStyle.FixedSingle, new(8, 4, 8, 4));
            p.Add(l, 10);
        }
        return p;
    }

    private RoundButton Button(string text, string icon, Action click, bool amber = false, int width = 0)
    {
        var b = new RoundButton(text, icon, amber, width);
        b.Click += (_, _) => click();
        b.MouseWheel += (_, e) => Wheel(e.Delta);
        return b;
    }

    private RoundButton Refresh_() => Button("Refresh", "refresh", async () => { if (!sample) await Again(); });

    /// <summary>Sincere changes nothing itself: this opens the part of Windows that does.</summary>
    private RoundButton Opens(string text, string target, string arguments = "", string icon = "gear") => Button(text, icon, () => Open(text, target, arguments));

    private void Open(string text, string target, string arguments = "")
    {
        try { Process.Start(new ProcessStartInfo(target, arguments) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { } // the user said no to Windows' question
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException) { pages[current].Say($"{text} could not be opened on this Windows.", Theme.Warn); }
    }

    private RoundButton CopyText() => Button("Copy as text", "copy", () => Copy(ReportWords));

    private void BuildSummary()
    {
        var m = model!;
        var p = NewPage("Summary");
        p.Header("This computer", $"{m.Title} - read {m.ReadAt:HH:mm}");
        p.Add(NewStrip(), 14);
        var g = p.Add(new Grid(new Col(W: 172, Key: true), new Col(), new Col(W: 330)), 14);
        p.Buttons(Refresh_(), Opens("Windows settings", "ms-settings:about"), Button("Save report...", "save", SaveReport), CopyText());
        p.Add(Make.Credit("Sensors: LibreHardwareMonitorLib 0.9.6 (MPL-2.0) and PawnIO (GPL-2.0). Summary: WMI, SMBIOS, Storage API."), 16);
        p.Update_ = () =>
        {
            if (g.Set(Hw.Summary(m).Select(r =>
            {
                var lines = bars.GetValueOrDefault(r.Key)?.Select(b => new BarLine(b.Label, b.Percent, b.Text, BarColour(b))).ToList();
                return new Row(r.Label, new Cell(r.Main, Sub: r.Sub.Length > 0 ? r.Sub : null, Wrap: r.Main.Contains('\n')), lines is null ? null : new Cell(null, Bars: lines))
                {
                    Icon = r.Key, H = Math.Max(r.Sub.Length > 0 ? 48 : 32, 10 + 18 * (lines?.Count ?? 0)), Base = Math.Max(r.Sub.Length > 0 ? 48 : 32, 10 + 18 * (lines?.Count ?? 0)),
                    Nav = r.Key switch { "cpu" => "Processor", "memory" => "Memory", "board" => "Motherboard", "gpu" => "Graphics", "network" => "Network", _ => "Storage" },
                };
            }).ToList())) p.Arrange();
        };
    }

    /// <summary>Bars that can warn are green while all is well; loads and the battery are amber.</summary>
    private static Color BarColour(SummaryBar b) => b.Kind switch
    {
        "temp" => Theme.Temp(b.Part, b.Percent),
        "space" => b.Percent >= 95 ? Theme.Bad : b.Percent >= 85 ? Theme.Warn : Theme.Good,
        "mem" => b.Percent >= 85 ? Theme.Warn : Theme.Good,
        "fan" => b.Warn ? Theme.Warn : Theme.Text,
        "rate" => Theme.Text,
        "note" => Theme.TextDim,
        _ => Theme.Amber,
    };

    private void BuildProcessor()
    {
        var c = model!.Cpu;
        var p = NewPage("Processor");
        p.Header(c?.Name ?? "Processor", c is null ? "" : $"{c.Cores} cores, {c.Threads} threads");
        var left = new Grid(new Col(W: 150, Key: true), new Col());
        left.Set(Hw.Cpu(c).Select((f, i) => new Row(f.Name, f.Value) { Icon = i == 0 ? "cpu" : null }).ToList());
        var live = new Grid(new Col(W: 150, Key: true), new Col(Right: true, Mono: true));
        p.Add(left, 18, right: live);
        p.Section("cpu", "Per core");
        var cores = p.Add(new Grid(new Col("Core", 130), new Col("Clock", 110, Mono: true), new Col("Temp", 80, Right: true, Mono: true), new Col("", 24), new Col("Load")), 14);
        p.Buttons(Refresh_(), Opens("Power settings", "ms-settings:powersleep"), Button("Start CPU stress test", "flame", () => { ShowPage("Sensors"); StartStress(); }, amber: true), CopyText());
        p.Update_ = () =>
        {
            var none = new Cell(Driver().Ready ? "-" : "Needs the sensor driver", Theme.TextDim);
            Cell Of(double? v, string format) => v is > 0 ? new Cell(v.Value.ToString(format, Ic)) : none;
            var package = Hw.Pick(groups, "cpu", "Temperature", Hw.PackageNames);
            var clock = Hw.Pick(groups, "cpu", "Clock", ["Core #"], highest: true) ?? perf?.ClockMhz;
            var a = live.Set(
            [
                new("Package", package is { } t ? new Cell(Hw.Temp(t), Theme.Temp("cpu", t)) : none) { Icon = "temp" },
                new("Package power", Of(Hw.Pick(groups, "cpu", "Power", ["^CPU Package$", "^Package$", "Package"]), "0.0 'W'")),
                new("Core voltage", Of(Hw.Pick(groups, "cpu", "Voltage", ["^CPU Core$", @"^Core \(SVI", "^Core$", "Vcore"]), "0.00 'V'")),
                new("Clock now", clock is { } k ? Hw.Mhz(k) : new Cell("-", Theme.TextDim)),
                new("Throttling", sample || perf?.LimitPercent >= 100 ? new Cell("None", Theme.Good) : perf?.LimitPercent is { } held ? new Cell($"Yes, held to {held} %", Theme.Warn) : new Cell("Not available", Theme.TextDim)),
            ]);
            var rows = Hw.Cores(groups, perf).Select(r => new Row(r.Name, r.Clock is { } mhz ? Hw.Mhz(mhz) : new Cell("-", Theme.TextDim),
                r.Temp is { } rt ? new Cell(Hw.Temp(rt), Theme.Temp("cpu", rt)) : new Cell("-", Theme.TextDim), null, new Cell(null, Bar: r.Load ?? 0))).ToList();
            if (rows.Count == 0) rows.Add(new("No per-core values here: they need the sensor library or the Windows performance counters.") { Note = true });
            if (cores.Set(rows) | a) p.Arrange();
        };
    }

    /// <summary>A part's own sensors, under its facts.</summary>
    private void LiveSensors(Page p, string kind)
    {
        p.Section("temp", "Live sensors");
        var g = p.Add(new Grid(new Col("Sensor"), new Col("Now", 100, Right: true, Mono: true), new Col("Min", 100, Right: true, Mono: true), new Col("Max", 100, Right: true, Mono: true)), 14);
        p.Update_ = () =>
        {
            var rows = new List<Row>();
            foreach (var part in groups.Where(x => x.Kind == kind))
            {
                rows.Add(new(part.Name) { Group = true, Icon = kind, H = 28 });
                rows.AddRange(part.Sensors.Select(s => SensorRow(s, kind)));
            }
            if (kind == "storage" && groups.All(x => x.Kind != "storage")) rows.AddRange(SmartRows(" (SMART)", "rated "));
            if (rows.Count == 0)
                rows.Add(new("No live sensor for this part." + (Driver().Ready ? " This machine does not report one." : " Most need the sensor driver (see Sensors and stress).")) { Note = true });
            if (g.Set(rows)) p.Arrange();
        };
    }

    private IEnumerable<Row> SmartRows(string after, string before) => model!.Storage.Where(d => d.Disk.TemperatureC > 0).Select(d => new Row(d.Disk.Model + after,
        new Cell(Hw.Temp(d.Disk.TemperatureC!.Value), Theme.Temp("storage", d.Disk.TemperatureC)), new Cell("-", Theme.TextDim),
        new Cell(d.Disk.TemperatureMaxC > 0 ? before + Hw.Temp(d.Disk.TemperatureMaxC.Value) : "-", Theme.TextDim)));

    private static Row SensorRow(SensorLine s, string kind)
    {
        var heat = s.Type == "Temperature";
        return new(s.Name, new Cell(Hw.SensorValue(s.Type, s.Value), heat && s.Value is not null ? Theme.Temp(kind, s.Value) : Theme.Text), new Cell(Hw.SensorValue(s.Type, s.Min), Theme.TextDim),
            new Cell(Hw.SensorValue(s.Type, s.Max), heat && s.Max is not null && Theme.Temp(kind, s.Max) == Theme.Bad ? Theme.Bad : Theme.TextDim));
    }

    private void BuildMemory()
    {
        var m = model!.Memory;
        var p = NewPage("Memory");
        p.Header(Hw.Bytes(m.TotalBytes, true) + " memory", m.Type.Length > 0 ? m.Type + (m.Speed > 0 ? $", {m.Speed} MT/s" : "") : "");
        p.Facts(Hw.Memory(m), "memory", 18);
        p.Section("memory", m.Soldered ? "Memory chips" : "Memory modules");
        var g = p.Add(new Grid(new Col("Slot", 190), new Col("Size", 80), new Col("Type", 120), new Col("Maker and part")), 18);
        g.Set(m.Sticks.Count == 0 ? [new("The memory sticks are not listed by this machine (SMBIOS gives no memory devices).") { Note = true }]
            : m.Sticks.Select(s => new Row(s.Slot ?? "-", Hw.Bytes(s.Bytes, true), (s.Type ?? "-") + (s.Speed > 0 ? "-" + s.Speed : ""), Hw.Join(", ", s.Maker, s.Part, s.Form))).ToList());
        LiveSensors(p, "memory");
        p.Buttons(Refresh_(), Opens("Windows memory test", "mdsched.exe"), CopyText());
    }

    private void BuildBoard()
    {
        var b = model!.Board;
        var p = NewPage("Motherboard");
        p.Header(b.Title ?? "Motherboard", Hw.Join(", ", b.Firmware, b.SecureBoot is { } on ? on ? "Secure Boot on" : "Secure Boot off" : null) ?? "");
        p.Facts(Hw.Board(b), "board", 18);
        LiveSensors(p, "board");
        p.Buttons(Refresh_(), Opens("Device Manager", "devmgmt.msc"), CopyText());
    }

    private void BuildSecureBoot()
    {
        var s = model!.SecureBoot;
        var p = NewPage("SecureBoot");
        p.Header("Secure Boot", "For experts. These are the firmware's own lists.\r\nWhich boot USB sticks this PC will start, read from the firmware's own lists (read only, nothing is changed).");

        void Table(string icon, string title, int gap, params (string Name, string Text, Color? Colour, string? Sub)[] rows)
        {
            p.Section(icon, title);
            p.Add(new Grid(new Col(W: 270, Key: true), new Col()), gap).Set(rows.Select((r, i) =>
                new Row(r.Name, new Cell(r.Text, r.Colour, r.Sub, Wrap: true)) { Icon = i == 0 ? icon : null, Base = r.Sub is null ? 30 : 44, H = r.Sub is null ? 30 : 44 }).ToList());
        }
        (string, string, Color?, string?)[] Certificates(IReadOnlyList<FirmwareCertificate> list, bool keys) =>
        [
            .. SecureBootReader.Known.Where(k => k.Key.StartsWith("kek") == keys).Select(k => list.FirstOrDefault(c => c.Key == k.Key) is { } hit
                ? (k.Name, "Present" + (hit.ByName ? " (by name)" : ""), (Color?)Theme.Good, (string?)k.Use) : (k.Name, "Not present", Theme.Bad, k.Use)),
            .. Others(list),
        ];
        IEnumerable<(string, string, Color?, string?)> Others(IReadOnlyList<FirmwareCertificate> list) =>
            list.Any(c => c.Key is null) ? [("Other", string.Join(", ", list.Where(c => c.Key is null).Select(c => c.Name)), null, null)] : [];

        Table("shield", "Sticks this PC starts", 16, [.. s.Verdict().Select(v => (v.Label, v.Text,
            (Color?)(v.Label.EndsWith("Ianitor") ? null : v.Starts is not { } yes ? Theme.TextDim : yes ? Theme.Good : Theme.Bad), (string?)null))]);
        var mode = s.Mode();
        Table("board", "State", 16, ("Secure Boot", mode.Text, mode.Warn ? Theme.Warn : null, null),
            s.Read ? ("Platform key (PK)", s.Pk.Count > 0 ? string.Join(", ", s.Pk.Select(c => c.Name)) : "none (Setup Mode)", null, "the PC maker's master key") : ("Firmware lists", s.Why, Theme.TextDim, null));
        if (s.Read)
        {
            Table("key", "Allowed (db)", 16, Certificates(s.Db, false));
            Table("key", "Key exchange (KEK)", 16, Certificates(s.Kek, true));
            Table("ban", "Revoked (dbx)", 18,
            [
                ("Windows Production PCA 2011", s.Revoked2011 ? "Revoked: 2011-signed Windows sticks are refused" : "Not revoked", s.Revoked2011 ? Theme.Bad : Theme.Good, null),
                .. Others(s.Dbx),
                ("Blocked files", s.BlockedFiles + " hashes", null, "single boot programs Microsoft has blocked"),
                .. s.MinimumVersions > 0 ? new (string, string, Color?, string?)[] { ("Minimum boot manager versions (SVN)", $"{s.MinimumVersions} entr{(s.MinimumVersions == 1 ? "y" : "ies")}", null, "older Windows boot managers below these are refused") } : [],
            ]);
        }
        p.Buttons(Refresh_(), Opens("Device security", "windowsdefender://devicesecurity"), CopyText());
    }

    private void BuildGraphics()
    {
        var (cards, displays) = (model!.Cards, model.Displays);
        var p = NewPage("Graphics");
        p.Header("Graphics", $"{cards.Count} adapter{Hw.S(cards.Count)}, {displays.Count} display{Hw.S(displays.Count)}");
        foreach (var c in cards) p.Facts(Hw.Card(c), "gpu", 16);
        if (displays.Count > 0)
        {
            p.Section("windows", "Displays");
            var named = displays.Any(d => d.Screen is not null);
            p.Add(named ? new Grid(new Col("Display", 130), new Col("Maker and model"), new Col("Connection", 120), new Col("Picture", 230)) : new Grid(new Col("Display", 190), new Col("Resolution")), 18)
                .Set(displays.Select(d =>
                {
                    Cell name = d.Name + (d.Primary ? " (main)" : "");
                    return named ? new Row(name, new Cell(d.Screen?.Name ?? "-", Sub: d.Screen?.About), d.Screen?.Connection ?? "-", new Cell(Hw.Mode(d), Sub: d.Screen?.Picture(d.W, d.H))) { H = 48 }
                        : new Row(name, Hw.Mode(d));
                }).ToList());
        }
        LiveSensors(p, "gpu");
        p.Buttons(Refresh_(), Opens("Display settings", "ms-settings:display"), CopyText());
    }

    private static Color HealthColour(string health) => health switch { "Healthy" or "" => Theme.Good, "Warning" => Theme.Warn, _ => Theme.Bad };

    private void BuildStorage()
    {
        var m = model!;
        var p = NewPage("Storage");
        p.Header("Storage", $"{m.Storage.Count} disk{Hw.S(m.Storage.Count)}. Health is read from Windows (SMART). Errors are in Health check.");
        if (m.Windows.Count > 0) p.Facts(m.Windows.Select(w => ("Windows on " + w.Drive, w.Name)), "windows", 16, keyW: 170);
        foreach (var d in m.Storage)
            p.Facts(Hw.Disk(d), "badge:" + d.Disk.Badge, 16, f => f.Name switch { "Health" => HealthColour(d.Disk.Health), "Connection" when d.Disk.Link is { IsFull: false } => Theme.Warn, "Last test" when d.Disk.Test is { Failed: true } => Theme.Bad, "Temperature" => Theme.Temp("storage", d.Disk.TemperatureC), _ => null });
        if (m.Storage.Count == 0) p.Add(Make.Label("No disks found.", dim: true), 16);
        if (m.Storage.Count > 0) p.Add(BuildDiskTest(m.Storage), 16);
        LiveSensors(p, "storage");
        if (m.Storage.Count > 0)
        {
            var sensors = p.Update_!;
            p.Update_ = () => { sensors(); if (ShowTest()) p.Arrange(); };
        }
        p.Buttons(Refresh_(), Opens("Disk settings", "ms-settings:disksandvolumes"), CopyText());
    }

    private Outside? outside;
    private bool outsideAsked;
    private string outsideProblem = "";

    /// <summary>Asked the first time the Network page is opened, and again after Refresh: never behind the user's back.</summary>
    private async Task AskOutside()
    {
        (outsideAsked, outside, outsideProblem) = (true, null, "");
        try { outside = await Outside.Ask(stop.Token); }
        catch (HttpRequestException e) { outsideProblem = e.Message; }
        catch (OperationCanceledException) { return; }
        if (!IsDisposed) pages["Network"].Update_!();
    }

    private void BuildNetwork()
    {
        var n = model!.Network;
        var p = NewPage("Network");
        var on = n.Count(c => c.Connected);
        p.Header("Network", $"{n.Count} adapter{Hw.S(n.Count)}, {(on > 0 ? $"{on} connected" : "none connected")}.");
        p.Section("network", "Seen from the internet");
        var g = p.Add(new Grid(new Col(W: 150, Key: true), new Col()), 18);
        p.Section("network", "Adapters");
        p.Update_ = () =>
        {
            if (!outsideAsked && !sample) _ = AskOutside();
            List<Row> rows = sample ? [new("Outside IP", "203.0.113.7 (sample)"), new("Place (GeoIP)", "Oslo, Norway (sample)")]
                : outside is { } o ? [new("Outside IP", o.Ip), new("Place (GeoIP)", new Cell(o.Place ?? "Not known", Sub: "A guess from the address: often the provider's town. With a VPN on, the VPN's.")) { H = 48 }, .. o.Provider is { } by ? new Row[] { new("Provider", by) } : []]
                : [new("Outside IP", new Cell(outsideProblem.Length > 0 ? "Not available: " + outsideProblem : $"Asking {Outside.Service} ...", Theme.TextDim))];
            rows[0].Icon = "network";
            if (g.Set(rows)) p.Arrange();
        };
        foreach (var c in n) p.Facts(Hw.Card(c), "network", 16);
        if (n.Count == 0) p.Add(Make.Label("No network adapter found.", dim: true), 16);
        p.Buttons(Refresh_(), Opens("Network settings", "ms-settings:network-status"), CopyText());
    }
}
