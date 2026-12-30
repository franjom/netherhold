---
systems: [audio]
---
# Runtime sound requests

## Decoder boundary

The runtime media reader and decoder are in DK2.Data.Media (ADR-0583). NLayer3.0.0 decodes
FrontEndHD entry0 to26112 mono samples (68 LayerI frames) and Mentor entry0 to58752 mono
samples (51 LayerII frames), both22050Hz. No derived assets are written to disk. Decoding runs on
worker threads, not the frame thread (ADR-0686, a remake policy).

## Category and sample selection

STRONGLY INFERRED from DKII.EXE v1.70, read in Ghidra2026-10-29:

- `0x00532670`: label hover requests group783 (0x30F) in the front-end category.
  Its sound latch resets after the eight-frame glow fade, rather than immediately on leaving.
- The widget table at `0x006AC8C4`, stride48: slot32 names FRONT_END and slots33..36 OBJECT_FE_PARCHMENT
  (press groups778..782 for 32..36, release ids zero); the full table is [sound-effects-interface.md section 1](sound-effects-interface.md#1-the-gui-sound-table-0x006ac8c4).
- `0x00567810`: sound manager slot36 forwards the category and group id into the category
  service, rejecting disabled service/effects and zero category/id.
- `0x00608C20` resolves the category then `0x00614C90` scans its20-byte group records
  for the exact id. Empty groups yield no instance. A live handle retains equal/lower-priority requests even when the event changes.
- `0x0060DA70` chooses the player class from group flags ([player classes](#player-classes)). Every shipped group whose
  flags lack `0x04` has at most one item.
- `0x0060CFF0`: one sound returns without RNG. Otherwise advance the sound LCG
  (1664525*x+1013904223), rotate right13, take the high16 bits, choose the first sound
  whose cumulative32-bit weight is >= that draw, or fall back to the first sound.
- Archive and sample indices are1-based (music.md section5); runtime entry ids are0-based.

STRONGLY INFERRED from OpenKeeper's BankMapFile/SfxMapFile, then parsed against shipped
maps: the map readers preserve unknown byte fields rather than assign them invented names.
The front-end hover resolves to Global\FrontEnd entry0; press778 to Global\Gui entry7.

## Player classes

STRONGLY INFERRED (whole-function reads of [0x0060DA70](functions/0060DA70.md), the five wrappers and constructors
[0x00615EE0](functions/00615EE0.md) to [0x006166E0](functions/006166E0.md), [0x00615D60](functions/00615D60.md),
[0x00616160](functions/00616160.md), [0x00616680](functions/00616680.md), [0x0060D060](functions/0060D060.md); tables verified
from the bytes). The group flag word picks one of six players:

| Flags | Player | What it plays | Shipped examples |
|---|---|---|---|
| `0x04` clear | ordinary | one weighted item, one sample, once; `0x08` repeats it (9999) | most sounds; the fireball trail (`0x08`) |
| `0x04` | chain (A) | a weighted item per node; the next node 250 ms plus the node's delay after it starts; a zero delay ends it; nodes bind through BindVoice, so `0x08` would repeat them (none shipped) | `one_shot_atmos` and the room and Hero Gate beds (`0x2EA`) |
| `0x04`+`0x400` | linked chain (B) | the chain's timing, each node the previous item's link | the options speech test `0x345` |
| `0x04`+`0x02` | stream (C) | a weighted item again at each clip's end, gapless, until stopped | boulder roll `0x14F`, fairy `0x152` |
| `0x04`+`0x02`+`0x400` | linked stream (D) | the next item by the current item's links (intensity 0), until stopped | firefly `0x152`; music (music.md) |
| `0x04`+`0x10` | sequence (E) | the items in stored order, gapless, then the end; `0x08` wraps | Tremor `0xFB` |

- **Item pick** (`0x0060D060`): one item takes it without a draw; otherwise a 16-bit draw and the first item whose cumulative
  threshold (item `+0x1E`) is at least the draw, the first item when none is.
- **Per voice** (`0x0060CDB0`): volume, pitch and delay are drawn once when a voice binds; each chain node binds anew. A
  stream's or sequence's later segments draw none (`0x00616160` binds nothing); that the channel keeps the first voice's volume
  and pitch is HYPOTHESIS (the backend's queue path, `0x0060EEF0` on, is unread). The linked stream draws no delay.
- **Chain nodes** (`0x00615D60`): a node finishes 250 ms plus its delay after it starts and is unlinked and destroyed without
  stopping its voice (`0x0060D3D0` to `0x0060C690`), so its clip plays out and clips overlap; the handle's stop (`0x006159E0`,
  `0x0060D2A0`) reaches only the nodes still linked, and the parent finishes when the last node is unlinked.
- **Volume** (`0x0061AEC0`, table `0x006C7038`): QMixer's gain is linear in `v / 127`; 128 or more is refused and the channel keeps
  its last volume (assuming QMixer's volume is linear, unread).
- **Pitch** (`0x0061AD10`, tables `0x006C7138`/`0x006C7738`): the channel's rate is the clip's times `2^((n + sign n) / 96)`.
- **Delay**: milliseconds, read only by the chain's next-node time and the stale-start rule; not a delay before playing.

Built: `SoundPlayers` (the class test, item pick, draws, gain and rate) and `ClassicSoundMixer` (the players). Ours differs:
a stream's or sequence's next clip starts once the last has ended, up to a frame late, where DK2 queues it gaplessly; a voiceless
stream or chain plays its first clip only (nothing could stop it); a chain node starts once its clip has decoded, not at its
creation; the gate parameters (`+0x45`/`+0x46`) are 0 until a caller sets them (`0x0060C750`; a Casino party and a torch do); DK2's queue for groups with flag bit 0 holds 12 sounds and refuses more (`0x0060D506`), a worker starting them every 40 ms (`0x0060D7CA`), where ours has no such limit; a category whose switch closes a chain (`0x00615A10`) is
not mirrored; speech keeps its own volume. Unknown: who stops the boulder's and fairies' streams in DK2 (ours stops a stream
when its thing is gone), and what sets the firefly's parameter 3.

## Traced wrappers

`0x00567730` is the manager's category-service request wrapper with a zero category field;
`0x00567210` returns its initialized flag. `0x00608A00` forwards to `0x0060E520`;
`0x00608A10` forwards to the underlying service's slot8. `0x00608B70` is a category-load
wrapper with a service lock; its full loading contract is not established here.
`0x006157F0` constructs an ordinary player and invokes its initialization; `0x00615920`
installs vtable0x00674070 after base construction; `0x00615940` returns3.
`0x00568490` plays a queued speech event through manager slot36 and applies temporary
music/effect volume ducking; exact mixer behavior is not implemented by this read.

## Playback ownership

`SoundVoiceBindings` revokes a source's previous voice whenever the pool reassigns it,
including unvoiced reuse. It preserves the native equal-or-higher priority retention rule
above. Regression tests cover both ownership transfers and the inclusive battle deadline.
`MusicWorldObserver.Battles` exposes eight read-only snapshots with typed slots, tile centres,
owner masks and member counts for presentation consumers; it never writes world state.

World sound requests share this playback path: `ThingSoundRules` emits `SimEvent.ThingSound`, `WorldSoundDirector` gives each thing one voice
(`0x80000000 | kind<<24 | id`) and places it at the view's `(x, height, -y)`, and `ClassicSoundPlayer.Play` applies the frequent-event throttle
([sound-effects.md section 4](sound-effects.md#4-slow-frame-throttle-and-unverified-playback-budgets)) before resolving. Creature events exist (battle call, sacked, the imp jobs, arrival, eating, the rooms' creature states, level-up, burning; [sound-effects.md sections 10 to 13](sound-effects.md#10-imp-jobs)) and the hand's lift and drop, creature and object; the battle-call trigger and its acceptance limits are in [combat-fight-state.md section 9](combat-fight-state.md#9-battle-call-on-approach-2026-10-31).
The hand cursor's tag and slap sounds are presentation requests (`HandCursorFeedback.Sounds`) in the `hand` category; see [sound-effects.md section 6](sound-effects.md#6-the-hand-and-its-cursor).

## Category choice presses

STRONGLY INFERRED bytes: room widget0x0068FCB8, spell widget0x0068FDF8 and Workshop widget0x0068FF38
all carry sound slot5 at+0x4C, which the panel's grid then sets to 5 (GUI_BUTTON_ICON, 128-unit cells) or 6
(GUI_BUTTON_ICON_LARGE, 264-unit cells), both with press0x104/release0x136. The model emits once per captured
primary press/release and leaves unknown/unselectable choices silent. This does not change
the existing choice-selection timing.

## Spoken subtitles

With speech enabled, the path overlay follows the actively playing level line's subtitle
flag and index; no line means no subtitle. With speech disabled it keeps the parallel timed
queue (camera-paths.md section7). Common notifications do not acquire a level subtitle flag.
The runtime poll changes only presentation state. Regression advances the wall clock beyond
the text timer while retaining an active voice, then verifies completion and speech-off fallback.
