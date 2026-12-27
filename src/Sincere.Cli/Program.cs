using System.Text;
using System.Text.Json;
using Sincere.Cli;
using Sincere.Engine;

Console.OutputEncoding = Encoding.UTF8;
try
{
    var options = CommandLine.Parse(args, DateTime.Now);
    return options.Command switch
    {
        "check" => Check(options),
        "compare" => Compare(options),
        "sensors" => Sensors(options),
        "serve" => Serve(options),
        _ => Help(),
    };
}
catch (UsageException e)
{
    Console.Error.WriteLine(e.Message + " Type 'sincere help' for the commands.");
    return 2;
}
catch (Exception e) when (e is not OutOfMemoryException)
{
    Console.Error.WriteLine(e.Message);
    return 10;
}

static int Help()
{
    Console.WriteLine(CommandLine.Help);
    return 0;
}

static int Check(Options options)
{
    var report = HealthCheck.Run(options.Window, options.NoSensors ? null : HealthCheck.ReadSensors);
    Console.Write(ReportText.Report(report));
    if (options.JsonFile is { } path)
    {
        ReportFile.Save(path, report);
        Console.WriteLine();
        Console.WriteLine("Saved: " + Path.GetFullPath(path));
    }
    return CommandLine.ExitCode(report);
}

static int Compare(Options options)
{
    var reports = options.Files.Select(f =>
    {
        try { return ReportFile.FromJson(File.ReadAllText(f)); }
        catch (JsonException e) { throw new JsonException($"{f} is not a saved check: {e.Message}"); }
    }).ToList();
    Console.Write(ReportText.Compare(reports));
    return 0;
}

static int Serve(Options options)
{
    if (options.Install) SensorTask.Install(Environment.ProcessPath!);
    else if (options.Remove) SensorTask.Remove();
    else SensorService.Run(TimeSpan.FromSeconds(90));
    return 0;
}

static int Sensors(Options options)
{
    var wanted = options.Kinds;
    IReadOnlyList<SensorReading> Pick(IReadOnlyList<SensorReading> all) => wanted.Count == 0 ? all : all.Where(s => wanted.Contains(s.Kind)).ToList();

    foreach (var n in HealthCheck.SensorNotes(HealthCheck.IsElevated())) Console.WriteLine("Note: " + n);
    using var reader = new SensorReader();
    reader.Read();
    Thread.Sleep(1000); // loads, clocks and powers are measured between two readings
    var first = Pick(reader.Read());
    if (options.LogFile is not { } path)
    {
        Console.Write(ReportText.Sensors(first));
        return 0;
    }

    using var log = new SensorLog(path, first);
    log.Write(DateTime.Now, first);
    using var stop = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
    if (options.For is { } time) stop.CancelAfter(time);
    Console.WriteLine($"Writing {first.Count} sensors to {Path.GetFullPath(path)} every {options.Every.TotalSeconds:0.#} seconds. Ctrl+C stops.");
    var lines = 1;
    while (!stop.Token.WaitHandle.WaitOne(options.Every))
    {
        log.Write(DateTime.Now, Pick(reader.Read()));
        lines++;
    }
    Console.WriteLine($"Stopped after {lines} lines.");
    return 0;
}
