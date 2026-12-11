using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Sincere.Engine;

/// <summary>What a disk test found. It is saved with the check, so that Compare shows the same disk in two slots.</summary>
public sealed record DiskTestResult
{
    public DateTime When { get; init; }
    public long BytesRead { get; init; }
    public bool WholeDisk { get; init; }
    public int Errors { get; init; }
    public int Slow { get; init; }
    public double SlowestMs { get; init; }
    public double MbPerSecond { get; init; }
    public double? PeakC { get; init; }

    /// <summary>Disk and hardware errors Windows logged meanwhile. Null when the log could not be read.</summary>
    public int? WindowsErrors { get; init; }

    /// <summary>Why it stopped before its end; empty when it was not.</summary>
    public string Ended { get; init; } = "";

    /// <summary>The disk itself failed the test.</summary>
    public bool Failed { get; init; }

    public string Words
    {
        get
        {
            static string Count(int n, string one, string many) => n == 0 ? "no " + many : $"{n} {(n == 1 ? one : many)}";
            return string.Create(CultureInfo.InvariantCulture, $"Disk test: {ReportText.Size(BytesRead)} read{(WholeDisk ? "" : " (not the whole disk)")} at {MbPerSecond:0} MB/s, {Count(Errors, "read error", "read errors")}, {Count(Slow, "slow answer", "slow answers")}")
                + (WindowsErrors is { } w ? $", {Count(w, "error", "errors")} in Windows" : "") + (PeakC is { } c ? string.Create(CultureInfo.InvariantCulture, $", peak {c:0} C") : "") + (Ended.Length > 0 ? ". " + Ended : "");
        }
    }
}

/// <summary>Where a test reads: a disk, or in the program's own tests something that plays one.</summary>
internal interface IDiskSource : IDisposable
{
    long Size { get; }
    int Read(Memory<byte> into, long offset);
}

/// <summary>Reads a disk from its first byte to its last, past Windows' cache. It opens the disk for reading only, so it cannot change it.</summary>
public sealed class DiskTest : IDisposable
{
    private const int Block = 4 << 20, MaxErrors = 50;

    /// <summary>An answer that takes this long is counted as slow: a healthy disk needs a few hundredths of a second.</summary>
    public const double SlowMs = 1000;

    /// <summary>The disk as this many pieces, for the graph.</summary>
    public const int Pieces = 200;

    private readonly Func<IDiskSource> open;
    private readonly bool repeat;
    private readonly Stopwatch clock = new();
    private readonly double?[] speeds = new double?[Pieces];
    private readonly bool[] bad = new bool[Pieces], slow = new bool[Pieces];
    private readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object gate = new();
    private volatile bool stop;
    private long read, waitingSince;
    private double slowest;
    private int passes;

    public DiskTest(DiskHealth disk, bool repeat) : this(disk, repeat, () => new RawDisk(disk)) { }

    internal DiskTest(DiskHealth disk, bool repeat, Func<IDiskSource> open) => (Disk, this.repeat, this.open, Size) = (disk, repeat, open, disk.Size);

    public void Start() => new Thread(Work) { IsBackground = true, Name = "Disk test" }.Start();

    public DiskHealth Disk { get; }
    public DateTime StartedAt { get; } = DateTime.Now;
    public long Size { get; private set; }
    public long BytesRead => Interlocked.Read(ref read);
    public int Errors { get; private set; }
    public int Slow { get; private set; }
    public int Passes => passes;
    public string Ended { get; private set; } = "";
    public bool Failed { get; private set; }
    public TimeSpan Elapsed => clock.Elapsed;
    public Task Finished => done.Task;
    public double MbPerSecond => clock.Elapsed.TotalSeconds > 0.05 ? BytesRead / 1e6 / clock.Elapsed.TotalSeconds : 0;

    /// <summary>How long the disk has kept us waiting for the present piece.</summary>
    public TimeSpan Waiting => Interlocked.Read(ref waitingSince) is > 0 and var since ? Stopwatch.GetElapsedTime(since) : TimeSpan.Zero;

    /// <summary>MB/s for each piece of the disk, and where it erred or was slow.</summary>
    public (double?[] Speeds, bool[] Bad, bool[] Slow) Map()
    {
        lock (gate) return ([.. speeds], [.. bad], [.. slow]);
    }

    public void Stop(string why, bool failed = false)
    {
        if (done.Task.IsCompleted || stop) return;
        (Ended, Failed) = (why, Failed || failed);
        stop = true;
    }

