using System.Management;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace Sincere.Engine;

/// <summary>
/// Live sensors through LibreHardwareMonitorLib, as Ianitor's Sensors tool. Without administrator rights and the PawnIO
/// driver only part of the readings come; Sincere never installs the driver by itself.
/// </summary>
public sealed class SensorReader : IDisposable
{
    /// <summary>The kinds shown, in this order (Ianitor, decision 200). Amounts of data and speeds are left out, but for a graphics card's memory.</summary>
    private static readonly SensorType[] Shown =
    [
        SensorType.Temperature, SensorType.Fan, SensorType.Voltage, SensorType.Current, SensorType.Power,
        SensorType.Clock, SensorType.Load, SensorType.Control, SensorType.Level,
    ];

    private static readonly string[] CardMemory = ["GPU Memory Used", "GPU Memory Total", "D3D Dedicated Memory Used", "D3D Dedicated Memory Total"];

    private readonly Computer computer = new()
    {
        IsCpuEnabled = true,
        IsMotherboardEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true,
        IsStorageEnabled = true,
    };

    private readonly bool driver = DriverVersion() is not null && HealthCheck.IsElevated();

    public SensorReader() => computer.Open();

    /// <summary>The names of the kinds shown, for a command line to check against.</summary>
    public static IReadOnlyList<string> Kinds { get; } = Shown.Select(s => s.ToString()).ToList();

    /// <summary>The installed PawnIO driver's version, or null.</summary>
    public static string? DriverVersion()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
        return key?.GetValue("DisplayVersion") as string;
    }

    /// <param name="processorOnly">Leaves the other parts alone, so that a disk at rest is not asked.</param>
    public IReadOnlyList<SensorReading> Read(bool processorOnly = false)
    {
        var found = new List<SensorReading>();
        foreach (var hardware in computer.Hardware)
            if (!processorOnly || hardware.HardwareType == HardwareType.Cpu) Add(hardware, "", found);
        return found.Where(s => IsReal(s, driver)).ToList();
    }

    internal static bool HasProcessorTemperature(IEnumerable<SensorReading> readings) =>
        readings.Any(s => s.HardwareKind == nameof(HardwareType.Cpu) && s.Kind == nameof(SensorType.Temperature) && s.Value is not null);

    /// <summary>
    /// The temperatures Windows itself gives, without a driver or administrator rights (Ianitor's thermal zones). A zone is a
    /// place in the PC, seldom the processor, and many PCs have none.
    /// </summary>
    public static IReadOnlyList<SensorReading> ThermalZones()
    {
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            using var zones = search.Get();
            return zones.Cast<ManagementObject>()
                .Select(z => (Name: (string)z["Name"], Celsius: Convert.ToDouble(z["Temperature"]) - 273))
                .Where(z => z.Celsius is > 0 and < 150)
                .Select(z => new SensorReading("/zone/" + z.Name, "Windows", "ThermalZone", "Thermal zone " + z.Name.Replace(@"\_TZ.", ""), nameof(SensorType.Temperature), z.Celsius))
                .ToList();
        }
        catch (ManagementException) { return []; } // Windows has no such counter on this PC
    }

    /// <summary>
    /// Without the driver the library still lists the processor's sensors, with made-up values: 0 degrees, 0 watts and
    /// a steady 1.55 volts. Only the loads, which come from Windows, are true then. A temperature of exactly 0 is never real,
    /// nor is a processor without a clock or without power, as in a virtual machine.
    /// </summary>
    internal static bool IsReal(SensorReading s, bool driver) =>
        (driver || s.HardwareKind != nameof(HardwareType.Cpu) || s.Kind == nameof(SensorType.Load))
        && !(s.Value == 0 && (s.Kind == nameof(SensorType.Temperature)
            || s.HardwareKind == nameof(HardwareType.Cpu) && s.Kind is nameof(SensorType.Clock) or nameof(SensorType.Power)));

    /// <summary>Some drives give only spaces for a name.</summary>
    internal static string NameOf(string? given, string kind, string id) => string.IsNullOrWhiteSpace(given) ? $"{kind} {id}" : given.Trim();

    private static void Add(IHardware hardware, string parent, List<SensorReading> found)
    {
        var own = NameOf(hardware.Name, hardware.HardwareType.ToString(), hardware.Identifier.ToString());
        var name = parent.Length > 0 ? $"{parent} - {own}" : own;
        // One part that fails must not cost the others, nor leave its old readings standing as new ones.
        var fresh = true;
        try { hardware.Update(); } catch (Exception e) when (e is not OutOfMemoryException) { fresh = false; }
        found.AddRange(hardware.Sensors
            .Where(s => Shown.Contains(s.SensorType) || (s.SensorType == SensorType.SmallData && CardMemory.Contains(s.Name)))
            .OrderBy(s => Shown.Contains(s.SensorType) ? Array.IndexOf(Shown, s.SensorType) : Shown.Length).ThenBy(s => s.Index)
            .Select(s => new SensorReading(s.Identifier.ToString(), name, hardware.HardwareType.ToString(), s.Name,
                s.SensorType.ToString(), fresh && s.Value is { } v && float.IsFinite(v) ? Math.Round(v, 3) : null)));
        foreach (var sub in hardware.SubHardware) Add(sub, own, found);
    }

    public void Dispose() => computer.Close();
}
