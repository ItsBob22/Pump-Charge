using System.IO;
using System.Text.RegularExpressions;

namespace PumpCharge.Core;

public sealed record LogEntry(string Level, string Origin, string Text)
{
    public const string Game = "Game";
    public bool IsError => Level is "Error" or "Fatal";
    public bool IsModError => IsError && Origin != Game;
    public bool IsGameError => IsError && Origin == Game;
    public override string ToString() => $"[{Level}] {Origin}: {Text}";
}

public sealed partial record GameLog(DateTime Written, IReadOnlyList<LogEntry> Entries)
{
    private const string UnitySource = "Unity Log";

    [GeneratedRegex(@"^\[(?<level>Fatal|Error|Warning|Message|Info|Debug)\s*:\s*(?<source>.*?)\] ?(?<text>.*)$")]
    private static partial Regex Header();

    [GeneratedRegex(@"^\s*(?:at )?(?<type>[\w.`]+)")]
    private static partial Regex TraceLine();

    public static GameLog? Read(string path, Func<IReadOnlyDictionary<string, string>> typeOwners)
    {
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return new GameLog(File.GetLastWriteTime(path), Parse(reader.ReadToEnd(), typeOwners));
    }

    public static IReadOnlyList<LogEntry> Parse(string log, Func<IReadOnlyDictionary<string, string>> typeOwners)
    {
        var raw = new List<(string Level, string Source, List<string> Lines)>();
        foreach (var line in log.ReplaceLineEndings("\n").Split('\n'))
        {
            var m = Header().Match(line);
            if (m.Success)
                raw.Add((m.Groups["level"].Value, m.Groups["source"].Value.Trim(), [m.Groups["text"].Value]));
            else if (raw.Count > 0)
                raw[^1].Lines.Add(line);
        }

        IReadOnlyDictionary<string, string>? owners = null;
        return raw.Select(r =>
        {
            var origin = r.Source;
            if (r.Source == UnitySource)
            {
                var isError = r.Level is "Error" or "Fatal";
                origin = (isError ? FindOwner(r.Lines.Skip(1), owners ??= typeOwners()) : null) ?? LogEntry.Game;
            }
            return new LogEntry(r.Level, origin, string.Join("\n", r.Lines).TrimEnd());
        }).ToList();
    }

    private static string? FindOwner(IEnumerable<string> trace, IReadOnlyDictionary<string, string> owners)
    {
        foreach (var line in trace)
        {
            var name = TraceLine().Match(line).Groups["type"].Value;
            while (name.Length > 0)
            {
                if (owners.TryGetValue(name, out var owner)) return owner;
                name = name[..Math.Max(0, name.LastIndexOf('.'))];
            }
        }
        return null;
    }
}
