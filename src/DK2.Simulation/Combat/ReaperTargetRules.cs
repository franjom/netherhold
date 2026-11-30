// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.Simulation.Combat;

/// <summary>The Reaper's forced creature or Arch Pillar selection, 0x0045E1B0.</summary>
public static class ReaperTargetRules
{
    /// <summary>Both route tests push 2 (0x0045E1B0): through the Reaper's own locked doors.</summary>
    private const MoveOptions ForcedTargetRoute = MoveOptions.PassOwnLockedDoors;

    public static bool TryForceTarget(SimulationContext context, CreatureState reaper, bool includeHeart)
    {
        WorldState world = context.World;
        CreatureDef definition = context.Database.CreatureById(reaper.CreatureTypeId);
        if ((definition.Flags & CreatureFlags.IsHorny) == 0) { return false; }
        CreatureState? chosen = null;
        int best = int.MaxValue;
        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (world.AreAllied(player, reaper.OwnerPlayerId)) { continue; }
            foreach (CreatureState candidate in world.CreatureOwnershipOrder)
            {
                if (candidate.OwnerPlayerId != player || candidate.Id == reaper.Id || !CombatRules.IsAttackable(candidate)) { continue; }
                int distance = CombatRules.DistanceSquared(reaper.PosX, reaper.PosY, candidate.PosX, candidate.PosY);
                if (distance >= best || !Reach(candidate.PosX, candidate.PosY)) { continue; }
                best = distance;
                chosen = candidate;
            }
        }
        if (chosen is not null)
        {
            CombatPitRules.ForceTarget(world, reaper, chosen.Id, FightTargetKind.Creature);
            return true;
        }
        if (!includeHeart) { return false; }
        uint bestPillar = uint.MaxValue;
        HeartPillarId? selected = null;
        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (world.AreAllied(player, reaper.OwnerPlayerId) || world.Player(player).HeartRuined) { continue; }
            foreach (RoomInstance room in RoomLists.Of(world, context.Database, player))
            {
                if (room.Definition.TypeId != RoomTypeId.DungeonHeart) { continue; }
                HeartPillarTarget[] pillars = HeartPillarRules.In(world, room);
                for (int i = pillars.Length - 1; i >= 0; i--)
                {
                    HeartPillarTarget pillar = pillars[i];
                    uint key = PillarKey(reaper.Tile, pillar.Tile);
                    if (key >= bestPillar || !Reach(pillar.X.Raw, pillar.Y.Raw)) { continue; }
                    bestPillar = key;
                    selected = HeartPillarId.For(world, pillar);
                }
            }
        }
        if (selected is not { } id) { return false; }
        CombatPitRules.ForceTarget(world, reaper, id.Value, FightTargetKind.Heart);
        return true;

        bool Reach(int x, int y)
        {
            return CombatTargetRules.CanRouteTo(context.Navigation, reaper, definition, x, y, ForcedTargetRoute);
        }
    }

    /// <summary>DK2-049: 0x0045E391 squares only the horizontal tile delta. Negative sums wrap
    /// into the unsigned ranking key; DK2 compares against an initial uint.MaxValue.</summary>
    private static uint PillarKey(TilePos from, TilePos to)
    {
        int dx = to.X - from.X;
        int dy = to.Y - from.Y;
        return unchecked((uint)((dx * dx) + (2 * dy)));
    }
}
