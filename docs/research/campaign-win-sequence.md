---
systems: [campaign-triggers]
---
# Campaign win sequence: the Horned Reaper finale, the celebration and the win screen

DKII.EXE v1.70 (GOG), pyghidra-mcp reads and disassembly on 2026-10-26, plus the shipped
`Data/editor/maps/*.kwd`, `Effects.kwd` and `Paths.WAD`. No decompiler output is quoted
(ADR-0046). Turn counts assume the shipped `TicksPerSecond` of 4 (`0x006F2590`, every
shipped LEVEL record). What the profile records on a win is in
[campaign-map-and-progression.md](campaign-map-and-progression.md) §2.2; this document is
what happens in the level after that.

## 1. Which win runs which sequence

`Player_EndLevelStatistics` `0x004BE630` writes Status 2 (won) at its start, then reaches
the win tail at `0x004BED9E`: LevelWon `+0x172` = 1 and `Message_Post` `0x004C4600`
(type `0x32`, the player). From `0x004BEDC0` (STRONGLY INFERRED, disassembly read whole):

| Game mode | Player | LEVEL flags | Profile write | Sequence |
|---|---|---|---|---|
| 1 (campaign) | local only (`+4` = world slot `+0x264`) | `0x20` (global `0x006F2957` bit 3) | Secret Levels Completed[world `+0x722E` - 1] = 1 (`0x005615F0`) | celebration `0x004BF9E0` |
| 1 | local | `0x40` (bit 4) | Special Levels Completed[`+0x722E` - 1] = 1 (`0x00561750`) | celebration |
| 1 | local | neither | none here | **finale `0x004BF410`** |
| 4 (My Pet Dungeon) | any | any | Pet Dungeon Levels Completed[MPD] = 1 unless a user file (`0x0075A665`) | celebration (also for a user file) |
| 2, 3 | | | | none |

`0x0051E6D0` copies the runtime LEVEL record (file offset + `0x134`) into the world:
`+0x722E` is file byte 25545 and `+0x722F` byte 25546, the two bytes our reader exposes as
`LevelDef.SpecialLevelIndex` (STRONGLY INFERRED by the copy at `0x0051E6D0`). The same routine
fills the reward bytes of §5: world `+0x9B80..+0x9B83` from `PreviousRewards`,
`+0x9B86..+0x9B89` from `NextRewards`, and `+0x9B84`/`+0x9B8A` from extended-metadata bytes
25605/25606 (`LevelDef.Unknown_6403[2]`/`[3]`).

**The shipped data (STRONGLY INFERRED, dumped 2026-10-26):**
- Flag `0x20` is on Secret1-Secret5 and on the multiplayer map Islands (mode 2/3, so
  inert). The low byte of `SpecialLevelIndex` is 1-5 on Secret1-5 and 0 on every campaign
  map; its high byte (`+0x722F`) is 0x92-0x94 on several maps and its reader is unread.
- Flag `0x40` is on **no** shipped level, so the special arm is dead in v1.70.
- Every campaign map (Level1-Level20, 6a/6b, 11A-C, 15a/b) carries neither flag and so
  runs the finale. The secrets and the seven MPDs run the celebration.

## 2. The finale `Player_FinaleSequence` `0x004BF410`

