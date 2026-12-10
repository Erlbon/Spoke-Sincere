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
}
