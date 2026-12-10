using System.Runtime.InteropServices;

namespace Sincere.Engine;

/// <summary>The firmware's own description of the PC.</summary>
public static class Smbios
{
    private const uint Raw = 0x52534D42; // "RSMB"
    private const int Header = 8;

    [DllImport("kernel32.dll")] private static extern uint GetSystemFirmwareTable(uint provider, uint table, byte[]? buffer, uint size);

    /// <summary>How many memory slots the firmware lists, empty ones included; 0 when it cannot be read.</summary>
    public static int MemorySlots()
    {
        var size = GetSystemFirmwareTable(Raw, 0, null, 0);
        if (size <= Header) return 0;
        var bytes = new byte[size];
        return GetSystemFirmwareTable(Raw, 0, bytes, size) == size ? Count(bytes.AsSpan(Header), 17) : 0;
    }

    /// <summary>How many entries of one type a table holds. An entry is its formatted part, then strings up to two zeros.</summary>
    internal static int Count(ReadOnlySpan<byte> table, byte type)
    {
        var count = 0;
        while (table.Length >= 4 && table[1] >= 4 && table[1] <= table.Length)
        {
            if (table[0] == type) count++;
            var rest = table[table[1]..];
            var end = rest.IndexOf((ReadOnlySpan<byte>)[0, 0]);
            if (end < 0) break;
            table = rest[(end + 2)..];
        }
        return count;
    }
}
