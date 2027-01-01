// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The captive's states in its own update (docs/research/prison.md §6, §7): the Prison hook's drain, then one
/// handler a turn of 114 to 119, 121 and 123 to 126, each waiting for the turn after the one that set it.</summary>
/// <remarks>116 rolls its hundred on every turn no action runs, in mid-step too; only 115 asks hunger and picks a step
/// (ADR-0073, ADR-0074). Not built: 116's kick at a prop in the cell (Q1980).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/prison.md")]
public sealed class PrisonerSystem : ICreatureUpdateStep
{
    private const string SystemName = "Prisoner";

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

    public void Update(SimulationContext context, CreatureState creature)
    {
        // 76's landing was this turn's handler (0x004772AA); the state it set runs from the next.
        if (context.LandedThisTick.Contains(creature))
        {
            return;
        }

        PrisonSystem.Wither(context, creature);
        if (creature.LinkWorld is null || CreatureEligibility.IsExcluded(creature, CreatureGuards.Sidelined))
        {
            return;
        }

        if (JailBreakRules.IsEscaping(creature))
        {
            WalkOut(context, creature);
            return;
        }

        if (PrisonRiseRules.IsLeaving(creature))
        {
            PrisonRiseRules.Step(context, SystemName, creature);
            return;
        }

        if (StateShadow.IsTravelling(creature))
        {
            // 6's arrival only sets the state it was given (0x00470DF0).
            if (creature.UtilityNewState == PrisonRules.EatingState && !creature.HasRoute)
            {
                creature.StopMoving();
                StateShadow.Arrive(context, SystemName, creature);
            }

            return;
        }

        switch (creature.Dk2StateId)
        {
            case PrisonRules.AdmittedState:
                Admitted(context, creature);
                break;
            case PrisonRules.DecidingState:
                Deciding(context, creature);
                break;
            case PrisonRules.InTheCellState:
                InTheCell(context, creature);
                break;
            case PrisonRules.SeekingFoodState:
                SeekingFood(context, creature);
                break;
            case PrisonRules.EatingState:
                Eating(context, creature);
                break;
            case PrisonRules.AfterEatingState:
                // 0x00473730: once action 26 is over, back to the search.
                if (!CreatureCurrentAction.IsRunning(creature, context.Tick))
                {
                    StateShadow.Move(context, SystemName, creature, PrisonRules.SeekingFoodState);
                }

                break;
            case PrisonRules.ReturningState:
                PrisonRules.Return(context, SystemName, creature);
                break;
        }
    }

    /// <summary>121: its walk's arrival, or the next leg of the way out (ADR-0229).</summary>
    private static void WalkOut(SimulationContext context, CreatureState creature)
    {
        if (!StateShadow.IsTravelling(creature))
        {
            JailBreakRules.Escape(context, SystemName, creature);
            return;
        }

        if (!creature.HasRoute)
        {
            creature.StopMoving();
            StateShadow.Arrive(context, SystemName, creature);
        }
    }

    /// <summary>114 (<c>0x00473130</c>): it stops; on a Prison's floor slot it goes to 115 as that room's owner's captive,
    /// and its own keeper hears of it unless allied with the jailer or in the first four turns; anywhere else idle.</summary>
    private static void Admitted(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        creature.StopMoving();
        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        if (PrisonUnder(context, creature) is not { } prison || !prison.IsInterior(here)
            || !StateShadow.TryMove(context, SystemName, creature, PrisonRules.DecidingState))
        {
            PrisonRules.Release(context.Hooks, creature);
            StateShadow.ToIdle(context, SystemName, creature);
            return;
        }

        creature.PrisonOwnerPlayerId = prison.OwnerPlayerId;
        if (!world.AreAllied(prison.OwnerPlayerId, creature.OwnerPlayerId) && context.Tick.Value + 1 > 4)
        {
            world.Messages.Post(world, creature.OwnerPlayerId, PlayerMessageKind.CreatureImprisoned, creature.Id, 0);
        }
    }

