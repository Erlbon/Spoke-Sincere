using System.Globalization;
using System.Text.RegularExpressions;

namespace Sincere.Engine;

/// <summary>One event as it stands in the log. Message is only asked for when needed: Windows builds it slowly.</summary>
public sealed record RawEvent(DateTime Time, string Source, int Id, int Level, IReadOnlyList<string> Data, Func<string> Message);

/// <summary>One kind of event the check looks for. Ids null means every id of that source.</summary>
public sealed record EventRule(EventCategory Category, string[] Sources, int[]? Ids, int MaxLevel = 5)
{
    /// <summary>
    /// The id alone is never enough: on a healthy PC Kernel-Processor-Power logs 55, the Hyper-V hypervisor 129 and
    /// Kernel-Boot 153, all harmless. A source ending in * matches by its start.
    /// </summary>
    public bool Matches(string source, int id, int level) =>
        (Ids is null || Ids.Contains(id))
        && (level == 0 || level <= MaxLevel)
        && Sources.Any(s => s.EndsWith('*')
            ? source.StartsWith(s[..^1], StringComparison.OrdinalIgnoreCase)
            : source.Equals(s, StringComparison.OrdinalIgnoreCase));
}

public static partial class EventRules
{
    private const int Warning = 3;

    public static readonly IReadOnlyList<EventRule> All =
    [
        new(EventCategory.Shutdown, ["EventLog"], [6008]),
        new(EventCategory.Shutdown, ["Microsoft-Windows-Kernel-Power"], [41]),
        new(EventCategory.Bugcheck, ["Microsoft-Windows-WER-SystemErrorReporting", "BugCheck"], [1001]),
        // Information-level WHEA events are start-up notices, not errors.
        new(EventCategory.Whea, ["Microsoft-Windows-WHEA-Logger"], null, Warning),
        new(EventCategory.Storage, ["disk"], [7, 11, 51, 153, 154, 157]),
        new(EventCategory.Storage, ["stornvme", "storahci", "iaStor*", "amd_sata", "amdsata", "rcraid", "nvme", "secnvme"], [11, 129]),
        // Ntfs 98 at Information level says the volume is healthy, at every start.
        new(EventCategory.FileSystem, ["Ntfs", "Microsoft-Windows-Ntfs"], [50, 55, 98, 134, 136, 137, 140], Warning),
    ];

    public static EventRule? Find(string source, int id, int level) => All.FirstOrDefault(r => r.Matches(source, id, level));

    public static string Meaning(EventCategory category, int id) => (category, id) switch
    {
        (EventCategory.Shutdown, 6008) => "The previous shutdown was unexpected",
        (EventCategory.Shutdown, 41) => "Windows restarted without shutting down cleanly",
        (EventCategory.Bugcheck, _) => "Blue screen",
        (EventCategory.Whea, 17) => "The hardware corrected an error, usually on PCI Express",
        (EventCategory.Whea, 18) => "The hardware reported a fatal error, usually the processor",
        (EventCategory.Whea, 19) => "The hardware corrected an error in the processor",
        (EventCategory.Whea, 47) => "The hardware corrected an error in memory",
        (EventCategory.Whea, _) => "The hardware reported an error",
        (EventCategory.Storage, 7) => "Bad block on a disk",
        (EventCategory.Storage, 11) => "The disk controller reported an error",
        (EventCategory.Storage, 51) => "Error while paging to a disk",
        (EventCategory.Storage, 129) => "A disk stopped answering and was reset",
        (EventCategory.Storage, 153) => "A disk operation was retried",
        (EventCategory.Storage, 154) => "A disk operation failed for a hardware reason",
        (EventCategory.Storage, 157) => "A disk disappeared while in use",
        (EventCategory.FileSystem, 50) => "Data could not be written and was lost",
        (EventCategory.FileSystem, 55) => "The file system is damaged",
        (EventCategory.FileSystem, 98) => "A volume needs checking",
        (EventCategory.FileSystem, 134 or 136 or 137) => "The file system's transaction log failed",
        (EventCategory.FileSystem, 140) => "Data could not be flushed to the disk",
        _ => "",
    };

    /// <summary>What one event is about: the stop code, or the devices it names.</summary>
    public static IEnumerable<string> Details(RawEvent e, EventCategory category)
    {
        switch (category)
        {
            case EventCategory.Shutdown when e.Id == 41:
                // Kernel-Power 41's first value is the stop code, 0 when there was none.
                if (e.Data.Count > 0 && uint.TryParse(e.Data[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var code))
                    yield return code == 0 ? "no stop code (power cut, freeze or reset)" : StopCodes.Describe(code);
                yield break;
            case EventCategory.Shutdown:
                yield break;
            case EventCategory.Bugcheck:
                if (e.Data.Count > 0 && Hex().Match(e.Data[0]) is { Success: true } m
                    && uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var stop))
                    yield return StopCodes.Describe(stop);
                yield break;
        }

        // WHEA names its device only in the finished text; for the rest the raw values are enough, and quicker.
        var text = string.Join("\n", e.Data);
        if (category == EventCategory.Whea) text += "\n" + e.Message();
        foreach (var name in Device().Matches(text).Select(x => x.Value.TrimEnd('.')).Distinct(StringComparer.OrdinalIgnoreCase))
            yield return name;
    }

    [GeneratedRegex(@"^\s*0x([0-9a-fA-F]{1,8})\b")]
    private static partial Regex Hex();

    [GeneratedRegex(@"\\Device\\[^\s,;]+|PCI\\VEN_[^\s,;]+|\\\\\?\\Volume\{[^}\s]+\}|(?<![\w\\])[A-Z]:(?=[\s.]|$)")]
    private static partial Regex Device();
}
