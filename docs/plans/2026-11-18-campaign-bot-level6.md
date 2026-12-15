---
systems: [tooling-process]
---
# Campaign bot: winning Level 6 (6a "Besieged", 6b "Rout")

**Goal.** The campaign player wins shipped Levels 6a and 6b (`scenarios/campaign-ladder/level6a.yaml`, `level6b.yaml`,
seeds 1-3 measured) and still wins Levels 1-5, playing only from what a human sees. Every step adds general behaviour
backed by a rule in `knowledge/rules.yaml`; nothing keys on the level's name (a playbook may name places and knobs).

## What the levels are (level files, 2026-11-18; `kwd triggers`, `kwd things`, the map and variables files, LEVEL6A.str
and LEVEL6B.str; a static reading, not yet seen in DK2)

Both: no Portal on 6a and none owned at the start of 6b; the army grows only from converted heroes (Torture Chamber),
Skeletons (prisoners starving in the Prison) and neutral creatures. Heal comes by research (both runs: tick ~380).
Traps Sentry and Fear, doors Wooden and Barricade (6b adds Alarm). Spells Possession, Create Imp, Thunderbolt.

**6a.** Win: Lord Ironhelm (creature 29, level 4) killed; he starts at (40,43) and at tick 180 walks to the south hall
(30..38,59..65). Lose: the Heart (30..34,19..23) destroyed. No time limit. Start: 7500 gold, 12 fighters (4 Mistresses,
3 Goblins, 2 Trolls, 3 Warlocks, levels 1-3), 6 Imps, every room pre-built (Prison 25 and Torture Chamber 12 tiles among
them), a Thief and a Guard in the Prison and a dying Guard on the rack (dead at tick 269). Hero parties come on a timer
only, ticks 480 to 9200, from the west gate (10..11,41..42), the east gate (58..59,41..42), the NE (59,4) and the south
hall: 57 attackers in all (Dwarves, Thieves, Wizards, Guards, Knights, levels 1-4) plus 9 garrison. Owning 12 of the 16
tiles around the west or east gate (AP 22 (9..12,40..43), AP 21 (57..60,40..43)) collapses that gate and stops its
waves (text 21: "A Hero Gate, surrounded by your claimed land, will cease to function"). Hurting Ironhelm below 75%
sends the south garrison at the Heart. The south castle (y 50..65) has hero Barricades, Sentry and Fear traps; hero
Prisons (26..28,62..64), (40..42,62..64) hold a neutral Mistress each. 68 gold seams (about 204k).

