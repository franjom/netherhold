// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;

namespace DK2.Simulation.Systems;

/// <summary>A hungry creature goes to a hatchery and eats a chicken, the eating half
/// of the room <see cref="HatcherySystem"/> stocks (ADR-0066).</summary>
/// <remarks>Follows the original's <c>HungerState.cpp</c> states one for one
/// (docs/research/eating.md): the walk is to a room and not to a bird, the nearest
/// reachable hatchery of the creature's own keeper; the bird is chosen on arrival
/// (<see cref="EatingRules.NearestChickenIn"/>) and nothing is reserved, so two
/// hungry creatures may race for one and the loser looks again (Q172, owner). A
/// hatchery with no bird to take sends 92 to 91, whose finder idles the creature unless a stocked one is reached (ADR-0797). Prisoners eat by their own states, one
/// bird paying off a whole <c>HungerFill</c> (<see cref="PrisonerEatSystem"/>). Ours:
/// composing the walk with the in-room search; trying each candidate hatchery in turn where
/// DK2's finder returns one room (Q790); the retry cadence living here; and no post-meal wander round the hatchery
/// (the original's state 0x5F, cosmetic — Q175).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/eating.md")]
public sealed class CreatureEatSystem : ICreatureUpdateStep
{
    private const string SystemName = "CreatureEat";

    private readonly IPathfinder _pathfinder;
    private readonly List<TilePos> _route = [];

    public CreatureEatSystem() : this(new GridPathfinder()) { }

    public CreatureEatSystem(IPathfinder pathfinder)
    {
        _pathfinder = pathfinder ?? throw new ArgumentNullException(nameof(pathfinder));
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
        CreatureUpdateSystem.RunAlone(context, this);
    }

    /// <summary>The hunger branch of the needs routine (<c>0x00477C20</c>) and the eating states,
    /// in the creature's update before its state handler.</summary>
    public void Update(SimulationContext context, CreatureState creature)
    {
        GameDatabase database = context.Database;
        if (creature.Possessed)
        {
            return;
        }

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        // The eating states' handlers belong to the states, not to hunger: a creature that never hungers
        // still runs them when the Hatchery's drop state (0x004E8DA0) puts it in 92. It has no clock and
        // never asks to eat.
        bool hungers = CreatureHealthRules.CanGetHungry(definition);
        if (!hungers && creature.Activity is not (CreatureActivity.SeekingFood or CreatureActivity.FetchingChicken)
            && creature.Dk2StateId != EatingRules.AfterMealState)
        {
            return;
        }

        // The clock first, ahead of the attempt and of every state handler (0x00477C20 under 0x00476FC0).
        if (hungers && !CreatureDeathRules.IsDying(creature) && !CreatureDeathRules.IsCorpse(creature))
        {
            Clock(context, definition, creature);
        }

        if (CreatureEligibility.IsExcluded(creature, CreatureGuards.Held | CreatureGuards.Imprisoned | CreatureGuards.Down))
        {
            return;
        }

        // A creature walking out for good does not stop for lunch, for the
        // same reason it does not stop for a bed.
        if (creature.Activity == CreatureActivity.Leaving)
        {
            return;
        }

        if (Combat.CombatRules.Preoccupied(creature))
        {
            return;
        }

        if (creature.Dk2StateId == EatingRules.AfterMealState)
        {
            if (context.Tick.Value < creature.ActionUntilTick)
            {
                return;
            }

            creature.ActionUntilTick = 0;
            if (creature.FoodOwedAfterMeal)
            {
                BackToTheSearch(context, creature);
            }
            else
            {
                GiveUp(context, creature, handlerReturnedZero: true);
            }

            return;
        }

        switch (creature.Activity)
        {
            case CreatureActivity.FetchingChicken:
                Fetching(context, creature, definition);
                break;

            case CreatureActivity.SeekingFood:
                Seeking(context, creature, definition);
                break;

            default:
                // Asleep is left asleep: the original's needs routine
                // refuses outright while the creature is in the sleeping
                // state category (Q176, read from the binary).
                if (creature.Activity is CreatureActivity.Sleeping
                    or CreatureActivity.GoingToSleep)
                {
                    break;
                }

                // An idle creature goes looking, and so does one at a job whose state
                // admits Eating: the needs routine's mask test (NeedRules, ADR-0198).
                if (!NeedRules.MayAsk(creature, CreatureStateCategory.Eating))
                {
                    break;
                }

                if (!EatingRules.IsHungry(database, definition, creature))
                {
                    break;
                }

                // At most one attempt a game second, the original's
                // LastAttemptedHunger test.
                if (context.Tick.Value < creature.LastFoodAttemptTick + EatingRules.RetryTicks)
                {
                    break;
                }

                creature.LastFoodAttemptTick = context.Tick.Value;

                // The busy test comes after the stamp, so a busy creature spends the try.
                if (NeedRules.IsBusy(context.World, creature, context.Tick.Value))
                {
                    break;
                }

                TrySetOutForAHatchery(context, creature, definition);
                break;
        }
    }