Read whole 2026-10-26 (STRONGLY INFERRED; the sub-steps' confidence is noted). It returns
at once in game mode 3.

1. **Default point.** Player `+0xB29/+0xB2D` = (Heart tile x - 2, y - 2) shifted to
   4096ths, `+0xB31` = 0. This is overwritten whenever a gem is found.
2. **Find the gem.** It walks the world's player list (head world `+0x7A`, next `+0x3A`)
   and in each player's object list (`+0x0A`, next `+0x10`) takes the first object whose
   type byte `+0x12C` is 28, the Portal Gem ([objects.md](objects.md) §8). Its tile goes
   to `+0xB35/+0xB39` and its thing id to `+0xB3D`. **No gem: steps 3-6 are skipped**
   and only step 7 runs.
3. **Find a landing tile.** Up to 500 tries. Each try draws dx then dy, each
   `Random_Next(16)` - 8 (so -8..7), on the simulation stream (world `+0x15A0`): two draws
   per try, whether or not the try is rejected. A try is rejected when:
   - it is one of the first 128 and dx² + dy² <= 24 (the landing must be at least
     five tiles away early on; after 128 tries any offset is allowed);
   - the tile is outside the map (`World_ContainsTile` `0x00509090`);
   - the tile is unexplored (`World_IsTileExplored` `0x00510000`, tile word `+8` bit `0x2000`,
     a world flag with no player argument; this test would be dropped after 1024 tries,
     which 500 never reaches);
   - the navigation solid bit is set (`World_TileNavigationSolid` `0x00509200`);
   - the tile belongs to a room of type 3 Portal, 5 Dungeon Heart, 11 Prison, 13 Temple,
     16 Combat Pit, or 18-23 (the hero gates, Hero Stone Bridge) (`Tile_Room`
     `0x004559B0`, room `+0x18`);
   - any thing on the tile (chain `+0xC`) has class `+0x12` 0 creature, 2 object, 3 trap
     or 4 door;
   - `Route_CanReachForPlayer_Thunk` `0x00452970` (from the gem's position to the tile
     centre, the player's tag, all options 0) answers no.
   The first accepted tile's centre goes to `+0xB29/+0xB2D/+0xB31`. If all 500 fail the
   point is the gem tile's corner (tile << 12, no half-tile).
4. **The Reaper.** The first creature in the player's list (`+0x06`) whose definition has
   `+0x686 & 0x4000` (IsHorny) is used. Otherwise one is made: `World_GetReaperType`
   (world slot `+0x2E8`) and `CreatureManager_CreateAtFreeSlot` `0x004B78D0` at the point,
   owned by the player, at the constructor's level 1 (no level-up, unlike the spell's 10);
   creation failure returns without step 7. A new Reaper has its draw bit (`+0xF3` bit 0)
   cleared, gets a fog update, and the player gets `+0x76 |= 0x800`. An existing one also
   gets a fog update (`0x0048CC90`), `+0x76 &= ~0x800`, timer `+0x4E9` = 0 and `+0x3EA` bit `0x40000` (one-shot) cleared,
   so it can no longer expire; it is kicked to state 1, its motion words `+0x104..+0x118`
   are zeroed, and it is **not moved** here.
5. Both: `+0x46F` bits 0 and 3 cleared (no combat), heading `+0xF4` = `0x400` (half a
   turn), then `Creature_KickToState(228)`.
6. Only if state 228 is accepted, three view actions for the player (§4): **15** (camera
   mode 3), **4** with the gem tile (glide the focus there), **6** (`0x5800`, 1000: zoom to
   `0x5800` over 1000 ms). Player `+0x76 |= 0x40` is set either way (`0x004BF886` jumps to
   the `OR` at `0x004BF94A`).
7. Action **`0x74`** with 1 (raise the letterbox), including when no gem is found;
   Reaper creation failure skips this request (see [004BF410](functions/004BF410.md)).

Which shipped campaign maps have a gem (STRONGLY INFERRED, triggers and things corpus):
creature action 20 hands one to a creature in 14 levels (1-5, 6a, 6b, 7, 8, 9, 14, 15a,
15b, 16), trigger action 2 creates object 28 in 15a, 18, 19, 20, and 18, 19, 20 also place
one. **Levels 10, 11A-C, 12, 13 and 17** use the Heart-destruction gem branch
([004DA560](functions/004DA560.md), Q656), built at hash/save 642. It feeds this existing
finale; see [implementation and regression scope](heart-destruction.md#campaign-portal-gem-hashsave-642).

**Where a carried gem is at the win** (STRONGLY INFERRED, disassembly 2026-11-09). Step 2 and
state 232 read the gem's own point `+0x1A`, not its carrier's. Action 20 creates the gem at
the creature's point (`0x0049AD7D` passes `+0x1A` to `Object_Create`), and the carry
`0x0048B350` never moves it. So a gem still in its carrier's arms is sought at the point
where it was handed over. When the carrier dies, the drop `0x0048B3A0` runs (from
`0x004881D6` and `0x004B2F4B`; possession and the worker-job leave hook use it too), unless
the death is uncounted (`+0x3E6` bit `0x40`: Temple entry, trigger action 35 with 0), which
destroys the carried thing instead (`0x0048819C`-`0x004881C2`). The drop sets the thing at the carrier's point, then sets a class-2
object of type `0x1C` on the carrier's tile centre at height 0 (`0x0048B3E3`-`0x0048B41F`),
and relinks it to that tile. Level 1's Lord drops the gem where he dies. Remake outputs, not
observed in DK2 (ADR-0725): current fixture-derived death, win and pickup pins
live in `ReaperFinaleOnRealDataTests`, rather than being copied here. In the
receipted live seed-1 run of the campaign player (study
`F:/DK2Evidence/studies/campaign-player-l01-acceptance--2026-11-09--002`) the Lord dies on tile
(15,24) at tick 2335, the win is at tick 2360 and `gem_taken` at tick 2490, 130 ticks later.
A gem a level script makes with world action 2 stands at its tile's centre and floor height; the THINGS loader skips a gem the map places (ADR-0748, Q755).

## 3. The Reaper's states 228-234

State-table rows 228-234 (`creature-state-table.md`). Age = state `+0x1C`, incremented
by the dispatcher before the handler; `TPS` = 4. All read in disassembly. The current
Ghidra project recognizes the complete state-229 body ([00474100](functions/00474100.md)).
STRONGLY INFERRED unless noted.

| State | Handler | What it does | Leaves for |
|---|---|---|---|
| 228 | `0x00473F80` | Sets state `+0xA7` = 1. If the player's `+0x76 & 0x800` is clear (an existing Reaper): age 1 ends any running action, makes effect 122 *Horny Smoke* at it, alpha `+0x8F` = 255 and `+0x9F` bit 0; age `TPS` makes effect 30 *Horny Birth Trail* with its heading; later ages drop alpha by 64 (to 0). From age `2·TPS` (both kinds): draw bit cleared, view action `0x73` with path **102** at the gem tile | 229 |
| 229 | `0x00474100` | Holds (age kept) while the camera mode `+0xDA8` is `0x12` (a path playing); from age 4, view action 4 with the landing tile (`+0xB29/+0xB2D` >> 12) | 230 |
| 230 | `0x004741D0` | Holds while the camera's timed move (`+0xDFA`) runs. Age 1: clears `+0x3EA` bit `0x80000`; `Thing_SetPositionThunk` to the landing point; effect 126 *Horny Grand Entrance Effect*; sound `0x32D` from the definition's bank (`+0x6E3`); view action `0x73` path **100** at its tile; view action **17** with its id (the camera follows it); creature action 59 once; draw bit on, alpha 0. Later ages: alpha += 16 (cap 255); when the action ends, alpha 255 and `+0x9F` bit 0 off | 231 |
| 231 | `0x004743C0` | Age 1: creature action 46 once (the arrival roar, art 35, [keeper-spell-reaper.md](keeper-spell-reaper.md) §1) and sound `0x12C`. Waits for the action to end | 232 |
| 232 | `0x00474430` | If thing `+0xB3D` is gone or no longer class 2, returns 0; the dispatcher requests idle state 1 (managed return-contract gap Q1202; [00474430](functions/00474430.md)). When the position test or the route request fails it returns 1 with no change, so the Reaper retries every tick. If the gem's position passes `Thing_PositionAllowsCreation` `0x004B35C0` and `Creature_RequestRoute` `0x004D0F60` (options `0x26`) succeeds: state 234 with next state 233 (`+0xDF`) and target (`+0xE3/+0xE7`) | 234 |
| 234 | `0x00474F80` | The walk: on its own tile and the four beside it (the loop skips a tile whose x and y offsets are both non-zero, `0x00474FAA`), a trap without `+0x10C` bit `0x20` has its health zeroed (slot `+0x20`), with removal deferred ([00474F80](functions/00474F80.md)); a door with `+0x109` = 0 is unlocked (`Door_SetLockMode(0)`) when it is the Reaper's owner's and locked, or else has its lock-pick timer started (`0x004A6DF0`, `DoorPickedTimeSeconds` · TPS). Then the en-route step `State06_EnRoute` `0x00470C80` (HYPOTHESIS: it resumes the saved 233 on arrival) and `Tile_SetExploredAndRefresh` on its tile | 233 |
| 233 | `0x004744F0` | Age 1: heading `0x400`; view action 17 with 0 (stop following); view action `0x73` path **101** at its tile; view action `0x84` (empties the view once the path is over, §4); creature action 47 once; `+0xF1` bit 3; the gem is removed through its slot `+0x20` (probably destruction, as `0x004A5290` uses it); sound `0x32E`, handle kept at `+0x2E`. Then the age is held. When the game turn exceeds action start `+0x3A5` + 13·TPS (13 s): `+0x3EA |= 0x80000`, and if the renderer gives its mesh point 8000 (bridge slot `+0x10C`, `0x00441AA0`, forwarding to the render sink; point id HYPOTHESIS) effect 258 *Horny End of level* there. One turn later, once: **interface slot `+0x40`** `0x0042BE40`, the win screen (§5) | stays in 233 |

The Reaper stays in 233 until the player continues (§6), when `Player_ContinueAfterResult`
`0x004C0120` dismisses it (`Creature_DismissReaper` `0x00491B70`, state 242 fade).
The only call of interface slot `+0x40` in the binary is the one in state 233
(slot-`0x40` scan of all 31 indirect call sites, 2026-10-26; a second reading could not reproduce the scan exhaustively, so STRONGLY INFERRED), so **only a Reaper that
reaches the gem opens the win screen** (a Reaper whose route never succeeds stays in 232).
`Camera_StartPath` `0x0044A370` refuses while the camera is in mode `0x12` (a path playing),
10, 2 or `0xB`, or while view `+0xDD8` is set: path 101 is started once, at state 233's
first turn, so it does not play if path 100 (350 frames, about 11.7 s) is still running then.
**Measured (2026-11-09, one native run).** A light probe of the owner's Level 1 win packet
(`l1win927b.sav`, reads at the `World_UpdateTurn` return, pauses under 7 ms, 4 TPS held) gives the
Reaper's states by completed turn: 228 at the win (1871) for 8 turns, 229 for 4, 230 for 38, 231 for
19, 232 for 1, the walk 234 for 26 (landing (16,8) to gem (15,13)), 233 at 1967, the gem gone at
1968: 97 turns from the win. 230..233 so spans 84 turns (21 s), longer than path 100's 11.7 s,
so path 101 is not refused (inferred from the timings, not observed). The remake's seed-1
campaign-player run has 8, 4, 37, 18, 1 and a 61-turn walk, 130 in all: the map-independent
states agree within one turn each (230 and 231 are one shorter, Q756); the rest is walk distance.
Evidence: `F:/DK2Evidence/studies/l01-finale-native-probe--2026-11-09--002` and
`F:/DK2Evidence/studies/l01-finale-comparison--2026-11-09--001`.

Effect names are `Effects.kwd`'s; the creature actions are the Horny's own (46 and 47 are
read in keeper-spell-reaper.md; 59 is unread).

## 4. The view actions it issues

Game actions 4, 6, 15, 17, `0x73`, `0x74` and `0x84` are not in the world's table
(`game-actions.md` §4). `World_DispatchAction` `0x0050E5C0` first offers every record to
the bridge `[[world+4]+0x10]` (vtable `0x0066CC94`: slot `+0x20` `0x0043B150`, slot `+0x24`
`0x0043B180`, slot `+0xD0` `0x0043A980` returns the camera at bridge `+0x3E5`). The bridge
handlers come from the (id, handler) pairs at `0x0066CE30`, 37 pairs (STRONGLY INFERRED bytes):

| Id | Handler | Effect (camera = bridge `+0x3E5`) |
|---|---|---|
| 4 | `0x00442650` | glide the focus to the tile centre (≤ 500 ms); also creature trigger action 43 (`0x0049AC80`) |
| 6 | `0x00442290` | `Camera_SetZoom(rec[0], rec[1])`: zoom, timed when rec[1] ≠ 0 |
| 15 | `0x00442780` | if the camera mode is 7, `Camera_SetYaw(0)`; then `Camera_RequestMode(rec[0], 0)` |
| 17 | `0x004427D0` | creature id to camera `+0xE02` (followed creature), yaw request |
| `0x73` | `0x00442540` | `Camera_StartPath(rec[0] & 0x7FFFFFFF, x, y, rec[0] >> 31)` |
| `0x74` | `0x004426F0` | letterbox: `0x0044D320(rec[0])`, so 1 raises and 0 lowers; 2 first sets camera `+0xE48` = 1 (the request count) and then lowers, resetting the count; [viewport guards](camera-possession-guards.md) still apply |
| `0x84` | `0x00443030` | bridge `+0x1221`, camera `+0xE3C`, `|= 0x10`: with no path playing the camera empties its viewport every frame (`0x0044BFE1`, `0x0044DA8F`) until action 134 clears the bit (`0x00512977`) |

The other pairs: 2, 3, 5, 7-14, 16, 21, 22, 25, 40-42, 44, 47, `0x66`, `0x68`, `0x6F`,
`0x70`, `0x7E`, `0x7F`, `0x80`, `0x83`, `0x85`, 31.

**Path 102 does not ship.** `Paths.WAD` has `EnginePath100.KCS` (350 frames, 11.7 s) and
`EnginePath101.KCS` (770 frames, 25.7 s) but no 102, and there is no loose file.
`Camera_StartPath` `0x0044A370` does nothing more when the load fails (it has already set
`+0xE3C` bit `0x20`), so state 228's path is a no-op and 229 only waits its four turns
(STRONGLY INFERRED; the failing load is not observed). Paths 100 and 101 are the
designers' "1st and 2nd cut of the end-of-level sequence" (camera-paths.md §1).

## 5. The win screen (interface `0x006CEA10`, vtable `0x0066C4A4`)

- **Start, slot `+0x40` `0x0042BE40`.** Clears the speech queue (`0x00568140` with
  `0x32` on `0x0075B8E8`), sets `+0x4CE2` = 1 (win), `+0x4CDE` = 0, `+0x4CE6` = 1,
  `+0x4CEE` = 0 (step) and `+0x4CEA` = 0, then shows step 0; when there is nothing to show,
  `+0x4CEA` = 1 (done). Its twin, slot `+0x3C` `0x0042BC20`, sets `+0x4CDE` instead
  and steps through `0x0042BC70` over the level's PreviousRewards (world `+0x9B80`); it is
  called on turn 2 of a campaign level (`0x0050A4A2`), not on a loss (Q1704, built: `StartRewards`).
- **One step, `0x0042BE90(i)`, i < 5.** The byte is world `+0x9B86 + i` through world slot
  `+0x314` (`0x00508D70`): the level's **NextRewards**, the binary's "Current Reward Id",
  with the fifth from byte 25606. Zero ends the screen. Otherwise it restarts the item's
  tablet (below) with the texture fraction `(b << 12) / 52` and queues the
  item's speech. The item table is `0x0066C780`, 52 rows of 16 bytes: id, UTF-16 name
  (Alarm, Barricade, ..., Workshop, Reaper_Talisman01-04), a speech id
  (played as id + 1) and a text id. Level 1's NextRewards are 12 Dark Library and 42 Training; Level 2's
  are Treasury, Workshop, Sentry, Wood Door. So the win screen announces what the next
  level unlocks, one item per speech (STRONGLY INFERRED from the shipped NextRewards).
  The row is: dword id (0-51, equal to the row index), dword pointer to the UTF-16 name,
  word speech id (`0x0042BDAA`), word text id, dword flag (meaning unread; 0 on the spells, the Guard Post and
  the unused rows). The text id is a Speech.str id: 1369 reads "Alarm Traps announce
  enemy intrusion", 1350 "Devise new spells in the Library" (STRONGLY INFERRED, bytes dumped
  2026-10-26; transcribed in `WinScreen.Items`).
- **The tablet, interface `+0x4C6E`** (read 2026-10-27: set-up `0x0042BE90`, draw
  `0x0042F040`, step `0x0042EE80`, loads `0x0042F4D0`/`0x0042F5E0` from `0x0042BB30`).
  The reward is not a flat icon. It is the static mesh **Tablet.kmf**, 0.1 × 0.1 × 0.019
  units, whose front material lists 51 GUI icons (`gui\Traps\Alarm` … `reaper_talisman-01d`;
  the back is `Tablet_backf`, the sides `Tabside`). The draw's frame rule
  (`0x00579730`: round(51 × fraction + 1/1024 − 0.49999)) makes item n show icon n − 1.
  It is drawn orthographically in screen space at (1280, 800) of 2560 × 1920, so half the
  width and 5/12 of the height (`0x0052C5A0`), at scale × 4096 pixels per unit.
  Each drawn frame: while the frame counter is below 32, both turns (about axes 0 and 2,
  2048 units a turn) are frame × 64, and the scale closes 1/(32 − frame) of its gap
  from 0 to 0.75. That makes one full turn while the tablet grows to 0.75 × 4096 × 0.1 ≈ 307 px wide.
  Frame 32 sets the turns to 0 and shrinks the scale by 5 %, and frame 33 restores 0.75.
  While growing, two sparkles leave each of the mesh's control points (the CTRL table,
  `0x00577DC0`; Tablet.kmf's 16, ids 11000–11015, ring its edge), every second point
  below graphics detail 5. They move (rand − 16384)/8192 px a frame per axis and live
  rand/8192 + 8 frames (MSVC `rand`, `0x006359F0`). Each is drawn with the sprite
  TabletSparkle, its frames left as its size (HYPOTHESIS). Past frame 34, once no sparkle is
  left, a 2 s hold is armed (`+0x57` = 2) and when it passes the tablet is done (`+0x4B`).
  The frame counter counts drawn frames, not game turns, so the growth takes 32 drawn
  frames at whatever rate DK2 drew. STRONGLY INFERRED arithmetic; the sparkles' blend is unread.
  The two turns are read: [0042F040](functions/0042F040.md), Q2289.
- **Update, `0x0042C390`** (per frame). Returns at once in camera modes 2, 7 or `0x12` (so
  path 101 holds the screen back) or while the game object's `+0x284` is set. While the
  screen is not done it draws the tablet. It advances a step only when the tablet is done
  (`+0x4CB9`) and the previous speech has finished (`0x00568570`). Once the screen is done
  (`+0x4CEA`) and it is a win (`+0x4CE2`), it arms a deadline 500 ms ahead (wall clock);
  when it passes, the local player's `+0x76` bit `0x100000` issues action 134 (continue),
  bit `0x200000` issues action 1 (leave); each sets `+0x13DA` and player `+0x109E`, and
  clears its bit. With neither bit the deadline re-arms every 500 ms. Who sets `0x200000`
  is UNKNOWN.

## 6. What ends the level, and Space and Escape

No timer ends a won campaign level; the player does (STRONGLY INFERRED):

| Moment | Space | Escape |
|---|---|---|
| A camera path is playing (mode `0x12`) | skips the path (`Camera_EndPath` `0x0044D8F0`, speech cleared); nothing else | same |
| A camera glide is running (`+0xDFA`) | finishes it in 1 ms | same |
| Status 2, mode 1, win screen not started or still stepping, `+0x109E` = 0 | action 1: leave the level (world `+0x723B`, session loop ends) | `+0x109E` = 1, `+0x76 |= 0x100000`, action 75 (reveal the map); the 134 follows from §5's deadline once the screen is done, and never if the screen never starts (no gem, or a Reaper stuck in 232) |
| Same, `+0x109E` set | nothing | nothing |
| Status 2, mode 1, win screen done | action 1 | action 134, `+0x13DA` = 1, action 75 |

Read from `Input_HandleGameKey` `0x00405010`: the skip at `0x00405362` precedes the
bindings, and the result arm at `0x004054F0` tests Status `+0x19A` = 2, mode 1, then
`+0x4CE2`/`+0x4CEA` and `+0x109E`. Escape needs global `0x0075A661` = 0. Action 134 runs
`Player_ContinueAfterResult`: play continues with the map revealed and the Reaper sent away.
Action 1 ends the session; the front end then shows statistics and the cutscene
(campaign-map-and-progression.md §5).

In modes other than 1 and 3, including My Pet Dungeon, the arm at `0x004055E3` tests no win screen:
Space posts action 1, and Escape (with `0x0075A661` = 0) posts 134 at once, sets `+0x13DA`
and posts 75 (`0x00405633`–`0x0040569C`).

So the "fade after pickup" the owner recalls is not a level-end fade found in the
simulation: after the pickup come path 101 (25.7 s if it starts, skippable), effect 258 at 13 s, and
the reward announcements; the level ends when the player presses Space. `0x0042F040`, once
listed here as a possible fade, is the reward tablet's draw (§5); where a fade is drawn is
unread.

**Owner's Level 1 play, 2026-12-06 (Q907).** The level could not be ended after the win. The game's log shows Status back to Playing at tick 2688, which only the continue command (action 134) does; it also sends the Reaper away, matching his effectless exit. Escape posts it per the table above. A headless seed-1 win at the same commit reaches the win-screen step 53 ticks after the pickup, with the Reaper still in state 233, so the simulation's chain is intact. The owner confirmed pressing Escape. The prompt (`CampaignResultFlow.Prompt`, the remake's placeholder) is now drawn at twice the subtitle scale; at 1 it was missed in the letterbox.

