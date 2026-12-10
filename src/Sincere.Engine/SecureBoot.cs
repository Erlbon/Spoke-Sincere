using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Sincere.Engine;

public sealed record KnownCertificate(string Key, string Name, string Cn, string Thumb, string Use);

public sealed record FirmwareCertificate(string? Key, string Name, string? Thumb, string? Until, bool ByName);

/// <summary>Which boot sticks this PC starts, from the firmware's own lists. Ported from Ianitor (730A).</summary>
public sealed record SecureBootCheck
{
    public bool Read { get; init; }
    public string Why { get; init; } = "";
    public bool? On { get; init; }
    public bool SetupMode { get; init; }
    public bool AuditMode { get; init; }
    public bool DeployedMode { get; init; }
    public IReadOnlyList<FirmwareCertificate> Pk { get; init; } = [];
    public IReadOnlyList<FirmwareCertificate> Kek { get; init; } = [];
    public IReadOnlyList<FirmwareCertificate> Db { get; init; } = [];
    public IReadOnlyList<FirmwareCertificate> Dbx { get; init; } = [];
    public string BlockedFiles { get; init; } = "0";
    public int MinimumVersions { get; init; }

    private bool Has(string key) => Db.Any(c => c.Key == key);
    public bool Revoked2011 => Dbx.Any(c => c.Key == "pca2011");
    public bool Open => On == false || SetupMode;
    public bool Uefi2011 => Has("uefi2011") && Dbx.All(c => c.Key != "uefi2011");
    public bool Uefi2023 => Has("uefi2023");
    public bool Windows2011 => Open || Has("pca2011") && !Revoked2011;
    public bool Windows2023 => Open || Has("win2023");
    public bool Linux => Open || Uefi2011 || Uefi2023;

    public (string Text, bool Warn) Mode() => this switch
    {
        { Read: false, On: true } => ("On (the mode is in the firmware lists, not readable here)", false),
        { SetupMode: true } => ("Setup Mode: no platform key is set, so any stick starts and anyone can add keys", true),
        { On: false } => ("Off: any USB stick can start", false),
        { Read: false } => ("Not available", false),
        { AuditMode: true } => ("Audit Mode: Secure Boot checks are written to a log but nothing is blocked", true),
        { DeployedMode: true } => ("On, Deployed mode (keys set and locked, normal)", false),
        { On: true } => ("On, User mode (keys set, normal)", false),
        _ => ("Not available", false),
    };

    /// <summary>Each kind of stick: what it is, whether it starts (in words), and the same as a value; null when not known.</summary>
    public IReadOnlyList<(string Label, string Text, bool? Starts)> Verdict()
    {
        const string w11 = "Windows, signing 2011", w23 = "Windows, signing 2023", linux = "Linux stick", own = "A stick built by Ianitor";
        if (Open)
        {
            var why = SetupMode ? "Setup Mode" : "Secure Boot is off";
            return [(w11, "Yes - " + why, true), (w23, "Yes - " + why, true), (linux, "Yes - " + why, true), (own, why + ": either signing starts.", true)];
        }
        if (!Read) return [(w11, "Not available", null), (w23, "Not available", null), (linux, "Not available", null)];

        static string Say(bool yes, string why) => (yes ? "Yes" : "No") + (why.Length > 0 ? " - " + why : "");
        return
        [
            (w11, Say(Windows2011, Revoked2011 ? "blocked by Microsoft's revoked list (update KB5025885)" : Windows2011 ? "" : "Windows Production PCA 2011 is not in db"), Windows2011),
            (w23, Say(Windows2023, Windows2023 ? "" : "Windows UEFI CA 2023 is not in db"), Windows2023),
            (linux, Say(Linux, (Uefi2011, Uefi2023) switch
            {
                (true, true) => "Microsoft UEFI CA 2011 and 2023 are allowed",
                (true, false) => "Microsoft UEFI CA 2011 is allowed",
                (false, true) => "only Microsoft UEFI CA 2023: an older shim (2011) will not start",
                _ => "turn on \"Allow Microsoft 3rd party UEFI CA\" in the firmware setup, or turn Secure Boot off",
            }), Linux),
            (own, (Windows2011, Windows2023) switch
            {
                (true, true) => "Either signing starts here. 2011 (the default) also starts older PCs.",
                (false, true) => "Only a stick built with signing 2023 starts here.",
                (true, false) => "Only a stick built with signing 2011 (the default) starts here.",
                _ => "Neither signing starts with Secure Boot on: turn Secure Boot off in the firmware setup.",
            }, Windows2011 || Windows2023),
        ];
    }

