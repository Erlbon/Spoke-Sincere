using Sincere.Cli;
using Sincere.Engine;

namespace Sincere.Tests;

public class CommandLineTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0);

    private static Options Parse(params string[] args) => CommandLine.Parse(args, Now);

    [Fact]
    public void The_window_is_seven_days_unless_told() =>
        Assert.Equal(new TimeWindow(Now.AddDays(-7), Now), Parse("check").Window);

    [Fact]
    public void Hours_days_and_since_set_the_window()
    {
        Assert.Equal(Now.AddHours(-12), Parse("check", "--hours", "12").Window.From);
        Assert.Equal(Now.AddDays(-1.5), Parse("check", "--days", "1,5").Window.From);
        Assert.Equal(new TimeWindow(new(2026, 12, 1, 18, 0, 0), new(2026, 12, 2)),
            Parse("check", "--since", "2026-12-01 18:00", "--until", "2026-12-02").Window);
    }

    [Theory]
    [InlineData("chekc")]
    [InlineData("check", "--dayz", "3")]
    [InlineData("check", "--days")]
    [InlineData("check", "--days", "-3")]
    [InlineData("check", "--days", "abc")]
    [InlineData("check", "--days", "99999999")]
    [InlineData("check", "--days", "1", "--hours", "1")]
    [InlineData("check", "--since", "01/02/2026")]
    [InlineData("check", "--since", "2026-12-11")]
    [InlineData("check", "stray")]
    [InlineData("compare", "one.json")]
    [InlineData("sensors", "--for", "3")]
    [InlineData("sensors", "--every", "0")]
    [InlineData("sensors", "--kinds", "smell")]
    public void Mistakes_are_refused(params string[] args) => Assert.Throws<UsageException>(() => Parse(args));

    [Fact]
    public void Sensor_options()
    {
        var o = Parse("sensors", "--log", "a.csv", "--every", "0.5", "--for", "30", "--kinds", "temperature, FAN");
        Assert.Equal((TimeSpan.FromSeconds(0.5), TimeSpan.FromMinutes(30)), (o.Every, o.For!.Value));
        Assert.Equal(["Temperature", "Fan"], o.Kinds);
    }
}

public class OutputTests
{
    private static readonly EventGroup Resets = new() { Source = "stornvme", Id = 129, Category = EventCategory.Storage, Count = 12, Level = "Warning" };

    [Fact]
    public void A_report_that_could_not_read_says_so_and_never_none()
    {
        var text = ReportText.Report(Samples.Report("ERBO2") with { Unread = ["the event log", "crash dumps", "the disks"] });
        Assert.Equal(3, text.Split("could not be read").Length - 1);
        Assert.DoesNotContain("none", text);
    }

    [Fact]
    public void Compare_puts_each_kind_of_event_side_by_side()
    {
        var text = ReportText.Compare([Samples.Report("ERBO3B"), Samples.Report("ERBO2") with { Events = [Resets] }]);
        Assert.Matches(@"(?m)^  stornvme 129\s+none\s+12\s*$", text);
        Assert.Matches(@"(?m)^Disk errors\s+none\s+12\s*$", text);
        Assert.DoesNotContain("windows differ", text);
    }

    [Fact]
    public void Compare_says_when_the_windows_differ() =>
        Assert.Contains("windows differ", ReportText.Compare([Samples.Report("A", 24), Samples.Report("B", 168)]));

    [Fact]
    public void Compare_knows_a_disk_that_was_moved()
    {
        DiskHealth fury = new() { Number = "0", Model = "FURY Renegade", Serial = "S1", Health = "Healthy" };
        var text = ReportText.Compare([Samples.Report("ERBO2") with { Disks = [fury] }, Samples.Report("ERBO3B") with { Disks = [fury with { Number = "3" }] }]);
        Assert.Contains("FURY Renegade  (the same disk in ERBO2 and ERBO3B)", text);
    }

    [Fact]
    public void Compare_leaves_a_drives_own_limits_out_of_the_hottest()
    {
        SensorReading Temperature(string name, double value) => new(name, "SSD", "Storage", name, "Temperature", value);
        var text = ReportText.Compare([Samples.Report("A") with { Sensors = [Temperature("Temperature", 45), Temperature("Critical Temperature", 89)] }, Samples.Report("B")]);
        Assert.Matches(@"Hottest disk\s+45\.0 C\s+-", text);
    }
}

public class ExitCodeTests
{
    [Fact]
    public void Findings_win_over_an_unread_part_and_an_unread_part_is_not_clean()
    {
        var clean = Samples.Report("A");
        var disk = new DiskHealth { Model = "X", Health = "Warning" };
        Assert.Equal(0, CommandLine.ExitCode(clean));
        Assert.Equal(10, CommandLine.ExitCode(clean with { Unread = ["the disks"] }));
        Assert.Equal(1, CommandLine.ExitCode(clean with { Disks = [disk] }));
        Assert.Equal(1, CommandLine.ExitCode(clean with { Disks = [disk], Unread = ["the disks"] }));
    }

    [Fact]
    public void A_part_that_throws_becomes_a_note_and_the_rest_still_comes_out()
    {
        var report = HealthCheck.Run(new(DateTime.Now.AddHours(-1), DateTime.Now), () => throw new InvalidOperationException("no driver"));
        Assert.Contains("the sensors", report.Unread);
        Assert.Contains(report.Notes, n => n.Contains("Could not read the sensors: no driver"));
        Assert.Equal(Environment.MachineName, report.Machine);
    }
}

public class DiskTextTests
{
    // ERBO3B, 10 Dec 2026: the Samsung tells Windows 0 degrees, and only Windows knows the Intel's 60.
    [Fact]
    public void A_disk_that_gives_no_temperature_is_not_zero_degrees()
    {
        Assert.Equal("wear 0 %", ReportText.Counters(new() { CountersRead = true, TemperatureC = 0, WearPercent = 0 }));
        Assert.Equal("60 C", ReportText.Counters(new() { CountersRead = true, TemperatureC = 60 }));
    }

    [Fact]
    public void The_hottest_disk_counts_windows_own_temperature() =>
        Assert.Matches(@"Hottest disk\s+60\.0 C\s+-", ReportText.Compare([Samples.Report("A") with { Disks = [new() { Model = "X", Health = "Healthy", TemperatureC = 60 }] }, Samples.Report("B")]));
}

public class SensorLogTests
{
    [Fact]
    public void One_line_per_reading_under_fixed_columns()
    {
        var path = Path.Combine(Path.GetTempPath(), $"sincere-{Guid.NewGuid():N}.csv");
        try
        {
            SensorReading a = new("a", "SSD, 1", "Storage", "Temperature", "Temperature", 40.5), b = new("b", "CPU", "Cpu", "Core", "Temperature", 60);
            using (var log = new SensorLog(path, [a, b]))
            {
                log.Write(new(2026, 12, 10, 12, 0, 0), [b, a]);
                log.Write(new(2026, 12, 10, 12, 0, 2), [a with { Value = 41 }]); // a disk that dropped out leaves a gap
            }
            Assert.Equal(["Time,\"SSD, 1: Temperature (Temperature)\",CPU: Core (Temperature)", "2026-12-10 12:00:00,40.5,60", "2026-12-10 12:00:02,41,"],
                File.ReadAllLines(path));
            Assert.Throws<IOException>(() => new SensorLog(path, [a]));
        }
        finally { File.Delete(path); }
    }
}
