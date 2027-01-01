// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>A creature put down by the hand (hand-drop-landing.md, ADR-0226). The keeper's drop
/// (<c>0x004BC710</c>) sets 76, whose handler <c>0x0046EAB0</c> stuns a non-worker (or a worker
/// of player 0-2, ADR-0616) that no room takes over
/// (<c>0x00491830(255)</c>): it lies for <c>StunDuration</c>, gets up in 257
/// (<c>0x00481200</c>), and after its step/combat attempt asks the room (<c>0x004E8DA0(0)</c>): its drop
/// state, or with none, 250.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-drop-landing.md")]
public static class DropLandingRules
{
    /// <summary>State 76, the landing (<c>0x0046EAB0</c>).</summary>
    public const int LandingState = 76;

    /// <summary>The height the stored drop passes (<c>0x004C0F68</c>), a tile above a 0x1000 floor.</summary>
    public const int DropHeight = 0x2000;

    /// <summary>A dropped creature's height above the floor at the end of the drop's turn: the drop's
    /// 0x2000, less the floor's 0x1000 and one turn of gravity (240 x 256 / 16 = 3840). The next turn's
    /// step reaches the floor (CONFIRMED, twelve drops in the Level 5 capture).</summary>
    public const int FallingHeight = DropHeight - 0x1000 - 3840;

    public const int StunnedState = Combat.CombatStates.Stunned;
    public const int GettingUpState = Combat.CombatStates.GettingUp;

    /// <summary>State 250 (<c>0x00481CF0</c>), "guarding": plays action 43 again and again, and idles when one ends 50
    /// turns or more past the state word <c>+0x7E</c>. The word is <c>creature+0x2CC</c>, which the room drop
    /// stamps with now on its way in, so the stand is at least 50 turns from getting up.</summary>
    public const int StandingState = 250;

    /// <summary>250's length past <c>+0x7E</c>, in turns (<c>0x32</c>).</summary>
    public const int StandTicks = 50;

    /// <summary>Legacy fitted get-up estimate retained for diagnostics and tests (Q527, ADR-0348).
    /// Runtime action 53 uses GetUpActionRules and the counted animation clock.</summary>
    public static int GetUpTicks(CreatureDef definition)
    {
        return (definition.GetUpFrames <= 0 || definition.GetUpFramesPerSecond <= 0
            ? 0
            : ((definition.GetUpFrames * SimulationTiming.OriginalTicksPerGameSecond)
               + definition.GetUpFramesPerSecond - 1) / definition.GetUpFramesPerSecond)
        + 1;
    }

    /// <summary>257's step (0x00481200): vector 2 along the facing, on non-solid terrain with
    /// the same floor-slot classification. The target scan uses the resulting tile.</summary>
    internal static void StepAfterGettingUp(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        int ahead = unchecked(-definition.GetUpStepY);
        int x = unchecked(creature.PosX + ((TrapRules.Sine(creature.Heading) * ahead) >> 16));
        int y = unchecked(creature.PosY - ((TrapRules.Cosine(creature.Heading) * ahead) >> 16));
        var target = new TilePos(x >> 12, y >> 12);
        WorldState world = context.World;
        if (!world.Contains(target) || !world.Contains(creature.Tile)
            || (context.Database.TerrainById(world.Tile(target).TerrainId).Flags & TerrainFlags.Solid) != 0)
        {
            return;
        }

        if (FloorSlot(context, creature.Tile) != FloorSlot(context, target))
        {
            return;
        }

        creature.PosX = creature.LastPosX = x;
        creature.PosY = creature.LastPosY = y;
        creature.LastPosZ = creature.PosZ;
    }

    private static bool FloorSlot(SimulationContext context, TilePos tile)
    {
        int index = tile.Y * context.World.Width + tile.X;
        return RoomIndex.RoomAt(context.World, context.Database, index) is { } room
            && AutoFurnitureRules.IsFloorSlot(context.World, room, index);
    }

    /// <summary>What <c>0x004E8DA0(0)</c> leaves in <c>FightProcessCounter</c> on its way to 250:
    /// bits 22 and 24 of the flag dword cleared, 23 and 25 set.</summary>
    public const byte StandFightProcessCounter = 10;

