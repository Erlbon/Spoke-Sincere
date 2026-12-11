namespace Sincere.Engine;

/// <summary>What a hardware event is about. The order is the order in reports.</summary>
public enum EventCategory { Shutdown, Bugcheck, Whea, Storage, FileSystem }

/// <summary>A time window in local time.</summary>
public sealed record TimeWindow(DateTime From, DateTime To)
{
    public double Hours => (To - From).TotalHours;
}

/// <summary>One check of one PC. This is the JSON file that <c>sincere compare</c> reads.</summary>
public sealed record CheckReport
{
    public const int CurrentSchema = 1;

    public int Schema { get; init; } = CurrentSchema;
    public required string Machine { get; init; }
    public string Windows { get; init; } = "";
    public DateTime TakenAt { get; init; }
    public DateTime LastBoot { get; init; }
    public bool Elevated { get; init; }
    public required TimeWindow Window { get; init; }

    /// <summary>The oldest event still in the System log; a window that starts earlier is only partly covered.</summary>
    public DateTime? LogStartsAt { get; init; }

    public IReadOnlyList<EventGroup> Events { get; init; } = [];
    public IReadOnlyList<CrashDump> Dumps { get; init; } = [];
    public IReadOnlyList<DiskHealth> Disks { get; init; } = [];
    public IReadOnlyList<CardLink> Cards { get; init; } = [];
    public IReadOnlyList<SensorReading> Sensors { get; init; } = [];

    /// <summary>What the reader should know about this check, in plain words.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Parts that could not be read at all. Their empty lists must not be taken as good news.</summary>
    public IReadOnlyList<string> Unread { get; init; } = [];

    public int Count(EventCategory category) => Events.Where(e => e.Category == category).Sum(e => e.Count);

    /// <summary>Hardware events, crash dumps, or a disk that is not well.</summary>
    public bool HasFindings => Events.Count > 0 || Dumps.Count > 0 || Disks.Any(d => d.IsConcern);
}

/// <summary>The same event, one or more times.</summary>
public sealed record EventGroup
{
    public EventCategory Category { get; init; }
    public required string Source { get; init; }
    public int Id { get; init; }
    public string Level { get; init; } = "";
    public int Count { get; init; }
    public DateTime First { get; init; }
    public DateTime Last { get; init; }
    public string Meaning { get; init; } = "";

    /// <summary>What the events name (a disk, a PCI device, a stop code), and how many times.</summary>
    public IReadOnlyDictionary<string, int> Details { get; init; } = new Dictionary<string, int>();

    /// <summary>Windows' own text for the newest one.</summary>
    public string LastMessage { get; init; } = "";
}

/// <summary>A crash dump. Code is null when the file could not be read; Name then says why.</summary>
public sealed record CrashDump(string File, DateTime When, uint? Code, string Name, string Likely);

public sealed record DiskHealth
{
    public string Number { get; init; } = "";
    public string Model { get; init; } = "";
    public string Serial { get; init; } = "";
    public string Firmware { get; init; } = "";
    public string Bus { get; init; } = "";
    public string Media { get; init; } = "";
    public string Location { get; init; } = "";
    public long Size { get; init; }
    public string Health { get; init; } = "";
    public string Status { get; init; } = "";

    /// <summary>False when Windows refused the counters (not administrator) or the drive gives none.</summary>
    public bool CountersRead { get; init; }
    public string CountersError { get; init; } = "";
    public long? TemperatureC { get; init; }
    public long? TemperatureMaxC { get; init; }
    public long? WearPercent { get; init; }
    public long? PowerOnHours { get; init; }
    public long? ReadErrors { get; init; }
    public long? ReadErrorsUncorrected { get; init; }
    public long? WriteErrors { get; init; }
    public long? WriteErrorsUncorrected { get; init; }

    /// <summary>The PCI Express connection of an NVMe disk; null for others, and in checks from before 0.1.0.1.</summary>
    public PciLink? Link { get; init; }

    /// <summary>The latest disk test, when one was run.</summary>
    public DiskTestResult? Test { get; init; }

    /// <summary>A file that Windows shows as a disk.</summary>
    internal bool IsVirtual => Badge == "VHD";

    /// <summary>The kind of disk in one word, as Generalmajor's badges have it.</summary>
    public string Badge => (Bus, Media) switch
    {
        ("NVMe", _) => "NVMe",
        ("USB", _) => "USB",
        ("SD" or "MMC", _) => "SD",
        ("File Backed Virtual" or "File" or "Virtual", _) => "VHD",
        (_, "HDD") => "HDD",
        (_, "SSD") => "SSD",
        _ => "Disk",
    };

    public bool IsConcern =>
        !Health.Equals("Healthy", StringComparison.OrdinalIgnoreCase)
        || ReadErrorsUncorrected > 0 || WriteErrorsUncorrected > 0 || Test is { Failed: true };
}

/// <summary>One sensor, now. Kind is LibreHardwareMonitor's sensor type (Temperature, Fan, Voltage, ...).</summary>
public sealed record SensorReading(string Id, string Hardware, string HardwareKind, string Name, string Kind, double? Value)
{
    /// <summary>A drive's own limit ("Warning Temperature"), not how hot it is.</summary>
    public bool IsLimit => Name.Contains("warning", StringComparison.OrdinalIgnoreCase)
        || Name.Contains("critical", StringComparison.OrdinalIgnoreCase) || Name.Contains("limit", StringComparison.OrdinalIgnoreCase);
}
