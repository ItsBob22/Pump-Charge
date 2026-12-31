using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace PumpCharge.Core;

public sealed partial class ModImporter(ModLibrary library)
{
    private sealed record Item(string Path, Func<Stream> Open);

    [GeneratedRegex(@"^(?<id>.+?)-\d+\.\d+\.\d+( ?\(\d+\))?$")]
    private static partial Regex VersionedName();

    public string Import(string source)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        if (Directory.Exists(full))
        {
            RequireOutsideProfile(full);
            var files = Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)
                .Select(f => new Item(Path.GetRelativePath(full, f).Replace('\\', '/'), () => File.OpenRead(f)));
            return ImportPackage(Path.GetFileName(full), files.ToList());
        }

        switch (Path.GetExtension(full).ToLowerInvariant())
        {
            case ".zip":
                using (var zip = ZipFile.OpenRead(full))
                {
                    var files = zip.Entries
                        .Select(e => new Item(e.FullName.Replace('\\', '/'), e.Open))
                        .Where(i => !i.Path.EndsWith('/'));
                    return ImportPackage(Path.GetFileNameWithoutExtension(full), files.ToList());
                }
            case ".dll":
                RequireOutsideProfile(full);
                return ImportDll(full);
            case ".cfg":
                RequireOutsideProfile(full);
                return ImportConfig(full);
            default:
                throw new InvalidDataException($"{Path.GetFileName(full)} isn't a .zip, .dll, .cfg or folder.");
        }
    }

    private string ImportPackage(string sourceName, List<Item> items)
    {
        items = Unwrap(items);
        if (items.Any(i => FileName(i.Path).Equals("BepInEx.Preloader.dll", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"{sourceName} is BepInEx itself, which Pump Charge already manages.");

        ModMetadata? manifest = null;
        if (items.FirstOrDefault(i => i.Path == "manifest.json") is { } entry)
        {
            using var reader = new StreamReader(entry.Open());
            manifest = ModMetadata.FromManifest(reader.ReadToEnd());
        }

        var hasModFiles = items.Any(i =>
            IsRouted(i.Path) || i.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        if (manifest is null && !hasModFiles)
            throw new InvalidDataException($"No BepInEx mod found in {sourceName}.");

        var id = PackageId(sourceName, manifest);
        Install(id, items.Select(i => i with { Path = Route(i.Path, id) }));
        return manifest?.Name ?? id;
    }

    private string ImportDll(string file)
    {
        var info = AssemblyInfo.Read(file);
        if (!info.IsManaged)
        {
            throw new InvalidDataException(
                $"{Path.GetFileName(file)} isn't a .NET DLL, so BepInEx can't load it on its own.");
        }

        var id = SafeId(Path.GetFileNameWithoutExtension(file));
        var folder = info.IsPatcher ? "patchers" : "plugins";
        Install(id, [new Item($"{folder}/{id}/{Path.GetFileName(file)}", () => File.OpenRead(file))],
            alsoReplaces: Path.GetFileName(file));
        return info.Plugin?.Name ?? id;
    }

    private string ImportConfig(string file)
    {
        var name = Path.GetFileName(file);
        var target = Path.Combine(library.BepInExPath, "config", name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) File.Copy(target, target + ".bak", overwrite: true);
        File.Copy(file, target, overwrite: true);
        return name;
    }

    private void Install(string id, IEnumerable<Item> items, string? alsoReplaces = null)
    {
        Directory.CreateDirectory(library.Profile.Root);
        var staging = Path.Combine(library.Profile.Root, $".import-{Guid.NewGuid():N}");
        try
        {
            foreach (var item in items)
            {
                var target = Path.GetFullPath(Path.Combine(staging, item.Path));
                if (!target.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Unsafe path in archive: {item.Path}");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = item.Open();
                using var output = File.Create(target);
                input.CopyTo(output);
            }

            var replaced = library.List()
                .Where(m => Same(m.Id, id) || Same(m.Id, alsoReplaces))
                .ToList();
            foreach (var mod in replaced) library.Remove(mod.Id);

            foreach (var folder in ModLibrary.ModFolders)
            {
                var from = Path.Combine(staging, folder, id);
                if (Directory.Exists(from))
                    MoveInto(from, Path.Combine(library.BepInExPath, folder, id), overwrite: true);
            }
            var config = Path.Combine(staging, "config");
            if (Directory.Exists(config))
                MoveInto(config, Path.Combine(library.BepInExPath, "config"), overwrite: false);

            if (replaced.Count > 0 && replaced.All(m => !m.Enabled)) library.SetEnabled(id, false);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void MoveInto(string from, string to, bool overwrite)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).ToList())
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            if (!overwrite && File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(file, target, overwrite);
        }
    }

    private static List<Item> Unwrap(List<Item> items)
    {
        while (items.Count > 0 && items[0].Path.IndexOf('/') is > 0 and var slash)
        {
            var prefix = items[0].Path[..(slash + 1)];
            if (IsRouted(prefix) || !items.All(i => i.Path.StartsWith(prefix, StringComparison.Ordinal))) break;
            items = items.Select(i => i with { Path = i.Path[prefix.Length..] }).ToList();
        }
        const string bepInEx = "BepInEx/";
        return items.Select(i => i.Path.StartsWith(bepInEx, StringComparison.OrdinalIgnoreCase)
            ? i with { Path = i.Path[bepInEx.Length..] }
            : i).ToList();
    }

    private static string Route(string path, string id)
    {
        if (!IsRouted(path)) return $"plugins/{id}/{path}";
        var slash = path.IndexOf('/');
        var folder = path[..slash].ToLowerInvariant();
        return folder == "config" ? "config" + path[slash..] : $"{folder}/{id}{path[slash..]}";
    }

    private static bool IsRouted(string path)
    {
        var slash = path.IndexOf('/');
        if (slash < 0) return false;
        var folder = path[..slash].ToLowerInvariant();
        return folder == "config" || ModLibrary.ModFolders.Contains(folder);
    }

    private static string PackageId(string sourceName, ModMetadata? manifest)
    {
        var match = VersionedName().Match(sourceName);
        var name = match.Success ? match.Groups["id"].Value : sourceName;
        var fileNameIdentifiesMod = manifest is null
            || Same(name, manifest.Name)
            || name.EndsWith("-" + manifest.Name, StringComparison.OrdinalIgnoreCase);
        return SafeId(fileNameIdentifiesMod ? name : manifest!.Name);
    }

    private static string SafeId(string name)
    {
        var id = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        return id.Length > 0 ? id : throw new InvalidDataException("The mod has no usable name.");
    }

    private void RequireOutsideProfile(string path)
    {
        var inside = Path.GetFullPath(library.BepInExPath) + Path.DirectorySeparatorChar;
        if ((path + Path.DirectorySeparatorChar).StartsWith(inside, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{Path.GetFileName(path)} is already in the mods folder.");
    }

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
