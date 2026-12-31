using System.IO;
using System.Text.RegularExpressions;

namespace PumpCharge.Core;

public sealed partial class ProfileStore(string root)
{
    private const string DefaultName = "Default";
    private const int MaxNameLength = 40;

    [GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ReservedName();

    public IReadOnlyList<Profile> List() => Directory.Exists(root)
        ? Directory.GetDirectories(root)
            .Select(d => new Profile(d))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList()
        : [];

    public Profile Open(string? name)
    {
        var profiles = List();
        return profiles.FirstOrDefault(p => Same(p.Name, name))
            ?? profiles.FirstOrDefault(p => Same(p.Name, DefaultName))
            ?? profiles.FirstOrDefault()
            ?? Create(DefaultName);
    }

    public Profile Create(string name)
    {
        var path = NewPath(name);
        Directory.CreateDirectory(path);
        return new Profile(path);
    }

    public Profile Duplicate(Profile source)
    {
        var stem = source.Name;
        var number = 1;
        string name;
        do
        {
            var suffix = number == 1 ? " copy" : $" copy {number}";
            name = stem[..Math.Min(stem.Length, MaxNameLength - suffix.Length)].TrimEnd() + suffix;
            number++;
        }
        while (Directory.Exists(Path.Combine(root, name)));

        var target = NewPath(name);
        var cache = Path.Combine("BepInEx", "cache") + Path.DirectorySeparatorChar;
        try
        {
            foreach (var file in Directory.EnumerateFiles(source.Root, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source.Root, file);
                var isCache = relative.StartsWith(cache, StringComparison.OrdinalIgnoreCase);
                if (isCache || Same(file, source.LogPath)) continue;

                var copy = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            Directory.CreateDirectory(target);
        }
        catch
        {
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            throw;
        }
        return new Profile(target);
    }

    public Profile Rename(Profile profile, string name)
    {
        var onlyCaseDiffers = Same(profile.Name, name.Trim());
        if (profile.Name == name.Trim()) return profile;
        var path = onlyCaseDiffers ? Path.Combine(root, name.Trim()) : NewPath(name);
        Directory.Move(profile.Root, path);
        return new Profile(path);
    }

    public void Delete(Profile profile)
    {
        if (List().Count <= 1) throw new ArgumentException("You need at least one profile.");
        Disk.DeletePermanently(profile.Root);
    }

    private string NewPath(string name)
    {
        name = name.Trim();
        if (name.Length == 0) throw new ArgumentException("Enter a profile name.");
        if (name.Length > MaxNameLength) throw new ArgumentException($"Use {MaxNameLength} characters or fewer.");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.StartsWith('.')
            || name.EndsWith('.')
            || ReservedName().IsMatch(name))
        {
            throw new ArgumentException("Windows can't use that as a folder name.");
        }

        var path = Path.Combine(root, name);
        if (Directory.Exists(path)) throw new ArgumentException($"There's already a profile called {name}.");
        return path;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
