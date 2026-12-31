using System.Diagnostics;
using System.IO;

namespace PumpCharge.Core;

public static class GameLauncher
{
    public static bool IsRunning
    {
        get
        {
            var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameLocator.ExeName));
            foreach (var p in processes) p.Dispose();
            return processes.Length > 0;
        }
    }

    public static IReadOnlyList<string> BuildArguments(Profile? profile)
    {
        string[] steam = ["-applaunch", GameLocator.AppId];
        return profile is null
            ? [.. steam, "--doorstop-enabled", "false"]
            : [.. steam, "--doorstop-enabled", "true", "--doorstop-target-assembly", profile.PreloaderPath];
    }

    public static void Launch(string steamPath, Profile? profile)
    {
        if (IsRunning) throw new InvalidOperationException("ULTRAKILL is already running.");
        var info = new ProcessStartInfo(Path.Combine(steamPath, "steam.exe")) { UseShellExecute = false };
        foreach (var arg in BuildArguments(profile)) info.ArgumentList.Add(arg);
        Process.Start(info)?.Dispose();
    }
}
