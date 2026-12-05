# Architecture

## Authority and lifetime

The game already owns player authentication and connection lifetime. KKChat binds each fully loaded native Player to its authenticated FishNet Owner. Remote identities come from the Steam endpoint of that connection and are matched to Steam's packet sender. The native player record provides the display name. A submission carries text, the client connection nonce and the session ID. It has no fields for the sender, color or event type.

The host creates an in-memory Authority for the active save and connection. It assigns a color to each stable identity, stores the binding through temporary departures and allocates a single increasing sequence number for each accepted message. A message ID consists of the host's session GUID and the sequence. Messages carry host UTC time, type, optional actor and text. Joining players receive all retained identity bindings, including disconnected players. Offline hosting uses a local identity when Steam is unavailable.

The host's own submission passes through the same validator and publisher as a remote submission. A sender sees its message when the host publishes it. The host's replica gets that publication directly. Remote clients get it on the reliable channel. Protocol 2 adds a numbered private send result. A remote draft waits for its matching host reply. Reaching the host's sliding-window limit returns the time remaining until the oldest counted send expires. The input retains the draft and displays a local countdown. Reliable delivery and a single outstanding submission per client keep repeat Enter presses from enqueueing the same draft. Every Unity object, identity map, sequence allocation and UI update is accessed on the game's main thread.

## Discovery, delivery and synchronization

The base game's FishNet stack owns gameplay RPCs. KKChat uses the bundled Steamworks.NET API on a separate reliable P2P channel, **0x4B4B**. This avoids adding network behaviours to existing native prefabs or changing the game's RPC registration. The client checks the lobby owner against the game's session connection identifier. Lobby member metadata advertises a protocol version and a nonce. Both ends send on the channel to establish the Steam P2P session. The host separately checks the current authenticated FishNet connection for each request.

The host queues a snapshot of the current session, watermark, colors, limits and retained FIFO, then enrolls the client for live delivery in the same update. Steam carries the snapshot and later messages on the same reliable ordered channel. The replica ignores duplicate sequence numbers and stale snapshots. A gap starts a fresh nonce and requests another snapshot. Snapshot entries receive an expired local arrival time. Live arrivals use the local monotonic clock for fading.

Wire readers enforce direction, strict UTF-8, per-field size limits, sequential history and a bounded packet length before applying data. A poll reads up to 32 packets per frame. The host normalizes controls and whitespace, validates Unicode scalar counts, and applies an identity-specific sliding window. UI formatting escapes all literal opening angle brackets. Only host code creates activity messages.

The roster is refreshed from the game's player list every 0.4 seconds. HUD replacement only recreates the view. A connection or save change creates a new session. Exit to menu, network teardown and deinitialization release the private channel and clear session state. Current behavior assumes one listen host for the session. The transport is tied to Valve's legacy P2P API bundled with this game version. [Steam networking reference](https://partner.steamgames.com/doc/api/ISteamNetworking)

## Local HUD and controls

The chat's RectTransform is parented to the native HUD canvas. Its width is a fraction of that canvas and its right margin is 12 HUD units. Visible hotbar and balance bounds are transformed into the same coordinate system. Local inventory clearance uses the actual discard-slot bounds and height. The layout follows resolution and canvas changes without another scaler.

TextMeshPro measures each wrapped row at its actual width. A masked viewport limits the displayed height to the configured number of line heights, including the space for separators. Layout is recalculated on model changes or width changes. Measured rows are cached and rendering reuses a viewport-sized row pool. Scrolling records the first visible sequence and its offset. Eviction of that sequence moves the reader to the oldest remaining row. At the bottom, the view follows new arrivals.

Each live row tracks its own arrival time and fades independently. Opening chat displays retained rows at full opacity. Closing it reevaluates their original arrival times. Expiry hides the whole panel when no row remains visible. The native HUD font is cloned once so optional installed Windows fallback fonts can be added for chat alone.

Economic messages carry plain text with host-generated ranges for currency values and supplier or shop names. Both live delivery and history snapshots carry the ranges. The renderer escapes literals, then applies a fixed color for each range. The gray system prefix and the player's assigned name color are rendered separately.

Opening requires an eligible state on two consecutive frames. This accommodates a native prompt which consumes Enter and disappears earlier on its input frame. A chat state frees the cursor and captures controls. While riding, it inherits the board state's movement and equipment properties so the board stays mounted and continues its physics update. The native riding state yields its driving inputs to chat. Closing pops the chat state and restores the prior eligible selection. The Escape press remains claimed until release to prevent the pause menu opening on the same input. Empty and whitespace-only drafts close on Enter. The input's native TMP caret keeps its horizontal position and blink. Its vertical span is centered on the input rectangle independently of the glyph next to it.

## Transaction consistency

Activity hooks run only on a ready host and inspect semantic native operations. Each invocation retains its own entry balance or debt, session and native net worth where required. A postfix checks the committed outcome. Synchronous FishNet reader scopes carry an authenticated initiator when available, and finalizers restore the previous scope. Receipts are scoped to an accepted customer handover. Collections, transfers and ordinary balance replication alone cannot generate a generic purchase.

The native net-worth getter computes the shared group's position from the online balance and registered game contributors. KKChat asks the getter at the host hook's entry. A remote inventory change may already have happened before its transaction reaches the host. Missing or nonfinite worth suppresses significance-dependent activity. Zero and negative worth use the configured absolute floor. Native currency uses float values. The normal significance comparison widens them to decimal, and messages use the game's currency formatter. [Hook details](HOOKS.md)
