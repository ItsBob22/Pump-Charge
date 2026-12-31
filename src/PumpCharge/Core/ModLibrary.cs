using System.IO;

namespace PumpCharge.Core;

public sealed record ModInfo(
    string Id, string Name, string Version, string Description, bool Enabled, string Warning = "");

public sealed class ModLibrary(Profile profile)
{
    public const string DisabledSuffix = ".disabled";
    private const string ManifestName = "manifest.json";

    public static readonly string[] ModFolders = ["plugins", "patchers", "monomod", "core"];
    private static readonly string[] LooseDllFolders = ["plugins", "patchers"];

    public Profile Profile { get; } = profile;
    public string BepInExPath => Path.Combine(Profile.Root, "BepInEx");

    private sealed record InstalledMod(
        ModInfo Info, IReadOnlyList<string> Dependencies, IReadOnlyList<AssemblyInfo> Assemblies);

    public IReadOnlyList<ModInfo> List()
    {
        var mods = Scan();
        return mods.Select(m => m.Info with { Warning = MissingDependencies(m, mods) }).ToList();
    }

    public IReadOnlyDictionary<string, string> TypeOwners()
    {
        var owners = new Dictionary<string, string>();
        foreach (var mod in Scan().Where(m => m.Info.Enabled))
        {
            foreach (var type in mod.Assemblies.SelectMany(a => a.TypeNames)) owners.TryAdd(type, mod.Info.Name);
        }
        return owners;
    }

    private static string MissingDependencies(InstalledMod mod, IReadOnlyList<InstalledMod> all)
    {
        if (!mod.Info.Enabled) return "";

        var problems = new List<string>();
        void Check(string label, Func<InstalledMod, bool> provides)
        {
            var providers = all.Where(provides).ToList();
            if (providers.Count == 0) problems.Add($"Needs {label}, which isn't installed.");
            else if (!providers.Any(p => p.Info.Enabled)) problems.Add($"Needs {label}, which is off.");
        }

        foreach (var needed in mod.Dependencies.Select(PackageReference.Parse).OfType<PackageReference>())
        {
            if (needed.IsHandledByApp) continue;
            Check($"{needed.Name} by {needed.Owner}", m =>
                Same(m.Info.Id, needed.FullName) || Same(m.Info.Id, needed.Name) || Same(m.Info.Name, needed.Name));
        }
        if (problems.Count == 0)
        {
            foreach (var guid in mod.Assemblies.SelectMany(a => a.RequiredGuids).Distinct())
            {
                Check(guid, m => m.Assemblies.Any(a => a.PluginGuids.Contains(guid)));
            }
        }

        return string.Join(" ", problems);
    }

    private IReadOnlyList<InstalledMod> Scan()
    {
        var folders = ModFolders.Select(InBepInEx).Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories);
        var dlls = LooseDllFolders.Select(InBepInEx).Where(Directory.Exists)
            .SelectMany(Directory.EnumerateFiles)
            .Where(IsDll);

        return folders.Concat(dlls)
            .Select(p => WithoutSuffix(Path.GetFileName(p)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(Describe)
            .OfType<InstalledMod>()
            .OrderBy(m => m.Info.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void SetEnabled(string id, bool enabled)
    {
        foreach (var file in Files(id).ToList())
        {
            var isDisabled = file.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase);
            if (isDisabled != enabled || Path.GetFileName(file) == ManifestName) continue;
            File.Move(file, enabled ? WithoutSuffix(file) : file + DisabledSuffix, overwrite: true);
        }
    }

    public void Remove(string id)
    {
        foreach (var path in Locations(id).ToList()) Disk.DeletePermanently(path);
    }

    private InstalledMod? Describe(string id)
    {
        var files = Files(id).ToList();
        var dlls = files.Where(IsDll).ToList();
        var manifest = files.Where(f => Path.GetFileName(f) == ManifestName).MinBy(f => f.Length);
        if (dlls.Count == 0 && manifest is null) return null;

        var assemblies = dlls.Select(AssemblyInfo.Read).ToList();
        var info = (manifest is null ? null : ModMetadata.FromManifest(File.ReadAllText(manifest)))
            ?? assemblies.Select(a => a.Plugin).FirstOrDefault(p => p is not null)
            ?? new ModMetadata(id, "", "");

        var enabled = dlls.Any(d => !d.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase))
            || !files.Any(f => f.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase));
        return new InstalledMod(
            new ModInfo(id, info.Name, info.Version, info.Description, enabled), info.Dependencies, assemblies);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private IEnumerable<string> Files(string id) => Locations(id).SelectMany(p =>
        Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories) : [p]);

    private IEnumerable<string> Locations(string id)
    {
        foreach (var folder in ModFolders)
        {
            var path = Path.Combine(InBepInEx(folder), id);
            if (Directory.Exists(path)) yield return path;
            if (!LooseDllFolders.Contains(folder)) continue;
            if (File.Exists(path)) yield return path;
            if (File.Exists(path + DisabledSuffix)) yield return path + DisabledSuffix;
        }
    }

    private string InBepInEx(string folder) => Path.Combine(BepInExPath, folder);

    private static bool IsDll(string path) =>
        WithoutSuffix(path).EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

    private static string WithoutSuffix(string path) =>
        path.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase) ? path[..^DisabledSuffix.Length] : path;
}
