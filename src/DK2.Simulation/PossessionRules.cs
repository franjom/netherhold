// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation;

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-possession.md")]
public static partial class PossessionRules
{
    public const byte SpellId = 2;
    public const byte ProcessType = 26;

    public static void ApplySpeedModifier(GameDatabase database, CreatureState creature)
    {
        if (!creature.Possessed && !creature.InfluencedByPossessed)
        {
            return;
        }

        const uint limit = Systems.CreatureMovementSystem.MaxSpeedPerTick;
        // The original's preceding setters already clamp before the entity-speed getter.
        uint speed = Math.Min(unchecked((uint)(creature.Body.MaxSpeed >> 4)), limit);
        uint product = unchecked(speed * (uint)(100 + database.FirstPersonStat(CreatureStatId.Speed)));
        uint scaled = product / (creature.Possessed ? 100U : 200U);
        creature.Body.MaxSpeed = (int)Math.Min(scaled, limit) << 4;
    }

    public static void Strike(SimulationContext context, CreatureState target)
    {
        ref PlayerState player = ref context.World.Player(target.OwnerPlayerId);
        if (player.Possesses || JackInTheBoxRules.IsJack(target)
            || target.Possessed)
        {
            return;
        }

        target.Possessed = true;
        target.FollowerCount = 0;   // the possession setter 0x0048DEA0, both ways
        target.NextPossessionInfluenceTick = new GameTick(0);
        player.PossessedCreatureId = target.Id;
    }

    /// <summary>The spell's shot on the keeper's own Chicken (<c>0x004AEEA0</c>, <c>0x004AF000</c>): the bird is the
    /// possessed thing and keeps its own will. Its owner already possessing something is left alone.</summary>
    internal static void StrikeObject(SimulationContext context, ObjectState target)
    {
        ref PlayerState player = ref context.World.Player(target.OwnerPlayerId);
        if (player.Possesses || target.ObjectTypeId != HatcheryRules.ChickenObjectId)
        {
            return;
        }

        player.PossessedObjectId = target.Id;
    }

    /// <summary>Creature trigger action 21 (<c>0x0049ADCF</c>-<c>0x0049AE8D</c>): the creature is possessed by its owner, with
    /// none of the spell's other tests. A creature the owner possesses already is let go as <c>0x004BE090</c> does: its
    /// disguise and modes end (<c>0x0048EE70</c>) and it drops what it holds, but it keeps its own possessed bit. The view
    /// follows the owner's pointer, as DK2's bridge commands 11 and 12 both ask for the first-person mode.</summary>
    internal static void EnterByTrigger(WorldState world, CreatureState target)
    {
        if (target.Possessed || !world.HasPlayer(target.OwnerPlayerId))
        {
            return;
        }

        target.Possessed = true;
        target.FollowerCount = 0;
        target.NextPossessionInfluenceTick = new GameTick(0);
        ref PlayerState player = ref world.Player(target.OwnerPlayerId);
        if (world.CreatureById(player.PossessedCreatureId) is { } old && CreatureStateMachine.HasState(old))
        {
            EndModes(old);
            ObjectCarryRules.DropWhatever(world, old);
            CarryRules.DropWhatever(world, old);
        }

        player.PossessedObjectId = 0;
        player.PossessedCreatureId = target.Id;
    }

    /// <summary><c>0x0048EE70</c>: the disguise, SniperMode, Creeping, the flight form and the prayer end.</summary>
    private static void EndModes(CreatureState creature)
    {
        creature.SneakingAs = 0;
        creature.SniperMode = false;
        creature.PossessionFlightForm = false;
        creature.PossessionPraying = false;
        creature.Creeping = false;
    }

    public static void Leave(SimulationContext context, ref PlayerState player)
    {
        CreatureState? target = context.World.CreatureById(player.PossessedCreatureId);
        if (target is not null && CreatureStateMachine.HasState(target))
        {
            // Action 21 frees the hypnotised creature first (0x005145D9); 0x0048EE70 then ends the
            // disguise, SniperMode and Creeping.
            if (target.HypnotisedCreatureId != 0)
            {
                ReleaseHypnotised(context, target);
            }

            EndModes(target);
            target.ClaimActionTile = -1;
            target.Possessed = false;
            target.FollowerCount = 0;
            if (!HandRules.IsHeld(target))
            {
                CreatureStateMachine.TrySetState(context.Hooks, target, CreatureStateMachine.Idle, context.Tick.Value);
            }

            foreach (CreatureState other in context.World.Creatures)
            {
                if (other.OwnerPlayerId == target.OwnerPlayerId)
                {
                    other.InfluencedByPossessed = false;
                }
            }

            target.NextPossessionInfluenceTick = new GameTick(0);
            if (target.FrozenTicks != 0)
            {
                target.SwingInProgress = false;
                target.ActionUntilTick = 0;
                target.Tunnel.Digging = false;
                if (!HandRules.IsHeld(target))
                {
                    CreatureStateMachine.TrySetState(context.Hooks, target, CombatStates.Frozen, context.Tick.Value);
                }
            }
            CarryRules.DropWhatever(context.World, target);
            ObjectCarryRules.DropWhatever(context.World, target);
        }
        player.PossessedCreatureId = 0;
        // 0x0051466E-0x00514690: a Chicken let go starts its process again (0x0049D080, 0x0049EF60).
        if (context.World.ObjectById(player.PossessedObjectId) is { } bird)
        {
            ChickenMovementRules.SetProcess(bird, ChickenProcess.None);
        }

        player.PossessedObjectId = 0;
    }

    /// <summary>In the possessed creature's own update, after its move and its trigger walk
    /// (<c>0x0048A78E</c>-<c>0x0048A7C1</c>): creatures updated before it have read last turn's bit
    /// (<c>0x0048991D</c>), those after it read this one.</summary>
    internal static void RefreshInfluence(SimulationContext context, CreatureState possessed)
    {
        if (!possessed.Possessed || unchecked((uint)context.Tick.Value)
            <= unchecked((uint)possessed.NextPossessionInfluenceTick.Value))
        {
            return;
        }

        context.Navigation.Refresh();
        var sight = new Combat.WorldSight(context.Navigation, context.World, context.Database);
        foreach (CreatureState other in context.World.Creatures)
        {
            if (other == possessed || other.OwnerPlayerId != possessed.OwnerPlayerId)
            {
                continue;
            }

            other.InfluencedByPossessed = LineOfSight.Clear(sight, possessed.PosX, possessed.PosY, other.PosX, other.PosY);
        }
        // The creature update adds twenty turns after a strict unsigned deadline test.
        possessed.NextPossessionInfluenceTick = new GameTick(unchecked((uint)context.Tick.Value + 20U));
    }
}
