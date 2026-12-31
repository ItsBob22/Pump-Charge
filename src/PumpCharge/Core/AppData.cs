using System.IO;
using System.Text.Json;

namespace PumpCharge.Core;

public sealed class Settings
{
    public string? GamePath { get; set; }
    public string? ActiveProfile { get; set; }
}

public sealed class AppData(string root)
{
    private const string FolderName = "PumpCharge";
    private const string FormerFolderName = "UltraManager";

    public static AppData Default { get; } =
        new(Locate(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));

    public static string Locate(string parent)
    {
        var current = Path.Combine(parent, FolderName);
        var old = Path.Combine(parent, FormerFolderName);
        if (Directory.Exists(current) || !Directory.Exists(old)) return current;
        try
        {
            Directory.Move(old, current);
            return current;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return old;
        }
    }

    public string CacheDir => Path.Combine(root, "cache");
    public string ProfilesDir => Path.Combine(root, "profiles");
    private string SettingsFile => Path.Combine(root, "settings.json");

    public Settings LoadSettings()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return new();
        }
    }

    public void Save(Settings settings)
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(SettingsFile, JsonSerializer.Serialize(settings));
    }
}
