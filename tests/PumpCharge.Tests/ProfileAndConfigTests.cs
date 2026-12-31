using System.IO;
using PumpCharge.Core;
using Xunit;

namespace PumpCharge.Tests;

public sealed class ProfileAndConfigTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pumpcharge-test").FullName;
    private readonly ProfileStore _store;

    public ProfileAndConfigTests() =>
        _store = new ProfileStore(Path.Combine(_dir, "profiles"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Opens_named_profile_and_falls_back_to_default()
    {
        Assert.Equal("Default", _store.Open(null).Name);
        _store.Create("Testing");
        Assert.Equal("Testing", _store.Open("testing").Name);
        Assert.Equal("Default", _store.Open("deleted").Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("a/b")]
    [InlineData("..")]
    [InlineData("nul")]
    [InlineData("dot.")]
    [InlineData("DEFAULT")]
    [InlineData("12345678901234567890123456789012345678901")]
    public void Rejects_bad_names(string name)
    {
        _store.Create("Default");
        Assert.Throws<ArgumentException>(() => _store.Create(name));
        Assert.Single(_store.List());
    }

    [Fact]
    public void Duplicate_copies_mods_and_config_but_not_log_or_cache()
    {
        var source = _store.Create("Main");
        foreach (var file in new[] { "plugins/A/a.dll", "config/a.cfg", "cache/x.dat", "LogOutput.log" })
        {
            var path = Path.Combine(source.Root, "BepInEx", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
        var copy = _store.Duplicate(source);

        Assert.Equal("Main copy", copy.Name);
        Assert.True(File.Exists(Path.Combine(copy.PluginsPath, "A", "a.dll")));
        Assert.True(File.Exists(Path.Combine(copy.ConfigPath, "a.cfg")));
        Assert.False(File.Exists(copy.LogPath));
        Assert.False(Directory.Exists(Path.Combine(copy.Root, "BepInEx", "cache")));
        Assert.Equal("Main copy 2", _store.Duplicate(source).Name);
    }

    [Fact]
    public void Rename_and_delete()
    {
        var a = _store.Create("a");
        Assert.Throws<ArgumentException>(() => _store.Delete(a));
        _store.Create("b");
        Assert.Throws<ArgumentException>(() => _store.Rename(a, "B"));
        a = _store.Rename(a, "A");
        Assert.Equal(["A", "b"], _store.List().Select(p => p.Name));
        var readOnly = Path.Combine(a.Root, "locked.dll");
        File.WriteAllText(readOnly, "");
        File.SetAttributes(readOnly, FileAttributes.ReadOnly);
        _store.Delete(_store.Rename(a, "c"));
        Assert.False(Directory.Exists(Path.Combine(_dir, "profiles", "c")));
        Assert.Equal("b", Assert.Single(_store.List()).Name);
    }

    [Fact]
    public void Carries_over_data_from_the_old_app_name()
    {
        var (old, current) = (Path.Combine(_dir, "UltraManager"), Path.Combine(_dir, "PumpCharge"));
        Assert.Equal(current, AppData.Locate(_dir));

        new ProfileStore(Path.Combine(old, "profiles")).Create("Mine");
        var file = Path.Combine(old, "open.log");
        using (File.Create(file)) Assert.Equal(old, AppData.Locate(_dir));
        Assert.True(File.Exists(file));

        Assert.Equal(current, AppData.Locate(_dir));
        Assert.True(Directory.Exists(Path.Combine(current, "profiles", "Mine")));
        Assert.False(Directory.Exists(old));

        Directory.CreateDirectory(old);
        Assert.Equal(current, AppData.Locate(_dir));
        Assert.True(Directory.Exists(old));
    }

    private const string Config =
        "## Settings file was created by plugin Cool Mod v1.2.3\r\n## Plugin GUID: me.cool\r\n\r\n" +
        "[Combat]\r\n\r\n## Damage dealt.\r\n## Second line.\r\n# Setting type: Single\r\n# Default value: 1\r\n" +
        "# Acceptable value range: From 0 to 10\r\nDamage = 2.5\r\n\r\n" +
        "# Setting type: Mode\r\n# Default value: A\r\n# Acceptable values: A, B\r\nMode = A\r\n\r\n" +
        "[Other]\r\n\r\n# Setting type: String\r\n# Default value: \r\nDamage = x=y # not a comment\r\n\r\n" +
        "# Setting type: Level\r\n# Default value: Warn\r\n# Acceptable values: Info, Warn\r\n" +
        "# Multiple values can be set at the same time by separating them with , (e.g. Debug, Warning)\r\n" +
        "Levels = Info, Warn\r\n";

    [Fact]
    public void Parses_config_metadata()
    {
        var path = Path.Combine(_dir, "me.cool.cfg");
        File.WriteAllText(path, Config);
        var file = ConfigFile.Read(path);

        Assert.Equal("Cool Mod", file.Name);
        Assert.Equal(["Combat/Damage", "Combat/Mode", "Other/Damage", "Other/Levels"],
            file.Entries.Select(e => $"{e.Section}/{e.Key}"));
        var damage = file.Entries[0];
        Assert.Equal(("2.5", "Damage dealt. Second line.", "Single", "1"),
            (damage.Value, damage.Description, damage.Type, damage.Default));
        Assert.Equal((0, 10), damage.Range);
        Assert.Equal("x=y # not a comment", file.Entries[2].Value);
        Assert.True(file.Entries[3].AllowsSeveral);
    }

    [Fact]
    public void Validates_by_type_range_and_choices()
    {
        var path = Path.Combine(_dir, "me.cool.cfg");
        File.WriteAllText(path, Config);
        var entries = ConfigFile.Read(path).Entries;

        Assert.Null(entries[0].Validate("0.5"));
        Assert.NotNull(entries[0].Validate("0,5"));
        Assert.NotNull(entries[0].Validate("11"));
        Assert.NotNull(entries[0].Validate("NaN"));
        Assert.Null(entries[1].Validate("B"));
        Assert.NotNull(entries[1].Validate("C"));
        Assert.Null(entries[2].Validate(""));
        Assert.Null(entries[3].Validate("Warn, Info"));
        Assert.NotNull(entries[3].Validate("Warn, Nope"));
        Assert.NotNull(new ConfigEntry("", "", "") { Type = "Int32" }.Validate("1.5"));
    }

    [Fact]
    public void Saving_changes_only_the_chosen_line()
    {
        var path = Path.Combine(_dir, "me.cool.cfg");
        File.WriteAllText(path, Config);
        ConfigFile.SetValue(path, "Other", "Damage", "new");

        Assert.Equal(Config.Replace("Damage = x=y # not a comment", "Damage = new"), File.ReadAllText(path));
        Assert.Throws<InvalidDataException>(() => ConfigFile.SetValue(path, "Other", "Gone", "1"));
        Assert.Throws<ArgumentException>(() => ConfigFile.SetValue(path, "Other", "Damage", "a\nb"));
        Assert.Equal([path], Directory.GetFiles(_dir));
    }
}
