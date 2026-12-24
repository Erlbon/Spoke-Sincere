using Sincere.Engine;

namespace Sincere.Tests;

public class HardwareTests
{
    [Theory]
    [InlineData("1.0", null)]
    [InlineData(null, null)]
    [InlineData("ThinkPad T14 Gen 5", "ThinkPad T14 Gen 5")]
    public void A_bare_version_number_is_not_a_model_name(string? version, string? name) => Assert.Equal(name, HardwareReader.Friendly(version));

    [Fact]
    public void Only_the_wanted_firmware_entries_are_counted()
    {
        byte[] table = [17, 4, 0, 0, (byte)'A', 0, 0, 16, 5, 0, 0, 9, 0, 0, 17, 4, 0, 0, 0, 0, 127, 4, 0, 0, 0, 0];
        Assert.Equal(2, Smbios.Count(table, 17));
        Assert.Equal(1, Smbios.Count(table, 16));
        Assert.Equal(0, Smbios.Count([17, 200, 0, 0], 17)); // longer than the table
        Assert.Equal(0, Smbios.Count([17, 0, 0, 0, 0, 0], 17));
    }

    [Theory]
    [InlineData(4, 2, "2 in use. The firmware says 4 slots but lists 2, so the total is not certain.")]
    [InlineData(4, 4, "2 of 4 used")]
    [InlineData(2, 0, "2 of 2 used")]
    public void Slots_the_firmware_does_not_list_are_not_believed(int slots, int listed, string words)
    {
        var stick = new MemoryStick("DIMM 1", 1L << 35, "DDR4", 2133, "DIMM", null, null);
        Assert.Contains(("Slots", words), Hw.Memory(new(1L << 36, [stick, stick], slots, 0, "DDR4", 2133, listed)));
    }

    [Theory]
    [InlineData("Default", RodaTheme.Dark)]
    [InlineData("Ianitor", RodaTheme.Dark)]
    [InlineData("Fade", RodaTheme.Dark)]
    [InlineData("Ianitor Light", RodaTheme.Light)]
    [InlineData("Light", RodaTheme.Light)]
    [InlineData("Glass", RodaTheme.Glass)]
    [InlineData("Metal Light", RodaTheme.MetalLight)]
    [InlineData("metal dark", RodaTheme.MetalDark)]
    public void Every_saved_theme_name_has_its_theme(string saved, RodaTheme theme) =>
        Assert.Equal(theme, RodaThemes.FromSettings($$"""{ "ThemeWhenLight": "Glass", "Theme": "{{saved}}" }"""));

    [Theory]
    [InlineData("", null)]
    [InlineData("{ \"Theme\": \"Gla", null)]
    [InlineData("{}", RodaTheme.Dark)]
    public void Half_written_settings_say_nothing(string json, RodaTheme? theme) => Assert.Equal(theme, RodaThemes.FromSettings(json));

    [Theory]
    [InlineData("ACR", "B276HUL", "Acer B276HUL")]
    [InlineData("ACR", "Acer B276HUL", "Acer B276HUL")]
    [InlineData("DEL", "DELL U2711", "Dell U2711")]
    [InlineData("XYZ", "Wide 34", "XYZ Wide 34")]
    [InlineData("AUO", "", "AU Optronics")]
    [InlineData("", "", null)]
    public void A_screen_is_named_by_maker_and_model(string maker, string model, string? name) => Assert.Equal(name, HardwareReader.ScreenName(maker, model));

    [Theory]
    [InlineData(15, 2022, "Apr 2022")]
    [InlineData(0, 2022, "2022")]
    [InlineData(255, 2022, "2022")]
    [InlineData(53, 2021, "Dec 2021")]
    [InlineData(5, 1990, null)]
    public void A_screens_week_becomes_a_month(int week, int year, string? made) => Assert.Equal(made, Sincere.Engine.Monitor.MadeIn(week, year));

    [Fact]
    public void Colour_and_resolution_come_from_the_screens_own_data()
    {
        var e = new byte[128];
        (e[18], e[19], e[20], e[54], e[56], e[58], e[59], e[61]) = (1, 4, 0xB5, 1, 0x00, 0xA0, 0xA0, 0x50);
        Assert.Equal((10, 2560, 1440), Sincere.Engine.Monitor.FromEdid(e));
        (e[19], e[54]) = (3, 0);
        Assert.Equal((0, 0, 0), Sincere.Engine.Monitor.FromEdid(e));
        Assert.Equal((0, 0, 0), Sincere.Engine.Monitor.FromEdid([1, 2, 3]));
    }

    [Fact]
    public void A_screen_run_below_its_own_resolution_says_so()
    {
        var m = new Sincere.Engine.Monitor("Acer", NativeW: 2560, NativeH: 1440);
        Assert.Null(m.Picture(2560, 1440));
        Assert.Null(m.Picture(1440, 2560)); // turned on its side
        Assert.Equal("made for 2560 x 1440", m.Picture(1920, 1080));
    }

