---
systems: [campaign-triggers]
---
# Mechanic: winning, losing, and the fall of a dungeon heart

Source(s):
- `DKII.EXE` v1.70 (GOG), read with Ghidra 11.0.1 on 2026-09-22 and 2026-09-23. Addresses are
  **facts about the binary in our own words**; no decompiler output enters this
  repository (ADR-0046). Names in `code` that are not ours are DK2's, from its
  debug dumper (`player-object.md`) or its own assertion strings
- the shipped campaign's `*Triggers.kld`, swept with `dk2tools kwd triggers`
- `Creatures.kwd` / `Objects.kwd` / the global VARIABLES table

Questions: answers Q129, Q263, Q358 and Q363, closes the state half of Q40, Q93 and Q207,
opens Q359. Built as ADR-0162, amended 2026-09-23 for the defeat's consequences.

---

## 1. `Status`: one field, one writer, four values

DK2's debug dumper names `player+0x19A` **`Status`**. Exactly one routine writes
a non-zero value into it, `0x004BE630` — `thiscall (CPlayer*, int32 code)` —
and it begins by returning at once if `player.Status` is already non-zero — a
game ends once — and otherwise storing `code` in it, so the **first verdict
stands**. It then snapshots the end-of-level statistics:
land owned (`+0x156`, from `0x004BFE00`), mana (`+0x82` → `+0x15E`), a count
via `0x004BFEA0`, and **elapsed seconds** into `+0x17F` as game turn divided
by variable 19 (`[0x006F2590]`, turns per second). The other two writers,
`0x004B8640` and `0x004C0120`, store zero. The first is construction. The second is
game action 134, which lets a player carry on after the result: it flags the
player, then treats its creatures (`game-actions.md` §3.1).

The codes, from the eleven call sites (`PreCall.py`):

| code | pushed by | meaning |
|---|---|---|
| 1 | player frame, heart destroyed by a **keeper** | conquered |
| 2 | `WIN_GAME`; last keeper standing; allied wins | won |
| 3 | `LOSE_GAME`; heart destroyed by **heroes or neutrals**; allied losses | lost |

Readers that test `Status == 2` sit in the interface (`0x00403B29`,
`0x0040BEB9`, `0x0047A9B6`): the won-game sequence.

