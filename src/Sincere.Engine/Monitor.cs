using System.Globalization;

namespace Sincere.Engine;

/// <summary>What a screen says of itself. Anything it does not say is null or 0.</summary>
public sealed record Monitor(string? Name, string? Connection = null, int Inches = 0, string? Made = null, string? Serial = null, int Bits = 0, int NativeW = 0, int NativeH = 0)
{
    /// <summary>Size, age and serial number in one line.</summary>
    public string? About => Hw.Join(", ", Inches > 0 ? $"{Inches} inch" : null, Made is null ? null : "made " + Made, Serial is null ? null : "serial " + Serial);

    /// <summary>The colour the screen can take, and its own resolution when Windows runs it at another.</summary>
    public string? Picture(int w, int h) => Hw.Join(", ", Bits > 0 ? $"takes {Bits}-bit colour" : null, NativeW > 0 && !(NativeW, NativeH).Equals((w, h)) && (NativeH, NativeW) != (w, h) ? $"made for {NativeW} x {NativeH}" : null);

    /// <summary>Windows' numbers for a connection (D3DKMDT_VIDEO_OUTPUT_TECHNOLOGY).</summary>
    internal static string? ConnectionName(uint technology) => technology switch
    {
        0 => "VGA", 1 => "S-Video", 2 => "Composite", 3 => "Component", 4 => "DVI", 5 => "HDMI", 6 => "Built in", 9 => "SDI", 10 => "DisplayPort", 11 => "Built in",
        15 => "Miracast", 16 or 17 => "USB or virtual", 0x80000000 => "Built in", _ => null,
    };

    /// <summary>Week 0 is not given; 255 means the year is the model's. Some screens write a year from before screens had one.</summary>
    internal static string? MadeIn(int week, int year) => year < 1995 ? null
        : week is >= 1 and <= 53 ? ISOWeek.ToDateTime(year, Math.Min(week, ISOWeek.GetWeeksInYear(year)), DayOfWeek.Thursday).ToString("MMM yyyy", CultureInfo.InvariantCulture)
        : year.ToString(CultureInfo.InvariantCulture);

    /// <summary>Two things Windows does not pass on from the screen's own data (EDID).</summary>
    internal static (int Bits, int W, int H) FromEdid(byte[]? e)
    {
        if (e is not { Length: >= 128 }) return default;
        var bits = (e[20] & 0x80) != 0 && e[18] == 1 && e[19] >= 4 && ((e[20] >> 4) & 7) is >= 1 and <= 6 and var code ? 4 + 2 * code : 0;
        // The first timing is the screen's own; with no clock it is a text, not a timing.
        var timing = e[54] != 0 || e[55] != 0;
        return timing ? (bits, e[56] | (e[58] & 0xF0) << 4, e[59] | (e[61] & 0xF0) << 4) : (bits, 0, 0);
    }
}
