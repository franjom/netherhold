---
systems: [keeper-spells]
---
# Keeper spell permission and cast boundary

Independent read of `DKII.EXE` v1.70 with Ghidra 12.1.4/PyGhidra,
2026-09-28, Heal added 2026-09-29. Behaviour is **STRONGLY INFERRED**; no
matching original cast sequence was captured. This covers the helpers called by
the computer keeper, not the eventual effects of every shot process. Keeper
spell selection belongs to `computer-keeper-management.md` §4.

Temple spell offerings use a separate click/action path; its affordability-only gate and unchanged clocks are documented in [sacrifice](sacrifice.md#keeper-spell-offering-hashsave-601).

## 1. Availability and clocks

`0x004BA980` creates a 17-byte row for every world spell, initially state 1,
last-cast/last-checked zero and upgrade zero. Row +1 is the availability state,
not a count: 1 unavailable, 2 researchable, 3 available. The VARIABLES handler
[0051CA60](functions/0051CA60.md), through [0051CAE0](functions/0051CAE0.md),
writes the level's value through [004BAF40](functions/004BAF40.md); omitted
spells retain state 1. Layout is in `player-object.md`.
The three cast permissions `0x004BB8A0`, `0x004BBA40` and `0x004BBBC0` check
world definition existence, not this state. Action handlers 54–56 add no
availability check. Ordinary panel selection skips state 1 (`0x00411140`),
and its slot updater disables states 2/4 (`0x004113B0`); the common GUI gate
requires widget state 1 before calling its click callback (`0x0052BC50`).
The ordinary in-game key handler has no keeper-spell arming/cast route;
its numeric spell bindings are guarded by possessed modes and a live controlled
creature (`0x00405010`, defaults `0x005604C0`). This does not establish that
losing research clears an already selected tool. The dedicated Reaper
button instead selects spell 14 from the unused one-shot interface state,
without asking spell 14's availability (`0x00424EC0`, `0x00424F50`).
`0x004BE390` returns zero for last-cast zero. Otherwise it returns
`max(0, definition[+0x3E] - (currentTurn - lastCast))`; equality is ready.
All three writers store `0x00517490` unchanged in row +5/+9, at
`0x004BBF41` (position), `0x004BC242` (creature) and `0x004BC4B2` (object).
The accessor returns container +4; initialization writes turn 1 at
`0x00526254`. Our tick 0 executes that first turn (ADR-0119), so hash/save
596 stores tick + 1 in both clock fields. `KeeperSpellRules.CooldownRemaining`
serves all three permissions and the AI; HUD recharge receives the same turn.
Old snapshots are rejected by the format-version check; AI observation packets
advance to format 25 because they also serialize the spell stamp. Journals are regenerated.
The permissions also check mana through `0x004C1740`: zero cost always passes;
otherwise cost must be at most current mana. The keeper's emergency CTA
selection gate instead requires strictly more mana than cost.
The helpers derive cost from descriptor `+0x58`, with the Create Imp
multiplier described in `imps-and-mana.md`. The position helper also refuses
spell 5 when an owned creature has descriptor flag `0x4000`, and spell 14
when player flag `0x1000` is set. Both then call location and target validators.
The creature helper additionally requires a live creature tag before passing
its position to location validation and its tag to target validation.

Create Imp (spell 4) selects location 1 and target 4, read from its record
(`KeeperSpells.kwd` bytes `0xEF` and `0xDA`; Call To Arms 4/4, Inferno 1/5,
Heal 4/1, Thunderbolt 1/2 read the same way agree with the selectors already
built). DK2's seeded Level 2 replays confirm the location arm for it: a cast on
neutral dirt makes nothing, one on the keeper's claimed floor makes an imp
(`imps-and-mana.md`, ADR-0312). `ImpSupplySystem.Buy` applies both through
`KeeperSpellRules.PlaceAllowed`.

## 2. Cast side effects

The position path is built for Call to Arms and Inferno: `KeeperSpellRules.CastAtPlace`
runs the helper below for spell 3 with selectors 4/4 (`call-to-arms.md`, ADR-0279) and
spell 9 with 1/5 (`keeper-spell-inferno-chicken.md`, ADR-0302).

Both cast helpers take three stack arguments: spell id, position pointer or
creature tag, and flags; `RET 0xC` and callers establish this. Their decompiler
output misplaces arguments after virtual calls, so the following bookkeeping
was checked in instructions as well.

`0x004BBD30` (position) uses flag bit 0 to bypass permission/payment. The
ordinary path checks permission and mana, chooses the normal or upgraded
shot descriptor, creates the shot, stores its two process parameters, and
starts it at the requested position. Creation failure returns zero. Successful
ordinary creation debits mana, adds to player `+0x10F2` (one-shot mana loss),
and stamps both last-cast and last-checked with the current turn
(`0x004BBEEE..0x004BBF4F`). Spell 14 also sets player flag `0x1000`.
A zero shot id returns success without creating a shot or charging mana.

`0x004BBF90` (creature) validates, creates a shot at the creature, stores its
target tag and process parameters, then debits mana and stamps both clocks
(`0x004BC1EB..0x004BC259`). Its final return is **zero even after successful
creation** (`0x004BC272..0x004BC27B`). The keeper battle routine ignores that
return after its separate permission test; interpreting zero as a reason to
retry would change its command stream. Before the shot and the payment, a
selected shot of process 3 with a positive data word refuses a target whose
health is not strictly below its level-scaled maximum (§4). Nonzero bypass flags
and the remaining process-specific effects need separate implementation checks.

## 3. Validation dispatch

`0x005176B0` selects location validation from descriptor byte `+0x76`:
six entries at `0x006FCDD8`, stride 17. `0x00517730` selects target validation
from byte `+0x77`: seven entries at `0x006FCE40`, stride 18. These are runtime
tables, initialized by `0x005174A0` and `0x00517580`, not readable static data.
Index zero is null and fails; out-of-range selectors fail. Callback mapping:

| Index | Location callback | Target callback |
|---|---|---|
| 1 | `0x00517B80` | `0x00517800` |
| 2 | `0x00517CB0` | `0x00517930` |
| 3 | `0x00517DE0` | `0x00517990` |
| 4 | `0x00517F10` | `0x005179D0` |
| 5 | `0x00517F60` | `0x00517F60` |
| 6 | invalid | `0x00517AB0` |

All callbacks were read. Location 1/2 use the nonenemy relation, 3 the enemy
relation; 4 omits ownership. They reject the world `+0x20C` predicate.
Selectors 2/3/4 conditionally require tile flag `0x2000` when cast flag bit 1
is set. Location 1 additionally excludes the neutral player. Location 1/2/3
and target 4 apply room-position exclusions for Portal, Heart, Prison,
Temple and Combat Pit. Selector 5 always returns true. Byte `0x11` of each target
entry (1 for selectors 1, 2, 3 and 6, 0 for 4 and 5) is what `0x005177B0` returns
to the keeper's battle step: a thing cast against a cast at a place. The descriptor
flag word `+0x54` is file `0xDC` (`0x004F7CE0` copies it from its intermediate at
`0x154`); the battle step reads its bits 2, 3 and 4 (`computer-keeper-management.md` §4).

Target 1 normally admits own creatures, with room-owner and Pit-fighter
exceptions, excluding descriptor flag `0x4000` in its ordinary ownership arm.
Cast flag bit 2 instead selects foreign nonneutral creatures. Target 2 reverses
that flag choice; target 3 accepts any live nonneutral creature. Target 6 has
additional state/status restrictions, or accepts an owned type-9 object (read in full:
`functions/00517AB0.md`).
These predicates are not interchangeable with pickup permission.

**Thunderbolt gates resolved:** see `keeper-spell-thunderbolt.md` §2 for the
world `+0x20C` predicate, Heart-position helper `0x004DA150`, and shipped
selectors. Target 6's tests are read in full (`functions/00517AB0.md`).
A cast command must follow the selected callbacks rather than substitute
a generic ownership or range check.

## 4. Heal — the claim audit (2026-09-29)

Shipped record 10 (`KeeperSpells.kwd`, STRONGLY INFERRED by reading the file): shot 4,
data 16000/0, upgraded shot 4 with 25000/0, cost 5000, cooldown 0, location 4,
target 1, flag word `0x8` (supportive), no upkeep. Shot 4, "Modify Health"
(`Shots.kwd`): process 3, process flags `0x4` (the thing struck), flags `0x23`,
collide class 3, health 128, speed 3686, no death or hit shots. The creature
Heals reach the same shot as the death shot of their instant shot 53
(`shots.md` §8, §9); the keeper fires it directly.

**Path (STRONGLY INFERRED).** Action 55 → `0x004BBF90` (§2): the mana test
`0x004C1740` (zero passes, else cost ≤ mana, `0x004BC038`), the permission
`0x004BBA40`, the row's `Upgraded` byte (`+0xD`) choosing the data words (the
creation still uses the normal shot byte, `0x004BC160`), then at
`0x004BC0C5..0x004BC13E`: a selected shot of process 3 with data1 > 0 computes
the target's level-scaled maximum (`Hp`, or `Hp × table[+0xE1+level×2] / 100`)
and **returns 0 before creating or paying when health ≥ maximum** (`JGE`). The
shot is made at the creature's position, its words written (`+0x13D` data1,
`+0x141` data2, `+0x147` the target tag), and for target selectors 1, 2, 3 and
6 the forced-collision word `+0x14D` is set (`0x004BC1CF`); the mana is debited,
`+0x10F2` credited and both clocks stamped, as for Thunderbolt.

