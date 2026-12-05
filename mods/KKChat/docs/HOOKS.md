# Game hook catalog

Identifiers below are from the Windows IL2CPP installation of Schedule I 0.4.7f12. The build references the interop assemblies generated locally by MelonLoader. The numbered suffixes on RPC methods are part of their names in this build. Use the inspection tool against each new game build before changing the version guard.

## Multiplayer and UI

| Native entry point or data | Use and evidence |
| --- | --- |
| `LoadManager.IsGameLoaded`, `IsLoading`, `LoadedGameFolderPath`, `ExitToMenu` | Gate startup on the world and reset when leaving. The live host was observed through initialization and menu return. |
| `Player.Local`, `Player.PlayerList`, `Player.PlayerLoaded`, `Player.PlayerName`, `Player.Owner` | Bind the player model and display name to a live FishNet connection. The harness observed a valid, active, authenticated local player and owner in the loaded world. |
| `InstanceFinder.IsServer`, `ClientManager.Connection`, `ServerManager.Clients`, `NetworkConnection.GetAddress()` | Select host authority and validate that the mapped remote connection is still registered. FishNet's connection address delegates to the game's transport. The Steam transport maps peers to Steam IDs. The remote branch was inspected on disk. |
| `Lobby.LobbyID`, `Lobby.GetSessionConnectionIdentifier()`, Steam lobby owner and member data | Discover a compatible peer and cross-check the host endpoint. A second authenticated Steam endpoint is required to exercise this branch live. |
| `HUD.canvasRect`, `HUD.topScreenText.font`, `HotbarContainer`, `cashSlotContainer`, `onlineBalanceContainer`, `discardSlot.Rect` | Anchor in HUD space, read native OpenSans-SemiBold SDF, clear active slot bounds. Verified against the live HUD and five resolutions. |
| `GameplayMenu.IsOpen`, `GameplayMenuInterface.CharacterInterface` | Read local inventory presentation. In the test world the visible discard slot raised the chat by 87 native units. |
| `SceneState.Current.InGame`, `SceneState.ActiveState`, player on-foot and character states | Push and pop a native chat state with movement, equipment and look restrictions. Movement and camera restrictions were checked at runtime. |
| `GameInput.IsTyping`, `GameInput.HandleExitInputs`, `PauseMenu.CanTogglePause` | Harmony patches expose focused chat as typing and suppress competing exit/pause handling while the chat owns the key. Runtime checks covered submit, Escape and controls after closing. |
| `Player.ActiveSkateboard`, `Skateboard_Equippable.State`, `Skateboard.GetInput`, `Skateboard.FixedUpdate` | The mounted board owns a distinct input state. Keeping its equipment active lets native hover, friction and physics continue while chat owns input. The test mounted a real board, set a starting velocity, typed steering/braking/jump keys, and measured forward movement. |
| `TMP_InputField.GenerateCaret` | A postfix centers the chat input's caret quad in field coordinates. TMP retains horizontal positioning, scrolling, selection and blink. The runtime test measures the actual generated mesh for empty and typed input. |
| `CallNotification.IsOpen`, `CallInterface.IsOpen`, `Phone.IsOpen`, `DialogueCanvas.IsOpen`, `HintDisplay.InputPromptObj`, `TextInputScreen.IsOpen`, selected Unity `Selectable` | Give native interfaces first use of Enter. The suite opened real call-notification, tutorial-hint, text-input and pause interfaces in the world. |

## Economic hooks

| Native method | Meaning and check |
| --- | --- |
| `MoneyManager.GetNetWorth()` | Shared native metric. Starts with the bank balance and invokes the game's registered contributors, including players, properties, businesses, vehicles and storage. In the host fixture this returned **1,908.5**. KKChat calls it only at relevant native transaction boundaries. |
| `Supplier.RpcLogic___ChangeDebt_431000436` | Native callers include debt recovery and a confirmed dead-drop order. Capture entry debt and confirm a signed change afterward. For a payment use the actual decrease and final debt. For an order use the confirmed order value with a positive change, allowing the game to clamp the financed balance. |
| `Customer.RpcLogic___ProcessHandoverServerSide_3315874220` and `ProductManager.RecordContractReceipt` | Capture worth at accepted handover entry, then read the completed player receipt's `AmountPaid`. Publish once after the handover returns. A receipt outside that scope, targeted receipt replication, or a dealer/cartel receipt cannot trigger this hook. |
| `Cart.Buy`, `Cart.GetPriceSum()`, `MoneyManager.cashBalance` | Validate host-local cash checkout with the emptied cart and matching wallet debit. The native unaffordable and funded checkout paths were both run. |
| `MoneyManager.RpcLogic___ReceiveOnlineTransaction_1419830531` | Observe one committed, negative, single-quantity ledger entry for a registered shop. Require the expected change in `onlineBalance`. Native `Cart.Buy` and `DeliveryShop.SubmitOrder` supply the exact prefixes `Purchase from ` and `Delivery from `. Other titles, including transfers, are ignored. |
| `ShopInterface.AllShops`, `Supplier.Shop` | Resolve the named shop and classify supplier-counter purchases as orders. The supplier registry is consulted during checkout only. |
| `Customer.RpcReader___Server_ProcessHandoverServerSide_3315874220`, `Supplier.RpcReader___Server_ChangeDebt_431000436`, `MoneyManager.RpcReader___Server_CreateOnlineTransaction_1419830531` | Use the reader's actual sender connection within the synchronous call. A host-local cash purchase uses the authenticated host. Outside a reliable sender scope the feed uses neutral wording. Stash repayments are always neutral. |
| `MoneyManager.FormatAmount` | Use the native currency formatter for amount and balance text. |

## Re-inspection

From the source directory, inspect type and member names with the installed loader's copy of Mono.Cecil. Use `-GameDir` for a different install path. The default mode reads the interop assemblies; `-Native` reads the matching local Cpp2IL output.

```powershell
.\tools\Inspect.ps1 -Types 'MoneyManager$' -Members 'GetNetWorth|OnlineTransaction|FormatAmount'
.\tools\Inspect.ps1 -Types 'Customer$|Supplier$' -Members 'HandoverServerSide|ChangeDebt'
.\tools\Inspect.ps1 -Types 'HUD$|TextInputScreen$' -Members 'canvasRect|Slot|InputField'
```

The original installation contained stale generated Cpp2IL output mixed with newer assemblies. Regenerating that output allowed MelonLoader to start and produce matching references. The old generated directory was preserved locally as `cpp2il_out.before-KKChat`. This was a repair of the development installation and is outside the player installation procedure.
