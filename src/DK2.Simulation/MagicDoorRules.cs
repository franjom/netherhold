// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation;

/// <summary>The door update's shot arm (<c>0x004A6186</c>-<c>0x004A6469</c>), past the open decision and the lock
/// object, run in <see cref="Systems.DoorHealthSystem"/>'s door walk: a door whose definition names a trap (<see cref="DoorDef.TrapTypeId"/>, the Magic
/// Door's) fires that trap's shot at an enemy near it. The door's height is taken as its tile's floor, the
/// placement's raise of a thing made at z 0 (<c>0x004B5020</c>), which is HYPOTHESIS for doors.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00453A50.md")]
public static class MagicDoorRules
{
    /// <summary>The scan's reach: two tiles every way from the door's tile.</summary>
    public const int Reach = 2;

    /// <summary>The shot starts this far above the door (<c>0x004A634E</c>).</summary>
    public const int ShotRaise = 0x800;

    /// <summary>One door's turn of the arm. <paramref name="solidSight"/> gives the sight rule only solid tiles
    /// stop, asked for only when the door is ready: the scan calls <c>0x004512F0</c> with both flags set.</summary>
    public static void Update(SimulationContext context, DoorState door, DoorDef definition, Func<ISightBlocker> solidSight)
    {
        // DK2's turn is our tick plus one (ADR-0119).
        long turn = context.Tick.Value + 1;
        if (definition.TrapTypeId == 0 || turn < door.ShotReadyTurn)
        {
            return;
        }

        CreatureState? target = FindTarget(context.World, door, solidSight());
        if (target is null || door.Open)
        {
            return;
        }

        WorldState world = context.World;
        if (!context.Database.Traps.TryGetValue(definition.TrapTypeId, out TrapDef? trap) || !world.HasPlayer(door.PlayerId))
        {
            return;
        }

        ref PlayerState owner = ref world.Player(door.PlayerId);
        int x = CreatureState.CentreOf(door.X), y = CreatureState.CentreOf(door.Y);
        int floor = FloorHeightRules.At(world, context.Database, x, y);
        int relativeFloor = floor - FloorHeightRules.Ordinary;
        // 0x004C1740: free, or no dearer than the mana held. Short of it, the trap's no-mana effect plays at the
        // door every turn an enemy is near, and the door does not reload.
        if (trap.ManaCostToFire != 0 && trap.ManaCostToFire > owner.Mana)
        {
            if (trap.NoManaEffectId != 0)
            {
                context.RequestEffect("magic door", ViewEffectRequest.AtTileCentre(new EffectId(trap.NoManaEffectId),
                    door.PlayerId, new TilePos(door.X, door.Y), new Fp32(floor), Heading(door)));
            }

            return;
        }

        Fire(context, door, trap, target, x, y, relativeFloor);
        // 0x004C19C0 with the negated cost, clamped at zero; +0x10F2 takes the cost; the reload. Made whether or
        // not the shot was (0x004A6378 jumps here on a failed creation).
        owner.Mana = Math.Max(0, owner.Mana - trap.ManaCostToFire);
        owner.OneShotManaSpent += trap.ManaCostToFire;
        door.ShotReadyTurn = turn + SimulationTiming.LoaderFixedSecondsToTicks(trap.RechargeSecondsRaw);
    }

