using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpCharge.Core;

namespace PumpCharge;

public sealed partial class ProfileRow(ProfilesViewModel owner, Profile profile, bool isActive) : ObservableObject
{
    public string Name => profile.Name;

    public bool IsActive
    {
        get => isActive;
        set
        {
            if (value && !isActive) owner.Activate(profile);
        }
    }

    [ObservableProperty] private bool _isRenaming;
    [ObservableProperty] private string _newName = profile.Name;

    [RelayCommand]
    private void StartRename() => IsRenaming = true;

    [RelayCommand]
    private void CancelRename()
    {
        NewName = Name;
        IsRenaming = false;
    }

    [RelayCommand]
    private void Rename() => owner.Rename(profile, NewName);

    [RelayCommand]
    private Task Duplicate() => owner.DuplicateAsync(profile);

    [RelayCommand]
    private void Delete() => owner.Delete(profile);
}

public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly ProfileStore _store;
    private readonly string _cacheDir;
    private readonly Func<Profile> _getActive;
    private readonly Action<Profile> _setActive;
    private bool _busy;

    [ObservableProperty] private IReadOnlyList<ProfileRow> _profiles = [];
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _message = "";

    public ProfilesViewModel(ProfileStore store, string cacheDir, Func<Profile> getActive, Action<Profile> setActive)
    {
        (_store, _cacheDir, _getActive, _setActive) = (store, cacheDir, getActive, setActive);
        Reload();
    }

    [RelayCommand]
    private Task Create() => RunAsync(async () =>
    {
        var profile = _store.Create(NewName);
        if (BepInExInstaller.FindCachedPack(_cacheDir) is { } pack)
            await Task.Run(() => BepInExInstaller.InstallToProfile(pack, profile));
        _setActive(profile);
        NewName = "";
        return $"Created {profile.Name} and switched to it.";
    });

    public void Activate(Profile profile) => _ = RunAsync(() =>
    {
        _setActive(profile);
        return Task.FromResult("");
    });

    public Task DuplicateAsync(Profile profile) => RunAsync(async () =>
    {
        var copy = await Task.Run(() => _store.Duplicate(profile));
        return $"Created {copy.Name}.";
    });

    public void Rename(Profile profile, string name) => _ = RunAsync(() =>
    {
        RequireGameClosed();
        var wasActive = IsActive(profile);
        var renamed = _store.Rename(profile, name);
        if (wasActive) _setActive(renamed);
        return Task.FromResult("");
    });

    public void Delete(Profile profile) => _ = RunAsync(() =>
    {
        RequireGameClosed();
        var wasActive = IsActive(profile);
        _store.Delete(profile);
        if (wasActive) _setActive(_store.Open(null));
        return Task.FromResult($"{profile.Name} deleted.");
    });

    private bool IsActive(Profile profile) => profile.Root == _getActive().Root;

    private static void RequireGameClosed()
    {
        if (GameLauncher.IsRunning) throw new InvalidOperationException("Close ULTRAKILL first.");
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            Message = await action();
            Reload();
        }
        catch (Exception e)
        {
            Message = e.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    private void Reload() =>
        Profiles = _store.List().Select(p => new ProfileRow(this, p, IsActive(p))).ToList();
}