**Players 1 and 2 stay at 0 in every shipped level (Q519, 2026-10-05).** Seven of the eleven
call sites skip them: the frame tail `0x004BB2A0` is reached only after `0x004B9EC0` has returned
for the neutral and hero players (`0x004B9F22`, `0x004B9F3A`), and the alliance loops and
`0x0050A6A2` test `Number >= 3`. Four filter nothing: the `WIN_GAME`/`LOSE_GAME` arms
(`0x004C8666`, `0x004C8679`), whose `this` can be player 1 or 2 because their own roots are walked
before that return (`0x004B9EEC`), and game actions `0x54`/`0x55` (`0x005060E0`, `0x00506100`), which
take the player from the packet (`+0x10`); the one `0x54` sender read, `0x0040A937` (the "do not
fear the reaper" cheat, `game-actions.md` §3.1), uses the local player. No shipped `WIN_GAME`/`LOSE_GAME` is reachable from a hero, neutral, party or world root: all
87 hang under keepers (80 under player 3's root, 1 under a player-3 creature, 6 under players 4 and 5
in King Of The Hill). So the message gate `0x004C4600` (`+0x19A` non-zero refuses) admits players 1
and 2, as ours does.

## 2. `WIN_GAME` and `LOSE_GAME` are the player dispatcher's first two arms

The player action dispatcher `0x004C8620` takes `type − 10`, ranges to `0x28`,
and indexes a byte table at `0x004C8A98` into a jump table at `0x004C8A60`
(`DispatchMap.py`, which prints `index + 1`; base 10, so a printed 1 is type
10). Its first two arms are the whole story:

- `0x004C8662`, type 10 (`WIN_GAME`): calls `0x004BE630` on the player with
  code 2, then returns 1.
- `0x004C8675`, type 11 (`LOSE_GAME`): calls `0x004BE630` on the player with
  code 3, then returns 1.

`this` is the player whose tree reached the record — or, from a creature tree,
its owner, because the creature dispatcher delegates player-owned types with the
owner as `this` (`trigger-semantics.md`). **Neither action carries a
`PlayerId`**, and this is why: the context supplies it. The world action
dispatcher (`0x00518AD0`, base 1, byte table `0x00519930`, jump table
`0x005198C4`) sends both to its failure exit `0x00519893`, so a `WIN_GAME`
authored in a world tree ends nothing and prints `Unhandled Trigger When`.

**`WIN_SUBOBJECTIVE` (12) and `LOSE_SUBOBJECTIVE` (13) are refused by every
dispatcher** — world and player both send them to the failure exit, and the
creature dispatcher does not own them. They are dead in v1.70; six shipped
records use them.

**What gates them in the shipped campaign.** Over all 66 `*Triggers.kld`, the
parent condition of each record:

| action | records | parent condition types |
|---|---:|---|
| `WIN_GAME` | 40 | type 1 flag ×30, type 2 timer ×9, type 72 ×1 |
| `LOSE_GAME` | 47 | type 1 ×15, type 47 killed-by ×11, type 25 room count ×7, type 2 ×5, type 72 ×3, 28 ×2, 19 ×2, 71 ×1, 4 ×1 |

Every `WIN_GAME` hangs off a flag, a timer, or the always-true-headless type 72.
Level 1's is trigger 204: timer 12 `>= 6` seconds, started by action 8 at the
end of the level's task chain. **Six levels script their loss as "type 25: this
keeper owns zero rooms of type 5"** — the Dungeon Heart — which is how a script
sees a fallen heart, and says the fallen heart leaves its keeper's room list
(§4, and Q358 for how).

## 3. The heart is an object, and the room's own frame keeps it alive

No level places a Dungeon Heart *object*: across the whole THINGS corpus there is
no `OBJECT` of type 13. The engine creates it from the heart room at load. Its
health is `object+0x40`; its maximum is variable 174 `DungeonHeartObjectHealth`
(100000, `[0x006F294B]` — the one id in that dispatcher stored raw rather than
divided by variable 19); its regeneration is variable 131
`DungeonHeartHealthRegenerationPerSecond` (25, `[0x006F2902]`).

**The start is 100000, not the OBJECTS record's 34464 (Q129, read 2026-10-05).**
`Object_Init` (`0x0049B1C0`) seeds every object's `+0x40` from the definition's
16-bit `Hp` (`def+0x104`, 0x0049B27F), so for an instant the heart holds 34464.
`DungeonHeart_Build` (`0x004DB700`) then adds `var174 − health` through `0x004B2CE0`
(0x004DB920–0x004DB936), whose object arm adds flat (§3.1), so the heart holds
100000. The builder next takes `trunc(health × (100 − pct) / 100)` off through
`0x004DA200` (signed `IMUL` by `0xAE147AE1`, then `SAR 5` plus the sign bit, at
0x004DB952); `pct` is the heart room thing's percentage word, passed by the THINGS
loader at 0x0052156D. With `pct` 0 the builder ruins the room (`0x004E9130(1)` sets
`room+0x9A` bit 0) and 0x004DB77D skips the heart block: a ruined heart room with no
heart object. Level 7's heart (1) should start at 1000 — STRONGLY INFERRED, as it
assumes bit 4 of `player+0x76` is clear at load and the heart is `Damageable`. Built as
ADR-0360 (`ThingProjection.BuildHeart`): Level 7's rival heart starts at 1000, Level 8's is a
ruin and its starting gold is not paid.

**The room frame.** `0x004D9A60` is the Dungeon Heart room's update. Its body at
`0x004D9EFB` walks the room's object list (`word[room+0xE]`, next at
`+0x12A`) for an object whose type byte `+0x12C` is 13:

- **Found:** the countdown byte at `room+0x56` (zero at construction) counts
  down by one a turn; at 0 it is reloaded from variable 19, so the heart heals
  every variable 19 + 1 = 5 turns, not once a second. If the heart's health is not
  zero, it gains `min(regen, max - health)` — never past the maximum — by
  finding the owner through `0x004E52F0` (called with the room) and calling
  `0x004DA200` with the owner, the amount and the owner's tag. The health is
  then cached in `room+0x57`.
