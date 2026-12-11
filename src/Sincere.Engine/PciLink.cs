using System.Management;
using System.Runtime.InteropServices;

namespace Sincere.Engine;

/// <summary>A part's PCI Express connection: the generation and number of lanes it runs at now, and the most the part itself can do.</summary>
public sealed record PciLink(int Speed, int Lanes, int MaxSpeed, int MaxLanes)
{
    public string Now => $"PCIe {Speed}.0 x{Lanes}";
    public bool IsFull => Speed >= MaxSpeed && Lanes >= MaxLanes;

    private string Most => MaxSpeed == Speed ? $"x{MaxLanes}" : $"{MaxSpeed}.0 x{MaxLanes}";

    /// <summary>In a few words: "PCIe 3.0 x2 of x4".</summary>
    public string Short => IsFull ? Now : $"{Now} of {Most}";

    /// <summary>The slot's own limit is not known: Windows tells only the part's.</summary>
    public string Disk => IsFull ? $"{Now}, the most this disk can do" : $"{Now}. This disk can do {Most}; the slot may give less";

    /// <summary>A graphics card lowers its speed when it has little to do, but keeps its lanes.</summary>
    public string Card => IsFull ? $"{Now}, the most this card can do"
        : $"{Now} now. The card can do {Most}" + (Speed < MaxSpeed ? "; it slows down when idle" : "") + (Lanes < MaxLanes ? "; the slot may give fewer lanes" : "");
}

/// <summary>A graphics card and its connection, as a check saves it.</summary>
public sealed record CardLink(string Name, PciLink Link);

public static class PciLinks
{
    /// <summary>The links of the NVMe disks, by disk number. Others share their controller's, which would say nothing about the disk.</summary>
    public static IReadOnlyDictionary<string, PciLink> Disks()
    {
        var found = new Dictionary<string, PciLink>();
        foreach (var (key, id) in Ids("Index", "Win32_DiskDrive"))
            if (Of(id) is { } link) found[key] = link;
        return found;
    }

    public static IReadOnlyList<CardLink> Cards() => Ids("Name", "Win32_VideoController")
        .Select(c => (c.Key, Link: Of(c.Id))).Where(c => c.Link is not null).Select(c => new CardLink(c.Key, c.Link!)).ToList();

    private static List<(string Key, string Id)> Ids(string key, string from)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\cimv2", $"SELECT {key}, PNPDeviceID FROM {from}", new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(10) });
            using var rows = search.Get();
            var all = new List<(string, string)>();
            foreach (var o in rows)
                using (o) if (o["PNPDeviceID"] is string id) all.Add((Convert.ToString(o[key], System.Globalization.CultureInfo.InvariantCulture) ?? "", id));
            return all;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The link of the device, or of the nearest PCI device it hangs on.</summary>
    internal static PciLink? Of(string deviceId)
    {
        if (CM_Locate_DevNodeW(out var node, deviceId, 0) != 0) return null;
        for (var up = 0; up < 8; up++)
        {
            var id = new char[400];
            if (CM_Get_Device_IDW(node, id, id.Length, 0) == 0 && new string(id).StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase))
                return Value(node, 9) is > 0 and var speed && Value(node, 10) is > 0 and var lanes && Value(node, 11) is > 0 and var top && Value(node, 12) is > 0 and var most
                    ? new(speed, lanes, top, most) : null;
            if (CM_Get_Parent(out node, node, 0) != 0) return null;
        }
        return null;
    }

    /// <summary>One of Windows' PCI values (DEVPKEY_PciDevice_...): 9 link speed, 10 lanes, 11 and 12 the most of each.</summary>
    private static int? Value(uint node, int id)
    {
        var key = new PropertyKey(new("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62"), id);
        var size = 4;
        return CM_Get_DevNode_PropertyW(node, key, out var type, out var value, ref size, 0) == 0 && type == 7 ? value : null; // 7: a 32-bit number
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid Group, int Id);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int CM_Locate_DevNodeW(out uint node, string id, int flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)] private static extern int CM_Get_Parent(out uint parent, uint node, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int CM_Get_Device_IDW(uint node, [Out] char[] id, int length, int flags);
    [DllImport("cfgmgr32.dll", ExactSpelling = true)] private static extern int CM_Get_DevNode_PropertyW(uint node, in PropertyKey key, out uint type, out int value, ref int size, int flags);
}