    /// <summary>Rows outer and columns inner, each in-bounds tile seen from the door through solid tiles only;
    /// on it the first creature in the tile's chain owned by neither the door's owner nor the neutral player
    /// and not dying (<c>0x00453A50</c>), which must also be attackable. The first such ends the scan.</summary>
    private static CreatureState? FindTarget(WorldState world, DoorState door, ISightBlocker solidSight)
    {
        int doorX = CreatureState.CentreOf(door.X), doorY = CreatureState.CentreOf(door.Y);
        const int side = (2 * Reach) + 1;
        Span<int> heads = stackalloc int[side * side];   // the first foreign creature's list index per tile, -1 for none
        FirstForeignCreatures(world, door, heads);
        for (int dy = -Reach; dy <= Reach; dy++)
        {
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                var tile = new TilePos(door.X + dx, door.Y + dy);
                if (!world.Contains(tile)
                    || !LineOfSight.Clear(solidSight, doorX, doorY, CreatureState.CentreOf(tile.X), CreatureState.CentreOf(tile.Y)))
                {
                    continue;
                }

                int head = heads[((dy + Reach) * side) + dx + Reach];
                if (head >= 0 && world.Creatures[head].Attackable)
                {
                    return world.Creatures[head];
                }
            }
        }
        return null;
    }

    /// <summary><c>0x00453A50</c> for each tile of the box, in one walk of the creatures: the tile's chain from its
    /// head, the newest link first; a body is another class of thing in DK2 and is passed over, and "dying"
    /// (<c>+0x3E6</c> bit 21) is read as <see cref="CreatureDeathRules.IsDown"/>, as the locked door's shove reads
    /// the same bit.</summary>
    private static void FirstForeignCreatures(WorldState world, DoorState door, Span<int> heads)
    {
        heads.Fill(-1);
        const int side = (2 * Reach) + 1;
        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            int tileIndex = creature.TileLink.TileIndex;
            if (tileIndex < 0)
            {
                continue;
            }

            int dx = (tileIndex % world.Width) - door.X, dy = (tileIndex / world.Width) - door.Y;
            if (Math.Abs(dx) > Reach || Math.Abs(dy) > Reach || !CreatureStateMachine.HasState(creature)
                || creature.OwnerPlayerId == door.PlayerId || creature.OwnerPlayerId == PlayerIds.Neutral
                || CreatureDeathRules.IsDown(creature))
            {
                continue;
            }

            int slot = ((dy + Reach) * side) + dx + Reach;
            if (heads[slot] < 0 || creature.TileLink.Order > creatures[heads[slot]].TileLink.Order)
            {
                heads[slot] = i;
            }
        }
    }

    /// <summary><c>0x004B7CD0</c> with the trap's shot from the door raised by <see cref="ShotRaise"/>, heading
    /// 0; aimed at the target's middle when the shot definition launches (<c>+0x43</c> bit <c>0x20</c>); its
    /// target the creature (<c>+0x147</c>), its aim the creature's position (<c>0x004AB830</c>), its data words
    /// the trap's (<c>+0x7C</c>, <c>+0x80</c>); then sound <c>0xEB</c> in the trap's category. DK2 also writes the
    /// door's id as the shot's source (<c>+0x145</c>); ours leaves the caster at 0, as every reader of it takes a
    /// creature id, which a door's never equals. <paramref name="relativeFloor"/> is in the creature frame.</summary>
    private static void Fire(SimulationContext context, DoorState door, TrapDef trap, CreatureState target, int x, int y, int relativeFloor)
    {
        GameDatabase database = context.Database;
        if (trap.ShotTypeId == 0 || !database.Shots.TryGetValue(trap.ShotTypeId, out ShotDef? shotDef))
        {
            return;
        }

        ShotState shot = ShotRules.Spawn(context.World, shotDef, new PlayerId(door.PlayerId), x, y, trap.ShotData1, trap.ShotData2, 0,
            FightTargetKind.Creature, target.Id, new PlayerId(target.OwnerPlayerId), -1, target.PosX, target.PosY);
        shot.PosZ = relativeFloor + ShotRaise;
        if ((shotDef.Flags & TrapRules.ShotLaunches) != 0)
        {
            CreatureDef theirs = database.CreatureById(target.CreatureTypeId);
            int height = CreatureLevelRules.Scale((ushort)theirs.Height.Raw,
                CreatureLevelRules.Percent(database, CreatureStatId.HeightTiles, target.Level));
            ShotRules.Launch(shot, shotDef, target.PosX, target.PosY, target.PosZ + (height / 2));
        }

        // The door's handle, the trap's category (+0xB0 there); the shipped Magic Door trap names none.
        if (trap.SoundCategory.Length != 0 && !ReferenceEquals(context.Events, NullEventSink.Instance))
        {
            ThingSoundRules.Request(context, "magic door", new SoundSourceId(SoundSourceKind.Door, door.Id), trap.SoundCategory,
                ThingSoundEvent.TrapFired, ThingSoundRules.AtTile(context, door.X, door.Y));
        }

        context.Emit("magic door", "door_fired",
            $"door={door.Id} player={door.PlayerId} shot={shot.Id} shot_type={shotDef.ShotId} target={target.Id}");
    }

    /// <summary>The door's heading <c>+0xF4</c>, as its death effect reads it.</summary>
    private static Dk2Angle Heading(DoorState door)
    {
        return new Dk2Angle(door.Orientation == 0 ? (ushort)0x200 : (ushort)0);
    }
}
