// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;

namespace DK2.Simulation.Systems;

/// <summary>Lair acquisition and sleep, including persistent debt and the four-turn tired retry.</summary>
/// <remarks>STRONGLY INFERRED from creature-needs-routine.md and lair-acquisition.md.
/// Untired, healthy bedless acquisition belongs to the idle/job chooser.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/lair-acquisition.md")]
public sealed class CreatureSleepSystem : ICreatureUpdateStep
{
    private const string SystemName = "CreatureSleep";

    private readonly CreatureNeedsSystem _tiredness;

    public CreatureSleepSystem()
    {
        _tiredness = new CreatureNeedsSystem(sleep: this);
    }

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, _tiredness, this);
    }

    /// <summary>The lair states' handlers. The sleep clock and the attempts are the needs routine's
    /// (<see cref="CreatureNeedsSystem"/>).</summary>
    public void Update(SimulationContext context, CreatureState creature)
    {
        if (creature.Possessed)
        {
            return;
        }

        if (creature.Dk2StateId == LairRules.MistressBedExitState)
        {
            if (!HandRules.IsHeld(creature))
            {
                ExitMistressBed(context, creature);
            }

            return;
        }

        if (creature.Activity is not (CreatureActivity.Sleeping or CreatureActivity.GoingToSleep or CreatureActivity.SeekingLair)
            || CreatureEligibility.IsExcluded(creature, CreatureGuards.Held | CreatureGuards.Imprisoned | CreatureGuards.Down))
        {
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        switch (creature.Activity)
        {
            case CreatureActivity.Sleeping:
                Sleep(context, creature, definition);
                break;

            case CreatureActivity.GoingToSleep:
                GoingToSleep(context, creature, definition);
                break;

            case CreatureActivity.SeekingLair:
                bool homeHandler = creature.Dk2StateId == LairRules.MakingAHomeState;
                if (creature.Dk2StateId == LairRules.SelectingBedState)
                {
                    SelectingBed(context, creature, definition);
                }
                else
                {
                    Seeking(context, creature, definition);
                }

                if (homeHandler && creature.Dk2StateId == CreatureStateMachine.Idle)
                {
                    context.IdledByLairHandlerThisTick.Add(creature);
                }

                break;
        }
    }

    /// <summary>The needs routine's attempt <c>0x0046F440</c>, job 1's handler too: without a bed the lair attempt,
    /// whose result it drops, so the routine goes on to pay; with one, only a creature that owes sleep goes to it, and a
    /// wound alone owes none.</summary>
    internal bool TryNeed(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (!LairRules.HasBed(context.World, context.Database, creature))
        {
            LairSeeker.TryGoForALair(context, SystemName, creature, definition);
            return false;
        }

        // A need served runs the handler of the state it set in the same turn (0x0047714A, 0x004772AA).
        return NeedRules.IsTired(definition, creature) && GoToBed(context, creature, definition);
    }

    /// <summary>State 79 (<c>0x0046F4F0</c>) selects a bed in the room where the creature was dropped or
    /// carried to: 81 with its bed here, else a free tile to make one on, else message 42 and idle.</summary>
    private void SelectingBed(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        int here = world.TileIndex(creature.Tile);
        if (!LairRules.IsLairTileOf(world, database, here, creature.OwnerPlayerId) || definition.LairObjectId == 0)
        {
            StateShadow.ToIdle(context, SystemName, creature);
            return;
        }
        if (InBedsRoom(context, creature))
        {
            StateShadow.Move(context, SystemName, creature, LairRules.GoingToBedState); // 0x0046F689
            return;
        }
        RoomInstance room = RoomIndex.RoomAt(world, database, here)!;
        if (!LairRules.TryFindFreeTile(world, database, room, creature.Tile, creature.OwnerPlayerId,
            context.Rng, out int found, out _))
        {
            RoomNeedRules.Post(context, creature.OwnerPlayerId, PlayerMessageKind.RoomFull, RoomTypeId.Lair);
            StateShadow.ToIdle(context, SystemName, creature);
            return;
        }
        LairRules.ReleaseBed(context.Hooks, creature);

        int angle = context.Rng.NextInt(2048);
        var target = new TilePos(found % world.Width, found / world.Width);
        long x = CreatureState.CentreOf(target.X) + (1365L * TrapRules.Cosine(angle) >> 16);
        long y = CreatureState.CentreOf(target.Y) + (1365L * TrapRules.Sine(angle) >> 16);
        if (!context.Navigation.TryRouteToStance(creature, x, y, Navigation.MoveOptions.ExactSpot))
        {
            StateShadow.ToIdle(context, SystemName, creature);
            return;
        }
        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, LairRules.MakingAHomeState);
    }

    /// <summary>State 80 places a bed on arrival, retrying the local search when the tile is taken.</summary>
    private void Seeking(
        SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (StateShadow.IsTravelling(creature))
        {
            if (Steering.FollowPathRules.Progress(creature.Body) != Steering.Fixed16.One)
            {
                return;
            }

            creature.StopMoving();
            StateShadow.Arrive(context, SystemName, creature);
            return;
        }
        // State 80 stops on its first handler update and waits for tile-centre facing.
        if (context.Tick.Value - creature.StateEnteredTick == 1)
        {
            creature.StopMoving();
        }

        if (CasinoStep.TurnTo(context, creature, CreatureState.CentreOf(creature.Tile.X),
                CreatureState.CentreOf(creature.Tile.Y)) != 0)
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        TilePos at = creature.Tile;
        int here = (at.Y * world.Width) + at.X;

        if (!LairRules.IsLairTileOf(world, database, here, creature.OwnerPlayerId))
        {
            context.Emit(SystemName, "lair_attempt_failed",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} at=({at.X},{at.Y}) reason=not_in_lair");
            GiveUp(context, creature);
            return;
        }

        if (LairRules.IsFreeLairTile(world, database, here, creature.OwnerPlayerId))
        {
            MakeBed(context, creature, definition, here);
            return;
        }

        // Somebody's bed is on this tile — placed since the room was chosen, or
        // the arrival tile was simply already taken. Look next door.
        RoomInstance room = RoomIndex.RoomAt(world, database, here)!;
        if (LairRules.TryFindFreeTile(
                world, database, room, at, creature.OwnerPlayerId, context.Rng,
                out int found, out LairRules.TileFound how))
        {
            var to = new TilePos(found % world.Width, found / world.Width);
            if (context.Navigation.TryRoute(creature, to, Navigation.MoveOptions.Spot))
            {
                // State 80 walks to the next candidate in 6 and resumes in 80 (0x0046F7D3).
                CreatureStateMachine.BeginTravel(context.Hooks,
                    creature, StateShadow.TravelToPoint, LairRules.MakingAHomeState);

                context.Emit(SystemName, "lair_tile_found",
                    $"creature={creature.Id} type={definition.Name} " +
                    $"player={creature.OwnerPlayerId} at=({at.X},{at.Y}) " +
                    $"taken=({at.X},{at.Y}) to=({to.X},{to.Y}) " +
                    $"how={how.ToString().ToLowerInvariant()} steps={creature.Body.PathTotalCount}");
                return;
            }
        }

        // This room has nothing for it. Another lair, if there is one.
        if (LairSeeker.TrySetOutForALair(context, SystemName, creature, definition))
        {
            return;
        }

        GiveUp(context, creature);
    }

    /// <summary>The bed goes down on the tile the creature is standing on, at the tile
    /// centre; what happens next is decided by health alone — it goes to bed (81) only
    /// if hurt past <c>CreatureSleepsWhenBelowPercentHealth</c>, otherwise the state
    /// ends and it is idle until tiredness brings it back.</summary>
    /// <remarks>State 79 normally releases the old bed before walking to this tile.
    /// Retain the guard for other callers that arrive while still owning a bed.</remarks>
    private static void MakeBed(
        SimulationContext context, CreatureState creature, CreatureDef definition, int tileIndex)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        int old = LairRules.BedTileIndex(world, database, creature);
        if (old >= 0 && old != tileIndex)
        {
            LairRules.ReleaseBed(world, database, creature);
            context.Emit(SystemName, "moved_house",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} from={old} to={tileIndex}");
        }

        LairRules.PlaceBed(context, creature, new TilePos(tileIndex % world.Width, tileIndex / world.Width));
        CreatureAngerRules.Forget(world, definition, creature, AngerBucket.Lair);
        creature.TimerTicks = 0;

        TilePos at = creature.Tile;
        context.Emit(SystemName, "bed_claimed",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} object={definition.LairObjectId} " +
            $"tile=({at.X},{at.Y}) health={creature.Health}/{definition.Hp}");

        // State 80 asks the wound test once the bed is down (0x0046F785): hurt is 81, and
        // anything else returns failure, which is idle.
        if (CreatureHealthRules.ShouldSleepFromWounds(database, definition, creature))
        {
            StateShadow.Move(context, SystemName, creature, LairRules.GoingToBedState);
            return;
        }

        StateShadow.ToIdle(context, SystemName, creature);
    }

    /// <summary>The attempt ended with nothing. Idle, and try again later.</summary>
    private static void GiveUp(SimulationContext context, CreatureState creature)
    {
        creature.StopMoving();
        creature.TimerTicks = LairRules.IdleRedecisionTicks;
        StateShadow.ToIdle(context, SystemName, creature);
    }

    // ---- sleeping in a bed it has ------------------------------------------

    /// <summary>Job_Sleep's room walk (<c>0x0046F440</c>): the room helper <c>0x00471A70</c> with resume 81 and options
    /// 0xE0. Shared by the needs routine's tired attempt and the chooser's Sleep job
    /// (<see cref="CreatureJobSystem"/>), which in DK2 is the same call; both have tested the sleep latch. In the bed's
    /// room it only sets 1, then 81; elsewhere it walks in 7 to a random tile of the room (one draw). False without a
    /// bed, where the handler returns 0, and when the helper fails, which the keeper hears (<c>0x0046F4D9</c>).</summary>
    internal static bool GoToBed(
        SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        int index = LairRules.BedTileIndex(world, context.Database, creature);
        if (index < 0 || RoomIndex.RoomAt(world, context.Database, index) is not { } lair)
        {
            return false;
        }

        int here = world.Contains(creature.Tile) ? world.TileIndex(creature.Tile) : -1;
        bool inside = here >= 0 && lair.Contains(here);
        if (!inside && (RoomWalkRules.ArrivalTile(context, lair) is not int point
            || !context.Navigation.TryRoute(creature, world.TilePosition(point), Navigation.MoveOptions.Spot)))
        {
            RoomNeedRules.Post(context, creature.OwnerPlayerId, PlayerMessageKind.RoomUnreachable, RoomTypeId.Lair);
            return false;
        }

        if (NeedRules.IsAtAJob(creature))
        {
            NeedRules.EndJob(creature);
        }

        if (inside)
        {
            StateShadow.Move(context, SystemName, creature, CreatureStateMachine.Idle);
            StateShadow.Move(context, SystemName, creature, LairRules.GoingToBedState);
        }
        else
        {
            CreatureStateMachine.BeginTravel(context.Hooks,
                creature, StateShadow.TravelToRoom, LairRules.GoingToBedState);
        }

        TilePos bed = world.TilePosition(index);
        context.Emit(SystemName, "going_to_sleep",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} to=({bed.X},{bed.Y}) " +
            $"steps={(inside ? 0 : creature.Body.PathTotalCount)} health={creature.Health}/{definition.Hp}");
        return true;
    }

    /// <summary>One handler a turn on the way to bed: the two walks' arrivals, 81 and 82.</summary>
    private static void GoingToSleep(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (StateShadow.IsTravelling(creature))
        {
            if (Steering.FollowPathRules.Progress(creature.Body) != Steering.Fixed16.One)
            {
                return;
            }

            creature.StopMoving();
            // 7 ends in idle when the walk did not end in the room it was sent to (0x00471460).
            if (creature.Dk2StateId == StateShadow.TravelToRoom && !InBedsRoom(context, creature))
            {
                StateShadow.ToIdle(context, SystemName, creature);
                return;
            }

            StateShadow.Arrive(context, SystemName, creature);
        }
        else if (LairRules.BedOf(context.World, context.Database, creature) is not { } bed)
        {
            StateShadow.ToIdle(context, SystemName, creature);
        }
        else if (creature.Dk2StateId == LairRules.GoingToBedState)
        {
            WalkToTheBed(context, creature, bed);
        }
        else
        {
            LieDown(context, creature, definition, bed);
        }
    }

    /// <summary>State 81 (<c>0x0046F810</c>): a route of its own to the bed's point, in 6 with resume 82 and options
    /// 0xE8; idle with no way or with the bed in its owner's hand.</summary>
    private static void WalkToTheBed(SimulationContext context, CreatureState creature, ObjectState bed)
    {
        if (BedIsInOwnersHand(context.World, bed))
        {
            StateShadow.ToIdle(context, SystemName, creature);
            return;
        }

        CreatureStateMachine.EndAction(creature);
        (int x, int y) = BedsideOf(context.World, bed);
        if (!context.Navigation.TryRouteToStance(creature, x, y, Navigation.MoveOptions.ExactSpot))
        {
            StateShadow.ToIdle(context, SystemName, creature);
            return;
        }

        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, LairRules.LyingDownState);
    }

    /// <summary>State 82 (<c>0x0046F910</c>): turns toward the bed at the creature's rate, then, within a tile of it, takes its
    /// heading and, but for the Mistress's, its point, and sleeps in 83; farther off it goes back to 81.</summary>
    private static void LieDown(
        SimulationContext context, CreatureState creature, CreatureDef definition, ObjectState bed)
    {
        (int x, int y) = PointOf(context.World, bed);
        if (CasinoStep.TurnTo(context, creature, x, y) != 0)
        {
            return;
        }

        long dx = (long)x - creature.PosX, dy = (long)y - creature.PosY;
        if ((dx * dx >> 12) + (dy * dy >> 12) >= Fp32.One)
        {
            StateShadow.MoveOrViaIdle(context, SystemName, creature, LairRules.GoingToBedState);
            return;
        }

        if (bed.ObjectTypeId != LairRules.MistressBedObjectId)
        {
            PlaceOnBed(context.World, creature, bed);
        }

        creature.Heading = bed.Heading;
        StateShadow.MoveOrViaIdle(context, SystemName, creature, LairRules.SleepingState);
        creature.SleepTicks = 0;

        TilePos at = creature.Tile;
        context.Emit(SystemName, "fell_asleep",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} at=({at.X},{at.Y}) " +
            $"health={creature.Health}/{definition.Hp}");
    }

    /// <summary>Whether the creature stands in the room its bed is in, the room helper's
    /// already-inside test. The flood fill runs only on a lair tile of its own keeper.</summary>
    private static bool InBedsRoom(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        int bed = LairRules.BedTileIndex(world, database, creature);
        if (bed < 0 || !world.Contains(creature.Tile))
        {
            return false;
        }

        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        if (!LairRules.IsLairTileOf(world, database, here, creature.OwnerPlayerId))
        {
            return false;
        }

        RoomInstance? room = RoomIndex.RoomAt(world, database, here);
        return room is not null && EatingRules.Contains(room, bed);
    }

    private static void Sleep(
        SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        ObjectState? sleepingBed = LairRules.BedOf(context.World, context.Database, creature);
        creature.LastSleptTick = context.Tick;
        creature.Body.Vel = Steering.Fixed16Vector.Zero;
        if (sleepingBed is null || BedIsInOwnersHand(context.World, sleepingBed))
        {
            Wake(context, creature);
            return;
        }

        bool enteringMistressBed = sleepingBed.ObjectTypeId == LairRules.MistressBedObjectId
            && context.Tick.Value - creature.StateEnteredTick <= AnimationTimingRules.FirstCycleHoldTicks(
                context.Database.ObjectById(sleepingBed.ObjectTypeId)!.ArtSlot(7));
        if (AnimationTimingRules.HasArt(definition, SleepArtSlot) && !enteringMistressBed
            && !CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            IdleActionRules.BeginSleep(context, creature);
        }

        CreatureAngerRules.Forget(context.World, definition, creature, AngerBucket.Lair);   // 0x0046FB14
        // The Mistress is moved onto her bed once its clip has begun (phase past 0x19 of 0x1000, which its first
        // advance crosses), and on every later turn (0x0046FBC7-0x0046FBD3).
        if (creature.SleepTicks > 0 && sleepingBed.ObjectTypeId == LairRules.MistressBedObjectId)
        {
            PlaceOnBed(context.World, creature, sleepingBed);
        }

        if (creature.Dk2StateId == LairRules.SleepingState)
        {
            creature.LastSleptTick = context.Tick;
            if (creature.SleepTicks == 0)
            {
                creature.StoreStateWordLow(sizeof(byte), SnoreIntervalTicks - 1);   // 0x0046FB0D
            }
        }
        creature.SleepTicks++;

        if (!LairRules.HasSleptEnough(context.Database, definition, creature))
        {
            // The waking call leaves before the snore block (0x0046FCF1).
            Snore(context, creature);
            return;
        }

        context.Emit(SystemName, "woke_up",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} slept={creature.SleepTicks} " +
            $"health={creature.Health}/{definition.Hp}");

        if (sleepingBed.ObjectTypeId == LairRules.MistressBedObjectId)
        {
            StateShadow.Move(context, SystemName, creature, LairRules.MistressBedExitState);
        }
        else
        {
            CreatureStateMachine.EndAction(creature);
            StandBesideBed(context.World, creature, sleepingBed);   // 0x0046FD59-0x0046FDD9
            Wake(context, creature);
        }
    }

    /// <summary>A sleeper asks for the Lair's own effect (67 in the shipped data, the snore) at
    /// itself, for its owner, once every <see cref="SnoreIntervalTicks"/> ticks of sleep. A view
    /// effect: it is not simulation state.
    /// <para>State 83's last block (<c>0x0046FDF3</c>) keeps a byte counter for it: 48 on the first
    /// tick, one less each tick, and the tick that finds it at zero asks for the effect and sets it
    /// back to 48, so the effect comes on every 49th tick. <see cref="CreatureState.SleepTicks"/>
    /// counts the same ticks.</para></summary>
    private static void Snore(SimulationContext context, CreatureState creature)
    {
        if (creature.Dk2StateId != LairRules.SleepingState)
        {
            return;
        }

        int turn = creature.SleepTicks % SnoreIntervalTicks;
        creature.StoreStateWordLow(sizeof(byte), SnoreIntervalTicks - 1 - turn);   // 0x0046FDFF, 0x0046FE44
        if (turn != 0)
        {
            return;
        }

        ushort lairEffect = context.Database.Room(RoomTypeId.Lair).RoomEffect425Id;
        if (lairEffect == 0)
        {
            return;
        }

        var atTheSleeper = new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(creature.PosZ));
        context.RequestEffect(SystemName, new ViewEffectRequest(
            new EffectId(lairEffect), creature.OwnerPlayerId, atTheSleeper, new Dk2Angle((ushort)creature.Heading)));
    }

    private const int SnoreIntervalTicks = 49;
    private const byte SleepArtSlot = 12;

    /// <summary>The bed refusal at 0x0046FAF9 asks world slot +0x278 whether this
    /// bed's tag occurs in its owner's hand, rather than testing the bed's held flag.</summary>
    private static bool BedIsInOwnersHand(WorldState world, ObjectState bed)
    {
        if (!world.HasPlayer(bed.OwnerPlayerId))
        {
            return false;
        }
        foreach (HandItem item in world.Player(bed.OwnerPlayerId).Hand)
        {
            if (item.IsObject && item.Id == bed.Id)
            {
                return true;
            }
        }
        return false;
    }

    private static void ExitMistressBed(SimulationContext context, CreatureState creature)
    {
        ObjectState? bed = LairRules.BedOf(context.World, context.Database, creature);
        if (bed is null)
        {
            return;
        }

        int hold = AnimationTimingRules.FirstCycleHoldTicks(context.Database.ObjectById(bed.ObjectTypeId)!.ArtSlot(7));
        if (context.Tick.Value - creature.StateEnteredTick <= hold)
        {
            return;
        }

        CreatureStateMachine.EndAction(creature);
        StandBesideBed(context.World, creature, bed);   // 0x0046FFF2-0x00470051
        creature.LastBedExitTick = context.Tick;
        creature.SleepTicks = 0;
        StateShadow.Move(context, SystemName, creature, ImpStates.Wandering);
    }

    /// <summary>The bed's own point, height included.</summary>
    private static void PlaceOnBed(WorldState world, CreatureState creature, ObjectState bed)
    {
        (creature.PosX, creature.PosY) = PointOf(world, bed);
        creature.PosZ = bed.PosZ;
    }

    /// <summary>Where a creature gets up: <see cref="BedsideOf"/>, at the bed's height.</summary>
    private static void StandBesideBed(WorldState world, CreatureState creature, ObjectState bed)
    {
        (creature.PosX, creature.PosY) = BedsideOf(world, bed);
        creature.PosZ = bed.PosZ;
    }

    private static (int X, int Y) PointOf(WorldState world, ObjectState bed)
    {
        TilePos at = world.TilePosition(bed.TileIndex);
        return bed.PosX != 0 || bed.PosY != 0
            ? (bed.PosX, bed.PosY) : (CreatureState.CentreOf(at.X), CreatureState.CentreOf(at.Y));
    }

    /// <summary>The stand-off beside a bed, which DK2's shift leaves at -1, 0 or 1 of 4096 an axis: -410 multiplies the
    /// angle, not the sine (<c>0x0046F8AC</c>-<c>0x0046F8C7</c>; DK2-130, built as it is).</summary>
    private static (int X, int Y) BedsideOf(WorldState world, ObjectState bed)
    {
        (int x, int y) = PointOf(world, bed);
        int angle = (-410 * bed.Heading) & 0x7FF;
        return (x + (TrapRules.Sine(angle) >> 16), y + (TrapRules.Cosine(angle) >> 16));
    }

    /// <summary>83's own exit for an ordinary bed returns failure, which is idle.</summary>
    private static void Wake(SimulationContext context, CreatureState creature)
    {
        creature.SleepTicks = 0;
        creature.StopMoving();
        StateShadow.ToIdle(context, SystemName, creature);
    }
}
