using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace PumpCharge.Core;

public sealed record ConfigEntry(string Section, string Key, string Value)
{
    public string Description { get; init; } = "";
    public string Type { get; init; } = "";
    public string? Default { get; init; }
    public IReadOnlyList<string> Choices { get; init; } = [];
    public bool AllowsSeveral { get; init; }
    public (double Min, double Max)? Range { get; init; }

    public string? Validate(string value)
    {
        var culture = CultureInfo.InvariantCulture;
        var ok = Type switch
        {
            "Boolean" => bool.TryParse(value, out _),
            "Byte" => byte.TryParse(value, NumberStyles.Integer, culture, out _),
            "SByte" => sbyte.TryParse(value, NumberStyles.Integer, culture, out _),
            "Int16" => short.TryParse(value, NumberStyles.Integer, culture, out _),
            "UInt16" => ushort.TryParse(value, NumberStyles.Integer, culture, out _),
            "Int32" => int.TryParse(value, NumberStyles.Integer, culture, out _),
            "UInt32" => uint.TryParse(value, NumberStyles.Integer, culture, out _),
            "Int64" => long.TryParse(value, NumberStyles.Integer, culture, out _),
            "UInt64" => ulong.TryParse(value, NumberStyles.Integer, culture, out _),
            "Single" or "Double" or "Decimal" => double.TryParse(value, NumberStyles.Float, culture, out _),
            _ => true,
        };
        if (!ok)
        {
            return Type is "Single" or "Double" or "Decimal"
                ? "Enter a number, such as 1.5."
                : $"Not a valid {Type}.";
        }

        if (Range is { } range && double.TryParse(value, NumberStyles.Float, culture, out var number)
            && !(number >= range.Min && number <= range.Max))
        {
            return string.Create(culture, $"Must be from {range.Min} to {range.Max}.");
        }

        if (Choices.Count > 0)
        {
            var picked = AllowsSeveral ? value.Split(',', StringSplitOptions.TrimEntries) : [value];
            if (picked.FirstOrDefault(p => !Choices.Contains(p, StringComparer.OrdinalIgnoreCase)) is { } wrong)
                return $"\"{wrong}\" isn't one of the accepted values.";
        }
        return null;
    }
}

public sealed partial record ConfigFile(string Path, string Name, IReadOnlyList<ConfigEntry> Entries)
{
    [GeneratedRegex(@"^## Settings file was created by plugin (.+?)( v\S+)?$")]
    private static partial Regex CreatedBy();

    [GeneratedRegex(@"^From (\S+) to (\S+)$")]
    private static partial Regex RangeText();

    public override string ToString() => Name;

    public static ConfigFile Read(string path)
    {
        var lines = File.ReadAllText(path).Split('\n');
        var creator = CreatedBy().Match(lines[0].Trim());
        return new ConfigFile(
            path,
            creator.Success ? creator.Groups[1].Value : System.IO.Path.GetFileNameWithoutExtension(path),
            Parse(lines).Select(p => p.Entry).ToList());
    }

    public static void SetValue(string path, string section, string key, string value)
    {
        if (value.Contains('\n') || value.Contains('\r')) throw new ArgumentException("A value must be a single line.");

        var lines = File.ReadAllText(path).Split('\n');
        var matches = Parse(lines).Where(p => p.Entry.Section == section && p.Entry.Key == key).ToList();
        if (matches.Count == 0)
            throw new InvalidDataException($"{key} is no longer in {System.IO.Path.GetFileName(path)}.");
        foreach (var (_, line) in matches)
            lines[line] = $"{key} = {value}{(lines[line].EndsWith('\r') ? "\r" : "")}";

        var temp = path + ".tmp";
        File.WriteAllText(temp, string.Join('\n', lines));
        File.Move(temp, path, overwrite: true);
    }

    private static IEnumerable<(ConfigEntry Entry, int Line)> Parse(string[] lines)
    {
        var section = "";
        var comments = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('#'))
            {
                comments.Add(line);
                continue;
            }
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1];
            }
            else if (line.IndexOf('=') is > 0 and var equals)
            {
                yield return (Describe(section, line[..equals].Trim(), line[(equals + 1)..].Trim(), comments), i);
            }
            comments.Clear();
        }
    }

    private static ConfigEntry Describe(string section, string key, string value, List<string> comments)
    {
        string? Tag(string name)
        {
            var prefix = $"# {name}:";
            var comment = comments.FirstOrDefault(c => c.StartsWith(prefix, StringComparison.Ordinal));
            return comment?[prefix.Length..].Trim();
        }

        (double, double)? range = null;
        if (RangeText().Match(Tag("Acceptable value range") ?? "") is { Success: true } m
            && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min)
            && double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
        {
            range = (min, max);
        }

        return new ConfigEntry(section, key, value)
        {
            Description = string.Join(" ", comments
                .Where(c => c.StartsWith("##", StringComparison.Ordinal))
                .Select(c => c[2..].Trim())
                .Where(c => c.Length > 0)),
            Type = Tag("Setting type") ?? "",
            Default = Tag("Default value"),
            Choices = Tag("Acceptable values")?.Split(", ") ?? [],
            AllowsSeveral = comments.Any(c => c.StartsWith("# Multiple values can be set", StringComparison.Ordinal)),
            Range = range,
        };
    }
}