**6b.** Win: Ironhelm killed. Lose: he reaches the Hero Gate (54..55,10..11), or the Heart (56..60,73..77) is
destroyed. Start: 10000 gold, 8 fighters, 4 Imps, a pocket of 65 tiles sealed by two tiles of rock; a Wizard prisoner
at 30% health (the Prison drains 5 health a second here). Torturing heroes counts: each one tortured reveals an area
(the 1st his castle (16..32,6..14), the 3rd the gate's area (50..57,7..14)), and the 3rd starts a 2400 s timer after
which he flees to the gate. He also flees at once when any own creature enters his castle, or when he is attacked.
A Portal (6..8,35..37) lies unclaimed far west. About 360k of gold.

## What the bot did (baseline, 2026-11-18, hash 525)

- 6a: seed 1 won at tick 46687; seeds 2 and 3 lost the Heart at ticks 6206 and 7948. The timed party of five at tick
  ~2900 met single fighters dropped one at a time (0-2 defenders against 5) out in the field; fighters 18 to 6 by tick
  3800. Traps placed: 0-1, with 40-70k gold idle.
- 6b: no seed won by tick 57600. The bot never tortured (it had no torture routine), so the level's script never moved;
  its map never reached north of row 47; the gold ran out on rooms and bridges and creatures left over pay.

## Steps (each: tests, Levels 6a and 6b seeds 1-3 and Levels 1-5 measured, reviewer, documenter, commit)

1. **Defence in parties (R19, R67, R69).** Built. Against three or more attackers at one fight the hand lifts enough fit
   fighters to outnumber them (gathered over a few decisions when more than one decision's four actions) and drops
   them together; far from home with too few free, none goes. A hurt fighter is lifted out only to a Hatchery or Lair
   with no enemy within the engaged distance (6a: the Hatchery beside the Heart was the fight), else home when home is
   not the fight, else it stays. Groups and lone defenders away from home leave
   hungry, unhappy or angry creatures alone: lifted 2.5 times as often, they never ate or collected their wages
   (creatures walk to a Treasury to be paid, payday.md section 4) and rebelled 5-14 times a run.
2. **Torture (owner R10, R44, R71, R72).** Built. Owner policy R72: with room in the Prison, Dwarves and the like starve
   into Skeletons, Wizards, Thieves and Elven Archers go to the rack for map information two at a time, and Guards,
   Knights, Fairies (and Giants, Royal Guards, Monks) are converted at three petals or more while one more converted
   hero stays within 75% of the keeper's own evil creatures (R73; Imps not counted); with the Prison full (capacity read
   off its shape: interior tiles plus one per room) everyone goes but a convert type past that cap, which is never
   lifted. A prisoner is dropped on a free Torture Wheel (object 8) before an Electric Chair (61); a convert strapped to
   a device at two petals is healed. Also built:
   - `Nurse`: a convert type below three petals in an own Prison, too weak for the rack, gets Heal when the mana stays at
     or above `strategy.ManaReserve` after it, else a chicken (object 9) lifted from an own Hatchery and dropped on it
     (the hand's drop delivers it to the creature under it, and heals only one that owes food), once per 60 ticks per
     prisoner tile. It runs only when not crowded, a device is free and no enemy is near home.
   - The R73 cap counts convert types strapped on devices; conversions also stop while the gold is under the wage bill
     times six (`RecruitPaydays`).
   - `Feed`: an own creature on an own device whose flower shows it hungry or unhappy (a Mistress torturing herself: no
     health lost, owner 2026-11-18) is lifted to the Hatchery. It leaves the rack only for a call to arms or the Heart's
     alarm (state 135). DKII.EXE skips need anger for the strapped states 130-133
     ([state-category-hooks.md](../research/state-category-hooks.md)), and since ADR-0814 our simulation does too.

   - `Work` leaves hungry, unhappy and angry creatures alone (R75): a convert walking to its Lair to sulk (Treatment
     anger falls 550 a second there) was lifted back into the shared Training Room, where hated company
     (`HatedCompanySystem`) angers mixed alignments on. The simulation matches the owner's play ("creatures did train
     together, became unhappy, but never got to rebellion"); these rebellions were the bot's.
   - `Doors` unlocks an own locked door beside an own Torture Chamber (R76; observation schema 12, `Doors` and
     `PlayerAction.ToggleLock`, the Hand's action 93, offered for own doors in view). Level 6a's two Torture Chamber doors,
     (37,18) and (35,16), are authored locked (lock mode 3), and a locked own door is impassable to the owner's
     creatures under `MoveOptions.Loose` (`MeshRouter.DoorPassable`, mirroring `0x004C8BD0`); converts released on the
     devices reached no Hatchery or Lair, starved and rebelled. Whether the original's converts are equally walled in is
     plausible, not confirmed. A door is toggled once per 40 ticks at most.

   Measured (AI only, with R75 and R76): 6a seeds 1-3 all won (ticks 16775, 18809, 18116), 6-9 hero conversions a run,
   0 rebellions (before: 1-12 a run; both doors unlocked at tick 5); 6b seeds 1-3 none (Ironhelm flees after the third
   torture, step 5), 0 rebellions; Level 5 6 of 6, Level 4 3 of 3, Levels 1-3 27 of 27; `DK2.AI.Tests` 685,
   `DK2.Simulation.Tests` 5680, `DK2.Presentation.Tests` 2977 and `DK2.Behavior.Tests` 693 pass. Two earlier runs shaped
   the gates: without the cap count and the wage gate one seed converted 60 times, went bankrupt (gold 0 by about tick
   16000) and saw 66 rebellions; a nursing draft that healed freely spent the mana of about 345 Thunderbolts and lost
   6a 0 of 3. R74 (a separate Lair and Hatchery for converts) is recorded, not built.
3. **Traps where the parties come (R66, R68).** The trap routine places traps only on own plain corridor floor on a
   route to the Heart; 6a's pre-built dungeon of rooms and open floor gave it no site all game, with 40-70k gold idle.
4. **Collapse the Hero Gates (level text, both variants).** Claim the ring around a Hero Gate in reach to stop its
   waves: a general rule, the gate's ring visible on the map.
5. **6b: torture, find the gate, ambush, kill Ironhelm before he flees.** The third hero tortured starts his 2400 s
   flight timer. Step 9 traces the two conditions that can start his flight sooner.
   6a: attack Ironhelm in the south hall (R20; tried as a playbook and dropped, step 7). 6b, built, from the owner's recorded win
   ([owner strategy](2026-11-18-campaign-bot-owner-strategy-6b.md)):
   - `knowledge/playbooks/level6b.yaml` takes the west neutral rooms, the Portal and the ground before the gate
     (`plan.take`), attacks the hero Guard Room (41,17), then Ironhelm's castle door (33,10) (`plan.then-attack`:
     `PlaybookFile`, `Playbook.ThenAttack`, `PlayerStrategy.AttackThen`; `CampaignPlayer.NextObjective` moves on once the
     player owns the current objective's tile and resets the wave state); Imps 15 to 23, `attack-party` 6,
     `attack-levels` 20.
   - R78, door breach (`CampaignPlayer.Assault`, `BarringDoor`): with a goal (the take target, else the attack objective)
     the party, lowest-level fit fighters first, is dropped on own floor or an own bridge orthogonally beside an enemy
     door nearer the goal, never one within 2 tiles of the attack objective (see step 9 for the flight conditions after a castle approach). Mechanism: `0x00481400`, [door-blocking.md](../research/door-blocking.md)
     section 8, STRONGLY INFERRED. Trap assaults may drop on own bridges too.
   - R75 extended: `Calm` lifts an unhappy or angry creature out of an own Training Room, Library, Guard Room or Workshop
     to its Lair. Capture sends no Imp to a body with a standing enemy within `EngagedTiles` + 1 (was 2).
   - The opt-in road hold in step 11 applies R77 to the castle approach.

   Measured: 6a seeds 1-3 3 of 3 (rebellions 0-2, all from unpaid wages); 6b seeds 1-6 0 of 6 to 2 of 6 across runs
   (0 of 3 before R78); Level 5 6 of 6, Level 4 3 of 3, Levels 1-3 27 of 27; `DK2.AI.Tests` 688, `DK2.Behavior.Tests` 702
   (5 skipped), `DK2.Presentation.Tests` 2969 pass; `DK2.Simulation.Tests` 5720 with one failure that comes from master
   (`SimulationSystemsOrderTests.TheDefaultSystemsRunInTheirDeclaredOrder`).
6. **What the player is told (owner, 2026-11-18).** Built: observation schema 11 adds `Briefing` (`PlayerBriefing`: title, land
   as the briefing's tagline, main objective, sub-objectives with blank ones dropped; from `LEVELnn_BRIEFING.str` through
   `CampaignBriefingLoader`) and `Speeches` (each scripted Mentor line spoken to the player: tick, line, text). A line is a
   Speech request's value minus one, as `ScriptedViewDirector`'s subtitles read it, its text from `LevelSubtitles` of the
   level's `TextTableId`; `MentorSpeech` sounds and other players' speeches are not heard; lines play in full, one after
   another (owner, 2026-11-18: a later line does not cut an earlier one off). `ScenarioRunner.Brief` sets them for a campaign level (a scenario map has none) and
   `PlayerRunCoordinator.Hear` reads the tick's events before each `AfterTick`. `CampaignPlayer.Listen` logs the briefing once
   and each new line as a "listen" thought in `player-thinking.tsv`; nothing acts on it yet, rules and playbooks will cite
   the lines they rest on. Level 6a seed 1 logs "Besieged (Sweetwater)", its objectives and lines 13 (tick 0), 22 (270) and
   9 (384), matching LEVEL6A.str. Observation only, no simulation hash change; `DK2.AI.Tests` 684, `DK2.Simulation.Tests`
   5680 and `DK2.Behavior.Tests` 688 pass.
7. **Door breaker by possession (R35, R78; this player's design, not the owner's).** Built: `CampaignPlayer.Possess`, between
   `bank` and `assault` in the routine order, behind `strategy.possess-doors` (0-1, default 0; `level6b.yaml` sets 1).
   - Trigger: an enemy door `Assault` sent a party at still stands 60 ticks later. The strongest fit fighter (five petals
     or more, in no fight) within 2 tiles of the door is possessed with Possession (spell 2); the observation names no
     creature from one decision to the next, so it need not be one the party lifted. Not cast with the hand holding
     something, an enemy near home, enemies in view near the door, or mana that would fall below `ManaReserve`.
   - While possessed, `Possessed` does only this: waits out the fly-in, steers to the own tile orthogonally beside the
     door, strikes it (`PossessedAttack`, re-sent at most every 8 ticks), and leaves when the door is gone, health is
     under half, an enemy comes near home or the door, or after 240 ticks.
   - Why off by default: on Level 6a it changed the order the doors fell, and seeds 1 and 3 won near tick 19,000 instead
     of 10,000. Without the near-door enemy check, seed 2 lost 18 creatures after a possessed Troll broke two doors with
     heroes behind them.
   - Known gaps, left: a failed cast uses up that door's chance for 400 ticks; `Stalled` is skipped while possessed;
     nothing checks that the possessed creature is the planned one.
   - Dropped: a Level 6a playbook attacking Ironhelm's south hall (34,62). The bot dug toward the hall instead of mining
     gold, the treasury ran dry, and the runs had 9-11 rebellions with seed 2 never winning. Not in the tree.

   Measured: 6a seeds 1-3 with the switch off match the runs before it exactly (won at ticks 10037, 10669 and 12144, 0
   rebellions); Levels 1-5 all 39 runs pass; 6b seeds 1-6 0 of 6 before the review fixes and 1 of 6 after them (seed 4 won
   at tick 18746; seed 3 held its Heart to the 57,600-tick limit), one possession a seed, each breaking its door, mostly
   the hero outpost door (57,53); one win in six is too few to credit the routine; `DK2.AI.Tests` 691 pass, `DK2.Behavior.Tests` 712 (5 skipped;
   run before the last fixes, which touch the AI only).
8. **6b: keep up with the owner's economy and reach the west (R79; door-army and hold-home are this player's tuning).**
   Built. Method: the bot's Level 6b runs against the owner's recorded win
   ([owner strategy](2026-11-18-campaign-bot-owner-strategy-6b.md)), per tick, Imps, fighters and creatures lost from each
   run's `player-metrics.tsv` and the capture's timeline. The owner had 15 Imps and 17 fighters by tick 4,000 and 23 and
   35 by tick 10,000; the bot fell from 8 fighters to 1-6 by tick 4,000, losing 5-12 creatures. Three causes:
   - Door assaults with a small army: its parties went at the hero outpost doors (around (57,53)) from tick ~1,500 with
     7-8 fighters and died there; the owner left the outpost until about tick 5,000. `PlayerStrategy.DoorArmy`
     (`strategy.door-army`, default 0 = no wait): no door assault until that many non-workers; trap assaults are
     unaffected. `level6b.yaml` sets 15.
   - Answering every enemy near the claimed land: parties of 4 dropped on the outpost doorstep against level-5 heroes.
     `FightMode` is now a playbook knob (`strategy.fight-mode`: 0 Engage, 1 HoldHome, 2 Off); `level6b.yaml` sets 1 with
     `strategy.home-guard-tiles` 14.
   - Never reaching the neutral Trolls in the west: a hero Wooden Door at (29,79), at the west end of the hero bridge on
     row 79, is unseen until a creature stands there, and a second is at (24,79); Imps claim no door tile
     ([0x0046AB50](../research/functions/0046AB50.md); a read-only check found ours matches). The owner did it by hand
     (R79). `CampaignPlayer.Reach` does the same, only for a place the playbook names (`plan.take`): the three
     lowest-level fit fighters at an enemy door on the way, whatever `door-army` says, else an Imp dropped on the bridge
     end or corridor tile nearest the place. Its first version also acted on rooms taken by type (`TakeRooms`) and slowed
     Level 6a seeds to 13,000-35,000 ticks with 17 rebellions on one seed.

   Also recorded: the owner's answer on his two possessions (the Goblin "to form a party and destroy a sentry trap", the
   Skeleton "possibly the same"), in the owner-strategy note and `level6b.yaml`'s `possess-doors` source.

   Measured (deterministic): 6b seeds 1-10 won 0-1 of 10 before this step, 1 with door-army and hold-home, 3 with `Reach`
   before the playbook-only gate, 2 and then 1 of 10 in the final runs after the review fixes: noise at 10 seeds. Against
   the owner: Imps match (13-15 by tick 4,000); fighters stay at 7-14 instead of falling to 1-6, and peak at about 14 (his
   35); the door party goes at ticks ~1,950-2,980 (his 1,995). 6a seeds 1-3 unchanged (10037, 10669 and 12144 ticks, 0
   rebellions), Level 5 6 of 6; Levels 1-4 have no `plan.take`, so `Reach` cannot fire there (30 of 30 with the ungated
   version); `DK2.AI.Tests` 697 pass. Left from review: the edge scan and `TakeTarget` search cost; the hand's note for a
   reach Imp reads "for the body there"; no "fighters already at the door" check after the 400-tick retry; the drop skips
   `BarringDoor`'s objective-door exclusion (no 6b door is affected).
   The Portal was reached late (ticks ~4,000-11,500, the owner ~7,000), and losses rose after tick 7,000.


9. **Reserve wages and assemble the attack party (Level 6 follow-up, step 1).** In the 6b baseline
   (76cbd817e), seed 10 spent 4,015 gold on wages and at least 2,100 on training between t2400 and t4800,
   with no mining or delivery. At t4800 it had 1 stored gold against 4,145 billed. Seed 5 had 2,262 against
   4,645 billed at t4800 and subsequently lost four fighters to Pay defections. The bot protects the next
   wage bill when purchasing traps and optional rooms, shares discretionary spending across a decision,
   pauses training while reserves are short, and gives visible reachable gold priority when the budget is short.
   Reachable Treasury stock remains a separate problem from total stored gold. Across seeds 1-10 through
   t10000 or an earlier finish, missed wage events fell from 18 to 5, empty-Treasury attempts from 53 to 2,
   and Pay mood events from 68 to 10. Pay defections fell from 18 to 2 and fighter levels lost to them
   from 65 to 8. Fighter levels lost in combat rose from 88 to 142.

   The wage-only candidate exposed a launch error. In seed 5 the bot judged the fit army ready at t5529
   and sent one Skeleton at t5533. Ironhelm escaped at t5785. Disabling either the pause on training or the
   extra gold-seam priority removed that early escape in seed 5. Both experiments still lost seeds 1 and 6
   sooner than baseline and each won only one seed overall.

   Readiness now uses the count and levels of the free fighters the bot plans to lift. A fearless vanguard
   must qualify on its own or the bot selects a mixed group. The first wave always needs the configured
   party size, including when gold is short. A follow-up objective gathers the full fit, free group and
   releases it onto one tile in consecutive ticks within the action limit. It confirms launch after the
   hand drains and clears the attack state if defence takes over.

   **STRONGLY INFERRED for the original from shipped level data. CONFIRMED in the remake.** In `Level6bThings.kld`, Ironhelm (creature type 29)
   has root 88. Tag 214 labels action records in the trigger file. In `Level6bTriggers.kld`, condition 114
   handles the Attacked event and action 65366
   sets the destination to AP29. `CombatTargetRules` dispatches that event when a fight first acquires him
   as a target. Condition 91 also sends him to AP29 when flag 1 is set. AP21, the castle rectangle
   (16,6)-(32,14), sets that flag when a keeper creature is present. The fallback sets the same flag
   2,400 game seconds (9,600 simulation ticks) after the third torture event starts timer 4. At AP29
   (54,10)-(55,11), condition 92 sets flag 3 when Ironhelm arrives. Action 65353 then removes him as the
   escape resolves.

   Paired Level 6b runs use seeds 1-10, the unchanged playbook and the 57,600-tick cutoff. The candidate
   wins seed 6 at t8680 and seed 9 at t6295. The baseline won seeds 8 and 9. Seed 7 hits the same cutoff
   in both runs. The table records the earlier defeats. Release ticks are the first castle wave,
   and engagement is the first recorded
   hostile acquisition of Ironhelm by a keeper creature.

   | Seed | First castle wave | First AP29 order | First engagement | Candidate escape | Baseline escape or win |
   | --- | --- | ---: | ---: | ---: | --- |
   | 1 | 8 at t7389-7390 | 8141 | 8151 | 8312 | escape t13332 |
   | 2 | 12 at t7789-7791 | 8824 | 8840 | 9113 | escape t12784 |
   | 3 | 7 at t9825-9826 | 10021 | 9990 | 10225 | escape t17903 |
   | 4 | 8 at t6445-6446 | 7359 | 7496 | 7569 | escape t16697 |
   | 5 | 7 at t5617-5618 | 6971 | 7016 | 7160 | escape t13551 |
   | 8 | 7 at t7473-7474 | 7928 | 7959 | 8188 | win t13314 |
   | 10 | 7 at t10437-10438 | 11732 | 11795 | 12026 | escape t16007 |

   Seeds 1-5 had earlier flight after the castle advance. Their baseline AP29 orders were each 9,603
   ticks after the third strap. Seed 8 had no baseline AP29 order. Seed 10 already had an early flight
   path and its AP29 order moved from t15748 to t11732. **HYPOTHESIS.** Orders before first engagement
   are consistent with AP21. Seed 3's order is consistent with either fast path. The logs do not isolate
   the condition that first fired.

   The Level 6a gate uses the current branch baseline. Seeds 1 and 3 win at t10833 and t15740.
   Seed 2 hits the cutoff with ten defections (eight Pay, two Hunger). The candidate wins at t18497,
   t16754 and t17317 with zero rebellions. The gate was taken as no worse: one more win and no rebellions,
   against slower wins on seeds 1 and 3 (the reviewing agent's judgement, not the owner's). Levels 1-3 win 27 of 27, Level 4 wins 3 of 3, and Level 5 wins 6 of 6.
   The Release build has zero warnings and errors. The AI suite passes 710 tests, Behavior passes 712
   (five skipped), Simulation passes 5,822, and Presentation passes 3,392.


10. **Pursue Ironhelm after the castle push (Level 6 follow-up, step 3).** **CONFIRMED in the native capture.** The
    [owner's Level 6b capture and commands](2026-11-18-campaign-bot-owner-strategy-6b.md) show the third torture
    at t1872 and timer 4 stamped t1871. At t10621 an Imp crossed into AP21 at (32,10) as flag 1 rose.
    Ironhelm received the AP29 order at t10622, crossed the castle doorway at t10769, and died on the bridge
    at (35,10) at t10868. A Reaper, a converted Knight, and two Dark Elves were nearby on the last live tick.
    The owner held the road to the Hero Gate with ten Skeletons in the Guard Room and six traps at x40.
    **STRONGLY INFERRED** from that capture and the shipped triggers in step 9. AP21 entry caused the
    flight, with the fallback timer due at about t11471. The capture records the flag and job change.

    The 24130d7b8 baseline already owned (44,11) when Ironhelm received the order on each seed that reached
    the castle. AP21 entry on six seeds and combat acquisition on three are inferred from the paired traces. Seed 7
    never reached the fight, and none of the nine orders matched the torture timer. The first castle wave
    dropped at (34,10) or (35,10) with the ordinary 400-tick reinforcement cooldown. The owner had fighters
    on the road before the pursuit.

    The playbook opts in with `strategy.follow-up-pursuit: 29`. During a follow-up attack the bot uses the
    visible hostile creature of that type when a legal landing on owned ground is within two tiles. Pursuit has a
    24-tick cooldown and preserves the response to a home threat. Before releasing a held wave the bot
    rechecks the visible escort against the strength gathered for the drop. It lands the assembled wave at
    one tile across consecutive ticks. With no eligible pursuit target, it follows the ordinary objective.

    **CONFIRMED in the remake.** Level 6b seeds 1-10 improved from two wins (6 and 9) to three (3, 6 and 9).
    AP29 assignment ticks and inferred causes, and the first castle waves, match the baseline on all seeds.
    Seed 3 went from escape at t10225 to a kill at (35,10) at t10107. The bot began lifting seven reserves
    at t9994 and landed them at (34,9) from t10002. Seed 9 killed at (38,10) at t5733, down from t6295.
    Seed 2 escaped later (t9113 to t9524), and castle fighter deaths rose from three to seven. The other
    outcomes and ticks match the baseline, including the 57,600-tick cutoff on seed 7.

    The Release build was clean. Four attack regressions failed before their respective fixes and passed with
    them. AI passed 714 tests, Behavior passed 712 (five skipped), Simulation passed 5,822, and Presentation
    passed 3,392. Level 6a retained three wins at t18497, t16754 and t17317 with zero rebellions.
    Level 5 retained 6/6, Level 4 retained 3/3, and Levels 1-3 retained 27/27.

11. **Hold the road to the Hero Gate before attacking the castle (Level 6 follow-up, step 3b).**
    **CONFIRMED in the native capture and command journal.** The owner built the Guard Room at
    (44..47,9..12) at t9862 and dropped 11 Skeletons there at t9886-9893. The six traps at x40,
    y8..13 covered the road. This was in place before the Imp entered the castle and Ironhelm fled
    (step 10).

    The 6b playbook uses its last `take` tile (44,11) as the post. The bot keeps fit fighters on
    that ground, waits up to 400 ticks for funds after the wage reserve, and can post on owned
    floor if the Guard Room cannot be built. It clears and blocks castle-side marks and holds
    castle-side drops, bridge commands and pursuit until the post is ready. It checks staffing
    until it observes the first castle drop take a creature out of the Hand. The attack then stays
    open while creatures at the post can still move on their own. The first-wave and pursuit policy follows
    step 10. `strategy.road-hold-party: 2` and `strategy.max-traps: 10` are this player's tuning
    on seeds 1-10. The latter preserves the eight ordinary trap slots and reserves two for the road.

    **CONFIRMED in the remake.** The fresh `f64c55350` baseline reproduced step 10. Every seed
    with an AP29 order first reported a ready post with a Guard Room, two fit fighters, and
    trap blueprints. At the order, six seeds had at least one built road trap, five had two or
    more guards, three had one, and seed 4 had none. The command journal contained no castle-side
    marks, drops or bridge commands before first readiness. Five orders match entry from
    (33,10) to (32,10) in the paired traces, and four match combat acquisition (inferred
    from the traces and the script in step 9). One entering creature was an Imp, in seed 10
    after readiness. No order matched the fallback timer.


    | Seed | First ready tick (guard levels) | AP29 tick | Baseline ? candidate | Castle fighter deaths |
    |---|---|---|---|---|
    | 1 | 7233 (3, 2) | 10095 | Escape 8312 ? 10497 | 0 ? 4 |
    | 2 | 7797 (5, 2) | 8914 | Escape 9524 ? win 9569 | 7 ? 3 |
    | 3 | 9225 (4, 4) | 9965 | Win 10107 ? 10034 | 0 ? 0 |
    | 4 | 6197 (6, 2) | 12225 | Escape 7569 ? win 12266 | 0 ? 0 |
    | 5 | 5581 (4, 1) | 7869 | Escape 7160 ? 8229 | 0 ? 4 |
    | 6 | 8289 (1, 3) | 9466 | Win 8680 ? escape 9854 | 0 ? 1 |
    | 7 | ? | ? | Limit 57600, identical hashes | 0 ? 0 |
    | 8 | 7249 (4, 1) | 8036 | Escape 8188 ? 8669 | 3 ? 2 |
    | 9 | 5313 (5, 5) | 6403 | Win 5733 ? 6515 | 1 ? 1 |
    | 10 | 10093 (5, 5) | 10671 | Escape 12026 ? 11132 | 2 ? 3 |

    Wins rose from three to four. Seed 6's first castle wave fell from nine fighters and 30
    levels to seven fighters and 25 levels. One guard was at the post at AP29. The weaker
    wave and depleted post coincided with the escape. Their individual contributions are
    unknown. In seed 10 the Imp crossed after readiness and the AP29 order came 1,059 ticks
    earlier than baseline, with three guards present and two traps still blueprints.

    The Release build had zero warnings or errors. Nine focused tests failed before their
    respective fixes and passed afterward. AI passed 723 tests, Behavior passed 712 (five
    skipped), Simulation passed 5,822, and Presentation passed 3,392. Level 6a retained
    three wins at t18497, t16754 and t17317 with zero rebellions. Level 5 retained 6/6,
    Level 4 retained 3/3, and Levels 1-3 retained 27/27.

12. **Follow the visible route to the western Portal (Level 6 follow-up, step 2).**
    **CONFIRMED in the native capture and command journal.** The owner held the Troll-room
    waypoint by t3180, cleared doors at (7,51) and (5,46) around t6118-6361, and tagged across
    the last bend at t6639-6650. All nine Portal tiles became his at t6881, the first recruit
    arrived at t6981, and ten had arrived by t10000.
    [Owner's Level 6b capture and commands](2026-11-18-campaign-bot-owner-strategy-6b.md#evidence)

    **CONFIRMED in the remake.** A fresh baseline at `64fea4307` matched the step 11 game hashes
    for all ten seeds. A second pass recorded where `Reach`, `Dig` and `Bridge` declined and
    produced the same hashes. The Portal centre was still under fog at every stop. The leading
    stalls in the decision journal were:

    | Seed | First Portal evaluation | Observed western stalls |
    |---|---|---|
    | 1 | 5189 | No forward step at (10,60) and later (13,38), home threat, full dig budget |
    | 2 | 6041 | Solid ahead at (9,63), Imp already near, Imp retry, full dig budget |
    | 3 | 3485 | Solid ahead at (9,64) and (9,63), home threat, full dig budget |
    | 4 | 3057 | Solid ahead or threat near the edge at (7,42) |
    | 5 | 4529 | Solid ahead or threat near the edge around (9,62), ordinary marking continued |
    | 6 | 6173 | Solid ahead or threat near the edge at (7,42), full dig budget |
    | 7 | 4105 | No forward step at (7,59) and (2,58), home threat, no frontier to tag at t10453 |
    | 8 | 5593 | Solid ahead, local threat or Imp already near (10,60), full dig budget |
    | 9 | 4313 | Solid ahead or threat near the edge at (9,62), won at t6515 |
    | 10 | 8705 | Solid ahead at (8,59) and (9,63), Imp already near (21,40) in the last Reach note |

    The ordinary bridge gate delayed bridging while dig marks or diggable frontier remained.
    Only the attack objective had a priority override. **STRONGLY INFERRED for the bot.**
    Together with nearest-edge selection and the mark limit, that explains the repeated
    stalls. The journal establishes individual refusals. The effect of altering each
    limit on its own was unmeasured.

    `strategy.route-take: 2` selects the second `plan.take` entry (7,36). The bot plans over its
    observed map and surveys from owned ground that can reveal more of the way when no
    usable route is visible. It revalidates the next action and assigns three fit fighters
    to a visible blocking door. An Imp can work already-tagged rock or be dropped on
    connected, visible, neutral dry ground without a room to extend the claim. A bridge on
    the route can proceed while unrelated dig marks remain. If the tag budget is full
    and two actions fit, the bot can exchange one distant ordinary tag for a route tag.
    It preserves gold, planned room and route work.

    **CONFIRMED in the remake.** The new route revealed, claimed and recruited from the
    western Portal in two seeds. Both used three-fighter parties at the observed (7,51)
    door. The sight tick comes from the bot's decision journal. The claim and recruit
    ticks come from simulation events.

    | Seed | First sight | Claim | First recruit | Recruits by t10000 | Recruits at stop | First ready road hold |
    |---|---|---|---|---|---|---|
    | 6 | 10941 | 11005 | 11104 | 0 | 11 | 7437 |
    | 10 | 13337 | 13412 | 13511 | 0 | 9 | 10497 |

    Across seeds 1-10 the baseline won 2, 3, 4 and 9. The new route won 1, 2, 3, 5 and 10
    at t11308, t11766, t8774, t8016 and t15369. Seeds 4, 6, 8 and 9 lost at t15313,
    t13806, t9053 and t11344.
    Seed 7 reached t57600 in both sets. Four of the five candidate wins had no Portal
    recruits. Seeds 6 and 10 had 10 and 7 fighters at the last metric sample before
    their first road holds and 17 and 18 at their last samples, respectively. Both holds
    preceded the first Portal recruit. The western timing remains open against the
    owner's t6881 claim and ten recruits by t10000.

    The three-guard experiment kept the same route and changed only the required road party
    from two to three. It won seeds 2, 3, 8 and 9 at t12696, t13127, t12284 and t10681.
    Compared with the two-guard route, seeds 8 and 9 became wins and seeds 1, 5 and 10
    became losses. Seed 7 reached t57600 with the same game hashes as the two-guard
    route. All Portal recruits came after t10000 and first road readiness.
    The Level 6b playbook keeps two guards.

    | Seed | First sight with three guards | Claim | First recruit | Recruits at stop |
    |---|---|---|---|---|
    | 6 | 10165 | 12300 | 12399 | 7 |
    | 8 | 10157 | 10226 | 10325 | 10 |
    | 10 | 17861 | 18035 | 18134 | 5 |

    The Release build had zero warnings or errors. Sixteen focused tests failed before the
    respective fixes and passed afterward. AI passed 739 tests, Behavior passed 712 (five
    skipped), Simulation passed 5,822 and Presentation passed 3,392. Level 6a retained
    three wins at t18497, t16754 and t17317 with zero rebellions. Level 5 retained 6/6,
    Level 4 retained 3/3, and Levels 1-3 retained 27/27.

13. **Read visible passage hints and scout with Imps (Level 6 follow-up, step 2b).** On
    2026-11-27 the owner described looking for a single diggable tile between impenetrable
    walls, and dropping Imps on dirt to see farther. **CONFIRMED in the native capture.**
    The seam at (9,64) first became explored at t3112. The owner dropped an Imp on his
    ground at (9,65) beside it at t4471, and owned the two opened tiles by t4682. The
    Portal centre and southwest tile first became explored at t5806. He took all nine
    tiles at t6881 and recruited the first creature at t6981, with ten by t10000.
    [Owner's Level 6b capture and commands](2026-11-18-campaign-bot-owner-strategy-6b.md#evidence)

    Matching pickups and drops to each captured creature accounted for eight Imp drops
    on neutral, roomless Dirt Path through t7000. The last column counts newly explored
    tiles within eight tiles by 200 ticks after the drop. Other simultaneous exploration
    can contribute to that count.

    | Tick | Landing | Adjacent impenetrable rock | Newly explored |
    |---|---|---|---|
    | 995 | (46,75) | None | 124 |
    | 1140 | (52,82) | None | 2 |
    | 2273 | (28,79) | None | 23 |
    | 2555 | (16,74) | None | 73 |
    | 2562 | (20,75) | West and north | 52 |
    | 4927 | (29,59) | West and south | 47 |
    | 4937 | (26,58) | None | 41 |
    | 4951 | (33,60) | South | 11 |

    **STRONGLY INFERRED from DKII.EXE and shipped terrain.** In the overview, the explored
    bit admits terrain, and a scan alone does so for reveal-through-fog terrain. Impenetrable
    rock has that flag and ordinary diggable Rock and Dirt Path lack it. The Hand rejects
    solid terrain and doors, and a worker can land on eligible own or neutral dry floor.
    The owner's outside drops used the open Dirt Path. [Overview classifier](../research/functions/00451C90.md),
    [Hand landing check](../research/functions/00450910.md), [Fog sources](../research/fog-reveal-sources.md)

    **CONFIRMED in the remake.** The player's view distinguishes known diggable and known
    impenetrable terrain. R6b uses those observed flags to prefer a visible non-gold opening
    between two impenetrable walls when ground beyond can open farther. The scout marks the
    seam within the dig cap and wage reserve, then lands beside it. R6's frontier drop uses
    a safe known landing that can expose ground ahead of a named objective. The scout keeps
    two workers at home and requires at least three overall. The bot checks threats, trap
    reach, and landing eligibility again before release, recalls a threatened Imp when
    pickup is offered, and otherwise recalls it after 32 ticks. It returns the Imp to safe
    owned ground. Both `strategy.read-map-hints` and `strategy.frontier-scouting` default to on.

    The fresh `b4f463dfb` baseline repeated step 12. The accepted revision won six seeds
    (1, 2, 4, 5, 6 and 10), up from five (1, 2, 3, 5 and 10), and seed 7 went from the
    tick limit to a defeat at t10815. The Portal was visible but unclaimed in seed 3 at
    t12989. The table gives all claimed instances. There were zero recruits by t10000 and
    before first road readiness in either revision.

    | Revision and seed | First sight | Claim | First recruit | Total recruits |
    |---|---|---|---|---|
    | Baseline 6 | 10941 | 11005 | 11104 | 11 |
    | Baseline 10 | 13337 | 13412 | 13511 | 9 |
    | Accepted 4 | 11409 | 11482 | 11581 | 12 |
    | Accepted 5 | 12237 | 12516 | 12615 | 6 |

    The log records 28 seam landings, 13 new frontier landings, and 113 route surveys.
    No identified scout died in the first 32 ticks or before an earlier pickup.
    The baseline had 94 route surveys and zero deaths in the same window. A stricter seam
    test with Imps left at the frontier claimed the Portal in seed 10 at t8893 and recruited
    seven by t10000. It won four seeds against the baseline's five. The accepted scouting
    policy improved overall wins, and the owner's Portal timing still stands as the target.

    Three guards won seeds 1, 2, 5, 6 and 9. Compared with two guards, it lost 4 and 10
    and gained 9. It recruited only in seed 4 (claim t10831, first arrival t10930, seven
    total). No recruits arrived before first road readiness at either party size, and
    the playbook keeps two guards.

    The Release build finished with zero warnings and errors. Two scouting regressions
    failed against baseline and three tightening cases failed before their corrections.
    All 13 focused tests passed in the accepted revision. AI passed 743, Behavior passed
    712 (five skipped), Simulation passed 5,822, and Presentation passed 3,392. Level 6a
    won all three at t18497, t21885 and t17317 with zero rebellions or defections.
    Seed 2 took 5,131 ticks longer than baseline.
    Level 5 retained 6/6, Level 4 retained 3/3, and Levels 1-3 retained 27/27.

14. **Stop repeating western surveys until the observed fog changes (Level 6 follow-up, step 2c).**
    **CONFIRMED in the native capture and command journal.** A t2500 owned path along row 80
    already went around the still-intact (24,79) door. The first neutral Trolls joined after
    the (16,74) Imp drop at t2555, and (15,73) became the owner's at t3180. He tagged the seam
    at t3926 and dropped an Imp beside it at t4471. He also used the eastern approach, through
    the (35,60) door at t4623 and the Wooden Bridge at (36,60) at t4735. He dropped Imps
    on neutral (29,59), (26,58) and (33,60) at t4927-4951. The (36,49) door fell at t5044.
    He owned (25,50) at t5602 and dropped an Imp there at t5630. Later the (7,51) and (5,46)
    doors fell at t6172 and t6361. He tagged around the last bend at t6639-6650 and created
    five Imps nearby at t6761-6769. [Owner's Level 6b capture and commands](2026-11-18-campaign-bot-owner-strategy-6b.md#evidence)

    The native timeline samples the westernmost and nearest-to-Portal owned tiles, healthy Imp
    positions, gold and explored landmarks every 250 ticks at t1500-7000. At t6000 the owner held
    (1,79) furthest west and (13,38) closest to the Portal, with 14 of 15 Imps in the west and
    61,239 in the native displayed gold field. The remake journals give dated Imp job
    targets, claim event anchors and sampled totals. Exact tile ownership, live Imp positions and
    fog are **UNKNOWN** from those journals. At t6000 the latest closest western claim was
    (7,59) or (2,58) in all ten baseline and retry seeds. The preceding 250 ticks gave zero
    or one western last-job target in each case. Baseline totals were 10-15 Imps. Eight
    baseline seeds had 4,646-11,134 gold and two were at zero.

    **CONFIRMED in the remake journals.** The fresh baseline at `4ece0a8d6` reproduced step 13.
    Each cell shows baseline → retry, or one value for a match. A dash means no matching event
    by stop. The two door ticks are disappearance at (29,79) and (24,79). They are landmarks
    because worker drops and owned paths can bypass a door that is still present.

    | Run | Bridge (30,79) owned | Row 79 doors | Troll tile (15,73) | Seam (9,64) | Spur (10,59) | North (13,38) |
    |---|---|---|---|---|---|---|
    | Owner | 1597 | 2036/2798 | 3180 | 4549 | 4622 | 5833 |
    | 1 | 1225 | 1563/1749 | 3124 | 2669 | 3342 | — |
    | 2 | 1680 | 1967/2155 | 4098 | 3953 | 4189 | — |
    | 3 | 1691 | 2040/— → 2040/13443 | 4330 | 3794 | 4436 | 12329 → 10805 |
    | 4 | 1375 | 1767/12663 → 1767/— | 3339 | 2897 | 3428 | 8709 → 11465 |
    | 5 | 2188 | 2476/2701 | 3719 | 3512 | 3797 | 10961 → 11326 |
    | 6 | 1530 | 1944/2205 | 3632 | 3632 | 3725 | — |
    | 7 | 1384 | 1701/— | 3712 | 3259 | 3780 | — |
    | 8 | 1611 | 1879/2076 | 3237 | 3188 | 3415 | — |
    | 9 | 1326 | 1656/1871 | 3349 | 3244 | 3532 | — → 11377 |
    | 10 | 1417 | 1683/6528 → 1683/— | 4137 | 3989 | 4283 | — → 10535 |

    Seed 2 also built a separate western bridge at t7569 in the retry. The Troll, seam and spur
    ticks were the same in every pair. The north tile appeared in three baseline claim records
    and five retry records.

    | Run | Portal sight/claim/first recruit | Recruits by t10000 | Outcome |
    |---|---|---|---|
    | Owner | 5806/6881/6981 | 10 | Win |
    | 1 | —/—/— | 0 | Win 11412 → Loss 11751 |
    | 2 | —/—/— | 0 | Win 8629 → Win 8823 |
    | 3 | 12989/—/— → 11593/11666/11765 | 0 | Loss 13915 → Loss 13655 |
    | 4 | 11409/11482/11581 → —/—/— | 0 | Win 14995 → Win 17648 |
    | 5 | 12237/12516/12615 → 11721/—/— | 0 | Win 13258 → Loss 13822 |
    | 6 | —/—/— | 0 | Win 8861 → Win 9350 |
    | 7 | —/—/— | 0 | Loss 10815 → Win 14713 |
    | 8 | —/—/— | 0 | Loss 8812 → Win 8988 |
    | 9 | —/—/— → 14133/14204/14303 | 0 | Loss 9919 → Win 16903 |
    | 10 | —/—/— | 0 | Win 9204 → Win 14232 |

    The Troll tile was the first target more than 500 ticks late in seeds 2, 3, 7 and 10,
    by 918, 1,150, 532 and 957 ticks. The journal reported solid forward ground against
    (19,70) at t3229, (18,77) at t3425, (17,70) at t3181 and (18,69) at t3725, respectively.
    Seed 5 first trailed at the owned bridge landmark, by 591 ticks, and later at the Troll
    tile, by 539. Its `Bridge` routine waited for outstanding dig marks at t2061 and t2165
    (lines 549 and 596), then sent a bridge toward the attack at (58,53) at t2181 (line 603).
    Those competing bridge decisions are **CONFIRMED**. Their contribution to the western
    delay is a **HYPOTHESIS**. All ten claimed the spur before the owner. The persistent north gap
    affected all ten. Baseline seeds 3, 4 and 5 claimed (13,38) 6,496, 2,876 and 5,128
    ticks after the owner. Seven seeds have no matching claim event.

    In the northern window, seed 1 surveyed (5,76) at t5705 and waited at t5713. Seed 4
    surveyed (3,74) at t5845 and waited at t5853. Seed 6 checked a liquid edge toward (44,11)
    at t6165, then surveyed (6,75) at t6337 and waited at t6345. Seed 8 surveyed (5,76) at
    t5833 and waited at t5841. Seed 9 surveyed (2,58) at t6269 and waited at t6277.
    Those five seeds already met the Troll benchmark within 500 ticks. Combat, home
    defence, the bank and mining sometimes overlapped with survey decisions. Their separate
    tick costs are **UNKNOWN**.

    **STRONGLY INFERRED from the bot code and journals.** Unchanged southern survey landings
    became eligible again after 1,200 ticks. Seed 1 ordered the same landing and target
    ((6,77) toward (5,76)) at t4505, t5705, t6905 and t8105. The journals record the repeated
    order and do not record the private fog count. The temporary Troll gap affected five
    seeds, and seed 5 first fell behind at the bridge. All recovered by the spur, so the
    repeated surveys were the change tested.

    **CONFIRMED in the remake.** The first alternative-planning-only variant reproduced
    SHA-256 hashes for all 30 baseline journals. The accepted retry also registers a survey
    only after the Hand count confirms release at its intended landing. An unchanged local
    fog count no longer makes a previously surveyed landing eligible again when time passes.
    Planning checks placement eligibility before choosing a route with a fogged next step.
    Between t4500 and t9000, orders fell from 57 to 20, repeated landing-target pairs from
    29 to one, and repetitions appeared in one seed instead of all ten.

    The retry won seven seeds against six. Seeds 7, 8 and 9 became wins and seeds 1 and 5
    became losses. All ten reached two-person road readiness in both runs. Portal sights
    remained three and claims remained two. Relative to their own baseline, seeds 3 and 5
    saw the Portal 1,396 and 516 ticks earlier. The earliest sight across all seeds was
    184 ticks later. Retry seed 3 recruited nine and seed 9 recruited 11, all after
    t10000. Seed 3's first recruit came 308 ticks after the first road hold. Seed 9's
    came 1,875 ticks before it. The owner's Portal timing remains open.

    The Release build had zero warnings and errors. Two focused regressions failed before
    the retry change. Restoring lift-time survey bookkeeping reproduced the failure with
    the final t125 fallback fixture. All seven focused cases passed with the accepted retry.
    AI passed 745 tests, Behavior passed 712 (five skipped), Simulation passed 5,822,
    Presentation passed 3,392, and Tools passed 241. Level 6a won all three without rebellions
    or defections.
    Level 5 retained 6/6, Level 4 retained 3/3, and Levels 1-3 retained 27/27.

15. **Route through the eastern approach to the Portal (Level 6 follow-up, step 2d).**
    **CONFIRMED in the native capture and command journal.** After claiming the southern
    spur at t4622, the owner worked east and north. The door at (35,60) fell at t4623,
    the bridge at (36,60) was his at t4735, and the door at (36,49) fell at t5044. He
    scouted from neutral Dirt Path at t4927 and t4937 and owned the (36,49) tile at
    t5309. See step 14 for the rest of the original route.
    [Owner's Level 6b capture and commands](2026-11-18-campaign-bot-owner-strategy-6b.md#evidence)

    **CONFIRMED in remake source and observation traces.** The fresh base at `711b56970`
    (simulation hash 538) won seven seeds. The instrumented replay reproduced all ten
    baseline action prefixes through t5000. Across 314 replans at t4500-5000, every
    observation showed the (35,60) hero door and water at (36,60). The route's search box
    from (15,73) to (7,36), including its 12-tile margin, ended at x27. It excluded both
    eastern landmarks before fitting a door party, checking bridge funds, or scoring a
    path. The (36,49) door, (25,50) and (13,38) were unknown to the bot. There was no
    second eligible candidate on any replan. Of the 314 replans, 308 found no usable
    option and six chose a western survey. The hash-537 probe gave the same early result.
    The samples count Imps at x37 or farther west and y33 or farther south as western.

    | Seed | Own Imps / in west at first sample | Survey at t4500-5000 and its score |
    |---|---|---|
    | 1 | 14/4 | t4505 (6,77) toward (5,76), 82 |
    | 2 | 15/3 | t4501 (3,59) toward (2,58), 52 |
    | 3 | 15/3 | t4633 and t4761 (3,59) toward (2,58), 51 and 52 |
    | 4 | 13/3 | t4533 (4,75) toward (3,74), 82 |
    | 5 | 13/1 | None |
    | 6 | 15/4 | None |
    | 7 | 15/3 | t4745 (5,77) toward (4,76), 84 |
    | 8 | 14/0 | None |
    | 9 | 15/1 | None |
    | 10 | 15/2 | None |

    The route can already use three fit fighters against a visible blocking door, build
    an offered bridge within the wage reserve, and drop an Imp along a visible neutral
    dry path. Those decisions require a selected, eligible route. The general assault
    uses the 15-fighter door threshold. Its eligibility at the eastern doors and the
    affordability of the exact (36,60) span in that window remain **UNKNOWN**. Each
    `route-plan` thought records the current goal and origin, the best two distinct first-step
    path candidates and their costs when available, or the two best lateral survey
    candidates with their own scores. It also logs own Imp positions and the row-major
    `IsKnown` bitmap from the player observation, including known terrain visible through fog.

    The playbook adds (36,49) from the owner's recorded route. `strategy.route-take: 3`
    designates the Portal as the routed goal. The route first requires ownership of
    the preceding eastern waypoint, then searches onward from that waypoint toward
    the Portal. The first Troll target still permits starting beside it on owned
    floor, and the final (44,11) take remains the road hold. The coordinate is a
    playbook choice. Terrain, door and landing decisions still use observations.

    The exploratory 24-tile margin at hash 537 won five. Its best Portal claim was
    t9727 with two recruits by t10000. At hash 538, the adaptive fallback and the
    (36,60) bridge waypoint each won five, and the (25,50) floor waypoint won six.
    None recruited by t10000. The (10,59) spur waypoint brought 31 recruits by
    t10000 and won two. The (36,49) waypoint was selected for Portal timing.

    **CONFIRMED in the accepted hash-538 replay.** The table gives baseline → accepted,
    or one value for a match. A dash means no matching event by stop. Door ticks are
    disappearance, bridge and floor ticks are first recorded ownership, and Portal
    ticks are first sight, claim and first recruit. Worker/non-worker deaths use
    x2..37, y33..60 from t4500 through t10000.

    | Run | Door (35,60) / bridge (36,60) | Door (36,49) | Own (25,50) | Own (13,38) | Portal sight/claim/recruit | Recruits by t10000 | Imp / other deaths | Outcome |
    |---|---|---|---|---|---|---|---|---|
    | Owner | 4623/4735 | 5044 | 5602 | 5833 | 5806/6881/6981 | 10 | Unmeasured | Win |
    | 1 | —/— | — → 5684 | — → 7052 | — → 6389 | —/—/— → 8637/8710/8809 | 0 → 7 | 0/0 → 2/0 | Loss 11751 → Loss 11208 |
    | 2 | —/— | — → 5399 | — → 6819 | — → 6056 | —/—/— → 9513/9586/9685 | 0 → 3 | 0/0 → 2/3 | Win 8823 → Win 12890 |
    | 3 | —/— | 11886 → 4879 | 11841 → 5991 | 10805 → 5411 | 11593/11666/11765 → 9811/9881/9980 | 0 → 1 | 0/0 → 1/1 | Loss 13655 → Loss 13825 |
    | 4 | —/— | 14313 → 5087 | 11602 → 6737 | 11465 → 5797 | —/—/— | 0 | 0/0 → 1/0 | Win 17648 → Loss 15931 |
    | 5 | —/— → 8265/— | 12378 → 4856 | 12087 → 5537 | 11326 → 5341 | 11721/—/— → 7613/7683/7782 | 0 → 11 | 0/0 → 0/4 | Loss 13822 → Loss 13542 |
    | 6 | —/— | — → 4960 | — → 5789 | — → 5333 | —/—/— → 7325/7396/7495 | 0 → 10 | 0/0 → 0/3 | Win 9350 → Win 9716 |
    | 7 | —/— | — → 5154 | — → 6731 | — → 6505 | —/—/— | 0 | 0/0 → 1/0 | Win 14713 → Loss 13276 |
    | 8 | —/— | — → 4700 | — → 5703 | — → 5098 | —/—/— → 6989/7084/7183 | 0 → 11 | 0/0 | Win 8988 → Loss 9785 |
    | 9 | —/— → 9412/— | 11058 → 4504 | 12265 → 5389 | 11377 → 5043 | 14133/14204/14303 → 9189/9259/9358 | 0 → 5 | 0/0 → 3/3 | Win 16903 → Win 14857 |
    | 10 | 9879/— → —/— | 9806 → 4614 | 9962 → 6149 | 10535 → 5275 | —/—/— | 0 | 0/0 → 0/1 | Win 14232 → Win 15108 |

    Seven seeds recruited from the Portal by t10000, for 48 arrivals in all. The baseline
    had zero arrivals by that tick. The fastest accepted claim and first recruit (seed 8)
    were at t7084 and t7183, 203 and 202 ticks after the owner. No accepted seed recorded
    an owned bridge at (36,60). The corridor cost was ten Imps and 15 other creatures,
    compared with zero in the baseline. Overall wins fell from seven to four. Seeds 4, 7
    and 8 became losses. The selected waypoint improves the requested Portal measure
    and leaves the castle outcome tradeoff open.

    The waypoint and invalid-index tests failed before their respective fixes. The
    accepted Release build had zero warnings and errors, and all 24 focused tests passed.
    AI passed 747 tests, Behavior passed 712 (five skipped), Simulation passed 5,826,
    Presentation passed 3,392, and Tools passed 241. Level 6a won 3/3 without rebellions
    or defections. Level 5 won 6/6, Level 4 won 3/3,
    and Levels 1-3 won 27/27.

16. **Keep a road guard and finish the castle attack on Level 6b.**

    **CONFIRMED in the remake.** After step 15, seeds 4 and 7 repeatedly met the road-hold
    condition with at most four fit, free castle fighters against the six-fighter minimum.
    Their torture timers sent Ironhelm away before a castle wave could launch. In seed 8,
    a Troll entered AP21 at (32,10) and started the flight. The bot gathered six of nine
    fighters for pursuit. The hash-matched replay showed Ironhelm and a legal landing
    still visible, with no additional eligible pickups. The incomplete-party branch
    returned all six to the Heart. Separately, the western Sentry Trap was already visible
    when four Imps walked into range on autonomous claim jobs.

    The 6b playbook limits rack placements to two until the first castle wave lands.
    The limit is off by default. The third placement starts the level's escape timer
    (step 9). The owner's third torture was observed at t1872, with the timer stamped
    t1871. His Imp's entry into AP21 started the flight, and he killed Ironhelm about
    600 ticks before the timer would have expired (step 10).

    The castle wave has its own tuned minimum of four fighters and 18 levels. It gathers
    the whole fit, free group and still checks strength against the visible escort. The
    bot recalls fighters approaching the closed castle until the hold is ready, using
    the then-attack objective and observed ground. Once a castle wave has landed, an
    incomplete pursuit can release at least four fighters whose confirmed levels match
    the visible escort. The bot estimates held strength from the pickups it observed
    and the later hand count.

    The bot now posts three guards together, giving fresh fighters near its western
    Portal priority. The three-guard trial recovered seeds 7 and 8. The final post moved
    from (44,11) onto the escape road at (44,10). Safe claim drops avoid visible trap
    reach, and the bot can withdraw an exposed Imp on the active route. Seed 4 landed
    ten fighters at t8917–8919 and won. Seed 7 still never launched its castle wave
    in the hash-538 run.

    **Hash 538, seeds 1–10.** Portal milestones refer to the western Portal at (7,36).
    End ticks are the journal lengths, and a dash means no milestone was recorded.

    | Seed | Result | Journal ticks | Portal sight | Portal claim | First recruit | Recruits by t10000 |
    |---:|---|---:|---:|---:|---:|---:|
    | 1 | Win | 15620 | 9505 | 9578 | 9677 | 3 |
    | 2 | Win | 7864 | 7369 | 7440 | 7539 | 3 |
    | 3 | Win | 32861 | 29413 | 29491 | 29590 | 0 |
    | 4 | Win | 10314 | 7221 | 7296 | 7395 | 11 |
    | 5 | Win | 33004 | 26429 | 26506 | 26605 | 0 |
    | 6 | Win | 16623 | 11385 | 11463 | 11562 | 0 |
    | 7 | Controller stall | 34245 | — | — | — | 0 |
    | 8 | Win | 11522 | — | — | — | 0 |
    | 9 | Win | 9786 | 6113 | 6183 | 6282 | 12 |
    | 10 | Win | 14511 | 7333 | 7406 | 7505 | 11 |

    Seed 7 stopped after 1,200 ticks without progress and three recovery attempts.
    No escape action was recorded. The result was nine wins and 40 recruits by t10000
    across five seeds.

    **Hash 539, seeds 1–10.** Rerunning against `a600d472a` (Imp teleport to work)
    gave eight wins, with the same five early Portal seeds, first arrival ticks and
    40 recruits by t10000. The table lists seeds whose journal results or Portal
    milestones changed. Ironhelm escaped in both losses.

    | Seed | Hash 538 result | Hash 539 result | Hash 539 journal ticks | Hash 539 sight / claim / first recruit |
    |---:|---|---|---:|---|
    | 3 | Win | Win | 20045 | — / — / — |
    | 5 | Win | Escape t30885 | 30886 | — / — / — |
    | 6 | Win | Win | 15712 | 11385 / 11463 / 11562 |
    | 7 | Controller stall | Escape t34693 | 34694 | 31189 / 31263 / 31362 |

    At hash 539 seed 7 dropped a nine-fighter castle wave at t34021–34023.
    Ironhelm still reached the escape point.

    The reviewer accepted the castle results and waived the Portal shortfall for
    this step. The waiver is the reviewer's judgment and sets no owner precedent.
    A majority of seeds recruiting by t10000 remains the target.

    All five hash-539 suites passed. AI passed 753 tests, Behavior 712 (five skipped),
    Simulation 5,852, Presentation 3,392 and Tools 241. The lower ladder won 39/39,
    matching hash 538. Level 6a won 3/3, Level 5 won 6/6, Level 4 won 3/3
    and Levels 1–3 won 27/27. Level 6a seed 1 recorded 16 player-3 rebellion events
    and 16 defections at hash 539. Neither other seed had any, and the hash-538 run
    had none. Upstream `a600d472a` reproduced all 32 event lines, the win at
    36,471 journal ticks and the final state hash `d97a50fc34c3346e`.

17. **Budget reachable Treasury stock and back pay (tried and rejected).**
    The hash-539 trial started at `c7e440360`. It reserved the next wage bill and
    estimated back pay before training, traps, optional rooms or bridges. When
    funding ran short, it prioritised visible safe gold seams, suspended training
    and banked gold near the main army. Reach used visible walkable routes, with
    locked and hostile doors treated as barriers. The observation exposes total
    Treasury stock but gives no amounts per visible store. The trial subtracted
    the maximum capacity outside the known reachable area to bound Treasury
    funding from below. Actual wage debt and payments are unavailable to the
    bot. The estimate can retain a Treasury shortfall when some creatures
    collect from an eligible Heart.

    **Level 6a, hash 539.** Each entry gives the result and journal ticks,
    followed by missed collections / empty-Treasury attempts / pay defections.
    The counts come from player-3 `wages_missed`, `wages_unreachable` with
    `treasury_empty`, and converted losses with grievance `Pay`.

    | Trial | Seed 1 | Seed 2 | Seed 3 |
    |---|---|---|---|
    | `c7e440360` | Win 36471, 18/13/15 | Win 13593, 11/0/0 | Win 19119, 7/0/0 |
    | Strict reserve | Tick limit 57600, 37/28/15 | Win 19201, 7/0/0 | Win 11525, 0/0/0 |
    | Original purchase margins and all reached groups | Win 33739, 19/8/12 | Win 17908, 4/0/0 | Win 11525, 0/0/0 |
    | Faster transfers everywhere | Win 29532, 0/0/0 | Win 33065, 11/28/14 | Win 40864, 14/8/9 |
    | Faster transfers with estimated back pay | Win 32859, 21/11/2 | Win 21553, 6/11/2 | Win 15022, 17/0/0 |
    | Separate reserve for the main army (final) | Tick limit 57600, 31/20/10 | Win 28000, 11/26/13 | Win 15022, 17/0/0 |

    **Level 6b, hash 539, seeds 1–10.** Recruitment counts are seeds with at
    least one recruit from the western Portal at (7,36).

    | Trial | Wins | Recruited by t10000 | Recruited by game end |
    |---|---:|---:|---:|
    | `c7e440360` | 8/10 | 5/10 | 7/10 |
    | Strict reserve | 5/10 | 4/10 | 6/10 |
    | Retain original purchase margins | 5/10 | 2/10 | 6/10 |
    | Count every known reachable group | 5/10 | 2/10 | 5/10 |
    | Faster transfers everywhere | 6/10 | 2/10 | 4/10 |
    | Reserve principal without additional purchase margin | 3/10 | 1/10 | 4/10 |
    | Prioritise the active Portal route over faster banking | 4/10 | 1/10 | 3/10 |
    | Faster transfers with estimated back pay | 6/10 | 1/10 | — |
    | Separate reserve for the main army (final) | 5/10 | 3/10 | 5/10 |

    The final candidate won seeds 1, 4, 8, 9 and 10. Seeds 7, 8 and 10 recruited
    by t10000, and seeds 5 and 9 recruited later. It passed 36/36 Level 1–5 runs
    and five suites (AI 761, Behavior 712 with five skipped, Simulation 5852,
    Presentation 3392, Tools 241). A separate Core license-header check reported
    four inherited Imp-teleport files. The final trial's eight new behavioural
    cases had red–green evidence.

    No trial met the campaign gates of zero Level 6a pay defections with an
    earlier seed 1 win, and at least eight Level 6b wins with five early Portal
    seeds. Step 17 is closed. The bot files were restored to `c7e440360`.
    Trial results and the rejected patch are in
    `reverse-engineering/codex-briefs/l6b-midgame/out/next-pay/`.

18. **Plan gold routes by default (R81).** `CampaignPlayer`'s `GoldFirst`
    mode uses the same terrain costs as the take planner to reach visible seams.
    The search favours routes that help the current take, then ranks seams by
    visible gold slabs per route cost as a proxy for yield. It keeps one safe
    approach mark, preserves the last slot for immediately useful playbook
    work, and leaves adjacent seams to the existing dig priority. If no safe
    gold approach is available, a fallback frontier scout can act after Reach,
    Assault, Work and Pit. The default applies across levels. Simulation hash
    remains 539.

    **Level 6b, hash 539.** Eight of ten seeds won, matching the baseline count.
    Journal ticks include post-win processing. Gold is cumulative mined gold.

    | Seed | Result | Journal ticks | Gold at t5000 | Gold at t10000 | North-west gold by end |
    |---|---|---:|---:|---:|---:|
    | 1 | Win | 30,262 | 33,000 | 36,000 | 57,000 |
    | 2 | Win | 14,025 | 66,000 | 97,363 | 0 |
    | 3 | Win | 19,261 | 73,545 | 93,000 | 0 |
    | 4 | Escape | 11,188 | 48,000 | 84,000 | 0 |
    | 5 | Win | 12,079 | 61,236 | 134,636 | 0 |
    | 6 | Win | 27,719 | 33,000 | 42,000 | 63,000 |
    | 7 | Win | 13,843 | 45,309 | 78,927 | 0 |
    | 8 | Win | 14,259 | 33,000 | 88,363 | 0 |
    | 9 | Escape | 13,963 | 92,327 | 135,000 | 0 |
    | 10 | Win | 21,492 | 41,909 | 66,000 | 0 |

    Median gold rose from 43,500 to 46,654.5 at t5000 and from 78,663 to
    86,181.5 at t10000. The baseline uses totals at the earlier win for games
    that ended before the sample. The owner's native run mined 135,000 and
    207,000 at the two ticks. All ten seeds placed their first gold approach
    marks between t401 and t1685. The t2501–3000 mining gap persisted in every
    seed. The bot mined zero in the north-west field by t10000, compared with
    the owner's 72,000. Seeds 1 and 6 later mined 57,000 and 63,000 there.
    Seeds 4 and 9 lost to escapes recorded by tag 214 at t11187 and t13962.

    **Level 6a, hash 539.** All three seeds won. None of the three defections
    was attributed to pay.

    | Seed | Win tick | Journal ticks | Defections | Gold at t5000 | Gold at t10000 |
    |---|---:|---:|---:|---:|---:|
    | 1 | 15,480 | 15,622 | 1 | 108,000 | 166,635 |
    | 2 | 19,196 | 19,315 | 0 | 108,000 | 129,000 |
    | 3 | 18,521 | 18,648 | 2 | 108,000 | 111,000 |

    **Levels 1–5, hash 539.** The bot won all 36 runs with zero defections.
    Gold totals sum the runs at each level through game end.

    | Level | Wins | Baseline gold | Gold with R81 |
    |---|---:|---:|---:|
    | 1 | 9/9 | 243,000 | 243,000 |
    | 2 | 9/9 | 600,651 | 621,000 |
    | 3 | 9/9 | 540,000 | 567,000 |
    | 4 | 3/3 | 825,000 | 831,000 |
    | 5 | 6/6 | 990,000 | 990,000 |

    All five suites passed (AI 762, Behavior 712 with five skipped, Simulation
    5852, Presentation 3392, Tools 241).

19. **Hold Ironhelm's road, clear dig raids and protect defence landings.**
    The hash 557 baseline won four of ten Level 6b seeds. Four escapes started
    after creatures entered the castle trigger area (1, 5, 6 and 9). Seed 10
    started in combat. The third-torture timer did not start any of the five
    escapes. Seed 7 ran out of actions before it could post its road guard,
    after losing 167 Imps. Level 6a seed 2 stalled and stopped at t35505
    with four fighters left.

    **First replay divergence.** Fixed-input replays from hash 539 agreed
    at 540 and 541. The first tested differences appeared at hash 542
    (`6958cf12c`, ordinary Imp job enumeration by room chain). The first
    position difference was already at t4 in Level 6a seed 2 (Imp 27) and
    Level 6b seed 5 (Imp 1), before the later action lifecycle changes.
    This establishes where these replay states first diverged.

    The castle gate now compares the post's fit guards by visible level and
    health against Ironhelm's last seen level. Only completed traps count.
    The bot checks the road before opening the castle and again before each
    castle wave lands, and keeps three fit fighters free for pursuit. The
    owner reference is eleven Skeletons at levels 6 and 7 and six traps on the road.

    The owner accepted schema 14's distinction between completed own traps
    and blueprints because the player can see which own traps are complete.
    Stop and report to the owner before changing the player interface again.

    Two observed Imp casualties near marked digging and a visible enemy
    suspend local dig orders and Imp rescues. A fit party deals with the
    raiders before digging resumes. Defence parties land on owned tiles
    with a buffer from visible enemies and beyond visible trap reach, with
    a fresh safety check before each drop. In levels without a road post,
    the existing withdrawal of an unhappy fighter from a workroom sends a
    visibly hungry fighter to the Hatchery when the landing is safe.

    **Level 6a, hash 557.** Three wins, zero rebellions and zero defections.

    | Seed | Win tick | Journal ticks |
    |---|---:|---:|
    | 1 | 19,528 | 19,653 |
    | 2 | 14,855 | 14,961 |
    | 3 | 19,088 | 19,193 |


    **Level 6b, hash 557.** Eight wins in ten runs.

    | Seed | Result | Win tick | Journal ticks |
    |---|---|---:|---:|
    | 1 | Win | 11,726 | 11,883 |
    | 2 | Win | 33,383 | 33,480 |
    | 3 | Win | 29,524 | 29,645 |
    | 4 | Controller limit | | 38,801 |
    | 5 | Win | 21,986 | 22,097 |
    | 6 | Win | 9,933 | 10,047 |
    | 7 | Tick limit | | 57,600 |
    | 8 | Win | 15,833 | 15,931 |
    | 9 | Win | 15,466 | 15,578 |
    | 10 | Win | 10,135 | 10,259 |

    Seed 4 had no gain for 1,200 ticks after three recoveries. In seed 7,
    Imp deaths fell from 167 to 13. One western Thief starved in prison at
    t14234 and the other died at (38,60) at t19769. At t13895 the road met
    the readiness threshold and the bot lifted four fighters. The next
    check sent them home when the post no longer held. The bot gathered
    again later, but no castle wave landed.

    **Regression.** Levels 1 through 5 won 36/36. All six suites passed, with
    AI 779, Behavior 718 and five skipped, Simulation 6130,
    Presentation 3477, Tools 241 and Core 60.

20. **Keep a gold approach open at the dig-mark limit (R81).** Compare the
    owner's native capture and commands with the hash 561 baseline
    (`5d37f4d0b`, Level 6b seeds 1-10). Cumulative gold is the capture's
    mined counter for the owner and credited mining events for the bot.
    Job counts include travel to assigned jobs.

    **CONFIRMED.** All ten baseline seeds emptied the 33,000-gold western
    starter field. The shortfalls at t5000, ranked by gold:

    | Field | Owner first strike / empty | Owner t5000 | Baseline median t5000 | Candidate median t5000 |
    |---|---:|---:|---:|---:|
    | Southwest | 3670 / 4790 | 48,000 | 0 | 0 |
    | East | 2188 / 4813 | 54,000 | 18,000 | 34,500 |
    | West starter | 743 / 960 | 33,000 | 33,000 | 33,000 |

    **STRONGLY INFERRED.** The missing owned approach matters most. The bot
    saw 158 of 160 southwest seed-and-slab combinations by t5000, with no
    known owned walkable neighbor. In the east the 36,000 median shortfall
    includes a median 28,500 visible but without owned walkable adjacency.
    Already adjacent and unmarked accounts for a median 3,000, and adjacent
    with marks but no work for zero. Adjacency is an access indicator.

    **CONFIRMED.** At t2501-3000 the owner mined 10,909 in the east with
    seven Imps. Only two baseline seeds mined in that interval. Seed 2 saw
    (66,68) at t320 and first marked it at t3041. The bot repeatedly reached
    its eight-mark limit while Imps dug and claimed on the Troll-room route.
    The owner first struck the southwest at t3670, then bought five Imps
    there at t3765-3779. These observations support opening the route earlier.
    The independent contribution of increasing worker count is **UNKNOWN**.

    With the tag cap exactly full, GoldFirst can exchange one distant
    ordinary mark for a safe gold approach even if a take is competing.
    That case requires more than one tag slot and the existing worker
    threshold. The exchange preserves marks on live gold, the planned
    gold path, the cached take route and room sites. The existing take
    priority for a single free slot still applies. This is general
    strategy with existing settings. The player interface and simulation
    are unchanged. The new regression fails before the exchange change.

    **Level 6b, hash 561.** All ten seeds again mined the full starter
    field by t5000. The t5000 median rose 32.35%, 500 gold short of an exact
    one-third gain. Three candidate seeds mined at t2501-3000. The southwest
    remains unmined through t5000.
    At t3001-5000 the median of each seed's mean Imp counts was
    14.536 before and 14.516 after the change. Imps working or travelling
    to a gold seam rose from 0.336 to 0.761, and Imps carrying gold from
    3.841 to 5.253.

    | Seed | Baseline t5000 | Candidate t5000 | Baseline t10000 | Candidate t10000 | Candidate result | Defections before / after |
    |---|---:|---:|---:|---:|---|---:|
    | 1 | 54,000 | 51,000 | 94,363 | 87,000 | Win | 0 / 0 |
    | 2 | 63,000 | 69,000 | 87,000 | 99,727 | Win | 0 / 0 |
    | 3 | 48,000 | 81,000 | 104,909 | 129,000 | Win | 5 / 0 |
    | 4 | 87,000 | 66,000 | 88,363 | 101,745 | Win | 1 / 0 |
    | 5 | 33,000 | 33,000 | 33,000 | 33,000 | Win | 4 / 3 |
    | 6 | 42,000 | 72,000 | 93,000 | 99,000 | Controller limit t31209 | 0 / 0 |
    | 7 | 60,000 | 51,000 | 136,636 | 98,909 | Win | 0 / 0 |
    | 8 | 69,545 | 66,000 | 93,000 | 66,000 | Win | 0 / 0 |
    | 9 | 48,000 | 72,000 | 90,000 | 72,000 | Win | 0 / 0 |
    | 10 | 46,363 | 72,000 | 95,326 | 93,000 | Win | 0 / 0 |
    | Median | 51,000 | 67,500 | 93,000 | 95,954.5 | | |

    The owner mined 135,000 by t5000 and 207,000 by t10000.

    Level 6b rose from 8/10 to 9/10, with seeds 4 and 7 recovered, and
    defections fell from ten to three. Level 6a stayed 3/3 with two
    defections, winning at t17823, t16237 and t11335. Levels 1-5 won 36/36
    with zero defections.

21. **Trace southwest gold and fix the Level 6b seed 6 stall (STEP-GOLD-SW-SEED6).**
    **Gold gate unmet, stall repairs verified separately.** All runs used
    simulation hash 561. Ten baseline opening replays matched the recorded
    hashes through t5000.

    **CONFIRMED.** Each field cell shows gold mined by t5000, first credited
    strike tick, and Imp count. The owner count is the number assigned to
    mining at the first strike, including travel to the seam. The bot count
    is the number of distinct Imps that credited gold in the field through
    t5000. A dash means no strike.

    | Run | West starter (gold / tick / Imps) | East (gold / tick / Imps) | Southwest (gold / tick / Imps) |
    |---|---:|---:|---:|
    | Owner | 33,000 / 743 / 3 | 54,000 / 2188 / 3 | 48,000 / 3670 / 1 |
    | 1 | 33,000 / 644 / 6 | 18,000 / 2906 / 6 | 0 / - / 0 |
    | 2 | 33,000 / 718 / 7 | 36,000 / 3056 / 9 | 0 / - / 0 |
    | 3 | 33,000 / 466 / 6 | 48,000 / 4037 / 13 | 0 / - / 0 |
    | 4 | 33,000 / 795 / 5 | 33,000 / 3879 / 10 | 0 / - / 0 |
    | 5 | 33,000 / 452 / 4 | 0 / - / 0 | 0 / - / 0 |
    | 6 | 33,000 / 1175 / 5 | 39,000 / 3778 / 13 | 0 / - / 0 |
    | 7 | 33,000 / 688 / 6 | 18,000 / 2885 / 7 | 0 / - / 0 |
    | 8 | 33,000 / 540 / 6 | 33,000 / 3171 / 9 | 0 / - / 0 |
    | 9 | 33,000 / 793 / 6 | 39,000 / 3295 / 8 | 0 / - / 0 |
    | 10 | 33,000 / 670 / 5 | 39,000 / 2933 / 13 | 0 / - / 0 |

    The 67,500 median shortfall at t5000 consists of 48,000 southwest and
    19,500 east. The owner tagged the southwest approach at (7..9,79) and
    (7,80) at t3051-3052, tagged the earth and gold strip along y80 at t3056,
    dropped fighters nearby at t3146-3167, and dropped Imps at (11,79) and
    (19,81) at t3190-3367. The floor at (4,80) became owned at t3535. An Imp
    dropped at (19,81) first credited gold at t3670. Five Create Imp casts
    followed at t3765-3779, and the field emptied at t4790.

    Every baseline seed saw all 16 owner-worked southwest slabs by t5000.
    None marked a slab, reached an adjacent gold face or struck it. Only
    seeds 3 and 4 tagged approach dirt. Seed 4 claimed two approach tiles by
    t3864, then marked its third at t4753 and left it undug at t5000.
    **STRONGLY INFERRED.** Late access to viable gold faces explains the
    largest loss. A local search through known terrain, excluding liquid,
    enemy ground and undiggable solids, priced solid at 5, neutral or unowned
    floor at 2 and owned floor at 1. Four seeds had an approach within cost
    30 by t5000. Eight had one within cost 40 by t3850. These costs omit
    doors, threats and availability of dig marks. All seeds hit the dig-mark
    cap after first sight while marking the room route, and two of the four
    seeds with cost at most 30 already had accessible eastern gold tagged.
    **UNKNOWN.** The gold cost of local threats, Imp travel, worker numbers
    and Treasury placement was not isolated. Credited gold reconciled to
    seam depletion, with no separate 10,000 loss attributed to those factors.

    **CONFIRMED.** Seed 6 repeatedly rescued and returned Imps from the
    Sentry-covered route at (34,60), with 380 requests of each kind between
    t22000 and t27004. The controller admitted its 4,096th command at t26997
    and refused all 545 requests from t29000 onward. The Sentry stayed at
    3,000 HP and the closest owned landing was three tiles away, beyond
    Assault's two-tile limit. The bot stopped at t31209 with Ironhelm at full
    health and the Portal unseen. **CONFIRMED.** The road post also blocked
    the castle landing. Six traps supplied strength 36 against required 32,
    but landing required a live fighter. Once the guard left, the posting
    routine saw no numerical shortfall and sent nobody.

    The isolated repairs apply the existing route retry interval to repeated
    withdrawals and post a fighter at an empty road position even when traps
    meet the strength requirement. Seed 6 killed Ironhelm and won at t12539.
    Its journal ended at t12641 with 2,073 admitted actions and zero refusals.
    Level 6b stayed
    9/10 with three defections. Seed 6 replaced seed 5 among the wins. The
    t5000 gold median stayed at 67,500 with zero southwest gold. The t10000
    median rose from 95,954.5 to 102,136. Level 6a stayed 3/3 with two
    defections, and Levels 1-5 stayed 36/36 with zero defections.

    **CONFIRMED from the thinking log.** In seed 5 the road guard repeatedly
    drifted off (44,10) from t16725. The bot re-posted a fighter at t16793,
    t16893 and t16993, about 100 ticks apart. The castle attack at (33,10)
    kept reporting "waiting for the road guard" through t18333, when
    Ironhelm escaped and seed 5 lost.

    The gold trials were reverted. No trial met both the 85,000 median and
    southwest mining in a majority of seeds by t5000.

    | Gold trial | Median gold at t5000 | Seeds mining southwest by t5000 |
    |---|---:|---:|
    | Wider cost limit | 58,500 | 1/10 |
    | Wider limit and alternate approach during mining | 54,463.5 | 1/10 |
    | Keep the chosen corridor | 60,000 | 2/10 |
    | Queue a second rock cut | 59,427 | 3/10 |
    | Prefer gold near a named take | 57,000 | 3/10 |
    | Prefer dense gold clusters | 60,618 | 6/10 |
    | Separate supplementary approach | 66,000 | 5/10 |
    | Supplement with worker staging | 63,000 | 6/10 |
    | Staging with a known cut before fog | 63,000 | 6/10 |

22. **Keep the road staffed and count nearby allies in an active pursuit (STEP-ROAD-GUARD).**
    **CONFIRMED from the hash 562 seed 5 replay.** All 18,335 journal checks matched through
    t18334. The Guard Room built at t16685 covered (43..44,10..11), so (44,11) counted.
    The t16811 guard-leg entry named a destination. Goblin 15 reached (44,11) at t16823
    on its way to sleep and left the room a tick later. It left to sleep after the first
    two drops and to eat after the third, ate at (49,72) at t17364 and later slept and
    collected wages near home. It retried the dropped Guard job at t17464 and took
    the home post at (63,79) at t17555.

    **STRONGLY INFERRED from DKII.EXE.** A direct room drop
    ([0x004E8DA0](../research/functions/004E8DA0.md), branches at `0x004E9035` and
    `0x004E906F`) sets Guard state 97 and dropped job 6. The Guard enter hook
    ([0x0047AFB0](../research/functions/0047AFB0.md)) claims the room underfoot.
    Idle ([0x004778E0](../research/functions/004778E0.md)) later retries the dropped
    job through `0x00478800`. The [Guard starter at 0x00462850](../research/functions/00462850.md)
    tries the remembered room if valid, then the [room finder at 0x004C6AE0](../research/functions/004C6AE0.md).
    A guard can therefore resume the job near home after leaving the road to eat or sleep.

    The remake's Guard job search ranks by bounding-box centre and tile order, then tries
    routes. The native finder uses the room centre and checks capacity, occupant alignment
    and a floor-slot route. The remake also ran state 97 on the successful road drop's
    recovery tick in this replay. Native state 257 calls room-drop at `0x00481351` and
    returns at `0x0048135C`; the dispatcher at `0x004772AA` runs the new state's
    handler on the following tick. [Guard state 97 record](../research/functions/00462930.md)
    Neither difference explains the trip home. The simulation stays at hash 562.

    **CONFIRMED from the replay and thinking log.** The road held at a strength score of 39 against a requirement of 32 from t16994 through t17879. The first
    castle wave lifted 11 from t17441 and landed at t17453-17455. The script set
    Ironhelm's AP29 objective at t17756 and he took the job at t17758. The bot
    recorded two prisoner placement orders, at t13 and t3733. The timing of a third torture
    is unknown from those orders. The pursuit saw Ironhelm at (32,10) at t17831 with 13 free
    levels against 17 visible enemy levels. At t17873 the combat alarm pulled
    Skeletons 85, 86 and 88 from Guard. Post strength fell to 27/32 at t17880.
    The renewed road wait ended when the bot saw Ironhelm at (39,10) by t17904.
    A later wave landed nine at (43,9) at t18023-18025. The bot counted only six free
    levels against 13 at t18144 and four against 14 at t18313. Ironhelm went out of
    sight before the escape at (54,10) at t18333. Step 21 recorded the recurring
    road guard note. The replay shows when the attack and pursuit landed.
    The owner's eleven Skeletons and six traps at the road are recorded in step 11.
    Step 10 records Ironhelm's death at t10868.

    Road staffing now prefers fearless candidates before ranking their strength.
    Once the attack has launched, a pursuit can count fit allies already close to
    its visible landing. Those allies stay on the ground. Before the first drop the
    bot checks its confirmed lifts and local allies again. A wave assembled with
    their support aborts the release if the pursuit target goes out of sight.
    In seed 5, three Skeletons took the post at t16693 and needed no re-posting.
    The first castle wave landed at t18193-18195 and Ironhelm died at (40,11) at t20402.

    **Hash 562, Level 6b seeds 1-10.** Paired with the `a93aee6b9` baseline.
    Ticks are when the result was recorded, before the finale.

    | Seed | Baseline result | Candidate win tick | Baseline admitted | Candidate admitted |
    |---:|---|---:|---:|---:|
    | 1 | win t22203 | 20879 | 2069 | 1896 |
    | 2 | win t14480 | 14621 | 2157 | 2084 |
    | 3 | win t15048 | 14630 | 2535 | 2247 |
    | 4 | win t11144 | 11128 | 1977 | 2033 |
    | 5 | escape t18333 | 20402 | 2336 | 2604 |
    | 6 | win t12539 | 14811 | 2073 | 2115 |
    | 7 | win t12915 | 16620 | 1765 | 1850 |
    | 8 | win t17349 | 19658 | 2557 | 3128 |
    | 9 | win t10166 | 11503 | 1729 | 1945 |
    | 10 | win t11364 | 10827 | 1704 | 1530 |

    Level 6b rose from 9/10 to 10/10 with three defections, all in seed 5.
    Admitted actions rose from 20,902 to 21,432. The largest count was seed 8
    at 3,128 of the 4,096 cap. Level 6a stayed 3/3 with two defections in seed 3.
    Its three win ticks and admitted action counts stayed at t17823/1,851,
    t16237/1,547 and t11335/1,847. Levels 1-5 stayed 36/36 with zero defections
    and unchanged admitted actions (27,298 total). The Release rebuild and all
    six suites passed, with five Behavior skips.

23. **Provide a remote Lair and Hatchery for guards who sleep and eat (R82).**
    The campaign setup passes bed object types and hunger eligibility from the public creature
    definitions. A guard who needs both services can get a 3x3 Hatchery and a 3x3 Lair beside
    a distant post. The bot stages one guard in the new Lair and waits for one more visible
    bed of the guard's type before posting it. Guards without both needs go straight to
    the post. It uses visible terrain, objects and offers, plus the public creature definitions.

    **This player's tuning, hash 562, Level 6b seeds 1-10.** Nearby services are within
    24 visible open steps. If two safe squares are unavailable on owned floor, the bot can
    look for two reachable squares in earth. Site approaches are at most eight actual safe
    steps on owned floor. The two sites together can cost up to 40, counting earth at five,
    unclaimed floor at two and the walks. Excavation has 400 ticks and at most three active
    base dig marks. It yields to castle approach or gathering. The bot checks both room
    offers and reserves payday before ordering excavation or buying either room. A provisional
    guard can hold during excavation and stays posted while the hold passes. Bed relocation
    waits for the next staffing decision. At 300 gold per tile on Level 6b each room costs
    2,700 and the pair costs 5,400.

    An earlier trial withheld living guards until the base was ready. It still won 10/10
    on Level 6b but added 203 admitted actions and one pay defection. Seed 2's hold moved
    from t8509 to t9113, its win moved from t14621 to t25481, and the extra pay defection
    occurred at t23820. The accepted version lets these guards cover the road provisionally.

    **CONFIRMED from the paired hash 562 runs.** All 49 games matched the road staffing
    and pursuit commit (`22118fe7d`) on outcome, result tick, defections and admitted
    actions. Level 6b stayed 10/10 with 21,432 admitted actions, a peak of 3,128 and three
    defections. Level 6a stayed 3/3 with 5,245 actions and two defections. Levels 1-5
    stayed 36/36 with 27,298 actions and zero defections. No Level 6b seed planned or
    completed a base, spent gold on one or posted a guard after confirming a new bed.
    Seeds 1, 5, 7 and 10 posted only Skeletons. Seeds 2, 3 and 9 found no safe reachable
    pair. Seed 4 encountered both the site search and the room-offer or payday gate.
    Seed 6 encountered the offer or payday gate. Seed 8 encountered both the site search
    and the castle priority gate. Focused tests exercised excavation, the room and bed
    sequence, the excavation timeout and cancellation after buying one room. The live
    comparison exercised the fallback.
    The clean Release rebuild and all six suites passed, with five Behavior skips.

24. **Open a second gold field with independent marks and local Imps (STEP-GOLD-OWNER-OPENING).**
    **Tried and rejected at hash 562.** Step 21 records the owner's southwest approach marks,
    Imp and fighter drops, and t3670 first strike. The owner's east field yielded 54,000 with
    three Imps. The southwest strip yielded 48,000 by t4790.

    **CONFIRMED from the owner's capture and the baseline metrics.** The owner had 181,926
    mana and seven Imps at t3750. He cast Create Imp five times from t3765 to t3779.
    The preceding bot sample at t3700 across seeds 1-10 shows 10,523 to 67,273 mana and
    13 to 15 Imps. With the existing [Q54 cost rule](../research/imps-and-mana.md#buying-the-rest),
    1,500 times the number of Imps above the free four plus one, five casts from those
    counts cost 90,000 to 105,000 before the bot's 15,000 mana reserve. The sampled
    balance could not fund that burst. The median baseline submitted 37 Thunderbolt
    requests by t5000. These are submitted commands. The count alone gives no successful
    cast total or mana expenditure.

    The bot sizes the mark-based Imp target at one Imp per three marks, rounded up,
    with a floor of 15 on this playbook. It takes 46 outstanding marks to exceed that
    floor by mark count alone. Raising the cap from eight to 12 or 16 therefore did
    not itself raise the floor. In those controls the median number of east mark
    submissions rose from 13.5 to 15.5 and 19.5 respectively. The southwest median
    stayed at zero. The controls had 15, 15 and 13.5 Imps at the t5000 sample.

    **This player's tuning, Level 6b seeds 1-10 at hash 562.** The general second-field
    trial used three separately tracked approach marks, a maximum route cost of 40,
    separation of at least 10 tiles and up to two local Imp births beyond the normal
    target. It used visible safe terrain and retained the mana reserve. Existing Imps
    were never deliberately moved out of the first field for this trial. They could
    still take the new work. Both regression checks failed before implementation, then
    all nine focused cases passed.

    | Opening policy | Median gold t5000 | Median east t5000 | SW mining by t5000 | Median gold through t10000 | Median Imps t5000 |
    |---|---:|---:|---:|---:|---:|
    | Cap 8 baseline | 67,500 | 34,500 | 0/10 | 100,880.5 | 15 |
    | Cap 12 only | 72,000 | 39,000 | 2/10 | 91,654.5 | 15 |
    | Cap 16 only | 84,772.5 | 51,772.5 | 0/10 | 111,681.5 | 13.5 |
    | Cap 8 + field | 82,963.5 | 34,500 | 9/10 | 126,000* | 16.5 |
    | Cap 12 + field | 92,954 | 40,145 | 8/10 | 138,272 | 16 |
    | Cap 16 + field | 87,000 | 54,000 | 6/10 | 128,063.5 | 13 |

    These opening runs stopped at t10001 or an earlier result and cannot establish win
    rates. The starred cap-eight total includes seed 6 only through its escape at
    t9106. Its value is a median of observed totals, with that seed censored before
    t10000. Cap 12 and cap 16 with the second field met the opening targets of
    85,000 median, east at or above 34,500, and southwest mining in a majority.

    **Gold mined by field, hash 562.** Each field cell lists west starter / east /
    southwest. Totals include all fields. The owner additionally mined 72,000 in the
    northwest by t10000. The baseline and cap 12 trial mined zero there by t10000.

    | Run | Fields t5000 | Total t5000 | Fields t10000 | Total t10000 |
    |---|---:|---:|---:|---:|
    | Owner | 33,000 / 54,000 / 48,000 | 135,000 | 33,000 / 54,000 / 48,000 | 207,000 |
    | Baseline 1 | 33,000 / 18,927 / 0 | 51,927 | 33,000 / 48,000 / 0 | 81,000 |
    | Baseline 2 | 33,000 / 36,000 / 0 | 69,000 | 33,000 / 54,000 / 0 | 111,000 |
    | Baseline 3 | 33,000 / 48,000 / 0 | 81,000 | 33,000 / 54,000 / 0 | 93,000 |
    | Baseline 4 | 33,000 / 33,000 / 0 | 66,000 | 33,000 / 54,000 / 14,163 | 106,944 |
    | Baseline 5 | 33,000 / 0 / 0 | 33,000 | 33,000 / 10,818 / 0 | 43,818 |
    | Baseline 6 | 33,000 / 39,000 / 0 | 72,000 | 33,000 / 54,000 / 0 | 94,817 |
    | Baseline 7 | 33,000 / 18,000 / 0 | 51,000 | 33,000 / 54,000 / 48,000 | 136,545 |
    | Baseline 8 | 33,000 / 33,000 / 0 | 66,000 | 33,000 / 54,000 / 0 | 87,000 |
    | Baseline 9 | 33,000 / 39,000 / 0 | 72,000 | 33,000 / 54,000 / 0 | 114,000 |
    | Baseline 10 | 33,000 / 48,000 / 0 | 81,000 | 33,000 / 54,000 / 0 | 108,000 |
    | Cap 12 + field 1 | 33,000 / 54,000 / 0 | 87,000 | 33,000 / 54,000 / 48,000 | 150,000 |
    | Cap 12 + field 2 | 33,000 / 15,000 / 23,163 | 71,163 | 33,000 / 54,000 / 48,000 | 141,000 |
    | Cap 12 + field 3 | 33,000 / 34,236 / 22,672 | 89,908 | 33,000 / 54,000 / 48,000 | 142,090 |
    | Cap 12 + field 4 | 33,000 / 48,000 / 36,000 | 117,000 | 33,000 / 54,000 / 48,000 | 135,000 |
    | Cap 12 + field 5 | 33,000 / 18,000 / 22,236 | 73,236 | 33,000 / 54,000 / 48,000 | 137,181 |
    | Cap 12 + field 6 | 33,000 / 39,000 / 36,000 | 108,000 | 33,000 / 54,000 / 48,000 | 149,163 |
    | Cap 12 + field 7 | 33,000 / 0 / 0 | 33,000 | 33,000 / 0 / 28,236 | 61,236 |
    | Cap 12 + field 8 | 33,000 / 54,000 / 9,000 | 96,000 | 33,000 / 54,000 / 21,000 | 109,545 |
    | Cap 12 + field 9 | 33,000 / 41,290 / 30,000 | 104,290 | 33,000 / 54,000 / 48,000 | 139,363 |
    | Cap 12 + field 10 | 33,000 / 44,163 / 27,000 | 104,163 | 33,000 / 54,000 / 30,000 | 117,000 |

    **Worker and mana samples for those runs.** Field activity is the highest number
    of distinct Imps recorded striking each field in a 250-tick window ending by t5000,
    in west / east / southwest order. These peaks can come from different windows.
    Imp count and mana are the last bot metrics at or before t5000. The owner's t5000
    capture records 15 Imps and 200,000 mana.

    | Seed | Baseline field strikers | Cap 12 + field strikers | Baseline Imps / mana | Cap 12 + field Imps / mana |
    |---:|---:|---:|---:|---:|
    | 1 | 4 / 5 / 0 | 4 / 10 / 0 | 15 / 16,036 | 14 / 17,016 |
    | 2 | 5 / 7 / 0 | 7 / 4 / 5 | 12 / 20,257 | 16 / 34,154 |
    | 3 | 4 / 8 / 0 | 6 / 7 / 6 | 15 / 144,811 | 17 / 95,965 |
    | 4 | 5 / 6 / 0 | 4 / 9 / 10 | 15 / 60,855 | 16 / 143,622 |
    | 5 | 4 / 0 / 0 | 4 / 3 / 4 | 11 / 61,617 | 17 / 52,092 |
    | 6 | 4 / 7 / 0 | 4 / 5 / 11 | 15 / 25,740 | 16 / 16,550 |
    | 7 | 4 / 6 / 0 | 4 / 0 / 0 | 15 / 23,109 | 15 / 21,527 |
    | 8 | 5 / 8 / 0 | 4 / 9 / 3 | 14 / 50,246 | 13 / 18,737 |
    | 9 | 5 / 6 / 0 | 3 / 5 / 4 | 15 / 20,648 | 14 / 31,860 |
    | 10 | 4 / 7 / 0 | 6 / 6 / 8 | 14 / 18,809 | 17 / 40,115 |

    **CONFIRMED from full campaign runs.** Level 6b dropped from 10/10 with three
    defections to 8/10 with four defections for each of the cap 12 and cap 16 variants.
    In cap 12, seed 7 alternated between an unstaffed road and too few fit fighters.
    No castle or pursuit wave landed. Ironhelm escaped at t31133 (tag 214), and the
    seed had three defections. Seed 10 recovered at t16969, t18169 and t19369 and
    stalled at t20569 after another 1,200 ticks without a gain, working toward the
    take at (7,36). It had 2,355 admitted actions and one defection. In cap 16,
    seed 2 lost when Ironhelm escaped at t11384. Seed 3 stopped at t18889 after
    three recoveries and a further 1,200 ticks without a gain, with 1,902 admitted
    actions. **UNKNOWN** which particular change in gold orders, Imp activity or
    later spending caused those outcomes.

    With cap 12 and the second field applied generally, Level 6a fell from 3/3 with
    two defections to 1/3 with 21. Seeds 1 and 3 reached the t57600 cap without a
    result and had 11 and 10 defections. Seed 2 won at t17541 with zero. The cap-eight
    trial with the second field won all three 6a seeds with three defections and
    missed the Level 6b opening median. Levels 1-5 stayed 36/36 with zero defections
    under the general cap 12 trial. The trial was reverted. The restored source rebuilt
    cleanly and passed all six suites, with five Behavior skips.

25. **Keep the second field without widening ordinary digging on every level (STEP-GOLD-KEEP).**
    **CONFIRMED from the hash 562 Level 6a logs.** Cap 12 and cap 8 with the same second-field
    policy first split at t17 in seeds 1 and 3. Cap 12 added two own reinforced wall tags
    around the Heart, Prison and Lair, then a third at t21. In seed 1 both policies dug
    those walls on the same ticks. By t5000 cap 12 seed 3 had dug ten sites that cap 8 had
    yet to mark, including the east water flank. Cap 12 had ten Imps at t2500 in both seeds
    against nine under cap 8. At t5000 it had eight and ten against ten and ten. In seed 3
    through t5000 the cap 12 Imps began 177 AttackTile and 318 Claim jobs against 24 and 586
    under cap 8. These counts include repeat orders. Cap 12 converted no hero rooms in
    either run. The winning cap 8 runs converted three and six rooms or bridges.

    Cap 12 seed 1 delivered 153,235 gold by t24000, where the cap 8 game had already
    delivered 197,841 by t18000. Seed 3 at t9600 delivered 107,998 against 150,374.
    The following cap 12 snapshots use the Treasury balance recorded at payday and gross
    collections until the next payday, which can include earlier debt.

    | Seed | Payday | Wages billed | Gold collected | Treasury | Empty attempts |
    |---:|---:|---:|---:|---:|---:|
    | 1 | t24000 | 10,157 | 3,013 | 3,193 | 8 |
    | 1 | t26400 | 7,550 | 0 | 0 | 13 |
    | 3 | t19200 | 10,912 | 3,436 | 3,766 | 12 |
    | 3 | t21600 | 7,990 | 0 | 0 | 11 |

    In seed 1 Pay started all 11 rebellions. In seed 3 Hunger started the first two at
    t17335 and t17399. They ate before defecting, so the loss rows name Pay. Pay started
    the other eight. Keeping cap 8 returned both games to wins with zero and two
    defections respectively, matching the original baseline. The cap 8 second-field
    trial's one extra defection was instead seed 2's level 3 Knight at t14505, reported
    at t14508. At the t14400 payday the Treasury held 79,076. The logs show the bot
    lifted him repeatedly from the Library to the Lair, interrupting his path to funded
    Treasury tiles without a completed collection. **STRONGLY INFERRED.** The higher
    general cap changed early work and later delivery. **UNKNOWN.** Which individual
    dig order, if any, would be sufficient to recover both games.

    **CONFIRMED from Level 6b seed 7.** Cap 12 alone and cap 12 with the second field
    produced 275,097 byte-identical events through t10000. Both began mining the west
    starter at t863, compared with t688 under the baseline. The cap 12 trial's Imps first
    worked on own walls. At t10000 the combined trial had five fighters and seven Imps
    against the baseline's eleven and fifteen. Its post first held at t13859. The bot's
    elective Work routine lifted five guards while they patrolled the apron outside the
    Guard Room, including a Skeleton at (45,10) at t13883 for training. A Goblin left to
    eat at t14104. The castle had zero fit free fighters at t14187. The routine also
    repeatedly took a hungry level 6 Warlock from Training to the Lair before his t16401
    defection. No castle or pursuit wave landed before Ironhelm escaped at t31133.
    Cap 12 alone later won at t18415, establishing a later difference with the combined
    trial. The order that decided the loss is **UNKNOWN**.

    **CONFIRMED from the Level 6b seed 10 replay.** The selected Portal route used
    owned (42,34) to claim neutral Dirt Path at (42,33). An Imp drop was accepted at
    t18221. The Imp took the one-step Claim job at t18223, then fled a hero at t18229.
    Seven subsequent attempts on the same edge returned the Imp to safety. At t18425
    and t20457 the hero was absent near the pickup decision and appeared by the release
    decision. Backoff in isolation let the bot claim (42,33) at t18797 and (41,33) at
    t19447. The whole-map peak measure missed both gains and the bot stopped at t20569
    after three recoveries. Cap 12 alone won at t20684. The repeated retry and missed
    progress were reproduced. No particular second-field order is established as the
    cause of the hero reaching that edge.

    The candidate protects the road patrol apron from elective room work and sends
    hungry fighters from other workrooms to a safe Hatchery. After two actual safety
    returns from the same claim edge, the route pauses that edge for 240 ticks.
    New owned route ground counts once toward progress, including on the decision
    path used for possession. These changes use the existing observation and offers.

    **This player's tuning, seeds 1-10 at hash 562.** The general second-field policy
    retains the ordinary eight-mark limit and adds up to three separately tracked marks
    for a safe route costing at most 40 to a field at least ten tiles away. It can summon
    up to two Imps on owned floor at that approach above normal demand. Level 6b uses
    `second-field-mark-limit: 12` only with active secondary marks. A new secondary
    field needs a first extra mark before t5000. Once the opening has done that, the
    routine can resume secondary work later.

    All three interim policies met the opening targets and missed a campaign gate.

    | Trial | Median t5000 | Median east t5000 | SW by t5000 | Level 6b wins |
    |---|---:|---:|---:|---:|
    | Unconditional cap 12 with repairs | 92,954 | 40,145 | 8/10 | 9/10 |
    | Conditional cap and claim retries | 91,081.5 | 37,500 | 9/10 | 10/10 |
    | Strict t5000 end to new secondary marks | 91,081.5 | 37,500 | 9/10 | 9/10 |

    The unconditional cap left seed 10 stalled at t20569. The conditional cap and
    claim retries had four defections, all in seed 5. The strict t5000 cutoff had three
    defections and seed 6 escaped at t13417. Its first changed order was a missing east
    mark at t5009, after the southwest field already had work. That comparison motivated
    permitting resumption after an early mark.

    **CONFIRMED from the final paired hash 562 runs.** Level 6b stayed 10/10 with three
    defections. The t5000 median rose from 67,500 to 91,081.5 and median east gold from
    34,500 to 37,500. Southwest mining rose from 0/10 to 9/10 by t5000. The t10000
    median was 138,690.5, compared with 100,880.5 before the change and the owner's
    207,000. Every candidate mined 33,000 from the west starter by t5000. Northwest
    gold remained zero by t10000. Totals include all mined gold.

    | Seed | Candidate t5000 total (east / SW) | Candidate t10000 total (east / SW) | Win ticks baseline / candidate | Admitted baseline / candidate | Defections |
    |---:|---:|---:|---:|---:|---:|
    | 1 | 90,000 (54,000 / 3,000) | 141,000 (54,000 / 42,000) | t20879 / t17590 | 1,896 / 1,949 | 0 |
    | 2 | 81,000 (39,000 / 9,000) | 146,290 (54,000 / 48,000) | t14621 / t17461 | 2,084 / 2,844 | 0 |
    | 3 | 94,762 (36,000 / 25,762) | 136,636 (54,000 / 48,000) | t14630 / t15018 | 2,247 / 2,242 | 0 |
    | 4 | 92,163 (24,000 / 35,163) | 143,163 (54,000 / 48,000) | t11128 / t15662 | 2,033 / 2,402 | 0 |
    | 5 | 33,000 (0 / 0) | 43,818 (10,818 / 0) | t20402 / t20195 | 2,604 / 2,589 | 3 |
    | 6 | 77,781 (27,000 / 17,781) | 155,781 (54,000 / 47,781) | t14811 / t12141 | 2,115 / 1,971 | 0 |
    | 7 | 97,236 (52,236 / 12,000) | 131,454 (54,000 / 29,454) | t16620 / t19437 | 1,850 / 2,589 | 0 |
    | 8 | 69,618 (33,000 / 3,618) | 93,000 (54,000 / 6,000) | t19658 / t21121 | 3,128 / 2,749 | 0 |
    | 9 | 108,000 (39,000 / 36,000) | 140,745 (54,000 / 48,000) | t11503 / t14289 | 1,945 / 2,136 | 0 |
    | 10 | 102,000 (54,000 / 15,000) | 135,000 (54,000 / 48,000) | t10827 / t12029 | 1,530 / 2,026 | 0 |

    Admitted actions rose 9.6% in total, from 21,432 to 23,497. The peak fell from
    3,128 to 2,844 against the 4,096 cap. Seed 2 admitted 760 more actions (+36%)
    and seed 7 admitted 739 more (+40%). Of those increases, 412 and 405 actions
    came after the corresponding baseline run had ended. Seed 10 admitted 496
    more (+32%), including 201 after the baseline run ended. The reviewing agent
    accepted the action gate because the peak fell, the total rose 9.6%, and the
    two biggest increases came mostly from the longer games. The three seed 5
    defections matched the baseline count. Level 6a stayed 3/3 with identical win
    ticks and action counts and two defections. Levels 1-5 stayed 36/36 with zero
    defections and admitted 27,104 actions against 27,298.

    A clean Release rebuild and all six suites passed from the final source.
    Behavior had five skips. The rebuilt AI assembly matched the frozen run.

26. **R85: coordinated defence (Step A; verified candidate, not accepted).**
    **CONFIRMED from clone artifacts, not native DKII.EXE behaviour.** The archived
    hash 562 seed 5 watch shows eight single lifts below the party threshold:
    Trolls at t1257, 1301, 1345, 1389, 1433 and 1665; Goblins at t1533 and 1621.
    The owner identified the initial attacker as a Wizard. Individual defender
    levels and outcomes are UNKNOWN: the archive has no replay journal or
    persistent-ID link to the Troll L3 trap death at t1848 or Goblin L2 at t1912.
    The measured hash 570 baseline seed 5 replay matches all 9,717 hashes through
    t9716. This is a new baseline replay, not a replay of the archived watch.
    Every below-threshold defence lift in that replay follows. Attacker level and
    petals are the bot's visible values at pickup.
    | Tick | Defender (persistent ID, level) | Visible attacker (level, petals) |
    |---:|---|---|
    | 861 | Troll 21, L2 | Guard L1, 6 |
    | 905 | Troll 21, L2 | Guard L1, 6 |
    | 949 | Troll 20, L2 | Guard L1, 6 |
    | 1245 | Troll 19, L3 | Wizard L2, 6 |
    | 1381 | Goblin 15, L3 | Guard L0, 0 (body) |
    | 1513 | Troll 19, L3 | Guard L0, 0 (body) |
    | 1565 | Troll 19, L3 | Wizard L0, 0 (body) |
    | 1693 | Troll 19, L3 | Wizard L0, 0 (body) |
    | 2065 | Troll 19, L3 | Guard L0, 0 (body) |
    | 4769 | Troll 21, L4 | Knight L4, 6 |
    | 4813 | Troll 19, L4 | Knight L4, 3 |
    Selected defenders 15, 19, 20 and 21 all survive to t9716. The corpse flag
    separately committed in `b130f9cda` now excludes enemy corpses from threats;
    it is observation schema 15, not part of this defence-party change.
    **Candidate policy and this player's tuning.** Every attack requires a
    coordinated party of at least two, sized by visible type, level and petals.
    Trolls and Fireflies receive 75% of the ordinary strength estimate. The
    default policy selects by weighted strength and requires 200% of estimated
    attack strength. Level 6b alone selects fighting quality first at 190%
    (`strategy.defence-quality-first: 1`, `strategy.defence-strength-percent: 190`).
    These values fit this clone at hash 570, parent `9a4f4deb7` plus Step A,
    seeds 1-10; they are not DK2 combat formulas.
    Insufficient or partially gathered parties return safely home. Before the
    first release, the bot rechecks the attack and local support, excluding own
    corpses from both local-credit paths. A lone poor fighter never goes.
    A group split into four plus its remainder keeps its landing; hungry
    creatures gathered at home follow the same party policy.
    Strength-first 200% with two defenders won 8/10. A minimum of three also won
    8/10 with 32 defections; four won 10/10 but had 24 defections and median
    t5000 gold of 78,272.5. Global quality-first 200% won 6b 10/10 but missed
    t10000 gold (122,053.5) and gave 6a 24 defections. Restricting quality-first
    to the 6b playbook keeps the ordinary policy for controls. Both 180% and
    190% won 10/10; 180% reached the existing late Firefly care loop in seed 5
    (2,445 actions, +57%). At 190%, seed 5 finished before that loop with 1,977
    actions (+27%), alongside a 26.9% longer game.
    **Measured comparison: hash/save 570 for both; observation 14 baseline, 15 candidate.**
    The reviewer checked
    all 49 raw cases and the source and manifest hashes. The selected candidate
    combines 39 unchanged control cases from `final-a` with ten repository
    playbook cases from `selected190`, all using the same AI binary and unchanged
    control inputs. AI DLL SHA-256:
    `6C5BB443B861D12AF2A5244034765D3C039A6F14FFD5E200219C6FBD519F4F60`.
    Selected source patch SHA-256:
    `98465E272F6DEFF66C378FEADA208AAD2A914CEF77B2E6C8B6B3E23AF67E7885`.
    Defections mean leaving plus conversion. Gold after an early win carries
    the final sample forward, consistently for baseline and candidate.
    | Group | Wins baseline / candidate | Defections baseline / candidate | Admitted baseline / candidate |
    |---|---:|---:|---:|
    | 6b | 9/10 / 10/10 | 6 / 10 | 21,742 / 20,310 |
    | 6a | 2/3 / 3/3 | 16 / 10 | 6,999 / 6,768 |
    | Level 5 | 6/6 / 6/6 | 1 / 0 | 7,646 / 6,934 |
    | Level 4 | 3/3 / 3/3 | 0 / 1 | 6,009 / 4,106 |
    | Levels 1-3 | 27/27 / 27/27 | 0 / 0 | 12,954 / 10,551 |
    | Total | 47/49 / 49/49 | 23 / 21 | 55,350 / 48,669 |
    Baseline 6b seed 8 stalled at the controller; 6a seed 2 reached t57600
    without a result. Both candidate cases win.
    | Level 6b gold median | Baseline | Candidate | Retained | Acceptance floor |
    |---|---:|---:|---:|---:|
    | t5000 | 92,318 | 88,145 | 95.48% | 83,086.2 |
    | t10000 | 136,545 | 123,226.5 | 90.25% | 122,890.5 |
    Total admitted actions fell 12.1%; the all-level peak rose from 2,628 to
    2,849 against the 4,096 cap. Level 6b's total fell 6.6%, its median fell
    11.2%, and its peak was 2,513. Seed 8's +33.6% accompanies a stalled
    baseline becoming a win. The reviewer found no action-count blocker.
    The following table covers every game; seed is the manifest seed, and
    scenario suffixes remain part of the scenario name.
    | Scenario | Seed | Admitted baseline / candidate |
    |---|---:|---:|
    | campaign-player-level1 | 1 | 188 / 202 |
    | campaign-player-level1 | 2 | 184 / 186 |
    | campaign-player-level1 | 3 | 179 / 193 |
    | campaign-player-level1-seed2 | 1 | 188 / 202 |
    | campaign-player-level1-seed2 | 2 | 184 / 186 |
    | campaign-player-level1-seed2 | 3 | 179 / 193 |
    | campaign-player-level1-seed3 | 1 | 188 / 202 |
    | campaign-player-level1-seed3 | 2 | 184 / 186 |
    | campaign-player-level1-seed3 | 3 | 179 / 193 |
    | campaign-player-level2-seed1 | 1 | 362 / 363 |
    | campaign-player-level2-seed1 | 2 | 427 / 332 |
    | campaign-player-level2-seed1 | 3 | 347 / 330 |
    | campaign-player-level2-seed2 | 1 | 362 / 363 |
    | campaign-player-level2-seed2 | 2 | 427 / 332 |
    | campaign-player-level2-seed2 | 3 | 347 / 330 |
    | campaign-player-level2-seed3 | 1 | 362 / 363 |
    | campaign-player-level2-seed3 | 2 | 427 / 332 |
    | campaign-player-level2-seed3 | 3 | 347 / 330 |
    | campaign-player-level3-seed1 | 1 | 856 / 639 |
    | campaign-player-level3-seed1 | 2 | 863 / 599 |
    | campaign-player-level3-seed1 | 3 | 912 / 673 |
    | campaign-player-level3-seed2 | 1 | 856 / 639 |
    | campaign-player-level3-seed2 | 2 | 863 / 599 |
    | campaign-player-level3-seed2 | 3 | 912 / 673 |
    | campaign-player-level3-seed3 | 1 | 856 / 639 |
    | campaign-player-level3-seed3 | 2 | 863 / 599 |
    | campaign-player-level3-seed3 | 3 | 912 / 673 |
    | campaign-ladder-level4 | 1 | 1,856 / 1,286 |
    | campaign-ladder-level4 | 2 | 2,191 / 1,409 |
    | campaign-ladder-level4 | 3 | 1,962 / 1,411 |
    | campaign-ladder-level5 | 1 | 1,196 / 1,148 |
    | campaign-ladder-level5 | 2 | 1,278 / 1,133 |
    | campaign-ladder-level5 | 3 | 1,328 / 1,151 |
    | campaign-ladder-level5 | 4 | 1,208 / 1,328 |
    | campaign-ladder-level5 | 5 | 1,299 / 1,051 |
    | campaign-ladder-level5 | 6 | 1,337 / 1,123 |
    | campaign-ladder-level6a | 1 | 2,072 / 2,063 |
    | campaign-ladder-level6a | 2 | 2,484 / 1,856 |
    | campaign-ladder-level6a | 3 | 2,443 / 2,849 |
    | campaign-ladder-level6b | 1 | 2,277 / 2,332 |
    | campaign-ladder-level6b | 2 | 2,294 / 1,832 |
    | campaign-ladder-level6b | 3 | 2,590 / 1,403 |
    | campaign-ladder-level6b | 4 | 2,278 / 1,463 |
    | campaign-ladder-level6b | 5 | 1,557 / 1,977 |
    | campaign-ladder-level6b | 6 | 1,935 / 2,447 |
    | campaign-ladder-level6b | 7 | 2,518 / 2,513 |
    | campaign-ladder-level6b | 8 | 1,799 / 2,404 |
    | campaign-ladder-level6b | 9 | 2,628 / 1,873 |
    | campaign-ladder-level6b | 10 | 1,866 / 2,066 |
    **Defence-selected creatures later killed.** The cohort contains creatures
    ever selected for defence and subsequently killed, with levels at death.
    It does not attribute those deaths to defence. The reviewer independently
    reconstructed the hand-preparation cohort with zero mismatches.
    | Type and level at death | Baseline | Candidate |
    |---|---:|---:|
    | Dark Elf L1 | 0 | 1 |
    | Dark Elf L4 | 0 | 1 |
    | Firefly L1 | 3 | 0 |
    | Goblin L2 | 4 | 1 |
    | Goblin L3 | 4 | 4 |
    | Goblin L4 | 1 | 1 |
    | Goblin L5 | 0 | 1 |
    | Goblin L6 | 1 | 0 |
    | Guard L3 | 1 | 0 |
    | Mistress L2 | 1 | 0 |
    | Mistress L3 | 2 | 0 |
    | Skeleton L1 | 10 | 3 |
    | Skeleton L2 | 7 | 2 |
    | Skeleton L3 | 3 | 1 |
    | Skeleton L4 | 22 | 18 |
    | Skeleton L5 | 3 | 11 |
    | Skeleton L6 | 0 | 1 |
    | Troll L1 | 7 | 1 |
    | Troll L2 | 1 | 0 |
    | Troll L3 | 6 | 0 |
    | Troll L4 | 6 | 2 |
    | Troll L5 | 2 | 1 |
    | Warlock L1 | 3 | 0 |
    | Warlock L3 | 0 | 2 |
    | Warlock L4 | 4 | 1 |
    | Warlock L5 | 1 | 1 |
    | Warlock L6 | 1 | 0 |
    | Total | 93 | 53 |
    By group, baseline / candidate deaths are 6b 27 / 27, 6a 35 / 11,
    Level 5 13 / 11, Level 4 0 / 1, and Levels 1-3 18 / 3.
    **Verification.** Release build: zero warnings or errors. All six suites
    passed: AI 841; Behavior 778 with five skips; Simulation 6,377;
    Presentation 3,497; Tools 241; Core 60. Reverting Step A produced 24 failures
    and 809 passes. Without own-corpse defence exclusion, the two new tests
    failed (833 passed); registering but ignoring the tuning knob produced two
    failures and 839 passes. The reviewer found no remaining code or test issue.
    **Not accepted: Level 6b exceeds the defection gate.** The owner clarified
    the limits: 6b at most six, 6a at most sixteen, Levels 1-5 together at most
    one. Candidate counts are ten (FAIL), ten (PASS) and one (PASS), respectively.
    Level 4's increase is offset by Level 5's decrease within their shared gate;
    the 49-game aggregate improvement does not excuse 6b's four extra losses.
    R85 remains proposed/manual. No R83 or R84 work is included.
    **Defection forensics: CONFIRMED clone artifacts.** `defection-audit.json`
    in the OS-temp `dk2-l6b-step-a` folder records all sixteen actor histories,
    lifts, thinking notes, pay and anger events. `defection-pre-draft-states.json`
    contains seventeen exact states from four full journal replays, all matching
    without divergence or truncation. Source and hash 570 are unchanged; these
    probes ran outside the clone. The reviewer independently cleared the analysis
    with the causal limits below. No new policy or game code was tested.
    Times below are actual `anger.creature_defected` / `creature_left` event ticks;
    loss-TSV observation ticks lag by one to three. D lists defence drafts only,
    not every hand lift. Leading recorded grievances are evidence of distress,
    not mutually exclusive causal explanations. Rebellions here change owner
    from keeper 3 to Heroes 1; they are not prison conversions.
    | Run / seed | Event tick | Actor / level | Mode | Leading grievance | D ticks |
    |---|---:|---|---|---|---|
    | Baseline / 3 | 7057 | #17 Warlock L4 | Rebel | Pay | 3225 |
    | Baseline / 3 | 7081 | #27 Goblin L4 | Rebel | Pay | none |
    | Baseline / 3 | 7133 | #16 Goblin L4 | Rebel | Pay | 2605 |
    | Baseline / 4 | 17147 | #101 Mistress L1 | Left | Lair | none |
    | Baseline / 7 | 14373 | #20 Troll L5 | Rebel | Hunger | 1777, 5309 |
    | Baseline / 10 | 8281 | #21 Troll L5 | Rebel | Hunger | none |
    | Candidate / 6 | 9551 | #83 Dark Elf L1 | Left | Lair | none |
    | Candidate / 6 | 10575 | #85 Troll L1 | Left | Lair | none |
    | Candidate / 7 | 7033 | #19 Troll L4 | Rebel | Pay | 1589 |
    | Candidate / 7 | 7049 | #15 Goblin L4 | Rebel | Pay | 1249, 1481, 3409, 7041 |
    | Candidate / 7 | 9481 | #27 Goblin L4 | Rebel | Pay | 1249, 1481 |
    | Candidate / 7 | 9497 | #16 Goblin L4 | Rebel | Pay | 1589, 3409, 7041 |
    | Candidate / 7 | 16857 | #20 Troll L3 | Rebel | Hunger | none |
    | Candidate / 8 | 7105 | #18 Warlock L3 | Rebel | Pay | none |
    | Candidate / 8 | 7213 | #16 Goblin L4 | Rebel | Pay | 2321, 6777 |
    | Candidate / 8 | 15311 | #21 Troll L4 | Left | Hunger / saturated Lair | 2365 |
    Seeds 1, 2, 5 and 9 have no defections in either run. Changed counts are
    seed 3: 3 to 0; seed 4: 1 to 0; seed 6: 0 to 2; seed 7: 1 to 5;
    seed 8: 0 to 3; seed 10: 1 to 0. Leading Pay grievances rise from three
    to six, Lair from one to two, Hunger stays two; #21 also has Pay distress.
    **What defence interrupted.** Six of ten candidate defectors were drafted
    for defence; four never were. Work cutoffs include baseline seed 3 #17
    Research at t3225; candidate seed 7 #27 assigned Train at t1249 / AtWork
    at t1481, #19 Manufacture at t1589, #16 Train at t3409; candidate seed 8
    #16 Train at t2321 and #21 Train at t2365. Candidate seed 7 #16 was
    SeekingFood at t1589 (raw HungerNeed 1); #19 was manufacturing with raw
    need 1. Both recovered to zero at t1761 and t1839, before the failed pay
    cycle at t4800. Baseline seed 7 #20 was also lifted while FetchingChicken
    at t1777 (raw need 3), recovering to zero at t1924.
    Raw HungerNeed is not always the visible Hungry cue: the flower builder
    uses the Eating category when Content and the largest Hunger grievance
    when non-Happy. These diagnostic values are not proposed bot inputs.
    Two drafts nevertheless show visible distress: candidate seed 7 #15 at
    t7041 was Leaving, state 194, Angry, Hunger 0, WageOwed 575, with two pay
    failures and a rebellion countdown already running since t7019; it defects
    at t7049. Candidate seed 8 #16 at t6777 was Idle, state 6, Unhappy,
    Hunger 0, WageOwed 575, with two pay failures. No sampled state was
    CollectWages. Candidate seed 7 #16 at t7041 was Content, Hunger 0 and
    owed zero wages, so not every creature in that party was distressed.
    **Pay failures precede the distressed drafts.** All six candidate Pay rebels
    encountered empty Treasuries. Seed 7 #19 sought pay at t4800, missed at
    t4863 and found the Treasury empty at t4864 (baseline paid t4882); #15
    sought t4823, missed t4863, empty t4864 (baseline paid t4847). #27 found
    it empty at t7241/7287 (baseline paid t7780); #16 at t7222/7226 (baseline
    paid t7393). Seed 8 #18 sought t4800, missed t4893, empty t4894 (baseline
    paid t4873); #16 found it empty t4936/4940 (baseline paid t4900), ate at
    t7180 with need zero, then began Pay rebellion at t7183 and defected t7213.
    These misses were not caused by interrupting wage collection at those
    later defence drafts. Baseline seed 3 also had an empty Treasury: #17 at
    t4861/4865, #27 after partial payment at t4836 left 84 unpaid, then empty
    t4837/4841, and #16 at t4856/4918. Their candidate counterparts were paid
    at t5009, t5176 and t5146, before the baseline's approximately t7000
    defections. Candidate #17 and #27 later died at t8248/8484, after payment.
    **Other losses and timing limits.** Candidate seed 6 #83 sought a Lair at
    t7823, interrupted by a road post at t7841, not defence. #85 sought a Lair
    at t8190/8414, began leaving at t9231, was lifted for a door assault at
    t9561, restarted leaving t9951 and left t10575. Neither was drafted for
    defence. Their baseline IDs identify a Guard and Thief belonging to player
    1, so these diverged spawn IDs must not be matched as the same individuals.
    Candidate seed 7 #20 is the same Troll as the baseline Hunger rebel. It had
    no candidate defence drafts; late trap-assault t16521 and reach t16765 lifts
    were offensive. Food-sought steps stayed zero with distant Hatcheries.
    Candidate seed 8 #21's only defence draft was t2365; no hand pickup occurred
    from t6733 to t14401 while needs declined (reset t11199, Unhappy Lair
    t11707, Angry Lair t12219). At t14931 Hunger and Lair were 65533 and Pay
    54360; it left t15311. Late feed-labelled lifts at t14401/14489/14577 and
    a door assault at t14821 were not defence. The thought "off rack" does not
    prove torture: no Torture event was found. Baseline #21 was paid t14502
    and ate t15035, recovering food need to zero.
    Nine of ten candidate losses occur before the matching baseline run ends.
    The exception, seed 6 #85, leaves 157 ticks after baseline end t10418,
    but both its leaving intent and restart predate that end. Baseline seed 4's
    Mistress leaves at t17147, after the candidate has won at t11274; this
    comparison is duration-censored. The shared seed 7 Troll is an existing
    Hunger failure. The overall difference cannot be dismissed as noise or
    merely longer games.
    **Step 2 diagnosis: CONFIRMED clone measurements, not DKII.EXE findings.**
    Controls compare base `9a4f4deb7`, corpse-flag-only `e1d84b782`, and the
    unchanged candidate patch identified above. Corpse-only and candidate use
    observation 15; hash/save 570 is unchanged. Diagnostics live under OS-temp
    `dk2-l6b-step-a/mining-audit`: `mining-summary.json`,
    `worker-duration-summary.json`, `gold-graph-results.json` and
    `gold-fallback-paths.json`. Each corpse-control extension to t5001 matches
    its full t5000 prefix; NoResult is the expected diagnostic cutoff. Base,
    candidate, controller and grid replays match all 5,002 hashes through t5001.
    The reviewer cleared the diagnosis with the causal limits below. These are
    diagnostics, not a new policy run; the earlier six-suite counts remain
    historical verification, not fresh test results for this report.
    | Seed / policy | Cash t4800 | Cash t5000 | Mined t5000 |
    |---|---:|---:|---:|
    | 7 / base | 55,263 | 49,953 | 97,236 |
    | 7 / corpse only | 34,346 | 39,292 | 88,236 |
    | 7 / candidate | 2,258 | 0 | 33,000 |
    | 8 / base | 39,971 | 44,528 | 91,636 |
    | 8 / corpse only | 26,124 | 27,000 | 78,000 |
    | 8 / candidate | 1,644 | 0 | 33,000 |
    Corpse-only seed 7 mines 33,000 from the starter, 12,000 west and 43,236
    east; seed 8 mines 33,000 starter and 45,000 west. Both candidates mine
    only the starter. The flag changes the trajectory but alone does not
    reproduce the mining collapse.
    **Mining work dries up.** The following window is 1200 <= t < 5000,
    3,800 ticks. Assigned gold means a resolved MineGold entry or work state
    25/26, excluding hand and possession. Work is actual state-26 occupancy,
    not mining strikes. Durations are Imp-ticks unless stated otherwise.
    | Seed / policy | Assigned gold | Work | Unique gold Imps | Peak | Ticks with any gold Imp | Gold mark tile-ticks | Non-gold mark tile-ticks |
    |---|---:|---:|---:|---:|---:|---:|---:|
    | 7 / base | 4,208 | 811 | 19 | 8 | 1,353 | 3,795 | 30,736 |
    | 7 / candidate | 673 | 200 | 5 | 5 | 345 | 874 | 28,904 |
    | 8 / base | 2,869 | 543 | 15 | 5 | 1,319 | 2,029 | 33,175 |
    | 8 / candidate | 0 | 0 | 0 | 0 | 0 | 0 | 29,706 |
    Base starts secondary fields at t3457 (3,81) and t3909 (4,81), seeds 7/8.
    Candidate secondary-field cache is null throughout t5000; secondary opened
    stays false, the mark limit stays eight, and neither the twelve-mark boost
    nor its two extra Imp births occurs. Base first exceeds 33,000 mined at
    t3526/t3356. Seed 7 exhausts the starter at t1599 candidate / t1657 base;
    seed 8 exhausts it at t1108 in both, before the first defence divergence.
    **Observed divergence and the later recovery gap.** First commands diverge
    at t1249/t1237, seeds 7/8: base picks up Troll 19; candidate gathers Goblins
    15 and 27. Exact journals first differ in world hash at t1250/t1238.
    Seed 7's first non-hand tag drift is t1349: base tags (46,70) while the
    candidate waits at the eight-mark cap; at t1353 candidate tags earth
    (46,70), base gold (47,73). Seed 8's earliest economic-choice drift is
    t1497: base Troll pickup plus mana spell, candidate Imp Reach (40,79);
    candidate drops the Imp, casts and tags at t1501. This does not isolate
    the complete causal chain from party identity to initial digging drift.
    Independent review reproduced 160 minimum-cost graph checks with zero
    mismatches. Candidate seed 7 has a known safe unblocked path from own
    floor (10,79) to gold (3,80) at t4001/4401/4801: cost 40, seven earth tiles
    plus gold. Seed 8 has one from (9,79) at t3201 through t4801: cost 35,
    six earth plus gold. Every approached solid tile is known, neutral, diggable,
    safe and unabandoned; the source is safe own floor. Relaxing GoldSafe, owner
    or abandoned checks does not reduce
    the minimum. `GoldRoutes` caps primary search at 30; `SecondGoldField`
    allows 40 only with a primary. Thus primary stays null and the secondary
    search is never reached. This establishes a later recovery gap, not the
    initial causal chain or an accepted fix. Cache clearing is a code
    possibility, not an observed cause.
    **Hand service and expenditure do not explain it on their own.**
    | Measure, base / candidate | Seed 7 | Seed 8 |
    |---|---:|---:|
    | Any item held, ticks | 282 / 196 | 295 / 369 |
    | Defence party held, ticks | 28 / 16 | 28 / 28 |
    | Defence service decisions skipping Bank/Reach/Work | 20 / 8 | 21 / 14 |
    | Actual Imp drops | 79 / 53 | 80 / 118 |
    | Gold-store pickups | 2 / 0 | 13 / 7 |
    All candidate parties drop on the next four-tick decision, without an
    extra gather decision; baseline seed 7 has one extra twelve-tick hold.
    This is not general defence-hand starvation. Candidate seed 8 defers room
    checks at t2321 (three pickups) and t2325 (three drops), then reports all
    listed rooms owned and none outgrown at t2329. No missed build is proved;
    room and digging work still runs beside defence, including Workshop t1337.
    No eligible Imp drop or gold pickup is proved forgone because of defence;
    these counts do not measure counterfactual profit.
    | Spending, same window | Base 7 | Candidate 7 | Base 8 | Candidate 8 |
    |---|---:|---:|---:|---:|
    | Actual room charges | 19,000 | 14,100 | 24,500 | 19,600 |
    | Blueprint charges | 6,000 | 4,000 | 5,000 | 5,000 |
    | Wages | 8,625 | 5,553 | 9,300 | 6,234 |
    | Displayed training bundles (four charges) | 5,460 | 5,020 | 4,140 | 2,300 |
    | Gold-store transfers | 1,236 | 0 | 10,836 | 6,364 |
    Training bundles are not exact expense because of counter resets and
    window boundaries. Store pickups transfer gold, not spend it; Create Imp
    costs mana. No actual increase in candidate expenditure is evidenced.
    **Historical Step A and later retry.** The visible-needs guard and restored
    coordinated-defence trial are measured in step 28; the guard covers initial
    and subsequent gathering but not every retained transport/care path.
    The trial is rejected and uncommitted. The narrow cost-40 recovery proposal
    is superseded by the separate accepted mining hardening in step 27.
27. **Frozen mining hardening: accepted under the owner's explanatory exception.**
    The owner selected the first frozen policy under revised gates and permits
    an explained non-persistent-stall exception. Canonical gates pass; the
    corpse-filter-off perturbation still numerically fails 90%. Independent
    review supports the exception on the verified accounting and worker evidence
    below. The change is accepted for the hardening commit; no commit is claimed
    here. This is keeper
    policy, not a new claim about DKII.EXE. Hash/save 574 and observation schema
    15 remain unchanged. Step A is proposed and parked.
    **Source and reproduction.** The clean upstream merge is `d667ac773`.
    `approved-574-restore-proof.json` verifies the 22-entry frozen snapshot,
    review SHA-256 `eab8fbd4d67485f0189b4acf63eefcbb67f74c90562b426148e4d5583201a853`.
    Every AI policy byte matches it. The only four diagnostic/test file deltas
    remove two exploratory lifecycle expectations and add report-only marked
    gold diagnostics; no bot reads those counters. Tested and restored review
    SHA-256: `f7252d57aea9a3d425e0a1e552c745040e622b4fdebf97edd7b6c07ca56b0912`.
    All 31 full reruns exactly match their earlier frozen-policy hash histories;
    all 20 extended probes match the previous probe prefixes through t5000.
    All 51 journals have hash 574 headers. The extended failure is new t10000
    evidence, not a restoration mismatch. The later survey-lifecycle trial was
    rejected and removed; its results do not describe this candidate.
    **Policy.** One ranked gold-front planner has no route-cost cap, opening
    deadline or primary-before-secondary dependency. Visibility, safety,
    ownership, doors and terrain restrictions remain. Stalled fields are demoted
    as a whole; stationary assigned workers do not prove progress. Visible cash
    reserve, wage bill and recent cash-flow proxy scale workers and digging.
    The bot does not observe cumulative mined income. Blind surveying and general
    frontier recovery remain available; an occupied Hand is serviced first.
    Timed survey recalls remain in this frozen policy.
    **Coverage and metrics.** The old 49-row matrix contains 31 distinct
    level/actual-seed cases; its 36 lower-level rows contain 18. Q909 owns the
    alias/explicit-seed issue: duplicate alias cases have identical complete
    hash histories in both frozen controls. The harness is unchanged.
    Gold below is cumulative `gold_mined`, not wallet cash or floor overflow.
    Defections include departures and enemy conversions. Post-opening idle
    counts reachable gold with no known gold tag and no actual mining worker,
    starting at the first actual mining tick. Independent read-only diagnostics
    also count tagged gold with no actual mining worker: marked-unworked totals
    and post-opening totals. They are reported, not acceptance gates; a tag can
    suppress idle-gold despite poor throughput.
    **Owner's revised gates.** In each Level 6b variant the worst t10000 mined
    total must reach 90% of its median. Every game's post-opening idle-gold must
    be at most 250 ticks. Canonical 6b wins and defections must not worsen from
    base. The owner explicitly accepts the two known lower-level lair departures
    and the Level 6a t10000 gold reduction, with follow-up rather than policy
    changes here.
    | Group | Wins base / candidate | Defections base / candidate | Actions base / candidate |
    |---|---:|---:|---:|
    | 6b | 8/10 / 9/10 | 8 / 3 | 21,702 / 28,544 |
    | 6a | 3/3 / 3/3 | 0 / 0 | 4,769 / 5,737 |
    | Levels 1-5, distinct | 18/18 / 18/18 | 0 / 2 | 16,415 / 17,818 |
    Baseline 6b seed 3 includes six enemy conversions and two departures.
    Candidate 6b seed 7 ends ControllerLimited; the baseline Lord-gate defeat
    is a different failure mode. Its 101,582 terminal gold display is wallet
    cash, not cumulative mining. Admitted 6b actions rise 31.5%; seed 10 rises
    from 1,413 to 3,742. These remain reported costs, not cap-only acceptance.
    **Every distinct full game.** Each paired value is base / candidate.
    Marked-unworked is candidate total / post-opening; base did not record it.
    Artifacts: `approved-574-measurements.json`, `approved-574-comparison.json`
    and `approved-574-per-game.md` in OS-temp `dk2-l6b-fallback`.
    | Level / seed | Result | Mined t5000 | Mined t10000 | Actions | Post-opening idle | Marked-unworked total / post |
    |---|---|---:|---:|---:|---:|---:|
    | 6b/1 | Won | 107,781 / 87,000 | 130,090 / 135,000 | 2,605 / 3,109 | 1,685 / 206 | 11,300 / 11,056 |
    | 6b/2 | Won | 74,090 / 109,236 | 147,000 / 151,017 | 2,234 / 2,628 | 522 / 138 | 10,649 / 10,624 |
    | 6b/3 | Won | 33,000 / 113,163 | 33,000 / 135,000 | 2,346 / 3,068 | 20,980 / 144 | 11,433 / 11,380 |
    | 6b/4 | Won | 82,017 / 98,781 | 136,545 / 135,000 | 2,236 / 2,816 | 1,403 / 181 | 7,570 / 7,538 |
    | 6b/5 | Won | 84,000 / 104,472 | 138,000 / 138,000 | 2,642 / 2,272 | 1,110 / 102 | 6,740 / 6,688 |
    | 6b/6 | Won | 92,472 / 126,599 | 139,545 / 137,290 | 3,069 / 2,815 | 1,554 / 175 | 7,968 / 7,812 |
    | 6b/7 | ControllerLimited | 79,672 / 93,272 | 127,363 / 143,945 | 2,212 / 3,432 | 4,604 / 186 | 9,105 / 8,842 |
    | 6b/8 | Won | 61,909 / 105,000 | 143,726 / 144,000 | 1,640 / 2,177 | 462 / 189 | 10,162 / 10,052 |
    | 6b/9 | Won | 84,000 / 106,854 | 119,290 / 135,000 | 1,305 / 2,485 | 1,180 / 140 | 8,104 / 8,073 |
    | 6b/10 | Won | 79,545 / 87,000 | 139,471 / 150,000 | 1,413 / 3,742 | 757 / 188 | 9,434 / 9,409 |
    | 6a/1 | Won | 105,435 / 89,187 | 156,435 / 107,187 | 1,649 / 1,862 | 354 / 85 | 3,262 / 3,245 |
    | 6a/2 | Won | 100,657 / 106,836 | 121,657 / 130,836 | 1,544 / 2,071 | 386 / 201 | 7,332 / 7,315 |
    | 6a/3 | Won | 101,900 / 103,312 | 158,900 / 121,221 | 1,576 / 1,804 | 1,218 / 152 | 5,850 / 5,833 |
    | 5/1 | Won | 101,181 / 99,000 | 165,000 / 165,000 | 1,935 / 1,307 | 1,332 / 116 | 4,553 / 4,426 |
    | 5/2 | Won | 96,000 / 96,272 | 165,000 / 165,000 | 1,225 / 1,421 | 1,053 / 188 | 3,714 / 3,678 |
    | 5/3 | Won | 96,000 / 104,909 | 165,000 / 165,000 | 1,369 / 1,428 | 875 / 186 | 3,616 / 3,485 |
    | 5/4 | Won | 105,818 / 120,000 | 165,000 / 165,000 | 1,256 / 1,240 | 976 / 117 | 3,658 / 3,595 |
    | 5/5 | Won | 86,727 / 98,909 | 165,000 / 165,000 | 1,187 / 1,198 | 969 / 127 | 4,417 / 4,293 |
    | 5/6 | Won | 103,090 / 103,962 | 165,000 / 165,000 | 1,118 / 1,830 | 735 / 162 | 3,706 / 3,575 |
    | 4/1 | Won | 125,599 / 121,725 | 279,000 / 270,000 | 1,490 / 1,874 | 247 / 60 | 8,029 / 7,889 |
    | 4/2 | Won | 118,090 / 160,635 | 221,163 / 279,000 | 1,657 / 1,607 | 256 / 86 | 6,924 / 6,775 |
    | 4/3 | Won | 119,677 / 130,545 | 264,641 / 276,000 | 1,694 / 1,318 | 151 / 50 | 7,106 / 7,006 |
    | 1/1 | Won | 23,360 / 24,717 | 23,360 / 24,717 | 183 / 254 | 937 / 37 | 876 / 871 |
    | 1/2 | Won | 26,973 / 24,952 | 26,973 / 24,952 | 185 / 232 | 284 / 19 | 1,384 / 1,379 |
    | 1/3 | Won | 22,989 / 26,792 | 22,989 / 26,792 | 177 / 311 | 336 / 62 | 1,136 / 1,131 |
    | 2/1 | Won | 49,313 / 42,873 | 49,313 / 42,873 | 343 / 469 | 187 / 37 | 1,440 / 1,292 |
    | 2/2 | Won | 52,244 / 23,822 | 52,244 / 23,822 | 344 / 471 | 199 / 58 | 1,657 / 1,499 |
    | 2/3 | Won | 50,387 / 29,184 | 50,387 / 29,184 | 358 / 453 | 627 / 46 | 1,427 / 1,299 |
    | 3/1 | Won | 55,144 / 46,106 | 55,144 / 46,106 | 663 / 819 | 715 / 33 | 1,626 / 1,351 |
    | 3/2 | Won | 49,233 / 55,073 | 49,233 / 55,073 | 596 / 770 | 1,428 / 20 | 1,788 / 1,581 |
    | 3/3 | Won | 47,400 / 48,905 | 47,400 / 48,905 | 635 / 816 | 1,187 / 48 | 1,212 / 1,038 |
    Canonical marked-unworked totals range from 876 to 11,433 ticks;
    these are diagnostic observations, not a new failure threshold.
    **Extended perturbations.** Step A remains a temporary probe only.
    Gold is measured by t10000 or the actual terminal tick. Step A seed 9
    is Defeated at t8767 with terminal mined gold 138,000; it does not reach
    t10000. The other nine Step A cases and all corpse-off cases end NoResult
    at the deliberate t10001 cutoff. These are bounded probes, not full-game
    wins. Actions, idle and marked-unworked counters stop at each listed tick.
    **Step A probe.** Source: `approved-probe-step-a-574-measurements.json`.
    | Seed | Stop / tick | Mined t5000 | Mined by t10000 or terminal | Actions | Post-opening idle | Marked-unworked total / post |
    |---:|---|---:|---:|---:|---:|---:|
    | 1 | NoResult / 10001 | 102,818 | 140,781 | 1,901 | 123 | 3,772 / 3,528 |
    | 2 | NoResult / 10001 | 117,000 | 150,000 | 2,158 | 125 | 3,115 / 3,090 |
    | 3 | NoResult / 10001 | 104,653 | 135,000 | 1,757 | 106 | 3,670 / 3,617 |
    | 4 | NoResult / 10001 | 100,236 | 150,309 | 1,753 | 118 | 6,117 / 6,085 |
    | 5 | NoResult / 10001 | 90,708 | 135,000 | 1,549 | 111 | 4,682 / 4,630 |
    | 6 | NoResult / 10001 | 98,672 | 135,000 | 1,942 | 141 | 6,290 / 6,134 |
    | 7 | NoResult / 10001 | 103,545 | 135,000 | 1,510 | 96 | 4,705 / 4,442 |
    | 8 | NoResult / 10001 | 93,000 | 151,545 | 2,076 | 160 | 4,618 / 4,508 |
    | 9 | Defeated / 8767 | 100,981 | 138,000 | 1,652 | 99 | 6,061 / 6,030 |
    | 10 | NoResult / 10001 | 91,854 | 141,618 | 2,005 | 101 | 5,114 / 5,089 |
    **Corpse-filter-off probe.** Source: `approved-probe-corpse-off-574-measurements.json`.
    | Seed | Stop / tick | Mined t5000 | Mined by t10000 or terminal | Actions | Post-opening idle | Marked-unworked total / post |
    |---:|---|---:|---:|---:|---:|---:|
    | 1 | NoResult / 10001 | 105,399 | 162,000 | 2,002 | 132 | 6,735 / 6,491 |
    | 2 | NoResult / 10001 | 87,000 | 140,290 | 2,147 | 200 | 5,528 / 5,503 |
    | 3 | NoResult / 10001 | 99,000 | 142,545 | 1,909 | 113 | 6,471 / 6,418 |
    | 4 | NoResult / 10001 | 102,309 | 136,545 | 1,940 | 106 | 4,853 / 4,821 |
    | 5 | NoResult / 10001 | 113,163 | 150,000 | 2,084 | 137 | 4,702 / 4,650 |
    | 6 | NoResult / 10001 | 87,000 | 127,684 | 2,217 | 63 | 8,225 / 8,069 |
    | 7 | NoResult / 10001 | 122,508 | 136,545 | 1,804 | 100 | 2,705 / 2,442 |
    | 8 | NoResult / 10001 | 102,309 | 135,000 | 1,965 | 138 | 3,867 / 3,757 |
    | 9 | NoResult / 10001 | 98,883 | 112,338 | 1,561 | 112 | 3,376 / 3,345 |
    | 10 | NoResult / 10001 | 94,981 | 135,000 | 2,181 | 111 | 3,258 / 3,233 |
    | Variant | Minimum mined t10000 or terminal | Median | Minimum / median | 90% gate | Maximum post-opening idle | 250-tick gate |
    |---|---:|---:|---:|---|---:|---|
    | Canonical | 135,000 | 137,645 | 98.08% | PASS | 206 | PASS |
    | Step A probe | 135,000 | 139,390.5 | 96.85% | PASS* | 160 | PASS |
    | Corpse-filter-off probe | 112,338 | 136,545 | 82.27% | FAIL | 200 | PASS |
    *Step A's early terminal seed does not set the minimum. Excluding that
    row gives median 140,781 and 95.89%, still passing; it does not establish
    a full-game outcome. Corpse-off seed 9 sets the failed gold minimum,
    despite 112 post-opening idle ticks and 3,376/3,345 marked-unworked
    total/post ticks. Its numerical 90% failure remains visible; the owner's
    explained non-persistent-stall exception is supported below.
    **Corpse-off seed 9: accepted explanation of the numerical failure.**
    It alone falls below that variant's 122,890.5 threshold. The established
    mined-event metric remains unchanged:
    `112,338 = 135,000 canonical - 16,662 floor overflow - 6,000 unmined gold`.
    Ticks in this audit are event/input ticks; the completed world tick is one higher.
    | Field | Corpse-off gross / credited / slabs | Canonical gross / credited / slabs |
    |---|---:|---:|
    | Starter | 33,000 / 16,338 / 11 | 33,000 / 33,000 / 11 |
    | Eastern | 48,000 / 48,000 / 16 | 54,000 / 54,000 / 18 |
    | Western | 48,000 / 48,000 / 16 | 48,000 / 48,000 / 16 |
    Full own Imps #2, #56 and #57 spill 16,662 freshly excavated gold onto the
    floor at t1191-1348; it is not credited by `gold_mined`. The two remaining
    3,000 eastern slabs, (64,59)/(64,60), are known from observation t1305 but
    never tagged in corpse-off. Enemy trap (62,53), reach 7, appears in its
    observation t3457 (event t3456), versus canonical t3889 (event t3888).
    The slabs' squared distances 40/53 are below the existing conservative
    7.5-tile exclusion squared, 56.25. Canonical tags them at t3729/t3785 and
    mines both before learning of the trap; corpse-off already knows the trap
    and excludes both under unchanged safety rules.
    Corpse-off depletes 43 safe worked slabs by the last credited strike t5590;
    canonical depletes 45 by t6434. After the two trailing mining-work animation
    ticks, t5593-10000 has no actual miner, no observed marked gold and no
    eligible known safe gold. The bot still acts: 106 Reach and 32 gold-survey
    interventions after t5590; Hand occupancy is 7.7%, versus control 10.2%.
    This tail is not a persistently stalled safe marked front.
    | Seed 9 diagnostic through event t10000 | Corpse-off | Canonical control |
    |---|---:|---:|
    | Idle-gold total / post-opening | 116 / 112 | Not recomputed by the worker audit |
    | Marked-unworked total / post-opening | 3,376 / 3,345 | 3,717 / 3,686 |
    | Longest marked-unworked span | 198, t1435-1632 | 246, t4271-4516 |
    | Last actual mining-work event | 5592 | 6437 |
    These marked-unworked totals are real allocation delays, not absolutely
    low counts or uninterrupted mining. The longest corpse-off pause is
    198 ticks with the front visibly marked. Imp #57 delivers at t1435,
    empties its cargo at t1458 and takes the return MineGold route at t1459.
    At t1471, `claimed_on_the_way` preempts it with ClaimFreshlyDug, followed
    by further Claim jobs. It is not a bot cancellation, flight or death.
    At t1500 other workers dig an enemy wall, travel to attack/reinforce, or
    claim; at t1600 there are three Claim workers, one Claim traveler, one
    Dig traveler, two Idle and one FetchingGold. Imps #1/#4 retake the marked
    front at t1627/1628, actual mining resumes t1633 and credited gold t1635.
    The interval has 1,502 Imp-ticks: 608 moving to jobs, 646 doing other work,
    79 delivering, 118 idle and 51 fetching gold. This is finite preemption
    and recovery, not proof of optimal allocation or a persistent planner cliff.
    **Imp population and actual mining, 500-event bins.** Mining columns are
    ticks with any actual miner / summed actual-miner Imp-ticks.
    | Events | Off Imps | Off mining ticks / Imp-ticks | Canonical Imps | Canonical mining ticks / Imp-ticks |
    |---|---:|---:|---:|---:|
    | 0-499 | 4 | 0 / 0 | 4 | 0 / 0 |
    | 500-999 | 4 | 38 / 44 | 4 | 38 / 44 |
    | 1000-1499 | 4-7 | 142 / 176 | 4-6 | 93 / 93 |
    | 1500-1999 | 7-10 | 51 / 61 | 6-8 | 136 / 161 |
    | 2000-2499 | 10-12 | 123 / 149 | 8-11 | 0 / 0 |
    | 2500-2999 | 9-12 | 107 / 122 | 11-13 | 85 / 108 |
    | 3000-3499 | 10-11 | 130 / 164 | 13-15 | 182 / 214 |
    | 3500-3999 | 11-14 | 68 / 69 | 14-15 | 175 / 217 |
    | 4000-4499 | 14-15 | 146 / 162 | 14-15 | 44 / 45 |
    | 4500-4999 | 15 | 57 / 57 | 14-15 | 85 / 86 |
    | 5000-5499 | 15 | 93 / 94 | 15 | 116 / 164 |
    | 5500-5999 | 14-15 | 18 / 18 | 15 | 43 / 43 |
    | 6000-6499 | 15 | 0 / 0 | 14-15 | 30 / 30 |
    | 6500-6999 | 15 | 0 / 0 | 15 | 0 / 0 |
    | 7000-7499 | 15 | 0 / 0 | 15 | 0 / 0 |
    | 7500-7999 | 15 | 0 / 0 | 15 | 0 / 0 |
    | 8000-8499 | 14-15 | 0 / 0 | 15 | 0 / 0 |
    | 8500-8999 | 15 | 0 / 0 | 15 | 0 / 0 |
    | 9000-9499 | 15 | 0 / 0 | 15 | 0 / 0 |
    | 9500-9999 | 15 | 0 / 0 | 15 | 0 / 0 |
    Corpse-off begins with four Imps, reaches 12 at t2301, falls to nine
    after deaths at t2646/t2668/t2796, and reaches 15 at t4001. Later dips
    to 14 last t5862-5864 and t8243-8244, with replacements at t5865/t8245.
    Sixteen creations plus the initial four, minus five deaths, leave 15;
    the late income gap is not a collapsed workforce.
    Sources under OS-temp `dk2-l6b-fallback/step27-review/corpse-off-seed9`:
    `gold-summary.json`, `workers/findings.md`, `workers/worker-summary.json`,
    `workers/worker-activity-summary.json`, timing traces, and
    `bot/worker57-gap-transition.json`. Both worker replays match all 10,002
    hashes with no inspection mutation; separate timing replays match those
    prefixes and verify unchanged hashes at every observation inspection.
    Independent review supports the owner's explanatory exception on this
    evidence. The 82.27% numeric failure remains; neither the metric nor the
    frozen AI policy is changed.

    **Frozen-policy forensics from the matching earlier runs.** These are
    clone observations, with the causal limits below.
    **The 87,000 plateaus.** Each case exhausts 33,000 starter plus 54,000
    eastern gold, with no western mining by t5000. Idle ticks are exact counts
    within the stated plateau windows, not the whole-game counter.
    | Old variant / seed | Plateau window | Idle-gold ticks | First western tag | Next mining |
    |---|---|---:|---:|---:|
    | Frozen canonical / 1 | t3561-5000 | 12 | t4873 | t5232 |
    | Frozen canonical / 10 | t3904-5000 | 16 | t4589 | t5144 |
    | Corpse-filter-off / 2 | t3637-5000 | 4 | t4969 | Not recorded before probe ends t5001 |
    | Corpse-filter-off / 6 | t4190-5000 | 4 | t4193 | Unworked through t5000 |
    The controller keeps surveying, claiming and digging during these windows.
    Counts below cover each window; pickups and drops are separate actions.
    | Old variant / seed | Pickups / drops | Tags | Gold surveys | Scout interventions | Imp births | Mining-worker deliveries |
    |---|---:|---:|---:|---:|---:|---:|
    | Frozen canonical / 1 | 33 / 33 | 88 | 16 | 8 | 3 | 1 |
    | Frozen canonical / 10 | 35 / 35 | 42 | 11 | 8 | 0 | 1 |
    | Corpse-filter-off / 2 | 44 / 44 | 84 | 20 | 12 | 0 | 1 |
    | Corpse-filter-off / 6 | 49 / 49 | 57 | 9 | 9 | 0 | 0 |
    Corpse-off seed 6 also has 28 acted Reach interventions toward the northern
    objective, including claims, trap withdrawal and enemy-door work. Three
    cases tag western gold late; that fourth case tags it promptly but leaves
    it unworked. Low idle-gold counts miss these transition gaps. Logs do not
    isolate one cause or show whether another route was unseen, unsafe or
    disconnected. In the older Step A probes, all ten exceed 87,000 by t5000:
    their passages through 87,000 are transient, with 8-1,351 ticks to the next
    increment. Source: OS-temp `step27-review/plateau/README.md` and its JSON
    summaries, including `step-a-transients.json`.
    **Level 6a t10000 gold.** Each pair is base / frozen candidate.
    | Seed | `gold_mined` | Floor overflow | Gross extraction |
    |---:|---:|---:|---:|
    | 1 | 156,435 / 107,187 | 2,565 / 18,813 | 159,000 / 126,000 |
    | 2 | 121,657 / 130,836 | 7,343 / 1,164 | 129,000 / 132,000 |
    | 3 | 158,900 / 121,221 | 6,100 / 4,688 | 165,000 / 125,909 |
    Gross adds only excavation overflow placed on the floor, excluding later
    cargo drops; `gold_mined` remains the gate metric. By t10000, seed 1
    misses the 30,000 eastern field and one 3,000 loner: gross falls 33,000,
    while 16,248 extra overflow makes the mined-event reduction 49,248.
    Seed 2 extracts 3,000 more gross and spills 6,179 less, raising its
    mined-event total by 9,179. Seed 3 misses 30,000 eastern, 6,000 far
    northwest, a 3,000 eastern loner and 91 from the final western slab:
    gross falls 39,091, partly offset by 1,412 less overflow, leaving a
    mined-event reduction of 37,679. It has no extraction between t3458 and
    t9283; its sampled known-reachable-gold counter is unchanged from t3500
    to t9200. These counters do not distinguish unseen, unsafe or disconnected
    routes. Seed 1's survey drop at (11,13),
    t3193, is recalled at t3229; western gold is tagged at t6785. Seed 3's
    (13,13) drop at t3709 is recalled at t3741, with another dwell at (47,12);
    western gold is tagged at t9261. Threat recalls also occur. These traces
    document the accepted survey-recall follow-up; they do not prove known safe
    gold was rejected. Sources: `step27-review/level6a/level6a-analysis.json` and
    `survey-lifecycle-evidence.json` under `dk2-l6b-fallback`.
    **Known lower-level lair departures.** Event ticks below precede the completed
    world's tick by one. Counts include living owned creatures, excluding corpses.
    | Case / departed creature | Event tick | Roster before / after | Imps | Needs bed before / after | Built lair / occupied beds |
    |---|---:|---:|---:|---:|---:|
    | Level 5 seed 3 / Dark Elf #46 L1 | 6391 | 25 / 24 | 10 | 12 / 11 | 18 / 11 |
    | Level 4 seed 2 / Dark Elf #65 L1 | 11559 | 40 / 39 | 20 | 20 / 19 | 27 / 19 |
    Both had free bed places but never acquired a bed. The initial lair journey
    was reset by a Wooden Bridge build at t4502 (Level 5) or trap blueprint at
    t8137 (Level 4); repeated recovery lifts later interrupted travel.
    | Case | Actual miners immediately before / after departure | Mining Imp-ticks in preceding 100 ticks | Imp allocation immediately after departure |
    |---|---:|---:|---|
    | Level 5 seed 3 | 0 / 0 | 33 | 5 delivering gold; 2 moving to Claim; 1 moving to MineGold; 1 moving to AttackTile; 1 fleeing |
    | Level 4 seed 2 | 0 / 0 | 0 | 6 moving to Claim; 1 moving to DigEnemyWall; 8 fleeing; 2 withdrawing; 2 idle; 1 delivering gold |
    Immediately before each departure, one worker that subsequently moved to
    AttackTile (Level 5) or Claim (Level 4) was Idle; other allocations match.
    Level 5's preceding window has actual mining on 31 ticks, with at most
    two miners together. Neither exact pre-departure snapshot has an Imp
    targeting a built lair tile. Existing completed lairs already have spare
    capacity; these counts do not establish mining allocation as the cause.
    The owner explicitly accepts these Level 5 seed 3 and Level 4 seed 2
    departures here; R86 is future work, not implemented in this change.
    Exact replay prefixes match 6,395/11,563 hashes, respectively, with 208
    inspected snapshots each and no inspection mutation. This is not an
    executed counterfactual isolating one exclusive cause. Sources:
    `step27-review/lair/report.md` and `exact-departure-summary.json` under
    `dk2-l6b-fallback`.
    **Verification and verdict.** Release build and canonical restoration
    rebuild: zero warnings or errors. Six suites pass: AI 833; Behavior 805
    with five skips; Simulation 6,390; Presentation 3,628; Tools 241; Core 60.
    `approved-574-tests-*.log` records the suite results. The reviewer has no
    current source objection and independently verifies exact restoration,
    reproduction and the explained non-persistent-stall exception. The owner
    accepts this candidate for the hardening commit under that condition,
    while its corpse-off 82.27% remains a numerical FAIL against 90%. The
    accepted lair cases and Level 6a follow-up are not additional gate failures.
    No commit is claimed here; no lifecycle fix or Step A is delivered.
    Docs and KB gates against the clean merge pass: no budget violations;
    3,160 function records, no findings.

28. **R85 restored on `9280d9c0`: rejected candidate, no commit.**
    **CONFIRMED clone measurements, not DKII.EXE evidence.** This trial restores
    the thirteen-file Step A delta and adds the visible-needs guard for initial
    and subsequent gathering, including near home. The private `needy` bypass
    is removed. It does not guard the entire retained Hand/care flow: a held
    fighter can still be diverted as an unsized single defender, as shown below.
    The strength/quality values in step 26 remain historical tuning on `9a4f4deb7`
    at hash 570; this failed trial does not establish them as proven on `9280d9c0`.
    Hash/save is 574, observation 15. The exact committed base was verified by
    `r85-9280-base-proof.json`; the separate `529d9c106` merge is not in this base.
    The restored patch SHA-256 is
    `98465e272f6deff66c378feada208aad2a914cef77b2e6c8b6b3e23af67e7885`;
    the frozen thirteen-file source snapshot, unchanged after measurement, is
    `51c23b880ebd87372ff139906c5d1fb1b4927477c78d7f1636ecdb2a272dda67`.
    The 31 distinct cases comprise 6b seeds 1-10, 6a seeds 1-3, Levels 1-4
    seeds 1-3 and Level 5 seeds 1-6. They are not the older 49-case matrix.
    Canonical run artifacts are `r85-9280-{source,measurements,comparison,first-changes}.json`,
    `approved-574-measurements.json`, `r85-9280-base-proof.json` and the test logs
    under OS-temp `dk2-l6b-fallback`. Gold uses step 27's cumulative mined measure.
    **Gate verdict: REJECTED.** The reviewer finds two independent failures:
    6a defections rise from zero to fifteen, and the sole 6b loss moves from
    baseline seed 7 to candidate seed 6. The latter was not shown unrelated
    to Step A. Neither unchanged 9/10 aggregate wins nor the action cap waives it.
    | Group | Wins base / candidate | Defections base / candidate | Admitted base / candidate |
    |---|---:|---:|---:|
    | 6b | 9/10 / 9/10 | 3 / 2 | 28,544 / 28,302 |
    | 6a | 3/3 / 3/3 | 0 / 15 | 5,737 / 6,287 |
    | Levels 1-5 | 18/18 / 18/18 | 2 / 1 | 17,818 / 17,436 |
    | Total | 30/31 / 30/31 | 5 / 18 | 52,099 / 52,025 |
    | 6b mined-gold median | Base | Candidate | Retained |
    |---|---:|---:|---:|
    | t5000 | 104,736 | 100,299.5 | 95.764% |
    | t10000 | 137,645 | 135,772.5 | 98.640% |
    Candidate 6b's worst t10000 mined gold is 127,688, 94.046% of its median;
    the maximum per-game post-opening idle total is 214 ticks. These mining gates pass.
    Admitted actions rise 43.2% in 6a seed 1 and 42.3% in 6b seed 6 alongside
    longer games; the per-game action gate is not cleared merely by the 4,096 cap.
    **Every game's result and mining diagnostics.** Each cell is base → candidate.
    Marks are marked-but-unworked gold ticks, total/post-opening; they are
    diagnostics, not strikes or a causal gate. Idle is post-opening idle ticks /
    longest span: visible reachable gold, no known gold tag and no mining worker.
    Reachability uses unbounded known dry cardinal paths, excludes locked/enemy
    doors, visible threats and trap reach, and has no planner-history constraint.
    Opening is the first living unheld unpossessed own worker in mining state;
    post-opening includes that tick. No eligible tick precedes the first observation.
    | Level / seed | Stop / tick | Actions | Marks total/post | Idle post/max | Mined t5000/t10000 |
    |---|---|---:|---|---|---|
    | 1 / 1 | Won 2403 → Won 2296 | 254 → 251 | 876/871 → 891/886 | 37/12 → 53/24 | 24717/24717 → 26224/26224 |
    | 1 / 2 | Won 2256 → Won 2321 | 232 → 231 | 1384/1379 → 1346/1341 | 19/8 → 19/8 | 24952/24952 → 26316/26316 |
    | 1 / 3 | Won 3089 → Won 2522 | 311 → 265 | 1136/1131 → 1050/1045 | 62/24 → 58/20 | 26792/26792 → 25540/25540 |
    | 2 / 1 | Won 3481 → Won 3102 | 469 → 451 | 1440/1292 → 1594/1446 | 37/4 → 41/4 | 42873/42873 → 37930/37930 |
    | 2 / 2 | Won 3674 → Won 3501 | 471 → 427 | 1657/1499 → 1551/1393 | 58/12 → 42/4 | 23822/23822 → 23262/23262 |
    | 2 / 3 | Won 3009 → Won 3280 | 453 → 494 | 1427/1299 → 1523/1395 | 46/12 → 48/12 | 29184/29184 → 27940/27940 |
    | 3 / 1 | Won 4062 → Won 4242 | 819 → 811 | 1626/1351 → 1647/1372 | 33/8 → 24/4 | 46106/46106 → 46106/46106 |
    | 3 / 2 | Won 4452 → Won 4634 | 770 → 758 | 1788/1581 → 1772/1565 | 20/4 → 26/4 | 55073/55073 → 55073/55073 |
    | 3 / 3 | Won 4204 → Won 3842 | 816 → 753 | 1212/1038 → 1181/1007 | 48/20 → 28/4 | 48905/48905 → 51881/51881 |
    | 4 / 1 | Won 13893 → Won 11276 | 1874 → 1485 | 8029/7889 → 6091/5951 | 60/4 → 40/4 | 121725/270000 → 119689/276000 |
    | 4 / 2 | Won 11814 → Won 13824 | 1607 → 1582 | 6924/6775 → 8587/8438 | 86/4 → 66/4 | 160635/279000 → 142198/270000 |
    | 4 / 3 | Won 10379 → Won 12342 | 1318 → 1498 | 7106/7006 → 7735/7635 | 50/4 → 59/4 | 130545/276000 → 146381/270000 |
    | 5 / 1 | Won 16041 → Won 11602 | 1307 → 1425 | 4553/4426 → 4173/4046 | 116/8 → 165/24 | 99000/165000 → 99000/165000 |
    | 5 / 2 | Won 15468 → Won 12545 | 1421 → 1419 | 3714/3678 → 4723/4687 | 188/24 → 153/20 | 96272/165000 → 101945/165000 |
    | 5 / 3 | Won 14344 → Won 14160 | 1428 → 1651 | 3616/3485 → 4812/4681 | 186/24 → 180/24 | 104909/165000 → 95600/165000 |
    | 5 / 4 | Won 9868 → Won 15028 | 1240 → 1284 | 3658/3595 → 4082/4019 | 117/16 → 152/24 | 120000/165000 → 106363/165000 |
    | 5 / 5 | Won 10882 → Won 10450 | 1198 → 1253 | 4417/4293 → 4001/3877 | 127/24 → 180/20 | 98909/165000 → 117000/165000 |
    | 5 / 6 | Won 19128 → Won 13645 | 1830 → 1398 | 3706/3575 → 4286/4155 | 162/16 → 154/20 | 103962/165000 → 93272/165000 |
    | 6a / 1 | Won 11913 → Won 30202 | 1862 → 2666 | 3262/3245 → 5198/5181 | 85/24 → 140/20 | 89187/107187 → 100100/166463 |
    | 6a / 2 | Won 17688 → Won 13330 | 2071 → 1726 | 7332/7315 → 5092/5075 | 201/24 → 134/20 | 106836/130836 → 107010/179010 |
    | 6a / 3 | Won 16683 → Won 23241 | 1804 → 1895 | 5850/5833 → 6122/6105 | 152/24 → 127/24 | 103312/121221 → 92130/92130 |
    | 6b / 1 | Won 22794 → Won 20870 | 3109 → 2871 | 11300/11056 → 12540/12296 | 206/24 → 118/4 | 87000/135000 → 112854/147000 |
    | 6b / 2 | Won 14651 → Won 10674 | 2628 → 2088 | 10649/10624 → 6635/6610 | 138/12 → 152/16 | 109236/151017 → 124090/158909 |
    | 6b / 3 | Won 21205 → Won 20682 | 3068 → 3104 | 11433/11380 → 7986/7933 | 144/10 → 170/4 | 113163/135000 → 92636/135000 |
    | 6b / 4 | Won 15548 → Won 14568 | 2816 → 3099 | 7570/7538 → 6155/6123 | 181/24 → 148/12 | 98781/135000 → 107781/135000 |
    | 6b / 5 | Won 11336 → Won 17285 | 2272 → 2975 | 6740/6688 → 11694/11642 | 102/4 → 86/12 | 104472/138000 → 95472/127688 |
    | 6b / 6 | Won 16744 → ControllerLimited 42037 | 2815 → 4007 | 7968/7812 → 19049/18893 | 175/24 → 214/20 | 126599/137290 → 92327/135000 |
    | 6b / 7 | ControllerLimited 29044 → Won 14906 | 3432 → 2449 | 9105/8842 → 7540/7277 | 186/12 → 163/12 | 93272/143945 → 87927/135000 |
    | 6b / 8 | Won 14264 → Won 14528 | 2177 → 2533 | 10162/10052 → 5645/5535 | 189/20 → 182/20 | 105000/144000 → 104600/150000 |
    | 6b / 9 | Won 16128 → Won 14669 | 2485 → 2495 | 8104/8073 → 8955/8924 | 140/8 → 130/4 | 106854/135000 → 100981/136545 |
    | 6b / 10 | Won 18955 → Won 18148 | 3742 → 2681 | 9434/9409 → 13182/13157 | 188/16 → 128/16 | 87000/150000 → 99618/163854 |
    **First changed decision in every seed.** A first divergence establishes
    timing, not the cause of the eventual outcome. Only differing thought notes
    are shown; the artifact keeps the complete admitted action lists.
    | Level / seed | Decision / first world-hash difference | Base → candidate |
    |---|---:|---|
    | 1 / 1 | 1853 / 1854 | hand: lift a Goblin at (19,28) against the attack at (14,18) (0 defenders, 1 attackers) → hand: attack at (14,18): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+32 of 32; drop at (14,21)) |
    | 1 / 2 | 1557 / 1558 | hand: lift a Goblin at (16,30) against the attack at (14,20) (0 defenders, 2 attackers) → (no differing thought) |
    | 1 / 3 | 1865 / 1866 | hand: lift a Goblin at (11,28) against the attack at (15,21) (0 defenders, 2 attackers) → attack at (15,21): 0 defenders, 2 attackers, strength 0+48 of 64, 3 free: none goes alone |
    | 2 / 1 | 1989 / 1990 | hand: lift a Goblin at (20,36) against the attack at (15,23) (0 defenders, 1 attackers) → hand: attack at (15,23): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+64 of 32; drop at (15,26)) |
    | 2 / 2 | 1925 / 1926 | hand: attack at (15,25): lift a defence party of 1 of 1 (3 defenders, 3 attackers; drop at (15,28)) → gold survey: acted |
    | 2 / 3 | 2421 / 2422 | hand: attack at (13,13): lift a defence party of 4 of 5 (0 defenders, 4 attackers; drop at (11,16)) → dig: mark 1 tiles (1 gold), GoldFirst |
    | 3 / 1 | 869 / 870 | hand: lift a Goblin at (26,32) against the attack at (34,17) (0 defenders, 1 attackers) → attack at (34,17): 0 defenders, 1 attackers, strength 0+16 of 64, 1 free: none goes alone |
    | 3 / 2 | 1153 / 1154 | hand: lift a Goblin at (26,32) against the attack at (12,15) (0 defenders, 1 attackers) → hand: attack at (12,15): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+32 of 32; drop at (16,21)) |
    | 3 / 3 | 957 / 958 | hand: lift a Firefly at (30,38) against the attack at (10,14) (0 defenders, 1 attackers) → hand: attack at (10,14): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+32 of 32; drop at (16,19)) |
    | 4 / 1 | 2369 / 2370 | hand: lift a Troll at (27,54) against the attack at (16,30) (0 defenders, 2 attackers) → hand: attack at (16,30): lift a defence party of 3 of 3 (0 defenders, 2 attackers; strength 0+96 of 96; drop at (21,34)) |
    | 4 / 2 | 3141 / 3142 | hand: lift a Troll at (27,51) against the attack at (15,29) (0 defenders, 2 attackers); dig: mark 1 tiles (1 gold), GoldFirst → hand: attack at (15,29): lift a defence party of 4 of 4 (0 defenders, 2 attackers; strength 0+104 of 96; drop at (16,34)) |
    | 4 / 3 | 3569 / 3570 | hand: lift a Troll at (20,51) against the attack at (15,29) (1 defenders, 2 attackers) → hand: attack at (15,29): lift a defence party of 3 of 3 (1 defenders, 2 attackers; strength 24+80 of 96; drop at (16,34)) |
    | 5 / 1 | 1725 / 1726 | hand: lift a Warlock at (19,24) against the attack at (13,15) (0 defenders, 2 attackers) → (no differing thought) |
    | 5 / 2 | 1629 / 1630 | hand: lift a Warlock at (20,30) against the attack at (8,19) (0 defenders, 2 attackers) → attack at (8,19): 0 defenders, 2 attackers, strength 0+32 of 64, 2 free: none goes alone |
    | 5 / 3 | 1641 / 1642 | hand: lift a Warlock at (18,25) against the attack at (9,19) (0 defenders, 2 attackers) → attack at (9,19): 0 defenders, 2 attackers, strength 0+16 of 64, 1 free: none goes alone |
    | 5 / 4 | 1697 / 1698 | hand: lift a Warlock at (16,30) against the attack at (12,15) (0 defenders, 1 attackers) → (no differing thought) |
    | 5 / 5 | 1689 / 1690 | hand: lift a Troll at (19,24) against the attack at (12,16) (0 defenders, 1 attackers) → hand: attack at (12,16): lift a defence party of 3 of 3 (0 defenders, 1 attackers; strength 0+40 of 32; drop at (15,17)) |
    | 5 / 6 | 1653 / 1654 | hand: lift a Warlock at (19,20) against the attack at (10,19) (0 defenders, 2 attackers) → attack at (10,19): 0 defenders, 2 attackers, strength 0+16 of 64, 1 free: none goes alone |
    | 6a / 1 | 705 / 706 | hand: attack at (20,30): lift a defence party of 4 of 4 (0 defenders, 3 attackers; drop at (23,29)) → hand: attack at (20,30): lift a defence party of 3 of 3 (0 defenders, 3 attackers; strength 0+160 of 128; drop at (23,29)); dig: mark 1 tiles (1 gold), GoldFirst |
    | 6a / 2 | 701 / 702 | hand: attack at (20,29): lift a defence party of 4 of 4 (0 defenders, 3 attackers; drop at (23,28)) → hand: attack at (20,29): lift a defence party of 3 of 3 (0 defenders, 3 attackers; strength 0+160 of 128; drop at (23,28)); dig: mark 1 tiles (1 gold), GoldFirst |
    | 6a / 3 | 705 / 706 | hand: lift a Troll at (31,27) against the attack at (20,30) (0 defenders, 1 attackers) → hand: attack at (20,30): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+112 of 64; drop at (23,29)) |
    | 6b / 1 | 1337 / 1338 | hand: lift a Troll at (55,72) against the attack at (55,62) (1 defenders, 1 attackers) → attack at (55,62): defence strength 24 covers 0 required |
    | 6b / 2 | 973 / 974 | hand: lift a Troll at (62,75) against the attack at (57,65) (1 defenders, 2 attackers) → hand: attack at (57,65): lift a defence party of 2 of 2 (1 defenders, 2 attackers; strength 32+96 of 61; drop at (57,68)) |
    | 6b / 3 | 905 / 906 | hand: attack at (57,67): lift a defence party of 3 of 3 (1 defenders, 3 attackers; drop at (56,70)) → hand: attack at (57,67): lift a defence party of 2 of 2 (1 defenders, 3 attackers; strength 36+80 of 84; drop at (56,70)) |
    | 6b / 4 | 745 / 746 | hand: lift a Troll at (56,74) against the attack at (55,63) (0 defenders, 1 attackers) → hand: attack at (55,63): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+80 of 61; drop at (54,66)) |
    | 6b / 5 | 945 / 946 | hand: lift a Troll at (59,74) against the attack at (59,66) (2 defenders, 2 attackers) → hand: attack at (59,66): lift a defence party of 2 of 2 (2 defenders, 2 attackers; strength 36+80 of 61; drop at (60,69)) |
    | 6b / 6 | 805 / 806 | attack at (54,64): 2 defenders outnumber 1 attackers → hand: attack at (54,64): lift a defence party of 2 of 2 (2 defenders, 1 attackers; strength 42+96 of 61; drop at (56,69)) |
    | 6b / 7 | 1473 / 1474 | hand: lift a Troll at (53,76) against the attack at (51,63) (0 defenders, 1 attackers) → hand: attack at (51,63): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+96 of 31; drop at (54,65)) |
    | 6b / 8 | 805 / 806 | hand: lift a Troll at (58,73) against the attack at (59,65) (1 defenders, 1 attackers) → hand: attack at (59,65): lift a defence party of 2 of 2 (1 defenders, 1 attackers; strength 24+80 of 61; drop at (57,68)) |
    | 6b / 9 | 861 / 862 | hand: lift a Troll at (63,74) against the attack at (52,63) (0 defenders, 2 attackers) → hand: attack at (52,63): lift a defence party of 2 of 2 (0 defenders, 2 attackers; strength 0+96 of 61; drop at (57,66)) |
    | 6b / 10 | 1249 / 1250 | hand: lift a Troll at (56,71) against the attack at (53,63) (0 defenders, 1 attackers) → hand: attack at (53,63): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+96 of 61; drop at (57,66)) |
    **Every departure/rebellion and its recorded grievance.** All IDs and
    event times below belong to this simulation, not native-game captures.
    Actual event and loss-notice ticks differ by one for portal exits and three
    for these rebellions. The generic converted label and last damage source
    do not classify a cause. All seventeen candidate ownership changes are
    explicit anger rebellions from player 3 to Heroes 1, not prison conversions;
    the eighteenth is a portal exit. Candidate causes are Pay 14, Hunger 2,
    Lair 2. All five baseline losses are Lair portal exits.
    Grievance components are H hunger, L lair, W work, P pay and T treatment;
    zeros (and zero Company) are omitted. Trigger and latest logged values
    carry their own ticks; neither is asserted exact at ownership change.
    They describe overlapping grievances, not exclusive causal mechanisms.
    | Run / level / seed | Actual / notice | Creature ID, type, level | Mode / leading grievance | Trigger components | Latest components before loss |
    |---|---:|---|---|---|---|
    | base / 4 / 2 | 11559 / 11560 | #65 Dark Elf L1 | Left / Lair | t11515: H34700, L56592, P19800 | t11515: H34700, L56592, P19800 |
    | base / 5 / 3 | 6391 / 6392 | #46 Dark Elf L1 | Left / Lair | t6295: L32832, W84 | t6295: L32832, W84 |
    | base / 6b / 2 | 14327 / 14328 | #95 Dark Elf L1 | Left / Lair | t13871: H15000, L36072 | t13871: H15000, L36072 |
    | base / 6b / 6 | 16175 / 16176 | #79 Guard L4 | Left / Lair | t15279: L32832, P18240 | t15279: L32832, P18240 |
    | base / 6b / 10 | 16963 / 16964 | #101 Mistress L1 | Left / Lair | t16611: L32880 | t16611: L32880 |
    | candidate / 4 / 3 | 11395 / 11396 | #63 Dark Elf L1 | Left / Lair | t11359: L32832 | t11359: L32832 |
    | candidate / 6a / 1 | 16933 / 16936 | #54 Guard L4 | Rebel / Pay | t16903: P32820 | t16903: P32820 |
    | candidate / 6a / 1 | 21417 / 21420 | #22 Troll L5 | Rebel / Pay | t21387: W2640, P32820 | t21407: W2650, P33120 |
    | candidate / 6a / 1 | 21477 / 21480 | #72 Guard L5 | Rebel / Pay | t21447: P32820 | t21447: P32820 |
    | candidate / 6a / 1 | 21481 / 21484 | #71 Guard L5 | Rebel / Pay | t21451: P32820 | t21451: P32820 |
    | candidate / 6a / 1 | 21565 / 21568 | #48 Guard L4 | Rebel / Pay | t21535: P32820 | t21535: P32820 |
    | candidate / 6a / 1 | 21637 / 21640 | #7 Guard L4 | Rebel / Pay | t21607: P32820 | t21607: P32820 |
    | candidate / 6a / 1 | 21673 / 21676 | #45 Guard L4 | Rebel / Pay | t21643: P32820 | t21643: P32820 |
    | candidate / 6a / 1 | 24041 / 24044 | #19 Goblin L6 | Rebel / Pay | t24011: W3948, P32820 | t24031: W3948, P33120 |
    | candidate / 6a / 1 | 24089 / 24092 | #83 Knight L4 | Rebel / Pay | t24059: P32820, T5350 | t24059: P32820, T5350 |
    | candidate / 6a / 1 | 24117 / 24120 | #75 Knight L4 | Rebel / Pay | t24087: P32820 | t24087: P32820 |
    | candidate / 6a / 1 | 24121 / 24124 | #39 Warlock L5 | Rebel / Pay | t23831: W4358, P32820 | t23831: W4358, P32820 |
    | candidate / 6a / 1 | 24289 / 24292 | #15 Mistress L6 | Rebel / Pay | t24259: P32820 | t24259: P32820 |
    | candidate / 6a / 1 | 24373 / 24376 | #20 Goblin L6 | Rebel / Pay | t24219: H100, W3660, P32820 | t24219: H100, W3660, P32820 |
    | candidate / 6a / 1 | 28497 / 28500 | #16 Mistress L5 | Rebel / Pay | t28467: P32820 | t28487: P33120 |
    | candidate / 6a / 3 | 17901 / 17904 | #87 Knight L4 | Rebel / Hunger | t17871: H32856 | t17887: H148 |
    | candidate / 6b / 1 | 6665 / 6668 | #43 Guard L2 | Rebel / Lair | t6615: H10476, L32832 | t6615: H10476, L32832 |
    | candidate / 6b / 10 | 14449 / 14452 | #19 Troll L5 | Rebel / Hunger | t14419: H32832, P300 | t14439: H33372, P600 |
    **What the defence transport was doing at each loss.** No classified
    defence transport was open at any of the 23 actual event ticks. A completed
    drop does not establish that its fighters had stopped fighting. Actor
    membership below requires a defence-classified request, admitted pickup,
    matching simulation creature ID in preparation, and actual pickup. Last
    party drop can concern other creatures; prior-100-tick notes are decisions,
    not a complete current combat-state reconstruction. Assault/care-only lifts
    and the care redirect below are excluded from this strict pickup cohort.
    | Variant | Case | Actual tick | Actor / level | Grievance | Prior defence pickups | Actor last defence drop | Latest party drop | Defence notes in prior 100 ticks |
    |---|---|---:|---|---|---:|---:|---:|---|
    | base | 4/2 | 11559 | Dark Elf #65 L1 | Lair | 0 | — | 11477 | 11465: attack at (24,4): lift a defence party of 4 of 5 (0 defenders, 4 attackers; drop at (15,5)); 11469: defence party: gathering, 5 of 5 in hand; 11473: drop a defence party of 4 at (15,5); 11477: drop a defence party of 1 at (15,5) |
    | base | 5/3 | 6391 | Dark Elf #46 L1 | Lair | 0 | — | 4045 | none |
    | base | 6b/2 | 14327 | Dark Elf #95 L1 | Lair | 0 | — | 11241 | none |
    | base | 6b/6 | 16175 | Guard #79 L4 | Lair | 0 | — | 12582 | none |
    | base | 6b/10 | 16963 | Mistress #101 L1 | Lair | 0 | — | 11493 | none |
    | r85 | 4/3 | 11395 | Dark Elf #63 L1 | Lair | 0 | — | 11309 | 11305: attack at (23,4): lift a defence party of 2 of 2 (0 defenders, 3 attackers; strength 0+144 of 96; drop at (14,15)); 11309: drop a defence party of 2 at (14,15) |
    | r85 | 6a/1 | 16933 | Guard #54 L4 | Pay | 0 | — | 16517 | none |
    | r85 | 6a/1 | 21417 | Troll #22 L5 | Pay | 3 | 4393 | 16517 | none |
    | r85 | 6a/1 | 21477 | Guard #72 L5 | Pay | 4 | 9217 | 16517 | none |
    | r85 | 6a/1 | 21481 | Guard #71 L5 | Pay | 3 | 9217 | 16517 | 21481: drop a Blocker at (27,24) against the enemy at (27,28) |
    | r85 | 6a/1 | 21565 | Guard #48 L4 | Pay | 1 | 3765 | 16517 | 21481: drop a Blocker at (27,24) against the enemy at (27,28) |
    | r85 | 6a/1 | 21637 | Guard #7 L4 | Pay | 0 | — | 21597 | 21593: attack at (6,22): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+192 of 64; drop at (10,22)); 21597: drop a defence party of 2 at (10,22) |
    | r85 | 6a/1 | 21673 | Guard #45 L4 | Pay | 0 | — | 21597 | 21593: attack at (6,22): lift a defence party of 2 of 2 (0 defenders, 1 attackers; strength 0+192 of 64; drop at (10,22)); 21597: drop a defence party of 2 at (10,22) |
    | r85 | 6a/1 | 24041 | Goblin #19 L6 | Pay | 14 | 21877 | 21877 | none |
    | r85 | 6a/1 | 24089 | Knight #83 L4 | Pay | 0 | — | 21877 | none |
    | r85 | 6a/1 | 24117 | Knight #75 L4 | Pay | 0 | — | 21877 | none |
    | r85 | 6a/1 | 24121 | Warlock #39 L5 | Pay | 6 | 5853 | 21877 | none |
    | r85 | 6a/1 | 24289 | Mistress #15 L6 | Pay | 14 | 21877 | 21877 | none |
    | r85 | 6a/1 | 24373 | Goblin #20 L6 | Pay | 11 | 21833 | 21877 | none |
    | r85 | 6a/1 | 28497 | Mistress #16 L5 | Pay | 5 | 26225 | 27609 | none |
    | r85 | 6a/3 | 17901 | Knight #87 L4 | Hunger | 0 | — | 9261 | none |
    | r85 | 6b/1 | 6665 | Guard #43 L2 | Lair | 3 | 5825 | 5873 | none |
    | r85 | 6b/10 | 14449 | Troll #19 L5 | Hunger | 1 | 12001 | 12001 | none |
    Sources: `grievances-final.json` and `report.md` under OS-temp
    `r85-9280-forensics/grievances`; `party-forensics.json` and `report.md` under
    `dk2-l6b-fallback/r85-9280-forensics/party`. All 62 run cases are closed;
    the strict defence-request associations have zero unmatched admitted pickups.
    None of the five baseline defectors has a verified defence pickup. Candidate
    Guard 43 was dropped for defence at t5621/5825 before rebelling at t6665;
    Troll 19's defence drop was t12001, before rebellion at t14449. Knight 87
    has no verified defence transport; the last t9249-9261 party excludes it.
    **Retained held-fighter bypass.** In 6a seed 1, Work chose unhappy Guard 45
    for its Lair at t21477, actual pickup t21479. The held-fighter path instead
    dropped it as a Blocker at t21481 against the enemy at (27,28), without a
    sized party. Guard 71 defected at that tick; Guard 45 defected over Pay at
    t21673. This demonstrates incomplete path coverage by the needs guard,
    not that the diversion caused the existing wage debt. The frozen measured source has this bypass; the later parked fix and its
    separate unit evidence are recorded in step 29.
    **Cause and duration qualifications.** All fourteen 6a seed 1 Pay losses
    (t16933-28497) occur after baseline victory t11913; the seed 3 Hunger loss
    t17901 is after baseline victory t16683. None occurs within its matched
    baseline horizon. This limits direct pickup attribution but does not waive
    the hard zero-to-fifteen gate or prove unrelatedness: longer trajectories
    are themselves observed changes.
    Pay is not uniformly simple global bankruptcy. Guard 54 defects t16933:
    at t16900 the player has 31,782 gold against 14,384 wages, but the actor
    has missed/unreached pay (misses t14693/14775; owed 1,380 and searching at
    t16839/16904). Later seed 1 gold is zero at t21000/21400; Knight 83 has
    explicit empty-Treasury events t21600/21601 and owes 1,724 at t24009/24060.
    Knight 87's Hunger 32,856 triggers rebellion t17871 with a thirty-tick
    countdown. It eats t17887, becomes Content with Hunger 148, and still
    changes owner t17901. It was not still Angry when it defected. Troll 19
    searches for food t14304 after a non-defence drop t14289; Hunger 32,832
    plus Pay 300 triggers rebellion t14419. A failed Leave choice t14439
    does not cancel the earlier rebellion, which completes t14449. Guard 43
    is later recaptured and dies in prison t7350; that later history does not
    turn its t6665 rebellion into a prison conversion.
    **Prior-defence cohort deaths, by type and level at death.** Counts are
    deaths after a verified defence-classified pickup, not causal combat deaths.
    Changed cohorts, game lengths and later assaults prevent interpreting
    73 → 64 as a causal mortality reduction. The redirected-care exception is
    separate; dig-raid defence is included, assault/care-only lifts are excluded.
    | Type | Baseline counts by level | Candidate counts by level |
    |---|---|---|
    | Dark Elf | L3: 1 | L1: 3, L2: 1, L3: 2, L4: 1 |
    | Firefly | L1: 2 | — |
    | Goblin | L4: 3 | L3: 1, L4: 4, L5: 3, L6: 1 |
    | Guard | L1: 1 | L4: 2 |
    | Mistress | L4: 4 | L4: 2, L6: 1 |
    | Skeleton | L1: 1, L2: 6, L3: 4, L4: 10, L5: 4, L6: 1 | L1: 1, L2: 2, L3: 1, L4: 18, L5: 6 |
    | Troll | L1: 7, L2: 8, L3: 6, L4: 8, L5: 1 | L3: 3, L4: 6, L5: 2 |
    | Warlock | L2: 1, L3: 2, L4: 3 | L2: 1, L3: 1, L5: 1, L6: 1 |
    | Total | 73 | 64 |
    **6b seed 6 progression failure.** Baseline wins at t16744; candidate stops
    ControllerLimited at t42037 after three 1,200-tick no-gain recoveries. It
    has one pending room, no marks, frontier or held item, 143,774 gold,
    26 fighters and fifteen Imps. Its 4,007 admitted actions are below the cap.
    It takes (41,17) earlier (t7245 versus t8769), then fails to establish an
    owned landing within two tiles of castle goal (33,10). In the final 5,000
    ticks it makes 48 trap-assault acts, 212 admitted pickups and 212 drops,
    with no Reach act; late landings include (48,12), (49,11), (48,9).
    This establishes a progression stall, not its causal dependence on party
    sizing. Baseline seed 7's controller stall becoming a win does not explain
    away the newly failing seed 6.
    **Verification and delivery limit.** The final six visible-needs regression
    cases fail against the valid counterfactual and pass with the guard (RED 6,
    GREEN 6). Use `r85-9280-needs-counterfactual-red.log`, `needs-green.log`
    and `needs-proof.json`; the earlier invalid gathering-fixture log is not
    proof. Six suites pass: AI 868; Behavior 805 with five skips; Simulation
    6,390; Presentation 3,628; Tools 241; Core 60. These passing tests do not
    override the reviewer's matrix rejection or demonstrate full transport
    coverage. These measurements precede the bounded held-care fix in step 29; no
    campaign result is attributed to that fix. R85 remains proposed/manual,
    this trial remains uncommitted, and Step 27
    remains the separate accepted mining-hardening change.
