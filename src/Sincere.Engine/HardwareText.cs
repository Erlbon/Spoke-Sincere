using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sincere.Engine;

/// <summary>One sensor with its lowest and highest since the window opened.</summary>
public sealed record SensorLine(string Name, string Type, double? Value, double? Min, double? Max);

/// <summary>One part's sensors. Kind: cpu, gpu, memory, storage, board, fan, battery or other.</summary>
public sealed record SensorGroup(string Name, string Kind, IReadOnlyList<SensorLine> Sensors);

/// <summary>One bar in the summary. Percent null: words only.</summary>
public sealed record SummaryBar(string Label, double? Percent, string Text, string Kind, string Part = "", bool Warn = false);

public sealed record CoreRow(string Name) { public double? Clock, Temp, Load; }

/// <summary>Ianitor's Hardware tool in words: one place, so that the window and the text report say the same.</summary>
public static class Hw
{
    private static readonly CultureInfo Ic = CultureInfo.InvariantCulture;

    public static string? Join(string separator, params string?[] parts) => string.Join(separator, parts.Where(p => p is { Length: > 0 })) is { Length: > 0 } s ? s : null;

    public static string Bytes(double v, bool binary = false)
    {
        if (v <= 0) return "-";
        var k = binary ? 1024.0 : 1000.0;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var i = 0;
        for (; v >= k && i < 4; i++) v /= k;
        return v.ToString(v >= 100 || i <= 1 || Math.Abs(v - Math.Round(v)) < 0.05 ? "0" : "0.#", Ic) + " " + units[i];
    }

    public static string Mhz(double v) => v <= 0 ? "-" : v >= 1000 ? (v / 1000).ToString("0.0# 'GHz'", Ic) : v.ToString("0 'MHz'", Ic);

    public static string Temp(double v) => v.ToString("0 'C'", Ic);

    public static string Rate(double bytesPerSecond) => (bytesPerSecond * 8) switch
    {
        >= 1e9 and var b => (b / 1e9).ToString("0.0 'Gbit/s'", Ic), >= 1e6 and var b => (b / 1e6).ToString(b >= 1e7 ? "0 'Mbit/s'" : "0.0 'Mbit/s'", Ic), var b => (b / 1e3).ToString("0 'kbit/s'", Ic),
    };

    public static string Health(string h) => h switch { "Healthy" => "Good", "Unhealthy" => "Bad", "" => "Not available", _ => h };

    public static string SensorValue(string type, double? value) => value is not { } v ? "-" : type switch
    {
        "Temperature" => v.ToString("0.0 'C'", Ic), "Fan" => v.ToString("0 'rpm'", Ic), "Voltage" => v.ToString("0.000 'V'", Ic), "Current" => v.ToString("0.00 'A'", Ic),
        "Power" => v.ToString("0.0 'W'", Ic), "Clock" => v >= 1000 ? (v / 1000).ToString("0.00 'GHz'", Ic) : v.ToString("0 'MHz'", Ic),
        "SmallData" => Bytes(v * (1 << 20), true),
        "Load" or "Control" or "Level" => v.ToString("0 '%'", Ic), _ => v.ToString("0.##", Ic),
    };

    // ---- sensors ----

    public static string KindOf(string hardwareKind) => hardwareKind switch
    {
        "Cpu" => "cpu", "Memory" => "memory", "Storage" => "storage", "Motherboard" or "SuperIO" or "EmbeddedController" => "board", "Cooler" => "fan", "Battery" => "battery",
        _ => hardwareKind.StartsWith("Gpu", StringComparison.Ordinal) ? "gpu" : "other",
    };

