// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

public static partial class ReaperRules
{
    public const int IdleState = 238;
    public const int ChickenChooserState = 239;
    public const int ChickenEncounterState = 240;
    private const byte ChickenActionArtSlot = 25;
    private const int ChickenSearchRadius = 4;
    private static readonly TilePos[] SearchDirections = [new TilePos(0, -1), new TilePos(1, 0), new TilePos(0, 1), new TilePos(-1, 0)];

    private static void BeginChickenEncounter(SimulationContext context, CreatureState reaper, ObjectState chicken)
    {
        ushort effect = context.Database.ObjectById(chicken.ObjectTypeId)?.ReaperEncounterEffectId ?? 0;
        if (effect != 0)
        {
            context.RequestEffect("reaper", new ViewEffectRequest(new EffectId(effect), new PlayerId(chicken.OwnerPlayerId),
                ThingSoundRules.PointOf(context, chicken), new Dk2Angle((ushort)chicken.Heading)));
        }
        if (context.Rng.NextInt(3) != 0)
        {
            return;
        }
        CreatureStateMachine.EndAction(reaper);
        ActionAnimationClock.BeginCounted(reaper, context.Database.CreatureById(reaper.CreatureTypeId), ChickenActionArtSlot, ActionAnimationClock.SinglePlay, context.Rng);
        reaper.IdleAction = IdleActionId.ReaperChicken;
        reaper.ReaperChickenActionTargetId = chicken.Id;
        reaper.ReaperChickenActionStart = unchecked((uint)context.Tick.Value);
        reaper.ActionHandlerDone = false;
        context.IdleActionsPolledThisTick.Add(reaper);
        CreatureActionSounds.Begin(context, "reaper", reaper, (int)IdleActionId.ReaperChicken);
    }

