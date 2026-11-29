using System.Text.Json;

namespace LeagueFrame;

internal enum Effect { Black, Aurora, Audio, Health }
internal sealed class Settings
{
    internal static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LeagueFrame");
    internal static string FilePath => Path.Combine(DirectoryPath, "settings.json");
    public Effect Effect { get; set; } = Effect.Black;
    public bool Enabled { get; set; } = true;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public int Brightness { get; set; } = 35;
    public string? MonitorDevice { get; set; }
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }
    internal static Settings Load()
    {
        try
        {
            var result = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            result.Width = Math.Clamp(result.Width, 640, 7680);
            result.Height = Math.Clamp(result.Height, 360, 4320);
            result.Brightness = Math.Clamp(result.Brightness, 5, 100);
            if (!Enum.IsDefined(result.Effect)) result.Effect = Effect.Black;
            return result;
        }
        catch { return new(); }
    }
    internal void Save()
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