    /// <summary>The sensors, part by part. Two drives of the same model stay apart: the sensor's id says which.</summary>
    public static IReadOnlyList<SensorGroup> Groups(IEnumerable<SensorTrack> tracks) => tracks
        .GroupBy(t => (t.Latest.Hardware, Part: string.Join('/', t.Latest.Id.Split('/').SkipLast(2))))
        .Select(g => new SensorGroup(g.Key.Hardware, KindOf(g.First().Latest.HardwareKind), g.Select(t => new SensorLine(t.Latest.Name, t.Latest.Kind, t.Latest.Value, t.Min, t.Max)).ToList())).ToList();

    public static readonly string[] PackageNames = ["^CPU Package$", "^Package$", "^Core Max$", @"^Core \(Tctl", "^Tctl", "Core Average"];

    /// <summary>The first sensor of a type whose name fits the first pattern that fits any (or the highest that does).</summary>
    public static double? Pick(IEnumerable<SensorGroup> groups, string kind, string type, string[] patterns, bool highest = false)
    {
        var all = groups.Where(g => g.Kind == kind).SelectMany(g => g.Sensors).Where(s => s.Type == type && s.Value is not null).ToList();
        foreach (var p in patterns)
            if (all.Where(s => Regex.IsMatch(s.Name, p, RegexOptions.IgnoreCase)).Select(s => s.Value).ToList() is { Count: > 0 } hits) return highest ? hits.Max() : hits[0];
        return null;
    }

    private static readonly Regex Limits = new("Distance|Limit|Critical|Warning", RegexOptions.IgnoreCase);