**The Reaper's clips (2026-12-06).** Every finale state maps to one activity, whose clip resolved to the walk art and played only while travelling, so the Reaper slid in one pose. `WorldView` now draws state 234 as a walk paced by its movement, and in 230, 231, 233, 237 and 242 the art its action names (59: 3, 46: 35, 47: 23, each resolved through `AnimationTimingRules.ResolveArtSlot`) once from the state's start; its alpha in 228, 230, 236 and 242 reaches the renderer (`CreatureView.Alpha`). A watched seed-1 run showed the roar and the held pickup pose. Still different, from the owner's watch of that run: the gem in his hands lacks its shine and the sparkles stay on the floor; he holds the pickup's last pose; the screen darkens after the pickup and then shows him again, where DK2 stays dark until the reward announcements end and then fades him out.

**Read and built the same day (STRONGLY INFERRED, research passes).** The held gem is modelled into `REA3_PickUpGem4` (art 23) with Gem.kmf's environment-mapped material; only PickUpGem2/4/5 carry point 8000, on it, so effect 258 (`gembeams`, then 259 `gsparkle` and 298's light) starts on the gem: ours places it once at point 8000 (`EffectPlacement`, `CreatureHeadTable`), tied to nothing as DK2 passes no creature id (`0x00509580`) and dropped when the clip has no point (`0x004746D4`; [004744F0](functions/004744F0.md)). DK2 also holds art 23's last frame through state 233 (the chooser `0x0048BE50` forces slot 23 for an IsHorny creature with `+0x3EA` bit `0x80000`), so the held pose is not a difference. The reward's line is queued by the update `0x0042C390` past its camera-path gate, with the tablet's first frame; ours raised it at the step's start, about 12 s early while path 101 played (`WinScreen`, record 0042C390). The Lord of the Land dies with no collapse (`0x0048E110`) and his body is a new thing with `LOL-DiePose.kmf`, which has no point 10001 (record 00487C70): ours drew the swing he died in and kept his gem dust, now dropped for a Dead creature in `WorldView`. Not established: what darkens the screen after the pickup and when it lifts (path 101's view distance shrinking is a HYPOTHESIS; ours does not read it), whether Godot's creature draw has the gem material's environment pass, the footprints' colour against a native frame, and DK2's prompt (Text.str 2901, "Press Space to go to Debriefing Screen or Escape to continue.", branch mapping unconfirmed). Effect 140, the Blood Pool, is asked at death under the head point ([00487C70](functions/00487C70.md)).

The owner's next watch: Horny appeared only after his intro, because `ScenePresenter`'s change test left out the alpha, so a Reaper fading in while standing still was never pushed (now compared); the follow camera stepped with his turn position and now follows his drawn position. An Imp was seen inside the Reaper waiting in 233, likely gathering the Lord's dropped gold; whether DK2 lets it overlap is unread.

**A finale capture from a save at turn 2295 (2026-12-06).** The darkness after the pickup is a whole-screen fade that covers the bottom prompt and lasts about the life of effect 258's element 445 `gembeams` (a type-5 mesh, scale 3276, ratio 24576, 140 HP at DK2's 50 ms quantum, about 7 s; room-construction-effects.md) and 259's `gsparkle` cloud. Ruled out by test or reading: effect 298's white light (removing it left the darkness), the distance fog uniform, the ambient keys, the reward tablet's draw and the fade look (effect models are never faded). The owner recalls DK2 staying dark until the rewards end; no native frame shows it. Path 101 is drawn from the gem tile's centre (`CameraPathPlayback`, `0x0044A370`) as the Reaper's route ends on the gem's centre, yet ours frames his head and passes into the wall beside him; the path's view distance and field of view, and where our route stops, are unchecked against a native frame. The pose change after the fade-in comes at the switch from art 3 to art 35; whether DK2's intro ends facing as its roar begins is unread.

