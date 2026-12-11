using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sincere.Engine;

/// <summary>
/// Disk health through Windows' own storage commands, as Ianitor's Health tool does. The counters (temperature, wear,
/// errors, hours) need administrator rights; without them each disk still gives its model and health.
/// </summary>
public static class DiskReader
{
    private const string Script = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
        $out = @(Get-PhysicalDisk | ForEach-Object {
            $d = $_; $c = $null; $e = ''
            try { $c = $d | Get-StorageReliabilityCounter -ErrorAction Stop } catch { $e = $_.Exception.Message }
            [ordered]@{
                Number = [string]$d.DeviceId; Model = [string]$d.FriendlyName; Serial = ([string]$d.SerialNumber).Trim()
                Firmware = [string]$d.FirmwareVersion; Bus = [string]$d.BusType; Media = [string]$d.MediaType
                Location = [string]$d.PhysicalLocation; Size = [long]$d.Size
                Health = [string]$d.HealthStatus; Status = [string]($d.OperationalStatus -join ', ')
                CountersRead = ($null -ne $c); CountersError = $e
                TemperatureC = $c.Temperature; TemperatureMaxC = $c.TemperatureMax
                WearPercent = $c.Wear; PowerOnHours = $c.PowerOnHours
                ReadErrors = $c.ReadErrorsTotal; ReadErrorsUncorrected = $c.ReadErrorsUncorrected
                WriteErrors = $c.WriteErrorsTotal; WriteErrorsUncorrected = $c.WriteErrorsUncorrected
            }
        })
        ConvertTo-Json -InputObject $out -Compress -Depth 3
        """;

    public static IReadOnlyList<DiskHealth> Read(TimeSpan? timeout = null)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        // PowerShell 7's module path would hide Windows PowerShell's own modules.
        info.Environment.Remove("PSModulePath");
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)) })
            info.ArgumentList.Add(a);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Windows PowerShell did not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        // A dying disk can leave Windows waiting for it; the rest of the check must still come out.
        var limit = timeout ?? TimeSpan.FromSeconds(60);
        if (!process.WaitForExit(limit))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"Windows gave no answer about the disks in {limit.TotalSeconds:0} seconds. A failing disk can cause this.");
        }
        if (process.ExitCode != 0) throw new InvalidOperationException("Get-PhysicalDisk failed: " + errors.Result);
        var links = PciLinks.Disks();
        return Parse(output.Result).Select(d => d.Bus == "NVMe" && links.TryGetValue(d.Number, out var link) ? d with { Link = link } : d).ToList();
    }

    internal static IReadOnlyList<DiskHealth> Parse(string json)
    {
        var disks = JsonSerializer.Deserialize<List<DiskHealth>>(json) ?? [];
        return disks.OrderBy(d => int.TryParse(d.Number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue).ToList();
    }
}
