using System.Buffers.Binary;
using System.Diagnostics.Eventing.Reader;
using System.Text;
using System.Text.Json;
using Sincere.Engine;

namespace Sincere.Tests;

public class EventRuleTests
{
    [Theory]
    [InlineData("EventLog", 6008, 2, EventCategory.Shutdown)]
    [InlineData("Microsoft-Windows-Kernel-Power", 41, 1, EventCategory.Shutdown)]
    [InlineData("Microsoft-Windows-WER-SystemErrorReporting", 1001, 2, EventCategory.Bugcheck)]
    [InlineData("Microsoft-Windows-WHEA-Logger", 17, 3, EventCategory.Whea)]
    [InlineData("Microsoft-Windows-WHEA-Logger", 18, 2, EventCategory.Whea)]
    [InlineData("disk", 7, 2, EventCategory.Storage)]
    [InlineData("Disk", 51, 3, EventCategory.Storage)]
    [InlineData("disk", 153, 3, EventCategory.Storage)]
    [InlineData("stornvme", 129, 3, EventCategory.Storage)]
    [InlineData("storahci", 129, 3, EventCategory.Storage)]
    [InlineData("iaStorVD", 129, 3, EventCategory.Storage)]
    [InlineData("Ntfs", 55, 2, EventCategory.FileSystem)]
    [InlineData("Microsoft-Windows-Ntfs", 98, 3, EventCategory.FileSystem)]
    [InlineData("Microsoft-Windows-Ntfs", 140, 3, EventCategory.FileSystem)]
    public void Finds_hardware_events(string source, int id, int level, EventCategory category) =>
        Assert.Equal(category, EventRules.Find(source, id, level)?.Category);

    // All seen on a healthy PC (ERBO3B, 10 Dec 2026).
    [Theory]
    [InlineData("Microsoft-Windows-Kernel-Processor-Power", 55, 4)]
    [InlineData("Microsoft-Windows-Hyper-V-Hypervisor", 129, 4)]
    [InlineData("Microsoft-Windows-Kernel-Boot", 153, 4)]
    [InlineData("Microsoft-Windows-Ntfs", 98, 4)]
    [InlineData("Microsoft-Windows-WHEA-Logger", 5, 4)]
    public void Leaves_out_harmless_events_with_the_same_id(string source, int id, int level) =>
        Assert.Null(EventRules.Find(source, id, level));

    [Fact]
    public void Windows_accepts_every_query()
    {
        var window = new TimeWindow(DateTime.Now.AddMinutes(-1), DateTime.Now);
        foreach (var rule in EventRules.All)
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, EventReader.Query(rule, window)));
            reader.ReadEvent()?.Dispose();
        }
    }

    [Theory]
    [InlineData("0", "no stop code (power cut, freeze or reset)")]
    [InlineData("292", "stop code 0x124 WHEA_UNCORRECTABLE_ERROR")]
    public void Kernel_power_41_gives_the_stop_code(string first, string expected) =>
        Assert.Equal([expected], EventRules.Details(Raw("Microsoft-Windows-Kernel-Power", 41, first), EventCategory.Shutdown));

    [Fact]
    public void A_blue_screen_gives_its_stop_code() =>
        Assert.Equal(["stop code 0x7A KERNEL_DATA_INPAGE_ERROR"],
            EventRules.Details(Raw("BugCheck", 1001, "0x0000007a (0xffff, 0x1, 0x2, 0x3)", @"C:\Windows\MEMORY.DMP"), EventCategory.Bugcheck));

    [Theory]
    [InlineData(@"\Device\Harddisk1\DR1", @"\Device\Harddisk1\DR1")]
    [InlineData(@"\Device\RaidPort2", @"\Device\RaidPort2")]
    [InlineData("C:", "C:")]
    public void A_disk_event_gives_its_device(string data, string expected) =>
        Assert.Equal([expected], EventRules.Details(Raw("disk", 7, data), EventCategory.Storage));

    [Fact]
    public void Whea_finds_the_device_in_the_text()
    {
        var e = new RawEvent(DateTime.Now, "Microsoft-Windows-WHEA-Logger", 17, 3, ["4"],
            () => "A corrected hardware error has occurred.\r\nPrimary Device Name:PCI\\VEN_1022&DEV_1634&SUBSYS_0&REV_00\r\n");
        Assert.Equal([@"PCI\VEN_1022&DEV_1634&SUBSYS_0&REV_00"], EventRules.Details(e, EventCategory.Whea));
    }

    private static RawEvent Raw(string source, int id, params string[] data) => new(DateTime.Now, source, id, 2, data, () => "");
}

