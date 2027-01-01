---
systems: [creatures, combat]
---
# Mechanic: creature status effects — what a spell leaves on the creature it hits

Source(s):
- `DKII.EXE` v1.70 (GOG), read with Ghidra 11.0.1 on 2026-09-23 (the field sweeps
  were begun by Codex; every fact here was read again). Addresses
  are **facts about the binary in our own words**; no decompiler output enters this
  repository (ADR-0046). Field names are DK2's own where its dumper prints them
  (`creature-object.md`); the rest are named by what they do.

Original version: DK2 v1.70 (GOG)

Questions: answers Q396; corrects Q393 — the words the cooldowns divide by are the
**work rate and its enhancement** (Q6, `EfficiencyRules`), not haste; reads the
Reaper Fireball's handler for Q395; corrects `shots.md` §4a, whose body bit 21 is
**dying**, not invisibility; opens Q399 (what the build approximates). `shots.md` §8
is the shot side of every effect here.

**What this settles:** every status a shot leaves is a **tick countdown on the
creature**, run once a tick by one routine, plus a rule somewhere else that reads
the word while it is nonzero. Freeze is a state that stands still; Lightning and
the Reaper Fireball are a stun state of `StunDuration`; Haste and Slow change the
speed the body is set to and put it back; Armour halves damage; Invulnerable
refuses it; Invisible makes the creature untargetable and drops its attackers;
Poison bleeds a fixed amount a tick; fire consumes simulation draws for its flames (§2). The
health routine every blow and shot ends in scales damage by 128ths: stunned
double, frozen five quarters, armoured or possessed half.

---

## 1. The timed-effects update (`0x0048E160`)

Called once a tick from the creature's own update (`0x00488930`), and **skipped
entirely for an `IsHorny` definition** (flag bit 14). Each word below is a tick
count that steps down while nonzero; the constructor (`0x004872A0`) zeroes them all.

| word | set by | each tick | at zero |
|---|---|---|---|
| `+0x443` armour | Cast Armour (§2) | effect 0x75 every 16 ticks | — |
| `+0x445` invulnerable | Invulnerable (§2) | effect 0x95 every 32 ticks | — |
| `+0x447` frozen | Freeze (§2) | effect 0x72 every 16 ticks; busy and tinted | a `Possessed` creature gets message 0x16 |
| `+0x449`, `+0x44D`, `+0x451` | unread | count down | — |
| `+0x44B` `ChickenTimer` | the chicken spell (process 15, `keeper-spell-inferno-chicken.md` §3) | count down | `SetState(1)`, byte `+0xF2` cleared |
| `+0x44F` invisible | Invisible (§2) | rendered at alpha 100; busy | — |
| `+0x453` `TurncoatTimer` | Turncoat | count down | — |
| `+0x459` speed effect | Haste, Slow (§2) | count down | with `+0x45B` also 0, speed := `def+0x5B4` (walk) |
| `+0x45B` second speed timer | `0x0048CC10`, from shot process 23 (Q1813) | effect 0x75 every tick | speed := walk when `+0x459` is 0 too |
| `+0x45D`/`+0x45F`/`+0x461` poison ticks, amount, owner | Poison Spit (§2) | **while not frozen**: health −`+0x45F` through the health routine with owner `+0x461` | — |
| `+0x463`/`+0x465`/`+0x467` fear over time | a spell effect (`combat-fear.md` §2) | `TempFear` += `+0x465` from `+0x467` | — |
| `+0x469`/`+0x46B` burning ticks, owner | fire (§2) | sound 0x340; three effects 0x58 at random within `def+0x63A` of me | `+0x46B` := 0, the sound stopped |
| `+0x4D7` | unread | count down | — |

Two more countdowns live in the animation chooser (`0x0048BE50`): `+0x4DD` (set by
the speed handler to `ShotData2`) and `+0x4E3` (20 after Lightning) only choose
the animation and its flags. The dumper's names for `+0x443`–`+0x4E3` were not
found; `ChickenTimer` and `TurncoatTimer` are `creature-object.md`'s.

## 2. The effects, one by one

**Haste and Slow** (`0x0048CAD0(creature, percent, seconds)`, process type 4).
Refused while a speed effect runs (`+0x459 ≠ 0`). Otherwise the body's speed
(`vtable+0x90`) × `percent` / 100, clamped between a quarter of `def+0x5B4` and
`ticks-a-second << 12`, is set through `vtable+0x8C`; `+0x459` = `seconds` ×
ticks-a-second; `+0x3BF` = 1. Haste Creature and Imp Haste: 150 % for 15 s (60
ticks); Slow: 20 % for 15 s. When the ticks run out the speed is set back to the
definition's walk. The animation flag `+0x4DD` and body bits 16/23 are display.

