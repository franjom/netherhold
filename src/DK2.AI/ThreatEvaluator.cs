// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.AI;

/// <summary>Arithmetic and selection shared by the keeper's two threat readers.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/computer-keeper-threat.md")]
public static class ThreatEvaluator
{
    /// <summary>Projects the captured states currently represented by the simulation.
    /// Corpse records stand in for a different original thing type; this projection excludes held and carried creatures.</summary>
    public static IReadOnlyList<KeeperThreatSource> Sources(KeeperView view)
    {
        var sources = new List<KeeperThreatSource>();
        foreach (KeeperCreatureView creature in view.Creatures)
        {
            if (creature.Activity == CreatureActivity.Dead)
            {
                continue;
            }

            int layer = creature.InHand || creature.CarriedByCreatureId >= 0 ? 2 : 0;
            ushort basis = view.Database.CreatureById(creature.CreatureTypeId).Threat;
            short percent = unchecked((short)view.Database.StatPercent(CreatureStatId.Threat, creature.Level));
            sources.Add(new KeeperThreatSource(creature.OwnerPlayerId, creature.PosX, creature.PosY,
                CreatureThreat(basis, (byte)creature.Level, percent), layer));
        }
        foreach (KeeperTrapView trap in view.Traps)
        {
            sources.Add(new KeeperThreatSource(trap.OwnerPlayerId,
                CreatureState.CentreOf(trap.X), CreatureState.CentreOf(trap.Y),
                trap.Threat, 0, true, trap.TrapTypeId));
        }

        return sources.AsReadOnly();
    }

    public static int CreatureThreat(ushort baseThreat, byte level, short levelPercent)
    {
        return level == 1 ? baseThreat : baseThreat * levelPercent / 100;
    }

    /// <summary>Raw 12-bit fixed point; preserves the original's overflowing radius square.</summary>
    public static bool WithinRadius(int x, int y, int centreX, int centreY, int radius)
    {
        long dx = (long)x - centreX, dy = (long)y - centreY;
        uint distance = unchecked((uint)(dx * dx >> 12) + (uint)(dy * dy >> 12));
        uint limit = unchecked((uint)((radius * radius) >> 12));
        return distance < limit;
    }

    public static int LocalStrength(IEnumerable<KeeperThreatSource> sources,
        PlayerId playerId, int centreX, int centreY, int radius, bool includeTraps)
    {
        int sum = 0;
        foreach (KeeperThreatSource source in sources)
        {
            if (source.OwnerPlayerId != playerId || source.MapLayer == 2)
            {
                continue;
            }

            if (source.IsTrap && (!includeTraps || source.TrapTypeId == 2))
            {
                continue;
            }

            if (!WithinRadius(source.X, source.Y, centreX, centreY, radius))
            {
                continue;
            }

            sum = unchecked(sum + source.Threat);
        }
        return sum;
    }

    public static KeeperThreatAssessment Assess(IReadOnlyList<KeeperThreatSource> sources,
        IEnumerable<PlayerId> playerOrder, Func<PlayerId, bool> allied, TilePos target,
        bool roomMessage, bool trapsStartFights)
    {
        int enemy = 0, friendly = 0;
        byte? attacker = null;
        int x = target.X * Fp32.One + Fp32.One / 2;
        int y = target.Y * Fp32.One + Fp32.One / 2;
        foreach (PlayerId player in playerOrder)
        {
            bool friend = allied(player.Value);
            int radius = roomMessage ? 5 : friend ? 4 : 10;
            int strength = LocalStrength(sources, player, x, y, radius * Fp32.One,
                !roomMessage && trapsStartFights);
            if (friend)
            {
                friendly = unchecked(friendly + strength);
            }
            else
            {
                enemy = unchecked(enemy + strength);
                if (strength != 0)
                {
                    attacker = player.Value;
                }
            }
        }
        return new KeeperThreatAssessment(enemy, friendly, attacker);
    }

    public static KeeperThreatAssessment Assess(KeeperView view, TilePos target,
        bool roomMessage, bool trapsStartFights)
    {
        return Assess(Sources(view), view.PlayerOrder, view.AreAllied, target, roomMessage, trapsStartFights);
    }

    /// <summary>The caller supplies the audited ownership, bounds and navigation predicate.</summary>
    public static TilePos? DropSite(TilePos target, bool roomMessage, Func<TilePos, bool> eligible)
    {
        int bestScore = 0x19000;
        TilePos? best = null;
        for (int y = target.Y - 5; y <= target.Y + 5; y++)
        {
            for (int x = target.X - 5; x <= target.X + 5; x++)
        {
            int dx = target.X - x, dy = target.Y - y;
            int score = unchecked(dx * dx + (roomMessage ? y * target.Y * dy : dy * dy));
            var tile = new TilePos(x, y);
            if (score >= bestScore || !eligible(tile))
                {
                    continue;
                }

                best = tile;
            bestScore = score;
        }
        }
        // The original checks the chosen coordinates after the search, not each candidate.
        return best is TilePos p && p.X != 0 && p.Y != 0 ? best : null;
    }

    /// <summary>Null cancels a reservation; zero is a real reinforcement event.</summary>
    public static KeeperThreatResponse? Response(TilePos target, TilePos? dropSite,
        int enemyStrength, int allyStrength, ushort superiorityPercent,
        bool removeIfCannotReinforce, bool roomMessage)
    {
        int deficit = unchecked(superiorityPercent * enemyStrength) / 100 - allyStrength;
        TilePos position = dropSite ?? target;
        if (dropSite.HasValue && deficit >= 0)
        {
            return new KeeperThreatResponse(unchecked((short)deficit), position);
        }

        if (!dropSite.HasValue && removeIfCannotReinforce && allyStrength >= 0 && deficit > 0)
        {
            return new KeeperThreatResponse(unchecked((short)-allyStrength), position);
        }

        return roomMessage ? new KeeperThreatResponse(0, position) : null;
    }
}

/// <summary>Copied threat inputs; map layer 2 means off-map, not low health.</summary>
public readonly record struct KeeperThreatSource(
    byte OwnerPlayerId, int X, int Y, int Threat, int MapLayer,
    bool IsTrap = false, byte TrapTypeId = 0);

public readonly record struct KeeperThreatResponse(short RemainingThreat, TilePos Position);

public readonly record struct KeeperThreatAssessment(int Enemy, int Allied, byte? AttackingPlayer);
