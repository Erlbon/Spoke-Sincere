using System.Globalization;
using System.Text;
using Sincere.Engine;

namespace Sincere.Cli;

/// <summary>
/// Sensors to a CSV file, one line per reading. The columns are the sensors of the first reading. Every line is forced
/// onto the disk, because the PC under test may crash, and the last lines before that are the ones that matter.
/// </summary>
public sealed class SensorLog : IDisposable
{
    private readonly FileStream file;
    private readonly IReadOnlyList<string> ids;

    public SensorLog(string path, IReadOnlyList<SensorReading> first)
    {
        ids = first.Select(s => s.Id).ToList();
        // Never over an older log: that may be the one from before the crash.
        file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        Line(["Time", .. first.Select(s => $"{s.Hardware}: {s.Name} ({s.Kind})")]);
    }

    public void Write(DateTime time, IReadOnlyList<SensorReading> readings)
    {
        var byId = readings.DistinctBy(s => s.Id).ToDictionary(s => s.Id, s => s.Value);
        Line([time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            .. ids.Select(id => byId.GetValueOrDefault(id)?.ToString(CultureInfo.InvariantCulture) ?? "")]);
    }

    private void Line(IEnumerable<string> cells)
    {
        file.Write(Encoding.UTF8.GetBytes(string.Join(',', cells.Select(Cell)) + "\r\n"));
        file.Flush(flushToDisk: true);
    }

    private static string Cell(string text) =>
        text.AsSpan().IndexOfAny(",\"\r\n") < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";

    public void Dispose() => file.Dispose();
}
