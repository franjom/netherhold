---
systems: [tooling-process, rooms, creatures, combat, doors-traps, keeper-spells]
---
# OpenKeeper PR review, #1985–#2147

Reviewed 2026-12-30 at `73d6e2add`, continuing the [audit through #1984](openkeeper-pr-audit-1916-1984.md). 133 PRs.
Each PR's description was compared with this checkout and the function KB; most Java diffs were not opened, and
#2090's is too large for GitHub to serve. DKII.EXE was read again for the bug, the new gap, the three OpenKeeper
errors and the corrected notes. Most other verdicts rest on our existing records, which carry their own gaps: a match
means "agrees with our reading". No PR was checked by playing either game, and nothing was built. OpenKeeper is
facts only (ADR-0003).

| Verdict | PRs |
|---|---|
| Matches | 79 |
| Bug of ours | 1 |
| New gap | 1 |
| Gap already recorded | 27 |
| OpenKeeper differs from DK2, ours agrees with it | 3 |
| Not applicable (Java, engine, menus, multiplayer, OpenKeeper's own choice) | 21 |
| Not settled here | 1 |

## Bug of ours

1. **Raise Dead skips what a body's removal does** ([#2097](https://github.com/tonihele/OpenKeeper/pull/2097)). [004AE880](functions/004AE880.md) only zeroes the
   body's health (slot +0x20 at `0x004AE961`, `0x004B2AD0`). The removal walk `0x004B7891`-`0x004B789C` then
   destroys it through `0x004B16E0` and `0x004B81A0` to [004B1070](functions/004B1070.md), which asks sound 0xF4
   (`0x004B10A0`) and, for a body lying in a Graveyard, adds it to the Vampire tally (`0x004B1118`-`0x004B1139`).
   Ours calls `CreatureHealthSystem.Remove` from `RaiseDeadRules`, which does neither; only the rot and burial paths
   do both. The tally is a simulation difference, and the PR does not mention it. Q2466.

   *Why it was missed.* The [#1296–#1363 review](openkeeper-pr-audit-1296-1363.md) read the callback as "removes the
   body" without following slot +0x20, and it was built that way on 2026-11-20, when the sound and the burial already
   existed on the rot path. The deep check of 2026-12-29 corrected the slot's meaning but filed only the timing
   (Q2360), not what the later removal does.

## New gap

1. **One tap of the Portal key steps twice** ([#2030](https://github.com/tonihele/OpenKeeper/pull/2030)). [00405010](functions/00405010.md) calls the room cycler
   [00415F00](functions/00415F00.md) at `0x00405C76` and tests the press flag only after it, at `0x00405C7B`. Ours
   steps once a press, as OpenKeeper chose to. That a release reaches the arm is inferred from the press tests in the
   arms around it. A suspected original defect, so the owner decides. Q2467.

## OpenKeeper differs from DK2

- [#2100](https://github.com/tonihele/OpenKeeper/pull/2100): the mood voice is silent only for a creature that holds a room place (`0x0040C381`), not on any room tile.
- [#2103](https://github.com/tonihele/OpenKeeper/pull/2103): a second passage does not extend the Prison gate's timer; both Imp arms leave when the door is open
  (`0x004E2961`, `0x004E29FB`).
- [#2135](https://github.com/tonihele/OpenKeeper/pull/2135): Horny's arrival sounds, the one-in-three stamp and the chicken's delayed death (`0x00474AF0`) are three
  events; theirs makes them one.

## Gaps already recorded

| PR | What it is about | Home |
|---|---|---|
| [#1985](https://github.com/tonihele/OpenKeeper/pull/1985) | Forced first person on Secret2 and Secret3 | Q1051 |
| [#1991](https://github.com/tonihele/OpenKeeper/pull/1991) | My Pet Dungeon score for a converted creature | Q229 |
| [#1998](https://github.com/tonihele/OpenKeeper/pull/1998) | Work modifier added at each level-up; 0 in all shipped creatures | Q1241 |
| [#2004](https://github.com/tonihele/OpenKeeper/pull/2004) | Disarm failure chance | Q455, Q2078 |
| [#2005](https://github.com/tonihele/OpenKeeper/pull/2005) | New-moon level: DK2 uses UTC, ours local time | Q2265 |
| [#2006](https://github.com/tonihele/OpenKeeper/pull/2006) | Mentor's idle lines and the ten-Mistress line | Q282, Q1113 |
| [#2007](https://github.com/tonihele/OpenKeeper/pull/2007) | Halloween line | Q747 |
| [#2015](https://github.com/tonihele/OpenKeeper/pull/2015) | Idle camera | Q2218 |
| [#2016](https://github.com/tonihele/OpenKeeper/pull/2016) | No input marks an enemy for capture | Q960 |
| [#2037](https://github.com/tonihele/OpenKeeper/pull/2037) | Arrival cry of a hero | Q1118 |
| [#2040](https://github.com/tonihele/OpenKeeper/pull/2040) | Create Gold's effect 104 | Q1002 |
| [#2052](https://github.com/tonihele/OpenKeeper/pull/2052) | A rescued creature keeps the health of its dying countdown; ours leaves 0 | Q728 |
| [#2066](https://github.com/tonihele/OpenKeeper/pull/2066) | Tremor rocks and thrown books are not drawn | Q2115, Q2120 |
| [#2069](https://github.com/tonihele/OpenKeeper/pull/2069) | Tooltip's upper limit, 40/480 | Q2166 |
| [#2070](https://github.com/tonihele/OpenKeeper/pull/2070) | Beds go when a Lair is captured | Q1864 |
| [#2080](https://github.com/tonihele/OpenKeeper/pull/2080) | Creature model scale | Q2076 |
| [#2086](https://github.com/tonihele/OpenKeeper/pull/2086) | Jackpot coins, effect 91 | Q1250 |
| [#2092](https://github.com/tonihele/OpenKeeper/pull/2092) | A Fear Trap ends possession; it also asks sound 0x317 (`0x00489EC4`-`0x00489F50`) | Q1964 |
| [#2094](https://github.com/tonihele/OpenKeeper/pull/2094) | Wing sounds in first person | [sound-effects-continuous.md](sound-effects-continuous.md) section 7 |
| [#2098](https://github.com/tonihele/OpenKeeper/pull/2098) | Cast sound while training | Q1104 |
| [#2126](https://github.com/tonihele/OpenKeeper/pull/2126) | Research bonus from torture | Q81 |
| [#2130](https://github.com/tonihele/OpenKeeper/pull/2130) | Temple pool: splash and sunken pool | Q989, Q1921 |
| [#2131](https://github.com/tonihele/OpenKeeper/pull/2131) | Boulder dust and splashes | Q1293 |
| [#2132](https://github.com/tonihele/OpenKeeper/pull/2132) | Dust on every tile of a new room | Q1588 |
| [#2134](https://github.com/tonihele/OpenKeeper/pull/2134) | Collapse after the local keeper's defeat | Q358 |
| [#2142](https://github.com/tonihele/OpenKeeper/pull/2142) | Casino's end sound asks for an explored tile | Q1247 |
| [#2145](https://github.com/tonihele/OpenKeeper/pull/2145) | Burnt bridge planks and their timing | Q2106 |

## Notes of ours corrected here

- **Q1113 and [004DC9A0](functions/004DC9A0.md):** the arrival line counts creatures of type 4, the Mistress (`0x004DCC95`), not Imps.
- **Q2218 and [mentor-speech-and-notifications.md](mentor-speech-and-notifications.md):** the idle camera tours the player's rooms, not creatures
  ([00409990](functions/00409990.md)).
- **The idle line, variant 9:** it needs more than four Mistresses on torture devices, with a Torture Chamber (room type 12)
  at the tested point, not the cursor on a Library ([00407380](functions/00407380.md)).

## Not settled here

- [#2099](https://github.com/tonihele/OpenKeeper/pull/2099): our Tremor asks sound 0x2EC as our record of DK2 does. Whether DK2's mixer limits the overlapping copies is unread.
- [#2145](https://github.com/tonihele/OpenKeeper/pull/2145), one claim: a burnt bridge loses one tile a turn. The pass at `0x004D60E8` stops at eight
  (`0x004D6206`), but whether the sale breaks the tile chain it walks was not traced.

## Matches

#1988, #1989, #1993, #1995, #1997, #2002, #2008, #2009, #2010, #2011, #2012, #2013, #2014, #2017, #2018, #2020,
#2021, #2022, #2023, #2024, #2025, #2026, #2027, #2028, #2029, #2031, #2032, #2033, #2034, #2035, #2036, #2038,
#2039, #2041, #2042, #2043, #2044, #2045, #2048, #2049, #2050, #2051, #2053, #2054, #2055, #2056, #2058, #2061, #2062,
#2063, #2064, #2065, #2068, #2073, #2076, #2078, #2082, #2087, #2095, #2096, #2102, #2104, #2106, #2108, #2110,
#2112, #2116, #2118, #2119, #2120, #2121, #2122, #2127, #2128, #2129, #2133, #2137, #2141, #2143.

## Not applicable

#1986, #2019, #2046, #2047, #2060, #2071, #2072, #2074, #2075, #2085, #2088, #2089, #2090, #2093, #2114, #2123,
#2125, #2140, #2144, #2146, #2147.