**The owner's recording of the original (2026-12-06).** After the pickup DK2's mean brightness falls about linearly from 1:39.6 to 1:49, as path 101 ends, and stays black through the reward tablets (from 1:55) and the `Hot Lips` title card; the prompt reads Text.str 2901 after the path and "Press SPACE to proceed" during it. What draws the fade is unread. Ours now fades a black layer over the world and HUD in 9.5 s, from the end of the pickup path or the win screen's start, whichever is first, holds it until the player continues or leaves, and holds the win screen (`WinScreen.Held`) until it is black. The paths 100 and 101 are framed on the Reaper by the owner's choice (ADR-0829). Effects that ask for a mesh point (effect 258 at 8000) now find it in Godot: `WorldScene.Effects` had used the body point for every tie.

**The pickup's darkness and the roof (2026-12-06).** Path 101's own frames shrink its view distance from 7.9 to 4.3 tiles while the eye climbs to about 6 tiles, so the lit tiles stop short of the Reaper and the world goes dark before the path ends; the end then cuts back to the keeper camera (camera-paths.md §4), where the world is lit again. DK2 starts its fade after that cut. By the owner's choice ours, when the blackout starts under the path, also follows the path's progress so it is black by the path's end, and it never lightens. Both finale paths are queued as action 0x73 {path, x, y} without bit 31, so `plain` is 0 and camera flag 0x20 draws the possession roof while they play (kwd-terrain-rooms.md, Ceiling); ours now shows the roof for any path started with plain 0 (`ScriptedViewDirector.RoofPathPlaying`).

