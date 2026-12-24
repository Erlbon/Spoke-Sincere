using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Sincere.Engine;

// What is in this PC, ported from Ianitor's IanitorHardware.ps1. Needs no driver: WMI, SMBIOS and the registry. Every
// reader is best-effort: what Windows does not give is null or empty, never an error.

public sealed record FoundWindows(string Drive, string Name);

/// <param name="Virtualisation">"on", "off", "hypervisor" (then Windows cannot see the firmware's switch), or null.</param>
public sealed record Processor(string Name, string? Maker, int Sockets, int Cores, int Threads, int BaseMhz, int MaxMhz, int L2KB, int L3KB, string? Socket, string? Virtualisation);

public sealed record MemoryStick(string? Slot, double Bytes, string? Type, int Speed, string? Form, string? Maker, string? Part);

public sealed record MemoryInfo(double TotalBytes, IReadOnlyList<MemoryStick> Sticks, int Slots, double MaxBytes, string Type, int Speed, int Listed = 0)
{
    /// <summary>Cheap firmware copies the number of slots from another board: believe it only if it lists that many.</summary>
    public bool SlotsSure => Slots > 0 && (Listed == 0 || Listed == Slots);

    public bool Soldered => Type.StartsWith("LP", StringComparison.Ordinal);
}

public sealed record Board(string? Maker, string? Model, string? Friendly, string? BoardMaker, string? BoardProduct, string? BoardVersion, string? Serial,
    string? BiosMaker, string? BiosVersion, string? BiosDate, string? Firmware, bool? SecureBoot, string? Tpm)
{
    public string? Title => (Friendly ?? Model) is { } name ? Hw.Join(" ", Maker, name) : Hw.Join(" ", BoardMaker, BoardProduct) ?? Maker;
}

public sealed record GraphicsCard(string? Name, string? Maker, double VramBytes, string? Driver, string? DriverDate, string? Mode, int Hz, PciLink? Link = null);

public sealed record Display(string Name, int W, int H, bool Primary, Monitor? Screen = null, int Hz = 0);

public sealed record StorageDisk(DiskHealth Disk, string Kind, IReadOnlyList<string> Letters, bool IsStick);

public sealed record NetworkCard(string Name, string Kind, string? Mac, bool Connected, double Speed, string? Ip = null, string? Ip6 = null, string? Gateway = null,
    string? Dns = null, bool? Dhcp = null, string? DhcpServer = null, DateTime? LeaseEnds = null);

public sealed record HardwareModel(DateTime ReadAt, string Title, IReadOnlyList<FoundWindows> Windows, string Running, Processor? Cpu, MemoryInfo Memory, Board Board,
    IReadOnlyList<GraphicsCard> Cards, IReadOnlyList<Display> Displays, IReadOnlyList<StorageDisk> Storage, IReadOnlyList<NetworkCard> Network, SecureBootCheck SecureBoot,
    bool Sample = false);

public static partial class HardwareReader
{
    private static readonly CultureInfo Ic = CultureInfo.InvariantCulture;
    private const string CurrentVersion = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public static HardwareModel Read()
    {
        var storage = Task.Run(Storage); // the slowest part
        var board = ReadBoard();
        var title = board.Friendly ?? board.Model ?? board.BoardProduct;
        if (title is not null && board.Maker is not null && !title.StartsWith(board.Maker, StringComparison.OrdinalIgnoreCase)) title = board.Maker + " " + title;
        return new(DateTime.Now, title ?? "This computer", Found(), Running(), Cpu(), Memory(), board, Cards(), Displays(), storage.Result, Network(), SecureBootReader.Read(board));
    }

    // ---- WMI ----