**Permission (STRONGLY INFERRED).** `0x004BBA40`: cost against mana, then the
cooldown (`0x004BE390`'s arithmetic inline), then a live creature tag, then
location 4 (`0x00517F10`) at the creature's position: the world `+0x20C`
predicate must be zero (the navigation-solid bit), with cast flag bit 1 also
wanting tile byte `+9 & 0x20`; no ownership. Then target 1 (`0x00517800`),
flags zero, in this order: a creature holding a room id (`+0x3B9`) passes iff
that room's owner (`+0x1D`) is the caster; else a `CombatPitFighter` (`+0x3E6`
bit 15) passes iff the tile under it names a room (`0x004559B0`) the caster
owns; else the creature passes iff its kind lacks `IsHorny` (`+0x686` bit 14)
and its owner is the caster. Flag bit 2 instead takes any live creature owned by
neither the caster nor neutral. Neither validator asks range, fog or health.

**Effect (STRONGLY INFERRED binary, 2026-09-23 and re-read).** The collision entry
`0x004ABD60` with `+0x14D` set hits the target tag if live, clears the word
either way, and runs no finder that tick; the hit raises process event 4, so
`0x004ADB30` (shot process 3, `shots.md` §8) runs: a live, non-Horny target;
the Disruption arm for shot 43; otherwise `amount = min(data1, max − health)`,
then, when amount > 0 and the target is not frozen (`+0x447`), keeper-bound (`+0x3CB`),
a pit fighter or attacking abnormal targets (`+0x3E6` bit 2), `SetState(1)`
(`rebellion.md` §7.2), which ends its walk with its state; then the health
routine `0x004B2CE0(amount, owner, 0)`, which for a positive delta clamps at the
maximum again, refuses the dying flag (`0x004B2D9F`), a virtual predicate at
vtable `+0x74` (unread) and a kind flagged `OnlyAttackableByHorny` (`+0x686`
bit 22), and applies no multiplier and no stun or fear. The shot then dies on the thing (flags bit 1).
So a normal cast heals the whole deficit of any shipped creature (16000 exceeds
every level-scaled `Hp`), interrupts an eligible target, and a dying
target costs the mana and gains nothing. Captive interruption and trigger
semantics: [torture-captive-health.md](torture-captive-health.md).

