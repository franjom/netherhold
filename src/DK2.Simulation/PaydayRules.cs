// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Payday: what a creature is owed, when it falls due, and where it collects. DK2
/// credits the creature, then makes it walk to a treasury and lift the gold off the floor,
/// so payday can fail (docs/research/payday.md, ADR-0078).</summary>
public static class PaydayRules
{
    /// <summary>Payday interval: <c>PayDayFrequencySeconds</c>, 600 s — the owner's ten minutes,
    /// then the variable (Q9). Its global <c>0x006F25D1</c> is read in the clock (payday.md §2.1).</summary>
    public static int IntervalTicks(GameDatabase database)
    {
        return database[VariableTypeId.PayDayFrequencySeconds] * SimulationTiming.TicksPerSecond;
    }

    /// <summary>First payday: <c>TimeBeforeFirstPayDaySeconds</c>, also 600 s, so a keeper has ten
    /// minutes to dig a treasury. The payday initialiser is its global's only reader.</summary>
    public static int FirstPaydayTicks(GameDatabase database)
    {
        return database[VariableTypeId.TimeBeforeFirstPayDaySeconds] * SimulationTiming.TicksPerSecond;
    }

    /// <summary>The initialiser <c>0x004BE330</c>: a keeper's clock is armed once, when it gains
    /// its first non-worker creature, by construction (<c>0x0048795E</c>) or a change of owner
    /// (<c>0x0048D24E</c>). A keeper with only imps never has a payday (payday.md §2.1). Ours
    /// reads "armed" as a non-zero deadline where DK2 keeps <c>player+0x76</c> bit <c>0x200</c>.</summary>
    public static void ArmOnGain(WorldState world, GameDatabase database, CreatureState creature)
    {
        if (((database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
        {
            return;
        }

        if (!world.HasPlayer(creature.OwnerPlayerId))
        {
            return;
        }

        ref PlayerState player = ref world.Player(creature.OwnerPlayerId);
        if (player.NextPaydayTick.Value != 0)
        {
            return;
        }
        // Data without the variable (a test's) has no payday to arm.
        if (!database.Variables.TryGet(VariableTypeId.TimeBeforeFirstPayDaySeconds, out int seconds))
        {
            return;
        }

        player.NextPaydayTick = new GameTick(world.CurrentTick.Value + (seconds * SimulationTiming.TicksPerSecond));
        player.LastPaydayTick = world.CurrentTick;
    }

    /// <summary>The constructor's <c>GetPaid</c> (<c>0x0048750C</c>): a creature made with fewer
    /// than <c>PayDayCutOffTimeSeconds</c> turns left before its keeper's payday skips that one.
    /// The 120 is compared raw with turns, so the window is 30 s. The subtraction is unsigned, so a
    /// passed deadline never sets it, nor does an unarmed clock (zero) after turn 0. Ours leaves
    /// turn 0 out too: whether DK2 builds a level's creatures on turn 0 is unread (payday.md §2.1).</summary>
    public static bool TooCloseToPayday(WorldState world, GameDatabase database, PlayerId ownerPlayerId)
    {
        if (!world.HasPlayer(ownerPlayerId))
        {
            return false;
        }

        long deadline = world.Player(ownerPlayerId).NextPaydayTick.Value;
        if (deadline == 0)
        {
            return false;
        }

        if (!database.Variables.TryGet(VariableTypeId.PayDayCutOffTimeSeconds, out int cutOff))
        {
            return false;
        }

        long left = deadline - world.CurrentTick.Value;
        return left >= 0 && left < cutOff * SimulationTiming.OriginalTickPeriodTicks;
    }

    /// <summary>Times a creature walks to a treasury, finds nothing and retries before giving up:
    /// two. Hardcoded as <c>creature[0x474] &lt; 2</c>, reset by the payday clock — per payday, not per life.</summary>
    public const int MaxFailedAttempts = 2;

    /// <summary>State 187: finds a treasury with gold and walks to it in state 6, resuming in
    /// <see cref="ArrivingState"/> (<c>payday.md</c> §4.2).</summary>
    public const int FindTheMoneyState = 187;

    /// <summary>State 188: checks the keeper still owns a treasury or heart, then moves to
    /// <see cref="TakeItState"/> (§4.3).</summary>
    public const int ArrivingState = 188;

    /// <summary>State 189: takes the wage from the room underfoot, then returns failure, which
    /// is idle, unless the Drink job takes over (§4.4, Q421).</summary>
    public const int TakeItState = 189;

    /// <summary>The point a creature arriving for its wages turns toward in state 188
    /// (<c>0x004726F0</c>).
    /// <para>DK2 defect DK2-050, built as DK2 does it (ADR-0783). The state means to face the
    /// centre of the tile it stands on, as Imp state 28 does (<c>0x00466A58</c>), but it hands the
    /// tile-centre formula the creature's world position where a tile number belongs. The result is
    /// a point far off the map, so the creature faces a direction set by where on the map it
    /// stands, not the gold.</para></summary>
    public static (int X, int Y) ArrivalFacingPoint(CreatureState creature)
    {
        return (CreatureState.CentreOf(creature.PosX), CreatureState.CentreOf(creature.PosY));
    }

    /// <summary>What this creature is owed for one payday: its record's <c>Pay</c> scaled by the
    /// level table's <see cref="CreatureStatId.Pay"/> row, 105 % at L2 rising to 250 % at L10
    /// (Q119). An imp is unpaid by its own <c>pay=0</c>, not by a rule.</summary>
    public static int Wage(GameDatabase database, CreatureDef creature, int level)
    {
        return CreatureLevelRules.Scale(
            creature.Pay, CreatureLevelRules.Percent(database, CreatureStatId.Pay, level));
    }

    /// <summary>Whether this room can pay a creature: a <see cref="RoomTypeId.Treasury"/> or
    /// <see cref="RoomTypeId.DungeonHeart"/> of its own keeper (the original searches types 1 and
    /// 5), as 188 and 189 test the tile's room (<c>0x004539B0</c>). State 187's search also skips a
    /// ruined Heart (<c>+0x9A</c> bit 0, ADR-0677); it pays for the first treasury (ADR-0015).</summary>
    public static bool IsPayingRoomOf(RoomInstance room, PlayerId playerId)
    {
        return room.OwnerPlayerId == playerId
        && room.Definition.TypeId is RoomTypeId.Treasury or RoomTypeId.DungeonHeart;
    }

    /// <summary>Whether this creature is owed wages it has not collected — the test DK2 charges
    /// <c>AngerNoPay</c> on. The need-anger routine tests the outstanding wage and the level-scaled
    /// <c>Pay</c> against zero and nothing else: no treasury test, no "failed to collect" test (payday.md §6.1, ADR-0079).</summary>
    public static bool IsOwedWages(
        GameDatabase database, CreatureDef creature, CreatureState state)
    {
        return state.WageOwed > 0 && Wage(database, creature, state.Level) > 0;
    }

    /// <summary>How much gold this room holds across all its tiles. The original skips any room
    /// whose total is zero, so three empty treasuries and one full one send everybody to the full one.</summary>
    public static int GoldIn(WorldState world, RoomInstance room)
    {
        int total = 0;
        foreach (int index in room.TileIndices)
        {
            total += world.TileAtIndex(index).GoldHeld;
        }

        return total;
    }

    /// <summary>DK2's <c>0x004F4510</c>, shared by payday's 189 and the thief's 165: from
    /// <paramref name="start"/> round the room's tiles, one pile a tile, until
    /// <paramref name="wanted"/> is met or the ring is back at the start (Q435). So a creature on a
    /// bare tile of a full treasury is still paid; only an empty room pays nothing. The ring is the room's
    /// tile links (<see cref="SlabChain.Order"/>, <c>0x004F464D</c>-<c>0x004F4673</c>).</summary>
    public static int TakeFromRoom(WorldState world, RoomInstance room, int start, int wanted)
    {
        if (wanted <= 0)
        {
            return 0;
        }

        int[] tiles = SlabChain.Order(world, room);
        int first = Math.Max(0, Array.IndexOf(tiles, start));
        int taken = 0;
        for (int k = 0; k < tiles.Length && taken < wanted; k++)
        {
            ref TileState tile = ref world.TileAtIndex(tiles[(first + k) % tiles.Length]);
            int take = Math.Min(tile.GoldHeld, wanted - taken);
            tile.GoldHeld -= take;
            if (tile.GoldHeld == 0)
            {
                tile.StoreGoldLinkOrder = 0;
            }

            taken += take;
        }
        return taken;
    }

    /// <summary>The payroll predicate <c>0x00491A70</c>, asked by the clock and by the jackpot's bill: not a dying
    /// creature, and a captive, a creature at a torture device or a pit fighter only while the room it holds is its
    /// own keeper's, or while it holds none.</summary>
    internal static bool CountsOnPayroll(WorldState world, GameDatabase database, CreatureState creature)
    {
        if (!CreatureStateMachine.HasState(creature) || creature.CollapseDue || CreatureDeathRules.IsDown(creature))
        {
            return false;
        }

        // The category through a walk (0x00478050), states 126 and 136 by their id (0x004739A3, 0x00485210).
        CreatureStateCategory category = NeedRules.ResolvedCategory(creature);
        bool held = category is CreatureStateCategory.Prison or CreatureStateCategory.Torture
            || creature.Dk2StateId is 126 or 136 || creature.CombatPitFighter;
        return !held || !creature.HeldPlace.IsHeld
            || RoomIndex.RoomAt(world, database, creature.HeldPlace.TileIndex) is not { } room
            || room.OwnerPlayerId == creature.OwnerPlayerId;
    }
}
