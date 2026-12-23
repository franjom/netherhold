---
systems: [tooling-process, rooms, creatures, combat, audio, campaign-triggers]
---
# OpenKeeper PR review, #1806–#1915

Reviewed 2026-12-23, continuing the [audit through #1804](openkeeper-pr-audit-1795-1804.md). 67 PRs, 26 merged
and 41 open; the numbers missing from the range are issues. Each PR's description was compared with this
checkout and the function KB. DKII.EXE was read again for the bug and the new gaps below. A match rests on our
existing records, which carry their own gaps, and was not read again. No PR was checked by playing the game,
and nothing here is built yet. OpenKeeper is facts only (ADR-0003).

| Verdict | PRs |
|---|---|
| Matches | 32 |
| Bug of ours | 1 |
| New gap | 5 |
| Gap already recorded | 5 |
| Upstream differs from DKII.EXE | 1 |
| Not applicable (Java, engine, tools, OpenKeeper's own choice) | 21 |
| Not settled here | 2 |

## Bug of ours

**Terrain damage runs once a second, not every turn** ([#1875](https://github.com/tonihele/OpenKeeper/pull/1875)).
STRONGLY INFERRED from the disassembly. [Creature_Update](functions/00488930.md) at `0x0048A674..0x0048A789`
passes the terrain's Damage word to the health routine on every creature turn, with no timer. The loader copies
the word unscaled (`0x004F66E0`), so the shipped values are per turn:

| Terrain | DK2, a turn | DK2, a second | Ours, a second |
|---|---|---|---|
| Water, Lava | −100 | −400 | −100 |
| Hero Lair, a keeper's creature | +67 | +268 | +67 |
| Hero Lair, a hero | +134 (the regeneration arm `0x00488A8F` and this one) | +536 | +67 |

`CreatureHealthSystem.Execute` applies `TerrainHealthPerSecond` behind its once-a-second gate. Two tests are
missing from ours as well: a flying creature ([0048ED40](functions/0048ED40.md)) takes nothing, and one still
above its floor takes half, rounded toward zero. The fix changes health, so it needs a hash bump. Q118, Q766.

## New gaps

1. **Pay day is not announced** ([#1869](https://github.com/tonihele/OpenKeeper/pull/1869)).
   [004BE1A0](functions/004BE1A0.md) posts message 0x2E at `0x004BE1E3`, before the wages. `PlayerMessageKind`
   has no type 46 and `PaydaySystem` posts nothing. Q1277.
2. **Mana Vaults change hands silently** ([#1849](https://github.com/tonihele/OpenKeeper/pull/1849)).
   [Tile_SetTerrain](functions/0044FC40.md) posts 0x20 to the new owner and 0x23 to the old one, both with subtype
   0x11F, when terrain 0x1F or 0x20 is laid for another owner. Our speech table already has the 287 rows; nothing
   posts them. The same function posts 0x30 for a Special lying on a tile that changes owner, which the PR does
   not mention and ours lacks too. Q1277.
3. **No straw from a struck Training Dummy** ([#1885](https://github.com/tonihele/OpenKeeper/pull/1885)).
   [State 18](functions/004A13F0.md) asks the object's effect word (file 0x358, shipped 80) at `0x004A1487`.
   `ObjectReactionRules.Step` builds the spin and the sound only. Presentation. Q1278.
4. **The Temple's candles do not burn** ([#1896](https://github.com/tonihele/OpenKeeper/pull/1896)).
   [Process 33](functions/004A29E0.md) asks the candlestick's effect word (shipped 323) at height 0x400, then
   counts four seconds of turns down to 0 and asks again. We place the candlesticks without it. Presentation. Q1278.
5. **Game speed 1** ([#1894](https://github.com/tonihele/OpenKeeper/pull/1894)). The slider goes from 1 to 16, but
   [0050C800](functions/0050C800.md) limits the speed to 2..16 at level start. `TickPacer` runs a setting of 1 as
   one turn a second. Whether the in-game change is limited too is unread. Q1279.

## Gaps already recorded

| PR | What is missing | Home |
|---|---|---|
| [#1832](https://github.com/tonihele/OpenKeeper/pull/1832) | The Mentor's news on returning to the campaign map. | [00538B90](functions/00538B90.md), Q1233 |
| [#1893](https://github.com/tonihele/OpenKeeper/pull/1893) | The minimap's green ring on a new battle. | [battle-tab.md](battle-tab.md) |
| [#1862](https://github.com/tonihele/OpenKeeper/pull/1862), [#1863](https://github.com/tonihele/OpenKeeper/pull/1863), [#1864](https://github.com/tonihele/OpenKeeper/pull/1864) | Multiplayer lobby: too few slots, long chat lines, a missing map. By the PR's own account DK2 offers every map and removes the surplus players, unlike #1862. Its lobby addresses were not read here. | M14, [skirmish-startup.md](skirmish-startup.md) |

## Upstream differs from DKII.EXE

[#1815](https://github.com/tonihele/OpenKeeper/pull/1815) plays the angry voice when a creature becomes angry. As with
#1802, our [sound inventory](sound-effects.md) finds no cue on entering a mood.

## Not settled here

- [#1819](https://github.com/tonihele/OpenKeeper/pull/1819): text parameter 65 as a tile's mana a round. Our notes
  have it only as a room tooltip's creature count ([fog-of-war.md](fog-of-war.md)). Its room-building fix is OpenKeeper's own.
- [#1825](https://github.com/tonihele/OpenKeeper/pull/1825): briefing and debriefing speech taken from the played map's
  metadata, for variants such as 6A and 6B. Our choice of speech was not traced.

## Matches

#1808, #1812, #1813, #1814, #1818, #1847, #1848, #1850, #1851, #1858, #1866, #1867, #1868, #1870, #1871, #1873,
#1874, #1876, #1877, #1880, #1881, #1882, #1883, #1886, #1887, #1888, #1889, #1891, #1892, #1897, #1902, #1909.

## Not applicable

#1809, #1817, #1824, #1829, #1830, #1833, #1859, #1860, #1861, #1865, #1872, #1878, #1879, #1884, #1890, #1895,
#1903, #1906, #1908, #1914, #1915.
