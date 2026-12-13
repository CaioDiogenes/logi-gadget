using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace LogiGadget;

public record UsageWindow(
    [property: JsonPropertyName("used_percentage")] double UsedPercentage,
    [property: JsonPropertyName("resets_at")] long ResetsAt,
    [property: JsonPropertyName("updated_at")] long UpdatedAt);

/// <summary>Plan usage saved by claude-statusline.js while Claude Code is in use.</summary>
public record ClaudeUsage(
    [property: JsonPropertyName("five_hour")] UsageWindow? FiveHour,
    [property: JsonPropertyName("seven_day")] UsageWindow? SevenDay)
{
    public static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LogiGadget", "claude-usage.json");

    public static ClaudeUsage? Load(string path)
    {
        try { return JsonSerializer.Deserialize<ClaudeUsage>(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}

/// <summary>One usage row. Exposes the same properties as a device row, so they share a template.</summary>
public sealed class UsageViewModel(string name, string icon, UsageWindow usage)
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    private readonly TimeSpan _untilReset = DateTimeOffset.FromUnixTimeSeconds(usage.ResetsAt) - DateTimeOffset.Now;
    private readonly DateTimeOffset _updatedAt = DateTimeOffset.FromUnixTimeSeconds(usage.UpdatedAt).ToLocalTime();

    private bool HasReset => _untilReset <= TimeSpan.Zero;

    public string ShortName => name;
    public string FullName => $"{name} plan limit, updated {_updatedAt:g}";
    public string Icon => icon;
    public int Level => HasReset ? 0 : (int)Math.Clamp(Math.Round(usage.UsedPercentage), 0, 100);
    public string LevelText => HasReset ? "–" : $"{Level}% used";
    public double RowOpacity => HasReset ? 0.45 : 1;
    public Brush LevelBrush => Level >= 80 ? Palette.Red : Level >= 60 ? Palette.Amber : Palette.Green;

    public string Detail
    {
        get
        {
            if (HasReset) return "Limit has reset";
            var left = _untilReset.TotalDays >= 1 ? $"{_untilReset.Days} d {_untilReset.Hours} h"
                : _untilReset.TotalHours >= 1 ? $"{_untilReset.Hours} h {_untilReset.Minutes} min"
                : $"{Math.Max(1, _untilReset.Minutes)} min";
            var age = DateTimeOffset.Now - _updatedAt;
            var asOf = age < StaleAfter ? "" : age.TotalDays < 1 ? $" · as of {_updatedAt:t}" : $" · as of {_updatedAt:d}";
            return $"Resets in {left}{asOf}";
        }
    }
}
