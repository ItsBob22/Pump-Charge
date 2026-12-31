using System.IO;
using System.Text.Json;

namespace PumpCharge.Core;

public enum InstallState { NotInstalled, Outdated, Installed }

public sealed record Package(string Owner, string Name, string Version)
{
    public string Description { get; init; } = "";
    public long Size { get; init; }
    public long Downloads { get; init; }
    public bool IsListed { get; init; }
    public IReadOnlyList<string> Dependencies { get; init; } = [];

    public string FullName => $"{Owner}-{Name}";
    public string FileName => $"{FullName}-{Version}.zip";
    public string DownloadUrl => $"https://thunderstore.io/package/download/{Owner}/{Name}/{Version}/";
    public string PageUrl => $"https://thunderstore.io/c/ultrakill/p/{Owner}/{Name}/";

    public InstallState StateIn(IEnumerable<ModInfo> installed, string? neededVersion = null)
    {
        var state = InstallState.NotInstalled;
        foreach (var mod in installed)
        {
            if (Same(mod.Id, FullName))
                return IsOlder(mod.Version, neededVersion ?? Version) ? InstallState.Outdated : InstallState.Installed;

            var hasNoOwner = !mod.Id.Contains('-');
            if (hasNoOwner && (Same(mod.Id, Name) || Same(mod.Name, Name))) state = InstallState.Installed;
        }
        return state;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsOlder(string installed, string wanted) =>
        System.Version.TryParse(installed, out var a) && System.Version.TryParse(wanted, out var b) && a < b;
}

public sealed record InstallPlan(IReadOnlyList<Package> Packages, IReadOnlyList<string> Unavailable);

public sealed class ThunderstoreCatalog
{
    private const string Url = "https://thunderstore.io/c/ultrakill/api/v1/package/";
    private static readonly JsonSerializerOptions Json =
        new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly Dictionary<string, Package> _packages;

    private ThunderstoreCatalog(IEnumerable<Package> packages)
    {
        _packages = packages.ToDictionary(p => p.FullName, StringComparer.OrdinalIgnoreCase);
        Listed = _packages.Values.Where(p => p.IsListed).OrderByDescending(p => p.Downloads).ToList();
    }

    public IReadOnlyList<Package> Listed { get; }

    public static async Task<ThunderstoreCatalog> FetchAsync()
    {
        await using var stream = await Web.Client.GetStreamAsync(Url);
        return await Task.Run(() => Read(stream));
    }

    public static ThunderstoreCatalog Read(Stream json)
    {
        var listings = JsonSerializer.Deserialize<List<Listing>>(json, Json) ?? [];
        return new ThunderstoreCatalog(listings.Select(ToPackage).OfType<Package>());
    }

    public InstallPlan Plan(Package package, IReadOnlyList<ModInfo> installed)
    {
        var packages = new List<Package>();
        var unavailable = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Visit(package, package.Version);
        return new InstallPlan(packages, unavailable);

        void Visit(Package current, string neededVersion)
        {
            if (!visited.Add(current.FullName)) return;
            foreach (var dependency in current.Dependencies.Select(PackageReference.Parse).OfType<PackageReference>())
            {
                if (dependency.IsHandledByApp) continue;
                if (_packages.TryGetValue(dependency.FullName, out var found))
                    Visit(found, dependency.Version);
                else if (visited.Add(dependency.FullName) && !IsInstalled(dependency))
                    unavailable.Add(dependency.FullName);
            }
            if (current.StateIn(installed, neededVersion) != InstallState.Installed) packages.Add(current);
        }

        bool IsInstalled(PackageReference reference) =>
            new Package(reference.Owner, reference.Name, reference.Version)
                .StateIn(installed) == InstallState.Installed;
    }

    private static Package? ToPackage(Listing listing)
    {
        var latest = listing.Versions
            .Where(v => v.IsActive)
            .MaxBy(v => Version.TryParse(v.VersionNumber, out var number) ? number : new Version());
        if (latest is null) return null;

        var reference = new PackageReference(listing.Owner, listing.Name, latest.VersionNumber);
        return new Package(listing.Owner, listing.Name, latest.VersionNumber)
        {
            Description = latest.Description,
            Size = latest.FileSize,
            Downloads = listing.Versions.Sum(v => v.Downloads),
            Dependencies = latest.Dependencies,
            IsListed = !reference.IsHandledByApp && !listing.IsDeprecated && !listing.HasNsfwContent,
        };
    }

    private sealed record Listing(
        string Name, string Owner, bool IsDeprecated, bool HasNsfwContent, List<Release> Versions);

    private sealed record Release(
        string VersionNumber, string Description, List<string> Dependencies,
        long Downloads, long FileSize, bool IsActive);
}