    [Fact]
    public void The_outside_address_is_read_with_its_place()
    {
        Assert.Equal(new Outside("203.0.113.7", "Bergen, Vestland, Norway", "AS1 Example"),
            Outside.Parse("""{ "ip": "203.0.113.7", "city": "Bergen", "region": "Vestland", "country": "NO", "org": "AS1 Example" }"""));
        Assert.Equal(new Outside("203.0.113.7", "Oslo, Norway", null), Outside.Parse("""{ "ip": "203.0.113.7", "city": "Oslo", "region": "Oslo", "country": "NO" }"""));
        Assert.Equal(new Outside("203.0.113.7", null, null), Outside.Parse("""{ "ip": "203.0.113.7", "bogon": true }"""));
    }

    [Theory]
    [InlineData("<html>sign in to this Wi-Fi</html>")]
    [InlineData("[]")]
    [InlineData("{ \"ip\": \"hello\" }")]
    public void Any_other_answer_is_not_believed(string answer) => Assert.Null(Outside.Parse(answer));

    [Fact]
    public void Feedback_names_the_parts_but_nothing_that_is_yours()
    {
        var m = new HardwareModel(DateTime.Now, "Title", [], "Windows 11", null, new(1L << 36, [], 0, 0, "DDR4", 2133), new("JG", "B550", null, null, null, null, "SECRET-BOARD", null, null, null, null, null, null),
            [new("Quadro P2000", null, 0, null, null, null, 0)], [new("Display 1", 2560, 1440, true, new Sincere.Engine.Monitor("Acer", Serial: "SECRET-SCREEN"))],
            [new(new() { Number = "0", Model = "Samsung 840", Bus = "SATA", Size = 1, Health = "Healthy", Serial = "SECRET-DISK" }, "SSD", ["C:"], false)],
            [new("Realtek", "Ethernet", "00:11:22:33:44:55", true, 0, "192.0.2.7")], new());
        var link = Uri.UnescapeDataString(Feedback.Link(Feedback.About(m, false, null)));
        Assert.StartsWith(Feedback.Project + "/issues/new?body=", link);
        Assert.Contains("Quadro P2000", link);
        Assert.Contains("Samsung 840 SATA", link);
        Assert.DoesNotContain("SECRET", link);
        Assert.DoesNotContain("192.0.2", link);
        Assert.DoesNotContain("00:11", link);
        Assert.DoesNotContain(Environment.MachineName, link, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Each_disk_has_its_own_temperature()
    {
        SensorGroup Drive(string name, double now) => new(name, "storage", [new("Temperature", "Temperature", now, now, now), new("Warning Temperature", "Temperature", 80, 80, 80)]);
        var nvme = new DiskHealth { Model = "NVMe INTEL SSDPEKKW256G7" };
        var ssd = new DiskHealth { Model = "Samsung SSD 840 EVO 500GB" };
        SensorGroup[] groups = [Drive("Samsung SSD 840 EVO 500GB", 31), Drive("INTEL SSDPEKKW256G7", 60)];
        Assert.Equal(60, Hw.DiskTemp(nvme, groups));
        Assert.Equal(31, Hw.DiskTemp(ssd, groups));
        Assert.Null(Hw.DiskTemp(ssd, [groups[0], groups[0]]));
        Assert.Equal(40, Hw.DiskTemp(ssd with { TemperatureC = 40 }, []));

        var m = new HardwareModel(DateTime.Now, "Title", [], "Windows 11", null, new(1L << 36, [], 0, 0, "DDR4", 2133), new(null, null, null, null, null, null, null, null, null, null, null, null, null), [], [],
            [new(new() { Model = "Msft Virtual Disk", Bus = "File Backed Virtual", TemperatureC = 1 }, "Virtual disk", [], false), new(ssd, "SSD", ["D:"], false), new(nvme, "NVMe SSD", ["C:"], false)], [], new());
        Assert.Equal([("Temp C:", "60 C"), ("Temp D:", "31 C")], Hw.Bars(m, groups, null, null, [], null, null)["storage"].Select(b => (b.Label, b.Text)));
        Assert.DoesNotContain("Virtual", string.Join(" ", Hw.Summary(m).Select(r => r.Main + r.Sub)));
    }

    [Fact]
    public void The_graphics_memory_is_the_cards_own()
    {
        SensorGroup Card(string name, params (string Name, double Mb)[] data) => new(name, "gpu", [.. data.Select(d => new SensorLine(d.Name, "SmallData", d.Mb, d.Mb, d.Mb))]);
        var big = Card("Quadro", ("GPU Memory Used", 1536), ("GPU Memory Total", 5120));
        var small = Card("Radeon", ("D3D Dedicated Memory Used", 100));
        Assert.Equal((1536.0 * (1 << 20), 5120.0 * (1 << 20)), Hw.CardMemory([small, big], []));
        Assert.Null(Hw.CardMemory([small], []));
        Assert.Equal((100.0 * (1 << 20), 1.0 * (1 << 30)), Hw.CardMemory([small], [new("Radeon", null, 1 << 30, null, null, null, 0)]));
    }

    [Fact]
    public void Fans_and_network_are_bars()
    {
        var m = new HardwareModel(DateTime.Now, "Title", [], "Windows 11", null, new(1L << 36, [], 0, 0, "DDR4", 2133), new(null, null, null, null, null, null, null, null, null, null, null, null, null), [], [], [], [], new());
        SensorGroup[] groups = [new("Board", "board", [new("Fan #2", "Fan", 1500, 0, 1500), new("Fan #3", "Fan", 0, 0, 0)]), new("Card", "gpu", [new("GPU", "Fan", 4000, 0, 4000)])];
        var bars = Hw.Bars(m, groups, null, null, [], null, new(125_000, 12_500, 1_250_000, 12_500));
        Assert.Equal([("Fan #2", 50.0, "1,500 rpm"), ("GPU fan", 100.0, "4,000 rpm")], bars["board"].Select(b => (b.Label, b.Percent!.Value, b.Text)));
        Assert.Equal([("Down", 10.0, "1.0 Mbit/s, max 10 Mbit/s"), ("Up", 10.0, "100 kbit/s, max 100 kbit/s")], bars["network"].Select(b => (b.Label, b.Percent!.Value, b.Text)));
    }

    private sealed class FakeDisk(long size, Func<long, int, int> read) : IDiskSource
    {
        public long Size => size;
        public int Read(Memory<byte> into, long offset) => read(offset, into.Length);
        public void Dispose() { }
    }

    private static DiskTest Tested(long size, Func<long, int, int> read)
    {
        var t = new DiskTest(new() { Number = "1", Size = size }, false, () => new FakeDisk(size, read));
        t.Start();
        Assert.True(t.Finished.Wait(10000));
        return t;
    }

    [Fact]
    public void A_healthy_disk_is_read_to_its_last_byte()
    {
        var last = 0L;
        var size = (9L << 20) + 512;
        var r = Tested(size, (at, n) => { last = at + n; return n; }).Result(null, 0);
        Assert.Equal(size, last);
        Assert.Equal(size, r.BytesRead);
        Assert.True(r.WholeDisk);
        Assert.False(r.Failed);
    }

    [Fact]
    public void One_bad_spot_is_counted_and_the_rest_is_read()
    {
        var r = Tested(16 << 20, (at, n) => at == 4 << 20 ? throw new IOException("bad block", unchecked((int)0x80070017)) : n).Result(null, 1);
        Assert.Equal(1, r.Errors);
        Assert.True(r.WholeDisk);
        Assert.True(r.Failed);
        Assert.Equal(12 << 20, r.BytesRead);
        Assert.Contains("1 read error, ", r.Words);
    }

    [Fact]
    public void A_disk_that_disappears_ends_the_test()
    {
        var r = Tested(40 << 20, (at, n) => at >= 8 << 20 ? throw new IOException("gone", unchecked((int)0x8007048F)) : n).Result(null, null);
        Assert.True(r.Failed);
        Assert.False(r.WholeDisk);
        Assert.Equal(1, r.Errors);
        Assert.StartsWith("The disk stopped answering", r.Ended);
        Assert.Contains("not the whole disk", r.Words);
    }

    [Fact]
    public void A_dead_disk_is_not_read_for_ever()
    {
        var r = Tested(4L << 40, (_, _) => throw new IOException("bad", unchecked((int)0x80070017))).Result(null, 0);
        Assert.Equal(50, r.Errors);
        Assert.True(r.Failed);
    }

    [Theory]
    [InlineData(3, 4, 3, 4, "PCIe 3.0 x4", true)]
    [InlineData(3, 2, 3, 4, "PCIe 3.0 x2 of x4", false)]
    [InlineData(1, 8, 3, 16, "PCIe 1.0 x8 of 3.0 x16", false)]
    public void A_narrow_link_is_told(int speed, int lanes, int maxSpeed, int maxLanes, string words, bool full)
    {
        var l = new PciLink(speed, lanes, maxSpeed, maxLanes);
        Assert.Equal(words, l.Short);
        Assert.Equal(full, l.IsFull);
    }

    [Fact]
    public void Link_and_test_are_saved_with_the_check_and_older_checks_still_open()
    {
        var disk = new DiskHealth { Number = "1", Model = "M", Bus = "NVMe", Health = "Healthy", Link = new(3, 2, 3, 4), Test = new() { BytesRead = 1_000_000_000, Errors = 2, Failed = true } };
        var check = new CheckReport { Machine = "A", Window = new(DateTime.Today, DateTime.Now), Disks = [disk], Cards = [new("Card", new(1, 8, 3, 16))] };
        var back = ReportFile.FromJson(ReportFile.ToJson(check));
        Assert.Equal(disk, back.Disks[0]);
        Assert.Equal(check.Cards[0], back.Cards[0]);
        Assert.True(back.HasFindings);
        Assert.Contains("PCIe 3.0 x2 of x4", ReportText.Compare([back, back]));
        var old = ReportFile.FromJson("""{ "schema": 1, "machine": "A", "window": { "from": "2026-12-01", "to": "2026-12-02" }, "disks": [{ "number": "0", "model": "M" }] }""");
        Assert.Null(old.Disks[0].Link);
        Assert.Empty(old.Cards);
    }

    [Theory]
    [InlineData("NVMe", "SSD", "NVMe")]
    [InlineData("SATA", "SSD", "SSD")]
    [InlineData("SATA", "HDD", "HDD")]
    [InlineData("USB", "Unspecified", "USB")]
    [InlineData("File Backed Virtual", "", "VHD")]
    public void Each_kind_of_disk_has_its_badge(string bus, string media, string badge) => Assert.Equal(badge, new DiskHealth { Bus = bus, Media = media }.Badge);

    [Fact]
    public void Hottest_leaves_out_limits_and_other_parts()
    {
        SensorGroup[] groups =
        [
            new("cpu", "cpu", [new("Core #1", "Temperature", 61, null, null), new("Distance to TjMax", "Temperature", 99, null, null), new("Package", "Power", 120, null, null)]),
            new("gpu", "gpu", [new("GPU Core", "Temperature", 88, null, null)]),
        ];
        Assert.Equal(61, Hw.Hottest(groups, "cpu"));
        Assert.Null(Hw.Hottest(groups, "memory"));
    }

    [Fact]
    public void The_stress_test_stops_at_its_limits()
    {
        Assert.Null(StressTest.LimitReached(TimeSpan.FromSeconds(60), 99));
        Assert.Null(StressTest.LimitReached(TimeSpan.FromSeconds(60), null));
        Assert.NotNull(StressTest.LimitReached(TimeSpan.FromSeconds(60), 100));
        Assert.NotNull(StressTest.LimitReached(TimeSpan.FromSeconds(600), null));
    }

    [Fact]
    public void The_stress_question_says_when_heat_cannot_stop_the_test()
    {
        Assert.Contains("cannot stop by itself when the CPU is too hot", StressTest.Question(null));
        Assert.DoesNotContain("100 C", StressTest.Question(null));
        Assert.Contains("when the CPU reaches 100 C", StressTest.Question(45));
        Assert.DoesNotContain("WARNING", StressTest.Question(45));
    }

    [Fact]
    public void A_signature_list_is_read_entry_by_entry()
    {
        // One SHA-256 list with two entries: the type, the sizes, then an owner and a hash for each.
        var type = new Guid("c1c41626-504c-4092-aca9-41f936934328");
        byte[] bytes = [.. type.ToByteArray(), .. BitConverter.GetBytes(28 + 2 * 48), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(48), .. new byte[2 * 48]];
        var entries = SecureBootReader.Parse(bytes);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => { Assert.Equal(type, e.Type); Assert.Equal(32, e.Data.Length); });
    }

    [Fact]
    public void A_broken_signature_list_does_not_throw()
    {
        Assert.Empty(SecureBootReader.Parse([]));
        Assert.Empty(SecureBootReader.Parse(new byte[20]));
        Assert.Empty(SecureBootReader.Parse(new byte[64]));
        Assert.Empty(SecureBootReader.Parse(Enumerable.Repeat((byte)0xFF, 64).ToArray()));
    }

    [Fact]
    public void A_db_with_only_the_2023_certificates_starts_no_2011_stick()
    {
        FirmwareCertificate Cert(string key) => new(key, key, null, null, false);
        var verdict = new SecureBootCheck { Read = true, On = true, Db = [Cert("win2023"), Cert("uefi2023")] }.Verdict().ToDictionary(v => v.Label, v => v.Starts);
        Assert.Equal(false, verdict["Windows, signing 2011"]);
        Assert.Equal(true, verdict["Windows, signing 2023"]);
        Assert.Equal(true, verdict["Linux stick"]);
        Assert.Equal(true, verdict["A stick built by Ianitor"]);
    }

    [Fact]
    public void The_build_date_is_known() => Assert.Matches(@"^\d{1,2} [A-Z][a-z]{2} 20\d\d$", Feedback.BuildDate);
}
