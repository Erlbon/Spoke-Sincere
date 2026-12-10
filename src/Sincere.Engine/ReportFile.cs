using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sincere.Engine;

public static class ReportFile
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        IgnoreReadOnlyProperties = true,
    };

    public static string ToJson(CheckReport report) => JsonSerializer.Serialize(report, Options);

    public static CheckReport FromJson(string json)
    {
        var report = JsonSerializer.Deserialize<CheckReport>(json, Options) ?? throw new JsonException("The file is empty.");
        return report.Schema == CheckReport.CurrentSchema
            ? report
            : throw new JsonException($"The file is version {report.Schema}; this sincere reads version {CheckReport.CurrentSchema}.");
    }
}
