using System.Globalization;
using System.Reflection;

namespace Sincere.Engine;

/// <summary>Feedback goes to the project's public issues. Sincere only opens the page: the user reads it and sends it.</summary>
public static class Feedback
{
    public const string Project = "https://github.com/Erlbon/Spoke-Sincere";
    public const string Erlbon = "https://erlbon.github.io/";
    public const string Roda = "https://github.com/Erlbon/Roda";

    public static string Version => typeof(Feedback).Assembly.GetName().Version is { } v ? v.ToString(v.Revision > 0 ? 4 : 3) : "";

    /// <summary>The day this program was built, such as "11 Dec 2026".</summary>
    public static string BuildDate => DateTime.TryParseExact(
        typeof(Feedback).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "BuildDate")?.Value,
        "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "";

    /// <summary>What helps to find a fault. Never the PC's name, serial numbers or any address: the page is public.</summary>
    public static IReadOnlyList<(string Name, string Value)> About(HardwareModel m, bool elevated, string? driver)
    {
        string All(IEnumerable<string?> names) => string.Join(", ", names.Where(n => n is { Length: > 0 }).GroupBy(n => n).Select(g => (g.Count() > 1 ? $"{g.Count()} x " : "") + g.Key)) is { Length: > 0 } s ? s : "Not available";
        return
        [
            ("Sincere", Version + (BuildDate.Length > 0 ? ", built " + BuildDate : "") + (elevated ? ", as administrator" : ", not as administrator")),
            ("Windows", m.Running),
            ("Processor", m.Cpu?.Name ?? "Not available"),
            ("Memory", Hw.Join(" ", Hw.Bytes(m.Memory.TotalBytes, true), m.Memory.Type) ?? "Not available"),
            ("Motherboard", m.Board.Title ?? "Not available"),
            ("Graphics", All(m.Cards.Select(c => c.Name))),
            ("Displays", All(m.Displays.Select(d => $"{d.W} x {d.H}"))),
            ("Disks", All(m.Storage.Select(d => Hw.Join(" ", d.Disk.Model, d.Disk.Bus)))),
            ("Sensor driver", driver is null ? "Not installed" : "PawnIO " + driver),
        ];
    }

    public static string Link(IEnumerable<(string Name, string Value)> about)
    {
        var body = "**What happened, or what would you like?**\n\n\n\n---\nAbout this PC (take out anything you do not want to share; this page is public):\n\n"
            + string.Concat(about.Select(a => $"- {a.Name}: {a.Value}\n"));
        // GitHub refuses addresses much longer than this.
        return $"{Project}/issues/new?body={Uri.EscapeDataString(body.Length > 2500 ? body[..2500] : body)}";
    }
}
