# Campaign bot: the owner's strategy from a won Level 6b (draft)

> Draft, not reviewed. What the owner's recorded win of Level 6b ("Rout") shows, read from the commands and the live
> state capture, to be turned into rules and the 6b playbook. Built so far: R75's Calm, R78, R79 and `knowledge/playbooks/level6b.yaml`
> (status: [Level 6 plan](2026-11-18-campaign-bot-level6.md), steps 5 and 8); R77 is not built.

## Evidence

- Commands: `F:/DK2Evidence/studies/l6b-owner-20261118-1531--2026-11-18--001/` (`commands.tsv`, `camera.tsv`, the
  `.sav`): 11,038 turns, 1,657 commands, 47 minutes, recorded by `tools/oracle/play-record.ps1`.
- State: `F:/DK2Evidence/studies/l6b-owner-20261118-1531-live--2026-11-18--001/level.dk2cap`, every world tick 1-11,038
  of the live game (none torn or missed), polled from outside by `reverse-engineering/dk2live.py record` while the owner
  played (`tools/oracle/play-record-live.ps1`); no replay, so no replay desync. Read with `dk2capture.py`.
- Ids: rooms as `RoomTypeId`; spells 2 Possession, 4 Create Imp, 6 Thunderbolt, 10 Heal, 14 OneShotReaper (the
  Horned Reaper talisman); trap 3 Sentry, 8 Fear; door 1 Wooden, 6 Barricade; creatures 1 Imp, 5 Warlock, 6 Dark Elf,
  7 Goblin, 9 Skeleton, 10 Troll, 13 Knight, 16 Wizard, 18 Thief, 25 Guard, 27 Horny, 29 Lord of the Land (game data).
  Action 88 activates a selected Special (game-actions.md); action 53 once, at ordinal 10237, not yet named.

## What happened

- **Ironhelm never fled.** The Lord of the Land (thing 419, 10,500 health) walked his castle (x 16-32, y 6-13) all
  game. The third hero strapped to a device was at tick 1,871; in our simulation the flight starts 9,600 ticks after the
  third strap (Level 6b bot runs), which would be tick ~11,471. The owner killed him at ~10,868, about 600 ticks before.
  Whether the original's timer is the same is not checked against the original.
- **Torture for the map.** 16 heroes strapped from tick 226 (Wizards, Thieves, Guards, one Knight); the owner: "I
  tortured a lot of heroes, they revealed a lot of map for me". At the win the army held one Knight and 10 Skeletons and
  no Guard, Wizard or Thief: the tortured died on the devices or starved into Skeletons in the Prison (R71, R72).
- **28 Heals** from tick 4,193 to 10,329, on prisoners and the army.
- **Neutrals and a Portal.** Five creatures went from neutral to the owner at ticks 2,555-2,956 (the neutral Trolls in
  the west, 12-17,72-73); the owner sold the rooms there (11-17,71-77). The Portal (6-8,35-37) was claimed at tick
  6,881 and brought 12 creatures (ticks 6,981-10,605): 5 Dark Elves, 3 Warlocks, 2 Goblins, 2 Trolls; no Mistress.
