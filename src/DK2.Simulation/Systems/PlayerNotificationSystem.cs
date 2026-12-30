// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Each keeper's notifications (<c>0x004B9740</c>), called by its frame after its triggers and before its
/// mana (<c>0x004B9F19</c>, then <c>0x004BB586</c>). The neutral player's and the heroes' run at their own place, in
/// <see cref="NeutralAmbientEffectSystem"/>. DK2 finishes one keeper's frame before the next one's; ours runs this for
/// every keeper before any keeper's mana, as every system of the player frame does.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004B9740.md")]
public sealed class PlayerNotificationSystem : ISimulationSystem
{
    /// <summary>The Mana a Reaper's keeper is warned below (<c>0x004B9BFE</c>), after the imps and traps are paid for.</summary>
    private const int ReaperManaFloor = 25_000;

    private const int AvailableState = 3;

    /// <summary>Fewer creatures than this, workers aside, at the fiftieth minute earns remark 1 (<c>0x004B9D81</c>).</summary>
    private const int FewCreatures = 5;

    public string Name
    {
        get
        {
            return "PlayerNotifications";
        }
    }

    public void Execute(SimulationContext context)
    {
        IReadOnlyList<PlayerId> order = context.World.ActivePlayerOrder;
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i].Value >= PlayerIds.FirstKeeper)
            {
                Notify(context, order[i]);
            }
        }
    }

    /// <summary>One player's pass, behind world option bit 2 (<c>0x004B974C</c>) and a playing player
    /// (<c>0x004B9759</c>). There is no test for a keeper, a human or the local player, so the draws are made for the
    /// neutral player and the heroes too, whether or not the message is then taken. The countdown that opens it is
    /// <see cref="TimeLimitCountdown"/>, which touches no state.</summary>
    internal static void Notify(SimulationContext context, PlayerId id)
    {
        WorldState world = context.World;
        if (!world.Triggers.TimerSpeechEnabled || !world.HasPlayer(id) || world.Player(id).Status != PlayerStatus.Playing)
        {
            return;
        }

        ReaperReadinessVoice.Announce(context, id);
        WarnOfReaperMana(context, id);

        long turn = world.CurrentTick.Value + 1;
        if (turn == Seconds(300)
            && world.Availability(id, AvailabilityKind.Spell, ReaperRules.OneShotSpellId) == AvailableState)
        {
            Post(world, id, PlayerMessageKind.OneShotReaperReady, 0);
        }

        if (turn == Seconds(7200))
        {
            Post(world, id, PlayerMessageKind.MentorRemark, 26);
        }

        if (turn == Seconds(3000) && CreaturesBesideWorkers(context, id) < FewCreatures)
        {
            Post(world, id, PlayerMessageKind.MentorRemark, 1);
        }

        if (turn % Seconds(2400) == 0)
        {
            Post(world, id, PlayerMessageKind.MentorRemark, context.Rng.NextInt(13) + 12);   // 0x004B9DD4
        }

        if (turn % Seconds(1500) == 0 && !AnyDiscontentOrDying(context, id))
        {
            Post(world, id, PlayerMessageKind.ContentRemark, context.Rng.NextInt(8) + 1);   // 0x004B9E7C
        }
    }

    private static int Seconds(int seconds)
    {
        return SimulationTiming.TicksFromSeconds(seconds);
    }

    private static void Post(WorldState world, PlayerId id, PlayerMessageKind kind, int variant)
    {
        world.Messages.Post(world, id.Value, kind, variant, 0);
    }

    /// <summary>0x004B9BD9-0x004B9C6B: once per player, while a creature of the Reaper's kind is its own.</summary>
    private static void WarnOfReaperMana(SimulationContext context, PlayerId id)
    {
        WorldState world = context.World;
        ref PlayerState player = ref world.Player(id);
        if (player.ReaperManaWarned || ReaperRules.OwnedReaper(world, context.Database, player) is null)
        {
            return;
        }

        int index = 0;
        while (world.PlayerAtIndex(index).PlayerId != id)
        {
            index++;
        }

        if (player.Mana - ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex(world, context.Database)[index] >= ReaperManaFloor)
        {
            return;
        }

        player.ReaperManaWarned = true;
        Post(world, id, PlayerMessageKind.ReaperManaLow, 0);
    }

    /// <summary>0x004B9D4D-0x004B9D7F: the player's creatures whose type is not a worker.</summary>
    private static int CreaturesBesideWorkers(SimulationContext context, PlayerId id)
    {
        int count = 0;
        EntityList<CreatureState> creatures = context.World.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            if (creature.OwnerPlayerId == id && !CreatureDeathRules.IsCorpse(creature)
                && (context.Database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsWorker) == 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>0x004B9E1F-0x004B9E5F: one of the player's creatures is unhappy or angry (<c>+0x28A</c>) or dying
    /// (<c>+0x3E6</c> bit <c>0x200000</c>). A player with no creature has none, so its draw is made.</summary>
    private static bool AnyDiscontentOrDying(SimulationContext context, PlayerId id)
    {
        EntityList<CreatureState> creatures = context.World.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            if (creature.OwnerPlayerId != id || CreatureDeathRules.IsCorpse(creature))
            {
                continue;
            }

            CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
            if (CreatureAngerRules.MoodOf(definition, creature) != CreatureMood.Content
                || CreatureDeathRules.HasDyingBit(context.World, context.Database, definition, creature))
            {
                return true;
            }
        }

        return false;
    }
}
