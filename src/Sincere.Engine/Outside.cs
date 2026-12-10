using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace Sincere.Engine;

/// <summary>How the internet sees this PC: its outside address, and where a GeoIP list puts that address.</summary>
public sealed record Outside(string Ip, string? Place, string? Provider)
{
    public const string Service = "ipinfo.io";

    /// <summary>The service learns this PC's address, as every site does; nothing else is sent. Throws HttpRequestException in plain words.</summary>
    public static async Task<Outside> Ask(CancellationToken stop = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 64 * 1024 };
        try
        {
            using var answer = await http.GetAsync($"https://{Service}/json", stop).ConfigureAwait(false);
            if ((int)answer.StatusCode == 429) throw new HttpRequestException($"{Service} has had too many questions from this address today.");
            if (!answer.IsSuccessStatusCode) throw new HttpRequestException($"{Service} answered with error {(int)answer.StatusCode}.");
            return Parse(await answer.Content.ReadAsStringAsync(stop).ConfigureAwait(false)) ?? throw new HttpRequestException($"{Service} gave an answer Sincere does not understand.");
        }
        catch (HttpRequestException e) when (e.InnerException is not null) { throw new HttpRequestException($"{Service} could not be reached."); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new HttpRequestException($"{Service} did not answer."); }
    }

    internal static Outside? Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.ValueKind != JsonValueKind.Object) return null;
            string? Text(string name) => d.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && s.Trim().Length > 0 ? s.Trim() : null;
            if (!System.Net.IPAddress.TryParse(Text("ip"), out var ip)) return null;
            var (city, region) = (Text("city"), Text("region"));
            return new(ip.ToString(), Hw.Join(", ", city, region == city ? null : region, Country(Text("country"))), Text("org"));
        }
        catch (JsonException) { return null; }
    }

    private static string? Country(string? code)
    {
        if (code is null) return null;
        try { return new RegionInfo(code).EnglishName; }
        catch (ArgumentException) { return code; }
    }
}
