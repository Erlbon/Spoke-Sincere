using System.Globalization;
using System.Text;
using Sincere.Engine;

namespace Sincere.Cli;

/// <summary>Reports as text.</summary>
public static class Output
{
    private static readonly CultureInfo Ic = CultureInfo.InvariantCulture;

    public static string Title(EventCategory c) => c switch
    {
        EventCategory.Shutdown => "Unexpected shutdowns",
        EventCategory.Bugcheck => "Blue screens",
        EventCategory.Whea => "Hardware errors (WHEA)",
        EventCategory.Storage => "Disk errors",
        _ => "File system errors",
    };

    public static string Report(CheckReport r)
    {
        var b = new StringBuilder();
        b.AppendLine(Ic, $"{r.Machine}   {When(r.Window.From)} to {When(r.Window.To)}   {(r.Elevated ? "administrator" : "not administrator")}");
        b.AppendLine(Ic, $"Running since {When(r.LastBoot)}");
        foreach (var n in r.Notes) b.AppendLine("Note: " + n);

        b.AppendLine().AppendLine("EVENTS");
        if (r.Unread.Contains("the event log")) b.AppendLine("  could not be read");
        else
        {
            foreach (var c in Enum.GetValues<EventCategory>())
            {
                b.AppendLine(Ic, $"  {Title(c),-24} {(r.Count(c) == 0 ? "none" : r.Count(c).ToString(Ic))}");
                foreach (var e in r.Events.Where(e => e.Category == c))
                {
                    var when = e.Count == 1 ? When(e.Last) : $"{When(e.First)} to {When(e.Last)}";
                    b.AppendLine(Ic, $"    {e.Count,4} x  {e.Source} {e.Id} ({e.Level}): {e.Meaning}");
                    b.AppendLine(Ic, $"            {when}");
                    foreach (var d in e.Details.Take(5)) b.AppendLine(Ic, $"            {d.Value} x {d.Key}");
                }
            }
        }

        b.AppendLine().AppendLine("CRASH DUMPS");
        if (r.Unread.Contains("crash dumps")) b.AppendLine("  could not be read");
        else if (r.Dumps.Count == 0) b.AppendLine("  none");
        foreach (var d in r.Dumps)
            b.AppendLine(Ic, $"  {When(d.When)}  {d.File}  {(d.Code is { } c ? $"0x{c:X} " : "")}{d.Name}{(d.Likely.Length > 0 ? $"  ({d.Likely})" : "")}");

        b.AppendLine().AppendLine("DISKS");
        if (r.Unread.Contains("the disks")) b.AppendLine("  could not be read");
        foreach (var d in r.Disks)
        {
            b.AppendLine(Ic, $"  {d.Number}  {d.Model}  {Size(d.Size)} {d.Bus}  {d.Health}{(d.IsConcern ? "  <-- look at this" : "")}");
            if (d.Location.Length > 0) b.AppendLine("     " + d.Location);
            if (d.CountersRead) b.AppendLine("     " + Counters(d));
        }

        if (r.Unread.Contains("the sensors")) b.AppendLine().AppendLine("SENSORS").AppendLine("  could not be read");
        else if (r.Sensors.Count > 0) b.AppendLine().AppendLine("SENSORS").Append(Sensors(r.Sensors.Where(s => s.Kind is "Temperature" or "Fan" or "Power")));
        return b.ToString();
    }

    private static string Counters(DiskHealth d)
    {
        string Show(long? v, string unit = "") => v is { } n ? n.ToString(Ic) + unit : "-";
        // Drives that do not report a highest temperature give 0.
        var max = d.TemperatureMaxC > 0 ? $" (highest {d.TemperatureMaxC} C)" : "";
        return $"{Show(d.TemperatureC, " C")}{max}, wear {Show(d.WearPercent, " %")}, {Show(d.PowerOnHours)} hours on, "
            + $"read errors {Show(d.ReadErrors)} ({Show(d.ReadErrorsUncorrected)} uncorrected), "
            + $"write errors {Show(d.WriteErrors)} ({Show(d.WriteErrorsUncorrected)} uncorrected)";
    }

    public static string Sensors(IEnumerable<SensorReading> readings)
    {
        var b = new StringBuilder();
        foreach (var hardware in readings.Where(s => s.Value is not null).GroupBy(s => s.Hardware))
        {
            b.AppendLine("  " + hardware.Key);
            foreach (var s in hardware) b.AppendLine(Ic, $"    {s.Name,-32} {Value(s),12}");
        }
        return b.Length > 0 ? b.ToString() : "  none" + Environment.NewLine;
    }

    public static string Value(SensorReading s)
    {
        if (s.Value is not { } v) return "-";
        return s.Kind switch
        {
            "Temperature" => v.ToString("0.0 'C'", Ic),
            "Fan" => v.ToString("0 'rpm'", Ic),
            "Voltage" => v.ToString("0.000 'V'", Ic),
            "Current" => v.ToString("0.00 'A'", Ic),
            "Power" => v.ToString("0.0 'W'", Ic),
            "Clock" => v.ToString("0 'MHz'", Ic),
            _ => v.ToString("0 '%'", Ic),
        };
    }