    /// <summary>A room record's drop state, <c>+0x19</c> (portals-room-handler-table.md); null for
    /// a room with none.</summary>
    public static int? RoomDropState(RoomTypeId type)
    {
        return type switch
        {
            RoomTypeId.Treasury => 188,
            RoomTypeId.Lair => 79,
            RoomTypeId.Portal => 197,
            RoomTypeId.Hatchery => 92,
            RoomTypeId.DungeonHeart => 71,
            RoomTypeId.Library => 53,
            RoomTypeId.TrainingRoom => 108,
            RoomTypeId.GuardRoom => 97,
            RoomTypeId.Workshop => 63,
            RoomTypeId.Prison => 114,
            RoomTypeId.TortureChamber => 130,
            RoomTypeId.Temple => 101,
            RoomTypeId.Casino => 145,
            RoomTypeId.CombatPit => 137,
            RoomTypeId.HeroPortal => 197,
            RoomTypeId.Crypt => 274,
            _ => null,
        };
    }

    /// <summary>A room record's job, <c>+0x25</c>, for the rooms whose drop state is not their job's work
    /// state (table <c>0x006A1E9F</c>, stride <c>0x29</c>): the Hatchery's Eat (2) and the Torture
    /// Chamber's 7; the Treasury's is 0.</summary>
    public static JobType RoomDropJob(RoomTypeId type)
    {
        return type switch
        {
            RoomTypeId.Hatchery => JobType.Eat,
            RoomTypeId.TortureChamber => JobType.Torture,
            _ => JobType.None,
        };
    }

    /// <summary><c>0x004E8DA0(0)</c>'s table arm for the Treasury (188) and the Hatchery (92): refused while
    /// the Casino's big-winner count runs (<c>0x004E8F06</c>) and for a keeper's creature that hates the
    /// room's job (<c>0x00494480</c>; a hero or a neutral skips the test, <c>0x004E8FD2</c>); otherwise
    /// 1 then the drop state (<c>0x004E9025</c>-<c>0x004E903A</c>), and once both took the job goes into
    /// <see cref="CreatureState.DroppedToDoJob"/> (<c>0x004E906F</c>). A refused one is left idle.</summary>
    private static void DropIntoRoomState(
        SimulationContext context, string system, CreatureState creature, CreatureDef definition, int state, JobType job)
    {
        StateShadow.ToIdle(context, system, creature);
        if (creature.CasinoBigWinnerTicks != 0 || HatesRoomJob(creature, definition, job)
            || !StateShadow.TryMove(context, system, creature, state))
        {
            return;
        }

        creature.DroppedToDoJob = job;
        context.Emit(system, "dropped_to_room",
            $"creature={creature.Id} state={state} job={job} at=({creature.Tile.X},{creature.Tile.Y})");
    }

    /// <summary>The Torture Chamber's drop over a free device: 1 then 130 (<see cref="TortureRules.TryStrapOwn"/>),
    /// with job 7 remembered once it took. The strap and 131 wait for the next turn.</summary>
    private static void DropOnADevice(
        SimulationContext context, string system, CreatureState creature, CreatureDef definition, int here)
    {
        StateShadow.ToIdle(context, system, creature);
        if (creature.CasinoBigWinnerTicks != 0 || HatesRoomJob(creature, definition, JobType.Torture)
            || !TortureRules.TryStrapOwn(context.Hooks, creature, here))
        {
            return;
        }

        creature.DroppedToDoJob = JobType.Torture;
        context.Emit(system, "dropped_to_room",
            $"creature={creature.Id} state={TortureRules.StrappingState} job={JobType.Torture} at=({creature.Tile.X},{creature.Tile.Y})");
    }

    /// <summary>The Torture Chamber's drop with no free device in the room: 1 then 130 and job 7 remembered
    /// (<c>0x004E9025</c>-<c>0x004E906F</c>). 130's handler runs in <see cref="TortureSystem"/>
    /// (<c>0x00484110</c>), which finds no device next turn and idles it.</summary>
    private static void DropWithNoDevice(
        SimulationContext context, string system, CreatureState creature, CreatureDef definition, int here)
    {
        StateShadow.ToIdle(context, system, creature);
        if (creature.CasinoBigWinnerTicks != 0 || HatesRoomJob(creature, definition, JobType.Torture)
            || !StateShadow.TryMove(context, system, creature, TortureRules.StrappingState))
        {
            return;
        }

        creature.DroppedToDoJob = JobType.Torture;
        creature.CurrentJob = JobType.Torture;
        creature.JobTileIndex = here;
        context.Emit(system, "dropped_to_room",
            $"creature={creature.Id} state={TortureRules.StrappingState} job={JobType.Torture} at=({creature.Tile.X},{creature.Tile.Y}) device=none");
    }