29. **Rejected R85 diagnosis and parked held-care fix (2026-12-06).**
    Step A remains rejected and uncommitted on `9280d9c0c`. Its complete
    fourteen-path implementation, including the only newly authorized fix,
    is parked as `park rejected step A with held-needs guard for diagnosis`
    (`8ce2ea7a847761a0e39c00536f8212ed29a0fa9b`); every saved Git blob was
    checked. The OS-temp `dk2-l6b-fallback/r85-held-needs-source.json`
    snapshot SHA-256 is `488f0d83fb40deae3bd2b3849df87e54d8d71682747c276c859a66f6815c98c9`.
    The working implementation is the hardened base again; the diagnosis
    below uses step 28's frozen, pre-fix candidate, not a new measurement.

    **Held needs.** A care lift now remembers visible Unhappy, Angry or Hungry
    status and retains its care destination through unavailable or refused
    drops until an empty hand confirms delivery. This covers the Guard 45
    redirect in step 28 without adding assault policy. The initial missing-fix
    counterfactual fails five cases; retry counterfactual fails four while
    two immediate-drop cases pass. The final AI suite passes 877/877.
    Reviewer clearance covers this bounded fix only. Logs are
    `r85-held-needs-red.log`, `r85-held-needs-retry-red.log` and
    `r85-held-needs-final-green.log` under `dk2-l6b-fallback` in OS temp.
    No matrix or other five suites were rerun, and no acceptance is inferred.

    **Assault timing.** Trap/door `Assault` transport is distinct from
    strategic `Offence` gathering. Neither 6a case has a strategic wave.
    All 188 recorded trap-Assault launches across these six runs deliver
    their actors to the intended landing; no defence actor is concurrently
    held at those actual launches. Unlogged attempted dispatches and autonomous
    fighting after a drop cannot be reconstructed from transport logs.

    | Case | First changed decision | Base assault gather → final drop | Candidate gather → final drop |
    |---|---|---|---|
    | 6a/1, win 11913 → 30202 | t705: four defenders → three; both drop t709 | First trap t3701 → 3705, four actors | First trap t3845 → 3849, four actors |
    | 6a/2, win 17688 → 13330 | t701: four defenders → three; both drop t705 | First trap t3909 → 3913, three actors | First trap t3421 → 3425, four actors |
    | 6b/6, win 16744 → ControllerLimited 42037 | t805: base waits; candidate lifts two, drops t809 | Strategic t8189 → 8209, ten fighters, level sum 45 against 8 | Strategic t6197 → 6209, six fighters, level sum 23 against 9 |

    At the 6a/1 first trap gather, all four base actors and three of four
    candidate actors have earlier verified defence drops. Candidate assignments
    precede gathering by 356–360 ticks; base by 60–1,524. In 6a/2 the cohorts
    are one of three base actors (868 ticks earlier) and zero of four candidate.
    At the 6b/6 strategic gather they are six of ten base (632–4,440 ticks)
    and four of six candidate (1,424–5,192 ticks). These are assignment ages,
    not continuous time away. Actual pickup origins are retained in the
    forensic JSON; post-drop absence between those observations is unknown.

    The large 6a/1 gap is t4313–25849: 22 defence transports involve sixteen
    distinct actors, but observed pickup-to-drop intervals occupy only 120
    ticks in union. Recorded dispatch failures are no owned landing within
    two tiles at t4321 near (56,36), eight observations t5905–24413 near
    (13,36), and seven home-threat rejections t21485–24377. These are sampled
    verdicts, not continuous durations. They occur before an assault is
    gathered. The candidate makes nine trap assaults versus nineteen.
    The faster 6a/2 also makes nine versus eighteen and has a t4817–13137 gap;
    a gap alone does not demonstrate cancellation.

    The 6b/6 candidate completes reinforcement drops t6613 and t7161 and
    captures (41,17) at t7245 versus t8769. Its later failure is approach
    progression toward (33,10), not a late first launch: 123 trap assaults
    versus ten all deliver, while the final 5,000 ticks have 48 trap assaults,
    212 pickups and 212 drops with no acted Reach. See step 28 for the final
    controller state and resource totals. The missing owned landing within
    two tiles prevents the later strategic dispatch. Baseline does gather the
    castle wave at t9873 and finishes its drops t9882.

    **Cancellation mechanism checked.** Hand fallthrough from Offence to
    defence can clear strategic gathering/drop state; loss of local support,
    loss of sufficient strength, or loss of a valid landing can invalidate it. No such
    strategic wave exists in the 6a traces. Pending defence transport precedes
    trap-Assault drops, but every recorded launch here completes. Stalled
    recovery abandons excavation and pending rooms without directly clearing
    either assault state. The saved evidence therefore does not identify a
    party return or recovery repeatedly cancelling the assault, nor isolate
    which changed deployment prolongs 6a/1.

    **6a/3 mining, (5000,10000].** Credited mining remains 92,130. Eligible
    known-gold ticks remain 2,288; post-opening idle remains 68 (all-time 92);
    marked-but-unworked remains 1,409 (post-opening 1,392). Every window delta
    is zero, including idle and marked-but-unworked. All 51 samples show ten
    Imps with no logged own Imp creation/death; no mining strike or MineGold
    assignment occurs. The next credit is t13421 after frontier drop t13297;
    base resumes at t9284. Three generic survey acts and 112 tile tags show
    frontier activity, not total bot inactivity. No gold satisfies the
    diagnostic observation graph during the plateau. Without full observation
    archives this cannot distinguish unseen gold from unsafe or disconnected
    visible gold; it is not evidence of an eligible marked seam left idle.

    **Proposed follow-up, unimplemented HYPOTHESIS.** When no owned landing
    within two tiles permits Assault/Offence, progress safe approach claiming
    toward that landing rather than repeating trap transports without territory
    gain. First validate dispatch eligibility and territorial progress against
    6b/6's no-gain loop and 6a/1's recorded landing blocks. Keep existing safety
    and needs restrictions. This is a bounded proposal, not a proven R85
    causal fix or permission to build it. No additional policy was implemented.

    Sources are OS-temp `r85-diagnosis/assault/report.md` and `timing.json`,
    and `r85-diagnosis/mining/level6a-seed3.md` and `.json`. Simulation
    parity questions are recorded only as Q911/Q912; the simulation is unchanged.

