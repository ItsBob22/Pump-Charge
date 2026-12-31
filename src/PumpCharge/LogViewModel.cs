using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpCharge.Core;

namespace PumpCharge;

public sealed partial class LogViewModel : ObservableObject
{
    private enum Filter { Mods, Game, All }

    private readonly Func<GameLog?> _read;
    private readonly Func<string> _path;
    private IReadOnlyList<LogEntry> _all = [];
    private Filter _filter = Filter.Mods;

    [ObservableProperty] private IReadOnlyList<LogEntry> _entries = [];
    [ObservableProperty] private string _modErrorsText = "";
    [ObservableProperty] private string _gameErrorsText = "";
    [ObservableProperty] private string _status = "";

    public LogViewModel(Func<GameLog?> read, Func<string> path)
    {
        _read = read;
        _path = path;
        Refresh();
    }

    public bool ShowMods { get => _filter == Filter.Mods; set => Select(value, Filter.Mods); }
    public bool ShowGame { get => _filter == Filter.Game; set => Select(value, Filter.Game); }
    public bool ShowAll { get => _filter == Filter.All; set => Select(value, Filter.All); }

    public void Refresh()
    {
        try
        {
            var log = _read();
            _all = log?.Entries ?? [];
            Apply(log is null ? "No log yet. Play modded once to create it." : null);
        }
        catch (Exception e)
        {
            Apply(e.Message);
        }
    }

    private void Select(bool selected, Filter filter)
    {
        if (!selected || _filter == filter) return;
        _filter = filter;
        OnPropertyChanged(nameof(ShowMods));
        OnPropertyChanged(nameof(ShowGame));
        OnPropertyChanged(nameof(ShowAll));
        Apply();
    }

    private void Apply(string? problem = null)
    {
        ModErrorsText = $"Mod errors ({_all.Count(e => e.IsModError)})";
        GameErrorsText = $"Game errors ({_all.Count(e => e.IsGameError)})";
        var entries = _all.Where(e => _filter switch
        {
            Filter.Mods => e.IsModError,
            Filter.Game => e.IsGameError,
            _ => true,
        }).ToList();
        if (!entries.SequenceEqual(Entries)) Entries = entries;
        Status = problem ?? (entries.Count == 0 ? "Nothing here." : "");
    }

    [RelayCommand]
    private void Copy()
    {
        if (Entries.Count == 0) return;
        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, Entries));
        }
        catch (ExternalException)
        {
            Status = "The clipboard is in use by another app. Try again.";
        }
    }

    [RelayCommand]
    private void ShowFile() =>
        Process.Start("explorer.exe", $"/select,\"{_path()}\"")?.Dispose();
}