- **None:** `0x004E9130` is called with the room and 1 — the room is ruined
  (§4).

A heart at zero health **does not regenerate** — the `health != 0` test skips it
— and a room whose heart object is gone is ruined on its next frame.

### 3.1 The health change routine, `0x004DA200(owner, delta, source)` — Q363

Read 2026-09-23. Both the frame's regeneration and every blow arrive here. The
health routine `0x004B2CE0` opens with `word[thing+0x36] = source` for every thing,
and its object arm (class `+0x12` == 2) tests the type: an **Arch Pillar (94) hands
its delta straight to `0x004DA200` on its owner** (`thing+0x2A`); any other object
takes a negative delta only if its definition's flags (`def+0xF4`) carry `Damageable`
(bit 21); and an object's delta then lands **flat** — no multiplier, no clamp — at
`0x004B324A`. So a pillar is a proxy: it has no health of its own that matters.

`0x004DA200` finds the owner's heart tile (`0x004C5F50`), its room (`0x004559B0`)
and the room's object of type 13; none → return 0. Then, in order:

1. a negative delta plays sound `0x329` at the heart (display);
2. **`player+0x76` bit 4, `DungeonHeartIsInvulnerable`, skips everything below** (its
   writer is game action `0x4C`, [`0x00505DA0`](functions/00505DA0.md); bit 3 is `HeartPlugRemoved`, bit 2 `CallToArmsOn` — the dumper
   prints the last two in the other order);
3. `0x004B2CE0(heart, delta, source, 0)` — the flat add above, stamping the source;
4. a negative delta raises **notification 1 at the heart tile** (`0x004C4600(world+0x2E54,
   1, owner, x, y, 1)`): speech 345 *"Your Dungeon Heart is under attack!"*, 120 s;
5. the heart's health-dependent pulse, height and authored texture frame; see
   heart-health-visuals.md (the earlier ten-point-stage reading was incorrect);
6. returns the heart's health.

