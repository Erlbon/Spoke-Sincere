using System.Security.Principal;

namespace Sincere.Engine;

/// <summary>The whole check of this PC. It only reads.</summary>
public static class HealthCheck
{
    public static bool IsElevated()
    {
        using var me = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <param name="sensors">Reads the sensors (ReadSensors, or an open SensorReader's Read), or null to leave them out.</param>
    public static CheckReport Run(TimeWindow window, Func<IReadOnlyList<SensorReading>>? sensors)
    {
        var notes = new List<string>();
        var unread = new List<string>();
        var elevated = IsElevated();

        // Each part on its own: one that fails becomes a note, and the others still come out.
        IReadOnlyList<T> Part<T>(string what, Func<IReadOnlyList<T>> read)
        {
            try { return read(); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                unread.Add(what);
                notes.Add($"Could not read {what}: {EventGrouper.OneLine(e.Message)}");
                return [];
            }
        }

        var events = Part("the event log", () => EventGrouper.Group(EventReader.Read(window)));
        DateTime? logStart = null;
        try { logStart = EventReader.OldestEvent(); } catch (Exception e) when (e is not OutOfMemoryException) { }
        if (logStart > window.From)
            notes.Add($"The System log only goes back to {logStart:yyyy-MM-dd HH:mm}; earlier events are gone.");

        var dumps = Part("crash dumps", () => DumpReader.Read(Environment.GetFolderPath(Environment.SpecialFolder.Windows), window));

        var disks = Part("the disks", () => DiskReader.Read());
        if (disks.Any(d => !d.CountersRead))
            notes.Add(elevated
                ? "Some disks give no counters (temperature, wear, errors, hours)."
                : "Disk temperature, wear, errors and hours need an administrator window.");

        var readings = sensors is not null ? Part("the sensors", sensors) : [];
        if (sensors is not null) notes.AddRange(SensorNotes(elevated));

        return new CheckReport
        {
            Machine = Environment.MachineName,
            Windows = Environment.OSVersion.Version.ToString(),
            TakenAt = DateTime.Now,
            LastBoot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64),
            Elevated = elevated,
            Window = window,
            LogStartsAt = logStart,
            Events = events,
            Dumps = dumps,
            Disks = disks,
            Cards = PciLinks.Cards(),
            Sensors = readings,
            Notes = notes,
            Unread = unread,
        };
    }

    /// <summary>Why sensors may be missing.</summary>
    public static IEnumerable<string> SensorNotes(bool elevated)
    {
        if (!elevated) yield return "Most sensors need an administrator window.";
        if (SensorReader.DriverVersion() is null)
            yield return "The PawnIO driver is not installed, so most processor and mainboard sensors are missing. It comes from pawnio.eu.";
    }

    /// <summary>All sensors, once. Not while another SensorReader is open: the library shares its driver between them.</summary>
    public static IReadOnlyList<SensorReading> ReadSensors()
    {
        using var reader = new SensorReader();
        reader.Read();
        Thread.Sleep(1000); // loads, clocks and powers are measured between two readings
        return reader.Read();
    }
}
