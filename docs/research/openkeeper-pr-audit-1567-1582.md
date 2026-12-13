---
systems: [tooling-process, art-assets, creatures, combat, campaign-triggers, rooms, data-formats]
---
# OpenKeeper PR relevance from #1567 to #1582

Reviewed 2026-12-13, continuing the [December 9 audit](openkeeper-pr-audit-1545-1565.md).
The local marker was 1565. GitHub lists 16 newer PRs; #1566 is not a PR.
Nine are merged, six open, and #1582 is an open draft at this check.

Initial review scope: fetched each PR's body and changed-file patches through the GitHub connector.
Compared relevant production changes with this checkout, its tests and existing KB.
For #1569, inspected its file inventory and test-harness scope rather than individually
reviewing all added tests. Fresh Ghidra reads were limited to the effect initializer
and update behind #1568; the Blood Pool record was also read from the installed KWD.
Other native statements below link existing research or are attributed to upstream.
No gameplay experiment or upstream build was run. OpenKeeper remains facts only
(ADR-0003); no source or tests were copied.

| PR | State at review | Relevance to this checkout |
|---|---|---|
| [#1567](https://github.com/tonihele/OpenKeeper/pull/1567) | Merged | Already covered: `RoomConstructionParticles` chooses a random start scale and targets start × ratio; `ConstructionParticle.ScaleRaw` uses once-truncated integer steps. `RoomConstructionParticleTests.ScaleGrowthAddsTheOnceTruncatedIncrementOnEachUpdate` pins this. The native integer stepping is more exact than the PR's floating interpolation; see [construction effects](room-construction-effects.md). |
| [#1568](https://github.com/tonihele/OpenKeeper/pull/1568) | Merged | **Built: Q927**, [lifetime alpha](room-construction-effects.md#lifetime-alpha-beyond-the-construction-elements-q927). `EffectElementFadeTests` covers the particle and RGBA draw paths; Godot carries the alpha and blend selection. Native visual acceptance remains open. |
| [#1569](https://github.com/tonihele/OpenKeeper/pull/1569) | Open | Java tests and test-runner isolation, with no production Java changes in the patch. Useful scenario ideas, not a DK2 specification or grounds to copy GPL tests. Passing existing code is not independent fidelity evidence. |
| [#1570](https://github.com/tonihele/OpenKeeper/pull/1570) | Merged | Adds a default-off client graphics switch for #1571–#1574. No simulation behavior to port. The clone's fidelity policy already requires evidence before adding effects. |
| [#1571](https://github.com/tonihele/OpenKeeper/pull/1571) | Open | Optional Reaper eye glow: point 7000, effect 241, three-second glow and five-second reset. Upstream explicitly chooses these timings. Do not adopt as original behavior; see the [previous point audit](openkeeper-pr-audit-1545-1565.md), #1558. |
| [#1572](https://github.com/tonihele/OpenKeeper/pull/1572) | Open | Optional Reaper scythe blood drip at point 10000, effect 280. Default-off rendering guard is present. Upstream presents the connection as an addition, not a recovered DK2 rule; no parity implementation. |
| [#1573](https://github.com/tonihele/OpenKeeper/pull/1573) | Open | Optional charge-up effects at point 3000. Spell-to-effect mapping and size/speed factors are explicitly OpenKeeper choices. Keep outside faithful behavior. |
| [#1574](https://github.com/tonihele/OpenKeeper/pull/1574) | Open | Optional ready-state Lightning Trap arcs, gated by the switch and upstream's trap recharge state. Upstream says DK2 never enables these arcs. The stacked patch also contains dependency work already covered by #1546/#1565; its whole diff is not a list of new trap rules. No parity implementation. |
| [#1575](https://github.com/tonihele/OpenKeeper/pull/1575) | Merged | Client debug command showing model control points. Useful future asset-inspection tooling, with no gameplay consequence. Its claim about a dormant native debug flag was not independently re-read here. |
| [#1576](https://github.com/tonihele/OpenKeeper/pull/1576) | Merged | Java coverage reporting/CI only; no DK2 rule. Upstream coverage percentages are its measurements, not ours. |
| [#1577](https://github.com/tonihele/OpenKeeper/pull/1577) | Merged | Stops walking a removed/dead creature's Java trigger controller, after polling death events. The analogous dangling-controller path was not found here: `CreatureUpdateSystem` checks `LinkWorld` before `RunCreature`, which also skips `NoState`. Existing death-event semantics remain separate; this is not evidence to suppress all dying-creature triggers. |
| [#1578](https://github.com/tonihele/OpenKeeper/pull/1578) | Merged | Skips held non-workers during defeat; upstream explicitly leaves the native hand branch uncertain. `DefeatRules.ScatterCreatures` already skips held creatures, including workers. `DefeatTests.DefeatLeavesAHeldCreatureAloneUntilItIsReleased` now pins the held/released non-worker path without changing behavior. Worker equivalence remains outside this PR; see [004DAA10](functions/004DAA10.md). |
| [#1579](https://github.com/tonihele/OpenKeeper/pull/1579) | Open | Replaces polled player-creature records with immediate events; fixes upstream Level19's spawn/count lag in one trigger walk. Our `TriggerExecutor.CreatureCount` and `MoodCount` read `world.Creatures` directly. `TriggerExecutorTests.APlayerTreeCountsACreatureCreatedEarlierInTheSameWalk` now pins that visibility without changing behavior. It is a synthetic regression, not a Level19 campaign run or a new corpse/held-counting rule. |
| [#1580](https://github.com/tonihele/OpenKeeper/pull/1580) | Merged | Drops a combat target lacking a Java `Position`. Our `HeldAttackableTests` already asserts that both `IsAttackableOnMap` and `FightRules.TargetIsValid` reject a held victim; the representation and failure mode differ. |
| [#1581](https://github.com/tonihele/OpenKeeper/pull/1581) | Merged | Grows an egg only on successful hatch completion, not every Java state exit. Our shipped-animation path in `HatcherySystem` walks current objects, skips held/carried eggs, and hatches on `ProcessCount`; no analogous exit callback survives object removal. This assessment excludes the synthetic-definition fallback. |
| [#1582](https://github.com/tonihele/OpenKeeper/pull/1582) | Draft | jMonkeyEngine 3.10, display backends and shaders. No direct C#/Godot or DK2 simulation work follows from this engine migration. |

## Follow-up and limits

Q927 was the only newly established parity gap from this range and is now built.
Held-defeat and same-walk creature-count regressions cover existing behavior.
The optional extras are deliberate upstream additions and do not justify enabling
them in the clone. The numeric marker tracks new PR numbers; it does not certify
subsequent updates to older PRs or later revisions of these still-open PRs.