    /// <summary>115 (<c>0x004731F0</c>): hungry and past the retry gap, to 117; else one draw picks a neighbour of the cell
    /// (<c>0x004E50F0</c>), a walk there in 6 resuming in 116 if it is a floor slot, and 116 itself at once, so it walks
    /// in 116 (Q422).</summary>
    private static void Deciding(SimulationContext context, CreatureState creature)
    {
        GameDatabase database = context.Database;
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        if (EatingRules.IsHungry(database, definition, creature)
            && context.Tick.Value >= creature.LastFoodAttemptTick + EatingRules.RetryTicks)
        {
            creature.LastFoodAttemptTick = context.Tick.Value;
            StateShadow.Move(context, SystemName, creature, PrisonRules.SeekingFoodState);
            return;
        }

        WorldState world = context.World;
        // The neighbours are those of the room it holds a place in (+0x3B9, 0x004732F1), wherever it stands.
        RoomInstance? prison = creature.HeldPlace.IsHeld
            ? RoomIndex.RoomAt(world, context.Database, creature.HeldPlace.TileIndex)
            : PrisonUnder(context, creature);
        if (prison is not null)
        {
            int step = CombatPitRules.NeighbourStep(context, prison, creature);
            if (step >= 0 && prison.IsInterior(step)
                && context.Navigation.TryRoute(creature, new TilePos(step % world.Width, step / world.Width), Navigation.MoveOptions.Loose))
            {
                CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, PrisonRules.InTheCellState);
                context.Emit(SystemName, "prisoner_stepped",
                    $"creature={creature.Id} player={creature.OwnerPlayerId} from=({creature.Tile.X},{creature.Tile.Y}) " +
                    $"to=({step % world.Width},{step / world.Width})");
            }
        }

