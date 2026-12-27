using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using Sincere.Cli;
using Sincere.Engine;

namespace Sincere.Tests;

public class ServiceTests
{
    private DateTime now = new(2026, 12, 27, 16, 0, 0);
    private readonly List<bool> reads = [];

    private SensorService Service() => new(processorOnly =>
    {
        reads.Add(processorOnly);
        return new SensorAnswer(true, "2.2.0", [new SensorReading("/cpu/0/temperature/0", "A processor", "Cpu", "CPU Package", "Temperature", 48.5)]);
    }, () => now);

    [Fact]
    public async Task A_program_asks_with_a_letter_and_gets_a_line()
    {
        using var me = WindowsIdentity.GetCurrent();
        using var stop = new CancellationTokenSource();
        var name = "Sincere.Tests." + Guid.NewGuid().ToString("N");
        var serving = Service().Serve(name, SensorService.Rights(me), stop.Token);

        await using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await pipe.ConnectAsync(5000);
            using var lines = new StreamReader(pipe);
            await pipe.WriteAsync("c"u8.ToArray());
            var answer = JsonDocument.Parse((await lines.ReadLineAsync())!).RootElement;
            Assert.Equal(("2.2.0", 48.5), (answer.GetProperty("driver").GetString(), answer.GetProperty("readings")[0].GetProperty("value").GetDouble()));

            await pipe.WriteAsync("x"u8.ToArray()); // anything else ends the talk
            Assert.Null(await lines.ReadLineAsync());
        }
        Assert.Equal([true], reads);

        // as many as it listens for connect and say nothing: the next one still gets its answer
        var silent = Enumerable.Range(0, 4).Select(_ => new NamedPipeClientStream(".", name, PipeDirection.InOut)).ToList();
        foreach (var pipe in silent) await pipe.ConnectAsync(5000);
        var since = DateTime.UtcNow;
        await using (var after = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await after.ConnectAsync(25000);
            await after.WriteAsync("c"u8.ToArray());
            Assert.StartsWith("{\"admin\":true", await new StreamReader(after).ReadLineAsync());
        }
        Assert.True(DateTime.UtcNow - since > TimeSpan.FromSeconds(5), "the silent ones did not hold it");
        foreach (var pipe in silent) pipe.Dispose();

        await Service().Serve(name, SensorService.Rights(me), stop.Token); // a second one with the name ends by itself
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => serving);
    }

    [Fact]
    public void Quick_questions_share_a_reading_and_silence_makes_it_idle()
    {
        var service = Service();
        service.Answer(false);
        now += TimeSpan.FromMilliseconds(500);
        service.Answer(false);
        service.Answer(true);
        now += TimeSpan.FromSeconds(2);
        service.Answer(false);
        Assert.Equal([false, true, false], reads);

        now += TimeSpan.FromSeconds(89);
        Assert.False(service.IsIdle(TimeSpan.FromSeconds(90)));
        now += TimeSpan.FromSeconds(2);
        Assert.True(service.IsIdle(TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void Only_a_program_that_nobody_but_administrators_can_change_runs_as_Windows()
    {
        var system = Environment.SystemDirectory;
        Assert.True(SensorTask.MayRunAsSystem(Path.Combine(system, "cmd.exe"), system));
        Assert.False(SensorTask.MayRunAsSystem(Path.Combine(system, "..", "explorer.exe"), system));
        Assert.False(SensorTask.MayRunAsSystem(Path.Combine(system, "cmd.exe"), system[..^2]));

        var mine = Directory.CreateTempSubdirectory();
        try
        {
            var program = Path.Combine(mine.FullName, "sincere.exe");
            File.WriteAllText(program, "");
            Assert.False(SensorTask.MayRunAsSystem(program, Path.GetTempPath()));
        }
        finally { mine.Delete(true); }
    }
}