**The haste is held, not reapplied (2026-10-04).** Every tick `Creature_Update`
`0x00488930` clears `+0x3BF`, keeps the speed the getter `vtable+0x90` returns (`0x00489623`), lets the
tick's modifiers set scaled speeds through the setter `vtable+0x8C`, and at `0x0048A45C` sets
the kept speed back unless `+0x3BF` was set during the tick. A Haste or Slow speed
therefore persists through the kept read, the speed the previous update restored, while modifiers last one
tick; it does not persist because `0x0048CAD0` sets `+0x3BF`, which only protects writes made inside the update.
`Creature_SetSpeedMode` `0x004887D0` (22 call sites, among them `spFighting` at `0x0045FFC9` and `0x0045FFF6` and the flee
state at `0x00460806` and `0x00460880`) is unconditional: it writes the definition's walk, run or third speed
and sets `+0x3BF`, so it replaces the hasted speed while `+0x459` keeps counting, and a handler's call
gives that turn's move the definition's speed with the modifiers acting again from the next turn
([speed-set-turn.md](speed-set-turn.md)). Which of those calls a hasted creature reaches in a given game was not traced.

**Freeze** (`0x0048CB60(creature, ticks)`, type 11). Refused for `IsHorny` and
while already frozen. `+0x447` = `ShotData1` × ticks-a-second (Mistress Freeze 10 s
→ 40 ticks, Fairy Freeze 15 s → 60); the current action is ended (`0x00496D00` /
`0x00496D20`); `SetState(218)` "frozen", whose handler (`0x00481950`) **returns 1
while `+0x447` is nonzero and then `SetState(1)`**: the creature stands. While
frozen it takes five quarters damage (§3), its poison pauses, and the fight's target
gate `0x0045A6D0` reads the word (STRONGLY INFERRED: a frozen creature is not a fighter
while it stands). Effect 0x104 is asked once, when a creature dies still frozen, and it
leaves no body (`0x00487C70`); the timer keeps counting through the dying window
(`0x0048E160`), so a kill that outlasts the window dies frozen.

**Cast Armour** (type 5). `+0x443` = `ShotData1` (80 ticks, 20 s) — **a duration,
not an amount**. While set, every negative health change through the health
routine is halved (§3). The melee blow's Stone Knight path (`0x00490120`, §3)
halves too.

**Invulnerable** (type 10). `+0x445` = `ShotData1` × ticks-a-second (5 s → 20
ticks). The melee blow (`combat-fight-state.md` §4) and a shot's contact damage
(`shots.md` §7) both refuse a target with the word set; the health routine itself
does not test it.

**Invisible** (type 20, Thief and Rogue). `+0x44F` = `ShotData1` × ticks-a-second
(15 s → 60 ticks); then `0x0045EE60(creature)`: every creature in my melee and
ranged attacker slots whose `Attacking` is me lets me go (`Attacking` := 0; its
`AttackType` low nibble set to 15 only when my health is already gone;
`AttackingId` cleared for an abnormal attacker), my slots are emptied, and
`0x0045A8B0(me)` recomputes body bit 6 of `+0x3EA`, **the targetable bit**: set
only when I am not dying, not a `CombatPitFighter`, not in state 76, still have
health, `0x00473990` and `0x00485210` allow, body `+0x3E6` bit 14 is clear,
**`+0x44F` is zero**, `+0x46F` bit 3 is set, my state's table flag bit 2 is
clear, and fewer than eight attackers sit in each slot array. So an invisible
creature is dropped by its attackers and acquired by nobody until the ticks end.
Rendered at alpha 100. (The shot predicates' bit 21 is dying, §3 — shots do hit
an invisible creature that stands in their way.)

**Lightning** (type 9). Damage `ShotData1` (300), **doubled on a water tile**,
through the health routine (`shots.md` §8); `+0x4E3` = 20 (the electrified
animation); then, unless `PrisonOwner` (`+0x3CB`) is set, in resolved category 23,
`IsHorny` or `Possessed`,
`0x00491830(creature, 255)`: `SetState(255)` "stunned", action 52, and
`0x0049AA30(15)`. The prisoner and zero-duration checks are in
[keeper-spell-thunderbolt.md](keeper-spell-thunderbolt.md) section 3.
**The Reaper Fireball** (type 29, `0x004AF610`) stuns the same
way, refused only for a dying or `IsHorny` target.