    /// <summary>A few words for the summary, or null when nothing is known.</summary>
    public string? Short() => SetupMode ? "Setup Mode, any stick" : On == false ? "off, any stick" : !Read ? null
        : (Windows2011, Windows2023) switch { (true, true) => "2011 + 2023 sticks", (false, true) => "only 2023 sticks", (true, false) => "only 2011 sticks", _ => "no Windows stick" };
}

public static class SecureBootReader
{
    private static readonly Guid Global = new("8be4df61-93ca-11d2-aa0d-00e098032b8c");
    private static readonly Guid Image = new("d719b2cb-3d3a-4596-a3bc-dad00e67656f");
    private static readonly Guid X509 = new("a5c059a1-94e4-4aa7-87b5-ab155c2bf072");
    private static readonly Guid Sha256 = new("c1c41626-504c-4092-aca9-41f936934328");
    /// <summary>Microsoft's version floors for boot programs stand among the blocked files, under this owner.</summary>
    private static readonly Guid Floors = new("9d132b6c-59d5-4388-ab1c-185cfcb2eb92");

    public static readonly IReadOnlyList<KnownCertificate> Known =
    [
        new("pca2011", "Windows Production PCA 2011", "Microsoft Windows Production PCA 2011", "580A6F4CC4E4B669B9EBDC1B2B3E087B80D0678D", "Windows install sticks (signed 2011)"),
        new("win2023", "Windows UEFI CA 2023", "Windows UEFI CA 2023", "45A0FA32604773C82433C3B7D59E7466B3AC0C67", "Windows install sticks (signed 2023)"),
        new("uefi2011", "Microsoft UEFI CA 2011", "Microsoft Corporation UEFI CA 2011", "46DEF63B5CE61CF8BA0DE2E6639C1019D0ED14F3", "Linux (shim), other makers' tools"),
        new("uefi2023", "Microsoft UEFI CA 2023", "Microsoft UEFI CA 2023", "B5EEB4A6706048073F0ED296E7F580A790B59EAA", "Linux (newer shim), other makers' tools"),
        new("orom2023", "Option ROM UEFI CA 2023", "Microsoft Option ROM UEFI CA 2023", "3FB39E2B8BD183BF9E4594E72183CA60AFCD4277", "graphics / network card firmware"),
        new("kek2011", "Microsoft KEK CA 2011", "Microsoft Corporation KEK CA 2011", "31590BFD89C9D74ED087DFAC66334B3931254B30", "lets Windows Update change db / dbx"),
        new("kek2023", "Microsoft KEK 2K CA 2023", "Microsoft Corporation KEK 2K CA 2023", "459AB6FB5E284D272D5E3E6ABC8ED663829D632B", "lets Windows Update change db / dbx after 2026"),
    ];

