# KKChat 1.1.0 verification

Tested on 25 November 2026 with Windows x64, Steam build 25796331, Schedule I 0.4.7f12 IL2CPP, Unity 2022.3.62f2, MelonLoader 0.7.3 and .NET 6.0.36. The 1.1.0 suite loaded two disposable main-world saves in a batch-mode copy of the installed game. The resolution sweep below was recorded in the preceding graphical 1.0.0 run. The separate model suite ran the shipping authority, replica, rules and wire encoder/decoder with simulated peers.

## Actual multiplayer coverage

**One real Listen Server host, zero remote Steam clients.** Local authority, the host's own echo, live HUD and native transaction callbacks ran inside the game. Three simulated receiving replicas exercised message synchronization. No remote Steam packets, second machine, multiplayer invitation or actual remote caller attribution were verified. The simulated checks cover protocol behavior after a sender has been identified.

## In-game checks

**43 checks passed, 0 failed** in the final batch run. The same game process returned to the menu and loaded a second marked save. [Runtime log excerpts](runtime-checks.txt)

| Area | Observed result |
| --- | --- |
| Typing and controls | A queued Unity Enter opened and focused the TMP field. The chat captured gameplay keys and camera look. Submitting restored them and added one authoritative row. Enter on a whitespace-only draft closed the input without publishing. Escape discarded the draft, left the pause menu closed, and allowed a later reopen. |
| Cooldown | Filling the host window and pressing Enter kept the rejected draft in the field and displayed the private countdown. The notice expired and the next Enter sent the draft exactly once. |
| Input caret | Both the empty field and a draft ending in a fallback-font emoji produced a vertically centered native caret mesh. |
| Activity colors | In a native debt-payment row, TMP character data contained the gray system prefix, green amount and orange supplier color. Model tests also covered shop names, a second amount, escaped markup and retained player identity colors. |
| Motion while typing | The on-foot controller carried an existing impulse for 0.51 m during the sample. A mounted board started at 5 m/s and still traveled forward at 4.92 m/s with chat open. Brake, steer and jump keys left riding input neutral. Closing returned to the same mounted board. |
| Native interfaces | An active incoming-call notification, tutorial hint, text-entry screen and pause menu retained Enter. A hint that closed on the same keypress left chat closed. |
| Local inventory | With the discard slot visible, the panel anchor rose from 109.5 to 196.5 HUD units. A host message arrived while inventory was open. Closing inventory restored 109.5. |
| Shared economy | The native net-worth query returned 1,908.5. Two consecutive supplier changes produced one order and one payment. In the graphical run a $450 order raised debt from $0 to the fixture cap of $275. Collection reported **$275 paid, $0 remaining**. |
| Completed sales | A native server handover produced one $350 receipt announcement. A $5 handover was omitted. These tests called the native handover with fixture inputs. |
| Purchases and delivery | Committed $200 delivery and $210 purchase ledger entries each generated one event. A transfer and a $5 purchase were omitted. At an actual cash counter an unaffordable attempt retained its cart and produced no event. Funding and buying the same cart cleared it and announced once. Ledger tests invoked the native transaction entry point with a registered shop name. |
| History | After expiry the closed panel disappeared. Sending 251 long system messages retained 250. Opening chat exposed its scrollbar, the native mouse wheel moved its thumb, and a new arrival preserved the visible reading anchor while the FIFO evicted its oldest entry. The row pool stayed within the viewport-sized bound. |
| HUD scaling | Changing the native HUD CanvasScaler reference resolution during play preserved the configured width fraction and right margin. Graphical measurements across five window sizes appear below. |
| Scene lifetime | Returning to the menu cleared history and released host authority. A second save started a fresh session in the same process, with one chat panel, no old messages and exactly one echo on submission. |

### Graphical resolution sweep

The game changed window size in the loaded world and reported the following RectTransforms. Measurements are in HUD units. Message text used the HUD's OpenSans-SemiBold SDF font. Literal angle-bracket markup remained visible as text.

| Window | HUD width × height | Closed panel | Right / bottom margins from canvas edges |
| --- | --- | --- | --- |
| 1280 × 720 | 1920 × 1080 | 480 × 200 | 12 / 109.5 |
| 1920 × 1080 | 1920 × 1080 | 480 × 200 | 12 / 109.5 |
| 2560 × 1440 | 1920 × 1080 | 480 × 200 | 12 / 109.5 |
| 3840 × 2160 | 1920 × 1080 | 480 × 200 | 12 / 109.5 |
| 3440 × 1440 | 1920 × 803.72 | 480 × 200 | 12 / 109.5 |

The supplied attachment contained the specification text. The placement reference used for implementation was the installed game's actual hotbar, balances and discard slot.

## Deterministic simulation

**27 checks passed.** The additional tests cover the exact retry time, a private correlated reply, live and historical highlight ranges, and literal player text. Three replicas received 300 interleaved accepted submissions, including duplicate deliveries. All retained the same ordered 250 rows, with one copy of each surviving message. A late replica installed a silent snapshot and caught up from sequence 300 to 301. The suite covered stale snapshots, wrong sessions, sequence gaps, reconnect color reuse, ten same-name identities, independently rate-limited sends at the same timestamp, Unicode boundaries, literal markup, invalid request direction, invalid UTF-8, oversized/trailing/truncated data and protocol mismatch. The decoder handled 2,000 seeded snapshot mutations.

Economic checks included $120 at $1,000 worth, $800 at $1 million, equality at the threshold, a fractional amount just below it, and zero, negative, missing and nonfinite worth. Fade checks covered the hold boundary, half opacity, expiry and historical arrivals.

## Outstanding verification and limits

- The Steam discovery/transport handshake, mapping a real remote Steam sender to a FishNet owner, remote disconnect/reconnect and mixed-version or unmodded lobbies still need a two-account run. The same applies to two players concurrently performing economic transactions or independently opening inventory.
- Remote cash-only counter purchases lack a host-observable semantic checkout in this build. Stash repayments have reliable amounts and final debt but lack a reliable payer. Remote significance uses the first authoritative snapshot at the host hook, which can follow an earlier client-side inventory change.
- Windowed resolution changes and a live HUD scaler change were exercised. Exclusive fullscreen transitions, every dialogue/mod interaction, all Unicode fallback glyphs, manual thumb dragging and multi-hour frame-time profiling were outside the run. The pool test establishes an object-count bound.
- Unity emitted a native weather update exception during scene teardown in one batch run. Its stack was in the game's weather coroutine. The subsequent menu cleanup assertion passed.
- The native RPC wrappers, ledger title strings, HUD fields and transport are specific to this game build. Changing the version guard alone is insufficient to establish compatibility. [Verified game hooks](HOOKS.md)

## Reproducing the tests

Run `.\build.ps1 -Test` for the deterministic checks. To build the separate runtime harness, add `-GameProbe`. In a disposable copy of the matching game install, place both built DLLs in `Mods`. Use two disposable copies of a native save with the intro completed. Put an empty file with suffix `.kkchat-disposable` **beside each save directory**, for example `C:\QA\first.kkchat-disposable` for `C:\QA\first`. The probe requires a marker before loading a fixture. The suite changes wallet, shop and debt state in the test world.

```powershell
& '.\Schedule I.exe' -batchmode --melonloader.agfoffline --kkchat-suite '--kkchat-test-save=C:\QA\first' '--kkchat-reload-save=C:\QA\second'
```

The probe writes named assertions and a final pass/fail total to `MelonLoader/Latest.log` and quits. Omit `--kkchat-suite` and `-batchmode` for the graphical resolution sweep. The runtime probe is excluded from the player release.
