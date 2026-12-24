using System.Text;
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

    /// <summary>Saves the check. An older file is replaced only when the new one is complete on the disk.</summary>
    public static void Save(string path, CheckReport report) => SaveText(path, ToJson(report));

    /// <summary>Saves a text file in the same safe way: a crash or a full disk leaves the older file as it was.</summary>
    public static void SaveText(string path, string text)
    {
        // Nothing to protect. This is also the way for names that are not files, such as NUL.
        if (!File.Exists(path)) { File.WriteAllText(path, text); return; }
        var part = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(Encoding.UTF8.GetBytes(text));
                file.Flush(flushToDisk: true);
            }
            File.Move(part, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public static CheckReport FromJson(string json)
    {
        var report = JsonSerializer.Deserialize<CheckReport>(json, Options) ?? throw new JsonException("The file is empty.");
        return report.Schema == CheckReport.CurrentSchema
            ? report
            : throw new JsonException($"The file is version {report.Schema}; this sincere reads version {CheckReport.CurrentSchema}.");
    }
}
