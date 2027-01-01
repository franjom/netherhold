---
systems: [tooling-process, rooms, creatures, combat, doors-traps, keeper-spells]
---
# OpenKeeper PR review, #1916–#1984

Reviewed 2026-12-25, continuing the [audit through #1915](openkeeper-pr-audit-1806-1915.md). 69 PRs, 11 merged
and 58 open. Each PR's description was compared with this checkout and the function KB. DKII.EXE was
read again for the bug, the three new gaps, #1944 and #1977. Every other verdict rests on our existing records, which
carry their own gaps. No PR was checked by playing the game. The review built nothing; the bug was fixed afterwards. Counts and "real game"
observations are the PR authors' own. OpenKeeper is facts only (ADR-0003).

| Verdict | PRs |
|---|---|
| Matches | 32 |
| Bug of ours | 1 |
| New gap | 3 |
| Gap already recorded | 7 |
| Not applicable (Java, engine, menus, multiplayer, OpenKeeper's own choice) | 23 |
| Not settled here | 3 |

## Bug of ours

1. **A captured Torture Chamber lost its victims** ([#1933](https://github.com/tonihele/OpenKeeper/pull/1933)). DK2 kicks each holder to state 136
   ([004F1FB0](functions/004F1FB0.md)). [00484CE0](functions/00484CE0.md) then takes a free device without testing its owner and writes the
   room's owner to the victim's captor word, so the new owner holds the victim. Ours looked for a device of the
   old captor and freed the victim on the next turn; fixed at hash 637 (a creature whose own keeper takes the
   chamber is left unbound, Q990). DK2's side is read, not captured. Q1753.

## New gaps

1. **The Torture Chamber's drips and flies** ([#1980](https://github.com/tonihele/OpenKeeper/pull/1980)). [004F1D60](functions/004F1D60.md) reloads two byte
   timers from the world random stream and asks the room's two effects. We build the Combat Pit's twin
   (`CombatPitRoomStep`) and not this one, so the shared stream differs on any level with a Torture Chamber.
   The handler was known to be unbuilt ([workshop-timers.md](workshop-timers.md) section 7) but had no question. Q1750.
2. **A frozen creature is not covered in ice** ([#1984](https://github.com/tonihele/OpenKeeper/pull/1984)). [0048BE50](functions/0048BE50.md) replaces its texture
   with `CreatureFreeze`, and [0048E160](functions/0048E160.md) asks effect 0x72 every 16 turns. Ours holds the
   pose only. Presentation. Q1751.
3. **Skeleton Army makes nothing** ([#1958](https://github.com/tonihele/OpenKeeper/pull/1958)). `ImpCreationRules.FromShot` refuses every creature that is not a
   worker; [004AD7A0](functions/004AD7A0.md) makes them, with a heading draw each. Q1752.

## Gaps already recorded

| PR | What it adds | Home |
|---|---|---|
| [#1921](https://github.com/tonihele/OpenKeeper/pull/1921) | Winning or losing ends a possession. | Q1221 |
| [#1943](https://github.com/tonihele/OpenKeeper/pull/1943) | Possession cast on a prisoner did nothing and took no mana in the real game. | Q1139 |
| [#1949](https://github.com/tonihele/OpenKeeper/pull/1949) | A room keeps its first wall alignment; 337 rooms on 12 levels agreed with DK2. | Q1374 |
| [#1950](https://github.com/tonihele/OpenKeeper/pull/1950) | A keeper's own creature dropped in its Prison was a prisoner within 3 ticks, 6 of 6, in the real game. | Q952 |
| [#1957](https://github.com/tonihele/OpenKeeper/pull/1957) | The rising Vampire's effect 312 (built, version 700) and the Skeleton's effect 324 (built). | Q1085, Q1086 |
| [#1971](https://github.com/tonihele/OpenKeeper/pull/1971) | The Call to Arms banner's effect 38. | Q1002 |
| [#1976](https://github.com/tonihele/OpenKeeper/pull/1976) | Trap idle effects and delays from the level data: Freeze 110 every 2 s, Lightning 5 every 20 s, Fireburst 264 every 30 s, Gas 115 every 40 s. Not checked in our files. | Q1046 |

## Leads

- [#1960](https://github.com/tonihele/OpenKeeper/pull/1960): the middle of a ruined Heart is `Dungeon_Destroyed5` when a Portal Gem is left behind in the campaign.
  The binary producer and floor reader are now resolved and built for Q656; see [004463B0](functions/004463B0.md).
- [#1944](https://github.com/tonihele/OpenKeeper/pull/1944): a frozen or stunned captive is free when it is idle again. The code reads as if ours kept the captor
  after a freeze; a run of the full turn showed it cleared on the turn of the thaw.

## Not settled here

- [#1948](https://github.com/tonihele/OpenKeeper/pull/1948): a creature near a Call to Arms banner behind an enemy door. The PR cites no address and was not played.
- [#1951](https://github.com/tonihele/OpenKeeper/pull/1951): how many Portal Gem sparkles are alive at once. DK2 starts an effect on every draw (`0x005A3AA0`); our
  count was not compared.
- [#1968](https://github.com/tonihele/OpenKeeper/pull/1968): the sounds of a possessed creature's hits and digs. Our request path was not traced.

## Matches

#1926, #1927, #1930, #1931, #1932, #1935, #1941, #1944, #1945, #1947, #1952, #1953, #1954, #1956, #1959,
#1960, #1963, #1964, #1965, #1966, #1967, #1969, #1970, #1972, #1973, #1974, #1975, #1977, #1978, #1979, #1981,
#1983.

## Not applicable

#1916, #1917, #1918, #1919, #1920, #1922, #1923, #1924, #1925, #1928, #1929, #1934, #1936, #1937, #1938, #1939,
#1940, #1942, #1946, #1955, #1961, #1962, #1982.