**The stun needs its state.** `0x00491830` tests `SetState(255)` and on a refusal
returns 0 before the action and event 15. The rule refuses 255 from 216–218, 219,
246, 71, 207 and 208, so **a frozen creature cannot be stunned**, nor a dying one
(read 2026-09-25). Freeze's `SetState(218)` is untested and never refused.

**Stunned** (state 255, handler `0x004810E0`). Stands for **`StunDuration`** —
`def+0x74C`, a count of turns: the loader (`0x00493B57`) stores the file value × ticks a
second >> 12, read from staging `+0x12C0` (file `0xED0`; the staging record sits
`+0x3F0` past the file, `0x00568E30`), parsed as `CreatureDef.StunDuration` — with
effect 101, Creature Dazed Effect, tied to it on the handler's first call only
while the duration hold remains active (Age 1; ADR-0480, corrected by ADR-0581);
when the time is up, action 53 (getting up) and `SetState(257)`, whose handler
(`0x00481200`) returns 1 while an action is current, then steps along its facing and runs `0x00481400`; an unhandled attempt reaches
the room drop `0x004E8DA0(0)` (STRONGLY INFERRED, `hand-drop-landing.md` §3); `+0x3CB` := 0.
**A hit lengthens the stun.** The damage routine (tests at `0x004B2EA9` and `0x004B2EBA`, call at `0x004B2EC9`), for a creature in the
stunned family with a live non-Imp among its attackers (`0x0045EC10`), calls `0x00481360`:
the stun left grows by variable 181 `StunTimePercentageIncreaseWhenHit` (25) percent of
itself, toward zero, capped at `StunDuration` (ADR-0348).
States 209, 255, 256 and 257 are the stunned family (`0x0048F350`): while in one,
**damage doubles** (§3).

**Poison Spit** (type 38, `0x004B0270` → `0x0048CC50(creature, ShotData1,
ShotData2)`, shot `+0x13D` and `+0x141`). `+0x45D` = `ShotData1`, the **timer** (200 ticks),
`+0x45F` = `ShotData2`, the **damage a tick** (10), `+0x461` = the shot's owner: `0x0048E160`
counts `+0x45D` down by 1 a tick and applies `+0x45F` as damage a tick while the freeze timer
`+0x447` is 0 (read before its own count, so not on the turn it runs out), credited to the Maiden's keeper. STRONGLY INFERRED (Ghidra,
[PR audit 1296-1363](openkeeper-pr-audit-1296-1363.md) correction 1). `ShotRules.PoisonProcess` now passes Data1 as the ticks and Data2 as the
amount (`StatusEffectRules.Poison(ticks, amount)`); it was built the other way round before 2026-11-20. Refused for a dying target. The
sibling `0x0048CC70` sets the fear-over-time pair the same way.

**Drain** (type 35): `shots.md` §8 — `min(target health, ShotData1 % of its
level-scaled Hp)` moved from target to caster.

**Fire** (`0x0048EBD0(creature, ticks, owner)`): `+0x469` = the ticks, `+0x46B` = the
owner. The three caller durations and the truncated pre-hit health-percentage gate are
in [shot-effects.md section5](shot-effects.md#5-the-inferno).
**No routine that reads `+0x469` or `+0x46B` changes health**: the readers are the
update above, the animation chooser, death bookkeeping (`0x00487C70`) and the
serialisers (STRONGLY INFERRED, negative: every reader of both words was walked). It is not
display alone: each burning tick the update draws nine times on the simulation stream
for its flames ([shot-effects.md](shot-effects.md) §5, Q658).

## 3. The health routine's multipliers (`0x004B2CE0(thing, delta, source, flag)`)

The routine opens by stamping the source into `thing+0x36` for every thing, then takes
its **object arm** (class 2): an Arch Pillar hands the delta to its owner's heart routine,
any other object needs `Damageable`, and the delta lands flat (`win-and-defeat.md` §3.1).
What follows is the creature arm.

For a creature and a negative delta, after the refusals — dying (body bit 21)
unless `flag`; `OnlyAttackableByHorny` (def bit 22); **`IsHorny` (def bit 14) takes
no negative delta at all**; body `+0x3E6` bit 0 (`InHand`) leaves the health
untouched; a `Possessed` target first gets `0x0048F2E0` — the delta is scaled by
a multiplier in 128ths, floored at 0:

| condition | multiplier |
|---|---|
| base | 128 |
| frozen (`+0x447`) | 160 |
| armoured (`+0x443`) **or `Possessed`** | −64 |
| the target's owner's byte `+0x1095` | −8 each |
| stunned (states 209/255/256/257) | +128; with a non-Imp among the attackers (`0x0045EC10`) the [stun-lengthening helper](functions/00481360.md) runs |
| `CombatPitFighter` | −128 + `PitPercentageDamageTakenOfNormalCombat` (variable 239, 20) × 128 / 100, so 25 (converted at load, `0x0051D6F1`) |

`health += delta × m / 128` (rounded toward zero). Then, for a creature with
`GenerateDeadBody` whose health is now ≤ 0, not `Possessed` and not already dying:
lair and hatchery ties are cut, and unless a room it is in refuses, **health :=
`CreatureDyingStateDurationSeconds` × ticks-a-second** (60 × 4 = 240) and
`0x0048B770` sets body bit 21 — the dying countdown `creature-death.md` follows.
The Stone Knight's blow path (`0x00490120`, taken by the melee handler only for a
type-28 target): the delta twice when stunned, half of it given back when
armoured or possessed, and below 0 health := a sixth of level-scaled `Hp` and the
same `0x0048B770`, which kills this type outright, so it never lies dying.