30. **Advance hardening on merged base: rejected, parked (2026-12-06).**
    Current base is `d85319e55`, integrating master `26f286519`.
    Step 0 diagnosis docs are `bdeb69195`; forward numbering correction
    `da7917539` assigned Q910/Q911 (now Q911/Q912, after master took Q910), with Q909 for seed aliases.
    Step 27 remains accepted; steps 28–29 and Step A stash `8ce2ea7a8`
    retain their provenance. The earlier advance candidate and first report
    remain parked in stash `9da4899284451e2032f13a5886366ce24c93519d`.

    The measured advance candidate is rejected by campaign gates and independent
    review. All nine source/test files are parked in named stash
    `park rejected advance hardening, step 30`
    (`f810a75f9b888e6c41ecc9580f98be2fcb06f5cb`), including three untracked
    files. All 12 stashed blobs were verified; only this plan, HANDOFF and TRAPS
    were restored for the owner-authorized documentation-only commit.
    The rejected code is absent from the working tree; advance work has stopped.
    No policy fixes followed the first rejection. Hash/save 574 and observation
    schema 15 are unchanged; this candidate changes no simulation behavior
    and establishes no new native DK2 finding.

    **Fresh canonical comparison.** The merged base and candidate each ran all
    31 distinct cases, plus two separate Step A overlay probes. Against the
    earlier round, all 64 complete world-hash traces, admitted-action sequences
    and measured metrics match, with zero changed games. Raw journal bytes
    differ; all journal headers retain hash 574. This validates reuse of the
    earlier clone-run forensic tick evidence with its existing causal limits.
    Independent review checked the nine source files, fresh gates and all 64
    traces/action sequences and retained REJECT.

    Level 6b wins fell 9/10 → 7/10, defections rose 3 → 42;
    Level 6a stayed 3/3 with defections 0 → 7; Levels 1–5 stayed 18/18
    distinct wins with defections 2 → 2. Level 6b seeds 3, 5 and 7 all ended
    NoResult at 57,600. Level 6b median mined gold at t5000 was
    104,736 → 108,045 and at t10000 137,645 → 135,000;
    worst/median at t10000 was 135,000/135,000 (100%).
    Maximum candidate post-opening idle was 185 and maximum admitted actions
    3,057 < 4,096. Mining and the action cap pass; the campaign gates fail.
    The inherited action-growth concern remains: Level 4 seed 3 rose
    1,318 → 2,011 actions (+52.58%); the cap alone passes.

    Gold below is cumulative player-3 `gold_mined` event credit, never cash.
    Ticks are run-end ticks, including the finale; actual verdict ticks are
    retained separately in `comparison26f.json`. All values are base → candidate.

    | Game | Outcome @ end tick | Mined t5000 / t10000 | Defection events | Admitted actions | Post-opening idle | Marked-unworked total / post-opening | Advance-stall ticks | No-gain sends |
    |---|---|---:|---:|---:|---:|---:|---:|---:|
    | 6b/1 | Won@22794 → Won@20178 | 87000/135000 → 87000/135000 | 0 → 3 | 3109 → 3057 | 206 → 141 | 11300/11056 → 11066/10822 | 19097 → 14600 | 1 → 0 |
    | 6b/2 | Won@14651 → Won@10517 | 109236/151017 → 109236/151236 | 1 → 0 | 2628 → 2000 | 138 → 118 | 10649/10624 → 7050/7025 | 12462 → 8343 | 14 → 0 |
    | 6b/3 | Won@21205 → NoResult@57600 | 113163/135000 → 124545/135000 | 0 → 8 | 3068 → 2112 | 144 → 90 | 11433/11380 → 2636/2583 | 17728 → 54879 | 1 → 0 |
    | 6b/4 | Won@15548 → Won@15548 | 98781/135000 → 98781/135000 | 0 → 0 | 2816 → 2816 | 181 → 181 | 7570/7538 → 7570/7538 | 12789 → 12789 | 0 → 0 |
    | 6b/5 | Won@11336 → NoResult@57600 | 104472/138000 → 117000/135000 | 0 → 3 | 2272 → 2043 | 102 → 109 | 6740/6688 → 3584/3532 | 9322 → 55699 | 0 → 0 |
    | 6b/6 | Won@16744 → Won@15350 | 126599/137290 → 126599/137290 | 1 → 1 | 2815 → 2457 | 175 → 157 | 7968/7812 → 7012/6856 | 14690 → 13286 | 7 → 0 |
    | 6b/7 | ControllerLimited@29044 → NoResult@57600 | 93272/143945 → 93272/143945 | 0 → 27 | 3432 → 3044 | 186 → 169 | 9105/8842 → 9915/9652 | 24405 → 52961 | 66 → 2 |
    | 6b/8 | Won@14264 → Won@20693 | 105000/144000 → 123309/135000 | 0 → 0 | 2177 → 2301 | 189 → 160 | 10162/10052 → 4882/4772 | 12642 → 19074 | 1 → 0 |
    | 6b/9 | Won@16128 → Won@16172 | 106854/135000 → 106854/135000 | 0 → 0 | 2485 → 2804 | 140 → 144 | 8104/8073 → 6906/6875 | 12751 → 13760 | 1 → 0 |
    | 6b/10 | Won@18955 → Won@12972 | 87000/150000 → 87000/135000 | 1 → 0 | 3742 → 3002 | 188 → 137 | 9434/9409 → 5279/5254 | 16459 → 10445 | 1 → 0 |
    | 6a/1 | Won@11913 → Won@22101 | 89187/107187 → 90792/125028 | 0 → 5 | 1862 → 2281 | 85 → 185 | 3262/3245 → 9801/9784 | 9388 → 19729 | 5 → 1 |
    | 6a/2 | Won@17688 → Won@14745 | 106836/130836 → 106718/147263 | 0 → 1 | 2071 → 1775 | 201 → 166 | 7332/7315 → 6786/6769 | 15235 → 11448 | 6 → 1 |
    | 6a/3 | Won@16683 → Won@16241 | 103312/121221 → 103312/127312 | 0 → 1 | 1804 → 1816 | 152 → 160 | 5850/5833 → 6131/6114 | 11107 → 10853 | 1 → 1 |
    | 5/1 | Won@16041 → Won@8947 | 99000/165000 → 99000/165000 | 0 → 0 | 1307 → 1100 | 116 → 122 | 4553/4426 → 4673/4546 | 13687 → 6700 | 11 → 3 |
    | 5/2 | Won@15468 → Won@16635 | 96272/165000 → 100981/165000 | 0 → 0 | 1421 → 1305 | 188 → 138 | 3714/3678 → 3968/3932 | 13202 → 14318 | 16 → 6 |
    | 5/3 | Won@14344 → Won@11241 | 104909/165000 → 101909/165000 | 1 → 1 | 1428 → 1269 | 186 → 142 | 3616/3485 → 3995/3864 | 11889 → 8853 | 15 → 4 |
    | 5/4 | Won@9868 → Won@14910 | 120000/165000 → 121636/165000 | 0 → 0 | 1240 → 1230 | 117 → 131 | 3658/3595 → 3940/3877 | 7946 → 12972 | 7 → 1 |
    | 5/5 | Won@10882 → Won@11736 | 98909/165000 → 91363/165000 | 0 → 0 | 1198 → 1175 | 127 → 106 | 4417/4293 → 4338/4214 | 8676 → 9637 | 12 → 4 |
    | 5/6 | Won@19128 → Won@14759 | 103962/165000 → 103435/165000 | 0 → 0 | 1830 → 1371 | 162 → 152 | 3706/3575 → 3484/3353 | 16717 → 11780 | 59 → 4 |
    | 4/1 | Won@13893 → Won@12908 | 121725/270000 → 121017/267000 | 0 → 0 | 1874 → 1682 | 60 → 42 | 8029/7889 → 7708/7568 | 4898 → 3680 | 5 → 2 |
    | 4/2 | Won@11814 → Won@15035 | 160635/279000 → 160635/273000 | 1 → 1 | 1607 → 2110 | 86 → 102 | 6924/6775 → 8528/8379 | 4572 → 7295 | 0 → 2 |
    | 4/3 | Won@10379 → Won@17854 | 130545/276000 → 130545/276000 | 0 → 0 | 1318 → 2011 | 50 → 49 | 7106/7006 → 6899/6799 | 2202 → 9646 | 0 → 2 |
    | 1/1 | Won@2403 → Won@2196 | 24717/24717 → 24550/24550 | 0 → 0 | 254 → 270 | 37 → 42 | 876/871 → 1244/1239 | 0 → 0 | 0 → 0 |
    | 1/2 | Won@2256 → Won@2237 | 24952/24952 → 25540/25540 | 0 → 0 | 232 → 237 | 19 → 28 | 1384/1379 → 1336/1331 | 0 → 0 | 0 → 0 |
    | 1/3 | Won@3089 → Won@2375 | 26792/26792 → 25610/25610 | 0 → 0 | 311 → 260 | 62 → 62 | 1136/1131 → 1110/1105 | 0 → 0 | 0 → 0 |
    | 2/1 | Won@3481 → Won@3481 | 42873/42873 → 42873/42873 | 0 → 0 | 469 → 469 | 37 → 37 | 1440/1292 → 1440/1292 | 15 → 15 | 0 → 0 |
    | 2/2 | Won@3674 → Won@3674 | 23822/23822 → 23822/23822 | 0 → 0 | 471 → 471 | 58 → 58 | 1657/1499 → 1657/1499 | 374 → 374 | 0 → 0 |
    | 2/3 | Won@3009 → Won@3009 | 29184/29184 → 29184/29184 | 0 → 0 | 453 → 453 | 46 → 46 | 1427/1299 → 1427/1299 | 473 → 473 | 0 → 0 |
    | 3/1 | Won@4062 → Won@4171 | 46106/46106 → 33849/33849 | 0 → 0 | 819 → 785 | 33 → 22 | 1626/1351 → 1997/1772 | 269 → 2540 | 9 → 2 |
    | 3/2 | Won@4452 → Won@4004 | 55073/55073 → 57231/57231 | 0 → 0 | 770 → 738 | 20 → 25 | 1788/1581 → 1413/1173 | 3052 → 2140 | 2 → 2 |
    | 3/3 | Won@4204 → Won@4424 | 48905/48905 → 55891/55891 | 0 → 0 | 816 → 727 | 48 → 39 | 1212/1038 → 2022/1897 | 2728 → 3004 | 2 → 2 |

    **First changed decisions.** The latest emitted thought at or before the
    first changed admitted decision describes the choice; it is not a sole
    cause of the later outcome. Identical cases are retained.

    | Game | First changed tick | Routine base → candidate | Candidate thought |
    |---|---:|---|---|
    | 6b/1 | 12357 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 6b/2 | 9677 | assault → gold survey | acted |
    | 6b/3 | 4009 | assault → work | lift a Skeleton at (54,73) to the TrainingRoom (2 working on 9 tiles) |
    | 6b/4 | identical | no changed admitted action → no changed admitted action | identical admitted actions |
    | 6b/5 | 3737 | assault → dig | mark 1 tiles (0 gold, 1 toward the room to take at (41,17)), GoldFirst |
    | 6b/6 | 13634 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 6b/7 | 14596 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 6b/8 | 3661 | assault → dig | mark 1 tiles (0 gold, 0 toward the room to take at (41,17), 1 on the route to (36,49)), GoldFirst |
    | 6b/9 | 5857 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 6b/10 | 7721 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 6a/1 | 2025 | wait: nothing offered to do → bridge | route to (40,62): WoodenBridge from (36,34) to (37,34) |
    | 6a/2 | 2145 | wait: nothing offered to do → reach | route to (40,62): lift an Imp for (34,33) to claim toward (34,34) |
    | 6a/3 | 5093 | wait: nothing offered to do → bridge, reach | no emitted candidate thought |
    | 5/1 | 4397 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 5/2 | 3961 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 5/3 | 3689 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 5/4 | 4229 | assault → work | lift a Skeleton at (11,19) to the TrainingRoom (2 working on 9 tiles) |
    | 5/5 | 4181 | assault → mining workers | acted |
    | 5/6 | 4645 | assault → wait: nothing offered to do | no emitted candidate thought |
    | 4/1 | 4369 | dig → assault, dig | no emitted candidate thought |
    | 4/2 | 7021 | wait: nothing offered to do → scout | lift an Imp for the frontier at (13,36) |
    | 4/3 | 7049 | wait: nothing offered to do → reach | route to (24,25): lift an Imp for (38,32) to claim toward (37,32) |
    | 1/1 | 1041 | wait: nothing offered to do → dig | mark 1 tiles (0 gold, 0 toward the room to take at (21,28), 1 on the route to (21,28)), GoldFirst |
    | 1/2 | 969 | dig → reach, dig | no emitted candidate thought |
    | 1/3 | 1209 | mining workers, dig → reach, dig | no emitted candidate thought |
    | 2/1 | identical | no changed admitted action → no changed admitted action | identical admitted actions |
    | 2/2 | identical | no changed admitted action → no changed admitted action | identical admitted actions |
    | 2/3 | identical | no changed admitted action → no changed admitted action | identical admitted actions |
    | 3/1 | 5 | mining, gold survey, dig → mining, reach, dig | no emitted candidate thought |
    | 3/2 | 5 | mining, gold survey, dig → mining, reach, dig | no emitted candidate thought |
    | 3/3 | 5 | mining, gold survey, dig → mining, reach, dig | no emitted candidate thought |

    **Forensic limits and findings.** In 6b/3 and /5 the mandatory-route trap
    filter vetoed the Sentry at (56,53), which covered owned work; first changed
    decisions were t4009/t3737. Both made zero assaults, with 425/426
    withdraw/return loops, ended NoResult at 57,600 and had late Pay departures.
    No bridge-refusal cause was proved. In 6b/7, five/six fighters exceeded the
    four-action budget; bridge (35,10) refusals fell 14 → 1, the last Reach was
    t9277 and route planning t7357. No new western claim followed t13577;
    idle stalled-target handling bypassed Limited, ending NoResult at 57,600
    with 27 Pay departures. The exact late selected goal was not logged;
    the null-first-goal explanation for that runtime stall remains plausible.

    In 6a/1, five departure events include Knight 82 twice. Wage/food hand
    interruptions occurred with cash at least 41,516. Actual victory moved
    t11792 → t21969; its longer duration has no isolated cause. Seeds 2/3 won
    faster but had Hunger-initiated rebellion: a meal made them Content while
    the committed countdown still completed. Endpoint treatment did not start
    these rebellions; seed 2's defection occurred two ticks after victory.
    In winning 6b/1, three new Lair departures followed interrupted first bed
    walks (Treasury construction at t17778 and attack transports), with four/
    three beds free and total Lair capacity 42; that is capacity, not tile count.
    The candidate won sooner. 6b/6 had one Lair event in each version;
    candidate Guard 79 rebelled during the finale, not from enemy prison.
    These observations do not make route filtering the sole cause of departures.

    **Independent review: REJECT.** Unbounded `BarrierParty` growth exceeds
    the four-action budget (`CampaignPlayer.TakeRoute.cs:46`); the mandatory
    route filter vetoes a trap threatening off-route owned work
    (`CampaignPlayer.cs:3203`); null first-goal routing does not try later
    goals (`TakeRoute.cs:79–110`, statically established, not proved as the
    late seed-7 runtime branch); and the idle early return ignores visible
    unresolved targets (`CampaignPlayer.cs:5186`). Tests cover three → four
    fighters, not five or more; the existing Limited fixture already has a
    route and misses null-route/later-goal behavior. Covered tests are meaningful.
    Observation-only bot access passed; privileged world reads are diagnostic only.
    No objections were fixed during this documentation pass.

    **Isolated Step A overlay probes on the merged base.** These are two additional
    diagnostics, excluded from the canonical 31. Values below are base →
    advance-only → advance + Step A; end ticks include the finale.

    | Game | Outcome @ end tick (actual victory tick) | Advance-stall ticks | No-gain sends | Party sends |
    |---|---|---|---|---|
    | 6a/1 | Won@11913 (11792) → Won@22101 (21969) → Won@25094 (24987) | 9388 → 19729 → 22532 | 5 → 1 → 1 | 19 → 13 → 9 |
    | 6b/6 | Won@16744 (16631) → Won@15350 (15227) → NoResult@57600 | 14690 → 13286 → 55511 | 7 → 0 → 0 | 14 → 4 → 2 |

    The overlay recorded 15/0 defection events on 6a/1 and 6b/6 respectively.
    Its journals are hash 574. Step A remains parked.

    **Verification supplied by the implementer.** All six suites passed on
    the merged base: AI 833; Behavior 805 with five skips; Simulation 6,390;
    Presentation 3,628; Tools 241; Core 60. The base integration build had
    zero warnings/errors. These are base results, not candidate acceptance.

    On the current candidate, Release AI passed 841 and focused Behavior
    diagnostics 40. The merged needs-guard tests passed 9/9. The probe AI build
    and restored full-solution build had zero warnings/errors. Six earlier
    base-contract reds, three reviewer counterfactual cases, the target-gain red
    and diagnostic/review/latency red evidence remain applicable because the
    nine candidate source files are byte-identical to the earlier reviewed set.
    No full six-suite candidate pass is claimed.

    The overlay restored all 22 backed-up paths byte-for-byte, removed the two
    probe-created files and left Step A stash/index unchanged. Before parking,
    outputs were restored to advance-only. Measured source proof is `advance26f-source.json`,
    SHA-256 `ff7a4cf6b87b07de6880e57ed9c046d674d1f269522a1bad06fa0a653a636ccd`.
    The measured candidate AI SHA-256 is
    `7684280455b67cf8fd14e9f7405a343ce5fd8db60d0ee759c7282574f749f893`;
    the isolated probe AI is `06e5b62e`.

    Sources are OS-temp `dk2-harden-advance/`: `comparison26f.json`,
    `base-26f-measurements.json`, `candidate-26f-measurements.json`,
    `probe-26f-measurements.json`, `per-game26f.md`,
    `first-decisions26f.md`, `first-decision-notes26f.json`,
    `probe-comparison26f.json`; complete reproduction evidence is
    `base26f-full-repro.json`, `candidate26f-full-repro.json`,
    `probe26f-full-repro.json`. Forensics retain their original paths under
    `candidate-forensics/`: `seeds3-5/summary.json`, `seed7/summary.json`,
    `6a/report.md`/`findings.json`, and
    `6b-winning-defections/report.md`/`findings.json`.
    Current build/test proof is `merge26f-test-results.json`,
    `merge26f-*.log`, `candidate26f-unit-results.json` and
    `step-a-probe26f-restored.json`; earlier red evidence is retained. Parking
    proof is OS-temp `dk2-r83-step1/parked-advance-proof.json`.

