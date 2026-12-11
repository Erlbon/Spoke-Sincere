using System.Globalization;
using System.Text;

namespace Sincere.Engine;

/// <summary>Reports as text.</summary>
public static class ReportText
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
            if (d.Link is { } link) b.AppendLine("     " + link.Disk);
            if (d.CountersRead) b.AppendLine("     " + Counters(d));
            if (d.Test is { } test) b.AppendLine("     " + test.Words);
        }

        if (r.Cards.Count > 0) b.AppendLine().AppendLine("GRAPHICS");
        foreach (var c in r.Cards) b.AppendLine(Ic, $"  {c.Name}  {c.Link.Card}");

        if (r.Unread.Contains("the sensors")) b.AppendLine().AppendLine("SENSORS").AppendLine("  could not be read");
        else if (r.Sensors.Count > 0) b.AppendLine().AppendLine("SENSORS").Append(Sensors(r.Sensors.Where(s => s.Kind is "Temperature" or "Fan" or "Power")));
        return b.ToString();
    }

    /// <summary>What the disk says of itself. Many drives give only some of it; the rest is left out.</summary>
    public static string Counters(DiskHealth d)
    {
        var parts = new List<string>();
        // 0 degrees, and a rated maximum of 0, is a drive that does not say.
        if (d.TemperatureC > 0) parts.Add($"{d.TemperatureC} C{(d.TemperatureMaxC > 0 ? $" (rated max {d.TemperatureMaxC} C)" : "")}");
        if (d.WearPercent is { } wear) parts.Add($"wear {wear} %");
        if (d.PowerOnHours is { } hours) parts.Add($"{hours} hours on");
        void Errors(string what, long? all, long? uncorrected)
        {
            if (all is null && uncorrected is null) return;
            parts.Add($"{what} errors {all?.ToString(Ic) ?? "not given"}" + (uncorrected is { } u ? $" ({u} uncorrected)" : ""));
        }
        Errors("read", d.ReadErrors, d.ReadErrorsUncorrected);
        Errors("write", d.WriteErrors, d.WriteErrorsUncorrected);
        return parts.Count > 0 ? string.Join(", ", parts) : "the drive gives no details";
    }

    /// <summary>Health, connection, counters and test, in one line.</summary>
    public static string Disk(DiskHealth d, string health) => string.Join(", ", new[] { health, d.Link?.Short, d.CountersRead ? Counters(d) : null, d.Test?.Words }.Where(x => x is { Length: > 0 }));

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
            "SmallData" => v.ToString("0 'MB'", Ic),
            "Clock" => v.ToString("0 'MHz'", Ic),
            _ => v.ToString("0 '%'", Ic),
        };
    }

    /// <summary>Checks side by side, one column each.</summary>
    public static string Compare(IReadOnlyList<CheckReport> reports) =>
        Table(CompareRows(reports)) + Environment.NewLine + "DISKS" + Environment.NewLine + CompareDisks(reports)
        + string.Concat(CompareNotes(reports).Select(n => $"{Environment.NewLine}Note: {n}{Environment.NewLine}"));

    /// <summary>The comparison's rows: a name, then one cell for each check. The first row is the heading.</summary>
    public static IReadOnlyList<string[]> CompareRows(IReadOnlyList<CheckReport> reports)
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
        // Only the lanes: the speed goes up and down with the card's work.
        if (reports.Any(r => r.Cards.Count > 0))
            Row("Graphics lanes", r => r.Cards.Count == 0 ? "-" : string.Join(", ", r.Cards.Select(c => $"x{c.Link.Lanes}" + (c.Link.Lanes < c.Link.MaxLanes ? $" of x{c.Link.MaxLanes}" : ""))));
        Row("Hottest processor", r => Hottest(r, "Cpu"));
        Row("Hottest disk", r => Hottest(r, "Storage"));
        Row("Hottest mainboard", r => Hottest(r, "Motherboard", "SuperIO", "EmbeddedController"));
        return rows;
    }

    /// <summary>Every disk with how it was in each check, oldest first. A disk that was moved between PCs stands once.</summary>
    public static IReadOnlyList<IReadOnlyList<(CheckReport Report, DiskHealth Disk)>> SameDisks(IReadOnlyList<CheckReport> reports) =>
        reports.SelectMany(r => r.Disks.Select(d => (Report: r, Disk: d)))
            .GroupBy(x => x.Disk.Serial.Length > 0 ? x.Disk.Serial : $"{x.Report.Machine}|{x.Disk.Number}|{x.Disk.Model}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(x => x.Report.TakenAt).ToList()).ToList();

    public static string CompareDisks(IReadOnlyList<CheckReport> reports)
    {
        var b = new StringBuilder();
        foreach (var disk in SameDisks(reports))
        {
            var machines = disk.Select(x => x.Report.Machine).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            b.AppendLine(Ic, $"  {disk[0].Disk.Model}{(machines.Count > 1 ? "  (the same disk in " + string.Join(" and ", machines) + ")" : "")}");
            foreach (var x in disk)
                b.AppendLine(Ic, $"    {x.Report.Machine,-12} {When(x.Report.TakenAt)}  {Disk(x.Disk, x.Disk.Health)}");
        }
        return b.ToString();
    }

    public static IEnumerable<string> CompareNotes(IReadOnlyList<CheckReport> reports)
    {
        if (reports.Max(r => r.Window.Hours) > reports.Min(r => r.Window.Hours) * 1.1)
            yield return "The windows differ in length, so the counts do not compare directly.";
        if (reports.Any(r => r.Elevated) && reports.Any(r => !r.Elevated))
            yield return "Not every check was run as administrator, so some show less than others.";
    }

    private static string Hottest(CheckReport r, params string[] hardware)
    {
        var temperatures = r.Sensors.Where(s => s.Kind == "Temperature" && s.Value > 0 && !s.IsLimit && hardware.Contains(s.HardwareKind)).ToList();
        var values = temperatures.Select(s => s.Value!.Value);
        if (hardware.Contains("Storage")) values = values.Concat(r.Disks.Where(d => d.TemperatureC > 0).Select(d => (double)d.TemperatureC!.Value));
        return values.Any() ? values.Max().ToString("0.0 'C'", Ic) : "-";
    }

    private static string Table(IReadOnlyList<string[]> rows)
    {
        var widths = Enumerable.Range(0, rows[0].Length).Select(i => rows.Max(r => r[i].Length)).ToArray();
        var b = new StringBuilder();
        foreach (var r in rows) b.AppendLine(string.Join("   ", r.Select((c, i) => c.PadRight(widths[i]))).TrimEnd());
        return b.ToString();
    }

    private static string Count(int n) => n == 0 ? "none" : n.ToString(Ic);

    private static string Span(double hours) => hours < 48 ? $"{hours.ToString("0.#", Ic)} hours" : $"{(hours / 24).ToString("0.#", Ic)} days";

    public static string When(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", Ic);

    public static string Size(long bytes) => bytes >= 1_000_000_000_000 ? (bytes / 1e12).ToString("0.#", Ic) + " TB" : (bytes / 1e9).ToString("0", Ic) + " GB";
}
