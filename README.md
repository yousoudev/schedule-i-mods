# Schedule I Mods

Four independent MelonLoader mods for the Windows x64 IL2CPP edition of *Schedule I*. Download the **All-Mods** ZIP to install all four together, or pick an individual mod from the same release. [Download the mods](https://github.com/yousoudev/schedule-i-mods/releases/latest)

| Mod | What changes in the game | Who installs it in co-op? |
| --- | --- | --- |
| [KKChat](mods/KKChat/) | Press **Enter** to chat in the lower-right HUD. The shared feed also reports players joining or leaving, supplier repayments, and sales, orders or purchases that meet the host’s threshold. Open chat to scroll through recent messages. | The host and each player who wants chat. Use the same version. |
| [CarStorage](mods/CarStorage/) | Expands the Hotbox trunk from **5 to 16 slots** and the Cheetah trunk from **4 to 16 slots**. Existing cargo keeps its slot positions. Both vehicles now match the Veeper’s capacity. | The host and every player. |
| [S1DealerTracker](mods/S1DealerTracker/) | Shows each recruited dealer’s portrait and remaining stock in the upper-right HUD. It counts individual units across regular and overflow slots, keeps different mixes separate, and puts the dealer with the least stock first. | The host and each player who wants the tracker. |
| [S1BlockadeOverride](mods/S1BlockadeOverride/) | Opens both gates of a police checkpoint when a player knocks out or kills an officer assigned to it. The checkpoint stays open through a save and reload until the next in-game day. | The host only. Joining players receive the gate state through the game. |

## Installation

1. Use **Schedule I 0.4.7f12** for Windows x64 (IL2CPP) with **MelonLoader 0.7.3**. Launch the game once with MelonLoader, then close it.
2. Open the ZIP you downloaded and copy its contents into the folder containing `Schedule I.exe`. Each DLL belongs directly in `Mods/`, for example `Mods/CarStorage.dll`.
3. KKChat includes two default `.cfg` files in `UserData/`. On an upgrade, keep your existing settings. Start the game and load or join a save.

The individual mod pages cover settings, controls and test coverage. The recorded multiplayer checks used local hosts, simulations or loopback clients. A full session with two Steam accounts remains unverified.

## Build the release

Use PowerShell 7, an x64 .NET SDK, the .NET 6 x64 runtime and a local game installation with its MelonLoader interop assemblies already generated. From the repository root, set `-GameDir` to your game folder.

```powershell
.\build-release.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Schedule I'
```

The script builds the four DLLs, runs the available automated tests, and writes five installable ZIPs to `release/`. Each project also has its own build script under `mods/`.
