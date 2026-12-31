using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpCharge.Core;

namespace PumpCharge;

public sealed partial class ConfigRow : ObservableObject
{
    private readonly string _path;
    private readonly ConfigEntry _entry;
    private string _value;

    [ObservableProperty] private string _error = "";

    public ConfigRow(string path, ConfigEntry entry)
    {
        (_path, _entry, _value) = (path, entry, entry.Value);
        IsToggle = entry.Type == "Boolean";
        IsChoice = !IsToggle && entry.Choices.Count > 0 && !entry.AllowsSeveral;
        Choices = !IsChoice || entry.Choices.Contains(entry.Value) ? entry.Choices : [entry.Value, .. entry.Choices];

        var hint = entry.AllowsSeveral ? $"Any of: {string.Join(", ", entry.Choices)}"
            : entry.Range is { } r ? FormattableString.Invariant($"From {r.Min} to {r.Max}.")
            : "";
        Description = string.Join(" ", new[] { entry.Description, hint }.Where(s => s.Length > 0));
    }

    public string Key => _entry.Key;
    public string Description { get; }
    public IReadOnlyList<string> Choices { get; }
    public bool IsToggle { get; }
    public bool IsChoice { get; }
    public bool IsText => !IsToggle && !IsChoice;
    public bool CanReset => _entry.Default is { } d && !string.Equals(d, _value, StringComparison.OrdinalIgnoreCase);

    public bool IsOn
    {
        get => bool.TryParse(_value, out var on) && on;
        set => Value = value ? "true" : "false";
    }

    public string Value
    {
        get => _value;
        set
        {
            value = (value ?? "").Trim();
            if (value != _value) Change(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOn));
            OnPropertyChanged(nameof(CanReset));
        }
    }

    private void Change(string value)
    {
        if (_entry.Validate(value) is { } problem)
        {
            _value = value;
            Error = $"Not saved. {problem}";
            return;
        }
        try
        {
            if (GameLauncher.IsRunning) throw new InvalidOperationException("Close ULTRAKILL first.");
            ConfigFile.SetValue(_path, _entry.Section, _entry.Key, value);
            _value = value;
            Error = "";
        }
        catch (Exception e)
        {
            Error = $"Not saved. {e.Message}";
        }
    }

    [RelayCommand]
    private void Reset() => Value = _entry.Default ?? _value;
}

public sealed record ConfigSection(string Name, IReadOnlyList<ConfigRow> Rows);

public sealed partial class ConfigViewModel : ObservableObject
{
    [ObservableProperty] private ConfigFile? _selected;
    [ObservableProperty] private IReadOnlyList<ConfigSection> _sections = [];
    [ObservableProperty] private string _message = "";

    public ConfigViewModel(Profile profile)
    {
        var files = new List<ConfigFile>();
        var problems = new List<string>();
        if (Directory.Exists(profile.ConfigPath))
        {
            foreach (var path in Directory.EnumerateFiles(profile.ConfigPath, "*.cfg", SearchOption.AllDirectories))
            {
                try
                {
                    files.Add(ConfigFile.Read(path));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    problems.Add(e.Message);
                }
            }
        }
        Files = files
            .OrderBy(f => f.Name == "BepInEx")
            .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Message = problems.Count > 0 ? string.Join("\n", problems)
            : files.All(f => f.Name == "BepInEx") ? "Mods create their settings the first time you play modded."
            : "";
        Selected = Files.FirstOrDefault();
    }

    public IReadOnlyList<ConfigFile> Files { get; }

    partial void OnSelectedChanged(ConfigFile? value)
    {
        if (value is null) return;
        try
        {
            Sections = ConfigFile.Read(value.Path).Entries
                .GroupBy(e => e.Section)
                .Select(g => new ConfigSection(g.Key, g.Select(e => new ConfigRow(value.Path, e)).ToList()))
                .ToList();
        }
        catch (Exception e)
        {
            Sections = [];
            Message = e.Message;
        }
    }
}
