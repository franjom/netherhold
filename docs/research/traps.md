---
systems: [doors-traps]
---
# Mechanic: the trap's update, its firing, its threat and the Trigger

Source(s): DKII.EXE v1.70, PyGhidra and pyghidra-mcp reads on 2026-09-28 and 2026-10-02; the
shipped `Traps.kwd`, `Shots.kwd` and THINGS files; `dk2tools sgmap` field names for `CTrap`.
Original version: DK2 v1.70 (GOG)
Confidence: STRONGLY INFERRED unless a line says otherwise; the shipped-data sections are
STRONGLY INFERRED from data, not from a run of the game.
Implementation: `TrapRules`, `TrapSystem`, `TrapRemovalSystem`, `TrapActivationRules`,
`FightRules.AnswerTrap`, `KwdTraps` (ADR-0251, ADR-0321).
Tests: `TrapFiringTests`, `TrapActivationTests`, `TrapRuntimeOnRealDataTests`,
`TrapsFireOnRealDataTests`.

Authored placement and construction are [doors-and-traps.md](doors-and-traps.md).

## 1. Definition loader

`0x004AA440` receives the file record behind a `0xA8` prefix of field-presence words; ESI is
the source and EBP the destination (`0x004AA457`–`0x004AA461`), so `CopyPairs.py` does not
harvest it. The pairs below were checked against its listing and body. File stride 579.

| File | Runtime definition | Meaning / conversion |
|---|---|---|
| `0x1C4` | `+0xA0` | idle-effect height, narrowed to a word |
| `0x1C8` | `+0x74` | recharge: low 32 bits of raw × ticks/second, shifted right 12 |
| `0x1CC` | `+0x78` | charge threshold, same conversion |
| `0x1D0` | `+0x8E` | threat duration, same conversion; firing narrows it to a byte |
| `0x1D4` | `+0x9A` | mana per shot, signed dword |
| `0x1D8` | `+0x84` | idle-effect interval, same conversion |
| `0x1DC` | `+0x70` | detection range in whole tiles |
| `0x1E0`, `0x1E4` | `+0x7C`, `+0x80` | shot data words |
| `0x1EA` | `+0x8C` | threat magnitude, unsigned word |
| `0x1EC` | `+0x88` | definition flags, dword |
| `0x1F0` | `+0xA2` | initial health, unsigned word |
| `0x1F4`, `0x1F6`, `0x1F8` | `+0xB7`, `+0xB5`, `+0xB9` | no-mana, idle and dying effects |
| `0x20B` | `+0xBD` | automatic trigger selector |
| `0x20C`, `0x20D` | `+0xB4`, `+0xBB` | trap and shot ids |
| `0x231`, `0x235`, `0x239` | `+0xC1`, `+0xC5`, `+0xC9` | shot origin offsets in 1/4096 tiles |
| `0x241` | `+0xA4` | signed health gain per recovery application |

Flags read: `0x2` reveal on fire, `0x20` initially hidden, `0x80` turn towards a target,
`0x100` mana gate, `0x200` retain the firing presentation, `0x800` Guard Post branch.
Steering's `0x004D12B0` also reads `0x10000` and `0x20000` to enumerate a completed trap as a
half-tile obstacle when its query enables traps.

## 2. The trap thing