    public DiskTestResult Result(double? peak, int? windowsErrors) => new()
    {
        When = StartedAt, BytesRead = BytesRead, WholeDisk = passes > 0, Errors = Errors, Slow = Slow, SlowestMs = slowest, MbPerSecond = MbPerSecond,
        PeakC = peak, WindowsErrors = windowsErrors, Ended = Ended, Failed = Failed || Errors > 0,
    };

    private void Work()
    {
        // A long test must not be cut off by the PC going to sleep.
        SetThreadExecutionState(0x80000001);
        try
        {
            using var disk = open();
            Size = disk.Size;
            var buffer = Aligned();
            clock.Start();
            do
            {
                lock (gate) Array.Clear(speeds);
                if (!Pass(disk, buffer)) return;
                passes++;
            }
            while (repeat && !stop);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { Stop(EventGrouper.OneLine(e.Message), failed: false); }
        finally
        {
            clock.Stop();
            SetThreadExecutionState(0x80000000);
            done.TrySetResult();
        }
    }

    private bool Pass(IDiskSource disk, Memory<byte> buffer)
    {
        var (bytes, time) = (new double[Pieces], new double[Pieces]);
        for (long at = 0; at < Size;)
        {
            if (stop) return false;
            var want = (int)Math.Min(Block, Size - at);
            var piece = (int)(at / (double)Size * Pieces);
            var from = Stopwatch.GetTimestamp();
            Interlocked.Exchange(ref waitingSince, from);
            var got = 0;
            string? problem = null;
            try { got = disk.Read(buffer[..want], at); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problem = EventGrouper.OneLine(e.Message);
                if (IsGone(e.HResult))
                {
                    Errors++;
                    lock (gate) bad[piece] = true;
                    Stop($"The disk stopped answering after {ReportText.Size(BytesRead)}: {problem}", failed: true);
                    return false;
                }
            }
            finally { Interlocked.Exchange(ref waitingSince, 0); }
            var ms = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            var late = ms >= SlowMs;
            slowest = Math.Max(slowest, ms);
            if (late) Slow++;
            if (got < want) Errors++;
            Interlocked.Add(ref read, got);
            (bytes[piece], time[piece]) = (bytes[piece] + got, time[piece] + ms);
            lock (gate)
            {
                speeds[piece] = bytes[piece] / 1000 / Math.Max(0.001, time[piece]);
                bad[piece] |= got < want;
                slow[piece] |= late;
            }
            if (Errors >= MaxErrors)
            {
                Stop($"Stopped after {MaxErrors} read errors" + (problem is null ? "." : ": " + problem), failed: true);
                return false;
            }
            at += want;
        }
        return true;
    }

    /// <summary>The errors of a disk that is no longer there, as against one bad spot on it.</summary>
    internal static bool IsGone(int hresult) => (hresult & 0xFFFF) is 2 or 3 or 6 or 21 or 31 or 55 or 433 or 1167 or 1617;

    /// <summary>Reading past Windows' cache needs memory that starts on a sector's boundary.</summary>
    private static Memory<byte> Aligned()
    {
        var array = GC.AllocateUninitializedArray<byte>(Block + 4096, pinned: true);
        var skip = (int)((4096 - Marshal.UnsafeAddrOfPinnedArrayElement(array, 0) % 4096) % 4096);
        return array.AsMemory(skip, Block);
    }

    public void Dispose() => Stop("Stopped.");

    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

    private sealed class RawDisk : IDiskSource
    {
        private readonly SafeFileHandle handle;

        public RawDisk(DiskHealth disk)
        {
            // Read access only (0x80000000), shared with everyone; no buffering (0x20000000).
            handle = CreateFileW($@"\\.\PhysicalDrive{int.Parse(disk.Number, CultureInfo.InvariantCulture)}", 0x80000000, 7, 0, 3, 0x20000000, 0);
            if (handle.IsInvalid) throw Error();
            if (!DeviceIoControl(handle, 0x7405C, 0, 0, out var size, 8, out _, 0)) throw Error(); // IOCTL_DISK_GET_LENGTH_INFO
            Size = size;
            // A stick taken out can give its number to another disk.
            if (disk.Size > 0 && Math.Abs(size - disk.Size) > disk.Size / 100) { handle.Dispose(); throw new IOException("The disks have changed. Press Refresh first."); }
        }

        private IOException Error()
        {
            var code = Marshal.GetLastPInvokeError();
            handle.Dispose();
            return new(code == 5 ? "Reading a whole disk needs administrator." : new System.ComponentModel.Win32Exception(code).Message);
        }

        public long Size { get; }

        public int Read(Memory<byte> into, long offset) => RandomAccess.Read(handle, into.Span, offset);

        public void Dispose() => handle.Dispose();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint mode, uint flags, nint template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, nint input, int inputSize, out long output, int outputSize, out int returned, nint overlapped);
    }
}
