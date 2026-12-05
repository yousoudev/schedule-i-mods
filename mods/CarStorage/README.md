# CarStorage

CarStorage gives the Hotbox and Cheetah the same 16-slot trunk as the Veeper. The Hotbox gains 11 slots and the Cheetah gains 12. The mod sets the trunk capacity as the game creates the inventory, so items already in the vehicle keep their positions. Other vehicles use their original capacity.

## Installation

With the game closed, copy `Mods/CarStorage.dll` from the player ZIP into the game's `Mods` directory. In co-op, install the same DLL on the host and every client. The release targets Schedule I 0.4.7f12 for Windows x64 (IL2CPP) and MelonLoader 0.7.3.

## Verification

A save made in the unmodified game had cargo in four vehicles. With the mod installed, the Hotbox, Cheetah and Veeper each showed 16 slots and the Shitbox showed five. After saving and reloading, slot 16 still held seven units of soil in the Hotbox and eight in the Cheetah. The original slots retained their contents and quantities.

A local FishNet host received the expected slot index, item and quantity for changes to both trunks. The targeted inventory send was exercised by calling the game's send method directly. A session with a second Steam player remains unverified.

## Build

Run `.\build.ps1` from this directory in PowerShell. Supply `-GameDir` if the game is installed elsewhere. The build uses an x64 .NET SDK, the .NET 6 x64 runtime and the game's MelonLoader-generated assemblies. The DLL is written to `bin/CarStorage.dll`.