    /// <summary>The hunger clock: a helping added once <c>HungerRate</c> has passed since the stamp.
    /// Group 7 and the clock flags defer the update, not elapsed time (ADR-0579).</summary>
    public static void Clock(SimulationContext context, CreatureDef definition, CreatureState creature)
    {
        if (!NeedRules.HungerClockRuns(creature))
        {
            return;
        }

        // The clock ADDS a helping; it does not raise a flag. A creature with nowhere to eat
        // therefore accumulates, and owes every helping it missed (docs/research/eating.md).
        if (!EatingRules.Tick(context.Database, definition, creature, context.Tick.Value))
        {
            return;
        }

        context.Emit(SystemName, "creature_hungry",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} need={creature.HungerNeed} " +
            $"after={EatingRules.HungerRateSeconds(definition)}s");
    }

    /// <summary>The attempt as job 2's handler makes it (<c>0x004633D0</c>, from the job dispatch <c>0x00478897</c>), for
    /// a creature that owes a meal: a stocked Hatchery it can reach sets 91, whose own handler finds the room again and
    /// walks on the next turn; with none, the finder's message. Nothing is drawn here.</summary>
    internal static bool TryToEat(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        foreach (RoomInstance room in RoomIndex.Build(context.World, context.Database))
        {
            if (EatingRules.IsHatcheryOf(room, creature.OwnerPlayerId) && room.TileIndices.Count > 0
                && EatingRules.HoldsAChicken(context.World, room)
                && RoomNeedRules.CanReachRoom(context, creature, definition, room, Navigation.MoveOptions.Loose))
            {
                EnterTheChain(context, creature);
                return creature.Dk2StateId == EatingRules.FindHatcheryState;
            }
        }

        RoomNeedRules.NoHatcheryFor(context, creature, definition);
        return false;
    }

    /// <summary>Chooses a hatchery and sets off for it, or says why not.</summary>
    /// <remarks>Only a hatchery holding a chicken is a candidate
    /// (<see cref="EatingRules.HoldsAChicken"/>). Rooms are visited nearest first by squared
    /// distance to the room's centre, and the first this creature can reach wins; equal
    /// distances fall back to the lowest tile index (ADR-0001). Ours: DK2 measures to the
    /// room's first slab and breaks ties by its room list, and tries one room once, where ours
    /// draws a point again for each candidate whose point or route fails (Q790). The finder runs before the
    /// already-inside shortcut, as <c>Hunger_TryToEat</c> calls it before state 91, so a
    /// creature in an empty hatchery does not enter the chain. A failure posts the original's
    /// 41, 42 or 43 by its own gates (<see cref="RoomNeedRules.NoHatcheryFor"/>).</remarks>
    private bool TrySetOutForAHatchery(
        SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        var candidates = new List<(long Distance, int FirstTile, RoomInstance Room)>();
        int hatcheries = 0;
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (!EatingRules.IsHatcheryOf(room, creature.OwnerPlayerId))
            {
                continue;
            }

            if (room.TileIndices.Count == 0)
            {
                continue;
            }

            hatcheries++;

            if (!EatingRules.HoldsAChicken(world, room))
            {
                continue;
            }

            candidates.Add((
                EatingRules.DistanceSquared(world, creature.Tile, CentreTileIndex(world, room)),
                room.TileIndices[0], room));
        }

        candidates.Sort((a, b) =>
            a.Distance != b.Distance
                ? a.Distance.CompareTo(b.Distance)
                : a.FirstTile.CompareTo(b.FirstTile));

        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        RoomInstance? chosen = null;
        int arrival = -1;

        foreach ((_, _, RoomInstance room) in candidates)
        {
            if (EatingRules.Contains(room, here))
            {
                chosen = room;
                break;
            }

            // 0x004634B0 walks through the room helper 0x00471A70, whose point is 0x004E4C10's
            // random(size) along the slab chain (Room.cpp:1509), as every room walk's is.
            if (RoomWalkRules.ArrivalTile(context, room) is not int target)
            {
                continue;
            }

            var at = new TilePos(target % world.Width, target / world.Width);
            if (!context.Navigation.TryRoute(creature, at, Navigation.MoveOptions.Loose))
            {
                continue;
            }

            chosen = room;
            arrival = target;
            break;
        }

        if (chosen is null)
        {
            context.Emit(SystemName, "food_attempt_failed",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} at=({creature.Tile.X},{creature.Tile.Y}) " +
                $"need={creature.HungerNeed} " +
                $"reason={(hatcheries == 0 ? "no_hatchery"
                    : candidates.Count == 0 ? "hatchery_empty" : "unreachable")} " +
                $"hatcheries={hatcheries} with_chickens={candidates.Count}");
            RoomNeedRules.NoHatcheryFor(context, creature, definition);
            return false;
        }

        if (arrival < 0)
        {
            // The room helper's own shortcut: already inside means no walk,
            // SetState(1) and then the resume state (travel-states.md 2.2).
            EnterTheChain(context, creature);
            Shadow(context, creature, CreatureStateMachine.Idle);
            Shadow(context, creature, EatingRules.InHatcheryState);
            creature.StopMoving();
            // 91's handler only sets 92; 92's handler runs on the next turn (0x00471A70).
            return true;
        }

        creature.TargetObjectId = EatingRules.NoChicken;
        EnterTheChain(context, creature);
        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToRoom, EatingRules.InHatcheryState);

        context.Emit(SystemName, "food_sought",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} at=({creature.Tile.X},{creature.Tile.Y}) " +
            $"need={creature.HungerNeed} tiles={chosen.TileCount} " +
            $"to=({arrival % world.Width},{arrival / world.Width}) steps={_route.Count} " +
            $"candidates={candidates.Count}");
        return true;
    }

    /// <summary>
    /// Walking to the hatchery, and then standing in it looking for a bird.
    ///
    /// <para>Nothing happens while there is route left. When it runs out the
    /// tile underfoot decides: not a hatchery of this keeper's (sold, captured
    /// or a blocked route) ends the state and leaves the creature idle to try
    /// again; a hatchery with a chicken in it starts the short walk to that
    /// chicken; a hatchery with none sets 91, whose handler runs a turn later
    /// (ADR-0797).</para>
    /// </summary>
    private void Seeking(
        SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (creature.HasRoute)
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        bool travelling = StateShadow.IsTravelling(creature);

        // 92 found no bird and set 91 (0x004636F8); 91's handler (0x004634B0) runs a turn later: the
        // finder (0x004DED00) and the room helper (0x00471A70), whose inside arm sets 1 and 92 again.
        // No stocked hatchery reached returns 0, and the dispatcher drops it to 1 (0x004772B0).
        if (!travelling && creature.Dk2StateId == EatingRules.FindHatcheryState)
        {
            if (!TrySetOutForAHatchery(context, creature, definition))
            {
                GiveUp(context, creature, handlerReturnedZero: true);
            }

            return;
        }

        // State 7's arrival (0x004715AF-0x004715D6) asks only for a room of the walk's id and type under
        // the creature, not its owner: then it stops, sets 92 and returns 1, so 92's own tile check
        // (owner included) runs the next turn (0x004715E0-0x004715F4, one handler call a turn). No room
        // there returns 0 (0x00471619): idle, its chooser a turn later. Ours tests the type, not the id.
        if (travelling)
        {
            if (!HatcheryRoomUnder(world, database, creature))
            {
                context.Emit(SystemName, "food_attempt_failed",
                    $"creature={creature.Id} type={definition.Name} " +
                    $"player={creature.OwnerPlayerId} " +
                    $"at=({creature.Tile.X},{creature.Tile.Y}) " +
                    $"need={creature.HungerNeed} reason=not_in_hatchery");
                GiveUp(context, creature, handlerReturnedZero: true);
                return;
            }

            creature.StopMoving();
            // A refused SetState returns 0 too (0x00471606).
            if (!StateShadow.Arrive(context, SystemName, creature))
            {
                GiveUp(context, creature, handlerReturnedZero: true);
            }

            return;
        }

        RoomInstance? room = EatingRules.HatcheryUnder(world, database, creature);
        if (room is null)
        {
            context.Emit(SystemName, "food_attempt_failed",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} " +
                $"at=({creature.Tile.X},{creature.Tile.Y}) " +
                $"need={creature.HungerNeed} reason=not_in_hatchery");
            // 92's own tile check fails to 0x0046370D.
            GiveUp(context, creature, handlerReturnedZero: true);
            return;
        }

        // 92 asks nothing of hunger: after the tile, only whether the room holds no more creatures in the
        // Eating category than its capacity (0x004DEC40 via 0x00463566); over it returns 0.
        if (!EatingRules.EatersWithinCapacity(world, room))
        {
            context.Emit(SystemName, "food_attempt_failed",
                $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} " +
                $"at=({creature.Tile.X},{creature.Tile.Y}) need={creature.HungerNeed} reason=hatchery_full");
            GiveUp(context, creature, handlerReturnedZero: true);
            return;
        }

        ObjectState? chicken = EatingRules.NearestChickenIn(world, database, room, creature.PosX, creature.PosY);
        if (chicken is null)
        {
            // No bird: 92 sets 91 and returns 1 (0x004636F3-0x004636F8); 91 decides a turn later.
            Shadow(context, creature, EatingRules.FindHatcheryState);
            return;
        }

        SetOffForTheChicken(context, creature, definition, chicken);
    }

    /// <summary>
    /// Walking to one chosen chicken, and eating it on arrival.
    ///
    /// <para>The bird is re-checked every tick, because nothing reserved it: it
    /// may have been eaten by somebody faster, picked up by an imp, or have
    /// stopped being in this room. Any of those sends the creature back to
    /// <see cref="CreatureActivity.SeekingFood"/> to search again rather than
    /// to idle, because it is standing in a hatchery and still hungry.</para>
    /// </summary>
    private void Fetching(
        SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;

        // State 6 is a plain walk to the bird's point: it does not look at the bird, and its
        // arrival hands over to 93, whose handler runs on the next turn (one handler a turn).
        if (StateShadow.IsTravelling(creature))
        {
            if (creature.HasRoute)
            {
                return;
            }

            Arrive(context, creature);
            return;
        }

        // 93 (0x00463760): the bird by its tag; gone, or not one to eat, is 92 again.
        ObjectState? chicken = creature.TargetObjectId >= 0
            ? world.ObjectById(creature.TargetObjectId)
            : null;

        if (chicken is null || !EatingRules.IsEdibleChicken(chicken))
        {
            context.Emit(SystemName, "chicken_lost",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} chicken={creature.TargetObjectId}");
            BackToTheSearch(context, creature);
            return;
        }

        // A turn step toward the bird each turn until it faces it (0x004B2AE0 at 0x004637CC).
        if (CasinoStep.TurnTo(context, creature, chicken.PosX, chicken.PosY) != 0)
        {
            return;
        }

        // Then within 0x1000 of it, each term squared and shifted right by 12 (0x00463823), or 92
        // again: the walk ran out short of the bird, or the bird moved.
        long dx = Math.Abs((long)chicken.PosX - creature.PosX);
        long dy = Math.Abs((long)chicken.PosY - creature.PosY);
        if (unchecked((uint)((dx * dx) >> 12) + (uint)((dy * dy) >> 12)) > 0x1000)
        {
            BackToTheSearch(context, creature);
            return;
        }

        Swallow(context, creature, definition, chicken);
    }

    private void SetOffForTheChicken(
        SimulationContext context, CreatureState creature,
        CreatureDef definition, ObjectState chicken)
    {
        WorldState world = context.World;

        creature.StopMoving();

        // 92 hands the bird's own point to the position helper 0x00471890(point, 93, 0xE8): state 6,
        // resuming in 93. It has no already-there shortcut, so even a bird underfoot is a walk, and
        // its arrival reaches 93 (travel-states.md 2.1, 8). A failed route returns 0 (0x004636B1), and
        // the dispatcher drops a handler's 0 to state 1 (0x004772B0), as 92's other failures do.
        if (!TunnelRules.RouteOrTunnel(context, SystemName, creature, chicken.PosX, chicken.PosY,
                StateShadow.TravelToPoint, EatingRules.EatState, Navigation.MoveOptions.ExactSpot,
                chicken.PosX >> 12, chicken.PosY >> 12))
        {
            GiveUp(context, creature, handlerReturnedZero: true);
            return;
        }

        // Then the bird is prepared (0x004636B3-0x004636E4): its fear marker (0x0049CE70(1), +0x152),
        // process 8, whose first turn draws the reaction timer and then holds it still, and both scale
        // words at 1.0. Ours keeps no +0x58/+0x5C, which it also clears.
        creature.FoodOwedAfterMeal = false;     // +0xAB
        creature.TargetObjectId = chicken.Id;   // +0xAF
        // Both stores land in the scratch a Library or Workshop target point shares (Q804).
        creature.OverlayStateScratch(0xAB, 4, 0);
        creature.OverlayStateScratch(0xAF, 2, chicken.Id);
        chicken.ChickenScared = true;
        ChickenMovementRules.SetProcess(chicken, ChickenProcess.Reaction);
        chicken.ChickenScale = new Fp32(Fp32.One);

        int x = chicken.TileIndex % world.Width;
        int y = chicken.TileIndex / world.Width;
        context.Emit(SystemName, "chicken_chosen",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} chicken={chicken.Id} " +
            $"at=({x},{y}) steps={creature.Body.PathTotalCount}");
    }

    /// <summary>One bird eaten: one tick's work once the creature is within a tile.
    /// Health up by <c>min(HpFromChicken, missing)</c>, <c>HungerNeed</c> down by one
    /// helping, the clock restarted and the bird destroyed.</summary>
    private static void Swallow(
        SimulationContext context, CreatureState creature,
        CreatureDef definition, ObjectState chicken)
    {
        GameDatabase database = context.Database;

        // State 93 asks for the chicken's own sound first (0x00463859, the bird's category and voice, at the
        // bird), then, once the meal is paid off, the eater's (0x0046398D).
        ThingSoundRules.Request(context, SystemName, chicken, ThingSoundEvent.ChickenEaten);
        // Then the hunger grievance is wiped, every bird and before the meal (0x00463760, ADR-0651).
        CreatureAngerRules.Forget(context.World, definition, creature, AngerBucket.Hunger);
        int before = creature.Health;
        int gained = EatingRules.Eat(database, definition, creature, context.Tick.Value);
        ThingSoundRules.Request(context, SystemName, creature, ThingSoundEvent.Ate);
        // The bird is not removed here: its death-effect bit is cleared and its health zeroed (0x0046399E,
        // vtable +0x20 = 0x004B2AD0), so its own update this turn still runs its process and then removes it
        // (0x0049BD20's tail, ChickenMovementRules.Decay), with no death effect (Q796).
        chicken.DeathEffectCleared = true;
        chicken.Health = 0;

        context.Emit(SystemName, "chicken_eaten",
            $"creature={creature.Id} type={definition.Name} " +
            $"player={creature.OwnerPlayerId} chicken={chicken.Id} " +
            $"health={before}->{creature.Health} gained={gained} " +
            $"need={creature.HungerNeed}");

        // 93 has eaten; 94 waits out the meal and decides.
        creature.FoodOwedAfterMeal = EatingRules.StillOwesFood(creature);
        creature.TargetObjectId = EatingRules.NoChicken;
        // +0xAF cleared (0x00463831), then +0xAB the decision (0x00463968), over the shared scratch (Q804).
        creature.OverlayStateScratch(0xAF, 2, 0);
        creature.OverlayStateScratch(0xAB, 4, creature.FoodOwedAfterMeal ? 1 : 0);
        creature.StopMoving();
        creature.ActionUntilTick = context.Tick.Value;
        if (AnimationTimingRules.ResolvesPresent(definition, 13))
        {
            CreatureAnimationTiming animation = definition.ArtSlot(AnimationTimingRules.ResolveArtSlot(definition, 13));
            creature.ActionUntilTick += AnimationTimingRules.FirstCycleHoldTicks(animation);
        }
        Shadow(context, creature, EatingRules.AfterMealState);
    }

    /// <summary>Standing in the hatchery, hungry, with no bird chosen: state 92.</summary>
    private static void BackToTheSearch(SimulationContext context, CreatureState creature)
    {
        creature.TargetObjectId = EatingRules.NoChicken;
        Shadow(context, creature, EatingRules.InHatcheryState);
        creature.StopMoving();
    }

    /// <summary>Out of the eating states entirely, and idle: state 1. When it stands for state 92's or 94's
    /// handler returning 0 (94's at <c>0x0046374B</c>, 92's at <c>0x0046370D</c>), the dispatcher drops it to 1
    /// (<c>0x004772B0</c>) after its one handler call (<c>0x004772AA</c>), so 1's own handler waits for the next
    /// turn (Q799). 92 has no hunger test, so no fed-on-the-way exit reaches here.</summary>
    private static void GiveUp(SimulationContext context, CreatureState creature, bool handlerReturnedZero = false)
    {
        creature.TargetObjectId = EatingRules.NoChicken;
        Shadow(context, creature, CreatureStateMachine.Idle);
        creature.StopMoving();
        if (handlerReturnedZero && creature.Dk2StateId == CreatureStateMachine.Idle)
        {
            context.IdledByEatHandlerThisTick.Add(creature);
        }
    }

    /// <summary>From idle into state 91, the needs routine's entry into eating
    /// (<c>eating.md</c> §3).</summary>
    private static void EnterTheChain(SimulationContext context, CreatureState creature)
    {
        // Taken off a job: 0x004633D0 sets 91 from the job's own state.
        if (NeedRules.IsAtAJob(creature))
        {
            NeedRules.EndJob(creature);
        }

        Shadow(context, creature, EatingRules.FindHatcheryState);
    }

    private static void Arrive(SimulationContext context, CreatureState creature)
    {
        StateShadow.Arrive(context, SystemName, creature);
    }

    /// <summary>State 7's arrival test: a Hatchery room, of any owner, on the creature's tile.</summary>
    private static bool HatcheryRoomUnder(WorldState world, GameDatabase database, CreatureState creature)
    {
        return RoomIndex.RoomAt(world, database, (creature.Tile.Y * world.Width) + creature.Tile.X) is { } room
        && room.Definition.TypeId == RoomTypeId.Hatchery;
    }

    private static void Shadow(SimulationContext context, CreatureState creature, int state)
    {
        StateShadow.Move(context, SystemName, creature, state);
    }

    /// <summary>The room's centre tile, rounded down — the same shape a lair uses.</summary>
    private static int CentreTileIndex(WorldState world, RoomInstance room)
    {
        return ((room.MinY + ((room.MaxY - room.MinY) / 2)) * world.Width)
        + room.MinX + ((room.MaxX - room.MinX) / 2);
    }
}
