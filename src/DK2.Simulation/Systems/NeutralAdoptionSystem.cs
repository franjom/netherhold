// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation.Systems;

/// <summary>The neutral player's branch of the state dispatcher (<c>0x00477113</c>), where a keeper's
/// creature runs the needs routine: <c>0x004790A0</c>. After game turn 4, a neutral creature that no
/// keeper holds (<c>+0x3CB</c> zero) takes the first creature in the creature list, newest first, owned
/// by neither the neutral nor the hero player, standing strictly inside a box of its sight range in
/// whole tiles and seen from there. It joins that creature's owner for good, its type is marked
/// introduced for the new owner, and it is set to state 1. Either way its state handler runs next; the
/// keeper's needs routine and mood choosers it skipped wait for the next turn. The owner change fires
/// creature trigger event 10, Claimed, as <c>0x0048D050</c> does for a neutral old owner
/// (<c>0x0048D0DA</c>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004790A0.md")]
public sealed class NeutralAdoptionSystem : ICreatureUpdateStep
{
    /// <summary>The adoption waits until the game turn is past this (<c>0x004790E2</c>).</summary>
    public const int FirstTurn = 4;

    private WorldSight? _sight;
    private WorldState? _sightWorld;

    public string Name
    {
        get
        {
            return "neutral adoption";
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void BeginTurn(SimulationContext context)
    {
        context.Navigation.Refresh();
        if (!ReferenceEquals(_sightWorld, context.World))
        {
            _sight = new WorldSight(context.Navigation, context.World, context.Database);
            _sightWorld = context.World;
        }
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        // DK2's turn is our tick plus one (ADR-0119).
        // A corpse is a dead body in DK2, another thing kind that never reaches the dispatcher.
        if (creature.OwnerPlayerId != PlayerIds.Neutral || context.Tick.Value + 1 <= FirstTurn
            || PrisonRules.HasKeeperBinding(creature) || CreatureDeathRules.IsCorpse(creature))
        {
            return;
        }

        if (_sight is null || !ReferenceEquals(_sightWorld, context.World))
        {
            BeginTurn(context);
        }

        CreatureState? seen = FirstSeenOwned(context, creature);
        if (seen is null)
        {
            return;
        }

        var owner = new PlayerId(seen.OwnerPlayerId);
        context.FireCreatureEvent(creature, CreatureTriggerEvent.Claimed);
        context.World.ChangeCreatureOwner(context.Database, creature, owner);
        context.NeutralAdoptedThisTick.Add(creature);
        PortalRules.MarkIntroduced(context.World, owner, creature.CreatureTypeId);
        CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle, context.Tick.Value);
    }

    /// <summary>The walk of list 0 (<c>[world+8]</c>, next <c>+8</c>): owner neither the creature's nor the
    /// hero player's, the tile strictly within the range on both axes, then <c>0x004512F0</c> from it to the
    /// creature with the scans' flags 0 and 1.</summary>
    private CreatureState? FirstSeenOwned(SimulationContext context, CreatureState creature)
    {
        int range = SightTiles(context.Database, creature);
        EntityList<CreatureState> creatures = context.World.Creatures;
        for (int i = creatures.Count - 1; i >= 0; i--)
        {
            CreatureState other = creatures[i];
            if (other.LinkWorld is null || CreatureDeathRules.IsCorpse(other)
                || other.OwnerPlayerId == creature.OwnerPlayerId || other.OwnerPlayerId == PlayerIds.Good)
            {
                continue;
            }

            TilePos at = CreatureState.TileOf(other.PosX, other.PosY), centre = CreatureState.TileOf(creature.PosX, creature.PosY);
            if (Math.Abs(at.X - centre.X) >= range || Math.Abs(at.Y - centre.Y) >= range)
            {
                continue;
            }

            if (LineOfSight.Clear(_sight!, other.PosX, other.PosY, creature.PosX, creature.PosY))
            {
                return other;
            }
        }
        return null;
    }

    /// <summary>Definition <c>+0x77B</c>: <see cref="CreatureDef.DistanceCanSee"/> rounded to whole tiles by
    /// the loader (<c>0x00492320</c>). The Imp's one-tile sight is the target scans' own special case
    /// (<c>0x0045B360</c>), not applied here.</summary>
    public static int SightTiles(GameDatabase database, CreatureState creature)
    {
        return (database.CreatureById(creature.CreatureTypeId).DistanceCanSee.Raw + 0x800) >> 12;
    }
}
