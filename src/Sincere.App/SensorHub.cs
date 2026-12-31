using System.IO;
using Sincere.Engine;

namespace Sincere.App;

/// <summary>
/// The window's one sensor reader. The library shares its driver between readers, so a second one must never be opened
/// beside it. Reads in the background, and writes the log there too: a busy window must not cost the log a line.
/// </summary>
public sealed class SensorHub : IDisposable
{
    private readonly object gate = new();
    private readonly CancellationTokenSource stop = new();
    private SensorReader? reader;
    private SensorLog? log;
    private Task loop = Task.CompletedTask;
    private const int EveryMs = 2000;
    private volatile bool logging;

    /// <summary>All three come on the background thread.</summary>
    public event Action<DateTime, IReadOnlyList<SensorReading>>? Arrived;
    public event Action<string>? Failed;
    public event Action<string>? LogStopped;

    /// <summary>Without the lock: the window asks this on every tick, and a slow sensor read holds the lock.</summary>
    public bool IsLogging => logging;

    public void Start() => loop = Task.Run(async () =>
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                string? problem = null;
                IReadOnlyList<SensorReading> readings;
                var now = DateTime.Now;
                lock (gate)
                {
                    readings = Read();
                    try { log?.Write(now, readings); }
                    catch (IOException e) { problem = e.Message; log?.Dispose(); log = null; logging = false; }
                }
                if (problem is not null) LogStopped?.Invoke(problem);
                Arrived?.Invoke(now, readings);
                await Task.Delay(EveryMs, stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException) { Failed?.Invoke(e.Message); }
    });

    public IReadOnlyList<SensorReading> ReadNow()
    {
        lock (gate) return Read();
    }

    public void StartLog(string path)
    {
        lock (gate)
        {
            var first = Read();
            log?.Dispose();
            log = null;
            logging = false;
            log = new SensorLog(path, first);
            logging = true;
            log.Write(DateTime.Now, first);
        }
    }

    public void StopLog()
    {
        lock (gate) { log?.Dispose(); log = null; logging = false; }
    }

    private IReadOnlyList<SensorReading> Read() => (reader ??= new SensorReader()).Read();

    public void Dispose()
    {
        stop.Cancel();
        // A sensor that hangs must not keep the window from closing.
        if (!loop.Wait(TimeSpan.FromSeconds(3))) return;
        lock (gate) { log?.Dispose(); log = null; reader?.Dispose(); reader = null; }
    }
}
