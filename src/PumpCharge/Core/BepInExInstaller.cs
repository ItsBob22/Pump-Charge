using System.IO;
using System.IO.Compression;

namespace PumpCharge.Core;

public static class BepInExInstaller
{
    public const string PackVersion = "5.4.2305";
    private const string PackUrl = $"https://thunderstore.io/package/download/BepInEx/BepInExPack/{PackVersion}/";
    private const string PackRoot = "BepInExPack/";

    private static string PackPath(string cacheDir) => Path.Combine(cacheDir, $"BepInExPack-{PackVersion}.zip");

    public static string? FindCachedPack(string cacheDir) =>
        File.Exists(PackPath(cacheDir)) ? PackPath(cacheDir) : null;

    public static async Task<string> DownloadAsync(string cacheDir)
    {
        var zip = PackPath(cacheDir);
        if (File.Exists(zip)) return zip;

        Directory.CreateDirectory(cacheDir);
        var partial = zip + ".part";
        await Web.DownloadAsync(PackUrl, partial);
        File.Move(partial, zip, overwrite: true);
        return zip;
    }

    public static void InstallToProfile(string packZip, Profile profile)
    {
        var root = Path.GetFullPath(profile.Root) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(packZip);

        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (!name.StartsWith(PackRoot + "BepInEx/", StringComparison.Ordinal) || name.EndsWith('/')) continue;

            var target = Path.GetFullPath(Path.Combine(root, name[PackRoot.Length..]));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Unsafe path in archive: {entry.FullName}");

            if (name.Contains("/config/") && File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
        Directory.CreateDirectory(profile.PluginsPath);
        if (!profile.HasBepInEx) throw new InvalidDataException("The BepInEx pack is missing its preloader.");
    }

    public static bool HasDoorstop(string gamePath) => File.Exists(Path.Combine(gamePath, "winhttp.dll"));

    public static void EnsureDoorstop(string packZip, string gamePath)
    {
        if (HasDoorstop(gamePath))
        {
            RequireDoorstop4(gamePath);
            return;
        }

        using var zip = ZipFile.OpenRead(packZip);
        foreach (var file in new[] { ".doorstop_version", "doorstop_config.ini", "winhttp.dll" })
        {
            var entry = zip.GetEntry(PackRoot + file)
                ?? throw new InvalidDataException($"The BepInEx pack is missing {file}.");
            var target = Path.Combine(gamePath, file);
            if (file == "doorstop_config.ini")
            {
                using var reader = new StreamReader(entry.Open());
                var ini = reader.ReadToEnd().Replace("\nenabled = true", "\nenabled = false");
                File.WriteAllText(target, ini);
            }
            else
            {
                entry.ExtractToFile(target, overwrite: true);
            }
        }
    }

    public static void RequireDoorstop4(string gamePath)
    {
        var file = Path.Combine(gamePath, ".doorstop_version");
        var version = File.Exists(file) ? File.ReadAllText(file).Trim() : "unknown";
        if (!version.StartsWith("4.", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The game folder has an incompatible winhttp.dll (Doorstop {version}). Remove it, then try again.");
        }
    }
}