public class GroupTests
{
    private static readonly DateTime Noon = new(2026, 12, 10, 12, 0, 0);

    private static RawEvent Reset(int minute, string device, int level = 3) =>
        new(Noon.AddMinutes(minute), "stornvme", 129, level, [device], () => $"Reset\r\n of {device}");

    [Fact]
    public void Groups_by_source_and_id_with_first_last_and_count()
    {
        var groups = EventGrouper.Group([Reset(5, @"\Device\RaidPort1"), Reset(0, @"\Device\RaidPort1"), Reset(9, @"\Device\RaidPort2"),
            new(Noon, "EventLog", 6008, 2, [], () => "Unexpected")]);

        Assert.Equal([EventCategory.Shutdown, EventCategory.Storage], groups.Select(g => g.Category));
        var resets = groups[1];
        Assert.Equal(3, resets.Count);
        Assert.Equal(Noon, resets.First);
        Assert.Equal(Noon.AddMinutes(9), resets.Last);
        Assert.Equal(2, resets.Details[@"\Device\RaidPort1"]);
        Assert.Equal(@"Reset of \Device\RaidPort2", resets.LastMessage);
        Assert.Equal("Warning", resets.Level);
    }

    [Fact]
    public void Harmless_events_are_dropped() =>
        Assert.Empty(EventGrouper.Group([new(Noon, "Microsoft-Windows-Kernel-Boot", 153, 4, [], () => "")]));
}

public class DumpTests
{
    private static byte[] Header(string signature, int at, uint code)
    {
        var header = new byte[0x60];
        Encoding.ASCII.GetBytes(signature).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(at), code);
        return header;
    }

    [Theory]
    [InlineData("PAGEDU64", 0x38)]
    [InlineData("PAGEDUMP", 0x28)]
    public void Reads_the_stop_code(string signature, int at) =>
        Assert.Equal(0x124u, DumpReader.StopCode(Header(signature, at, 0x124)));

    [Fact]
    public void Anything_else_is_not_a_dump()
    {
        Assert.Null(DumpReader.StopCode(Header("MDMP....", 0x38, 1)));
        Assert.Null(DumpReader.StopCode(new byte[10]));
    }

    [Fact]
    public void Lists_only_dumps_in_the_window_and_keeps_unreadable_ones()
    {
        var windows = Directory.CreateTempSubdirectory("sincere-test");
        try
        {
            var dumps = windows.CreateSubdirectory("Minidump");
            void Put(string name, byte[] bytes, int daysAgo)
            {
                var path = Path.Combine(dumps.FullName, name);
                File.WriteAllBytes(path, bytes);
                File.SetLastWriteTime(path, DateTime.Now.AddDays(-daysAgo));
            }
            Put("old.dmp", Header("PAGEDU64", 0x38, 0x1A), 30);
            Put("new.dmp", Header("PAGEDU64", 0x38, 0x7A), 1);
            Put("short.dmp", [1, 2, 3], 2);

            var found = DumpReader.Read(windows.FullName, new(DateTime.Now.AddDays(-7), DateTime.Now));
            Assert.Equal(["short.dmp", "new.dmp"], found.Select(d => d.File));
            Assert.Null(found[0].Code);
            Assert.Equal("KERNEL_DATA_INPAGE_ERROR", found[1].Name);
        }
        finally { windows.Delete(recursive: true); }
    }

    [Fact]
    public void No_dump_folder_means_no_dumps()
    {
        var windows = Directory.CreateTempSubdirectory("sincere-test");
        try { Assert.Empty(DumpReader.Read(windows.FullName, new(DateTime.MinValue, DateTime.MaxValue))); }
        finally { windows.Delete(); }
    }
}

