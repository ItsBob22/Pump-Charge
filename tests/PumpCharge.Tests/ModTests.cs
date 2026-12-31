using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using PumpCharge.Core;
using Xunit;

namespace PumpCharge.Tests;

public sealed class ModTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pumpcharge-test").FullName;
    private readonly ModLibrary _library;
    private readonly ModImporter _importer;

    public ModTests()
    {
        _library = new ModLibrary(new Profile(Path.Combine(_dir, "profile")));
        _importer = new ModImporter(_library);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Manifest = """{"name":"Cool","version_number":"1.2.3","description":"Does things"}""";

    private string Zip(string name, params (string Path, string Text)[] files)
    {
        var path = Path.Combine(_dir, name);
        File.Delete(path);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, text) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write(text);
        }
        return path;
    }

    private string Installed(string path) => Path.Combine(_library.BepInExPath, path);

    [Fact]
    public void Thunderstore_zip_keeps_structure_and_routes_folders()
    {
        _importer.Import(Zip("Me-Cool-1.2.3 (1).zip",
            ("manifest.json", Manifest), ("Cool.dll", ""), ("bundles/en.properties", ""),
            ("patchers/P.dll", ""), ("BepInEx/config/cool.cfg", "default")));

        Assert.True(File.Exists(Installed("plugins/Me-Cool/Cool.dll")));
        Assert.True(File.Exists(Installed("plugins/Me-Cool/bundles/en.properties")));
        Assert.True(File.Exists(Installed("patchers/Me-Cool/P.dll")));
        Assert.True(File.Exists(Installed("config/cool.cfg")));
        Assert.Equal(new ModInfo("Me-Cool", "Cool", "1.2.3", "Does things", true), Assert.Single(_library.List()));
    }

    [Theory]
    [InlineData("Thing/Thing.dll")]
    [InlineData("BepInEx/plugins/Thing.dll")]
    [InlineData("Wrapper/BepInEx/plugins/Thing.dll")]
    public void Unwraps_common_layouts(string entry)
    {
        _importer.Import(Zip("Thing.zip", (entry, "")));
        Assert.True(File.Exists(Installed("plugins/Thing/Thing.dll")));
    }

    [Fact]
    public void Update_replaces_files_but_keeps_config_and_disabled_state()
    {
        _importer.Import(Zip("Cool.zip", ("Cool.dll", "1"), ("Old.dll", ""), ("config/cool.cfg", "default")));
        File.WriteAllText(Installed("config/cool.cfg"), "mine");
        _library.SetEnabled("Cool", false);
        _importer.Import(Zip("Cool.zip", ("Cool.dll", "2"), ("config/cool.cfg", "default")));

        Assert.False(Assert.Single(_library.List()).Enabled);
        Assert.Equal("2", File.ReadAllText(Installed("plugins/Cool/Cool.dll.disabled")));
        Assert.False(File.Exists(Installed("plugins/Cool/Old.dll.disabled")));
        Assert.Equal("mine", File.ReadAllText(Installed("config/cool.cfg")));
    }

    [Fact]
    public void Toggle_round_trips_and_remove_clears_every_folder()
    {
        _importer.Import(Zip("Cool.zip", ("manifest.json", Manifest), ("Cool.dll", ""), ("patchers/P.dll", "")));
        _library.SetEnabled("Cool", false);
        Assert.False(File.Exists(Installed("plugins/Cool/Cool.dll")));
        Assert.False(File.Exists(Installed("patchers/Cool/P.dll")));
        Assert.Equal("Cool", Assert.Single(_library.List()).Name);

        _library.SetEnabled("Cool", true);
        Assert.True(File.Exists(Installed("patchers/Cool/P.dll")));

        _library.Remove("Cool");
        Assert.Empty(_library.List());
        Assert.False(Directory.Exists(Installed("patchers/Cool")));
    }

    [Fact]
    public void Removing_a_linked_mod_keeps_the_files_it_points_to()
    {
        var source = Path.Combine(_dir, "my-source");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "Dev.dll"), "");
        Directory.CreateDirectory(Installed("plugins"));
        var link = Installed("plugins/Dev").Replace('/', '\\');
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{source}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!)
        {
            mklink.WaitForExit();
        }
        Assert.Equal("Dev", Assert.Single(_library.List()).Id);

        _library.Remove("Dev");
        Assert.Empty(_library.List());
        Assert.True(File.Exists(Path.Combine(source, "Dev.dll")));
    }

    [Fact]
    public void Lists_loose_dlls_but_not_data_folders()
    {
        Directory.CreateDirectory(Installed("plugins/Replays"));
        File.WriteAllText(Installed("plugins/Replays/a.json"), "");
        File.WriteAllText(Installed("plugins/Loose.dll"), "");
        Assert.Equal("Loose.dll", Assert.Single(_library.List()).Id);
    }

    [Fact]
    public void Dll_import_reads_managed_files_and_replaces_loose_copy()
    {
        var dll = typeof(ModTests).Assembly.Location;
        var name = Path.GetFileName(dll);
        Directory.CreateDirectory(Installed("plugins"));
        File.Copy(dll, Installed("plugins/" + name));
        _importer.Import(dll);
        Assert.True(File.Exists(Installed($"plugins/{Path.GetFileNameWithoutExtension(name)}/{name}")));
        Assert.Single(_library.List());

        var native = Path.Combine(_dir, "native.dll");
        File.WriteAllText(native, "not a dll");
        Assert.Throws<InvalidDataException>(() => _importer.Import(native));
    }

    [Fact]
    public void Folder_and_config_imports()
    {
        var folder = Path.Combine(_dir, "FolderMod");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "F.dll"), "");
        _importer.Import(folder);
        Assert.True(File.Exists(Installed("plugins/FolderMod/F.dll")));
        Assert.Throws<InvalidDataException>(() => _importer.Import(Installed("plugins/FolderMod")));

        var cfg = Path.Combine(_dir, "a.cfg");
        File.WriteAllText(cfg, "1");
        _importer.Import(cfg);
        File.WriteAllText(cfg, "2");
        _importer.Import(cfg);
        Assert.Equal("2", File.ReadAllText(Installed("config/a.cfg")));
        Assert.Equal("1", File.ReadAllText(Installed("config/a.cfg.bak")));
    }

    [Fact]
    public void Warns_about_missing_and_disabled_manifest_dependencies()
    {
        const string needy = """{"name":"Needy","dependencies":["BepInEx-BepInExPack-5.4.2305","Me-Cool-1.0.0"]}""";
        _importer.Import(Zip("Needy.zip", ("manifest.json", needy), ("N.dll", "")));
        string Warning() => _library.List().Single(m => m.Id == "Needy").Warning;

        Assert.Equal("Needs Cool by Me, which isn't installed.", Warning());
        _importer.Import(Zip("Me-Cool-1.2.3.zip", ("manifest.json", Manifest), ("Cool.dll", "")));
        Assert.Equal("", Warning());
        _library.SetEnabled("Me-Cool", false);
        Assert.Equal("Needs Cool by Me, which is off.", Warning());
        _library.SetEnabled("Needy", false);
        Assert.Equal("", Warning());
    }

    [Fact]
    public void Reads_plugin_attributes_from_dll()
    {
        var dll = typeof(ModTests).Assembly.Location;
        var info = AssemblyInfo.Read(dll);
        Assert.Equal(["test.plugin"], info.PluginGuids);
        Assert.Equal(["needs.flag", "needs.version"], info.RequiredGuids.Order());
        Assert.Contains("PumpCharge.Tests.ModTests", info.TypeNames);

        _importer.Import(dll);
        var mod = Assert.Single(_library.List());
        Assert.Equal(("Test Plugin", "9.8.7"), (mod.Name, mod.Version));
        Assert.Contains("Needs needs.flag, which isn't installed.", mod.Warning);
        Assert.Equal("Test Plugin", _library.TypeOwners()["PumpCharge.Tests.ModTests"]);
    }

    [Fact]
    public void Bad_packages_change_nothing()
    {
        _importer.Import(Zip("Cool.zip", ("Cool.dll", "good")));
        Assert.Throws<InvalidDataException>(() =>
            _importer.Import(Zip("Cool.zip", ("Cool.dll", "bad"), ("../../../evil.dll", ""))));
        Assert.Throws<InvalidDataException>(() => _importer.Import(Zip("Photos.zip", ("cat.png", ""))));
        Assert.Throws<InvalidDataException>(() =>
            _importer.Import(Zip("Pack.zip", ("BepInExPack/BepInEx/core/BepInEx.Preloader.dll", ""))));

        Assert.Equal("good", File.ReadAllText(Installed("plugins/Cool/Cool.dll")));
        Assert.Empty(Directory.GetDirectories(_library.Profile.Root, ".import-*"));
        Assert.Empty(Directory.GetFiles(_dir, "evil.dll", SearchOption.AllDirectories));
    }
}

[BepInEx.BepInPlugin("test.plugin", "Test Plugin", "9.8.7")]
[BepInEx.BepInDependency("needs.flag")]
[BepInEx.BepInDependency("needs.version", "1.0")]
[BepInEx.BepInDependency("optional", BepInEx.BepInDependency.DependencyFlags.SoftDependency)]
internal static class FakePlugin;
