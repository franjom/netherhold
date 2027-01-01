// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-create-gold.md")]
public static class FloorGoldLandingRules
{
    private enum LandingState : byte { ImplicitPosition = 0, Standing = 16 }
    private const int BandWidth = 0x555, PositionMask = Fp32.One - 1;

    public static bool Handles(ObjectState pile)
    {
        return pile.ObjectTypeId is 1 or 2 or 3;
    }

    // Our encoding: nonzero Z marks explicit scatter coordinates before landing.
    // Falling code must preserve that distinction when lowering a pile; implicit piles use Z zero.
    public static bool HasPosition(ObjectState pile)
    {
        return Handles(pile) && (pile.ProcessState != (byte)LandingState.ImplicitPosition || pile.PosZ != 0);
    }

    /// <summary>The gold arm of 0x0049EF90 outside a store and a Temple: positions and strict candidate bounds are
    /// retained. The tile's chain is walked newest link first, and neither height nor process state is asked: a
    /// pile still falling over this one takes it. Legacy floor piles use their represented cell or tile centre.</summary>
    public static void Land(SimulationContext context, ObjectState incoming)
    {
        WorldState world = context.World;
        int x = incoming.PosX & PositionMask, y = incoming.PosY & PositionMask;
        int bandX = Math.Min(x / BandWidth, 2), bandY = Math.Min(y / BandWidth, 2);
        incoming.Cell = (byte)(bandY * 3 + bandX);
        incoming.ProcessState = (byte)LandingState.Standing;
        incoming.ProcessAgeTicks = 0;
        incoming.OwnerPlayerId = PlayerIds.Neutral;

        int lowX = bandX * BandWidth, highX = bandX == 2 ? PositionMask : lowX + BandWidth - 1;
        int lowY = bandY * BandWidth, highY = bandY == 2 ? PositionMask : lowY + BandWidth - 1;
        ObjectState? pile = null;
        foreach (ObjectState candidate in world.Objects)
        {
            if (candidate.Id == incoming.Id || (pile is not null && candidate.TileLink.Order < pile.TileLink.Order) || candidate.ObjectTypeId != FloorGold.FloorGoldObjectId
                || candidate.TileIndex != incoming.TileIndex || candidate.Health <= 0
                || candidate.InHand || candidate.CarriedByCreatureId >= 0)
            {
                continue;
            }

            int cell = candidate.Cell < 9 ? candidate.Cell : 4;
            int candidateX = HasPosition(candidate) ? candidate.PosX & PositionMask : cell % 3 * BandWidth + BandWidth / 2;
            int candidateY = HasPosition(candidate) ? candidate.PosY & PositionMask : cell / 3 * BandWidth + BandWidth / 2;
            if (candidateX <= lowX || candidateX >= highX || candidateY <= lowY || candidateY >= highY)
            {
                continue;
            }

            pile = candidate;
        }

        if (pile is null)
        {
            return;
        }

        pile.GoldHeld = Math.Max(0, unchecked(pile.GoldHeld + incoming.GoldHeld));
        pile.OwnerPlayerId = PlayerIds.Neutral;
        world.RemoveObject(incoming.Id);
        context.Emit("gold landing", "merged", $"incoming={incoming.Id} pile={pile.Id} gold={pile.GoldHeld}");
    }

    /// <summary>State 5, <c>0x0049F730</c>, the update after the landing: gold in no room's object list (a lifted
    /// store pile was unlinked by <c>0x004E6130</c>) on a standing Treasury or Heart goes to the deposit
    /// <c>0x004F3C60</c> from its tile and is destroyed; what does not fit comes back as one new pile at one of
    /// eight points. Elsewhere the handler returns 0: the gold falls back to its start state and lies there.</summary>
    public static bool Bank(SimulationContext context, ObjectState incoming)
    {
        WorldState world = context.World;
        if (RoomIndex.RoomAt(world, context.Database, incoming.TileIndex) is not
            { Definition.TypeId: RoomTypeId.Treasury or RoomTypeId.DungeonHeart } room || !GoldStore.Accepts(world, room))
        {
            return false;
        }

        int gold = incoming.GoldHeld;
        int stored = GoldStore.DepositFrom(context, room, incoming.TileIndex, gold);
        world.RemoveObject(incoming.Id);
        context.Emit("gold landing", "stored",
            $"incoming={incoming.Id} player={room.OwnerPlayerId} stored={stored} left={gold - stored}");
        return true;
    }

    /// <summary>A pile's own point, otherwise its represented cell or tile centre.</summary>
    public static (int X, int Y) PointOf(WorldState world, ObjectState pile)
    {
        if (HasPosition(pile))
        {
            return (pile.PosX, pile.PosY);
        }

        int x = pile.TileIndex % world.Width * Fp32.One, y = pile.TileIndex / world.Width * Fp32.One;
        return pile.Cell >= 9
            ? (x + (Fp32.One / 2), y + (Fp32.One / 2))
            : (x + (pile.Cell % 3 * BandWidth) + (BandWidth / 2), y + (pile.Cell / 3 * BandWidth) + (BandWidth / 2));
    }
}