31. **R83 closed layout, step 1: investigation and proposed design (2026-12-06).**
    Base is `f72b6b851` on merged `d85319e55`; code remains the hardened base.
    Advance is parked in `f810a75f9` (step 30); Step A remains parked.
    The owner approved this design. Step 32 records the combined rejection.
    This step changes documentation only. R83 remains proposed/manual.

    **Guidance and starting ground.** The binary, shipped-script rectangles,
    activation conditions, campaign scan, authored-floor check and owner-save
    provenance are canonical in
    [tag-highlight.md](../research/tag-highlight.md#level-1-authored-guidance-and-starting-ground-r83).
    AP20/21 coincide with the owner's Lair/Hatchery; their partial excavation
    at t206 does not describe the initial map. The native MAP loader preserves
    terrain; later startup callbacks remain Q913. The owner saves are Godot
    play, not a native capture. The proposed schema-16 boundary is coordinates
    of active guidance rectangles only, with no terrain reveal or room meaning;
    it is not implemented here.

    **Exact final-loop marks, 31 distinct games.** These are the recorded
    `base-26f` games on d853, whose bot source matches this docs-only HEAD.
    Count only marks from Dig's final nearest-home loop, not all Dig notes or
    all TagArea actions. Each placement here is one submitted/admitted tile
    mark; repeated marks count again, while distinct tiles are per game.
    Across the matrix: 7,407 placements on 7,049 distinct game/tile pairs,
    comprising 522 gold and 6,885 non-gold placements. None of these placements
    was filtered or rejected. All game endpoints are shown, including the
    base's controller-limited 6b/7; these are not fixed-duration comparisons.

    | Game | End tick / result | Filler marks | Distinct tiles | Gold marks |
    |---|---|---:|---:|---:|
    | 6b/1 | 22794 / Won | 27 | 27 | 4 |
    | 6b/2 | 14651 / Won | 291 | 282 | 23 |
    | 6b/3 | 21205 / Won | 67 | 67 | 17 |
    | 6b/4 | 15548 / Won | 186 | 184 | 17 |
    | 6b/5 | 11336 / Won | 151 | 147 | 6 |
    | 6b/6 | 16744 / Won | 163 | 160 | 22 |
    | 6b/7 | 29044 / ControllerLimited | 120 | 119 | 8 |
    | 6b/8 | 14264 / Won | 118 | 117 | 7 |
    | 6b/9 | 16128 / Won | 85 | 84 | 17 |
    | 6b/10 | 18955 / Won | 291 | 279 | 34 |
    | 6a/1 | 11913 / Won | 127 | 69 | 16 |
    | 6a/2 | 17688 / Won | 135 | 84 | 14 |
    | 6a/3 | 16683 / Won | 169 | 141 | 20 |
    | 5/1 | 16041 / Won | 204 | 196 | 17 |
    | 5/2 | 15468 / Won | 297 | 256 | 15 |
    | 5/3 | 14344 / Won | 160 | 140 | 8 |
    | 5/4 | 9868 / Won | 199 | 188 | 17 |
    | 5/5 | 10882 / Won | 246 | 238 | 17 |
    | 5/6 | 19128 / Won | 198 | 123 | 17 |
    | 4/1 | 13893 / Won | 802 | 802 | 63 |
    | 4/2 | 11814 / Won | 769 | 767 | 54 |
    | 4/3 | 10379 / Won | 682 | 681 | 58 |
    | 1/1 | 2403 / Won | 114 | 111 | 0 |
    | 1/2 | 2256 / Won | 132 | 130 | 1 |
    | 1/3 | 3089 / Won | 140 | 137 | 1 |
    | 2/1 | 3481 / Won | 151 | 150 | 2 |
    | 2/2 | 3674 / Won | 138 | 133 | 1 |
    | 2/3 | 3009 / Won | 155 | 153 | 9 |
    | 3/1 | 4062 / Won | 364 | 361 | 9 |
    | 3/2 | 4452 / Won | 362 | 362 | 14 |
    | 3/3 | 4204 / Won | 364 | 361 | 14 |

    Attribution subtracts the route/take branches from genuine Dig notes and
    matches the resulting ordered action suffix. Intro skips repeat an old
    thinking note without calling Dig and are excluded. Six ambiguous Short
    checks and two possible raid-filter cases were resolved by a TEMP-only
    instrumented AI copy in five complete base reruns (6b/6,7,8,10 and 6a/3).
    Every world hash, admitted action and decoded journal command/hash payload
    matches the frozen base. Journal headers differ in run id, revision,
    dirty flag and start time; no gameplay difference is claimed from those
    bytes. All 52 original AI source files remain unchanged.

    **Dependencies, not counterfactual necessity.** Room building scans own
    roomless floor; RoomSite also requires at least one such tile plus rock
    and minimizes rock before distance. Take/target routes can use opened
    ground as approaches; their existing mark-only-solid behavior does not
    reserve a surrounding wall. Defence and other hand drops may reuse any
    legal own dry floor. The gold planner seeds all legal own floor at zero
    search cost, so filler changes its search origins and reachable fronts.
    These code paths can rely on the same tiles, but a recorded reuse does
    not prove that removing filler alone would prevent the action.

    Concrete reuse: Level1/1 (15,25) was filler-marked at t9, dug t112,
    claimed t163 and built as room floor t925. In 6b/1, (34,53) was marked
    t11989, dug t11994, claimed t12006 and used for the route Imp drop t12297.
    In 5/2, (30,13) was marked t14509, dug t14536, claimed t14547 and used
    for a four-creature attack response at t14733. Submitted drops establish
    the command context, not independent proof that all creatures landed.
    The gold planner's chosen-root lineage and a recovery reset caused only
    by filler are not logged, so their per-game causal contributions remain
    unmeasured; the source dependency is established, not its effect size.

    Gains.Floor counts every known owned tile, including solid walls. It resets
    the shared recovery clock on any new high; Stalled also treats any available
    frontier as pending work even without a named objective. Mining marks are
    protected from its untagging, but removing filler alone leaves these
    progress/pending-work assumptions and the other floor consumers in place.

    **Proposed step 2: marks have a purpose.** Keep the accepted step-27
    front-selection, safety and survey policy unchanged. Its selected gold
    tunnel/seam is one purpose; other purposes are an exact room site, its
    single-width entrance/corridor, a Portal/take/plan-target route, and a
    narrow scouting tunnel when no gold is visible. Remove the final home
    frontier filler; the outstanding-tag count limits work, never creates
    it. Preserve current visibility, ownership, terrain, doors, threat and
    action-budget restrictions for every purpose. Name the purpose in thinking
    notes and track its intended tiles, target and observed completion.

    A purpose is pending only while an observed requirement remains. Track
    excavation/claiming of its tiles and route progress; unrelated territory,
    room, creature or cash gains must not indefinitely refresh that purpose.
    No pending purpose means no dig recovery. Existing mining-mark protection
    stays. Do not retry the rejected survey-lifecycle policy under this change.
    Recompute or abandon an invalid/unsafe target using observation only;
    cap retries when purpose progress stops. The precise recovery threshold
    remains player tuning, to be measured with the same base and seeds.

    **Proposed step 3: reserve rooms and their walls before digging.** Represent
    a site as a width/height rectangle, one-tile rock ring and one-tile entrance,
    with a narrow connection to the existing dungeon. Reserve these together
    so another room or tunnel cannot erase the wall. Adjacent rooms share one
    wall and one gap; use two rock tiles only when terrain requires it. Extend
    an existing room's rectangle into rock while retaining its perimeter, or
    reserve a second walled room. Existing roomless open floor is usable only
    where the complete candidate still satisfies the wall invariant.

    Rank valid sites: current highlight compatible with the visible room goal,
    fitting partly open rectangle, then nearest Heart and least excavation,
    with deterministic coordinate ties. Highlights are generic guidance: no
    AP-number/level-name mapping or inferred room type enters the observation.
    Unsafe, obstructed, foreign or inaccessible hints do not authorize a site.
    A site wholly in rock needs its own entrance corridor; the current
    RoomSite requirement for an existing own-floor tile inside it must go.

    Size from observed capacity demand and the playbook's allowed recruitment,
    storage and room targets. KeeperKnowledge currently measures squares only
    (RoomSizeFacts.Side); extend its generated definition-knowledge table to
    measured width/height rectangles before making rectangular capacity
    claims. Do not extrapolate square furniture capacity by area or read hidden
    world state from the bot. This knowledge/interface work needs the owner's
    next-step authorization under BRIEF's scope rule.

    Reject the smaller alternative of just deleting the filler loop: the current
    build/site/drop/route policies reuse its open ground. A per-tile highlight
    bit is also less suitable than rectangles: PlayerTileFlags already uses
    all eight byte bits, while native guidance supplies bounds and can tint
    fog without exposing terrain. Schema 16 would add immutable rectangle
    bounds only; keep terrain fog and entity visibility unchanged. The native
    boundary and limitations are in the linked highlight research, not a
    claim that every active rectangle emits a visible pixel.

    Later proof must include the brief's Level 1/2 layout-and-win checks,
    purpose/wall/rectangle preference counterfactual tests, exact per-game dug
    and claimed-outside-room counts, ring completeness, and the same 31-game
    wins/defections/mining/action gates. Wins must not fall per level;
    defections must not rise per level on 6b/6a or in total on Levels 1-5.
    Use mining carry for the gold gate ([collector convention](../TRAPS.md)).
    Level 6b medians at t5000/t10000 must be within 10% of base and its
    t10000 worst seed at least 90% of the median. Post-opening idle-gold
    ticks must stay at or below 250 per game. Report admitted actions per seed, below 4,096
    and without a sharp rise. Keep the explicit outside-floor limits 80 and
    130; corrected owner floor counts do not silently loosen them.
    No step-2/3 behavior, schema, harness or tests are implemented in step 1.

    **Evidence and verdict.** Temporary read-only probes and source-copy audit
    artifacts are under OS-temp `dk2-r83-step1/`: `level-data/`,
    `highlight-binary/`, `filler-audit/` and `verification/`. The source data,
    original owner evidence and existing full base runs were not changed.
    Step 1 reports the design; it does not accept a layout implementation or
    start steps 2/3. No product tests were added. The six base suites passed:
    AI 833; Behavior 805 with five skips; Simulation 6,390; Presentation 3,628;
    Tools 241; Core 60. Simulation/save remains 574 and observation schema 15.
    Verification artifacts reside in `verification/`.

32. **R83 purpose digging and room layout repairs, rejected (2026-12-07).**
    The owner authorized merging current master `8f4ba07a8`. The repaired
    candidate is uncommitted on simulation hash 582 with observation schema
    16 (clipped, deduplicated guidance bounds) and uses the base simulation
    rules. The 735 measured room rectangles and portal capacities of 15 and
    5 reproduce the existing knowledge byte for byte. R83 remains proposed
    with `form: manual`. Step A and advance stay parked.

    The candidate distinguishes issued excavation from future route
    dependencies. It reserves need-sized room rectangles, rock walls and
    narrow access before digging. Positive non-gold survey and approach
    work checks for known-open 2x2s using visible tags and pending marks.
    The gold-seam exception still applies.

    **Ordered repairs and independent review.** Preserve purchased room
    provenance through cancelled extensions. Allow safe narrow gold access
    at prebuilt rooms while retaining the planned-room wall and door
    restrictions. Use increases in Treasury occupancy and wallet history to queue
    affordable growth ahead of demand, even if the combined balance is flat
    or falling. Hold the bot's own gold-purpose ore orders when known storage
    is full, including a known Heart-only capacity. Apply the hold to survey
    ore admission and cancellation, and pause the mining stall clock until
    space returns. Resume the same eligible work under the existing route
    and safety checks.

    Suspend valid room reservations during a temporary connector threat and
    resume the exact geometry when it clears. Guided retry excludes refused
    corners and stalled sites. Room revalidation and mark issuance honor the
    footprint's gold restriction as ore comes into view. Partial recruiting
    purchases require the same recruitment and six-payday budget as a new
    purchase. The compactness test accepts the owner Level 2 layout and
    rejects a remote walled room.

    The scoped independent review verified that all six follow-up findings
    were addressed. Its proof index binds 14 TRX files to hashes and records
    test and AI assembly fingerprints where captured. Two early failing runs
    (owner-layout geometry and Heart-only storage) lack separate DLL
    fingerprints.

    **Binding layout gate.** The AI suite passed 962/962. The layout cohort
    passed three of four cases. Level 1 won with its authored rooms and 57
    outside-room floor tiles against 80. Level 2 won with 140 against 130.
    Its measured rooms all passed the Heart-rooted wall-envelope and
    cardinal owned-walkable access checks. The envelope permits overlap or
    cardinal contact between one-tile wall bands, including the owner's
    close diagonal room placement and short two-wall spans. The outside-floor
    assertion failed before the later wall and bed assertions. Last Playing
    demand was 14 beds with a 15-tile Lair.

    **Probe gate.** The six fresh base watches replayed all 76,474 recorded
    hashes exactly. All six candidate replays matched 133,865 checkpoints
    including the initial checkpoints. Verification covered 2,212 source,
    27 runtime and six knowledge files, all unchanged during the probes.

    | Game | Base / candidate outcome (ticks) | Base / candidate post-opening idle-gold ticks |
    |---|---|---:|
    | 6a/1 | ControllerLimited (32,701) / NoResult (57,600) | 149 / 1,265 |
    | 6b/1 | Won (11,764) / NoResult (57,600) | 113 / 2,774 |
    | 5/2 | Won (11,578) / Won (9,368) | 126 / 3,151 |
    | 4/1 | Won (14,115) / Defeated (3,717) | 80 / 2,265 |
    | 2/1 | Won (3,696) / Won (3,711) | 47 / 523 |
    | 1/1 | Won (2,614) / Won (1,863) | 34 / 522 |

    Every candidate exceeds 250 idle ticks. All stay below 4,096 admitted
    actions, peaking at 3,877 in 6b/1. That game also rises from one to 21
    defections and loses its base win. At the first simulation win, Level 1
    outside-room floor falls from 170 to 57 and Level 2 from 263 to 140.
    The probe and layout failures block the full 31-game comparison, final
    six-suite verification and source commits.

    The paired report uses the historical mining carry gate
    ([collector convention](../TRAPS.md)) and marks values carried forward
    after a game ends. In 5/2, carry at the two cutoffs falls from
    95,781 / 165,000 to 51,000 / 57,000, with the second candidate value
    carried forward from its tick-9,368 stop. Both early layout wins had
    Heart-only storage and explicit ore holds. The candidate recorded 599
    full Heart ticks in 1/1 and 1,300 in 2/1. Their idle totals include those
    intervals. All 1,768 full-storage ticks in 5/2 occurred with only Heart
    storage, before the first Treasury tile at tick 4617. The Treasury had
    space throughout the rest of the run. In 6b/1, the 6,339 full-storage
    ticks split into 715 before the Treasury opened and 5,624 with both stores full.
    The Treasury was also full for 91 ticks while the Heart had space.

    **Candidate clone traces.** The Level 4/1 Heart first took damage at event
    tick 1999. Creature 22 dealt the final hit for player 1 at tick 3716.
    Near the loss, there was one fighter, 19 visible enemies, three Imps
    and 52,000 stored gold. The defence controller recorded zero fit and
    free responders against eight attackers. The last 200 ticks include five
    Imp creation and three Hatchery connector submissions. The trace leaves
    open which changes contributed to the defeat.

    In 6a/1, all 26 excavated tiles were gold seams dug between ticks 110
    and 5087. The only successful builds were three Wooden Bridge tiles in
    response to bodies in water. The existing rooms stayed the same size
    from t5000 to the stop. Repeated Treasury and Hatchery searches logged
    no fitting rectangle among the sites they considered. Late checks
    yielded no attack or trap site. In 6b/1, the
    attack target at (33,10) lacked owned floor within two tiles. Near the
    timeout a Skeleton held the road at (44,10), where six traps were built.
    The causes of the full timeouts remain open.

    **Earlier hash 574 evidence.** The original combined trial remains
    frozen under OS-temp `dk2-r83-combined/`, with its 31 paired watches and
    933,957 exact candidate replay hashes. The 43 pre-merge source files were
    preserved and the rejected candidate was parked in stash `d2e0e381`. Its
    four original review findings
    are addressed by the repairs above. See `combined-measurement-report.md`,
    `combined-paired-evidence.json` and `combined-review-report.md` for the
    earlier gates, outcomes and review, and `combined-6b-mining-stalls.md`
    for the Level 6b plateau traces.

    The older hash 574 Level 4/1 stall was traced to storage saturation,
    spill and depletion of safe seams. Base destroyed 92 ore seams with a
    carry event on each. The candidate destroyed 90, including 50 with no
    carry event, mostly while both stores were full. The clone replay measured
    163,016 loose floor gold at completed tick 5000. Safe seams were gone
    when space returned around t5900. At t10000 the three remaining dry
    reachable seams lay in Sentry coverage and ten others were water-isolated.
    The separate hash 574 Level 5/2 stall occurred with Treasury space
    available. The earlier room and gold timelines are in
    `old-v2-plateau-analysis.md` and `old-v2-defeat-room-consequences.json`.

    OS-temp `dk2-r83-repair-580/` contains the hash 582 receipts despite the
    directory name. `execution-ledger.json` and `candidate-frozen.json`
    identify the inputs, `implementation-report.md` records the ordered
    regressions and knowledge measurements, and `repair-review-final.json`
    and `review-wave-proof-index.json` record the follow-up verdict and proof.
    Base and released-gold replay results are in `base-probes-report.md`
    and `baseline-released-report.md`. Full candidate measurements are in
    `candidate-probe-comparison.md` and its JSON, with replay conventions in
    `candidate-probe-report.md` and its JSON. See
    `candidate-probe-final-receipt.json` for hashes and
    `candidate-probe-diagnostics.json` and `extra-diagnostics.json` for
    clone trace excerpts, room purchases and storage timing.

33. **R83 closed layout as a playbook opt-in, Levels 1 and 2 (2026-12-08).**
    Base `e1b2dba34` (the Training Room cap and sizing are in `fad84c875`;
    R94-R97 and the Presentation fix below follow it on `feature/bot-midgame`),
    simulation hash 584 unchanged, observation schema 16.
    The base is step 32's work (purpose-named dig marks, walled
    room sites, `RoomRectangleFacts`, `PlayerGuidanceRectangle` in the
    observation, an idle-mining metric); every new behaviour is gated by
    `layout: closed` in the playbook (`knowledge/playbooks/level1.yaml` and
    the new `level2.yaml`); a level without the line plays as before. Levels
    3, 4, 5, 6a and 6b are unaffected: byte-identical hashes and commands
    (R94-R97 are gated by `ClosedLayout` too). Level 1 seeds 1-3
    won at ticks 2141, 1987 and 2159; Level 2 seeds 1-3 won at 4967, 4197 and
    5537 with the army going trained and no creature lost. The step
    32 cohort and probe gates were not re-run on this build. All six suites
    pass (AI 1026, Behavior 837 with 5 skipped, Simulation 6448, Presentation
    3684, Tools 241, Core 60). Five reviewer rounds, no blockers.

    The owner's Level 2 complaints, watching the bot (2026-12-07/08), became
    rules R87-R97 in `knowledge/rules.yaml` (all proposed, `form: manual`
    except the tile targets): plan room squares over visible gold first
    (R87); no gold survey or scout tunnel while any gold is in view (R88);
    do not dig toward the heroes early, highlighted tiles (Level 2's (12,15)
    and (13,15)) are remembered between flashes and dug only once the army
    is ready (R89). Ready (R90; `PlayerStrategy.ReadyLevel` 0 means the
    Training Room's cap, `CampaignPlayerOptions.TrainingMaxLevel`, variable
    126, 4 as shipped; a playbook level is clamped to the cap; the Level 2
    Goblin level 4 and `CampaignPlayerOptions.Goblins` are gone, owner
    2026-12-08: "training room cap per level"): every fighter whose flower
    shows is at least level 2 and at least 75% of the front line
    (`FrontLine`: FightStyle Blitzer, Blocker or Flanker from the creature
    data; the Goblin is a Flanker, the Warlock Support) is at the cap;
    Support trains only to 2 (`TrainTo`); Library researchers stay while
    research is left. Gold rule: with a Training Room owned, gold below the
    payday budget for 240 ticks (`GoldStarvedTicks`) without rising from its
    low sends the army as it is; it fixed a Level 2 5x3 experiment that
    stalled. Training Room size (R91, general): places (`rooms.yaml`
    capacity per rectangle) are the trainees plus two spare, capped by the
    expected population (`FirstTrainingPlaces`); the room is grown as
    creatures arrive (Level 2 seeds 1-3: 3x3, 4x3, 5x3, 5x4), and also after
    it has been seen full for 30 s with trainees waiting (`TrainingCrowd`,
    `WatchTrainingCrowd`; the growth is latched until the room has more
    places); nobody is lifted into a full room. The owner's experiment with
    a forced 4x4 or 5x3 first room gave no reliable gain. R92 (Library 16
    tiles) is superseded by R2 and no longer listed, `level2.yaml` has no
    `rules:` or `tunable:` block; the Lair's spare beds stop at the placed
    creatures plus the owned Portals' capacity (R93).
    R94 (`PreDigPlannedRooms`): once the room being made is dug out or
    bought and waiting to be laid, the next planned room's way in and
    square are tagged, one room ahead; a room tagged ahead keeps no stall
    clock until it becomes the room being made. R95: an exploring (gold
    survey) dig never breaks the bot's own wall (own walls (15,39) and
    (16,36) beside fog on Level 2); a probe showed screen and bot agree, the
    neighbours are scanned-not-explored Rock drawn as Claim Scan
    ([fog-reveal-sources.md](../research/fog-reveal-sources.md)). R96:
    enemies within the home guard (8 tiles) are met by a party of 2n+1
    counting every intruder near home; only fight drops start the drop
    cooldown (`_lastFightDropTick`; work, training and hurt-out drops do
    not); Library researchers stay while research is left. R97: once the
    army is committed to the way, a fight against an enemy fighter takes
    every free fighter; enemy Imps alone do not call it. Gold surveys no
    longer open a wall of a room the player built (closed layout; native
    rooms keep their gateway): on Level 2 seed 1 they had opened the Lair's
    ring. Also in the build: loose gold is picked up and dropped on the
    Treasury or the Heart even when full; marks are dragged as straight runs
    and a whole hinted room square at once; Level 1 waits up to 800 ticks
    (`strategy.room-hint-wait`, provenance tuned) for the game's room
    highlight.

    Presentation (separate commit): `WorldView.TopEdges` requires the
    neighbour to be visible, so a tile dug in the fog no longer changes a
    visible own wall's top trim (owner screenshot, Level 2 Dwarves digging
    toward the wall); see
    [floor-and-terrain-pieces.md](../research/floor-and-terrain-pieces.md)
    "The quarters".

    Open from review, left by design and flagged to the owner: a highlighted
    way is committed once started and Level 1 commits instantly. R88's "in
    view" counts any known gold tile, so a map whose visible gold no route
    reaches would end the search for good (not seen on Levels 1 and 2).
    Open from the fifth review (R97): no repeat or strength guard beyond the
    40-tick drop cooldown; sleeping or eating fighters near home can be
    lifted; researchers can still go through the lone-defender path before
    the army is committed; the party gather continuation uses `needy: false`
    (pre-existing). Unanswered for the owner: whether a walled Training
    Room's capacity holds with an entrance gap in its ring, and whether
    sizing a growth for the whole Portal capacity (12,000 gold on Level 2)
    is wanted.

    The closed layout became every level's default in step 34; the
    statements above that Levels 3-6b are unaffected hold for this step's
    build only.

