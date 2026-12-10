using System.Buffers.Binary;

namespace Sincere.Engine;

/// <summary>Reads crash dumps' headers. Ported from Ianitor's minidump reader; a large MEMORY.DMP is never loaded.</summary>
public static class DumpReader
{
    private const int HeaderLength = 0x60;

    /// <summary>The dumps written in the window. Throws when the folder is there but may not be read.</summary>
    public static IReadOnlyList<CrashDump> Read(string windowsFolder, TimeWindow window)
    {
        var files = new List<FileInfo>();
        // Enumerate rather than ask Exists, so a folder we may not look into is an error and not "no dumps".
        try { files.AddRange(new DirectoryInfo(Path.Combine(windowsFolder, "Minidump")).EnumerateFiles("*.dmp")); }
        catch (DirectoryNotFoundException) { }
        var full = new FileInfo(Path.Combine(windowsFolder, "MEMORY.DMP"));
        if (full.Exists) files.Add(full);

        return files.Where(f => f.LastWriteTime >= window.From && f.LastWriteTime <= window.To)
            .OrderBy(f => f.LastWriteTime)
            .Select(ReadFile)
            .ToList();
    }

    private static CrashDump ReadFile(FileInfo file)
    {
        uint? code = null;
        var problem = "Not a crash dump this program can read";
        try
        {
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> header = stackalloc byte[HeaderLength];
            if (stream.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false) == HeaderLength) code = StopCode(header);
        }
        catch (UnauthorizedAccessException) { problem = "Needs an administrator window to read"; }
        catch (IOException e) { problem = e.Message; }

        return code is { } c
            ? new CrashDump(file.Name, file.LastWriteTime, c, StopCodes.Name(c), StopCodes.Likely(c))
            : new CrashDump(file.Name, file.LastWriteTime, null, problem, "");
    }

    /// <summary>The stop code in a kernel dump's header (DUMP_HEADER64 or DUMP_HEADER32), or null.</summary>
    internal static uint? StopCode(ReadOnlySpan<byte> header)
    {
        if (header.Length < HeaderLength) return null;
        if (header.StartsWith("PAGEDU64"u8)) return BinaryPrimitives.ReadUInt32LittleEndian(header[0x38..]);
        if (header.StartsWith("PAGEDUMP"u8)) return BinaryPrimitives.ReadUInt32LittleEndian(header[0x28..]);
        return null;
    }
}
