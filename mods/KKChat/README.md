# KKChat for Schedule I

KKChat adds text chat and a shared activity feed to the bottom-right of the game HUD. **Enter** opens chat, sends a message, or closes an empty draft. **Escape** discards a draft. Use the mouse wheel or drag the scrollbar to read older messages. The panel moves above the local discard slot when inventory opens.

## Installation

1. Use the Windows x64 **IL2CPP** build of Schedule I **0.4.7f12** with **MelonLoader 0.7.3**. Launch the game once to let the loader generate its interop assemblies, then exit.
2. Open the KKChat player ZIP. Copy `Mods/KKChat.dll` into the game's `Mods` folder. Copy the two default files from `UserData` into the game's `UserData` folder. On upgrades, keep your existing settings.
3. Have the host and every player who wants chat install the same release. Start the game normally, load or join a save, and press Enter after the character is ready.

An ordinary player needs only the DLL and the settings. The source archive includes the build script, tests and inspection tool. The game, Steam and MelonLoader are separate prerequisites. To uninstall, exit the game and remove `Mods/KKChat.dll`. Its two preferences files can also be removed.

## In play

- Chat uses the HUD font, colored names and neutral message text. Names keep their assigned color through reconnects to the same host session. The eight colors repeat for larger groups.
- The activity feed shows a gray **[S]**, green amounts, and orange supplier and shop names. Player names retain their session colors.
- If the host rate limit is reached, a red **Slow down** countdown appears inside the input field. Your draft stays editable. Press Enter to send when the countdown clears.
- Opening chat on a skateboard lets the board coast under its normal physics. Chat captures typing while you ride.
- Each wrapped line and the separators around an activity message use space within the eight-line viewport. Messages fade independently after five seconds. Open chat to see up to 250 retained messages. A late joiner's existing history starts quietly.
- The host announces joins, departures, supplier debt payments and significant confirmed sales, orders and purchases. An unattributed transaction uses neutral wording. The feed reports actual remaining supplier debt after payment.
- The default economic threshold is the greater of **$100** and **5% of the group's current native net worth**. At $5,000 net worth a $250 purchase qualifies. An $800 deal at $1 million does not. Repayments and membership changes have separate switches.
- Native phone, incoming call, tutorial input, dialogue, pause and text-entry interfaces have keyboard priority. Messages can still arrive while you are using them.

## Settings

Edit the MelonPreferences files in the game's `UserData` folder while the game is closed. The next launch reads your changes.

| File | Settings | Default |
| --- | --- | --- |
| KKChat.Host.cfg | Retained messages / Unicode characters per chat message | 250 / 256 |
| KKChat.Host.cfg | Messages per player / rate-limit window | 6 / 5 seconds |
| KKChat.Host.cfg | Minimum significant amount / fraction of net worth | 100 / 0.05 |
| KKChat.Host.cfg | Supplier payments, supplier orders, sales, purchases, joins and leaves | All on |
| KKChat.Local.cfg | Enabled / DebugLogging | true / false |
| KKChat.Local.cfg | Visible lines / screen-width fraction / row background opacity | 8 / 0.25 / 0.30 |
| KKChat.Local.cfg | Fully visible time / fade time | 5 / 1 seconds |

The host's history, validation, rate and economic settings govern the session. Each machine applies its own local presentation settings. HUD scale is inherited automatically. Enabling debug logging adds attachment, session and input-eligibility details to `MelonLoader/Latest.log`. At startup look for `Chat protocol 2 ready`; a game-version mismatch disables the hooks and logs the installed version.

## Compatibility and limitations

This build targets Steam build **25796331**, Unity **2022.3.62f2**, and KKChat protocol **2**. The installed version's FishNet and Steamworks APIs are required. KKChat uses its own Steam channel. Lobby members without the mod are skipped for chat delivery. Live interoperability with a second Steam client, including unmodded peers and reconnects, remains unverified.

Remote cash-only counter purchases take place in the buyer's local wallet and are omitted. The host can observe its own cash checkouts and committed shared-bank purchases. Supplier stash collections record the paid amount and resulting debt without guessing who deposited the cash. Session colors and history expire when the host session ends. Glyph coverage depends on the fonts installed on each client.

## Build from source

Run in PowerShell from the source directory. The build uses the installed x64 .NET SDK compiler, .NET 6 x64 runtime, and the game's generated interop assemblies. The verified compiler was SDK 10.0.301 with runtime 6.0.36.

```powershell
.\build.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Schedule I' -Test -Package
```

The DLL is written to `bin`. Both player and source ZIPs are written to `release`. Add `-Install` to copy the production DLL and any missing default settings into the selected game installation. The optional `-GameProbe` builds the disposable-save test harness separately.

See the [architecture](docs/ARCHITECTURE.md), [verified game hooks](docs/HOOKS.md) and [test report with coverage limits](docs/TEST-REPORT.md).
