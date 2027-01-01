// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The Wooden Bridge's room tick (<c>0x004D5FA0</c>). Every five game seconds, phased by the room's id, each
/// tile over lava burns one stage further; at the eighth step the burnt tile is sold without pay (<c>0x004C5DB0</c>,
/// pay flag 0). The sale rebuilds the room, which sets every other tile of it back to stage 0 (DK2-009), so a room
/// loses one tile every 35 to 40 seconds and the first burnt tile of the chain is the only one a turn can sell.</summary>
/// <remarks>It runs after the border flame and health steps, where DK2 runs a handler before them, and reads
/// the room's pending byte <c>+0x49</c> off the tiles. The sale's sound 0xF4 is not asked (Q1834).</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/rooms-and-gold.md")]
public sealed class BridgeBurnStep : IRoomTickStep
{
    private const int StepTurns = 5 * SimulationTiming.OriginalTicksPerGameSecond;
    private const int LastStep = 8;

    public string Name
    {
        get
        {
            return "BridgeBurn";
        }
    }

    public bool Applies(SimulationContext context, RoomInstance room)
    {
        return room.Definition.TypeId == RoomTypeId.WoodenBridge;
    }

    public void Execute(SimulationContext context)
    {
        RoomTickSystem.RunAlone(context, this);
    }

    public void Tick(SimulationContext context, RoomInstance room)
    {
        WorldState world = context.World;
        // DK2 counts its turn up before the room walk, so its turn is ours plus one.
        bool steps = (context.Tick.Value + 1 + room.Tag.Value) % StepTurns == 0;
        bool burnt = false;
        foreach (int index in room.TileIndices)
        {
            ref TileState tile = ref world.TileAtIndex(index);
            if (steps && BridgeRules.Burns(room.Definition, tile) && tile.BurnStage < BridgeRules.BurntStage
                && ++tile.BurnStage == LastStep)
            {
                tile.BurnStage = BridgeRules.BurntStage;
            }

            burnt |= tile.BurnStage == BridgeRules.BurntStage;
        }

        if (burnt)
        {
            Sell(context, room);
        }
    }

    private void Sell(SimulationContext context, RoomInstance room)
    {
        WorldState world = context.World;
        int index = Array.Find(SlabChain.Order(world, room), i => world.TileAtIndex(i).BurnStage == BridgeRules.BurntStage);
        PlayerId owner = room.OwnerPlayerId;
        RoomSellSystem.Unmake(context, index, room.Definition);
        TilePos at = world.TilePosition(index);
        context.Emit(Name, "bridge_burnt", $"player={owner} at=({at.X},{at.Y}) terrain={world.TileAtIndex(index).TerrainId}");
        if (room.Definition.RoomEffect421Id != 0)
        {
            context.RequestEffect(Name, ViewEffectRequest.AtTileCentre(
                new EffectId(room.Definition.RoomEffect421Id), owner, at, new Fp32(0)));
        }
    }
}