34. **Closed layout by default, Level 3 pass (2026-12-09).**
    Base `409e69a66` (trigger condition 68, simulation hash 585); the
    change below is uncommitted on `feature/bot-defence`, observation
    schema 16 unchanged.

    Default. The closed layout is every level's default for campaign runs
    (`CampaignPlayerSetup.DefaultLayout`; a playbook may say
    `layout: base`; `CampaignPlayerOptions.DefaultLayout` stays Base so
    unit tests keep the base behaviour). Default rooms for runs are Lair,
    Hatchery, Workshop, Treasury (R99; a playbook's rooms replace them).
    The owner chose (2026-12-09, option 1) to accept that Levels 4, 5 and
    6b stop winning until their own passes. Old base-layout results: Level
    4 won at 14005, Level 5 at 12325, Level 6b at 11665; Level 6a had no
    result either way.

    Level 3. Trigger condition 68 (committed in `409e69a66`) starts the
    Sentry tutorial; selecting the Sentry trap (GUI button Trap 3) lights
    action point 11 at (26,32). Owner recordings used:
    `F:/DK2Evidence/studies/l3-owner-20261208-2052--2026-12-08--001` and
    `l3-owner-20261209-1520--2026-12-09--001` (both won, turns 3099 and
    4591). Rules R98-R102 are in `knowledge/rules.yaml`:
    - R98: no lone drops in the closed layout, parties of 2a+1; the gold
      guard target uses `NearestAttacker`'s filters when the army is
      trained or no safe gold is known; R97's whole army is sent only after
      the way is committed.
    - R99: the default rooms above; the Treasury's growth waits for
      planned rooms still missing; a room site whose way in is another
      room's wall is abandoned at once.
    - R101: trap and door buttons are in `Offers.Panels`
      (`PlayerObservationBuilder`); the Sentry hint wait allows up to 4
      presses 100 ticks apart and is skipped with an enemy in view.
    - R102: doors (at route choke points or beside own traps, at most 3),
      traps beside gold that is unsafe from threats; gold counts as safe
      with own fighters outnumbering the threat or an own trap within 2
      tiles; gold under enemy trap cover is mined only while all known
      gold is covered (re-read each refresh).

    Results. Level 3 seeds 1-3 win at 2619, 2683 and 3416 (no result
    with the closed layout before this change; 4073 on seed 1 with the
    base layout). Level 1 seeds 1-3 win at 2141, 2005 and 2104 (the
    `strategy.room-hint-wait` proof in `level1.yaml` is re-stamped on
    hash 585), Level 2 seed 1 at 4802. All six suites pass (AI 1028 with
    two new tests, Behavior 837 with 5 skipped, Simulation 6453,
    Presentation 3685, Tools 241, Core 60).

    Open. R100 (a Hatchery sized by creature count, 5x5 for Bile Demons)
    is not built. Passes for Levels 4, 5, 6a and 6b. Left by review: Imps
    may mine beside fights when own fighters outnumber the threat or an
    own trap is near; the door and trap budget heuristics are untested on
    Levels 4-6. Level 4's pass is step 35.

35. **Closed layout, Level 4 pass: R104 "find the fort" (2026-12-09).**
    Base `a50ffb38f` (simulation hash 586, no simulation change, no hash
    bump); the change below is uncommitted on `feature/bot-defence`.

    Evidence. The owner's Level 4 recording
    `F:/DK2Evidence/studies/l4-owner-20261209-1730--2026-12-09--001` (won at
    turn 8913): he tunnelled up the east side, (34-39,22-37) at turn 6474,
    (34,13-18) at 7358, tagged a breach at (32,5) at 8292 and dropped the
    assault at (32-36,4-8). The run was long only because no Goblins came for
    a long time. Under the closed default the bot had no result in 57600
    ticks on seeds 1-3, because nothing in view gave it a target.

    Built. `CampaignPlayer.ExploreGoal` (`CampaignPlayer.Explore.cs`, rule
    R104, status proposed). With no playbook attack objective, nothing left
    for `TakeTarget` to take, no highlighted way, and the army ready (R90)
    with at least one fighter, `TakeTarget` falls back to an explore goal:
    the fogged tile beside another keeper's known ground nearest own floor,
    else the fogged tile nearest the middle of the largest fogged region
    (at least 40 tiles). The goal is kept until seen; it is dropped, and
    never chosen again, after 50 decisions running with no route (a single
    failure dropped goals that later routed, which broke seeds 1-2). The
    narrow take route tunnels to it; an enemy door between own floor and the
    goal becomes a door-assault target (`BarringDoor`), and `FindGoldSurvey`
    receives the goal too (both intended). The take route thinks "take route:
    no way found toward X" once per target.

    Trap assault. Among blocking enemy traps, one the party can land beside
    (own floor within `AssaultTiles`) now comes before the nearest-home rule;
    Level 4's moat trap at (26,15) hid the one at (33,7).

    Tests. Three new in `CampaignPlayerTests.Level4.cs`: explore toward
    enemy-border fog (fails without the enemy-border fog rule), no fighter
    means no explore, and the trap assault picks the landable trap (fails
    without the fix).

    Results at hash 586. Level 4 closed layout seeds 1-3 win at 6304, 6883
    and 7149 (before: no result in 57600 ticks on all three; base layout
    seed 1 won 12707). Level 1 seeds 1-3 (with playbook) win at 1830, 1706
    and 1860, Level 2 at 4911, 3974 and 5829, Level 3 at 2740, 2792 and
    3516. Level 5 seeds 1-3 and Level 6a seeds 1-3: no result (as before;
    owner-accepted in step 34). Level 6b with its playbook: seed 1 Defeated
    at 6261 (identical with the trap change disabled, so it predates this
    step under the closed default), seed 2 won at 31405, seed 3 no result.

    Open. A Dwarf lookout on Level 4 that the owner sniped with a possessed
    Dark Elf (a possession task, not built). The Guard Room highlight's
    duration (Q919). Passes for Levels 5, 6a and 6b, and the 6b seed 1
    defeat.

    Door pass (owner, 2026-12-09, watching the bot on Level 4; base hash
    587, no simulation change, uncommitted on `feature/bot-defence`).
    Two complaints: a Wooden Door blueprint at (29,34) beside the gold the
    bot was mining and had tagged, and a Sentry trap at the corridor choke
    point (24,46), where his own Level 4 game had a Wooden Door. Built:
    `PlayerTrapRoutines.DoorSiteSound` (no orthogonal neighbour of a door
    site is a known gold seam or marked for digging; `PlaceDoors` applies
    it) and `CampaignPlayer.DoorWanted` (`PlaceDoors`' gates: closed layout,
    door offered, gold not short, an affordable door leaving the kept gold,
    fewer than `MaxDoors` 3 own doors with blueprints). While it holds, the
    trap routine leaves sound choke points not in the refused-door list to
    the door, and it never places on a door's tile or the pending
    blueprint's (R102's note). Observation schema 17: `Doors` includes the
    viewing keeper's own door blueprints, `PlayerVisibleDoor.Blueprint`
    (a human sees them on screen; another keeper's stay hidden; a
    blueprint never reports `Locked`; `ToggleLock` is offered only for a
    built own door). Before, the bot never saw its blueprint, judged it
    refused after 200 ticks, placed a fourth door past `MaxDoors` and let a
    trap take its tile (seed 1: door (24,28) at 4217, trap there at 4441).
    Results: Levels 1-4 seeds 1-3 all win: Level 1 at 1830, 1706 and 1860,
    Level 2 4911, 3974 and 5829, Level 3 2711, 3007 and 2833, Level 4 6761,
    7018 and 10964 (6304, 6883 and 7149 before; seed 3 is slower). Level 4
    seed 1 places doors at (24,39), (24,46) and (24,51), no fourth door, no
    trap on a door tile, no door beside gold. All six suites pass (AI 1033,
    Behavior 838 with 5 skipped, Simulation 6540, Presentation 3714,
    Tools 241, Core 60). New tests: `DoorSiteSound` on a grid (gold, marked
    rock, marked gold, diagonal seam), the choke-point door against a
    no-door control, and `PlayerObservationDoorTests` (blueprint reported,
    never locked, no `ToggleLock` from a blueprint alone).