    private static List<Dictionary<string, object?>> Wmi(string select, string scope = @"root\cimv2")
    {
        try
        {
            using var search = new ManagementObjectSearcher(scope, "SELECT " + select, new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(10) });
            using var found = search.Get();
            var rows = new List<Dictionary<string, object?>>();
            foreach (var o in found)
                using (o) rows.Add(o.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => (object?)p.Value, StringComparer.OrdinalIgnoreCase));
            return rows;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or InvalidOperationException) { return []; }
    }

    private static string? Text(Dictionary<string, object?>? row, string name) => Clean(Convert.ToString(row?.GetValueOrDefault(name), Ic));

    private static double Number(Dictionary<string, object?>? row, string name) => row?.GetValueOrDefault(name) is IConvertible v ? Convert.ToDouble(v, Ic) : 0;

    private static DateTime? Date(Dictionary<string, object?>? row, string name)
    {
        try { return row?.GetValueOrDefault(name) is string s ? ManagementDateTimeConverter.ToDateTime(s) : null; }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static string? Joined(Dictionary<string, object?>? row, string name) => row?.GetValueOrDefault(name) is string[] { Length: > 0 } a ? string.Join(", ", a) : null;

    /// <summary>The firmware's strings are full of filler ("To be filled by O.E.M."): null then.</summary>
    internal static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = Spaces().Replace(Marks().Replace(text, ""), " ").Trim();
        return Filler().IsMatch(t) ? null : t;
    }

    [GeneratedRegex(@"\((R|TM|C)\)", RegexOptions.IgnoreCase)] private static partial Regex Marks();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^(To be filled.*|Default string|System (manufacturer|Product Name|Version|Serial Number)|Not Applicable|None|N/A|0+|x+|Unknown|INVALID|)$", RegexOptions.IgnoreCase)]
    private static partial Regex Filler();

    // ---- Windows ----

    /// <summary>ProductName still says Windows 10 on Windows 11; the build number decides.</summary>
    internal static string WindowsName(string product, string? version, int build) =>
        (build >= 22000 ? product.Replace("Windows 10", "Windows 11") : product) + (version is { Length: > 0 } ? " " + version : "") + (build > 0 ? $" (build {build})" : "");

    private static bool InPe()
    {
        using var key = Registry.LocalMachine.OpenSubKey(CurrentVersion + @"\WinPE");
        return key is not null;
    }

    private static List<FoundWindows> Found()
    {
        var list = new List<FoundWindows>();
        var system = Path.GetPathRoot(Environment.SystemDirectory);
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && (d.Name[0] != 'X' || !InPe())))
        {
            var kernel = Path.Combine(d.Name, @"Windows\System32\ntoskrnl.exe");
            if (!File.Exists(kernel)) continue;
            string name;
            if (d.Name.Equals(system, StringComparison.OrdinalIgnoreCase))
            {
                using var key = Registry.LocalMachine.OpenSubKey(CurrentVersion);
                _ = int.TryParse(key?.GetValue("CurrentBuildNumber") as string, out var build);
                name = WindowsName(key?.GetValue("ProductName") as string ?? "Windows", (key?.GetValue("DisplayVersion") ?? key?.GetValue("ReleaseId")) as string, build);
            }
            else
            {
                try
                {
                    var build = FileVersionInfo.GetVersionInfo(kernel).FileBuildPart;
                    name = $"{(build >= 22000 ? "Windows 11" : build >= 10240 ? "Windows 10" : "Windows")} (build {build})";
                }
                catch (IOException) { name = "Windows (version not readable)"; }
            }
            list.Add(new(d.Name[..2], name));
        }
        return list;
    }

    private static string Running()
    {
        if (InPe()) return "IanitorPE";
        return Wmi("Caption, BuildNumber FROM Win32_OperatingSystem").FirstOrDefault() is { } os ? $"{Text(os, "Caption")} (build {os["BuildNumber"]})" : "Windows";
    }

    // ---- parts ----

    private static Processor? Cpu()
    {
        var all = Wmi("* FROM Win32_Processor");
        if (all.Count == 0) return null;
        var first = all[0];
        var threads = (int)all.Sum(p => Number(p, "NumberOfLogicalProcessors"));
        string? virt = first.GetValueOrDefault("VirtualizationFirmwareEnabled") is bool on ? on ? "on" : "off" : null;
        if (Wmi("HypervisorPresent FROM Win32_ComputerSystem").FirstOrDefault()?.GetValueOrDefault("HypervisorPresent") is true) virt = "hypervisor";
        return new(CpuClock().Replace(Text(first, "Name") ?? "Processor", "").Trim(), Text(first, "Manufacturer"), all.Count, (int)all.Sum(p => Number(p, "NumberOfCores")),
            threads > 0 ? threads : Environment.ProcessorCount, (int)Number(first, "MaxClockSpeed"), 0, (int)Number(first, "L2CacheSize"), (int)Number(first, "L3CacheSize"),
            Text(first, "SocketDesignation"), virt);
    }

    [GeneratedRegex(@"\s+CPU\s+@.*$")] private static partial Regex CpuClock();

    private static string? MemoryType(int smbios, int legacy) => smbios switch
    {
        18 => "DDR", 19 or 20 => "DDR2", 24 => "DDR3", 26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5",
        _ => legacy switch { 20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4", _ => null },
    };

    private static MemoryInfo Memory()
    {
        var sticks = Wmi("* FROM Win32_PhysicalMemory").Select(m => new MemoryStick(Text(m, "DeviceLocator"), Number(m, "Capacity"),
            MemoryType((int)Number(m, "SMBIOSMemoryType"), (int)Number(m, "MemoryType")),
            (int)(Number(m, "ConfiguredClockSpeed") is > 0 and var s ? s : Number(m, "Speed")),
            (int)Number(m, "FormFactor") switch { 8 => "DIMM", 12 => "SO-DIMM", _ => null }, Text(m, "Manufacturer"), Text(m, "PartNumber"))).ToList();
        // Two sticks by one name ("DIMM 1" in each channel) need the bank's name too.
        var banks = Wmi("BankLabel FROM Win32_PhysicalMemory").Select(m => Text(m, "BankLabel")).ToList();
        if (banks.Count == sticks.Count && sticks.Select(s => s.Slot).Distinct().Count() < sticks.Count)
            sticks = [.. sticks.Select((s, i) => s with { Slot = Hw.Join(", ", banks[i], s.Slot) })];
        var arrays = Wmi("* FROM Win32_PhysicalMemoryArray").Where(a => Number(a, "Use") is 0 or 3).ToList();
        var total = sticks.Sum(s => s.Bytes);
        if (total <= 0) total = Number(Wmi("TotalPhysicalMemory FROM Win32_ComputerSystem").FirstOrDefault(), "TotalPhysicalMemory");
        return new(total, sticks, (int)arrays.Sum(a => Number(a, "MemoryDevices")),
            arrays.Sum(a => (Number(a, "MaxCapacityEx") is > 0 and var x ? x : Number(a, "MaxCapacity")) * 1024),
            string.Join("/", sticks.Select(s => s.Type).OfType<string>().Distinct()), sticks.Where(s => s.Speed > 0).Select(s => s.Speed).DefaultIfEmpty().Min(), Smbios.MemorySlots());
    }

    private static Board ReadBoard()
    {
        var pc = Wmi("Manufacturer, Model FROM Win32_ComputerSystem").FirstOrDefault();
        var product = Wmi("Version FROM Win32_ComputerSystemProduct").FirstOrDefault(); // Lenovo keeps the friendly name here
        var board = Wmi("Manufacturer, Product, Version FROM Win32_BaseBoard").FirstOrDefault();
        var bios = Wmi("Manufacturer, SMBIOSBIOSVersion, SerialNumber, ReleaseDate FROM Win32_BIOS").FirstOrDefault();

        using var control = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control");
        var firmware = control?.GetValue("PEFirmwareType") switch { 2 => "UEFI", 1 => "BIOS", _ => Environment.GetEnvironmentVariable("firmware_type") is { Length: > 0 } f ? f == "Legacy" ? "BIOS" : f : null };
        using var state = control?.OpenSubKey(@"SecureBoot\State");
        bool? secure = state?.GetValue("UEFISecureBootEnabled") is int on ? on == 1 : null;

        // The TPM answers only an administrator, and is slow to say no to anyone else.
        string? tpm = null;
        if (HealthCheck.IsElevated() && Wmi("SpecVersion, IsEnabled_InitialValue FROM Win32_Tpm", @"root\cimv2\Security\MicrosoftTpm").FirstOrDefault() is { } t)
            tpm = "TPM " + Convert.ToString(t["SpecVersion"], Ic)?.Split(',')[0].Trim() + (t["IsEnabled_InitialValue"] is false ? " (off)" : "");

        return new(Text(pc, "Manufacturer"), Text(pc, "Model"), Friendly(Text(product, "Version")), Text(board, "Manufacturer"), Text(board, "Product"), Text(board, "Version"),
            Text(bios, "SerialNumber"), Text(bios, "Manufacturer"), Text(bios, "SMBIOSBIOSVersion"), Date(bios, "ReleaseDate")?.ToString("d MMM yyyy", Ic), firmware, secure, tpm);
    }

    /// <summary>Lenovo writes its model name there; most others only a version number.</summary>
    internal static string? Friendly(string? version) => version?.Count(char.IsLetter) >= 3 ? version : null;

    private static List<GraphicsCard> Cards() => Wmi("* FROM Win32_VideoController").Select(v => new GraphicsCard(Text(v, "Name"), Text(v, "AdapterCompatibility"),
        CardMemory(Text(v, "Name")) ?? (Number(v, "AdapterRAM") is < 0 and var r ? r + 4294967296.0 : Number(v, "AdapterRAM")), Text(v, "DriverVersion"), Date(v, "DriverDate")?.ToString("d MMM yyyy", Ic),
        Number(v, "CurrentHorizontalResolution") is > 0 and var w ? $"{w:0} x {Number(v, "CurrentVerticalResolution"):0}" : null, (int)Number(v, "CurrentRefreshRate"), Text(v, "PNPDeviceID") is { } id ? PciLinks.Of(id) : null)).ToList();

    /// <summary>WMI cannot count past 4 GB; the driver's own number in the registry can.</summary>
    private static double? CardMemory(string? name)
    {
        try
        {
            using var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var number in all?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
            {
                using var card = all!.OpenSubKey(number);
                if (Clean(card?.GetValue("DriverDesc") as string) == name && card?.GetValue("HardwareInformation.qwMemorySize") is long and > 0 and var bytes) return (double)(long)bytes;
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return null;
    }

    private static List<StorageDisk> Storage()
    {
        IReadOnlyList<DiskHealth> disks;
        try { disks = DiskReader.Read(); }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception or IOException) { return []; }
        var letters = Wmi("DiskNumber, DriveLetter FROM MSFT_Partition", @"root\Microsoft\Windows\Storage")
            .Where(p => p["DriveLetter"] is char c && char.IsAsciiLetter(c)).ToLookup(p => Number(p, "DiskNumber").ToString(Ic), p => p["DriveLetter"] + ":");
        return disks.Select(d =>
        {
            var kind = d.Bus == "NVMe" ? "NVMe SSD" : d.Media == "SSD" ? "SSD" : d.Media == "HDD" ? "Hard disk" : "Disk";
            if (d.Bus == "USB") kind = "USB " + d.Media switch { "SSD" => "SSD", "HDD" => "disk", _ => "drive" };
            if (d.IsVirtual) kind = "Virtual disk (a file)";
            var own = letters[d.Number].Order().ToList();
            return new StorageDisk(d, kind, own, own.Any(IsStick));
        }).ToList();
    }

    /// <summary>An Ianitor stick's data partition.</summary>
    internal static bool IsStick(string drive) => File.Exists(drive + @"\ianitorpe\stick.id") || File.Exists(drive + @"\w11ppi\stick.id");

    private static List<NetworkCard> Network()
    {
        var setups = Wmi("* FROM Win32_NetworkAdapterConfiguration").ToDictionary(c => Number(c, "Index"));
        var list = new List<NetworkCard>();
        foreach (var n in Wmi("* FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE"))
        {
            if (Text(n, "Name") is not { } name || NotHardware().IsMatch(name)) continue;
            var kind = Wireless().IsMatch(name) ? "Wi-Fi" : Wired().IsMatch(name) ? "Ethernet" : "Network";
            setups.TryGetValue(Number(n, "Index"), out var c);
            List<string> v4 = [], v6 = [];
            var addresses = c?["IPAddress"] as string[] ?? [];
            var masks = c?["IPSubnet"] as string[] ?? [];
            for (var i = 0; i < addresses.Length; i++)
            {
                var mask = i < masks.Length ? masks[i] : "";
                if (addresses[i].Contains(':')) v6.Add(addresses[i] + (mask.Length > 0 ? "/" + mask : "") + (addresses[i].StartsWith("fe80:", StringComparison.OrdinalIgnoreCase) ? " (link-local)" : ""));
                else v4.Add(addresses[i] + PrefixOf(mask));
            }
            list.Add(new(name, kind, n["MACAddress"] as string, Number(n, "NetConnectionStatus") == 2, Number(n, "Speed"),
                v4.Count > 0 ? string.Join(", ", v4) : null, v6.Count > 0 ? string.Join(", ", v6) : null, Joined(c, "DefaultIPGateway"), Joined(c, "DNSServerSearchOrder"),
                c?["DHCPEnabled"] as bool?, c?["DHCPServer"] is string s && s != "255.255.255.255" ? s : null, Date(c, "DHCPLeaseExpires")));
        }
        return list;
    }

    internal static string PrefixOf(string mask)
    {
        var bits = mask.Split('.').Sum(o => byte.TryParse(o, out var b) ? System.Numerics.BitOperations.PopCount(b) : 0);
        return bits > 0 ? "/" + bits : "";
    }

    [GeneratedRegex("Wi-?Fi|Wireless|WLAN|802\\.11", RegexOptions.IgnoreCase)] private static partial Regex Wireless();
    [GeneratedRegex("Ethernet|GbE|Gigabit|LAN|Realtek PCIe|Hyper-V Network", RegexOptions.IgnoreCase)] private static partial Regex Wired();
    [GeneratedRegex("Bluetooth|Virtual|Tunnel|TAP-|VPN|Tailscale|WireGuard|WAN Miniport|Loopback|Kernel Debug", RegexOptions.IgnoreCase)] private static partial Regex NotHardware();

    // ---- displays: asked of Windows directly, because a window that Windows scales gets scaled sizes ----

    private static List<Display> Displays()
    {
        // What each screen says of itself: \\?\DISPLAY#ACR049E#5&1a2b#{...} here is DISPLAY\ACR049E\5&1a2b_0 there.
        var screens = Wmi("* FROM WmiMonitorID", @"root\wmi");
        var links = Wmi("* FROM WmiMonitorConnectionParams", @"root\wmi");
        var sizes = Wmi("* FROM WmiMonitorBasicDisplayParams", @"root\wmi");
        static string Instance(Dictionary<string, object?> row) => Convert.ToString(row.GetValueOrDefault("InstanceName"), Ic) ?? "";
        Monitor? Screen(string id)
        {
            var key = string.Join('\\', id.TrimStart('\\', '?', '.').Split('#').Take(3));
            Dictionary<string, object?>? Mine(List<Dictionary<string, object?>> rows) => rows.FirstOrDefault(r => Instance(r).StartsWith(key + "_", StringComparison.OrdinalIgnoreCase));
            if (Mine(screens) is not { } s) return null;
            var size = Mine(sizes);
            var (wide, high) = (Number(size, "MaxHorizontalImageSize"), Number(size, "MaxVerticalImageSize"));
            var (bits, w, h) = Monitor.FromEdid(Edid(key));
            return new(ScreenName(Letters(s, "ManufacturerName"), Letters(s, "UserFriendlyName")), Mine(links) is { } link ? Monitor.ConnectionName((uint)(long)Number(link, "VideoOutputTechnology")) : null,
                wide > 0 && high > 0 ? (int)Math.Round(Math.Sqrt(wide * wide + high * high) / 2.54) : 0, Monitor.MadeIn((int)Number(s, "WeekOfManufacture"), (int)Number(s, "YearOfManufacture")),
                Clean(Letters(s, "SerialNumberID").TrimStart('0')), bits, w, h);
        }
        static byte[]? Edid(string key)
        {
            try { return Registry.GetValue($@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\{key}\Device Parameters", "EDID", null) as byte[]; }
            catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; }
        }
        static string Letters(Dictionary<string, object?> row, string name) =>
            row.GetValueOrDefault(name) is ushort[] a ? new string([.. a.TakeWhile(c => c != 0).Select(c => (char)c)]).Trim() : "";

        var list = new List<Display>();
        var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        for (var i = 0; EnumDisplayDevices(null, i, ref device, 0); i++)
        {
            var mode = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
            if ((device.Flags & 1) != 0 && EnumDisplaySettings(device.Name, -1, ref mode))
            {
                var screen = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
                var named = EnumDisplayDevices(device.Name, 0, ref screen, 1);
                list.Add(new($"Display {list.Count + 1}", mode.Width, mode.Height, (device.Flags & 4) != 0, named ? Screen(screen.Id) : null, mode.Hz > 1 ? mode.Hz : 0));
            }
        }
        return list;
    }

    // The three letters each maker has in its screens.
    private static readonly Dictionary<string, string> makers = new()
    {
        ["ACR"] = "Acer", ["ACI"] = "ASUS", ["AUS"] = "ASUS", ["AOC"] = "AOC", ["APP"] = "Apple", ["AUO"] = "AU Optronics", ["BNQ"] = "BenQ", ["BOE"] = "BOE", ["CMN"] = "Innolux", ["DEL"] = "Dell",
        ["EIZ"] = "EIZO", ["ENC"] = "EIZO", ["FUS"] = "Fujitsu", ["GBT"] = "Gigabyte", ["GSM"] = "LG", ["HPN"] = "HP", ["HWP"] = "HP", ["HSD"] = "HannStar", ["IVM"] = "iiyama", ["LEN"] = "Lenovo",
        ["LGD"] = "LG Display", ["MED"] = "Medion", ["MSI"] = "MSI", ["NEC"] = "NEC", ["PHL"] = "Philips", ["SAM"] = "Samsung", ["SDC"] = "Samsung Display", ["SHP"] = "Sharp", ["SNY"] = "Sony",
        ["VSC"] = "ViewSonic",
    };

    /// <summary>Maker and model. Some screens put the maker in the model's name, some do not.</summary>
    internal static string? ScreenName(string maker, string model)
    {
        var known = makers.GetValueOrDefault(maker.ToUpperInvariant(), maker);
        if (known.Length > 0 && (model + " ").StartsWith(known + " ", StringComparison.OrdinalIgnoreCase)) model = model[known.Length..].Trim();
        return Hw.Join(" ", known, model);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Explicit, Size = 220, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [FieldOffset(68)] public short Size;
        [FieldOffset(172)] public int Width;
        [FieldOffset(176)] public int Height;
        [FieldOffset(184)] public int Hz;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? name, int index, ref DisplayDevice device, int flags);

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string name, int mode, ref DevMode devMode);

    // ---- live values that need no driver ----

    /// <summary>The firmware's own thermal zones.</summary>
    public static IReadOnlyList<(string Zone, double Celsius)> ThermalZones()
    {
        var zones = Wmi("* FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation")
            .Select(z => (Text(z, "Name") ?? "Thermal zone", Number(z, "HighPrecisionTemperature") is > 0 and var p ? p / 10 - 273.15 : Number(z, "Temperature") - 273.15)).ToList();
        if (zones.Count == 0)
            zones = Wmi("* FROM MSAcpi_ThermalZoneTemperature", @"root\wmi").Select(z => (Text(z, "InstanceName") ?? "Thermal zone", Number(z, "CurrentTemperature") / 10 - 273.15)).ToList();
        return zones.Where(z => z.Item2 is > -50 and < 150).Select(z => (z.Item1, Math.Round(z.Item2, 1))).ToList();
    }

    public static int? BatteryPercent() => Wmi("EstimatedChargeRemaining FROM Win32_Battery").FirstOrDefault() is { } b && b["EstimatedChargeRemaining"] is not null ? (int)Number(b, "EstimatedChargeRemaining") : null;

    public static IReadOnlyList<DriveSpace> Drives()
    {
        var list = new List<DriveSpace>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType is not (DriveType.Fixed or DriveType.Removable) || d.Name[0] == 'X' && InPe() || d.TotalSize < 1L << 30) continue;
                list.Add(new(d.Name[..2], d.TotalSize, d.AvailableFreeSpace, IsStick(d.Name[..2])));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    public static (double Used, double Total)? MemoryUse()
    {
        var s = new MemoryStatus { Length = Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref s) ? ((double)(s.Total - s.Free), s.Total) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public int Length; public int Load; public ulong Total; public ulong Free; public ulong A, B, C, D, E; }

    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}

public sealed record DriveSpace(string Letter, double Total, double Free, bool IsStick);

/// <param name="LimitPercent">Under 100: the firmware is holding the processor back.</param>
public sealed record CpuPerf(double? ClockMhz, int? LimitPercent, int? LoadPercent, IReadOnlyList<(string Name, int Load)> PerCpu);

/// <summary>The processor's load, clock and limit from Windows' counters.</summary>
public sealed class CpuCounters : IDisposable
{
    private readonly PerformanceCounter? load, performance, frequency, limit;
    private readonly List<(string Name, PerformanceCounter Counter)> each = [];

    public CpuCounters()
    {
        try
        {
            var names = new PerformanceCounterCategory("Processor Information").GetInstanceNames();
            load = Make("% Processor Time", "_Total");
            performance = Make("% Processor Performance", "_Total");
            frequency = Make("Processor Frequency", "_Total");
            limit = Make("% Performance Limit", "_Total");
            foreach (var n in names.Where(n => !n.Contains("_Total")).OrderBy(n => n.Split(',').Aggregate(0, (a, x) => a * 10000 + int.Parse(x, CultureInfo.InvariantCulture))))
                each.Add((n, Make("% Processor Time", n)));
        }
        catch (Exception e) when (IsExpected(e)) { }
    }

    private static bool IsExpected(Exception e) => e is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException or FormatException;

    private static PerformanceCounter Make(string counter, string instance)
    {
        var c = new PerformanceCounter("Processor Information", counter, instance, readOnly: true);
        c.NextValue(); // these measure between two readings
        return c;
    }

    public CpuPerf? Read()
    {
        if (each.Count == 0) return null;
        try
        {
            var mhz = frequency!.NextValue() * performance!.NextValue() / 100.0;
            return new(mhz > 0 ? mhz : null, (int)Math.Round(limit!.NextValue()), (int)Math.Round(load!.NextValue()), each.Select(c => (c.Name, (int)Math.Round(c.Counter.NextValue()))).ToList());
        }
        catch (Exception e) when (IsExpected(e)) { return null; }
    }

    public void Dispose()
    {
        foreach (var c in new[] { load, performance, frequency, limit }.Concat(each.Select(x => x.Counter))) c?.Dispose();
    }
}

/// <summary>Bytes per second: now, and the fastest since the program started.</summary>
public sealed record NetworkUse(double Down, double Up, double MaxDown, double MaxUp);

/// <summary>Bytes per second over the physical adapters that are up now (not as they were at the last full read), between two calls.</summary>
public sealed class NetworkRates
{
    private (double Down, double Up, long At, int Seen)? last;
    private double maxDown, maxUp;

    public NetworkUse? Read(IEnumerable<NetworkCard> cards)
    {
        var macs = cards.Where(c => c.Mac is not null).Select(c => c.Mac!.Replace(":", "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        double down = 0, up = 0;
        var seen = 0;
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && macs.Contains(n.GetPhysicalAddress().ToString())))
            {
                var s = n.GetIPStatistics();
                down += s.BytesReceived;
                up += s.BytesSent;
                seen++;
            }
        }
        catch (NetworkInformationException) { return null; }
        var before = last;
        var now = Stopwatch.GetTimestamp();
        last = (down, up, now, seen);
        if (seen == 0 || before is not { } b || b.Seen != seen) return null;
        var seconds = Stopwatch.GetElapsedTime(b.At, now).TotalSeconds;
        // Too short or too long ago to mean anything, or a counter that started again.
        if (!(seconds is > 0.2 and < 15 && down >= b.Down && up >= b.Up)) return null;
        var (d, u) = ((down - b.Down) / seconds, (up - b.Up) / seconds);
        return new(d, u, maxDown = Math.Max(maxDown, d), maxUp = Math.Max(maxUp, u));
    }
}

