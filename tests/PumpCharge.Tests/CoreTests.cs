using System.IO;
using System.IO.Compression;
using PumpCharge.Core;
using Xunit;

namespace PumpCharge.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pumpcharge-test").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string FakeSteam()
    {
        var library = Path.Combine(_dir, "My Library");
        var game = Path.Combine(library, "steamapps", "common", "ULTRAKILL");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(game, GameLocator.ExeName), "");
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_1229490.acf"),
            """
            "AppState" { "installdir" "ULTRAKILL" "buildid" "42" }
            """);

        var steamapps = Path.Combine(_dir, "Steam", "steamapps");
        Directory.CreateDirectory(steamapps);
        File.WriteAllText(Path.Combine(steamapps, "libraryfolders.vdf"),
            $$"""
            "libraryfolders" {
              "0" { "path" "Z:\\missing" }
              "1" { "path" "{{library.Replace("\\", "\\\\")}}" }
            }
            """);
        return game;
    }

    private string Pack(params (string Name, string Text)[] files)
    {
        var path = Path.Combine(_dir, "pack.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in files)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
        return path;
    }

    [Fact]
    public void Finds_game_in_secondary_library()
    {
        var game = FakeSteam();
        Assert.Equal(new GameInstall(game, "42"), GameLocator.FindInSteam(Path.Combine(_dir, "Steam")));
    }

    [Fact]
    public void Manual_folder_must_belong_to_steam()
    {
        var game = FakeSteam();
        Assert.Equal("42", GameLocator.FromGameFolder(game + "\\")?.BuildId);

        var loose = Path.Combine(_dir, "a", "b", "ULTRAKILL");
        Directory.CreateDirectory(loose);
        File.WriteAllText(Path.Combine(loose, GameLocator.ExeName), "");
        Assert.Null(GameLocator.FromGameFolder(loose));
        Assert.Null(GameLocator.FromGameFolder("C:\\"));
    }

    [Fact]
    public void Install_keeps_config_and_adds_disabled_doorstop()
    {
        var game = FakeSteam();
        var zip = Pack(
            ("BepInExPack/BepInEx/core/BepInEx.Preloader.dll", "x"),
            ("BepInExPack/BepInEx/config/BepInEx.cfg", "default"),
            ("BepInExPack/winhttp.dll", "x"),
            ("BepInExPack/doorstop_config.ini", "[General]\r\nenabled = true\r\n"),
            ("BepInExPack/.doorstop_version", "4.5.0"));

        var profile = new Profile(Path.Combine(_dir, "profile"));
        BepInExInstaller.InstallToProfile(zip, profile);
        var config = Path.Combine(profile.Root, "BepInEx", "config", "BepInEx.cfg");
        File.WriteAllText(config, "mine");
        BepInExInstaller.InstallToProfile(zip, profile);
        Assert.Equal("mine", File.ReadAllText(config));

        var ini = Path.Combine(game, "doorstop_config.ini");
        BepInExInstaller.EnsureDoorstop(zip, game);
        Assert.Contains("enabled = false", File.ReadAllText(ini));
        File.WriteAllText(ini, "other manager");
        BepInExInstaller.EnsureDoorstop(zip, game);
        Assert.Equal("other manager", File.ReadAllText(ini));
    }

    [Fact]
    public void Rejects_paths_outside_profile()
    {
        var zip = Pack(("BepInExPack/BepInEx/../../evil.dll", "x"));
        Assert.Throws<InvalidDataException>(() =>
            BepInExInstaller.InstallToProfile(zip, new Profile(Path.Combine(_dir, "profile"))));
        Assert.False(File.Exists(Path.Combine(_dir, "evil.dll")));
    }

    [Fact]
    public void Rejects_unknown_doorstop()
    {
        File.WriteAllText(Path.Combine(_dir, "winhttp.dll"), "");
        Assert.Throws<InvalidOperationException>(() => BepInExInstaller.EnsureDoorstop("unused", _dir));
    }

    [Fact]
    public void Launch_arguments_select_mode()
    {
        Assert.Equal(["-applaunch", "1229490", "--doorstop-enabled", "false"], GameLauncher.BuildArguments(null));

        var profile = new Profile(@"C:\p");
        Assert.Equal(
            [
                "-applaunch", "1229490", "--doorstop-enabled", "true",
                "--doorstop-target-assembly", profile.PreloaderPath,
            ],
            GameLauncher.BuildArguments(profile));
    }

    [Fact]
    public void Log_separates_mod_errors_from_game_errors()
    {
        var log = new GameLog(default, GameLog.Parse(
            """
            [Info   :   BepInEx] 2 plugins to load
            [Error  : Unity Log] NullReferenceException
            Stack trace:
            TMPro.TMP_SubMeshUI.UpdateMaterial () (at <7bb5>:0)

            [Error  : Unity Log] NullReferenceException: oops
            Stack trace:
            Cool.Net.Client+<Run>d__3.MoveNext () (at <7bb5>:0)
            [Error  :Other Mod] broke
            [Error  :   BepInEx] Could not load [X]
            [Warning: Unity Log] [Error : not a header
            """,
            () => new Dictionary<string, string> { ["Cool.Net.Client"] = "Cool" }));

        Assert.Equal(["Cool", "Other Mod", "BepInEx"], log.Entries.Where(e => e.IsModError).Select(e => e.Origin));
        Assert.Contains("TMP_SubMeshUI", Assert.Single(log.Entries, e => e.IsGameError).Text);
        Assert.Equal(6, log.Entries.Count);
    }
}
