using System.Diagnostics;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PumpCharge.Core;

namespace PumpCharge;

public sealed partial class PackageRow(Package package) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionText))]
    private InstallState _state;

    public Package Package { get; } = package;
    public string Details { get; } = $"{package.Owner} - {package.Downloads:N0} downloads - {FormatSize(package.Size)}";

    public string ActionText => State switch
    {
        InstallState.Installed => "INSTALLED",
        InstallState.Outdated => "UPDATE",
        _ => "INSTALL",
    };

    public override string ToString() => Package.Name;

    public bool Matches(string term) =>
        Package.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
        || Package.Description.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        _ => $"{Math.Max(1, bytes >> 10)} KB",
    };
}

public sealed partial class BrowseViewModel(
    Func<ModLibrary> getLibrary, Func<IReadOnlyList<string>, ModLibrary, Task> import) : ObservableObject
{
    private ThunderstoreCatalog? _catalog;
    private IReadOnlyList<PackageRow> _all = [];

    [ObservableProperty] private IReadOnlyList<PackageRow> _rows = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _canRetry;
    [ObservableProperty] private bool _isDownloading;

    [RelayCommand]
    private async Task Load()
    {
        CanRetry = false;
        try
        {
            if (_catalog is null)
            {
                Status = "Loading mods from Thunderstore...";
                _catalog = await ThunderstoreCatalog.FetchAsync();
                _all = _catalog.Listed.Select(p => new PackageRow(p)).ToList();
                Status = "";
            }
            RefreshInstalled();
            Filter();
        }
        catch (Exception e)
        {
            Status = e is HttpRequestException or TaskCanceledException ? "Couldn't reach Thunderstore." : e.Message;
            CanRetry = _catalog is null;
        }
    }

    public void RefreshInstalled()
    {
        var installed = getLibrary().List();
        foreach (var row in _all) row.State = row.Package.StateIn(installed);
        InstallCommand.NotifyCanExecuteChanged();
    }

    partial void OnSearchChanged(string value) => Filter();

    private void Filter()
    {
        var terms = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Rows = _all
            .Where(row => terms.All(row.Matches))
            .OrderByDescending(row => terms.Length > 0
                && row.Package.Name.Contains(terms[0], StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (_catalog is not null && !IsDownloading) Status = Rows.Count == 0 ? "No mods found." : "";
    }

    private static bool CanInstall(PackageRow? row) => row is { State: not InstallState.Installed };

    [RelayCommand(CanExecute = nameof(CanInstall), IncludeCancelCommand = true)]
    private async Task Install(PackageRow row, CancellationToken cancel)
    {
        var library = getLibrary();
        DirectoryInfo? downloads = null;
        try
        {
            if (GameLauncher.IsRunning) throw new InvalidOperationException("Close ULTRAKILL before changing mods.");
            IsDownloading = true;
            var plan = _catalog!.Plan(row.Package, library.List());
            downloads = Directory.CreateTempSubdirectory("pumpcharge-");
            var files = await DownloadAsync(plan.Packages, downloads.FullName, cancel);
            IsDownloading = false;

            if (!Directory.Exists(library.Profile.Root))
                throw new InvalidOperationException($"The profile {library.Profile.Name} no longer exists.");
            Status = "";
            await import(files, library);
            if (plan.Unavailable.Count > 0)
                Status = $"Not available on Thunderstore: {string.Join(", ", plan.Unavailable)}.";
        }
        catch (OperationCanceledException)
        {
            Status = "Download cancelled.";
        }
        catch (Exception e)
        {
            Status = e.Message;
        }
        finally
        {
            IsDownloading = false;
            downloads?.Delete(recursive: true);
            RefreshInstalled();
        }
    }

    private async Task<IReadOnlyList<string>> DownloadAsync(
        IReadOnlyList<Package> packages, string folder, CancellationToken cancel)
    {
        var files = new List<string>();
        foreach (var package in packages)
        {
            var label = $"Downloading {package.Name} ({files.Count + 1} of {packages.Count})";
            Status = $"{label}...";
            var file = Path.Combine(folder, package.FileName);
            var progress = new Progress<int>(percent => Status = $"{label}... {percent}%");
            await Web.DownloadAsync(package.DownloadUrl, file, progress, cancel);
            files.Add(file);
        }
        return files;
    }

    [RelayCommand]
    private void OpenPage(PackageRow row)
    {
        try
        {
            Process.Start(new ProcessStartInfo(row.Package.PageUrl) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e)
        {
            Status = e.Message;
        }
    }
}