## 4. Built and not built

**Built (ADR-0168, `HashVersion` 73).** `StatusEffectRules`, `CreatureStatusSystem` and
`ShotRules.Process`: the words of §1 that have a setter here — armour, invulnerable,
frozen, invisible, the speed effect (stored as ticks and percent), poison's three, and
the stun's clock — as hashed creature fields stepped once a tick before the fight, skipped
whole for `IsHorny`; §3's multipliers and refusals in `Hurt`, which every melee blow,
contact and area hit now passes, the invulnerable word refused by all three; §2's
setters from the shot's process events 0x40 and 0x4, on the thing struck (a hit
writes it into the target word, `0x004ABE7D`); `Frozen` and `Stunned` as standing
activities the fight gate and the job systems refuse (`CombatRules.Preoccupied`);
`RefreshAttackable` clearing the cached bit for an invisible creature, `IsAttackable`
reading it ([0045A8B0](functions/0045A8B0.md)), and `DropAttackers` letting its
attackers' targets go; Haste and Slow as a percent on the movement cap with the
quarter-walk floor; Lightning on the first tick, doubled on water, immune for
`CreatureFlags2` bit 0; Drain through the health routine both ways. Gate B's division
by the work rate was corrected first (`combat-fight-state.md` §4). On state ids
(ADR-0208): freeze enters 218, whose handler sets 1 and ends that turn (version 688, Q1808); the stun enters 255, is not taken when
the rule refuses it, then starts counted53 and enters257 before the facing step,
combat attempt and room-drop tail. Action52 lifecycle and the
remaining starter adapters: [scope](creature-action-table.md#stun-action52-implementation).
Get-up53 uses the [counted clock](hand-drop-landing.md#get-up-action53-implementation).

**Not built, named (Q399):** the per-player byte `+0x1095`, the Stone
Knight's blow path and other status display, the unread words. The fear timer, amount and
source are built; see [special abilities](possession-special-abilities.md#simulation-arms).
Burning simulation is built (ADR-0595); presentation and native stream acceptance:
[shot-effects.md section5](shot-effects.md#5-the-inferno). The burning creature's head fire (effect 262 at its 2000-range mesh points) is built as `FireyHead`: [005A3AA0](functions/005A3AA0.md), and Q917 for when it starts. Ours lets the
engagement go on freeze and stun where DK2 only changes the state, and scales the
cap every tick where DK2 writes the body speed once and the next speed-mode change
replaces it (§2). The hit's lengthening of the stun, `0x00481360`, is built (ADR-0348).

## Confidence

**STRONGLY INFERRED (binary):** §1's countdowns and their side effects; §2's setters,
values and refusals; the frozen handler; the stun handler and `StunDuration`'s
loader multiply; the Invisible drop and the targetable bit's conditions; §3's
multipliers and refusals; the Stone Knight path.

**STRONGLY INFERRED (negative):** fire changes no health in v1.70.

**CONFIRMED (owner, 2026-09-23):** the Reaper Fireball stuns — the target is thrown to the
ground with the stunned effect.

**STRONGLY INFERRED:** state257 waits on any action before its facing step,
victim-or-door acquisition and room-drop fallback ([00481200](functions/00481200.md));
the fight gate's use of `+0x447`; the hit-driven stun-lengthening helper
[00481360](functions/00481360.md).

**UNKNOWN:** what `+0x449`, `+0x44D` and `+0x451` do (set by shot processes 14, 16 and 19, which no shipped shot uses);
the per-player byte `+0x1095`; Q393's index-31 accessor.
