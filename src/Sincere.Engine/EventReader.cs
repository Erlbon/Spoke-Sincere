using System.Diagnostics.Eventing.Reader;
using System.Globalization;

namespace Sincere.Engine;

/// <summary>Reads the System log. It needs no administrator rights.</summary>
public static class EventReader
{
    public static IReadOnlyList<RawEvent> Read(TimeWindow window)
    {
        var found = new List<RawEvent>();
        foreach (var rule in EventRules.All)
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, Query(rule, window)));
            while (reader.ReadEvent() is { } record)
            {
                var source = record.ProviderName ?? "";
                var level = record.Level ?? 0;
                if (!rule.Matches(source, record.Id, level))
                {
                    record.Dispose();
                    continue;
                }
                var data = record.Properties.Select(p => Convert.ToString(p.Value, CultureInfo.InvariantCulture) ?? "").ToList();
                found.Add(new RawEvent(record.TimeCreated ?? DateTime.MinValue, source, record.Id, level, data, () => Text(record, data)));
            }
        }
        return found;
    }

    public static DateTime? OldestEvent()
    {
        using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName));
        using var first = reader.ReadEvent();
        return first?.TimeCreated;
    }

    /// <summary>Ids and time only; the source is checked afterwards, because the log's own query compares it letter by letter.</summary>
    internal static string Query(EventRule rule, TimeWindow window)
    {
        var what = rule.Ids is null
            ? string.Join(" or ", rule.Sources.Select(s => $"Provider[@Name='{s}']"))
            : string.Join(" or ", rule.Ids.Select(i => $"EventID={i}"));
        return $"*[System[({what}) and TimeCreated[@SystemTime>='{Utc(window.From)}' and @SystemTime<='{Utc(window.To)}']]]";
    }

    private static string Utc(DateTime local) =>
        local.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static string Text(EventRecord record, IReadOnlyList<string> data)
    {
        string? text = null;
        // Windows cannot build the text when the source's files are gone, for example after a driver was removed.
        try { text = record.FormatDescription(); } catch (EventLogException) { }
        return string.IsNullOrWhiteSpace(text) ? string.Join(" | ", data.Where(d => d.Length > 0)) : text;
    }
}