    /// <summary>A disk's own temperature: its sensor's, or else the one Windows gave. Two disks of the same model cannot be told apart by their sensors.</summary>
    public static double? DiskTemp(DiskHealth disk, IEnumerable<SensorGroup> groups)
    {
        var mine = groups.Where(g => g.Kind == "storage" && g.Name.Length > 0 && disk.Model.Contains(g.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var now = mine.Count == 1 ? mine[0].Sensors.Where(s => s.Type == "Temperature" && s.Value is > 0 and < 150 && !Limits.IsMatch(s.Name)).Select(s => s.Value).Max() : null;
        return now ?? (disk.TemperatureC > 0 ? disk.TemperatureC : null);
    }

    /// <summary>The graphics card's memory, in bytes: of the card with the most, when there are two. What the library calls MB is 1024 x 1024 bytes.</summary>
    public static (double Used, double Total)? CardMemory(IEnumerable<SensorGroup> groups, IReadOnlyList<GraphicsCard> cards) => groups.Where(g => g.Kind == "gpu").Select(g =>
    {
        double? Of(string name) => g.Sensors.FirstOrDefault(s => s.Type == "SmallData" && s.Name == name)?.Value * (1 << 20);
        var card = cards.FirstOrDefault(c => c.Name == g.Name)?.VramBytes;
        return (Used: Of("GPU Memory Used") ?? Of("D3D Dedicated Memory Used"), Total: Of("GPU Memory Total") ?? Of("D3D Dedicated Memory Total") ?? (card > 0 ? card : null));
    }).Where(x => x is { Used: not null, Total: > 0 }).OrderByDescending(x => x.Total).Select(x => ((double, double)?)(x.Used!.Value, x.Total!.Value)).FirstOrDefault();

    public static double? Hottest(IEnumerable<SensorGroup> groups, string kind, IEnumerable<StorageDisk>? disks = null)
    {
        var t = groups.Where(g => g.Kind == kind).SelectMany(g => g.Sensors).Where(s => s.Type == "Temperature" && s.Value is > 0 and < 150 && !Limits.IsMatch(s.Name)).Select(s => s.Value);
        if (disks is not null) t = t.Concat(disks.Where(d => d.Disk.TemperatureC > 0).Select(d => (double?)d.Disk.TemperatureC));
        return t.Max();
    }

    public static IReadOnlyList<CoreRow> Cores(IEnumerable<SensorGroup> groups, CpuPerf? perf)
    {
        var rows = new SortedDictionary<int, CoreRow>();
        foreach (var s in groups.Where(g => g.Kind == "cpu").SelectMany(g => g.Sensors))
        {
            if (Regex.Match(s.Name, @"Core #(\d+)( Thread #\d+)?$") is not { Success: true } m || s.Value is null || s.Name.Contains("Distance")) continue;
            var n = int.Parse(m.Groups[1].Value, Ic);
            if (!rows.TryGetValue(n, out var row)) rows[n] = row = new($"Core {n}");
            if (s.Type == "Clock") row.Clock = s.Value;
            else if (s.Type == "Temperature") row.Temp = s.Value;
            else if (s.Type == "Load") row.Load = Math.Max(row.Load ?? 0, s.Value.Value); // a core's threads come one by one
        }
        if (rows.Count > 0) return [.. rows.Values];
        return perf?.PerCpu.Select(p => new CoreRow("CPU " + p.Name.Split(',')[^1]) { Load = p.Load }).ToList() ?? [];
    }

    // ---- the summary ----

    public static string Mode(Display d) => $"{d.W} x {d.H}" + (d.Hz > 0 ? $", {d.Hz} Hz" : "");

    /// <summary>One row for each part. Several disks are one line each.</summary>
    public static IReadOnlyList<(string Key, string Label, string Main, string Sub)> Summary(HardwareModel m)
    {
        var rows = new List<(string, string, string, string)>
        {
            ("windows", "Installed Windows", m.Windows.Count > 0 ? string.Join("; ", m.Windows.Select(w => $"{w.Name} on {w.Drive}")) : "No Windows found on the disks", "Started from: " + m.Running),
        };
        rows.Add(m.Cpu is { } c
            ? ("cpu", "Processor", c.Name + (c.Cores > 0 ? $", {c.Cores} cores / {c.Threads} threads" : ""), Join(", ", Clock(c), c.L3KB > 0 ? Bytes(c.L3KB * 1024.0, true) + " cache" : null) ?? "")
            : ("cpu", "Processor", "Not available", ""));

        var mem = m.Memory;
        rows.Add(mem.TotalBytes > 0
            ? ("memory", "Memory", Bytes(mem.TotalBytes, true) + (mem.Type.Length > 0 ? " " + mem.Type + (mem.Speed > 0 ? "-" + mem.Speed : "") : "")
                + (mem.Soldered ? ", soldered on the board" : mem.SlotsSure ? $", {mem.Sticks.Count} of {mem.Slots} slots used" : ""),
                string.Join(" + ", mem.Sticks.GroupBy(s => Bytes(s.Bytes, true)).Select(g => $"{g.Count()} x {g.Key}")))
            : ("memory", "Memory", "Not available", ""));

        var b = m.Board;
        var secure = m.SecureBoot.Short();
        rows.Add(("board", "Motherboard", b.Title ?? "Not available",
            Join(" - ", b.BiosVersion is null ? null : "BIOS " + b.BiosVersion + (b.BiosDate is not null && secure is null ? ", " + b.BiosDate : ""),
                Join(", ", b.Firmware, secure is not null ? "Secure Boot: " + secure : b.SecureBoot is { } on ? on ? "Secure Boot on" : "Secure Boot off" : null)) ?? ""));

        rows.Add(("gpu", "Graphics", Join(", ", [.. m.Cards.Select(g => g.Name)]) ?? "Not available",
            m.Displays.Count > 0 && m.Displays.All(d => d.Screen?.Name is not null)
                ? string.Join(", ", m.Displays.GroupBy(d => d.Screen!.Name).Select(g => (g.Count() > 1 ? $"{g.Count()} x " : "") + g.Key))
            : m.Displays.Count > 0 ? $"{m.Displays.Count} display{S(m.Displays.Count)}: {string.Join(", ", m.Displays.Select(d => $"{d.W} x {d.H}"))}" : ""));

        var inner = Inner(m).ToList();
        var outer = m.Storage.Where(d => !d.Disk.IsVirtual).Except(inner).ToList();
        rows.Add(("storage", "Storage", inner.Count > 0
                ? string.Join("\n", inner.Select(d => $"{(inner.Count > 1 && d.Letters.Count > 0 ? string.Join(" ", d.Letters) + " " : "")}{(d.Disk.Model.Length > 0 ? d.Disk.Model : d.Kind)} {Bytes(d.Disk.Size)}{(d.Disk.Health.Length > 0 ? (inner.Count > 1 ? " - " : " - health ") + Health(d.Disk.Health) : "")}"))
                : outer.Count > 0 ? "Only USB disks found" : "No disks found",
            string.Join(", ", outer.Select(d => $"{d.Kind} {Bytes(d.Disk.Size)}{(d.IsStick ? " (Ianitor)" : "")}"))));

        var connected = m.Network.Where(n => n.Connected).ToList();
        rows.Add(("network", "Network", m.Network.Count > 0 ? string.Join(", ", m.Network.Select(n => n.Name)) : "No network adapter found",
            connected.Count > 0 ? "Connected: " + string.Join(", ", connected.Select(n => Join(" ", n.Kind, n.Ip))) : "No connection yet"));
        return rows;
    }

    /// <summary>The disks inside the PC, in the order of their drive letters. A virtual disk is a file on one of them.</summary>
    private static IEnumerable<StorageDisk> Inner(HardwareModel m) => m.Storage.Where(d => !d.IsStick && d.Disk.Bus != "USB" && !d.Disk.IsVirtual).OrderBy(d => d.Letters.FirstOrDefault() ?? "~");

    public static string S(int n) => n == 1 ? "" : "s";

    private static string? Clock(Processor c) => Join(", ", c.BaseMhz > 0 ? Mhz(c.BaseMhz) + " base" : null, c.MaxMhz > 0 ? Mhz(c.MaxMhz) + " max" : null);

    private const double FullFan = 3000;

    /// <summary>The summary's bars, by row. Only what was read; nothing is made up.</summary>
    public static Dictionary<string, List<SummaryBar>> Bars(HardwareModel m, IReadOnlyList<SensorGroup> groups, CpuPerf? perf, (double Used, double Total)? memory,
        IReadOnlyList<DriveSpace> drives, int? battery, NetworkUse? net)
    {
        var o = new Dictionary<string, List<SummaryBar>>();
        void Add(string key, SummaryBar b) { if (!o.TryGetValue(key, out var l)) o[key] = l = []; l.Add(b); }
        static string Percent(double v) => v.ToString("0 '%'", Ic);

        if ((Pick(groups, "cpu", "Load", ["^CPU Total$", "^Total$"]) ?? perf?.LoadPercent) is { } load) Add("cpu", new("Load", load, Percent(load), "load"));
        var cpu = Pick(groups, "cpu", "Temperature", PackageNames) ?? Hottest(groups, "cpu");
        if (cpu is { } t) Add("cpu", new("Temp", t, Temp(t), "temp", "cpu"));
        if (memory is { Total: > 0 } mem) Add("memory", new("Used", 100 * mem.Used / mem.Total, $"{Bytes(mem.Used, true)} of {Bytes(mem.Total, true)}", "mem"));
        if (battery is { } charge) Add("board", new("Battery", charge, Percent(charge), "charge"));

        // Only fans seen turning. One that stands still while the processor is hot is flagged. A fan does not tell its top
        // speed, so a full bar is FullFan, or the fastest seen when that is more.
        var fans = groups.SelectMany(g => g.Sensors).Where(s => s.Type == "Fan" && s.Value is not null && s.Max > 0).ToList();
        foreach (var f in fans.Take(4))
            Add("board", new(f.Name == "GPU" ? "GPU fan" : f.Name, 100 * f.Value!.Value / Math.Max(FullFan, f.Max ?? 0), f.Value.Value.ToString("#,0", Ic) + " rpm", "fan", Warn: cpu >= 80 && f.Value <= 0));
        if (fans.Count > 4) Add("board", new("", null, $"and {fans.Count - 4} more on Sensors", "note"));

        if (Pick(groups, "gpu", "Load", ["^GPU Core$", "^D3D 3D$"]) is { } gl) Add("gpu", new("Load", gl, Percent(gl), "load"));
        if (Pick(groups, "gpu", "Temperature", ["^GPU Core$", "^GPU Hot Spot$", "GPU"]) is { } gt) Add("gpu", new("Temp", gt, Temp(gt), "temp", "gpu"));

        if (CardMemory(groups, m.Cards) is { } vram) Add("gpu", new("VRAM", 100 * vram.Used / vram.Total, $"{Bytes(vram.Used, true)} of {Bytes(vram.Total, true)}", "mem"));

        foreach (var d in drives.Take(4)) Add("storage", new(d.Letter + (d.IsStick ? " stick" : ""), 100 * (d.Total - d.Free) / d.Total, Bytes(d.Free) + " free", "space"));
        if (drives.Count > 4) Add("storage", new("", null, $"and {drives.Count - 4} more on Storage", "note"));
        var hot = Inner(m).Select(d => (Disk: d, Temp: DiskTemp(d.Disk, groups))).Where(x => x.Temp is not null).ToList();
        foreach (var x in hot) Add("storage", new(Inner(m).Count() == 1 ? "Temp" : "Temp " + (x.Disk.Letters.FirstOrDefault() ?? "disk " + x.Disk.Disk.Number), x.Temp, Temp(x.Temp!.Value), "temp", "storage"));
        // Sensors that belong to no disk for certain: better one number than none.
        if (hot.Count == 0 && Hottest(groups, "storage", m.Storage) is { } st) Add("storage", new("Hottest", st, Temp(st), "temp", "storage"));

        if (net is { } n)
        {
            // Against the fastest seen; under 1 Mbit/s, where everything is background noise, against that.
            SummaryBar Line(string label, double now, double max) => new(label, 100 * now / Math.Max(max, 125_000), $"{Rate(now)}, max {Rate(max)}", "rate");
            Add("network", Line("Down", n.Down, n.MaxDown));
            Add("network", Line("Up", n.Up, n.MaxUp));
        }
        return o;
    }

    // ---- facts for each part: a name and a value ----

    private static List<(string, string)> Facts(params (string Name, string? Value)[] all) => all.Where(f => f.Value is { Length: > 0 }).Select(f => (f.Name, f.Value!)).ToList();

    public static List<(string Name, string Value)> Cpu(Processor? c) => c is null ? [("Processor", "Not available")] : Facts(
        ("Name", c.Name), ("Maker", c.Maker), ("Cores / threads", $"{c.Cores} / {c.Threads}{(c.Sockets > 1 ? $" ({c.Sockets} sockets)" : "")}"), ("Clock", Clock(c)),
        ("Cache", Join(", ", c.L2KB > 0 ? "L2 " + Bytes(c.L2KB * 1024.0, true) : null, c.L3KB > 0 ? "L3 " + Bytes(c.L3KB * 1024.0, true) : null)), ("Socket", c.Socket),
        ("Virtualisation", c.Virtualisation switch { "on" => "On in the firmware", "off" => "Off in the firmware", "hypervisor" => "In use (Hyper-V on, or a virtual machine)", _ => null }));

    public static List<(string Name, string Value)> Memory(MemoryInfo m) => Facts(("Installed", Bytes(m.TotalBytes, true)),
        ("Type", m.Type.Length > 0 ? m.Type + (m.Speed > 0 ? $", {m.Speed} MT/s" : "") : null),
        ("Slots", m.Soldered ? "None: soldered on the board, cannot be upgraded" : m.SlotsSure ? $"{m.Sticks.Count} of {m.Slots} used"
            : m.Slots > 0 ? $"{m.Sticks.Count} in use. The firmware says {m.Slots} slots but lists {m.Listed}, so the total is not certain." : null),
        ("Board maximum", m.MaxBytes > 0 ? Bytes(m.MaxBytes, true) : null));

    public static List<(string Name, string Value)> Board(Board b)
    {
        var facts = Facts(("System", Join(" ", b.Maker, b.Model)), ("Model name", b.Friendly != b.Model ? b.Friendly : null),
            ("Board", Join(" ", b.BoardMaker, b.BoardProduct, b.BoardVersion is null ? null : $"({b.BoardVersion})")), ("Serial number", b.Serial),
            ("BIOS", Join(", ", Join(" ", b.BiosMaker, b.BiosVersion), b.BiosDate)), ("Firmware", b.Firmware),
            ("Secure Boot", b.SecureBoot is { } on ? on ? "On" : "Off" : null), ("Security chip", b.Tpm));
        return facts.Count > 0 ? facts : [("Board", "Not available")];
    }

    public static List<(string Name, string Value)> Card(GraphicsCard g) => Facts(("Adapter", g.Name ?? "Not available"), ("Maker", g.Maker),
        ("Video memory", g.VramBytes > 0 ? Bytes(g.VramBytes, true) + (g.VramBytes is >= 4294967296.0 - 1048576 and <= 4294967296.0 ? " or more" : "") : null),
        ("Connection", g.Link?.Card), ("Screen mode", g.Mode is null ? null : g.Mode + (g.Hz > 1 ? $", {g.Hz} Hz" : "")), ("Driver", Join(", ", g.Driver, g.DriverDate)));

    public static List<(string Name, string Value)> Disk(StorageDisk s)
    {
        var d = s.Disk;
        return Facts(($"Disk {d.Number}", d.Model.Length > 0 ? d.Model : s.Kind), ("Type", $"{s.Kind}, {Bytes(d.Size)}{(d.Bus.Length > 0 ? $", {d.Bus} bus" : "")}"), ("Connection", d.Link?.Disk), ("Health", Health(d.Health)),
            ("Temperature", d.TemperatureC is > 0 and var t ? Temp((double)t) + (d.TemperatureMaxC > 0 ? $" (rated max {d.TemperatureMaxC} C)" : "") : null),
            ("Power-on time", d.PowerOnHours is > 0 and var h ? string.Create(Ic, $"{h} h ({h / 8760.0:0.0} years)") : null),
            ("Life used", d.WearPercent is { } w ? $"{w} %" : null), ("Drive letters", string.Join(" ", s.Letters)), ("Last test", d.Test?.Words.Replace("Disk test: ", "")), ("This disk", s.IsStick ? "Your IanitorPE stick" : null));
    }

    public static List<(string Name, string Value)> Card(NetworkCard n) => Facts((n.Kind, n.Name), ("MAC address", n.Mac),
        ("State", !n.Connected ? "Not connected" : "Connected" + (n.Speed > 0 ? ", " + (n.Speed >= 1e9 ? (n.Speed / 1e9).ToString("0.# 'Gbit/s'", Ic) : (n.Speed / 1e6).ToString("0 'Mbit/s'", Ic)) : "")),
        ("IPv4 address", n.Ip), ("IPv6 address", n.Ip6), ("Gateway", n.Gateway), ("DNS servers", n.Dns),
        ("DHCP", !n.Connected || n.Dhcp is not { } on ? null : !on ? "Off (fixed address)"
            : "On" + (n.DhcpServer is null ? ", no server answered yet" : ", server " + n.DhcpServer) + (n.LeaseEnds is { } e ? ", lease until " + e.ToString("d MMM HH:mm", Ic) : "")));

    // ---- the whole tool as text ----

    public static string Report(HardwareModel m, IReadOnlyList<SensorGroup> groups, IReadOnlyDictionary<string, List<SummaryBar>> bars, string driver)
    {
        var b = new StringBuilder();
        void Head(string title) => b.AppendLine().AppendLine(title);
        void Rows(IEnumerable<(string Name, string Value)> facts) { foreach (var f in facts) b.AppendLine(Ic, $"  {f.Name,-18} {f.Value}"); }

        b.AppendLine("Sincere - Hardware report").AppendLine("Computer: " + m.Title).AppendLine(Ic, $"Saved: {DateTime.Now:yyyy-MM-dd HH:mm}   (data read {m.ReadAt:HH:mm})").AppendLine("Sensors: " + driver);
        Head("SUMMARY");
        foreach (var r in Summary(m))
        {
            Rows([(r.Label, r.Main.Replace("\n", "; "))]);
            if (r.Sub.Length > 0) Rows([("", r.Sub)]);
            if (bars.TryGetValue(r.Key, out var l)) Rows([("", string.Join(", ", l.Select(x => Join(" ", x.Label, x.Text))))]);
        }
        Head("PROCESSOR"); Rows(Cpu(m.Cpu));
        Head("MEMORY"); Rows(Memory(m.Memory));
        foreach (var s in m.Memory.Sticks)
            b.AppendLine("  - " + Join(", ", s.Slot, Bytes(s.Bytes, true), s.Type + (s.Speed > 0 ? "-" + s.Speed : ""), s.Form, Join(" ", s.Maker, s.Part)));
        Head("MOTHERBOARD"); Rows(Board(m.Board));
        Head("SECURE BOOT (firmware lists, read only)");
        var sb = m.SecureBoot;
        Rows(sb.Verdict().Select(v => (v.Label, v.Text)).Append(("Secure Boot", sb.Mode().Text)));
        if (!sb.Read) b.AppendLine("  " + sb.Why);
        else
        {
            foreach (var (title, list) in new[] { ("Platform key (PK)", sb.Pk), ("Key exchange keys (KEK)", sb.Kek), ("Allowed (db)", sb.Db), ("Revoked certificates (dbx)", sb.Dbx) })
            {
                b.AppendLine($"  {title}:{(list.Count == 0 ? " none" : "")}");
                foreach (var c in list) b.AppendLine($"     {c.Name}{(c.ByName ? " (by name)" : "")}   SHA-1 {c.Thumb}   valid until {c.Until}");
            }
            b.AppendLine("  Revoked file hashes (dbx): " + sb.BlockedFiles);
        }
        Head("GRAPHICS");
        foreach (var g in m.Cards) Rows(Card(g));
        foreach (var d in m.Displays) b.AppendLine($"  {d.Name}: {Join(", ", d.Screen?.Name, d.Screen?.Connection, Mode(d), d.Screen?.Picture(d.W, d.H), d.Screen?.About)}{(d.Primary ? " (main)" : "")}");
        Head("STORAGE");
        foreach (var d in m.Storage) { Rows(Disk(d)); b.AppendLine(); }
        b.AppendLine("NETWORK");
        foreach (var n in m.Network) { Rows(Card(n)); b.AppendLine(); }
        b.AppendLine("SENSORS (now / min / max)");
        foreach (var g in groups)
        {
            b.AppendLine("  " + g.Name);
            foreach (var s in g.Sensors) b.AppendLine(Ic, $"     {s.Name,-30} {SensorValue(s.Type, s.Value),12} {SensorValue(s.Type, s.Min),12} {SensorValue(s.Type, s.Max),12}");
        }
        return b.AppendLine().AppendLine("Sources: WMI, SMBIOS and the Windows Storage API (no driver). Sensors: LibreHardwareMonitorLib 0.9.6 (MPL-2.0)")
            .AppendLine("with the PawnIO driver (GPL-2.0), and the ACPI thermal zones.").ToString();
    }
}
