namespace Sincere.Engine;

/// <summary>Blue screen codes. Ported from Ianitor's minidump reader (owntools/ianitor-minidump.ps1), with a few more.</summary>
public static class StopCodes
{
    private static readonly Dictionary<uint, (string Name, string Likely)> Known = new()
    {
        [0x0A] = ("IRQL_NOT_LESS_OR_EQUAL", "Usually a driver"),
        [0x1A] = ("MEMORY_MANAGEMENT", "Often faulty memory; also drivers"),
        [0x1E] = ("KMODE_EXCEPTION_NOT_HANDLED", "Usually a driver; sometimes memory"),
        [0x24] = ("NTFS_FILE_SYSTEM", "Often a failing disk or a damaged file system"),
        [0x3B] = ("SYSTEM_SERVICE_EXCEPTION", "Usually a driver or a damaged system file"),
        [0x50] = ("PAGE_FAULT_IN_NONPAGED_AREA", "Often faulty memory; also drivers"),
        [0x7A] = ("KERNEL_DATA_INPAGE_ERROR", "Usually a failing disk, cable or connection"),
        [0x7B] = ("INACCESSIBLE_BOOT_DEVICE", "The start-up disk could not be reached"),
        [0x7E] = ("SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", "Usually a driver"),
        [0x7F] = ("UNEXPECTED_KERNEL_MODE_TRAP", "Often hardware: memory, heat or overclocking"),
        [0x9C] = ("MACHINE_CHECK_EXCEPTION", "Hardware: processor, memory, heat or power"),
        [0x9F] = ("DRIVER_POWER_STATE_FAILURE", "A driver handled sleep badly"),
        [0xC2] = ("BAD_POOL_CALLER", "A driver"),
        [0xC5] = ("DRIVER_CORRUPTED_EXPOOL", "A driver, or faulty memory"),
        [0xD1] = ("DRIVER_IRQL_NOT_LESS_OR_EQUAL", "A driver, often network or graphics"),
        [0xE2] = ("MANUALLY_INITIATED_CRASH", "Forced on purpose"),
        [0xEF] = ("CRITICAL_PROCESS_DIED", "Damaged system files, a driver or a disk"),
        [0xF4] = ("CRITICAL_OBJECT_TERMINATION", "Often a failing disk"),
        [0xFC] = ("ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", "Usually a driver"),
        [0x101] = ("CLOCK_WATCHDOG_TIMEOUT", "Processor, overclocking or firmware"),
        [0x109] = ("CRITICAL_STRUCTURE_CORRUPTION", "A driver, or faulty memory"),
        [0x119] = ("VIDEO_SCHEDULER_INTERNAL_ERROR", "Graphics driver or graphics card"),
        [0x124] = ("WHEA_UNCORRECTABLE_ERROR", "Hardware: processor, memory, PCI Express, heat or power"),
        [0x133] = ("DPC_WATCHDOG_VIOLATION", "Often a storage driver or SSD firmware"),
        [0x139] = ("KERNEL_SECURITY_CHECK_FAILURE", "A driver, or faulty memory"),
        [0x154] = ("UNEXPECTED_STORE_EXCEPTION", "Often a failing disk or faulty memory"),
        [0xC000021A] = ("WINLOGON_FATAL_ERROR", "Damaged system files or a bad update"),
    };

    public static string Name(uint code) => Known.TryGetValue(code, out var k) ? k.Name : "";

    public static string Likely(uint code) => Known.TryGetValue(code, out var k) ? k.Likely : "";

    public static string Describe(uint code) => $"stop code 0x{code:X} {Name(code)}".TrimEnd();
}
