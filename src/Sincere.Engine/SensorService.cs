using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Sincere.Engine;

/// <summary>What the service answers with: whether it has administrator rights, the driver it reads with, and the sensors.</summary>
public sealed record SensorAnswer(bool Admin, string? Driver, IReadOnlyList<SensorReading> Readings);

/// <summary>
/// Gives the sensors to other programs on this PC, such as Roda, over a named pipe. The other program sends one letter,
/// <c>a</c> for all the sensors or <c>c</c> for the processor's, and gets one line of JSON. Nothing else is taken from it,
/// since the service can run as Windows itself (see SensorTask). It stops when nobody has asked for a while.
/// </summary>
public sealed class SensorService(Func<bool, SensorAnswer> read, Func<DateTime> clock)
{
    /// <summary>The pipe of the service that runs as Windows. A user's own has the user's number after it.</summary>
    public const string PipeName = "Spoke-Sincere.Sensors";

    private const int Clients = 4;

    /// <summary>A program that asks without a pause gets the last answer again: reading costs the PC something.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMilliseconds(900);

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Lock gate = new();
    private readonly Dictionary<bool, (DateTime At, byte[] Line)> last = [];
    private DateTime asked = clock();

    /// <summary>Runs until nobody has asked for the time given, or until the driver came or went: the library looks for it once.</summary>
    public static void Run(TimeSpan idle)
    {
        using var me = WindowsIdentity.GetCurrent();
        var driver = SensorReader.DriverVersion();
        var admin = HealthCheck.IsElevated();
        using var reader = new SensorReader();
        var service = new SensorService(processorOnly =>
        {
            var found = reader.Read(processorOnly);
            return new SensorAnswer(admin, driver, SensorReader.HasProcessorTemperature(found) ? found : [.. found, .. SensorReader.ThermalZones()]);
        }, () => DateTime.UtcNow);

        using var stop = new CancellationTokenSource();
        var serving = service.Serve(me.IsSystem ? PipeName : $"{PipeName}.{me.User}", Rights(me), stop.Token);
        while (!serving.IsCompleted && !service.IsIdle(idle) && SensorReader.DriverVersion() == driver) Thread.Sleep(1000);
        stop.Cancel();
        try { serving.Wait(3000); }
        catch (AggregateException e) when (e.InnerException is OperationCanceledException) { }
    }

    internal bool IsIdle(TimeSpan idle)
    {
        lock (gate) return clock() - asked > idle;
    }

    /// <summary>As Windows: whoever is signed in at this PC, and nobody over the network. As a user: that user.</summary>
    internal static PipeSecurity Rights(WindowsIdentity me)
    {
        var rights = new PipeSecurity();
        rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        rights.AddAccessRule(new PipeAccessRule(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        if (me.IsSystem)
            rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return rights;
    }

    /// <summary>Ends at once when another service has the name.</summary>
    internal async Task Serve(string name, PipeSecurity rights, CancellationToken stop)
    {
        NamedPipeServerStream Open(PipeOptions also) =>
            NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, Clients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | also, 0, 0, rights);

        NamedPipeServerStream first;
        try { first = Open(PipeOptions.FirstPipeInstance); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }

        async Task Listen(NamedPipeServerStream pipe)
        {
            await using (pipe)
            {
                while (true)
                {
                    await pipe.WaitForConnectionAsync(stop);
                    try { await Talk(pipe, stop); }
                    catch (IOException) { } // the program went away
                    pipe.Disconnect();
                }
            }
        }
        await Task.WhenAll(Enumerable.Range(0, Clients).Select(i => i == 0 ? first : Open(PipeOptions.None)).ToList().Select(p => Task.Run(() => Listen(p), stop)));
    }

    private async Task Talk(NamedPipeServerStream pipe, CancellationToken stop)
    {
        var letter = new byte[1];
        while (await pipe.ReadAsync(letter, stop) == 1 && letter[0] is (byte)'a' or (byte)'c')
            await pipe.WriteAsync(Answer(letter[0] == 'c'), stop);
    }

    internal byte[] Answer(bool processorOnly)
    {
        lock (gate)
        {
            asked = clock();
            if (last.TryGetValue(processorOnly, out var before) && asked - before.At < Fresh) return before.Line;
            var line = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(read(processorOnly), Json) + "\n");
            last[processorOnly] = (asked, line);
            return line;
        }
    }
}
