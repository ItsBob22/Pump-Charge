using System.IO;
using System.Text;
using PumpCharge.Core;
using Xunit;

namespace PumpCharge.Tests;

public sealed class ThunderstoreTests
{
    private static readonly ThunderstoreCatalog Catalog = Read(
        Listing("Me", "App", "2.0.0",
            ["BepInEx-BepInExPack-5.4.2100", "Me-Lib-1.1.0", "Gone-Away-1.0.0"], downloads: 5),
        Listing("Me", "Lib", "1.2.0", ["Me-Base-1.0.0", "Me-App-1.0.0"], downloads: 50),
        Listing("Me", "Base", "1.0.0", [], downloads: 1, extra: "\"is_deprecated\":true,"),
        Listing("Me", "Adult", "1.0.0", [], downloads: 9, extra: "\"has_nsfw_content\":true,"),
        Listing("ebkr", "r2modman", "3.0.0", [], downloads: 99),
        Listing("BepInEx", "BepInExPack", "5.4.2305", [], downloads: 99));

    private static string Listing(
        string owner, string name, string version, string[] dependencies, int downloads, string extra = "")
    {
        var list = string.Join(",", dependencies.Select(d => $"\"{d}\""));
        return $$"""
            {"name":"{{name}}","owner":"{{owner}}",{{extra}}"versions":[
              {"version_number":"0.9.0","description":"old","dependencies":[],
               "downloads":1,"file_size":1,"is_active":true},
              {"version_number":"{{version}}","description":"new","dependencies":[{{list}}],
               "downloads":{{downloads}},"file_size":7,"is_active":true},
              {"version_number":"9.9.9","description":"pulled","dependencies":[],
               "downloads":0,"file_size":1,"is_active":false}
            ]}
            """;
    }

    private static ThunderstoreCatalog Read(params string[] listings) =>
        ThunderstoreCatalog.Read(new MemoryStream(Encoding.UTF8.GetBytes($"[{string.Join(",", listings)}]")));

    private static Package App => Catalog.Listed.Single(p => p.Name == "App");

    private static ModInfo Mod(string id, string name, string version) => new(id, name, version, "", true);

    [Fact]
    public void Lists_newest_active_versions_without_tools_or_hidden_packages()
    {
        Assert.Equal(["Lib", "App"], Catalog.Listed.Select(p => p.Name));
        Assert.Equal(("2.0.0", "new", 7L, 6L), (App.Version, App.Description, App.Size, App.Downloads));
        Assert.Equal("https://thunderstore.io/package/download/Me/App/2.0.0/", App.DownloadUrl);
    }

    [Fact]
    public void Plan_orders_dependencies_first_and_reports_unavailable_ones()
    {
        var plan = Catalog.Plan(App, []);
        Assert.Equal(["Base", "Lib", "App"], plan.Packages.Select(p => p.Name));
        Assert.Equal(["Gone-Away"], plan.Unavailable);
    }

    [Theory]
    [InlineData("1.0.0", true)]
    [InlineData("1.1.0", false)]
    public void Plan_updates_dependencies_only_when_too_old(string installedVersion, bool updates)
    {
        var plan = Catalog.Plan(App,
            [Mod("Me-Lib", "Lib", installedVersion), Mod("Me-Base", "Base", "1.0.0"), Mod("Away", "Away", "")]);
        Assert.Equal(updates, plan.Packages.Any(p => p.Name == "Lib"));
        Assert.DoesNotContain(plan.Packages, p => p.Name == "Base");
        Assert.Empty(plan.Unavailable);
    }

    [Fact]
    public void Install_state_distinguishes_owners()
    {
        Assert.Equal(InstallState.NotInstalled, App.StateIn([Mod("Other-App", "App", "2.0.0")]));
        Assert.Equal(InstallState.Outdated, App.StateIn([Mod("Me-App", "App", "1.0.0")]));
        Assert.Equal(InstallState.Installed, App.StateIn([Mod("Me-App", "App", "2.0.0")]));
        Assert.Equal(InstallState.Installed, App.StateIn([Mod("App", "App", "1.0.0")]));
    }
}
