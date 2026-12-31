using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PumpCharge.Core;

namespace PumpCharge;

public sealed class ModRow(ModInfo mod, Action<ModInfo, bool> setEnabled) : ObservableObject
{
    public ModInfo Mod { get; private set; } = mod;

    public bool Enabled
    {
        get => Mod.Enabled;
        set => setEnabled(Mod, value);
    }

    public void Update(ModInfo mod)
    {
        if (Mod != mod)
        {
            Mod = mod;
            OnPropertyChanged(nameof(Mod));
        }
        OnPropertyChanged(nameof(Enabled));
    }

    public override string ToString() => Mod.Name;
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AppData _data;
    private readonly Settings _settings;
    private readonly ProfileStore _profiles;
    private readonly BrowseViewModel _browse;
    private Profile _profile;
    private ModLibrary _library;
    private string? _steam;
    private GameInstall? _game;

    [ObservableProperty] private string _gameText = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _lastLaunchText = "";
    [ObservableProperty] private bool _lastLaunchHasErrors;
    [ObservableProperty] private string _moddedText = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _isError;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlayModdedCommand), nameof(PlayVanillaCommand))]
    private bool _canPlay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnMods), nameof(OnProfiles), nameof(OnBrowse), nameof(OnConfigs), nameof(OnLog))]
    private object? _page;

    private bool _importing;

    public MainViewModel() : this(AppData.Default) { }

    public MainViewModel(AppData data)
    {
        _data = data;
        _settings = data.LoadSettings();
        _profiles = new ProfileStore(data.ProfilesDir);
        _profile = _profiles.Open(_settings.ActiveProfile);
        _library = new ModLibrary(_profile);
        _browse = new BrowseViewModel(
            () => _library, (files, library) => ImportAsync(files, discardSources: false, library));
        _browse.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BrowseViewModel.IsDownloading) && _browse.IsDownloading) Show("");
        };
        Mods.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoMods));
        _page = this;
        Refresh();
    }

    public ObservableCollection<ModRow> Mods { get; } = [];
    public bool HasNoMods => Mods.Count == 0;

    public bool OnMods { get => Page == this; set => Navigate(value && !OnMods, () => this); }
    public bool OnProfiles
    {
        get => Page is ProfilesViewModel;
        set => Navigate(value && !OnProfiles,
            () => new ProfilesViewModel(_profiles, _data.CacheDir, () => _profile, SwitchTo));
    }
    public bool OnBrowse
    {
        get => Page is BrowseViewModel;
        set
        {
            if (!value || OnBrowse) return;
            Navigate(true, () => _browse);
            _browse.LoadCommand.Execute(null);
        }
    }
    public bool OnConfigs
    {
        get => Page is ConfigViewModel;
        set => Navigate(value && !OnConfigs, () => new ConfigViewModel(_profile));
    }
    public bool OnLog
    {
        get => Page is LogViewModel;
        set => Navigate(value && !OnLog, () => new LogViewModel(ReadLog, () => _profile.LogPath));
    }

    private void Navigate(bool go, Func<object> page)
    {
        if (!go) return;
        Show("");
        Page = page();
    }

    private void SwitchTo(Profile profile)
    {
        _profile = profile;
        _library = new ModLibrary(profile);
        _settings.ActiveProfile = profile.Name;
        _data.Save(_settings);
        Show("");
        Refresh();
    }

    private GameLog? ReadLog() => GameLog.Read(_profile.LogPath, _library.TypeOwners);

    public async Task OnActivatedAsync()
    {
        Refresh();
        (Page as LogViewModel)?.Refresh();
        if (OnBrowse) ShowErrors(_browse.RefreshInstalled);
        if (_importing || GameLauncher.IsRunning || !Directory.Exists(_profile.PluginsPath)) return;
        var zips = Directory.GetFiles(_profile.PluginsPath, "*.zip");
        if (zips.Length > 0) await ImportAsync(zips, discardSources: true);
    }

    public async Task ImportAsync(
        IReadOnlyList<string> paths, bool discardSources = false, ModLibrary? library = null)
    {
        if (_importing)
        {
            Show("Wait for the current import to finish, then try again.", error: true);
            return;
        }
        if (!CanChangeMods()) return;
        _importing = true;
        Show("Importing...");
        var importer = new ModImporter(library ?? _library);
        var imported = new List<string>();
        var errors = new List<string>();
        try
        {
            await Task.Run(() =>
            {
                foreach (var path in paths)
                {
                    try
                    {
                        imported.Add(importer.Import(path));
                        if (discardSources) Disk.DeletePermanently(path);
                    }
                    catch (Exception e)
                    {
                        errors.Add(e is InvalidDataException ? e.Message : $"{Path.GetFileName(path)}: {e.Message}");
                    }
                }
            });
        }
        finally
        {
            _importing = false;
        }
        Refresh();
        if (imported.Count > 0) errors.Insert(0, $"Imported {string.Join(", ", imported)}.");
        Show(string.Join("\n", errors), error: errors.Count > (imported.Count > 0 ? 1 : 0));
    }

    [RelayCommand]
    private async Task Import()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import mods",
            Filter = "BepInEx mods and configs|*.zip;*.dll;*.cfg",
            Multiselect = true,
        };
        if (dialog.ShowDialog() == true) await ImportAsync(dialog.FileNames);
    }

    [RelayCommand]
    private void OpenModsFolder()
    {
        ShowErrors(() =>
        {
            Directory.CreateDirectory(_profile.PluginsPath);
            Process.Start(new ProcessStartInfo(_profile.PluginsPath) { UseShellExecute = true })?.Dispose();
        });
    }

    private void SetModEnabled(ModInfo mod, bool enabled) =>
        ChangeMod(() => _library.SetEnabled(mod.Id, enabled), $"{mod.Name} {(enabled ? "enabled" : "disabled")}.");

    [RelayCommand]
    private void RemoveMod(ModInfo mod) =>
        ChangeMod(() => _library.Remove(mod.Id), $"{mod.Name} deleted.");

    private void ChangeMod(Action change, string done)
    {
        if (!_importing && CanChangeMods())
        {
            ShowErrors(() =>
            {
                change();
                Show(done);
            });
        }
        Refresh();
    }

    private bool CanChangeMods()
    {
        if (!GameLauncher.IsRunning) return true;
        Show("Close ULTRAKILL before changing mods.", error: true);
        return false;
    }

    private bool IsModdingReady =>
        _game is not null && _profile.HasBepInEx && BepInExInstaller.HasDoorstop(_game.Path);

    public void Refresh()
    {
        try
        {
            if (!Directory.Exists(_profile.Root))
            {
                _profile = _profiles.Open(null);
                _library = new ModLibrary(_profile);
            }
            _steam = GameLocator.FindSteam();
            _game = (_settings.GamePath is { } p ? GameLocator.FromGameFolder(p) : null)
                ?? (_steam is null ? null : GameLocator.FindInSteam(_steam));

            GameText = _steam is null ? "Steam not found" : _game?.Path ?? "Not found. Choose the folder manually.";
            StatusText = string.Join("\n",
                _steam is null ? "STEAM...NOT FOUND"
                    : _game is null ? "ULTRAKILL...NOT FOUND"
                    : $"ULTRAKILL BUILD {_game.BuildId}...OK",
                $"BEPINEX...{(IsModdingReady ? "OK" : "NOT INSTALLED")}",
                $"PROFILE...{_profile.Name.ToUpperInvariant()}");
            ModdedText = IsModdingReady ? "PLAY MODDED" : "INSTALL BEPINEX";

            var log = ReadLog();
            var modErrors = log?.Entries.Count(e => e.IsModError) ?? 0;
            LastLaunchText = log is null
                ? "STANDBY - NOT PLAYED MODDED YET"
                : $"LAST RUN...{log.Written:g}\nMOD ERRORS...{modErrors}";
            LastLaunchHasErrors = modErrors > 0;

            if (!_importing) UpdateMods(_library.List());
        }
        catch (Exception e)
        {
            Show(e.Message, error: true);
        }
        CanPlay = _steam is not null && _game is not null;
    }

    private void UpdateMods(IReadOnlyList<ModInfo> mods)
    {
        foreach (var gone in Mods.Where(r => mods.All(m => m.Id != r.Mod.Id)).ToList()) Mods.Remove(gone);
        for (var i = 0; i < mods.Count; i++)
        {
            var row = Mods.FirstOrDefault(r => r.Mod.Id == mods[i].Id);
            if (row is null)
            {
                Mods.Insert(i, new ModRow(mods[i], SetModEnabled));
                continue;
            }
            var index = Mods.IndexOf(row);
            if (index != i) Mods.Move(index, i);
            row.Update(mods[i]);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayModded()
    {
        try
        {
            var game = _game!.Path;
            if (!IsModdingReady)
            {
                Show("Installing BepInEx...");
                var profile = _profile;
                var zip = await BepInExInstaller.DownloadAsync(_data.CacheDir);
                await Task.Run(() =>
                {
                    if (!profile.HasBepInEx) BepInExInstaller.InstallToProfile(zip, profile);
                    BepInExInstaller.EnsureDoorstop(zip, game);
                });
                Refresh();
                Show("BepInEx installed.");
                return;
            }
            BepInExInstaller.RequireDoorstop4(game);
            GameLauncher.Launch(_steam!, _profile);
            Show("Launching modded through Steam.");
        }
        catch (Exception e)
        {
            Show(e.Message, error: true);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private void PlayVanilla()
    {
        ShowErrors(() =>
        {
            GameLauncher.Launch(_steam!, null);
            Show("Launching vanilla through Steam.");
        });
    }

    [RelayCommand]
    private void ChooseFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Choose the ULTRAKILL folder" };
        if (dialog.ShowDialog() != true) return;
        ShowErrors(() =>
        {
            if (GameLocator.FromGameFolder(dialog.FolderName) is null)
            {
                Show("That folder isn't a Steam install of ULTRAKILL.", error: true);
                return;
            }
            _settings.GamePath = dialog.FolderName;
            _data.Save(_settings);
            Show("");
            Refresh();
        });
    }

    private void ShowErrors(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Show(e.Message, error: true);
        }
    }

    private void Show(string text, bool error = false)
    {
        Message = text;
        IsError = error;
    }
}