36. **Level 5 pass, part 1: bridge the closed route, gold across the water (2026-12-12).**
    Base master `b8e895ace` (simulation hash 595, observation schema 17, no
    simulation change); uncommitted on `feature/bot-defence`.

    Evidence. The owner's Level 5 recording
    `F:/DK2Evidence/studies/l5-owner-20261211-1526` (won, 6549 turns; the
    live capture failed because `-Map` was given as 50x55 and the level is
    51x55). He built about 30 Wooden Bridges and took the gold across the
    water (R105); he raised Skeletons on the Fear traps and met the Lord's
    march at a defended crossing (R106); he held each patrol side with a Guard
    Room, a few Dark Elves, Warlocks and Sentry traps (R107). R105 is
    built; R106 and R107 are proposed, not built (`knowledge/rules.yaml`).

    Built. (1) `CampaignPlayer.Bridge()` in the closed layout bridges along
    a freshly planned `FindTakeRoute` to `TakeTarget` once `NonWorkers` reaches
    `AssaultParty` (4); `BridgeAlong` is factored out of `BridgeTakeRoute`.
    Before, the closed route digger never stored its route, so a tunnel
    stopped at the water's edge (Level 5: (14,38) toward the hero Prison) and
    no bridge followed. The fighter gate exists because Level 5 seed 1 bridged
    toward the heroes with no fighter and lost the Heart. (2) R105
    `GoldAcrossWater`: closed layout, a Portal claimed at least once
    (`_portalClaimed`, latched per decision), the treasury below three
    paydays' need (floor 2000), and under 10 known gold tiles reachable on
    foot. The best known gold field near known water (8-connected; value gold
    plus half the adjacent fog, at least 4; outside trap cover and threat)
    becomes `TakeTarget`'s target first and its fallback, tunnelled to and
    bridged along. Cached per tick. Thoughts: "gold across" (the choice, or
    why not) and "no Imp free to mine the front". An earlier variant without
    the water and need gates broke Level 4 (it chased the moat gold with
    150k banked). (3) The route to that field was never found ("no way found"
    on every attempt): `FindTakeRoute` keeps one cheapest predecessor per tile,
    the cheapest path toward the north gold entered the dungeon over the
    Portal's floor, so every floor tile's next step was own room floor (never
    a landing) and the real exit, the west corridor (11-14,21) onto the water
    where the owner bridged, was hidden. New parameter `ownGoal`
    (`OwnGoal(target)`: target is `_goldAcross`): the search does not expand
    onward from own non-bridge room floor. Only `MarkTakeRoute` and the
    closed-layout bridge pass it. Measured and rejected (seeds 1-6): for every
    goal, Level 6b won 1 of 6 against 4 of 6; for the explore goals too, Level
    4 seed 3 lost its win. Tried and dropped: a 10-tile landing cap (Level 5
    identical without it), giving up on a stalled field after 800 ticks, and a
    sticky gold-across choice (cost Level 5 seed 1).

    Tests. `CampaignPlayerTests.Level4.cs`:
    `WithGoldLowTheClosedDungeonTunnelsThenBridgesToAFieldAcrossTheWater`;
    `CampaignPlayerTests.Level5.cs`:
    `ARouteOutIsNotHiddenByACheaperPathThroughTheDungeonsOwnRoom`.
    All six suites pass (AI 1039, Behavior 839 with 5 skipped,
    Simulation 6621, Presentation 3720, Tools 242, Core 60).

    Results at hash 595. Levels 1-4 seeds 1-3 all win: Level 1 at 1830, 1706
    and 1860, Level 2 2785, 2665 and 3062, Level 3 2711, 3088 and 2833,
    Level 4 6634, 7005 and 10462. With the route fix (3), closed layout,
    57600 ticks: Level 5 seeds 1-6 win seeds 1, 3 and 5 (11971, 10810,
    10443); seeds 2 and 4 no result; seed 6 Defeated at 4231 (same on the
    build without the fix, which won 0 of 6 with seed 6 Defeated and the
    rest no result; baseline mined only 27-30k gold and income stopped near
    tick 9600). Level 4 seeds 1-6 all win at the same ticks as without the
    fix (6634, 7005, 10462, 8092, 7907, 8934). Level 6b does not use the
    gold-across route and matches the build without the fix (seeds 1, 4, 5,
    6 win 13289, 22733, 22887, 23311; seed 2 no result; seed 3 Defeated at
    12732). Levels 1-3 seeds 1-3 won on an earlier, broader version of the
    fix and were not re-run on the final one.

    Open on Level 5. Seeds 2 and 4 stall after mining 48-52k: the Treasury
    fills (gold pinned at 16000 with 9 tiles) and mining pauses;
    `GoldAcrossWater`'s need gate (three paydays) drops the chosen field and
    the dig recovery untags the way; the owner's south-east field
    (29-39,33-49) is unseen, so never chosen; hero patrols at the Portal's
    west doorway refuse the landing there (R107 not built).

    Next. Step 37 names the gold fields so the stalls above no longer
    hide the owner's south-east field. Step 3, R107 patrol defence (a Guard
    Room per side). Step 4, R106 (Skeletons on Fear traps). Passes for
    Levels 6a and 6b stay open.