- **No Mistress (owner's question, "a possible dk2 bug?"): most likely bad luck, not a bug (HYPOTHESIS; the owner accepts it, 2026-11-18).** Level 6b pools
  Mistresses for the keeper (25), her attraction is the Torture Chamber at any size, and the Portal's cap (15) never
  filled (portal-born creatures only count). The type is drawn by weight (portal-creature-action.md, `004DBF90`,
  `PortalChoiceRules`): the 9-tile pre-placed Torture Chamber gives her weight 5 against larger rooms (the Guard Room
  reached 29) and other types' newly-noticed boosts, so her share was about 25-31% a pick, falling to 4-10% at the
  last two; no Mistress in 12 picks has about a 3% chance. Not done: replaying the 12 random draws from the capture's
  RNG seeds, which would settle it.
- **The army at the win** (full snapshot, tick 11,038): 8 Trolls, 5 Warlocks, 5 Dark Elves, 5 Goblins, 10 Skeletons,
  1 converted Knight, Horny, 20 Imps; 5 heroes left on the map.
- **Routes.** One-tile Wooden Bridges at (36,60), (39,60), across the hero bridge outpost (57-61,53-54), at (42,19)
  beside the hero Guard Room, and at (35,10), the water before Ironhelm's castle door (33,10).
- **West Hero Gate held.** Barricades at (2-4,70) and Sentry traps at (3-5,69), in front of the west Hero Gate (2-4,71).
- **The ambush, last.** A Guard Room at (44-47,9-12) on Ironhelm's road west of the Hero Gate (tick ~9,860), 8-9
  Skeletons in it at the end; a wall of five Sentry traps across the road at x 40, y 8-12, with Fear traps at (40,8) and
  (40,13) (ticks ~10,220-10,260): between the castle and the gate, in case he ran.
- **The kill.** The bridge at (35,10) (tick ~10,460), then the Horned Reaper talisman cast at the castle door (33,10)
  (ordinal 10,746); Horny appears at (35,10), Ironhelm fights at (32,10) from tick 10,749 and is dead by 10,868. The
  talisman is not needed to win: "reaper is not neccessary to win this level, I used it just so it wouldnt go to waste"
  (owner, 2026-11-18).
- **Roles (owner, 2026-11-18).** "I made a lot of imps maybe 23 in total" (the capture: 7 at the start, 15 by tick
  6,000, 23 by 9,000). "I was using those starting 3 goblins to push heroes out and break doors, dropping them next to
  enemy doors to destroy them" (R78). "also used warlocks as support".
- **Into the castle (owner, 2026-11-18; HYPOTHESIS).** Breaking Ironhelm's door did not send him off at once in the
  owner's memory: "only after my imps got inside did he started attacking outwards". The capture fits that: the first
  own creature in his castle (16-32,6-14) was an Imp at (32,10), just inside the door (33,10), at tick 10,630; Ironhelm
  walked from (20,11) to (32,10) within 100 ticks, fought there and died beside it (~10,868). The tick the door fell is
  not taken from the capture, so whether the breach or the creature inside set him off is not settled, nor whether a
  level trigger did. Our simulation sent him and five escorts to the Hero Gate 8 ticks after the door fell (Level 6b run,
  2026-11-18); he fought the party at the door on the way and walked on to the gate. Either way he leaves by the door,
  fighting what stands in it, so what waits there decides it; whether the simulation's trigger matches DK2's is open.
- **Dropped creatures and doors (owner, 2026-11-18):** they hit an adjacent enemy door "after getting up" from the drop,
  as `0x00481400` (door-blocking.md section 8) and the simulation's DropCombatRules have it.
- **Possession, twice:** a Goblin around the western bridges (34-38,59-60), ticks ~4,544-4,704; a Skeleton by the Hero
  Gate (50,7), ticks ~9,983-10,132. Why (owner, 2026-11-25): "the goblin was to form a party and destroy a sentry
  trap"; the Skeleton "possibly the same reason". So the owner possessed to lead a party against a trap (R14, R35), not
  to break doors; the bot's door breaker (Level 6 plan step 7) is this player's design.

## For the bot (to plan)

- Do not wait for him to flee: once the road is held (Guard Room with Skeletons and a trap wall between his castle and
  the gate), strike him at his castle door with the army (the owner spent the Reaper talisman there only so it would
  not go to waste; it is not needed).
- Torture early and often for map; keep the count of heroes strapped in mind against the flight clock.
- Hold a second Hero Gate with Barricades and Sentry traps in front of it.
- Bridges, one tile at a time, are how the owner crossed water toward every objective.
- Put Skeletons in a Guard Room on the road to be held (R77).
- The bot has no Barricades or trap walls on a chosen road yet (the talisman is not needed). Possession for the bot is
  being built on master (owner, 2026-11-18); merge it before planning on it.
