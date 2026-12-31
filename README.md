![Pump Charge — ULTRAKILL mod manager for Windows and Steam](.github/pump-charge.svg)

<p align="center">
  <a href="https://github.com/ItsBob22/Pump-Charge/releases"><strong>Download Pump Charge (pre-release)</strong></a> &nbsp; // &nbsp;
  <a href="#first-launch">First launch</a> &nbsp; // &nbsp;
  <a href="#build-from-source">Build from source</a>
</p>

**Pump Charge** is a mod manager for the Steam version of ULTRAKILL on 64-bit Windows. Keep a profile for P-rank attempts, duplicate it for experiments, or hit **PLAY VANILLA** to skip mods for a run.

## First launch

1. Close ULTRAKILL. Download `PumpCharge.exe` from [Releases](https://github.com/ItsBob22/Pump-Charge/releases) and run it. The release build includes the .NET runtime.
2. Check the ULTRAKILL build number in the sidebar. If the game wasn't detected, click **CHANGE GAME FOLDER** and select your Steam installation of ULTRAKILL.
3. Click **INSTALL BEPINEX**. Once setup finishes, the button changes to **PLAY MODDED**.
4. Open **BROWSE**, find a mod on Thunderstore and click **INSTALL**. Already have a mod? Drop its `.zip` or `.dll` anywhere in the window.
5. Check the enabled mods under **MODS**, then hit **PLAY MODDED** to launch through Steam.

> [!TIP]
> **PLAY VANILLA** disables the mod loader for that launch. Your active profile stays intact.

## Try a mod without losing your setup

Close the game, open **PROFILES** and click **DUPLICATE** beside your usual profile. Rename the copy, select it, then install the new mod. Each profile has its own BepInEx plugins, configs and log.

| Panel | What you can do |
| --- | --- |
| **MODS** | Toggle individual mods, import local files or open the active mod folder. |
| **PROFILES** | Create, duplicate, rename and switch setups. |
| **BROWSE** | Search Thunderstore, install packages with their dependencies and update installed mods. |
| **CONFIGS** | Edit mod settings. You can also drop a `.cfg` file into the window to import it. |
| **LOG** | Check the last modded run for errors. |

If a run breaks, check **LOG**, close ULTRAKILL and disable the newest mod under **MODS**. Select your original profile to go back to the setup that worked.

<details>
<summary><strong>Where does Pump Charge put my files?</strong></summary>

Paste `%APPDATA%\PumpCharge` into File Explorer. Back up the `profiles` directory to keep your mod setups and `settings.json` to preserve your game path and active profile.

Pump Charge installs the Doorstop loader in the game folder. The BepInEx files for each profile live under `profiles`.

</details>

## Build from source

Use Windows with the **.NET 10 SDK**. From the repository root, run these commands in PowerShell.

```powershell
dotnet build PumpCharge.slnx
dotnet test tests/PumpCharge.Tests --no-build
dotnet run --project src/PumpCharge
```

To produce a standalone `dist\PumpCharge.exe` like the [release workflow](.github/workflows/release.yml), run

```powershell
dotnet publish src/PumpCharge -c Release -r win-x64 --self-contained -o dist -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```
