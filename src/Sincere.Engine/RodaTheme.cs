using System.Text.Json;

namespace Sincere.Engine;

/// <summary>Roda's own themes.</summary>
public enum RodaTheme { Dark, Light, Glass, MetalLight, MetalDark }

/// <summary>Which theme Roda's settings name. Follows Roda.Common's ThemeNames.</summary>
public static class RodaThemes
{
    /// <summary>The theme a saved name stands for. Old names, and themes Sincere does not know, are Dark: Roda's base.</summary>
    public static RodaTheme Named(string? saved) => saved?.Trim().ToLowerInvariant() switch
    {
        "light" or "ianitor light" => RodaTheme.Light,
        "glass" => RodaTheme.Glass,
        "metal light" => RodaTheme.MetalLight,
        "metal dark" => RodaTheme.MetalDark,
        _ => RodaTheme.Dark,
    };

    /// <summary>Null when the text is not whole settings, as while Roda is writing them.</summary>
    public static RodaTheme? FromSettings(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (d.RootElement.ValueKind != JsonValueKind.Object) return null;
            return Named(d.RootElement.TryGetProperty("Theme", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null);
        }
        catch (JsonException) { return null; }
    }
}
