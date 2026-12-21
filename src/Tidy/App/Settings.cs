using System.Text.Json;
using Tidy.Core;

namespace Tidy.App;

/// Your choices, in %LOCALAPPDATA%\Tidy\settings.json. Everything automatic starts switched off.
public sealed record Settings
{
    public bool NameScreenshots { get; init; }
    public bool RenameDownloads { get; init; }
    public bool SortDownloads { get; init; }
    public int SortAfterSeconds { get; init; } = 30;
    public bool ShowNotices { get; init; } = true;
    public bool Welcomed { get; init; }

    public bool AnythingAutomatic => NameScreenshots || RenameDownloads || SortDownloads;
    public AutomaticOptions Automatic => new(NameScreenshots, RenameDownloads, SortDownloads, TimeSpan.FromSeconds(SortAfterSeconds));

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load(string dir)
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(dir, "settings.json"))) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string dir)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "settings.json"), JsonSerializer.Serialize(this, Json));
    }
}
