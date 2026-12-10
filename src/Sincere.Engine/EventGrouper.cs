using System.Text.RegularExpressions;

namespace Sincere.Engine;

public static partial class EventGrouper
{
    public static IReadOnlyList<EventGroup> Group(IEnumerable<RawEvent> events) =>
        events
            .Select(e => (Event: e, Rule: EventRules.Find(e.Source, e.Id, e.Level)))
            .Where(x => x.Rule is not null)
            .GroupBy(x => (Source: x.Event.Source.ToUpperInvariant(), x.Event.Id, x.Event.Level, x.Rule!.Category))
            .Select(g =>
            {
                var byTime = g.Select(x => x.Event).OrderBy(e => e.Time).ToList();
                return new EventGroup
                {
                    Category = g.Key.Category,
                    Source = byTime[0].Source,
                    Id = g.Key.Id,
                    Level = LevelName(g.Key.Level),
                    Count = byTime.Count,
                    First = byTime[0].Time,
                    Last = byTime[^1].Time,
                    Meaning = EventRules.Meaning(g.Key.Category, g.Key.Id),
                    Details = byTime.SelectMany(e => EventRules.Details(e, g.Key.Category))
                        .GroupBy(d => d, StringComparer.OrdinalIgnoreCase)
                        .OrderByDescending(d => d.Count())
                        .ToDictionary(d => d.Key, d => d.Count()),
                    LastMessage = OneLine(byTime[^1].Message()),
                };
            })
            .OrderBy(g => g.Category).ThenByDescending(g => g.Count).ThenBy(g => g.Source, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Id)
            .ToList();

    public static string LevelName(int level) => level switch
    {
        1 => "Critical",
        2 => "Error",
        3 => "Warning",
        5 => "Verbose",
        _ => "Information",
    };

    internal static string OneLine(string text)
    {
        text = Spaces().Replace(text, " ").Trim();
        return text.Length <= 300 ? text : text[..297] + "...";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