/// <summary>Loads every processor thread. It stops by itself after ten minutes, or when the processor reaches 100 C.</summary>
public sealed class StressTest : IDisposable
{
    public const int MaxSeconds = 600;
    public const int MaxCelsius = 100;

    private volatile bool stop;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<Thread> workers;

    public StressTest()
    {
        workers = Enumerable.Range(0, Environment.ProcessorCount).Select(_ => new Thread(Work) { IsBackground = true }).ToList();
        foreach (var w in workers) w.Start();
    }

    public int Threads => workers.Count;
    public TimeSpan Elapsed => clock.Elapsed;

    private void Work()
    {
        // The workers also watch the time themselves, in case the window hangs.
        for (var x = 0.0; !stop && clock.Elapsed.TotalSeconds < MaxSeconds + 30;)
            for (var j = 0; j < 200000; j++) x += Math.Sqrt(j + x % 7);
    }

    /// <summary>The question before the test. Without a CPU temperature it says that heat does not stop the test.</summary>
    public static string Question(double? celsius) =>
        $"Start the CPU stress test?\r\n\r\nIt loads all {Environment.ProcessorCount} threads of the CPU and makes it hot. A PC that is too hot or has a failing part can stop, freeze or crash. Save your work in other programs first.\r\n\r\n"
        + (celsius is null
            ? $"WARNING: Sincere cannot read a CPU temperature now, so the test cannot stop by itself when the CPU is too hot. It stops only after {MaxSeconds / 60} minutes, or when you press Stop. Stay near the PC."
            : $"It stops by itself after {MaxSeconds / 60} minutes, or when the CPU reaches {MaxCelsius} C. You can press Stop at any time.");

    /// <summary>Why the test must stop now, or null while it may go on.</summary>
    public static string? LimitReached(TimeSpan elapsed, double? celsius) =>
        celsius >= MaxCelsius ? string.Create(CultureInfo.InvariantCulture, $"The stress test stopped itself: the CPU reached {celsius:0} C. Let it cool down and check the cooler and fan.")
        : elapsed.TotalSeconds >= MaxSeconds ? $"The stress test stopped by itself after {MaxSeconds / 60} minutes (the time limit). Start it again for another run."
        : null;

    public void Dispose()
    {
        stop = true;
        foreach (var w in workers) w.Join(1000);
    }
}