**Battle step (STRONGLY INFERRED, `computer-keeper-management.md` §4,
re-read 2026-09-29):** the supportive arm keeps Heal as the last eligible
supportive spell whatever its roll, scans own creatures strictly within five
tiles of the fighter for one strictly below half health without the dying flag,
skipping no held creature, and casts through `0x004BBA40` then `0x004BBF90`,
spending one allowance on a passed permission.

**Built (ADR-0287):** `KeeperSpellRules` spell 10 with `LocationAllowed` (1, 4),
`TargetAllowed` (1, 2) and the `TargetAtMaxHealth` refusal; the forced word as
`ShotState.ForcedCollision` (hash 140), spent by `ShotRules.FindHit`; the idle in
`ShotRules.ModifyHealth`; `KeeperBattleStep` issues the cast from the captured
`HealTargetAllowed` (schema 12). **Approximation:** a creature's room owner is
the owner of the floor under it, as no room id is kept on a creature.
**Timing (ADR-0551):** a player's cast moves the turn it is made, as `0x005119C0` dispatches the
packet action before the sweep `0x004B7830` ([0050A450](functions/0050A450.md); the record's meaning
is HYPOTHESIS, the placement STRONGLY INFERRED by disassembly); the computer keeper's cast is made in the player
frame after the sweep and moves the next turn. Ours matches both (its commands reach the head of the next
tick), pinned by `KeeperSpellTests`; the cast's other effects (mana spent and so on) land a tick later
than DK2's for the computer keeper.
**UNKNOWN:** the vtable `+0x74` predicate; the original run (Q491).

