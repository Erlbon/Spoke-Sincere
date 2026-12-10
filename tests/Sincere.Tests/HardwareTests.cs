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