    /// <summary>Checks side by side, one column each.</summary>
    public static string Compare(IReadOnlyList<CheckReport> reports)
    {
        var rows = new List<string[]>();
        void Row(string name, Func<CheckReport, string> cell) => rows.Add([name, .. reports.Select(cell)]);

        // The same PC twice (before and after) is told apart by the time.
        var same = reports.Select(r => r.Machine).Distinct(StringComparer.OrdinalIgnoreCase).Count() < reports.Count;
        Row("", r => same ? $"{r.Machine} {When(r.TakenAt)}" : r.Machine);
        Row("Taken", r => When(r.TakenAt));
        Row("Window", r => Span(r.Window.Hours) + (r.LogStartsAt > r.Window.From ? " (log is shorter)" : ""));
        Row("Administrator", r => r.Elevated ? "yes" : "no");
        Row("Disks not well", r => r.Unread.Contains("the disks") ? "not read" : Count(r.Disks.Count(d => d.IsConcern)));
        Row("Crash dumps", r => r.Unread.Contains("crash dumps") ? "not read" : Count(r.Dumps.Count));
        foreach (var c in Enum.GetValues<EventCategory>())
        {
            Row(Title(c), r => r.Unread.Contains("the event log") ? "not read" : Count(r.Count(c)));
            var kinds = reports.SelectMany(r => r.Events).Where(e => e.Category == c)
                .Select(e => (Source: e.Source.ToUpperInvariant(), Name: e.Source, e.Id)).DistinctBy(e => (e.Source, e.Id)).OrderBy(e => e.Source).ThenBy(e => e.Id);
            foreach (var k in kinds)
                Row($"  {k.Name.Replace("Microsoft-Windows-", "")} {k.Id}", r => r.Unread.Contains("the event log") ? "not read"
                    : Count(r.Events.Where(e => e.Id == k.Id && e.Category == c && e.Source.Equals(k.Name, StringComparison.OrdinalIgnoreCase)).Sum(e => e.Count)));
        }
        Row("Hottest processor", r => Hottest(r, "Cpu"));
        Row("Hottest disk", r => Hottest(r, "Storage"));
        Row("Hottest mainboard", r => Hottest(r, "Motherboard", "SuperIO", "EmbeddedController"));

        var b = new StringBuilder(Table(rows));

        b.AppendLine().AppendLine("DISKS");
        foreach (var disk in reports.SelectMany(r => r.Disks.Select(d => (Report: r, Disk: d)))
                     .GroupBy(x => x.Disk.Serial.Length > 0 ? x.Disk.Serial : $"{x.Report.Machine}|{x.Disk.Number}|{x.Disk.Model}", StringComparer.OrdinalIgnoreCase))
        {
            var machines = disk.Select(x => x.Report.Machine).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            b.AppendLine(Ic, $"  {disk.First().Disk.Model}{(machines.Count > 1 ? "  (the same disk in " + string.Join(" and ", machines) + ")" : "")}");
            foreach (var x in disk.OrderBy(x => x.Report.TakenAt))
                b.AppendLine(Ic, $"    {x.Report.Machine,-12} {When(x.Report.TakenAt)}  {x.Disk.Health}{(x.Disk.CountersRead ? ", " + Counters(x.Disk) : "")}");
        }

        if (reports.Max(r => r.Window.Hours) > reports.Min(r => r.Window.Hours) * 1.1)
            b.AppendLine().AppendLine("Note: the windows differ in length, so the counts do not compare directly.");
        if (reports.Any(r => r.Elevated) && reports.Any(r => !r.Elevated))
            b.AppendLine().AppendLine("Note: not every check was run as administrator, so some show less than others.");
        return b.ToString();
    }

    private static string Hottest(CheckReport r, params string[] hardware)
    {
        var temperatures = r.Sensors.Where(s => s.Kind == "Temperature" && s.Value > 0 && hardware.Contains(s.HardwareKind)).ToList();
        // A drive's own limits ("Warning Temperature") are not how hot it is.
        temperatures.RemoveAll(s => s.Name.Contains("warning", StringComparison.OrdinalIgnoreCase)
            || s.Name.Contains("critical", StringComparison.OrdinalIgnoreCase) || s.Name.Contains("limit", StringComparison.OrdinalIgnoreCase));
        return temperatures.Count == 0 ? "-" : temperatures.Max(s => s.Value!.Value).ToString("0.0 'C'", Ic);
    }

    private static string Table(List<string[]> rows)
    {
        var widths = Enumerable.Range(0, rows[0].Length).Select(i => rows.Max(r => r[i].Length)).ToArray();
        var b = new StringBuilder();
        foreach (var r in rows) b.AppendLine(string.Join("   ", r.Select((c, i) => c.PadRight(widths[i]))).TrimEnd());
        return b.ToString();
    }

    private static string Count(int n) => n == 0 ? "none" : n.ToString(Ic);

    private static string Span(double hours) => hours < 48 ? $"{hours.ToString("0.#", Ic)} hours" : $"{(hours / 24).ToString("0.#", Ic)} days";

    private static string When(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", Ic);

    private static string Size(long bytes) => bytes >= 1_000_000_000_000 ? (bytes / 1e12).ToString("0.#", Ic) + " TB" : (bytes / 1e9).ToString("0", Ic) + " GB";
}