The frame's regeneration passes `word[room+0x1D]`, the owner's tag, as the source, so
between blows the heart's last source is its own keeper. The frame head also reads the
percentage every tick and raises notification 39 (speech 346, *"Your Dungeon Heart is
dying!"*, 50 s) when it is **exactly 50** and 40 (speech 344, *"... in a critical
state!"*, 50 s) when it is **exactly 10** — equality, not a threshold crossed.

**The generic thing sweep deletes it (STRONGLY INFERRED, 2026-09-23).** The
two-pass sweep `0x004B7830` updates things first, then calls each thing's virtual
slot `+0x28`. The class-2 object's implementation, `0x004B5C30`, returns true
exactly when signed `object+0x40 <= 0`. A true result calls virtual slot `+0x30`;
the object's slot is `0x0049BEC0`, which reads its thing id and calls the generic
deleter `0x004B7B10`. That invokes the object death handler `0x0049B5E0` before
destruction and unlinking, so the Heart-specific killer stamp and pillar removal
in section5 run as part of the same deletion. The visual death effect is requested
earlier by the object update; see [heart-destruction.md](heart-destruction.md). On a later Heart-room frame,
the missing object causes the ruin transition in §4. No Heart-specific health
poller is involved: the class-wide `<= 0` predicate is the Q363 missing link.

**Built:** `WorldState.DamageHeart` is step 3 flat with the source stamped
first; `RegenerateHeart` stamps the owner; the `heart_hit`/`shot_heart_hit` events stand
for notification 1; step 2 is `PlayerState.HeartInvulnerable` (hash 613) and skips notification 1 too (hash 631).
The two percentage notices are `CombatMessageRules.HeartHealthStands` (hash 623). Pillar targeting is built (Q363); death visuals and the
remaining decoration-lifetime boundary are in [Heart destruction](heart-destruction.md).

## 4. Ruin: Q263 answered

`0x004E9130(room, flag)` switches on the room type byte `+0x18` from 5 (Dungeon
Heart) through 23. Only case20 (the 2x2 Hero Gate) first destroys the room's
remaining objects. The Heart arm directly performs the following writes:

```
room+0x9A bit 0 = flag          ; XOR-masked in, so 1 sets it
for each tile of the room:  game vtable +0x1D8 (x, y), 0x004522A0 (map, x, y),
                            0x004EDC10 (game+0x9BE, x, y)   ; rebuild the tiles
```

**`+0x9A` bit 0 is the ruin.** Q263 asked what it was because the player frame's
gold sum skips a heart whose bit is set (`0x004B9F7C`, `payday.md`,
`trigger-semantics.md`): a ruined heart stores nothing. The same routine is also
what trigger action 32 `COLLAPSE_HERO_GATE` calls (`0x005196F5`), so "ruin" is
the engine's general collapse of a room, and the owner's Q93 answer — the fallen
heart turns to ruin, claimable but neither sellable nor buildable — is this bit.
How the ruined room leaves the keeper's room list, which type 25 needs, is Q358.

The ruin belongs to the room, not to its owner. `0x004E9130` has three callers, the heart frame
(`0x004D9F7D`), the builder (`0x004DB715`) and trigger action 32 (`0x005196F5`), all with 1.
`Room_Construct` (`0x004E3800`) clears the bit for a room it starts, a fresh tile or a piece left
when a tile goes; a join keeps the joined room's. The owner change `0x004E5650` and the conversion
`0x004E5300` never write it, so a ruined Heart a rival claims stays a ruin. The room-level tests read
it: the gold chooser `0x00464400` and every gold path, the claim gate `0x00454040`, the random room of
a type `0x004C6460`, the heart's tick, the hover `0x004E9393` and the tile redraw `0x004EDC10`.
STRONGLY INFERRED (Q743, ADR-0662).

## 5. The blow that kills: `KilledByPlayerId`

`0x0049B5E0` is the object death handler (reached from the thing deleter
`0x004B7B10` at `+0x17`). When the dying object's type is 13:

1. `0x004C0060` is called with the owner (`object+0x2A`) and the killer (the
   word at `object+0x36`); it stores the killer in the owner's
   `KilledByPlayerId` (`+0x132`) and the game turn in the owner's `GameTickDied`
   (`+0xEE2`).
2. Every type-94 object (Arch Pillar) in the heart's room is destroyed.
3. `0x004DA560` receives the Heart object and killer tag for hand cleanup,
   messages, credit and mode-specific consequences. The implemented hand cleanup
   and its remaining limits are in [heart-destruction.md](heart-destruction.md#hand-cleanup-hashsave-599).

`word[object+0x36]` is the player whose blow last landed; what writes it is the
object damage path, unread (combat, Q8). `KilledByPlayerId` is DK2's own name
and this project already carried it for condition type 47; this is its writer.
A world bit gates the whole arm: `[world+0x7239] & 0x40` skips it, UNKNOWN.

## 6. The verdict: the player frame's tail

`0x004BB2A0` is the last call of the player's per-turn frame `0x004B9EC0`
(`+0x1F4`). It is the housekeeping tail of `Player.cpp` — its second half is the
free-imp spawn and the research clocks — but it **opens with the verdict**:

Only when `KilledByPlayerId` is non-zero and bit 22 of the flags at `+0x76` is
clear:

1. World slot `+0x2F0` looks for this player's tag in the six marker entries; if one
   holds it, slot `+0x2F4` (`World_SetHeroSlot`) clears it (`0x004BB2C9`-`0x004BB301`).
2. If the killer is the hero id (`[0x006F254C]`) or the neutral id
   (`[0x006F2548]`), `0x004BE630` is called on the player with code 3 — lost.
3. Otherwise the player's `ObjectiveTextId` (`+0x19E`) is set to 701 and the
   killer's to 702, and `0x004BE630` is called on the player with code 1 —
   conquered.
4. If the mode at `[0x0075AD4B]` is 1 and this is the local player,
   `0x004DAE40` is called on the player; otherwise `0x004DAA10`.
5. If the mode is not 1, the players with `Number` (`+0x10FC`) at least 3,
   `Status` 0 and bit 19 of `+0x76` clear are counted. If exactly one remains
   and its bit 22 is clear (`0x004BB3FE`), `0x004BE630` is called with code 2 — last keeper standing.

The stamped killer is read one turn later; its side decides between *lost* and *conquered*.
`Number >= 3` is this project's `PlayerIds.IsKeeper`. The writer `0x004C0120` sets bit 22 of `+0x76` when playing on after a result, and bit 19 when doing so after being conquered (see its function record).
Texts 701 and 702 are not in `Text.str` (its 0–704 are placeholders); `ObjectiveTextId`'s table is UNKNOWN.

## 7. Alliances; what a defeat does

**Alliances end games together, but only in skirmish and multiplayer** (Q359, read
2026-10-26, STRONGLY INFERRED). The loops sit after the score block of `0x004BE630`, which returns
in modes 1 and 4 (campaign, My Pet Dungeon) and in any mode but 2 and 3 (`0x004BF32E`). All
three walk the active player list from `world+0x7A` (next `+0x3A`, reverse activation
order; the order is the PLAYERS records' in every mode, below), take only keepers (`Number >= 3`) and call two keepers *mutual allies* when each
one's byte `+0x1AE` at the other's number is set. By the new `Status` (§1):

- **2, won** (`0x004BEFE1`): every other keeper that is not a mutual ally of the winner
  gets `0x004BE630(3)`, lost (`0x004BF06B`, `ECX` the other keeper). This loop leaves
  allies playing, but the last of those losses meets only the winner and its allies, and
  its own branch below makes them win.
- **3 or 1, lost or conquered** (`0x004BEF40`): nothing when world `+0x72A1` bit 3 is set
  (world vtable `+0x330` = `0x00509740`; the level time limit has run out,
  level-time-limit.md §2). Otherwise it counts the other keepers whose `Status` is 0 or 2,
  keeping the last one met, *S*. One counted: if *S* is still playing it wins (a jump
  back into the routine with 2, `0x004BEFD6`). Two or more: if every counted keeper but
  *S* is a mutual ally of *S* (`0x004BF0AE`), *S* gets 2 (`0x004BF152`), then each other
  keeper still at 0 that is a mutual ally of *S* gets 2 (`0x004BF172`).

Each call runs these loops again for the player it ends, and a player already ended
returns at once (`+0x19A`), so the recursion settles. Two keepers allied with *S*
but not with each other: the first ally's win makes the second one lose.

**The activation order is the PLAYERS file's** (STRONGLY INFERRED, read 2026-10-26). The level's KWD
reader `0x0056C960` reads chunk after chunk while the file has bytes left (`0x0056CBD0` per
chunk); the PLAYERS chunk (180) goes to `0x0056DAD0`, which reads its records one by one (205
bytes shipped) and calls slot `+0x6C` of the callback table for each. `0x0051E0A0` fills that
slot with `Level_LoadPlayerRecord` `0x0051EF80` (`0x0051E108`) only when world `+0x7239` bit
`0x4` is set: of the level loader's three passes (`0x0050E620`), only the third,
`0x0051DDC0` (bits 2 and 4), reads player records, so each is read once. The same pass is
reached from `GameAction_LoadLevel` (`0x00513BC4`). `0x0051EF80` activates the record's number
through `0x004C2340` (1 heroes, 2 neutral, else the keeper arm `0x0051F0B0`), with no skip in
any mode. `0x004C2340` is called only from those two arms and is the only caller of
`Players_Activate` `0x004C2460`, which prepends: whichever load path a mode takes, a player
becomes active only through its PLAYERS record, in record order. So the active list is the
PLAYERS records in reverse. A player with no record is never activated.

The level time limit's lapse (`0x0050A67A`, modes 2 and 3 only) calls `0x004BE630(3)` on
every keeper in list order after setting bit 3, so nobody wins by it.

Ours: `VerdictRules.End` is every caller's way in (heart, `WIN_GAME`/`LOSE_GAME`, time
limit); `WorldState.GameMode` is the mode byte and `ActivePlayerOrder` the list (ADR-0547).

**What a defeat does** (Q358; the owner's Q40: *creatures leave through the nearest
portal, rivals claim rooms and gold*). Read 2026-09-23. The verdict tail (§6) calls one
of two `DungeonHeart.cpp` routines **every turn a killer is stamped**: `0x004DAE40` for
the local player in mode 1 (`[0x0075AD4B]`, single player), `0x004DAA10` for everyone
else — every computer keeper, and every player in the other modes.

**`0x004DAA10`, the general arm.** On the death turn (`now == GameTickDied`), and only
while the heart tile still carries a heart room (`0x00453A20(tile, 5)`):

1. [Store_EmptyToFloor](functions/004F38C0.md) converts type-3 store piles into neutral
   floor Gold (1) at the same tile and amount, debiting the keeper and deleting the pile.
   The record defines the conditional native-list/failure boundary (DK2-075).
2. every room in the keeper's list (`player+0x36`, next `+0x8`) **except the heart (5)
   and room ids 18–23** (hero gates, hero stone bridge) is given to the neutral player
   (`0x004E5650`: relinked into that player's list, `room+0x1D` retagged, counts moved) —
   portals included, which is why the creatures below can still leave;
3. every tile in the keeper's bounding box (`+0x3C..+0x48`) owned by the keeper
   (`tile+8 & 0xFFF`) with no room (`tile+2 & 0xFFF == 0`) is rewritten to its terrain's
   `DestroyedTypeTerrainId` (`def+0x1C6`) owned by neutral (`0x0044FC40(x, y, type,
   NEUTRAL, 1, 1)`): claimed path to dirt, a reinforced wall to rock;
4. sound `0xF4` at the heart; then for each room left in the list a *Dungeon Heart
   Obstacle* (object 100) is created at the heart's centre, owned by neutral, and attached
   to the room (`0x004E6220`, `obj+0x133 = 1`); `0x004E6BC0` has emptied it first. It pushes walkers (Q1856).

**STRONGLY INFERRED, instructions re-read 2026-11-18:** the stamped Heart-death turn is turn 0;
the general creature sweep first runs **5 turns after that turn**, then every turn, for workers and non-workers alike.
`0x004DACC6..0x004DACD6` adds 4 to a local copy of `GameTickDied` and skips on unsigned `now <= stamp + 4`
(32-bit addition); no countdown or stamp is incremented. The writer is `0x004C007A` (§5), not `0x004BE630`.
In list `player+0x6` (next `+0x10`), `CreatureDying` invokes slot `+0x20`; a currently owned creature with
prison owner `+0x3CB` set is skipped for a foreign jailer, or invokes `+0x20` for its own jailer.
Slot `+0x28` then skips finished things. Owned non-workers enter state 1 then **194, leaving**;
without `Leaving` bit 14 only state 193 is spared. With that bit, 194–196, 6, 7 and 87 are spared,
and 193 only while its action runs; other active actions are ended. Workers and differently owned list members
instead receive `0x004B2CE0(c, −health, KilledByPlayerId, 0)`. For state 194's entrance selection and later removal,
see [creature-leaving.md](creature-leaving.md#1-state-194-chooses-across-every-players-entrances).
Native corroboration: `F:/DK2Evidence/captures/native/native-dk2runs--unknown-date--001/payload/m12-level11A-20261031/m12l11a.dk2cap`
(SHA-256 `9105e9a7f97355e07f4cc9d38b4f074ab2646c324931fa98538e3e4df1130c39`):
keeper 6 has stamp 1377; slots 401/408/423/425/437 have positive health at frame 1382 and zero at 1383 (untorn).
This brackets the turn-1382 sweep; the exact execution turn remains a binary reading.

**`0x004DAE40`, the mode-1 local player's collapse** (research only). At death only the
Portal (3), Wooden Bridge (8), Stone Bridge (17) and Hero Stone Bridge (22) go neutral;
each other room has the thing on every slab removed (`0x00453760`, `0x004E62D0`, tile
bit 14 cleared, `0x00452340`, deleted) and gets the same obstacle object. From
15 s + 1 turn after death every non-heart room's slabs are rewritten to their destroyed
terrain (`0x0044FC40(…, roomOwnerTag, 0, 1)`) and the room freed (`0x004ECD00`), and a
*Destructor* (object 98) is created at the heart with effect `0x26`; afterwards, while
no Destructor lives (`player+0xB4C`, decremented by its death arm) and `+0x76` bit 14
is clear, one is created on a random owned tile holding no gold pile (3) and no alarm
crate (5) — the bounding box exhausted, bit 14 is set. Its creatures follow the same
tail without the five-turn gate (successful Destructor creation returns before it); owned prisoners invoke
slot `+0x20` even for foreign jailers. What a Destructor does is UNKNOWN.

**Built:** `DungeonHeartSystem` files the verdict and samples statistics before the general
`DefeatRules` consequences, under its [caller guard](functions/004BB2A0.md). Gold uses neutral tile piles within the [store boundary](functions/004F38C0.md);
rooms and roomless land follow the general arm above.
Workers die; non-workers use [LeavingRules](creature-leaving.md#1-state-194-chooses-across-every-players-entrances).
At hash 600, retained rooms lose auto objects and stored memberships ([cleanup scope](functions/004E0110.md)). Hash 668: the new Obstacle pushes walkers (Q1856), the unconscious die (Q1857).
Hash 698: a creature still bound to the fallen keeper ends with the sweep (Q1859); his pit throws its fighters out as it turns neutral (Q1398). Unbuilt: the local collapse. Condition type 25's exclusion remains UNKNOWN.

## 8. What this project builds (ADR-0162)

- `PlayerState.Status` with DK2's codes (`PlayerStatus`), `StatusTick`; written
  once by `WorldState.EndGame`.
- Actions 10 and 11 performed for the player of a player or creature tree,
  refused with `Unhandled` in a world tree; 12 and 13 stay `Unhandled`.
- `HeartHealth`, `HeartLastAttackerPlayerId`, `HeartDiedTick`, `HeartRuined` (the keeper's own heart
  is gone: defeat, imp supply, pillar and combat standing; the Heart room's ruin is `TileState.RoomRuined`);
  `WorldState.DamageHeart` is the death handler's stamp, called by the melee blow
  (`FightRules`), a shot's contact (`ShotRules`) and the Boulder (ADR-0164, ADR-0333).
- `HeartDestructionSystem` performs hand cleanup, [mana transfer](heart-destruction.md#mana-transfer-hashsave-643), destruction credit and the skirmish/multiplayer setting-2 handover; see [scope](heart-destruction.md#dungeon-handover-hashsave-600).
- An empty skirmish slot's Heart takes its full health in damage as the keeper's own kill, so the keeper is conquered
  on the first frame (`SkirmishStartupRules`, [skirmish-startup.md](skirmish-startup.md) section 5).
- `DungeonHeartSystem`, last in the tick: regeneration every fifth turn (`PlayerState.HeartRegenCountdown`), ruin one
  turn after death, verdict from the killer's side, last keeper standing.
- A ruined Heart room, whoever owns it, has no gold capacity (`GoldStore`) and is claimable
  (`TileWorkRules.Applies(world, …)`); `RoomRules.IsRuined` reads the room's tiles (ADR-0662).

The last-keeper count/award continuation checks are [built at 645](heart-destruction.md#last-keeper-award-hashsave-645).
Not built: the object damage path that writes `+0x36`, random Specials and the room leaving the room list.

## Confidence

**STRONGLY INFERRED (binary):** `Status` at `+0x19A`, its single non-zero writer, the
one-shot guard, codes 1/2/3 and every site that pushes them; the player action
dispatcher's tables and its arms for 10 and 11; that 12 and 13 reach the failure
exit of both dispatchers; the heart object's type, health offset and both
variables; the room frame's regeneration, its once-a-second gate, the zero-health
skip and the no-object → ruin call; `+0x9A` bit 0 as the ruin and its use by
`COLLAPSE_HERO_GATE`; the death handler's stamp of `KilledByPlayerId` and
`GameTickDied`; the verdict's conditions, its side test against the hero and
neutral ids, the objective text ids, and the last-keeper-standing count.

**STRONGLY INFERRED (data):** the parent types of all 87 shipped `WIN_GAME` and
`LOSE_GAME` records; no type-13 object in any THINGS file; 100000 and 25.

**UNKNOWN:** what writes `object+0x36`; the world bit
`+0x7239 & 0x40`; which table `ObjectiveTextId` indexes; everything in §7's
consequence routines beyond their calls; how a ruined room leaves the room list.
