// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Systems;

/// <summary>
/// Applies this tick's <see cref="SellRoomCommand"/>s: a room tile back to the
/// floor it stood on, and half its cost back to the keeper. What may be sold and
/// what it is worth are <see cref="RoomRules"/>; where the gold goes is
/// <see cref="GoldStore"/>.
/// <para><b>A tile at a time, each refund banked before the next tile goes</b>: selling a treasury
/// shrinks the store the refund has to go into. A dragged rectangle is queued here and sold one
/// diagonal a turn from its maximum corner by <see cref="RoomSellWaveSystem"/> (room-slab-chain.md §4).</para>
/// </summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/rooms-and-gold.md")]
public sealed class RoomSellSystem : ISimulationSystem
{
    private const string SystemName = "RoomSell";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        foreach (SellRoomCommand sell in context.Commands<SellRoomCommand>())
        {
            if (sell.Mode == RoomSellMode.PlayerWave)
            {
                Queue(context, sell);
            }
            else
            {
                Apply(context, sell);
            }
        }
    }

    /// <summary>Action <c>0x31</c> (<c>0x004C70A0</c>): the rectangle goes into the first free of three slots, with
    /// no pre-check and no cost; with all three busy the request is dropped.</summary>
    private static void Queue(SimulationContext context, SellRoomCommand command)
    {
        WorldState world = context.World;
        if (!world.HasPlayer(command.PlayerId))
        {
            return;
        }

        for (int slotIndex = 0; slotIndex < RoomSellWaveRules.SlotsPerPlayer; slotIndex++)
        {
            ref RoomSellWaveState? slot = ref world.RoomSellWave(command.PlayerId, slotIndex);
            if (slot.HasValue)
            {
                continue;
            }

            slot = new RoomSellWaveState(command.Min, command.Max, context.Tick);
            return;
        }
        context.Emit(SystemName, "sell_refused", $"player={command.PlayerId} reason=queue_full");
    }

    /// <summary>The sell wave <c>0x004C7160</c>: this turn's diagonal of each queued sale, every tile sold and paid
    /// (<c>0x004C5DB0</c> with pay flag 1). Reaching the minimum corner clears the slot and ends the player's
    /// drain, as the build wave's completion does.</summary>
    internal static void Drain(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        if (!playerId.IsKeeper || !KeeperServiceRules.CanRun(world.Player(playerId)))
        {
            return;
        }

        for (int slotIndex = 0; slotIndex < RoomSellWaveRules.SlotsPerPlayer; slotIndex++)
        {
            ref RoomSellWaveState? slot = ref world.RoomSellWave(playerId, slotIndex);
            if (slot is not RoomSellWaveState wave)
            {
                continue;
            }

            TilePos end = RoomBuildWaveRules.ClampPress(wave.Min);
            foreach (TilePos pos in RoomSellWaveRules.Diagonal(wave, context.Tick, world))
            {
                if (world.Contains(pos))
                {
                    SellWaveTile(context, playerId, pos);
                }

                if (pos == end)
                {
                    slot = null;
                    FloorSettleRules.SaleClosed(world, context.Database, end, RoomBuildWaveRules.ClampRelease(wave.Max, world));
                    return;
                }
            }
        }
    }

    private static void SellWaveTile(SimulationContext context, PlayerId playerId, TilePos pos)
    {
        TileSale sale = SellOne(context, playerId, pos, wave: true);
        if (sale.Verdict != RoomSale.Allowed)
        {
            return;
        }

        context.Emit(SystemName, "sold",
            $"player={playerId} tiles=1 refund={sale.Banked} refused=0 tile=({pos.X},{pos.Y})");
        if (sale.Displaced > 0)
        {
            context.Emit(SystemName, "gold_displaced",
                $"player={playerId} amount={sale.Displaced} reason=store_sold (now piles on the floor tiles that replaced it)");
        }

        if (sale.Bridge)
        {
            context.Emit(SystemName, "bridge_sold",
                $"player={playerId} tiles=1 note=reverted to the water or lava each one spanned (Q64)");
        }
    }

    private readonly record struct TileSale(RoomSale Verdict, int Banked, int Lost, int Displaced, bool Bridge);

    /// <summary>One tile, in <c>0x004C5DB0</c>'s order: unmake it, leave its stored gold on its floor, bank the
    /// refund and sound the sale. For a <paramref name="wave"/> tile the Combat Pit it cut is reset with the unmake
    /// (inside <c>0x004ED440</c>). A refund no store takes lands on this tile (<c>0x004BA420</c>), for the immediate
    /// path too.</summary>
    private static TileSale SellOne(SimulationContext context, PlayerId playerId, TilePos pos, bool wave = false)
    {
        WorldState world = context.World;
        if (!world.Contains(pos))
        {
            return new TileSale(RoomSale.OffMap, 0, 0, 0, false);
        }

        ref TileState tile = ref world.Tile(pos);
        RoomSale verdict = RoomRules.CanSell(context.Database, tile, playerId, out RoomDef? room);
        if (verdict != RoomSale.Allowed || room is null)
        {
            return new TileSale(verdict, 0, 0, 0, false);
        }
        // The paid sale's opening test (0x004C5DD0, world slot +0x384 -> 0x0044F770): the keeper's availability
        // of the room's type must be neither 1 (none) nor 4, or nothing happens: no unmake, refund or number.
        if (!RoomRules.IsSellableType(world, playerId, room))
        {
            return new TileSale(RoomSale.NotAvailable, 0, 0, 0, false);
        }

        int refund = RoomRules.RefundPerTile(context.Database, room);
        int index = (pos.Y * world.Width) + pos.X;

        // A bridge goes back to the water or lava it spanned rather than to the Claimed Path its terrain
        // record names (CONFIRMED, Q64; BridgeRules), so it is counted and reported.
        bool bridge = BridgeRules.IsBridge(room);

        // Unmake first, then bank: the other order would let a refund land on the tile being sold.
        int displaced = Unmake(context, index, room);

        // 0x004C5EB8 pays it through Player_ChangeGold with flag 0 and the sold tile, so it is the room
        // transaction: even shares over the keeper's Treasuries and Heart in list order, and what none takes
        // asks for a Treasury and lands on this tile (0x004BA420; OpenKeeper #1487).
        int banked = GoldStore.DepositRoomTransaction(context, playerId, pos, refund);
        // A zero coordinate is DK2's direct credit, which returns 0 with nothing on the floor: all of it is banked.
        if (pos.X == 0 || pos.Y == 0)
        {
            banked = refund;
        }

        if (banked < refund)
        {
            context.Emit(SystemName, "refund_overflowed",
                $"player={playerId} amount={refund - banked} reason=nowhere_to_store (now a pile on the floor at tile {index})");
        }

        // The refund floats up from the tile (0x004C5ED0), every paid tile, a refund of 0 included.
        CostNumberRules.Show(context, SystemName, playerId, CostNumberRules.TileCentre(pos, 0x1000), refund);

        // The sale's own sound, after the refund is paid in (0x004C5EF8): handle 0, the room's terrain
        // category, the tile's centre at height 0x1000.
        ThingSoundRules.RequestTile(context, SystemName, room.TerrainId, index, ThingSoundEvent.RoomTileSold,
            height: 0x1000, SoundSourceKind.Room);
        return new TileSale(RoomSale.Allowed, banked, refund - banked, displaced, bridge);
    }

    /// <summary><c>0x004C5DB0</c> without the pay flag, as far as the two sales share it: the tile leaves its room
    /// and the store's contents stay where the store was, as a pile on that very tile (gold-on-the-floor.md section 4).</summary>
    internal static int Unmake(SimulationContext context, int index, RoomDef room)
    {
        WorldState world = context.World;
        // A Graveyard sold even in part is rebuilt with its tally at 0 (Q321).
        if (room.TypeId == RoomTypeId.Graveyard
            && RoomIndex.RoomAt(world, context.Database, index) is RoomInstance graveyard)
        {
            GraveyardRules.Forget(world, graveyard);
        }

        ref TileState tile = ref world.TileAtIndex(index);
        byte terrainBefore = tile.TerrainId, ownerBefore = tile.OwnerPlayerId;
        int displaced = RoomRules.Unmake(world, context.Database, ref tile);
        SlabChain.Changed(world, context.Database, index, terrainBefore, ownerBefore, context.Rng, context);
        FloorGold.Drop(world, context.Database, index, displaced);
        return displaced;
    }

    private static void Apply(SimulationContext context, SellRoomCommand command)
    {
        WorldState world = context.World;

        int sold = 0;
        int refunded = 0;
        int displacedGold = 0;
        int bridges = 0;
        var refusals = new Dictionary<RoomSale, int>();

        foreach (TilePos pos in command.Tiles)
        {
            TileSale sale = SellOne(context, command.PlayerId, pos);
            FloorSettleRules.SaleClosed(world, context.Database, pos, pos); // 0x005128D4, sold or not
            if (sale.Verdict != RoomSale.Allowed)
            {
                Count(refusals, sale.Verdict);
                continue;
            }
            sold++;
            if (sale.Bridge)
            {
                bridges++;
            }

            displacedGold += sale.Displaced;
            refunded += sale.Banked;
        }

        context.Emit(SystemName, "sold",
            $"player={command.PlayerId} tiles={sold} refund={refunded} " +
            $"refused={Describe(refusals)}");

        if (displacedGold > 0)
        {
            context.Emit(SystemName, "gold_displaced",
                $"player={command.PlayerId} amount={displacedGold} reason=store_sold (now piles on the floor tiles that replaced it)");
        }

        if (bridges > 0)
        {
            context.Emit(SystemName, "bridge_sold",
                $"player={command.PlayerId} tiles={bridges} note=reverted to the water or lava each one spanned (Q64)");
        }
    }

    private static void Count(Dictionary<RoomSale, int> refusals, RoomSale reason)
    {
        refusals[reason] = refusals.TryGetValue(reason, out int n) ? n + 1 : 1;
    }

    /// <summary>
    /// Refusals as "reason=count" pairs, ordered by the enum so that two runs of
    /// the same scenario produce byte-identical event text.
    /// </summary>
    private static string Describe(Dictionary<RoomSale, int> refusals)
    {
        return refusals.Count == 0
            ? "0"
            : string.Join(",", refusals
                .OrderBy(kv => (int)kv.Key)
                .Select(kv => $"{kv.Key}={kv.Value}"));
    }
}