public class DiskTests
{
    [Fact]
    public void Reads_disks_in_number_order_with_and_without_counters()
    {
        var disks = DiskReader.Parse("""
            [{"Number":"10","Model":"B","Health":"Healthy","CountersRead":false,"CountersError":"Access denied","TemperatureC":null},
             {"Number":"2","Model":"A","Health":"Healthy","CountersRead":true,"TemperatureC":41,"WearPercent":3,"PowerOnHours":1200,"ReadErrorsUncorrected":0}]
            """);
        Assert.Equal(["2", "10"], disks.Select(d => d.Number));
        Assert.Equal(41, disks[0].TemperatureC);
        Assert.Null(disks[1].TemperatureC);
        Assert.All(disks, d => Assert.False(d.IsConcern));
    }

    [Theory]
    [InlineData("Healthy", 0, false)]
    [InlineData("Healthy", 1, true)]
    [InlineData("Warning", 0, true)]
    [InlineData("Unhealthy", 0, true)]
    public void A_sick_disk_is_a_concern(string health, int uncorrected, bool concern) =>
        Assert.Equal(concern, new DiskHealth { Health = health, ReadErrorsUncorrected = uncorrected }.IsConcern);
}

public class SensorTests
{
    [Theory]
    [InlineData("      ", "Storage /nvme/1")]
    [InlineData(null, "Storage /nvme/1")]
    [InlineData("Samsung SSD 840 EVO  ", "Samsung SSD 840 EVO")]
    public void A_drive_without_a_name_still_gets_one(string? given, string name) =>
        Assert.Equal(name, SensorReader.NameOf(given, "Storage", "/nvme/1"));


    [Theory]
    [InlineData("Cpu", "Temperature", 0, false, false)]
    [InlineData("Cpu", "Voltage", 1.55, false, false)]
    [InlineData("Cpu", "Load", 12, false, true)]
    [InlineData("Cpu", "Voltage", 1.35, true, true)]
    [InlineData("Cpu", "Temperature", 61, true, true)]
    [InlineData("Cpu", "Temperature", 0, true, false)]
    [InlineData("Cpu", "Clock", 0, true, false)]
    [InlineData("Cpu", "Power", 0, true, false)]
    [InlineData("GpuNvidia", "Power", 0, true, true)]
    [InlineData("GpuNvidia", "Temperature", 37, false, true)]
    public void Made_up_values_are_left_out(string hardware, string kind, double value, bool driver, bool real) =>
        Assert.Equal(real, SensorReader.IsReal(new("id", "x", hardware, "x", kind, value), driver));
}

public class HistoryTests
{
    private static readonly DateTime Noon = new(2026, 12, 10, 12, 0, 0);

    private static SensorReading Reading(string id, double? value) => new(id, "SSD", "Storage", id, "Temperature", value);

    [Fact]
    public void Keeps_the_lowest_and_highest_and_shows_a_lost_sensor_as_a_gap()
    {
        var history = new SensorHistory(TimeSpan.FromHours(1));
        history.Add(Noon, [Reading("a", 40), Reading("b", 50)]);
        history.Add(Noon.AddSeconds(2), [Reading("a", 35)]);
        history.Add(Noon.AddSeconds(4), [Reading("a", 45), Reading("b", 52)]);
        Assert.Equal((35, 45), (history.Tracks[0].Min, history.Tracks[0].Max));
        Assert.Equal([50, null, 52], history.Tracks[1].Samples.Select(s => s.Value));
        Assert.Equal(50, history.Tracks[1].Min);
    }

    [Fact]
    public void Forgets_old_samples_but_not_the_highest()
    {
        var history = new SensorHistory(TimeSpan.FromMinutes(1));
        history.Add(Noon, [Reading("a", 99)]);
        for (var i = 1; i < 1000; i++) history.Add(Noon.AddSeconds(i), [Reading("a", 40)]);
        Assert.InRange(history.Tracks[0].Samples.Count, 60, 200);
        Assert.Equal(99, history.Tracks[0].Max);
    }