    /// <summary><c>0x004F2180</c>'s answer: whether any device of the room (objects 8 and 61) has no creature
    /// in 131 or 136 on its tile.</summary>
    private static bool AnyFreeDevice(WorldState world, GameDatabase database, RoomInstance room, int creatureId)
    {
        foreach (int tile in room.TileIndices)
        {
            if (TortureRules.FreeDeviceAt(world, database, room.OwnerPlayerId, tile, creatureId) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>0x00494480</c> on the room's job, asked of a keeper's creature only (<c>0x004E8FD2</c>); job 0
    /// is never hated.</summary>
    private static bool HatesRoomJob(CreatureState creature, CreatureDef definition, JobType job)
    {
        return job != JobType.None && creature.OwnerPlayerId is not (PlayerIds.Good or PlayerIds.Neutral)
            && definition.HateJobs.Contains(job);
    }

    /// <summary>257's tail, <c>0x004E8DA0(0)</c>. On a room with a drop state: the job rooms' state
    /// through 1, with the job remembered (<see cref="JobRules.TryDropOnARoom"/>); the Lair's 79
    /// through 1 with job 0, so none is remembered; the Combat Pit's 137 through 1 (ADR-0227); the
    /// Treasury's 188, the Hatchery's 92 and the Torture Chamber's 130 unless a free device stands on
    /// another tile. Portal/Hero
    /// Portal enters 197 after the Casino gate; its job 0 is never hated (ADR-0603). The Prison's 114 and the
    /// Crypt's 274 are not built and idle (Q952). With none, a keeper's creature goes to 250, its
    /// <c>FightProcessCounter</c> at 10; a hero or a neutral creature idles, and so does a
    /// keeper's while its Call To Arms is on (ADR-0279).</summary>
    public static void AfterGettingUp(SimulationContext context, string system, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        RoomInstance? room = RoomIndex.RoomAt(world, context.Database, here);
        if (room?.Definition.TypeId is RoomTypeId type && RoomDropState(type) is not null)
        {
            if (type is RoomTypeId.Portal or RoomTypeId.HeroPortal)
            {
                StateShadow.ToIdle(context, system, creature);
                if (creature.CasinoBigWinnerTicks != 0)
                {
                    return;
                }

                if (StateShadow.TryMove(context, system, creature, LeavingRules.PortalDropState))
                {
                    creature.DroppedToDoJob = JobType.None;
                }

                return;
            }
            // The Combat Pit's drop state, 137: through 1, and on the rim 138 then makes a spectator.
            if (type == RoomTypeId.CombatPit)
            {
                StateShadow.ToIdle(context, system, creature);
                if (CombatPitSystem.Move(context, creature, CombatPitRules.ArrivingState))
                {
                    context.Emit(system, "dropped_to_job", $"creature={creature.Id} job=CombatPit at=({creature.Tile.X},{creature.Tile.Y})");
                }

                return;
            }

            // The Heart's drop state, 71 (0x00459180), through 1 (KickToState(1), KickToState(71)): SetState
            // alone, so its handler is the next turn's (RunHeartDrop; the Q747Specials capture, Q759).
            if (type == RoomTypeId.DungeonHeart)
            {
                StateShadow.ToIdle(context, system, creature);
                StateShadow.TryMove(context, system, creature, HeartDropState);
                return;
            }

            if (type == RoomTypeId.Lair)
            {
                // The Lair's room record carries job 0 (+0x25 at 0x006A1F16): nothing is hated, and
                // 0x004E8DA0 stores that 0 in DroppedToDoJobId, so no job is remembered (hand-drop-landing.md §4).
                StateShadow.ToIdle(context, system, creature);
                creature.DroppedToDoJob = JobType.None;
                StateShadow.Move(context, system, creature, LairRules.SelectingBedState);
                return;
            }

            if (type is RoomTypeId.Treasury or RoomTypeId.Hatchery)
            {
                DropIntoRoomState(context, system, creature, definition, RoomDropState(type)!.Value, RoomDropJob(type));
                return;
            }

            // The Torture Chamber's arm (0x004E8F66-0x004E8FC6) asks 0x004F2180 for a free device in the room:
            // one under the creature keeps 130 (+0x4F6 cleared); one on another tile zeroes the drop state, and
            // the creature stands; none at all (the call returns 0) keeps 130 too, so the creature is set to
            // 130, whose handler (0x00484110) finds no device the next turn and returns 0 to idle, its job 7
            // remembered. Built as read (suspected DK2 defect, unfiled: the polarity of 0x004E8F86).
            if (type == RoomTypeId.TortureChamber)
            {
                if (TortureRules.FreeDeviceAt(world, context.Database, room.OwnerPlayerId, here, creature.Id) is not null)
                {
                    DropOnADevice(context, system, creature, definition, here);
                    return;
                }

                if (!AnyFreeDevice(world, context.Database, room, creature.Id))
                {
                    DropWithNoDevice(context, system, creature, definition, here);
                    return;
                }
            }
            else
            {
                if (JobRules.TryDropOnARoom(context.Hooks, creature, definition, here) is { } job)
                {
                    context.Emit(system, "dropped_to_job", $"creature={creature.Id} job={job} at=({creature.Tile.X},{creature.Tile.Y})");
                    return;
                }
                StateShadow.ToIdle(context, system, creature);
                return;
            }
        }
        if (creature.OwnerPlayerId is PlayerIds.Good or PlayerIds.Neutral)
        {
            StateShadow.ToIdle(context, system, creature);
            return;
        }
        // 0x004E8DA0 writes now into creature+0x2CC, the state record's +0x7E, before its Call to
        // Arms test and KickToState(250).
        creature.StateDeadlineTick = context.Tick.Value;
        // With the owner's Call to Arms on the creature idles instead, and idle walks to the flag.
        if (CallToArmsRules.IsOn(world, creature.OwnerPlayerId))
        {
            StateShadow.ToIdle(context, system, creature);
            return;
        }
        creature.FightProcessCounter = StandFightProcessCounter;
        if (!StateShadow.TryMove(context, system, creature, StandingState))
        {
            StateShadow.ToIdle(context, system, creature);
            return;
        }
        context.Emit(system, "standing", $"creature={creature.Id} until={creature.StateDeadlineTick + StandTicks}");
    }

    /// <summary>The push off a Heart's platform, <c>0x8000</c> (<c>0x0046EBA4</c>): a sixteenth of it, half a
    /// tile, the first turn through the physical pass.</summary>
    public const int HeartPushSpeed = 0x8000;

    /// <summary>76's first turn (<c>0x0046EAE7</c>-<c>0x0046EC1F</c>): on a Heart's inner 3×3, where
    /// <c>0x004DA150</c> answers 0, a creature gets a velocity of <see cref="HeartPushSpeed"/> away from the
    /// room's Heart object (the first thing of kind <c>0xD</c> in the room's list). Ours keeps no Heart thing:
    /// the point stands in as the centre of the tile two past the first slab on each axis, while the Heart
    /// is not ruined (an approximation; the object's own position is not read),
    /// along the table bearing (<c>0x0065FB54</c>) through the sine tables (<c>0x004B1F20</c> adds it). An
    /// evil worker is left where it fell (<c>0x0046EB02</c>). Ours reaches it only by a
    /// computer keeper's drop on its own Heart (<see cref="HandRules.ComputerMayDrop"/>): the person's gate refuses.</summary>
    public static void PushOffTheHeart(SimulationContext context, string system, CreatureState creature)
    {
        WorldState world = context.World;
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        const CreatureFlags evilWorker = CreatureFlags.IsWorker | CreatureFlags.IsEvil;
        if ((definition.Flags & evilWorker) == evilWorker || !world.Contains(creature.Tile)
            || RoomIndex.RoomAt(world, context.Database, world.TileIndex(creature.Tile)) is not { Definition.TypeId: RoomTypeId.DungeonHeart } heart
            || RoomRules.IsRuined(world, heart))
        {
            return;
        }

        int first = SlabChain.FirstSlab(world, heart);
        var firstSlab = new TilePos(first % world.Width, first / world.Width);
        if (!IsHeartInner(firstSlab, creature.Tile))
        {
            return;
        }

        int heartX = CreatureState.CentreOf(firstSlab.X + 2);
        int heartY = CreatureState.CentreOf(firstSlab.Y + 2);
        int away = Steering.Bearing.Of(creature.PosX - heartX, creature.PosY - heartY);
        creature.PhysicalVelocityX += (int)(((long)HeartPushSpeed * TrapRules.Sine(away)) >> 16);
        creature.PhysicalVelocityY -= (int)(((long)HeartPushSpeed * TrapRules.Cosine(away)) >> 16);
        context.Emit(system, "pushed_off_heart", $"creature={creature.Id} at=({creature.Tile.X},{creature.Tile.Y}) bearing={away}");
    }

    /// <summary><c>0x004DA150</c>'s inner 3×3: one to three tiles past the room's first slab (<c>+0x2D</c>,
    /// <c>+0x2E</c>) on each axis.</summary>
    private static bool IsHeartInner(TilePos firstSlab, TilePos tile)
    {
        int dx = tile.X - firstSlab.X, dy = tile.Y - firstSlab.Y;
        return dx is >= 1 and <= 3 && dy is >= 1 and <= 3;
    }

    /// <summary>The Dungeon Heart's drop state (<c>0x00459180</c>, refused-states.md §3).</summary>
    public const int HeartDropState = 71;

    /// <summary>The worker states 71 sends to: 11 off the Heart's inner 3×3 or with no Heart object.</summary>
    private const int WorkerAfterDropState = ImpStates.AfterDrop;

    /// <summary>71's handler, run on a turn the creature began in 71, never the turn it is set (SetState
    /// calls no handler): off a Heart idle; a non-worker to 188 for its wages; a worker off the inner 3×3
    /// (<c>0x004DA150</c>), or with no Heart object, to 11; a worker on it is given back, the tile owner
    /// credited Create Imp's mana cost (<c>Player_AddMana</c>, capped at the threshold), its gold lost, and
    /// it is gone (as state 196). A keeper's hand-dropped worker never comes here: 76's worker arm sets 71
    /// on the centre only (cell byte <c>0x40</c>), which ours disposes in <see cref="Systems.HandSystem"/>
    /// (refused-states.md §3). This arm is a creature getting up on the Heart (257).</summary>
    internal static void RunHeartDrop(SimulationContext context, string system, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        if (RoomIndex.RoomAt(world, context.Database, here) is not { Definition.TypeId: RoomTypeId.DungeonHeart } heart)
        {
            StateShadow.ToIdle(context, system, creature);
            return;
        }
        if (!((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
        {
            if (!StateShadow.TryMove(context, system, creature, PaydayRules.ArrivingState))
            {
                StateShadow.ToIdle(context, system, creature);
            }

            return;
        }

        int dx = creature.Tile.X - heart.MinX, dy = creature.Tile.Y - heart.MinY;
        bool inner = dx is >= 1 and <= 3 && dy is >= 1 and <= 3;
        PlayerId owner = world.TileAtIndex((creature.Tile.Y * world.Width) + creature.Tile.X).OwnerPlayerId;
        bool heartObject = !RoomRules.IsRuined(world, heart);
        if (!inner || !heartObject)
        {
            // A refused 11 falls through to 188 (0x0045928E), as a non-worker's would.
            if (!StateShadow.TryMove(context, system, creature, WorkerAfterDropState)
                && !StateShadow.TryMove(context, system, creature, PaydayRules.ArrivingState))
            {
                StateShadow.ToIdle(context, system, creature);
            }

            return;
        }

        int refund = CreditWorkerGivenBack(world, context.Database, owner);
        context.Emit(system, "worker_given_back",
            $"creature={creature.Id} player={owner} mana={refund} gold_lost={creature.GoldHeld} at=({creature.Tile.X},{creature.Tile.Y})");
        creature.GoldHeld = 0;
        CreatureHealthSystem.EndWithoutBody(context, system, creature); // 0x004592EC, 0x00459309
    }

    /// <summary>71's credit for a worker given back: Create Imp's mana cost (keeper spell 4's
    /// <c>+0x58</c>, <c>0x0050DD60</c>) to <paramref name="owner"/> through <c>Player_AddMana</c>
    /// (<c>0x004C19C0</c>), which adds and then clamps a gain at the ceiling <c>+0x10EA</c>.
    /// Returns the amount credited before the clamp, or 0 for an owner with no player.</summary>
    public static int CreditWorkerGivenBack(WorldState world, GameDatabase database, PlayerId owner)
    {
        if (!world.HasPlayer(owner))
        {
            return 0;
        }

        int refund = database.RequireKeeperSpell(KeeperSpellName.CreateImp).ManaCost;
        ref PlayerState player = ref world.Player(owner);
        ManaRules.Add(database, ref player, new ManaAmount(refund));
        return refund;
    }

    /// <summary>State 250's handler: true while its action plays, or another begins (<c>now &lt; +0x7E + 50</c>). A
    /// creature without art slot 20 begins none and does not stand at all (<c>0x00481D1B</c>).</summary>
    public static bool Stands(SimulationContext context, CreatureState creature)
    {
        return CreatureCurrentAction.IsRunning(creature, context.Tick)
            || (context.Tick.Value < creature.StateDeadlineTick + StandTicks
                && IdleActionRules.TryBegin(context, creature, IdleActionId.First));
    }
}