37. **Level 5 pass, part 2: the playbook names the gold fields (2026-12-14).**
    Uncommitted on `feature/bot-defence`; no simulation change.

    Evidence. The owner played Level 5 in our Godot build with an input
    journal (`F:/DK2Evidence/studies/l5-owner-godot-20261213-1550`; replayed
    tick for tick in the harness, all 6997 hashes matching, on a scenario copy
    with `random: modern`: a played game uses the default generator, only a
    bot-watched one `random: dk2`). His economy: Treasury 16 tiles at tick
    1200, the hero Prison taken at 2200, 72 bridge tiles by 6600 toward five
    gold fields, 25 Imps by 6000, gold held near 60k. The bot's stalls come
    from knowing no more gold: the fields stay in its fog. The owner approved
    letting the playbook name them.

    Built. A playbook's `plan.gold: [[x, y], ...]` (`PlaybookFile`,
    `Playbook.Gold`, `PlayerStrategy.GoldAt`). In `GoldAcrossWater`, when no
    field of known gold is worth the crossing, `NamedGoldField` picks the
    nearest named tile that is not own, not beside own floor, not known
    non-gold, not under enemy trap cover and not set aside.
    `NamedGoldGivenUp`: when the dungeon's nearest open tile comes no nearer
    for 1600 ticks the field is set aside for 6000 (a field unchecked for more
    than 100 ticks restarts its count). `level5.yaml` names seven tiles,
    (18,46) (32,42) (11,10) (29,34) (27,3) (32,22) (16,13), each terrain 6
    (gold) in the level's map file. Other levels have no `plan.gold` and are
    unaffected.

    Tried and dropped (seeds 1-6): a Level 5 Imp minimum and maximum of 25 (2
    wins against 3; the bot reached only 13-17 Imps, Create Imp refused as
    "too dear for net mana" while mana sat capped), and accepting a room
    site's dug but unclaimed planned entrance (the Treasury was rejected four
    times for exactly that and stood only at tick 4609; the fix built it at
    4033, but Level 5 fell to 0 wins and Level 4 seed 4 was defeated).

    Results, closed layout, 57600 ticks, Level 5 seeds 1-6. The committed
    build won seeds 1, 3 and 5 and mined 369k gold by tick 10000 in total;
    with `plan.gold` it wins seed 1 (9719) and seed 2 (12113) and mines 418k;
    seed 4's total is 96k against 51k. Seeds 3 and 5 now lose: they spend
    their gold by tick 12000 and then cannot afford bridges (bridges need
    gold above the payday reserve), so the give-up fires (seed 5 sets aside
    (18,46), (32,42) and (27,3)) but nothing is reached. All six suites pass
    (AI 1044, Behavior 843 with 5 skipped, Simulation 6750, Presentation
    3785, Tools 247, Core 60).

    Next. Step 38 keeps the way south open, which was the blocker for seeds
    3 and 5; keeping gold back for bridges and then more Imps and income
    (step 2, money) remain.

38. **Level 5 pass, part 3: keep the way out to the south (2026-12-14).**
    Commit 56d215926 on `feature/bot-defence`; hash 606.

    Evidence. The owner: "keep the way out to the south". The closed-layout
    bot plans its rooms at tick 5, while the land is fog, and their walls
    closed the Heart in on every side (seeds 3 and 5: Treasury east, Lair and
    a Hatchery south, Workshop west). No take route reached the hero Prison
    at (24,42); seed 5 logged "no way found toward (24,42)" at tick 1769
    with 28k gold in the Treasury, so the way out, not gold, was the blocker
    in step 37's seeds 3 and 5.

    Built. `CampaignPlayer.WayOut.cs`: when the playbook names a take target
    in the closed layout, the first 10 tiles of a straight line from the
    Heart's centre along the axis the nearest not-yet-own target lies furthest
    along (past Heart floor, stopping before known water, lava or rock that
    cannot be dug) are kept. `ChooseRoomSite` refuses scanned and fogged room
    sites whose floor and ring cover a corridor tile (a grown room only for
    tiles its original does not cover) and writes a "room site" thought with
    the refusal count when it changes. Guidance rectangles and guard-room
    squares are not held to it. `PlanTakeRoute`: in the closed layout the
    playbook's take route may start from own Heart or Portal floor through
    its wall (`allowNativeRoomRoot`), and such a route is kept between
    refreshes while its first step is the room's own wall (`NativeRouteRoot`).
    `PlanTakeRoute` runs only when `strategy.route-take` is set, which only
    Level 6b's playbook does, so this part had no effect on Level 5; Level 5's
    gain came from the corridor alone (step 39 gives Level 5 the way through
    the wall).
    Tests: `ARoomIsNotSitedWhereItsWallsWouldCloseTheWayOutToTheTakeTarget`
    and `AClosedDungeonsWayToTheTakeTargetStartsOutOfTheHeartThroughItsWall`,
    both red without their fix.

    Tried and dropped. A shortest-way length check per room site refused
    nothing (fog counts as open, and each room adds only a small detour). A
    slanting corridor lost Level 5 seed 1 (the Lair waited until tick 2073,
    defeated at 4131). Following the playbook's take itinerary instead of the
    nearest target dropped Level 6b from 3 wins in 6 to 1. Keeping gold for
    bridges (the owner's earlier request) was not built; that held only while
    the dungeon was walled in, and step 39 shows the request was right once
    the way out was open.

    Results, closed layout, 57600 ticks. Level 5 seeds 1-6: before 2 wins
    (seed 1 at 9719, seed 2 at 12113; seeds 3-5 no result; seed 6 defeated
    at 4231); after 6 wins (11496, 10408, 10406, 8418, 10264, 13506). Gold
    released by tick 10000 per seed: 97k-121k (12k-105k before). Level 6b
    seeds 1-6 identical to a build of 7cf9a91ed (seeds 3, 4 and 6 won at
    15120, 18649 and 26140; seeds 1, 2 and 5 no result). Level 4 seeds 1-6
    all won; Level 1 seed 1 won at 1830, unchanged. All six suites pass (AI
    1046, Behavior 845 with 5 skipped, Simulation 6787, Presentation 3840,
    Tools 247, Core 60).

    Next. Step 39. Step 3, R107 patrol defence (a Guard Room per side). Step
    4, R106 (Skeletons on Fear traps).

39. **Level 5 pass, part 4: out through the Heart's or the Portal's wall, and a
    bridge to the gold field (2026-12-15).**
    Uncommitted on `feature/bot-defence`; no hash change recorded here (master
    has since moved to hash 611; these numbers were measured before that merge
    and it will be measured separately).

    Evidence. Level 5's Portal (16,21) stands two tiles north of the Heart
    with only the Heart's wall between. `MarkTakeRoute` found no ordinary take
    route, the bot logged "no way found toward (16,21)" at tick 5 and did
    almost nothing from about tick 400 to 2000 on every seed (first Lair at
    about 2100-2300; the owner had it by about 600). Step 38's `PlanTakeRoute`
    change never ran on Level 5 (no `strategy.route-take`).

    Built. (1) `CampaignPlayer.TakeRoute.cs`, `MarkTakeRoute`: when no
    ordinary take route exists, a closed dungeon's route may start on own
    Heart or Portal floor and dig out through that room's wall
    (`allowNativeRoomRoot`). A miss is searched again only after 16 ticks
    (`_nativeRouteMiss`), because it searches the whole map. (2)
    `CampaignPlayer.cs`, `Bridge`: the span toward the bot's own gold-field
    goal (`OwnGoal`) no longer waits for the payday reserve, only for what the
    same decision already ordered (traps, counted once). Every other span
    still waits. With only (1), 8 of 18 Level 5 seeds laid no bridge and went
    broke (seed 12 held 1737 gold against a payday need of 4116 with a field 8
    tiles away).
    Tests: `AClosedDungeonWithNoCorridorDigsOutThroughTheHeartsOrThePortalsWall`
    (Heart and Portal cases) and
    `OnlyTheBridgeToAGoldFieldIsLaidBeforeThePaydayIsCovered` (its other case
    checks the reserve still holds for other goals), red without the change.

    Declined in review. Opening the Heart's wall only when no corridor floor
    exists anywhere: on seed 1 a corridor existed but was walled in, which is
    the case being fixed.

    Results, closed layout, 57600 ticks (build before the hash 611 merge).
    Level 5 seeds 1-18: step 38's commit won 16 (seed 7 Defeated at 3581 with
    no fighter, seed 16 no result); (1) alone won 10, no defeats, 8 no result;
    both won 17, no defeats, seed 4 no result. Seeds 7-18 had not been looked
    at before step 38 was committed, and won 10 of 12 there. Level 4 seeds 1-6
    all win (7498, 7821, 7424, 7777, 7923, 9067). Level 6b seeds 1-6 unchanged
    (wins on 3, 4 and 6 at 15120, 18649, 26140; the others no result). Level 1
    seeds 1-3 win at 1830, 1706, 1860; Level 2 at 2679, 2590, 3216; Level 3 at
    2711, 2457, 2833. Suites pass (AI 1050, Behavior 845 with 5 skipped,
    Simulation 6787, Presentation 3840, Tools 247, Core 60).

    The owner raised Level 5's Dark Elf cap from four to six (2026-12-15;
    R107 and `level5.yaml`); the bot does not enforce it, R107 is not built.

    Next. Level 5 seed 4 holds 10-20k gold but finds "no fitting walled
    rectangle for TrainingRoom" and stays at five fighters. Then Level 6b (3
    of 6), R107 and R106.

## Open

- Level 6a mining follow-up accepted by the owner: timed survey recalls interrupt ongoing excavation.
  Keep the restored frozen policy here; investigate the separate survey lifecycle change using step 27
  and its seed 1/3 forensic evidence, without changing the established gold metric.
- Next work, from the owner's 2026-12-02 Level 6b play and watch of the bot on seed 5 (hash 562): R83 (closed
  dungeon layout: exact walled rooms, one-tile corridors, narrow gold tunnels), R84 (rock between the dungeon and
  the approaches, one corridor, the strongest door, two Sentry traps in front) and R85 (meet even a lone attacker with
  an overwhelming party dropped together). The restored R85 trial is rejected and parked (steps 28–29);
  the merged-base advance candidate is also rejected and parked (step 30).
  R83 is every level's default for campaign runs (steps 33-34), with Level 4 winning again in step 35; the all-levels candidate of step 32 was rejected.
  The accepted mining hardening remains separate (step 27). R86 (owner, 2026-12-03): when the game shows a creature unhappy for
  hunger, no lair or no pay, the bot picks it up and drops it on the Hatchery, a Lair or the Treasury. Building it
  needs the status flower's grievance (lair, pay) in `PlayerCreatureSummary`, which carries only Hungry today; what
  a creature dropped on a Treasury does for its pay is unresearched. R83, R84 and R86 remain proposed with
  `form: manual`. R83 supersedes the least-digging room site.
- Does DK2 pull a creature torturing itself off the rack when it grows hungry? The owner remembers a self-strapped
  Mistress getting up on her own; no binary source is found (state-category-hooks.md). Our simulation does not (only a
  call to arms or the Heart's alarm, state 135); the bot lifts it off either way.
- The Level 6 wage reserve is built (step 9). Reachable Treasury funding and separate facilities for converted
  heroes (R74) remain open. Step 17 records the rejected reachable payroll trial.
- The western Portal recruitment target is a recruit by t10000 in a majority of Level 6b seeds.
- Answered by the owner (2026-11-26), from step 8's review: an Imp left at the bridge end would have claimed past the
  broken door unaided (his drop past it 237 ticks after it fell was not needed), so `Reach`'s Imp on the last own tile is
  enough; and the Hand can drop a creature onto an own tile holding a trap and onto a half-built bridge, so `Reach` need
  not avoid either (it avoids only enemy trap reach and refused drops).
- `level6b.yaml`'s `attack-party` 6, `attack-levels` 20 and `door-army` 15 are fits to our runs although labelled
  researched.
  `BarringDoor`'s "door between the party and the goal" is a straight line, not a path.
- `Work` can leave a hungry creature untrained when nothing else lifts it to the Hatchery. The router treats any
  non-zero lock mode as locked while `PlayerVisibleDoor.Locked` is mode 3 only (only modes 0 and 3 occur today).