    [Theory]
    [InlineData(25, 60)]
    [InlineData(1.02, 1.05)]
    [InlineData(40, 40)]
    [InlineData(0, 0)]
    [InlineData(-12, 3400)]
    public void The_scale_holds_every_value_in_a_few_steps(double low, double high)
    {
        var (from, to, step) = GraphScale.Nice(low, high);
        Assert.True(from <= low && to >= high && to > from);
        Assert.InRange((to - from) / step, 1, 8);
    }
}

public class ReportFileTests
{
    [Fact]
    public void A_report_survives_the_file()
    {
        var report = Samples.Report("ERBO2") with
        {
            Events = [new() { Source = "disk", Id = 7, Category = EventCategory.Storage, Count = 4, Details = new Dictionary<string, int> { [@"\Device\Harddisk1\DR1"] = 4 } }],
            Dumps = [new("a.dmp", new(2026, 12, 9), 0x7A, "KERNEL_DATA_INPAGE_ERROR", "")],
            Disks = [new() { Model = "FURY", Health = "Warning", TemperatureC = 44 }],
            Sensors = [new("/cpu/0", "Ryzen", "Cpu", "Core", "Temperature", 61.5)],
        };
        var back = ReportFile.FromJson(ReportFile.ToJson(report));
        Assert.Equal(ReportFile.ToJson(report), ReportFile.ToJson(back));
        Assert.Equal(4, back.Count(EventCategory.Storage));
        Assert.Equal(4, back.Events[0].Details[@"\Device\Harddisk1\DR1"]);
        Assert.True(back.HasFindings);
    }

    [Fact]
    public void A_newer_file_is_refused() =>
        Assert.Throws<JsonException>(() => ReportFile.FromJson(ReportFile.ToJson(Samples.Report("X") with { Schema = 99 })));
}

public class SaveTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("sincere-test").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    [Fact]
    public void A_saved_check_replaces_an_older_one_and_leaves_nothing_else()
    {
        var path = Path.Combine(dir, "pc.json");
        ReportFile.Save(path, Samples.Report("OLD"));
        ReportFile.Save(path, Samples.Report("NEW"));
        Assert.Equal("NEW", ReportFile.FromJson(File.ReadAllText(path)).Machine);
        Assert.Equal([path], Directory.GetFiles(dir));
    }

    [Fact]
    public void A_text_replaces_an_older_one_and_leaves_nothing_else()
    {
        var path = Path.Combine(dir, "hardware.txt");
        ReportFile.SaveText(path, "a longer old report");
        ReportFile.SaveText(path, "blåbær");
        Assert.Equal("blåbær", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(dir));
    }

    [Fact]
    public void A_text_that_cannot_be_saved_leaves_the_older_one()
    {
        // Another program holds the file, so Windows does not replace it. Nothing half-done stays behind.
        var path = Path.Combine(dir, "hardware.txt");
        File.WriteAllText(path, "old");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            if (OperatingSystem.IsWindows()) Assert.ThrowsAny<Exception>(() => ReportFile.SaveText(path, "new"));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(dir));
    }

    [Fact]
    public void A_check_that_cannot_be_saved_leaves_the_older_one()
    {
        var path = Path.Combine(dir, "pc.json");
        File.WriteAllText(path, "old");
        // A number that JSON cannot hold: the save fails on the way.
        var bad = Samples.Report("NEW") with { Sensors = [new("1", "CPU", "Cpu", "Core", "Temperature", double.NaN)] };
        Assert.ThrowsAny<Exception>(() => ReportFile.Save(path, bad));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(dir));
    }
}

internal static class Samples
{
    public static CheckReport Report(string machine, double hours = 168) => new()
    {
        Machine = machine,
        TakenAt = new(2026, 12, 10, 12, 0, 0),
        Window = new(new DateTime(2026, 12, 10, 12, 0, 0).AddHours(-hours), new(2026, 12, 10, 12, 0, 0)),
    };
}
