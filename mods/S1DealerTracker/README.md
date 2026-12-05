# S1DealerTracker

The tracker shows a row for each recruited dealer in the upper-right HUD, with the dealer's portrait on the right. The dealer with the fewest units comes first. Within each row, products run from lowest to highest count. Internal IDs break ties.

The tracker adds together regular and overflow inventory slots by product ID and keeps different mixes separate. For example, three baggies, two jars and one brick of the same product appear as one icon with **33×**. Package sizes, product icons and dealer portraits come from the game.

## Installation

Use Schedule I 0.4.7f12 for Windows x64 (IL2CPP) with MelonLoader 0.7.3. Close the game and copy `Mods/S1DealerTracker.dll` from the player ZIP into the game's `Mods` folder. Load a save with a recruited dealer. A portrait with no product icons means that dealer's stock is empty. [Download the mod](https://github.com/yousoudev/schedule-i-mods/releases/latest)

## Settings

After the first launch, close the game and edit the `[S1DealerTracker]` section in `UserData/MelonPreferences.cfg`.

| Setting | Default | Effect |
| --- | --- | --- |
| `Enabled` | `true` | Shows the tracker. |
| `Scale` | `1.0` | Scales the tracker relative to the HUD, from 0.5 to 2.5. |
| `OffsetX` | `0` | Positive values move the tracker left. |
| `OffsetY` | `0` | Positive values move the tracker down. |
| `BackgroundOpacity` | `0.38` | Sets the shared background opacity from 0 to 1. |
| `HideEmptyDealers` | `false` | Hides dealers with confirmed zero stock. |

At zero offset the tracker sits at the top-right edge and moves down to make room for other HUD elements. Each quantity has its own dark background. Product icons wrap onto another line when space is tight. The tracker hides while loading, paused, or using the phone or character inventory.

## Multiplayer

Install on the host and on each client that wants the tracker. The host uses the game's FishNet messages to send the ten overflow slots when a recruited dealer becomes available to a connected player. Ordinary inventory updates carry subsequent changes. The host can hide its own HUD and still synchronize stock. Players without the mod can join.

A client displays a row once the game has replicated the dealer and all overflow slots have arrived. This was tested on a local FishNet host. Verification with two Steam players and with a standalone dedicated server remains outstanding.

## Build and test

Use PowerShell 7, an x64 .NET SDK and the .NET 6 x64 runtime. Launch the game once with MelonLoader to generate the IL2CPP references. Run the following command from this directory.

```powershell
.\build.ps1 -Test -Package -GameDir 'D:\SteamLibrary\steamapps\common\Schedule I'
```

The DLL is written to `bin/` and the ZIP to `release/`. Add `-Probe` to build the separate in-game QA mod. Use `python tests/prepare_fixture.py <source-save> <new-test-directory>` to make a test copy of a save with the six recruitable dealers. Temporarily install the tracker and QA DLLs, then launch with `--dealer-tracker-qa=<absolute-test-directory>`. Read the results in `MelonLoader/Latest.log` and remove the QA DLL after the run.
