using System.Globalization;
using Sincere.Engine;

namespace Sincere.Cli;

/// <summary>A mistake in the command line, in words for the user.</summary>
public sealed class UsageException(string message) : Exception(message);

public sealed record Options
{
    public string Command { get; init; } = "help";
    public TimeWindow Window { get; init; } = new(default, default);
    public string? JsonFile { get; init; }
    public bool NoSensors { get; init; }
    public IReadOnlyList<string> Files { get; init; } = [];
    public string? LogFile { get; init; }
    public TimeSpan Every { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan? For { get; init; }
    public IReadOnlyList<string> Kinds { get; init; } = [];
    public bool Install { get; init; }
    public bool Remove { get; init; }
}

public static class CommandLine
{
    public const string Help = """
        sincere - hardware health of this PC (it only reads, it changes nothing)

          sincere check   [--days 7 | --hours 24 | --since "2026-12-01 18:00" [--until ...]]
                          [--json <file>] [--no-sensors]
          sincere compare <check.json> <check.json> [...]
          sincere sensors [--log <file.csv>] [--every <seconds>] [--for <minutes>]
                          [--kinds temperature,fan,voltage,...]
          sincere serve   [--install | --remove]

        check    hardware events, crash dumps, disk health and sensors. Run it in an
                 administrator window for disk counters and all sensors.
                 --json replaces a file that exists, without a question.
        compare  puts checks saved with --json side by side.
        sensors  shows the sensors; with --log it keeps writing them to a file, for a
                 stress test. Each line is on the disk before the next reading, so the
                 log survives a crash. Ctrl+C stops it.
        serve    gives the sensors to a program such as Roda, and stops when nobody asks.
                 --install makes the Windows task that lets it read all the sensors. It
                 needs an administrator window, and Sincere in Program Files.

        Exit code: 0 nothing found, 1 something to look at, 2 wrong command,
                   10 something could not be read.
        """;

    public static int ExitCode(CheckReport report) => report.HasFindings ? 1 : report.Unread.Count > 0 ? 10 : 0;

    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["check"] = ["--days", "--hours", "--since", "--until", "--json", "--no-sensors"],
        ["compare"] = [],
        ["sensors"] = ["--log", "--every", "--for", "--kinds"],
        ["serve"] = ["--install", "--remove"],
    };

    public static Options Parse(IReadOnlyList<string> args, DateTime now)
    {
        if (args.Count == 0 || args[0] is "help" or "--help" or "-h" or "/?") return new Options();
        var command = args[0].ToLowerInvariant();
        if (!Allowed.TryGetValue(command, out var allowed)) throw new UsageException($"There is no command '{args[0]}'.");

        var values = new Dictionary<string, string>();
        var files = new List<string>();
        for (var i = 1; i < args.Count; i++)
        {
            var a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal))
            {
                if (command != "compare") throw new UsageException($"'{a}' was not expected.");
                files.Add(a);
                continue;
            }
            var name = a.ToLowerInvariant();
            if (!allowed.Contains(name)) throw new UsageException($"'{command}' has no option '{a}'.");
            if (name is "--no-sensors" or "--install" or "--remove") { values[name] = ""; continue; }
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal)) throw new UsageException($"{a} needs a value.");
            values[name] = args[++i];
        }

        if (command == "compare" && files.Count < 2) throw new UsageException("compare needs at least two files.");
        if (values.ContainsKey("--install") && values.ContainsKey("--remove")) throw new UsageException("Give only one of --install and --remove.");
        if (values.ContainsKey("--for") && !values.ContainsKey("--log")) throw new UsageException("--for goes with --log.");

        var options = new Options
        {
            Command = command,
            Files = files,
            Window = Window(values, now),
            JsonFile = values.GetValueOrDefault("--json"),
            NoSensors = values.ContainsKey("--no-sensors"),
            LogFile = values.GetValueOrDefault("--log"),
            For = values.ContainsKey("--for") ? TimeSpan.FromMinutes(Number(values, "--for", 60 * 24 * 365)) : null,
            Kinds = Kinds(values),
            Install = values.ContainsKey("--install"),
            Remove = values.ContainsKey("--remove"),
        };
        return values.ContainsKey("--every") ? options with { Every = TimeSpan.FromSeconds(Number(values, "--every", 3600)) } : options;
    }

    private static TimeWindow Window(Dictionary<string, string> values, DateTime now)
    {
        if (new[] { "--days", "--hours", "--since" }.Count(values.ContainsKey) > 1)
            throw new UsageException("Give only one of --days, --hours and --since.");
        var to = values.ContainsKey("--until") ? Time(values, "--until") : now;
        var from = values.ContainsKey("--since") ? Time(values, "--since")
            : values.ContainsKey("--hours") ? to.AddHours(-Number(values, "--hours", 24 * 36500))
            : to.AddDays(-(values.ContainsKey("--days") ? Number(values, "--days", 36500) : 7));
        return from < to ? new TimeWindow(from, to) : throw new UsageException("The window ends before it starts.");
    }

    private static double Number(Dictionary<string, string> values, string name, double max) =>
        double.TryParse(values[name].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && n > 0 && n <= max
            ? n
            : throw new UsageException($"{name} needs a number between 0 and {max:0}, not '{values[name]}'.");

    // Year first only: 01/02 would be read differently on a Norwegian and an American PC.
    private static readonly string[] TimeFormats = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss"];

    private static DateTime Time(Dictionary<string, string> values, string name) =>
        DateTime.TryParseExact(values[name], TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var t)
            ? t
            : throw new UsageException($"{name} needs a time such as \"2026-12-01 18:00\", not '{values[name]}'.");

    private static IReadOnlyList<string> Kinds(Dictionary<string, string> values)
    {
        if (!values.TryGetValue("--kinds", out var text)) return [];
        return text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(k => SensorReader.Kinds.FirstOrDefault(x => x.Equals(k, StringComparison.OrdinalIgnoreCase))
                ?? throw new UsageException($"There is no sensor kind '{k}'. The kinds are: {string.Join(", ", SensorReader.Kinds).ToLowerInvariant()}."))
            .ToList();
    }
}