        StateShadow.Move(context, SystemName, creature, PrisonRules.InTheCellState);
    }

    /// <summary>116 (<c>0x00473350</c>): once no action runs, a hundred is drawn, walking or not. Below 10, with an Angry
    /// clip, action 41 for two to four cycles; else below 20, back to 115.</summary>
    private static void InTheCell(SimulationContext context, CreatureState creature)
    {
        if (CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        int roll = context.Rng.NextInt(100);
        if (PrisonRules.HasAngryFlourish(definition) && roll < PrisonRules.FlourishPercent)
        {
            int variant = 2 + context.Rng.NextInt(3);
            // The install 0x004B37D0 (0x0049684E) zeroes both phases first, so the sound gate at 0x00496865 always
            // passes here; ours installs no clip, so it is not asked.
            CreatureActionSounds.Begin(context, SystemName, creature, PrisonRules.FlourishAction);
            creature.ActionUntilTick = context.Tick.Value + PrisonRules.FlourishTicks(definition, variant) + 1;
            context.Emit(SystemName, "prisoner_flourish",
                $"creature={creature.Id} player={creature.OwnerPlayerId} variant={variant} until={creature.ActionUntilTick}");
        }
        else if (roll < PrisonRules.WanderPercentPerTick)
        {
            StateShadow.Move(context, SystemName, creature, PrisonRules.DecidingState);
        }
    }

    /// <summary>117 (<c>0x00473550</c>): a walk to the nearest food in the Prison, resuming in 118, and the bird is scared
    /// still; none, a quarter of the tabled anger and 0x40 to the jailer. Off a Prison, with no food or no way, 116.</summary>
    private static void SeekingFood(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        if (PrisonUnder(context, creature) is not { } prison)
        {
            StateShadow.Move(context, SystemName, creature, PrisonRules.InTheCellState);
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (EatingRules.NearestFoodIn(world, context.Database, prison, creature.PosX, creature.PosY) is not { } food)
        {
            int anger = PrisonRules.AngerPerFailedFoodSearch(definition);
            CreatureAngerRules.Apply(world, definition, creature, AngerBucket.Hunger, anger, AngerComplaint.NoFood);
            context.Emit(SystemName, "prisoner_no_food",
                $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} " +
                $"at=({creature.Tile.X},{creature.Tile.Y}) need={creature.HungerNeed} anger=+{anger} total={creature.Anger.Hunger}");
            world.Messages.Post(world, prison.OwnerPlayerId, PlayerMessageKind.PrisonerHungry, creature.Id, 0);   // 0x00473711
            StateShadow.Move(context, SystemName, creature, PrisonRules.InTheCellState);
            return;
        }

        if (!context.Navigation.TryRouteTo(creature, food.PosX, food.PosY, Navigation.MoveOptions.Loose))
        {
            StateShadow.Move(context, SystemName, creature, PrisonRules.InTheCellState);
            return;
        }

        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, PrisonRules.EatingState);
        // 0x004736B0, 0x004736B9: the scared mark and process 8, as the Hatchery's eater makes them (Q1295).
        if (EatingRules.IsEdibleChicken(food))
        {
            food.ChickenScared = true;
            ChickenMovementRules.SetProcess(food, ChickenProcess.Reaction);
        }

        // 0x004736BE clears the whole of +0xAB, the byte the Prison hook counts down in (0x0047B7C5): the drain bites on
        // its next run. Built as it is.
        creature.HookCountdown = 0;
        context.Emit(SystemName, "prisoner_food_chosen",
            $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} object={food.Id} " +
            $"at=({food.PosX >> 12},{food.PosY >> 12}) steps={creature.Body.PathTotalCount}");
    }

    /// <summary>118 (<c>0x00473750</c>): food on its own tile is eaten and pays the whole HungerFill; still owing, or with
    /// nothing there, 117; filled, action 26 and 119.</summary>
    private static void Eating(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        if (EatingRules.FoodOn(world, context.Database, creature.Tile) is not { } food)
        {
            context.Emit(SystemName, "prisoner_food_lost", $"creature={creature.Id} player={creature.OwnerPlayerId}");
            StateShadow.Move(context, SystemName, creature, PrisonRules.SeekingFoodState);
            return;
        }

        // Before it eats, 118 wipes the hunger grievance (0x00486F80(1)).
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        CreatureAngerRules.Forget(world, definition, creature, AngerBucket.Hunger);
        int before = creature.Health;
        int gained = EatingRules.EatInPrison(context.Database, definition, creature, context.Tick.Value);
        // DK2 zeroes the food's health (0x00473860, vtable +0x20) and the food's own update, later this turn, removes it.
        world.RemoveObject(food.Id);
        context.Emit(SystemName, "prisoner_ate",
            $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} object={food.Id} " +
            $"at=({creature.Tile.X},{creature.Tile.Y}) health={before}->{creature.Health} gained={gained} need={creature.HungerNeed}");
        if (EatingRules.StillOwesFood(creature))
        {
            StateShadow.Move(context, SystemName, creature, PrisonRules.SeekingFoodState);
            return;
        }

        creature.ActionUntilTick = context.Tick.Value;
        if (AnimationTimingRules.ResolvesPresent(definition, 13))
        {
            CreatureAnimationTiming animation = definition.ArtSlot(AnimationTimingRules.ResolveArtSlot(definition, 13));
            creature.ActionUntilTick += AnimationTimingRules.FirstCycleHoldTicks(animation);
        }

        StateShadow.Move(context, SystemName, creature, PrisonRules.AfterEatingState);
    }

    private static RoomInstance? PrisonUnder(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        return world.Contains(creature.Tile)
            && RoomIndex.RoomAt(world, context.Database, (creature.Tile.Y * world.Width) + creature.Tile.X) is { } room
            && room.Definition.TypeId == RoomTypeId.Prison ? room : null;
    }
}
