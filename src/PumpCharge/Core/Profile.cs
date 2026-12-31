using System.IO;

namespace PumpCharge.Core;

public sealed class Profile(string root)
{
    public string Root { get; } = root;
    public string Name => Path.GetFileName(Root);
    public string PreloaderPath => Path.Combine(Root, "BepInEx", "core", "BepInEx.Preloader.dll");
    public string PluginsPath => Path.Combine(Root, "BepInEx", "plugins");
    public string ConfigPath => Path.Combine(Root, "BepInEx", "config");
    public string LogPath => Path.Combine(Root, "BepInEx", "LogOutput.log");
    public bool HasBepInEx => File.Exists(PreloaderPath);
}