Vtable `0x0066D754`: `+0x14` update `0x004A84E0`, `+0x20` `0x004B2AD0` (health := 0), `+0x24`
`0x004A96A0` ([owner change: no shipped receiver](doors-and-traps.md#owner-change-reachability-rows-3233-audit)), `+0x28` `0x004B5C30` (health ≤ 0), `+0x30` `0x004A93E0`
(→ `0x004B7C90`, which calls the cleanup `0x004A7B20`), `+0x58` `0x004B5C50` (turn rate
`0x100`). The factory `0x004B7C10` allocates, writes the id at `+0xF6` and constructs.

Constructor `0x004A7940` links class 3, seeds health `+0x40` from `+0xA2`, zeroes the
recharge `+0xFF`, charge `+0x10B`, disarmer `+0x115`, Guard Post room `+0x113`, threat clock
`+0x10E`, threat `+0x10F`, Trigger countdown `+0x10D`, Trigger creature `+0x117`, recovery
`+0x107` and sight cache `+0x119/+0x11D`; it clears `+0x10C`'s low nibble (the Trigger count, `0x004A79CD`), sets bit 5 (under
construction) and bit 4 (hidden) from flag `0x20`, and stamps `+0x103` (last idle) with the turn.
The zeroed sight-cache turn means the finder answers nobody on turn 0 (§5).
These names agree with `sgmap`'s `CTrap`: `fFF_rechargeAtTime`, `f107_nextHealthGainTick`,
`f10B_chargeTimeBeforeShot`, `f10C_triggerTrapsInRange_flags`, `f10D_triggeringTime`,
`f10E_threatDuration`, `f10F_threat`, `f117_triggeringCreature`. The heading `+0xF4` is zeroed
by the class constructor `0x004B28D0` (`0x004B28F5`), which also links the class (`0x004B4A10`). The loader
`0x00520E50` places the trap at the tile's centre, `(x<<12)+0x800`, `(y<<12)+0x800`, height 0.

## 3. The update `0x004A84E0`, in its order

1. Hidden/construction presentation (`0x004A9F10`), built in the world view;
   see [structure-drawing.md §2](structure-drawing.md#2-placement-and-visibility).
2. **Owner.** Tile word `+8 & 0xFFF` not the trap's owner: the disarmer's `+0x43D` is cleared,
   an unbuilt trap leaves its keeper's blueprint list (`0x005056E0`), health := 0. The update
   goes on.
3. `+0x10E` counts down when nonzero. Nothing else reads it (the dumper `0x004AA130` aside).
4. Under construction, being disarmed or dead: skip to step 8 (`0x004A8C6B`).
5. Guard Post (`0x800`): on turns whose sum with the trap's id has bit 3 set, `+0x113` :=
   the owner's nearest Guard Room (`0x004C61C0(9)`) and the first enemy in reach is reported
   to it (guard-room.md §6; the bounded Angry-responder correction is in [004A84E0](functions/004A84E0.md)); then on to step 6.
6. **Turn** (flag `0x80`, §6). The idle effect (`+0xB5`, `+0x84`, `+0x103`); presentation.
7. **Recharge gate:** at or after `+0xFF`, the selector (§5) answers a creature or nothing.
   Nothing: charge := 0. A creature: charge + 1 (a byte), a sound, and once charge ≥ the
   threshold `+0x78`, readiness (§4): 2 plays the no-mana effect and posts message 53 with
   Data1 1 once the owner's clock `+0xAA` is due, setting it 15 s on (`0x004A8490` →
   `0x004C1A30`; every readiness 2 in §9 does the same); 4 fires (§7).
8. Animation and `0x004B3AD0` (frame advance); presentation. Step 8 (`0x004A8C6B`) sets no playback
   rate itself; that the rate comes from the shared timing is a HYPOTHESIS (OpenKeeper #1360, [PR audit 1296-1363](openkeeper-pr-audit-1296-1363.md)).
9. **Threat** (§8), every update while `+0x10F` is nonzero.
10. **Trigger** (selector 3) with `+0x10D` nonzero: `+0x117` cleared unless a live creature,
    then the propagation (§9).
11. **The dying effect** (`0x004A8D5B`–`0x004A8DA3`): when the trap is dead (health below 1), def `+0xB9`
    is nonzero and `+0x10C` bit `0x20` is clear, the world's effect-creation slot `+0x38C` is called
    with (`+0xB9`, owner, position `+0x1A`, heading `+0xF4`). `0x004B2AD0` only zeroes health, and the
    cleanup `Trap_Cleanup` `0x004A7B20` requests no effect. The id is file offset `0x1F8` (staging
    `+0x2A0`, loader `0x004AA440`). Shipped (read from `Traps.kwd`, u16 at `0x1F8`; OpenKeeper #1170
    as the lead): **63** for Gas, Sentry, Fireburst, Lightning, Freeze, Fear, Spike, Guard Post,
    Magic Door and Hero Sentry; **263** for Alarm, Trigger and Hero Alarm; **0** (none) for Boulder,
    Jack in the Box and Spare Door 1. `KwdTraps.cs` reads and writes `TrapDef.DeathEffectId`;
    `TrapRules.Update` requests the effect after propagation and before recovery through
    `ViewEffectRequest` (position limits: [structure drawing section 2](structure-drawing.md#2-placement-and-visibility)). Sound positions follow.
12. **Recovery:** alive and the turn strictly past `+0x107`, with `+0xA4` nonzero: gain
    `min(+0xA4, health max − health)` through `0x004B2CE0` when its low word is nonzero, and
    `+0x107 += [0x006F2590]` (one game second) either way. Returns 1.

## 4. Readiness and charge

`0x004A7D10` returns, in order: 1 under construction; 0 before the recharge; 2 when flag
`0x100` needs mana the owner lacks and the owner is not the hero player (`0x006F254C`);
3 with a disarmer (reachability scope: §11); otherwise 4. `0x004C1740` allows a zero cost, else `cost <= mana`. A zero
threshold fires on the first detection; short of mana the charge is kept and climbs.

## 5. The selectors

Table `0x0066D430`: 1 `0x004A9290`, 2 `0x004A92C0`, 3 `0x004A9350`; 0 has none.

1. **Sight:** refuses while the Trigger nibble of `+0x10C` is nonzero, then `0x004A9400(0)`.
   The finder returns its cached answer on a second call in a turn. On the next turn the
   previous target is kept if live, in sight (`0x004512F0`), attackable (`+0x3EA` bit 6) and not
   `IsHorny` (`def+0x686 & 0x4000`), with an inclusive range; then every creature of each player
   `0x004BF390` calls hostile, attackable and not `IsHorny`, strictly nearer than the range and
   the best, and in sight, replaces it. Squared distance sums each axis squared and shifted
   right 12 (unsigned). The range is `+0x70` tiles, plus two when the turn asks.
2. **Tile:** refuses with a Trigger near. `0x00453AC0` takes the first thing in the tile's
   chain that is a creature, owned neither by the trap's owner nor neutral (`0x006F2548`), and no
   trap's disarmer (`+0x43D`). No alliance test. That creature is refused — and nobody else
   tried — if dying (`+0x3E6` bit 21), flying (vtable `+0x88`, `0x0048ED40`) or `IsHorny`; trap
   16 also wants `IsWorker`.
3. **Trigger:** the same first creature, with none of selector 2's tests.

**The tile chain** (world `+0x9EE`, eight slots a tile, slot at thing `+0x16`, links `+0xA` and
`+0xC`) is prepend: `0x004B4E70` and the position setter `0x004B5020` link at the head, and
`0x004B5020` relinks only when the tile changes. The first creature is the last to have
entered. `0x0048ED40`: a worker answers its `+0x3E6` bit 8; animations 12, 17, 19, 25, 30 answer
no; `0x00494700(0) == 3` answers `+0x3E6` bit 11; otherwise `CanFly`, except in states 217–218.
Ours: selector 2 uses the shared supported flight subset, including primary kind 3's flag 11 (ADR-0820); worker and animation arms remain unsupported ([flying record](functions/0048ED40.md)).

## 6. The turn

With flag `0x80` the update calls the finder at range plus two first. A target: turn toward
its bearing (`0x004B2AE0`); none: toward the heading plus 10 (`0x004B2C10`); at most the rate
`0x100` either way (`0x005119F0`, `0x00511A30`, `Bearing`). The finder's answer is cached for
the turn, so a turning sight trap fires at range plus two (Q452). Sentry, Magic Door and Hero
Sentry turn.

## 7. The firing

`0x004A7FD0(target)`: no target, aim one tile along the heading
(`x + sin·0x1000>>16`, `y − cos·0x1000>>16`); a target, its position plus half its height, and
after creation a launch `0x004AB8A0` when the shot's `Flags & 0x20`; trap 16 then writes the
target into the shot's data2.

`0x004A80E0(aim, target)`: shot id 0 or a failed `0x004B7CD0` returns 0 with nothing after.
Origin: `x + (offX·cos>>16) − (offY·sin>>16)`, `y + (offY·cos>>16) + (offX·sin>>16)`, height
`+ offZ` (32-bit products, arithmetic shifts). Sine `0x006C1488` and cosine `0x006C1C88` are
one 2560-dword table a quarter turn apart, `trunc(65536·sin(2πi/2048))` for every entry
(STRONGLY INFERRED against the dump). A creature target is told (`0x0045AA20(trapTag, 0)`); then target
`+0x147`, aim (`0x004AB830`), data words from `+0x7C/+0x80`, and with a target the forced
collision `+0x14D` for every selector but 1 and 3. Then: the mana (flag `0x100`, not the hero
player) through `0x004C19C0` (adds, clamps at 0) and `player+0x10F2 += cost`; flag `0x2`
clears hidden; charge := 0; `+0x10E` := the duration's byte and `+0x10F` := `+0x8C` if the
duration is nonzero, else 0; `+0xFF` := turn + recharge. A Trigger keeps the creature in
`+0x117` and sets `+0x10D` = `Fixed_Multiply(ticks/s << 12, 0x1000) / [0x006F2966]`
(`TriggerTrapTriggerSpeedTilesPerSecond`, 4096 shipped): four.

**The target's answer** `0x0045AA20` has two arms. The first, a creature in the combat
category (22), runs only when the attacker is **not** class 3 (`0x0045AA66`). The second, a
creature outside it, runs only when the attacker **is** class 3 (`0x0045AD68`): if
`0x0045A6D0(0)` allows, it is not an Imp and `0x004D0E60` finds a route, `SetState(1)` and a walk
to the trap (`0x00471890`). So a creature fired at by a trap walks to it, and one struck by a
creature while not fighting does nothing. combat-fight-state.md §5 had this backwards.

The shot's caster word `+0x145` is not written, so "never the caster" excludes nobody. Its
immediate hit is `0x004ABD60`'s forced collision (shots.md §4a). DK2 keeps the height, aim
height and vertical origin (`0x004A7FD0`); ours drops them with the rest of the flight's height (Q398).

## 8. The threat

`0x004B32A0(owner, threat, radius)`: count every creature of a hostile player strictly within
`radius·(radius>>12)` and in sight; with any, each one strictly within
`max(1, (radius>>12) − 1)` tiles and in sight gains `threat / count` through `0x0045C5D0`, which
adds it to `TempFear` (`+0x524`) after the owner's `+0x108D` discount and records the trap as
`ThreatThing` (`+0x533`) when it exceeds `+0x535`. The radius is `(+0x70 + 1) << 12` for
selector 1 and `0x5000` otherwise. **Nothing in the trap's code clears `+0x10F`**
(`0x004A7900`–`0x004AA800`: the constructor, the firing, the update's read and the dumper), so a
trap that has fired once with a nonzero duration shares its threat every update after.

## 9. The Trigger

**Counts.** Completion `0x004A96D0` (also the loader's for a completed trap) clears bit 5 and
registers the upkeep (`0x004C1B60`: def `+0x96`, `Traps.kwd` `0x202`, onto player `+0x10D6`
and off the income word `+0x10E2`, so it is paid after the income cap; the keeper's second,
`0x004C10E0`, pays it with the rest of the drain and clamps mana at 0, nothing more; heroes are
never paid, Q59); a Trigger adds one to every own non-Trigger trap within a
tile (`0x004A9720`), any other trap recounts the own Triggers within a tile (`0x004A9A00`). The
cleanup of a completed trap, a Trigger, subtracts its one, never below 0 (`0x004A9890`). Each
looks at the first own trap (`0x00453700(3, owner)`) on each tile of the 3×3 square at squared
distance `< 0x1001`: the four sides. Order of loading does not change the counts.

**Propagation** `0x004A8E70`, each update while `+0x10D` runs: decrement it; reach
`r = 0x4000 − countdown·0x1000` (unsigned), squared limit `((r>>2)²)>>12`, half-width `r>>14`.
At 3, 2, 1 only the Trigger's tile is reached; at 0, the four sides. For each own trap within:
the creature live and the Trigger able to see it (`0x00509780` → `0x004512F0`), or the trap a
Trigger, fires at it through readiness and `0x004A7FD0`; trap 16 fires at it unseen. Otherwise
the trap fires through readiness one tile toward the Trigger, unlaunched (`0x004A80E0` with
target 0, aim based at the trap, `ECX = EDI`); see [004A8E70](functions/004A8E70.md) for the
untargeted owner counter, self-reception and managed built-firing coverage. A recharging trap
fires nothing.

## 10. Death, removal and recovery

`World_UpdateThings` removes a dead trap the same turn (door-blocking.md §7). The cleanup
`0x004A7B20` updates its sounds, then — unless the world is closing (`[world]+0x4C`) and only
for a completed trap — releases its upkeep (`0x004C1B90`) and, for a Trigger, `0x004A9890`;
then unlinks it from its tile, owner and class lists (`0x004B4D40`, `0x004B4F60`, `0x004B4AB0`).
`0x004B2CE0` adds a signed delta to a trap's health directly. Of its ~70 call sites
(`.text`; none in `cseg`, by a byte scan of every executable block), the ones that reach a trap
are the recovery (§3 step 12), contact damage on a shot's collision (`0x004AC420`, flat, with no
owner test) and area damage type 2 (`0x004AC6D0`), both shots.md §4a. The swing
has a trap arm (`0x0049916D`: the impact pair from def `+0xBF` through `0x004998A0`, presentation apart from the weapon sound it asks, [sound-effects-combat.md section 5](sound-effects-combat.md#5-the-swing-death-and-corpses);
both player modifiers; then the blow flat through `0x004B2CE0` with the attacker's owner), but a trap
is not a forced target: every setter of `+0x3F9` (`0x0048F390`'s callers, the contact walk
`0x0048A2EB`) passes a creature, a door or a heart pillar, possession aside. A trap becomes a victim
through the selector's scan D (§11). The trap's `+0x34` (`0x00628BC0`) accepts every hit.
The enemies predicate `0x004B5800` (collide types 2 and 3) admits any completed trap, of any
owner; area damage type 1 hurts none.

## 11. Disarm and reveal (Q451, Q455)

States 204–206 are `0x00458DF0`, `0x00458EB0`, `0x00458F60`: travel to the trap at fractions
`(0x7FF, 0x2AA)`; face the centre and wait 50 + a draw below 200 ticks; then a roll below the
level-scaled `def+0x5E0` attempts a firing and enters 220 with a 50-tick retry, the other arm
destroys the trap. The attempt precedes clearing the disarmer, so readiness refuses it (Q451).
Exit hook `0x00459130` clears both references. `sgmap` names creature `+0x43D`
`f43D_trapTagId` and `+0x43F` `f43F_durationUntilAttemptingAnotherTrapDisarm`; the trap dumper
`0x004AA130` prints trap `+0x115` as `BeingDisarmed`.

### Reachability review — 2026-10-02 (Q455)

**STRONGLY INFERRED: no initiator from a fresh v1.70 game using shipped data and normal
inputs.** The independent review repeated `StoreAt`, field-access and raw call scans across
both `.text` and `cseg` (742,900 listed instructions). Direct creature `+0x43D` and trap
`+0x115` assignments still only clear them. Non-zero same-offset assignments belong to
other classes; see the [room loader](functions/004EACC0.md) (named a terrain loader until 2026-10-06). A separate Capstone scan of
both sections' raw bytes checked displacement accesses and overlapping writes, including
bytes outside the listing; it found no additional candidates at valid instruction starts.
The constructor clears the required trap reference, and state 204 rejects an absent one.

**STRONGLY INFERRED from disassembly: NUM 0 does not initiate trap disarming.**
Its Prison exception is built; see [special abilities](possession-special-abilities.md#pick-lock-is-the-prison-exception). The original
[manual §15.2](https://retrogamer.biz/wp-content/uploads/2016/06/Dungeon-Keeper-2-Manual.pdf)
advertises this control; it does not establish the patched executable's behavior. The
[default binding](functions/005604C0.md), [key handler](functions/00405010.md) and
[action 36 handler](functions/005169E0.md) close that path without relying on missing
literal SetState calls. Raw references to the three handlers are their dispatch-table
registrations; apparent immediate 204 calls checked in the creature update are effects.
Computed state entry alone would still lack the required trap reference. Valid spell-slot
cooldown writes do not overlap it; see [slot lookup](functions/004943F0.md).

**The unrestricted claim is withdrawn.** The [creature loader](functions/00488640.md) and
[trap loader](functions/004A7C60.md) restore ranges containing the disarm references.
These bulk writes evade an exact-offset store scan. This establishes a restoration path,
not a stock save containing a valid disarm or a fresh-game initiator. Arbitrary computed
addresses were not exhaustively proved safe, and no controlled disarming experiment ran.

Shipped `Creatures.kwd` enables bit `0x40` for Troll, Rogue and their unique variants;
15 of 16 `Traps.kwd` records enable bit `0x10`. Those capabilities do not establish an
execution path. Flame's pinned layout agrees with the offsets, but its names are not
reachability evidence. OpenKeeper exposes the flags and possession binding; its
`PossessionCameraState.onAction` implements run/creep only, providing no disarm oracle.
Offline inspection of 32 existing Level 1–3 captures found no state 204–206 or non-zero
disarm reference in 82,830 frames, including 387,606 trap-record samples and 32,095 living
capable-creature samples while traps existed. Coexistence does not establish an encounter;
these are supporting observations, not a controlled test.
Binary identity: MD5 `2f3bbc21eae8c3aa468136baa303036d`, matching the Ghidra project.

**The reveal** clears `+0x10C` bit 4. Firing with flag `0x2` does (§7). So does a creature whose
definition has `RevealsAdjacentTraps` (`+0x686` bit 26: the Troll, Thief, Rogue and Guard) when it has
entered a new tile since its last update (`0x00488F67`, the position against vtable `+0x2C`): after
its fight processing and its state's handler (`0x0048A0B4`, before the mover), each tile of table `0x006BC3B0` around it, every hidden trap of a
player `0x004BF390` calls an enemy is revealed (`0x004AA110`: the bit, then the view) and the creature's
`+0x3E6` bits 22–25, its fight counter, := 10. **What the bit changes:** a byte scan of `.text` and
`cseg` for every test of `+0x10C` with `0x10` (the reveal's own as the positive control) finds the
view `0x004A9F10` and the pick test `0x004AA050`, both against the local player; the minimap's draw (`0x0041CC50`, at
`0x0041DA4D`); possession's pick predicate `0x00516050` (via world vtable `+0x334`, `0x00515420`) and its target
scan `0x00515520` (`& 0x30` at `0x00515843`); and
the victim selector's **scan D** (`0x0045D7F2`, `& 0x30`), which walks each hostile player's `+0xC`
list — `player + 6 + class·2`, so class 3, the traps (`0x004B4D40`) — and admits a completed,
revealed trap other than trap 16 within sight. No register load of `+0x10C` lies in the computer
keeper's code.

**Scan D and the fight** (`0x0045CB00`, read 2026-10-03). It runs only when the fight-type arm's
creature is gone or failed the route check (`0x0045D74A`; the NonFighter arm falls through too unless it
returned `0xEA60`), and not for a Turncoat (`+0x453`). The running best restarts at `0x7FFFFFFF`
(`0x0045D79E`); players come from the game's list (`player+0x10FD`, next `+0x3A`), each hostile one
(`0x004BF390`) by its owner list, newest linked first (`0x004B4C30` links at the head), next `+0x10`.
A trap is passed over with `+0x10C & 0x30` or `+0xF6 == 16`; `d` is the squared distance of §5 (each
axis squared, `>> 12`, summed); a creature whose definition is `IsWorker` needs `d < 0x800`; the trap
must beat the best strictly, have `d <= sight²` (inclusive, `0x0045D877`) and be seen (`0x004512F0`).
A trap target skips the heart scan (the class test at `0x0045D91B`). The commit (`0x0045DDA8`): the gate
`d/3 < hear²`, or `< sight²` and seen; melee when `d < 0x1000` and not a Support, else the surveyed
spell unless its flag bit 3 sends it to melee against a thing, else melee; for class 3 the melee reach
is `(MeleeRange + 0x400)² >> 12` (`0x0045E065`) and a spell's its range. spFighting treats the trap as
any thing: valid while live with health above 0; no re-selection out of reach; the approach's door
fallback is class 4 only (`0x00471D68`). Built (ADR-0338): the reveal; (ADR-0340) scan D and the fight.

## 12. Shipped definitions and shot coverage

**STRONGLY INFERRED from shipped `Traps.kwd` and `Shots.kwd`:** zero charge everywhere but Spare Door 1
(two ticks). "Built" is `TrapRules.FiringBuilt`: the shot's damage type, process and chained
shots all have a handler, or there is no shot. "Gate only": the selector and charge run, and
`0x004A80E0` returns at once for shot 0, so nothing fires and the charge keeps climbing.

| Trap | Sel. | Recharge | Mana | Shot | The shot | Fires here |
|---|---:|---:|---:|---:|---|---|
| Gas | 2 | 16 | 0 | 58 | area damage 2, gas; process 31 counts nobody | yes |
| Boulder | 1 | 4 | 0 | 26 | process 22 rolls object 74 ([boulder.md](boulder.md)) | yes |
| Sentry | 1 | 24 | 250 | 44 | Cannon Ball: launched, contact 7 | yes |
| Alarm | 1 | 4 | 0 | 13 | process 12: message 47 | yes |
| Fireburst | 1 | 48 | 250 | 14 | stands, area damage 2 | yes |
| Lightning | 1 | 48 | 375 | 59 | speed 0, process 9 on its first tick | yes |
| Freeze | 2 | 24 | 250 | 45 | forced hit, process 11 | yes |
| Fear | 1 | 24 | 125 | 25 | process 21 a stub; the threat does it | yes |
| Trigger | 3 | 16 | 0 | 39 | health 1, no damage, collision or process | yes |
| Spike | 2 | 16 | 0 | 27 | damage type 1, the half-open square | yes |
| Guard Post | 2 | 4 | 0 | 0 | none; the room report is guard-room.md §6 | gate only |
| Magic Door | 2 | 32 | 500 | 57 | Door Fireball: forced hit, contact 7 | yes |
| Spare Door 1 | 2 | 30 | 0 | 0 | none | gate only |
| Hero Sentry | 1 | 24 | 100 | 44 | Cannon Ball | yes |
| Hero Alarm | 1 | 4 | 50 | 13 | process 12: message 47 | yes |
| Jack In The Box | 2 | 4 | 0 | 64 | area damage 2; process 39 makes a Jack in state 273 ([jack-in-the-box.md](jack-in-the-box.md)) | yes |

The Magic Door's shot is 57, not the 59 this table once said; the door fires it from its own
update, not through trap activation ([doors-and-traps.md](doors-and-traps.md)). Of the trap shots, Cannon Ball,
Door Fireball, Fear, Boulder and Jack In The Box carry the launch bit; the Fireburst, Lightning,
Spike, gas and Alarm shots stand where they are made.

## 13. Shipped placement

**STRONGLY INFERRED from data** (`TrapsFireOnRealDataTests`): 959 traps on 39 levels, all completed by
the loader; 955 fire here (Hero Sentry 320, Sentry 115, Boulder 97, Trigger 86, Lightning 80, Gas
79, Spike 71, Freeze 41, Fear 41, Hero Alarm 16, Fireburst 7, Alarm 2) and 4 more run the gate: Level
9's hero Guard Posts at (60,29), (60,35), (57,32) and (63,32), all reporting to the hero Guard
Room whose first slab is (59,31). None is a Magic Door or a Jack
In The Box. 36 stand beside a Trigger. One is killed by the owner test
on its first update: **Level 20's hero Boulder at (12,5), on a Neutral-owned tile** — a prediction,
not an observation. Level 18's Freeze at (51,54) now freezes a hero standing on it on turn 0
(the Inferno and Chicken scenario moved off it).

## 14. Watched in play (2026-11-01, Q362, Q452, Q513)

Level `M7Traps` (`tools/levelgen`). Two sealed chambers, each with a Hero Sentry (trap 14, the heroes')
and one level-1 Goblin (1500 health) of the keeper's. Capture: `F:\DK2Evidence\studies\m7traps--2026-11-01--001\payload`.

- **Beyond five tiles (Q452):** the Goblin 6 tiles from its Sentry was hit on turn 9 (1500 → 1250), and
  again every few turns. CONFIRMED (observed): a Sentry does fire past its nominal 5.
- **Toward the trap, then fear (Q513b, Q362):** the Goblin 4 tiles away went *en route* (state 8) toward
  the trap on turns 7-8, and the first hit (−250) put it into fleeing (states 202/203). It never reached
  the trap or swung at it.
- **Fear lasts (Q513c):** both Goblins kept fleeing or idling inside the Sentry's reach, and were shot
  down in steps of about 250 to dying (216/217: health set to 240, then −1 a turn). The owner saw
  "terrified, never get near it". ADR-0340's attack on a revealed trap was not seen: a level-1 creature's
  fear won. Whether ours does the same in this setup has not been checked.
- Trap health recovers slowly: a damaged Sentry rose about 30 every few turns.

Levels `M7Q362` and `M7Q513a` (2026-11-02), one check each, read by `tools/levelgen/m7trapfights_report.py`.
Capture: `F:\DK2Evidence\studies\m7trapfights--2026-11-02--001\payload\scenarios`. Every build of these
keeps a keeper Boulder trap sealed away: Secret4's trigger 4 (type 28) loses the level when the keeper owns none.

- **Brave creatures swing (Q362):** a level-10 Black Knight, Bile Demon and Vampire, each 4 tiles from a Hero
  Sentry, were hit on turn 7 (−250), took the trap as their target (`+0x502`) within two turns, walked to it
  in state 8 and fought it in 199 until it was gone (Vampire turn 25, Knight 37, Bile Demon 52), then idled.
  CONFIRMED (observed): ADR-0340's attack on a revealed trap. Ours does the same in the same setup (measured);
  its timings differ (Q732).
- **A hero trap on neutral ground never exists (Q513a):** the hero Boulder trap placed on a Neutral Dirt Path
  at (3,4) was missing from the first captured turn, and that corridor's Troll never fought. The one on hero
  Claimed Path at (7,4) fired at its Troll on turn 8; the boulder appeared on turn 9 as the one-shot trap went,
  struck the Troll on turn 12 (1000 → 500, stunned 256) and it was dying (216, health 240) on turn 13.
  CONFIRMED (observed), as §13 predicts for Level 20's (12,5). Ours also drops the neutral one (measured; Q732 for the rest).

Current modern runs, the corrected Vampire attack choice, and the remaining
clock, movement and Boulder limits are recorded once in `combat-spells.md` §5
(Q732); the Boulder's resolved interruption question is in `boulder.md` §9c
(Q737), with wear accounting still open in Q725.
## Built (ADR-0321) and left

Built: §2's fields; §3 steps 2, 3, 4, 5 (ADR-0330), 6 (the turn), 7, 9, 10, 12; §4; §5 with the tile chain
noticed once a turn before the traps; §6; §7 for the traps that fire here, with the target's
answer's trap arm and the creature arm's correction; §8 without the owner discount and
`ThreatThing`, as `FearRules` holds neither (Q375); §9; §10's removal and Trigger counts.

Also built (ADR-0326): the upkeep, the no-mana message and its clock, area damage type 2 on
traps and a shot's collision with a trap; (ADR-0331) the Alarm, Fear, Spike and Gas shots; and
(ADR-0333) the Boulder and its rolling object, which fires and damages the traps it rolls over;
(ADR-0337) the Jack In The Box, its Jack and its explosion; (ADR-0338) the reveal; and (ADR-0340)
scan D and a creature's fight against a revealed trap, melee and spell.
Disarming remains unbuilt under the scoped reachability inference in §11 (ADR-0329).
Left: scan D's Turncoat skip and the game's player order (a tie between players); effects, sounds and
animations; heights (Q398, M9 under ADR-0341); `0x0048ED40`'s worker and animation arms; a possessed creature's
swing at a trap is built (`keeper-spell-possession.md`, Possessed actions).

## Open questions

Q450 (what is left), Q451, Q452, Q455, Q398 (shot order and height), Q513, Q520 and Q524 (observations).