## 5. The thirteen spells, built and upgraded (2026-10-04)

The shipped KeeperSpells records are ids 1–11, 13 and 14. Research upgrades a spell
when its record has a bonus shot (`0x004C3000`, research-tree.md §2); the grant
`0x004E0F00` is the only caller of the Upgraded setter `0x004BB070` (call xrefs;
direct stores to a row's +0x0D were not scanned). The position and creature casts
(`0x004BBD30`, `0x004BBF90`) then take the bonus shot and data.
The object cast's constructor mismatch is in [004BC290](functions/004BC290.md). Besides the casts, which read it inline, the flag's reader `0x004BB0D0` is
called only by the Possession and Call to Arms upkeep, research and the interface.

| Id | Spell | Built | Upgraded form (normal → upgraded) |
|---|---|---|---|
| 1 | Sight Of Evil | cast with an empty effect, ADR-0352 (`keeper-spell-sight.md` §4) | radius data1 5 → 7 |
| 2 | Possession | simulation side, ADR-0350 | same shot; upkeep × variable 226 (70 %) |
| 3 | Call To Arms | ADR-0279 | same shot; upkeep × variable 227 (70 %) |
| 4 | Create Imp | ADR-0247 | shot 2 level 1 → shot 60 level 4 |
| 5 | Summon Horny | ADR-0350 | no bonus shot: never upgraded |
| 6 | Thunderbolt | ADR-0283 | data1 0x96 → 0xC8 |
| 7 | Turncoat | ADR-0350 | data1 25 → 40 |
| 8 | Tremor | ADR-0350 | data1 5 → 7 (20 → 28 turns) |
| 9 | Inferno | ADR-0302 | bonus data (`keeper-spell-inferno-chicken.md`) |
| 10 | Heal | ADR-0287 | bonus data (§4) |
| 11 | Chicken | ADR-0302 | bonus data (`keeper-spell-inferno-chicken.md`) |
| 13 | Create Gold | ADR-0350 | gold 1,000 → 2,000 |
| 14 | OneShotReaper | ADR-0350 | no bonus shot: never upgraded |

`KeeperSpellUpgradeTests` reaches each upgrade by research; the spells' own tests
cover the upgraded effects, and `ResearchTreeOnRealDataTests` pins the shipped shots.

## 6. Object targets and the shipped selector census
**STRONGLY INFERRED**, DKII.EXE callbacks and all 408 editor KWD/KLD files
read 2026-12-11. Only KeeperSpells.kwd contains spell definitions (13 records);
GameDatabaseTests.ShippedKeeperSpellTablesUseTheExpectedLocationAndTargetSelectors pins them.
Location byte is file 0xEF/runtime +0x76; target is file 0xDA/runtime +0x77.

| Location / target | Shipped spells |
|---|---|
| 5 / 4 | 1 Sight of Evil, 8 Tremor |
| 5 / 6 | 2 Possession |
| 4 / 4 | 3 Call to Arms |
| 1 / 4 | 4 Create Imp, 5 Summon Horny, 13 Create Gold, 14 OneShotReaper |
| 1 / 2 | 6 Thunderbolt, 7 Turncoat |
| 1 / 5 | 9 Inferno |
| 4 / 1 | 10 Heal |
| 1 / 3 | 11 Chicken |

Target callbacks 1/2/3 require class 0 and reject objects. Target6 accepts
class 2 only for an owned Chicken (type 9); location5 always accepts, so
Possession is a reachable shipped object cast. Target5 also always accepts,
but its metadata selects a place cast; target4 consumes a position pointer.
The click routes 1/2/3/6 as things and 4/5 as places. Location0/target0 have
null callbacks; no shipped spell selects locations2/3 (their records describe
the read allied/enemy branches). Callback mapping: [location initializer](functions/005174A0.md)
and [target initializer](functions/00517580.md).
Mode8's object hover (kind4) and click ask world slot +0x25C, the wrapper
[0050E590](functions/0050E590.md) around [004BBBC0](functions/004BBBC0.md).
**Deviates (hash/save 595).** The [004BC290](functions/004BC290.md) mirror is built, but the spell
system and the cursor ask `KeeperSpellRules.ObjectCastRefusal`, which refuses every object cast that
004BBBC0 admits (`UnsupportedShotProcess`) before any mana is paid, and the cursor shows No Go.
DK2's forced branch [004ABD60](functions/004ABD60.md) takes the tagged thing as the hit for any class
and process 26's chicken arm follows; ours resolves a forced shot only onto a creature, so a cast let
through would spend 500 mana and miss. The gate goes when the object hit and chicken possession are
built.
The click asks with flags2/6, then posts action56 (0x38) with flags0/4;
[00513370](functions/00513370.md) calls [004BC290](functions/004BC290.md).
Possession's two callbacks ignore these flags. No computer-keeper cast site
or trigger-dispatch arm issues action56; see computer-keeper-spell-sites.md §1.
At hash/save595, CanCastOnObject and CastOnObject build this permission and
shot/payment/clock boundary, with journal codec tag44 and object click/cursor
routing. Other location selectors and positional target callbacks stay
unsupported through this command. Chicken possession's subsequent process,
control and presentation remain unbuilt (keeper-spell-possession.md).
The constructor's base-shot/bonus-data mismatch is recorded only in
[004BC290](functions/004BC290.md).

## 7. Dense spell rows: shipped-level census (2026-12-11)

**STRONGLY INFERRED from shipped data.** The loader reads 66 level maps, their
player slots and effective global-plus-level availability records: all 274
players omit exactly spell 14 (OneShotReaper); no other world spell is omitted.
The real-data regression is
`GameDatabaseTests.ShippedLevelsOmitOnlyTheOneShotReaperFromEveryPlayersSpellRows`.
Each number below is the missing-entry count over all players in that level.

| Level | Missing entries |
|---|---:|
| Alcatraz | 4 |
| Bottleneck | 4 |
| Caverns | 6 |
| Circlet | 5 |
| Clover | 5 |
| FrontEnd3DLevel | 3 |
| Frosty's Castle | 6 |
| Frosty's Lair | 5 |
| Frosty's Realm | 4 |
| Furnace | 4 |
| Gonzalez | 6 |
| HeroCove | 4 |
| Hopping | 4 |
| Islands | 6 |
| King Of The Hill | 5 |
| Level10 | 4 |
| Level13 | 4 |
| Level14 | 3 |
| Level15a | 3 |
| Level16 | 3 |
| Level17 | 5 |
| Level19 | 3 |
| Level20 | 3 |
| Level6a | 3 |
| Level6b | 3 |
| Level9 | 3 |
| MPD6 | 3 |
| No Mans Land | 4 |
| Olympia | 6 |
| Onslaught | 5 |
| Patrol | 6 |
| Platform | 6 |
| Pressure | 5 |
| Secret1 | 3 |
| Secret2 | 3 |
| Secret3 | 3 |
| Secret4 | 3 |
| Secret5 | 4 |
| Siege | 4 |
| Small | 4 |
| Spiral | 4 |
| Swiss Cheese | 6 |
| The Deep End | 4 |
| The Pass | 4 |
| TrapTime | 5 |
| U Turn | 4 |
| Warrens | 5 |
| level1 | 3 |
| level11A | 7 |
| level11B | 7 |
| level11C | 7 |
| level12 | 4 |
| level15b | 3 |
| level18 | 6 |
| level2 | 3 |
| level3 | 3 |
| level4 | 3 |
| level5 | 3 |
| level7 | 4 |
| level8 | 4 |
| mpd1 | 3 |
| mpd2 | 3 |
| mpd3 | 3 |
| mpd4 | 3 |
| mpd5 | 3 |
| mpd7 | 3 |

The default row is reachable through the separate Reaper button (§1), so
hash/save 596 seeds every defined spell at player creation, preserving level
overrides. State 1 remains unavailable to ordinary spell selection; permissions
retain DK2's separate checks. No generic missing-row cast fallback was added.