**The prompt and the departure (2026-12-06).** `Interface_DrawOverlay` (0x00404040-0x004041FB) chooses the result line: with a win in the campaign (mode 1), Text.str 1643 "Press SPACE to proceed" while the camera is on a path (mode 0x12), none once Escape has set `+0x109E`, otherwise 1643 on a secret level (`0x0075A661`) and 2901 "Press Space to go to Debriefing Screen or Escape to continue." on any other; a loss shows 2901 only in mode 3. Ours follows the win rule (`CampaignResultFlow.Prompt`) and keeps its own line for a loss. When the player continues, state 242 (0x00474CC0) makes effect 122 (Horny Smoke) at the Reaper on its first turn, also when the pickup's action 47 is kept, then fades it from 6 s; ours now asks for the smoke too. A kept action 47 is not restarted (0x00474CE5 compares 0x2F), so the Reaper fades in the pickup's held last frame, the gem raised; ours keeps the clip's start (the action's end less its counted hold) instead of replaying it from the departure's start.

**The held gem's light, measured (2026-12-06).** Three native runs of `l1win927b.sav` (DKII-DX, hardware breakpoints only; `F:/DK2Evidence/studies/l01-held-gem-light-probe--2026-12-06--001`, `l01-creature-tint-probe--2026-12-06--001`, `l01-finale-hover-probe--2026-12-06--001`). At the first vertex-sink call of 0x00583DC0 (0x005842F8) the gem material's (shininess 1) colour averaged about (900, 800, 590) on a 0..255 scale over turns 1968-2010, never under the draw's words (376, 357, 323); the global ambient 0x00760A98 read 0, so DK2 drew the shine saturated. The words are the claimed-path terrain light (115, 97, 65) plus a white tint: the Reaper's thing +0x8C read `ffffff` RGB from its first turn (1872), its low byte its fade, while every other creature read RGB 0; the hover id stayed 0 and the hover's white store (0x0043BF31) never ran. `Creature_Construct` paints every creature white (0x0048797B-0x00487994) and `Creature_UpdateTimedEffects` sets RGB 0 each turn (0x0048E649) but returns at once for an IsHorny kind (0x0048E187), so only the Reaper keeps it: its body and the gem's shine draw at full light. Ours had every creature untinted, about (121, 102, 68) at the Reaper; it now gives the Reaper's view the white tint (`CreatureView.WhiteTint`).