    /// <summary>The idle handlers 0x004748E0, 0x00474960 and 0x00474AF0.</summary>
    internal static bool RunIdle(SimulationContext context, CreatureState reaper)
    {
        if (StateShadow.IsTravelling(reaper) && reaper.UtilityNewState is IdleState or ChickenEncounterState)
        {
            // State 6's arrival (0x00470C80): at progress 1.0 it stops the body, then enters the resume state.
            if (Steering.FollowPathRules.Progress(reaper.Body) == Steering.Fixed16.One)
            {
                reaper.StopMoving();
                StateShadow.Arrive(context, "reaper", reaper);
            }
            return true;
        }
        if (reaper.Dk2StateId is < IdleState or > ChickenEncounterState)
        {
            return false;
        }
        if (context.UpdateStartStateId == GreetingState && reaper.Dk2StateId == IdleState)
        {
            return true;
        }

        uint age = ++reaper.ReaperStateAgeTicks;
        if (reaper.Dk2StateId == IdleState)
        {
            reaper.ReaperCanAcquireFight = reaper.ReaperIsAttackable = true;
            if (!CreatureCurrentAction.IsRunning(reaper, context.Tick))
            {
                if (context.Rng.NextInt(3) == 0)
                {
                    EnterIdle(context, reaper, ChickenChooserState);
                }
                else if (!Combat.ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true))
                {
                    Depart(context, reaper);
                }
            }
        }
        else if (reaper.Dk2StateId == ChickenChooserState)
        {
            context.Navigation.Refresh();
            if (context.Rng.NextInt(2) != 0 && NearbyChicken(context, reaper, ChickenSearchRadius) is { } chicken
                && RouteIdle(context, reaper, chicken.PosX, chicken.PosY, ChickenEncounterState))
            {
                chicken.ChickenScared = true;
                ChickenMovementRules.SetProcess(chicken, ChickenProcess.Reaction);
                return true;
            }

            int x = reaper.PosX, y = reaper.PosY;
            for (int radius = context.Rng.NextInt(4) + 4; radius > 0; radius--)
            {
                if (ImpTaskSystem.Destination(context, reaper, radius) is { } point)
                {
                    x = CreatureState.CentreOf(point.X);
                    y = CreatureState.CentreOf(point.Y);
                    break;
                }
            }
            // A random one of the destination tile's sub-tile points (0x00698EC8), not its exact position.
            TilePos destination = CreatureState.TileOf(x, y);
            (int ox, int oy) = HeroJobRules.RandomSubTile(context);
            if (!RouteIdle(context, reaper, (destination.X * Fp32.One) + ox, (destination.Y * Fp32.One) + oy, IdleState))
            {
                EnterIdle(context, reaper, IdleState);
            }
        }
        else
        {
            ObjectState? chicken = FirstChicken(Chickens(context.World), context.World.TileIndex(reaper.Tile));
            if (age == 1)
            {
                if (chicken is null)
                {
                    EnterIdle(context, reaper, IdleState);
                }
                else
                {
                    FpPosition3 at = ThingSoundRules.PointOf(context, chicken);
                    ThingSoundRules.Request(context, "reaper", SoundSourceId.Of(new CreatureId(reaper.Id)),
                        context.Database.CreatureById(reaper.CreatureTypeId).SoundCategory, ThingSoundEvent.ReaperChickenEncounter, at);
                    ThingSoundRules.Request(context, "reaper", chicken, ThingSoundEvent.ChickenReaperEncounter, at);
                }
            }
            else if (!CreatureCurrentAction.IsRunning(reaper, context.Tick))
            {
                if (chicken is null)
                {
                    EnterIdle(context, reaper, context.Rng.NextInt(3) == 0 ? IdleState : ChickenChooserState);
                }
                else
                {
                    BeginChickenEncounter(context, reaper, chicken);
                }
            }
        }
        return true;
    }

    private static void EnterIdle(SimulationContext context, CreatureState reaper, int state)
    {
        if (CreatureStateMachine.TrySetState(context.Hooks, reaper, state, context.Tick.Value))
        {
            reaper.ReaperStateAgeTicks = 0;
        }
    }

    /// <summary>0x00471890 with options 0: no tunnelling fallback.</summary>
    private static bool RouteIdle(SimulationContext context, CreatureState reaper, int x, int y, int resume)
    {
        TilePos tile = CreatureState.TileOf(x, y);
        return TunnelRules.RouteOrTunnel(context, "reaper", reaper, x, y, StateShadow.TravelToPoint, resume,
            Navigation.MoveOptions.Plain, tile.X, tile.Y);
    }

    /// <summary>Every chicken in the world, gathered once per search so the per-tile lookups walk only them.</summary>
    private static List<ObjectState> Chickens(WorldState world)
    {
        List<ObjectState> chickens = s_chickens ??= [];
        chickens.Clear();
        foreach (ObjectState candidate in world.Objects)
        {
            if (candidate.ObjectTypeId == HatcheryRules.ChickenObjectId)
            {
                chickens.Add(candidate);
            }
        }
        return chickens;
    }

    /// <summary>The chicken at the head of a tile's thing chain: the latest one linked there.</summary>
    private static ObjectState? FirstChicken(List<ObjectState> chickens, int tile)
    {
        ObjectState? first = null;
        foreach (ObjectState candidate in chickens)
        {
            if (candidate.TileLink.TileIndex == tile && (first is null || candidate.TileLink.Order > first.TileLink.Order))
            {
                first = candidate;
            }
        }
        return first;
    }

    // Per thread, as the route queries' scratch: two worlds can tick at once.
    [ThreadStatic] private static List<ObjectState>? s_chickens;

    private static ObjectState? NearbyChicken(SimulationContext context, CreatureState reaper, int radius)
    {
        WorldState world = context.World;
        List<ObjectState> chickens = Chickens(world);
        if (chickens.Count == 0)
        {
            return null;
        }
        TilePos at = reaper.Tile;
        int direction = 0;
        for (int segment = 1; segment < 4 * radius; segment++)
        {
            for (int step = 0; step < segment / 2; step++)
            {
                at = new TilePos(at.X + SearchDirections[direction].X, at.Y + SearchDirections[direction].Y);
                if (world.Contains(at) && !NavBytes.IsSolid(context.Navigation.NavByte(at.X, at.Y))
                    && FirstChicken(chickens, world.TileIndex(at)) is { } chicken
                    && chicken.PosZ <= FloorHeightRules.RelativeAt(world, context.Database, chicken.PosX, chicken.PosY))
                {
                    return chicken;
                }
            }
            direction = (direction + 1) % SearchDirections.Length;
        }
        return null;
    }
}
