using System.IO;
using Microsoft.Win32;

namespace PumpCharge.Core;

public sealed record GameInstall(string Path, string BuildId);

public static class GameLocator
{
    public const string AppId = "1229490";
    public const string ExeName = "ULTRAKILL.exe";

    public static string? FindSteam()
    {
        var path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return path is not null && File.Exists(Path.Combine(path, "steam.exe")) ? Path.GetFullPath(path) : null;
    }

    public static GameInstall? FindInSteam(string steamPath)
    {
        var file = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(file)) return null;

        var libraries = VdfNode.Parse(File.ReadAllText(file))["libraryfolders"];
        if (libraries is null) return null;
        return libraries.Children.Values
            .Select(l => l["path"]?.Value)
            .OfType<string>()
            .Select(FromLibrary)
            .FirstOrDefault(g => g is not null);
    }

    public static GameInstall? FromGameFolder(string gamePath)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gamePath));
        var library = Directory.GetParent(full)?.Parent?.Parent?.FullName;
        var install = library is null ? null : FromLibrary(library);
        return string.Equals(install?.Path, full, StringComparison.OrdinalIgnoreCase) ? install : null;
    }

    private static GameInstall? FromLibrary(string library)
    {
        var steamapps = Path.Combine(library, "steamapps");
        var manifest = Path.Combine(steamapps, $"appmanifest_{AppId}.acf");
        if (!File.Exists(manifest)) return null;

        var app = VdfNode.Parse(File.ReadAllText(manifest))["AppState"];
        if (app?["installdir"]?.Value is not { } dir) return null;

        var path = Path.GetFullPath(Path.Combine(steamapps, "common", dir));
        return File.Exists(Path.Combine(path, ExeName))
            ? new GameInstall(path, app["buildid"]?.Value ?? "unknown")
            : null;
    }
}