**The Reaper's burning feet (2026-12-06).** Render_MeshEffectPoints `0x005A3AA0`'s bucket-5 arm (read 0x005A3DC3-0x005A405D) runs after each draw of a thing with `+0x91` bit `0x80`. On a Water tile (terrain `+0x17B` bit `0x80`) every 6000-range mesh point gets effect 282 (steaming feet, `sm`). Otherwise each point within 0.01 tile of the floor height (`0x004545C0`, double `0x006707F0`) first gets effect 292 (persistent fire step, `ktorch`, 72-90 quanta), then every point, last first, gets effect 268 (firey feet, `fb`, 12 quanta). Every Reaper mesh carries points 6000-6005. No instruction stores bit `0x80` directly; ours gives it to each living, shown `IsHorny` creature (`HornyFireFeet`, paced by the 50 ms quantum). The owner's recording agrees on the order: small foot flames while the Reaper is still translucent (1:08-1:09), the large ring once he stands (about 1:10.75). The large white-yellow flash before the fade-in (recording 1:06-1:08) is effect 126's generated id 293 read as an effect (flag 0x40, as effect 123's ids 120 and 122 must be): `Horney enter data0`, eight explosion and inferno-carpet elements a quantum for 18 quanta. Ours draws it (about 150 elements spreading to 0.8 tile over 3 s, capture of 2026-12-06). The arrival flames were missing from the 2x bot run because effect 268 was not built, not because of the game speed.

## 7. The celebration `0x004BF9E0` (secret levels and MPD)

Read whole 2026-10-26. Returns in game mode 3. Sets player `+0x76 |= 0x40`; view action
4 to the Heart tile (`Player_DungeonHeartPosition`); `+0x111D` (FireworksTime) = turn + 6,
or + 14 when `+0x134` is non-zero; action `0x74` with 1; interface slot `+0x38` (hide the
GUI, hud-visibility.md). Each creature in the player's list, unless the room at its
`+0x3B9` is type 12 (Torture Chamber), is kicked to state 1, then creature action `0x39`
starts with `Random_Next(24)` cycles (simulation stream) and, if it started, state 270.
`Player_Tick` `0x004B9EC0` fires once at that turn: effect 320 *Fireworks* at the Heart
tile's corner, z `0x1000`, and world sound `0x344` (bank world `+0xA3BB`). Nothing calls
the win screen. On a secret level (mode 1, `0x0075A661` non-zero) Escape does nothing and
the player leaves with Space; in My Pet Dungeon Escape continues at once (§6).

## 8. Object 140 (Transfer Creature) in the shipped levels

Not placed (`kwd things`, all 66 Things files: no object 140; object 28 only in 18, 19,
20); trigger action 2 (`0x00518F32`, type from the record's byte 0) creates only object
28 (5 records, Level15a, 18, 19, 20), and no other trigger parameter names an object id;
`World_PlaceGeneratedSpecial` `0x0050F8C0` picks only 117-128 and never runs in v1.70.
Of `Object_Create`'s 71 call sites only those were checked; the shot, Temple-reward and
creature-drop callers were not traced to their type. So **no shipped level places or
scripts object 140** (STRONGLY INFERRED).

## 9. Build list (built in F5, ADR-0549)

State 270's update handler is `Stub_ReturnTrue` `0x004B4C20` ([state-categories.md](state-categories.md) §7.1): nothing to read.

1. **Win dispatch** (§1): after `RecordResult`, mode 1 local player: LEVEL flag `0x20` →
   Secret Levels Completed[SpecialLevelIndex low byte - 1] and the celebration; `0x40`
   → Special Levels Completed and the celebration; else the finale. MPD → celebration.
2. **Finale setup** (§2) as one deterministic simulation step: the landing search, Reaper
   reuse or level-1 creation, flag writes and state 228. Gem selection and reuse-motion
   mismatches are Q1206–Q1207; producer and test-coverage limits are Q1208, landing
   occupancy is Q1238 and immediate fog cadence/guards are Q1239
   ([004BF410](functions/004BF410.md)). Camera timing retains the declared approximation
   in ADR-0549; unmatched view appearance remains separate. Hash and save the new player fields
   (`+0xB29..+0xB3D`, `+0x76` bits `0x40`/`0x800`).
3. **States 228-234** (§3) with their holds: 229 and 230 hold on the *view's* camera
   state, so the simulation needs a camera-busy input per player (path playing, glide
   running) that the view reports; in a headless run it is never busy. Path 102 is a no-op.
4. **View requests** (§4): actions 15, 4, 6, `0x74`, `0x73` (100, 101), 17 (follow on
   and off), `0x84` as scripted-view requests, the existing ADR-0496 channel.
5. **Win screen** (§5): presentation over `NextRewards` + byte 25606, the item table,
   speech; then the 500 ms continue/leave rule.
6. **Keys** (§6) and action 134's continuation, including dismissing the Reaper.
7. **Celebration** (§7): heart camera, GUI hide, creature celebration state 270 with
   action `0x39`, fireworks at turn + 6/14.

## Unread / open

| Item | Next |
|---|---|
| Creature action 59 | creature-action table |
| What the state dispatcher does when 232 returns 0 (gem gone or not class 2; not reached on Level 1's win, where the gem lies on the floor) | the state dispatcher |
| Render point 8000 | `0x00441AA0`'s sink slot `+0x10C` |
| Player `+0x76` bit `0x200000` setter; `0x0042F040`; `0x0042BC70` | slot scans |
| World `+0x722F` (high byte of SpecialLevelIndex) reader | field scan |
