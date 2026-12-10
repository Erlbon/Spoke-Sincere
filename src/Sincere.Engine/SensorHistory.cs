namespace Sincere.Engine;

/// <summary>One sensor over time.</summary>
public sealed class SensorTrack(SensorReading first)
{
    private readonly List<(DateTime Time, double? Value)> samples = [];

    public SensorReading Latest { get; private set; } = first;
    public double? Min { get; private set; }
    public double? Max { get; private set; }

    /// <summary>Oldest first. A null is a reading that did not come: a gap, never a zero.</summary>
    public IReadOnlyList<(DateTime Time, double? Value)> Samples => samples;

    internal void Add(DateTime time, double? value, TimeSpan keep)
    {
        Latest = Latest with { Value = value };
        if (value is { } v)
        {
            Min = Min is { } low ? Math.Min(low, v) : v;
            Max = Max is { } high ? Math.Max(high, v) : v;
        }
        samples.Add((time, value));
        var old = samples.FindIndex(s => s.Time >= time - keep);
        // In lumps: taking one off the front at every reading would move the whole list every time.
        if (old > 100) samples.RemoveRange(0, old);
    }
}

/// <summary>Every sensor since the program started: the lowest, the highest, and the last hour for the graph.</summary>
public sealed class SensorHistory(TimeSpan keep)
{
    private readonly Dictionary<string, SensorTrack> byId = [];
    private readonly List<SensorTrack> tracks = [];

    /// <summary>In the order the sensors were first seen.</summary>
    public IReadOnlyList<SensorTrack> Tracks => tracks;

    public void Add(DateTime time, IReadOnlyList<SensorReading> readings)
    {
        var now = readings.DistinctBy(r => r.Id).ToDictionary(r => r.Id);
        foreach (var r in now.Values.Where(r => !byId.ContainsKey(r.Id)))
            tracks.Add(byId[r.Id] = new SensorTrack(r));
        foreach (var t in tracks) t.Add(time, now.GetValueOrDefault(t.Latest.Id)?.Value, keep);
    }
}

public static class GraphScale
{
    /// <summary>Round numbers for an axis that holds low to high: where it starts, where it ends, and the step.</summary>
    public static (double From, double To, double Step) Nice(double low, double high, int steps = 4)
    {
        // A steady reading must not be stretched until its noise fills the graph.
        var least = Math.Max(Math.Abs(high) * 0.05, 1e-3);
        if (high - low < least) (low, high) = ((low + high - least) / 2, (low + high + least) / 2);
        var rough = (high - low) / steps;
        var power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = new[] { 1, 2, 2.5, 5, 10 }.First(m => m * power >= rough * 0.999) * power;
        return (Math.Floor(low / step) * step, Math.Ceiling(high / step) * step, step);
    }
}