    public static SecureBootCheck Read(Board board)
    {
        SecureBootCheck Not(string why) => new() { Why = why, On = board.SecureBoot };
        const string bios = "This PC started in BIOS mode: Secure Boot does not apply, and the lists cannot be read.";
        if (board.Firmware == "BIOS") return Not(bios);
        _ = RtlAdjustPrivilege(22, true, false, out _); // SeSystemEnvironmentPrivilege
        var (db, error) = Variable("db", Image);
        var (pk, _) = Variable("PK", Global);
        if (error == 1314) return Not("Not readable here. Run Sincere as administrator.");
        if (error == 1) return Not(bios);
        if (db is null && pk is null) return Not($"The firmware gave no Secure Boot lists (error {error}).");

        bool? Flag(string name) => Variable(name, Global).Bytes is { Length: > 0 } b ? b[0] == 1 : null;
        var dbx = Parse(Variable("dbx", Image).Bytes ?? []);
        return new()
        {
            Read = true,
            On = Flag("SecureBoot") ?? board.SecureBoot,
            SetupMode = Flag("SetupMode") == true, AuditMode = Flag("AuditMode") == true, DeployedMode = Flag("DeployedMode") == true,
            Pk = Certificates(Parse(pk ?? [])), Kek = Certificates(Parse(Variable("KEK", Global).Bytes ?? [])), Db = Certificates(Parse(db ?? [])), Dbx = Certificates(dbx),
            BlockedFiles = dbx.Count(e => e.Type == Sha256 && e.Owner != Floors).ToString(CultureInfo.InvariantCulture),
            MinimumVersions = dbx.Count(e => e.Type == Sha256 && e.Owner == Floors),
        };
    }

    /// <summary>A chain of EFI signature lists. A broken one ends the reading; what came before is kept.</summary>
    internal static List<(Guid Type, Guid Owner, byte[] Data)> Parse(ReadOnlySpan<byte> bytes)
    {
        var found = new List<(Guid, Guid, byte[])>();
        while (bytes.Length >= 28)
        {
            var type = new Guid(bytes[..16]);
            long size = BitConverter.ToUInt32(bytes[16..]), header = BitConverter.ToUInt32(bytes[20..]), each = BitConverter.ToUInt32(bytes[24..]);
            if (size < 28 || size > bytes.Length || each < 16) break;
            for (var at = 28 + header; at + each <= size; at += each)
                found.Add((type, new Guid(bytes.Slice((int)at, 16)), bytes.Slice((int)at + 16, (int)each - 16).ToArray()));
            bytes = bytes[(int)size..];
        }
        return found;
    }

    private static List<FirmwareCertificate> Certificates(IEnumerable<(Guid Type, Guid Owner, byte[] Data)> entries) => entries.Where(e => e.Type == X509).Select(e =>
    {
        try
        {
            using var c = X509CertificateLoader.LoadCertificate(e.Data);
            var cn = c.GetNameInfo(X509NameType.SimpleName, false);
            var byThumb = Known.FirstOrDefault(k => k.Thumb == c.Thumbprint);
            var known = byThumb ?? Known.FirstOrDefault(k => k.Cn == cn);
            return new FirmwareCertificate(known?.Key, known?.Name ?? cn, c.Thumbprint, c.NotAfter.ToString("d MMM yyyy", CultureInfo.InvariantCulture), known is not null && byThumb is null);
        }
        catch (CryptographicException) { return new FirmwareCertificate(null, "Unreadable certificate", null, null, false); }
    }).ToList();

    private static (byte[]? Bytes, int Error) Variable(string name, Guid guid)
    {
        for (var size = 8192; ; size *= 4)
        {
            var buffer = new byte[size];
            var n = GetFirmwareEnvironmentVariableEx(name, guid.ToString("B"), buffer, size, IntPtr.Zero);
            var error = Marshal.GetLastPInvokeError();
            if (n > 0) return (buffer[..n], 0);
            if (error != 122 || size > 4_000_000) return (null, error); // 122: the buffer is too small
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFirmwareEnvironmentVariableExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFirmwareEnvironmentVariableEx(string name, string guid, byte[] buffer, int size, IntPtr attributes);

    [DllImport("ntdll.dll")] private static extern int RtlAdjustPrivilege(int privilege, [MarshalAs(UnmanagedType.U1)] bool enable, [MarshalAs(UnmanagedType.U1)] bool thread, [MarshalAs(UnmanagedType.U1)] out bool was);
}
