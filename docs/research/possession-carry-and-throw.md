---
systems: [creatures, simulation-core, presentation-godot]
---
# Taking up and throwing a worker while possessing

DKII.EXE v1.70, read 2026-12-31 by disassembly. STRONGLY INFERRED unless said; nothing here was watched in the running game.
Built by `PossessionCarryRules`, `ThrownBodyContact` and `PossessionCarryStep` (Q2241).

## Who can, and from which key

The primary ability kind 1 belongs to the Bile Demon, the Giant and the Unique Bile Demon. Its key only sets the
selection byte to 2 (`0x0040FB05`). Each Fire after that posts action 28 with the camera pose and yaw and plays the
creature's primary first-person clip (`0x004102A0`-`0x004103A2`), whether or not anything is in reach.

## Action 28 ([00516EC0](functions/00516EC0.md))

One press does the first of these that applies:

1. A worker is held (`player+0x136`): it is let go with the aim's heading ([0048ED00](functions/0048ED00.md)).
2. A book is held (`player+0x76` bit 1): effect 222 starts at the pose, the keeper its owner. Its own velocity gains
   `0x4000` along the aim and `0x2000` upwards.
3. The melee pick, looking level, finds a Book Case (object 64): a book is held. The Book Case stays as it is.
4. The nearest worker of the keeper under one tile away in the aim cone is taken into state 247.

Each of the four stamps the melee turn (`+0x427`). A press that finds nothing does not.

## The states

**247, carried** ([004831D0](functions/004831D0.md)). Each turn the worker is put half a tile ahead of its bearer at the
bearer's eye height. It has no weight there: a worker's flying slot ([0048ED40](functions/0048ED40.md)) answers bit 8 of
`+0x3E6`, which the pick sets (`0x00517169`) and the letting go clears (`0x0048ED0A`, `0x0048336A`), so neither gravity nor a
liquid's damage touches it. Its draw bit is off, but its light is not: only the hand's hold zeroes a light (`0x0048A532`). When let
go it enters 248 with `0x20000` along the heading and `0x4000` upwards, in sixteenths of a position unit. When nobody is
possessed any more it enters 248 without a push.

**248, thrown** ([004833C0](functions/004833C0.md)). The body turns by its spin. When the sign of its horizontal velocity
differs from the last turn's on either axis, it draws a new spin of -1000 to 999 and the coming landing grows by its present
health. The stored signs of a worker never thrown before are zero, so a throw counts its first turn: **a thrown worker normally
dies where it lands**, while one dropped because its bearer went loses 50. Nothing resets the stored signs (and a drop not the
sum or the spin either), so a worker that lived through an earlier throw can lose another amount. At the floor it plays effect 117, takes 50 plus that sum, and enters 249 if it
lives.

**249, landed** ([00483760](functions/00483760.md)). It lies while it moves along both axes, then idles.

The chooser of ordinary art has no arm for these states, so a thrown worker is drawn standing.

## What a thrown body strikes

In the air the first thing in tile and chain order that overlaps it counts ([00451570](functions/00451570.md)): first under a
shot's enemies predicate ([004B5800](functions/004B5800.md)), and if that finds nothing, under its friends one
([004B58E0](functions/004B58E0.md)). Its own bearer is passed through.

| thing | admitted | size | what it loses |
|---|---|---|---|
| creature | enemies first, then the keeper's own; not a downed one | footprint, height | health, with the usual multiplier |
| trap | any completed one | an enemy's half a tile wide and its record's height; else a point | health |
| door | any closed one but a Barricade, the keeper's own too | a point | health |
| Arch Pillar | another keeper's | a point | its Heart's health |
| Boulder | any | a point | health; its own update breaks it |

The loss is a sixty-fourth of the body's speed (`0x00483619`). The body is pushed away from the thing by its own speed and
draws a new spin, and the landing again grows by its health. The struck thing gains the body's whole velocity. In ours a creature
and a Boulder are moved by it, the Boulder only along the ground, since our object pass has no gravity (Q949, Q2610); a door, a
trap and a pillar keep still. That they do in DK2 too is a HYPOTHESIS: their updates were not reread for it.

A thrown body moves two tiles in its first turn (`0x20000` sixteenths) and is tested only where each turn leaves it, so it can
pass a thin target without touching it. It has its weight back in that turn: with the shipped gravity of 240 its height changes by
(`0x4000` - 240 * 256) / 16 = -2816. A Giant's eyes are 3072 up, so its throw is still 256 high after the first turn and is tested
once. The Bile Demon's are 1515 up: on level ground **its throw is down after one turn and strikes nothing**. That follows from
the arithmetic; it was not watched in DK2. HYPOTHESIS: the push was never tuned for the lower creature.

A worker in the keeper's hand is not taken up in ours. DK2's loop (`0x005170AD`-`0x00517133`) has no such test; whether a held
one can be on the list then is unread (Q2612).
