using System.IO;
using System.Text.Json;

namespace LogiGadget;

public record Settings(double Left, double Top)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LogiGadget", "settings.json");

    public static Settings? Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
