// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

/// <summary>Selling a room (Q34): half of what it cost, per tile.
/// <c>RoomSellValuePercentageOfCost</c> is 50 in the shipped data, exactly what
/// the owner observed; <c>RoomsOnRealDataTests</c> reads it back out of the install
/// so this fixture cannot drift. Check our own dump before recording a number as
/// absent — Q34 stood for four sessions as a refund "in no field we read" on the
/// strength of a mis-transcribed 100. The fixture map is a claimed-path room at
/// (1..3, 1..3) owned by player 1, surrounded by rock
/// (<see cref="Dk2TerrainFixture"/>).</summary>
public class RoomSellTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 4;

    private sealed record Run(GameSimulation Sim, ListEventSink Events)
    {
        public WorldState World
        {
            get
            {
                return Sim.World;
            }
        }

        public void Tick(params PlayerCommand[] commands)
        {
            Sim.Tick(commands.Length == 0 ? InputFrame.Empty : InputFrame.Of(commands));
        }

        public IEnumerable<SimEvent> Of(string kind)
        {
            return Events.Events.Where(e => e.Kind == kind);
        }
    }

    private static Run Start(ulong seed = 11)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = Dk2TerrainFixture.Sellable(WorldState.FromMap(
            database, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]));

        var sim = new GameSimulation(database, world, seed, Dk2TerrainFixture.DefaultSystems());
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return new Run(sim, sink);
    }

    private static void Give(Run run, RoomTypeId type, byte player, params TilePos[] tiles)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        RoomDef room = database.Room(type);
        foreach (TilePos p in tiles)
        {
            ref TileState tile = ref run.World.Tile(p);
            RoomRules.Place(database, ref tile, room, player);
        }
    }

    // ---- the refund ------------------------------------------------------

    /// <summary>
    /// A treasury costs 200 a tile and refunds 100. Both numbers come from the
    /// data: <c>Cost</c> 200 on the room record, <c>ReturnPercentage</c> 100 on
    /// the same record, and the global <c>RoomSellValuePercentageOfCost</c> 50.
    /// </summary>
    [Fact]
    public void SellingRefundsHalfTheCostPerTile()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        RoomDef treasury = database.Room(RoomTypeId.Treasury);

        Assert.Equal(200, RoomRules.CostPerTile(treasury));
        Assert.Equal(100, RoomRules.RefundPerTile(database, treasury));
    }

    [Fact]
    public void TheRefundIsHalfForEveryBuildableRoomInTheFixture()
    {
        GameDatabase database = Dk2TerrainFixture.Database();

        foreach (RoomDef room in database.Rooms.Values.Where(r => r.IsBuildable))
        {
            Assert.Equal(RoomRules.CostPerTile(room) / 2, RoomRules.RefundPerTile(database, room));
        }
    }

    /// <summary>
    /// The refund goes into the keeper's store, because a player has no gold
    /// counter — gold lives in tiles (ADR-0015). Two treasury tiles, sell one,
    /// and the 100 lands in the other.
    /// </summary>
    [Fact]
    public void TheRefundLandsInTheKeepersOwnStore()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1), new TilePos(2, 2));

        Assert.Equal(0, GoldStore.Total(run.World, Keeper));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(1, 1)));

        Assert.Equal(100, GoldStore.Total(run.World, Keeper));
        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("tiles=1") && e.Detail.Contains("refund=100"));
    }

    /// <summary>The refund is <c>Player_ChangeGold</c> with flag 0 and the sold tile (<c>0x004C5EB8</c>), so it is spread in
    /// rounds of amount / (Treasuries + 1) over the keeper's stores, not banked first-fit (OpenKeeper #1487). 150 over two
    /// Treasuries: 50 each, then 16, 6, 2, and the last 2 to the first in list order.</summary>
    [Fact]
    public void TheRefundIsSharedOutOverTheKeepersTreasuries()
    {
        Run run = Start();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1));
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 3));
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(3, 1));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(3, 1)));

        int[] held = [run.World.Tile(new TilePos(1, 1)).GoldHeld, run.World.Tile(new TilePos(1, 3)).GoldHeld];
        Assert.Equal([74, 76], held.Order());
    }

    /// <summary>The paid sale's opening test (0x004C5DD0 -> 0x0044F770): a room type whose availability is 1
    /// or 4 is not sold at all, by hand or by a drag (no unmake, refund or floating number); 2 and 3 sell.</summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void ARoomTypeTheKeeperHasNotGotAvailableIsNotSold(int availability, bool sells)
    {
        Run run = Start();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1), new TilePos(2, 1), new TilePos(2, 2));
        run.World.SetAvailability(new PlayerId(Keeper), AvailabilityKind.Room, (int)RoomTypeId.Treasury, availability);

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(1, 1)));
        run.Tick(SellRoomCommand.Rect(Keeper, 2, 1, 2, 2));
        run.Tick();

        byte expected = sells ? Dk2TerrainFixture.ClaimedPath : Dk2TerrainFixture.TreasuryTerrain;
        Assert.All(new[] { new TilePos(1, 1), new TilePos(2, 1), new TilePos(2, 2) },
            p => Assert.Equal(expected, run.World.Tile(p).TerrainId));
        Assert.Equal(sells, run.Events.Events.Any(e => e.EffectRequest?.Amount.HasValue == true));
        if (!sells)
        {
            Assert.Contains(run.Of("sold"), e => e.Detail.Contains("NotAvailable"));
        }
    }

    // ---- what happens to the tile ----------------------------------------

    /// <summary>
    /// The tile goes back to what the terrain record says it becomes when it is
    /// destroyed — Claimed Path — and the keeper <b>keeps the floor</b>. Selling
    /// your own room does not hand the ground to nobody.
    /// </summary>
    [Fact]
    public void ASoldRoomLeavesTheKeepersFloorBehind()
    {
        Run run = Start();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(2, 2));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(2, 2)));

        Assert.Equal(Dk2TerrainFixture.ClaimedPath, run.World.Tile(2, 2).TerrainId);
        Assert.Equal(Keeper, run.World.Tile(2, 2).OwnerPlayerId);
    }

    /// <summary>A dragged sale is a wave (0x004C7160): one diagonal a turn from the rectangle's maximum
    /// corner, whichever way it was dragged, and the slot empties at the minimum corner.</summary>
    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    public void ADraggedSaleSellsOneDiagonalATurnFromTheMaximumCorner(int fromX, int toX)
    {
        Run run = Start();
        Give(run, RoomTypeId.Treasury, Keeper,
             new TilePos(1, 1), new TilePos(2, 1), new TilePos(3, 1));

        run.Tick(SellRoomCommand.Rect(Keeper, fromX, 1, toX, 1));
        Assert.Equal(Dk2TerrainFixture.ClaimedPath, run.World.Tile(3, 1).TerrainId);
        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, run.World.Tile(2, 1).TerrainId);
        Assert.Contains(run.World.RoomSellWaves, w => w.HasValue);

        run.Tick();
        Assert.Equal(Dk2TerrainFixture.ClaimedPath, run.World.Tile(2, 1).TerrainId);
        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, run.World.Tile(1, 1).TerrainId);

        run.Tick();
        Assert.All(new[] { 1, 2, 3 },
            x => Assert.Equal(Dk2TerrainFixture.ClaimedPath, run.World.Tile(x, 1).TerrainId));
        Assert.DoesNotContain(run.World.RoomSellWaves, w => w.HasValue);
    }

    /// <summary>Three sale slots; a fourth drag while all three are busy is dropped (0x004C70A0).</summary>
    [Fact]
    public void AFourthSaleWhileThreeAreQueuedIsDropped()
    {
        Run run = Start();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(1, 1), new TilePos(1, 3));

        run.Tick(
            SellRoomCommand.Rect(Keeper, 1, 1, 3, 3), SellRoomCommand.Rect(Keeper, 1, 1, 3, 3),
            SellRoomCommand.Rect(Keeper, 1, 1, 3, 3), SellRoomCommand.Rect(Keeper, 1, 1, 3, 3));

        Assert.Equal(3, run.World.RoomSellWaves.Count(w => w.HasValue));
        Assert.Single(run.Of("sell_refused"));
    }

    /// <summary>A mixed-direction drag over two dimensions: the wave starts at (max x, max y) and each turn
    /// sells the tiles one step further from it (0x004C7160).</summary>
    [Fact]
    public void ATwoDimensionalSaleWalksTheDiagonalsFromTheMaximumCorner()
    {
        Run run = Start();
        TilePos[] all = [.. Enumerable.Range(1, 3).SelectMany(y => Enumerable.Range(1, 3).Select(x => new TilePos(x, y)))];
        Give(run, RoomTypeId.Lair, Keeper, all);

        run.Tick(SellRoomCommand.Rect(Keeper, 3, 1, 1, 3));
        for (int turn = 0; turn <= 4; turn++)
        {
            if (turn > 0)
            {
                run.Tick();
            }

            foreach (TilePos p in all)
            {
                bool sold = (3 - p.X) + (3 - p.Y) <= turn;
                Assert.Equal(sold, run.World.Tile(p).TerrainId == Dk2TerrainFixture.ClaimedPath);
            }
        }
        Assert.DoesNotContain(run.World.RoomSellWaves, w => w.HasValue);
    }

    /// <summary>DK2 pays each refund in at its own tile (0x004C5DB0 to 0x004BA420), so with no store a wave
    /// leaves each tile's refund on that tile.</summary>
    [Fact]
    public void EachWaveRefundNoStoreTakesLandsOnItsOwnTile()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(1, 1), new TilePos(2, 1), new TilePos(3, 1));

        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 3, 1));
        run.Tick();
        run.Tick();

        foreach (int x in new[] { 1, 2, 3 })
        {
            Assert.Equal(150, FloorGold.OnTile(run.World, database, run.World.Width + x));
        }
    }

    /// <summary>A wave that reaches its minimum corner ends the player's whole drain for the turn (0x004C7160 returns),
    /// so a later slot misses that turn's diagonal. A one-tile sale queued behind it never sells and keeps its slot,
    /// as the build wave's does (room-slab-chain.md section 2).</summary>
    [Fact]
    public void AFinishingSaleEndsThePlayersWaveForThatTurn()
    {
        Run run = Start();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(1, 1), new TilePos(2, 1));

        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 1, 1), SellRoomCommand.Rect(Keeper, 2, 1, 2, 1));
        run.Tick();
        run.Tick();

        Assert.Equal(Dk2TerrainFixture.ClaimedPath, run.World.Tile(1, 1).TerrainId);
        Assert.NotEqual(Dk2TerrainFixture.ClaimedPath, run.World.Tile(2, 1).TerrainId);
        Assert.Single(run.World.RoomSellWaves, w => w.HasValue);
    }

    [Fact]
    public void ASlotFreedByAFinishedSaleTakesTheNextOne()
    {
        Run run = Start();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(1, 1), new TilePos(3, 3));

        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 3, 3));
        for (int i = 0; i < 4; i++)
        {
            run.Tick();
        }

        Assert.DoesNotContain(run.World.RoomSellWaves, w => w.HasValue);

        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 2, 2), SellRoomCommand.Rect(Keeper, 1, 1, 2, 2),
            SellRoomCommand.Rect(Keeper, 1, 1, 2, 2));
        Assert.Equal(3, run.World.RoomSellWaves.Count(w => w.HasValue));
        Assert.Empty(run.Of("sell_refused"));
    }

    /// <summary>The keeper frame that drains the waves does not run for a defeated keeper (0x004BB2A0's guard,
    /// mirrored as for the build wave).</summary>
    [Fact]
    public void ADefeatedKeepersQueuedSaleSellsNothing()
    {
        Run run = Start();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(1, 1));
        run.World.Player(Keeper).KilledByPlayerId = Rival;

        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 1, 1));
        run.Tick();

        Assert.NotEqual(Dk2TerrainFixture.ClaimedPath, run.World.Tile(1, 1).TerrainId);
    }

    [Fact]
    public void ASnapshotRestoresAPendingSaleAndContinuesIdentically()
    {
        Run run = Start();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1), new TilePos(2, 2), new TilePos(3, 3));
        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 3, 3));
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(run.Sim), run.Sim.Database,
            Dk2TerrainFixture.DefaultSystems());
        Assert.Equal(run.Sim.StateHash(), restored.StateHash());
        for (int i = 0; i < 5; i++)
        {
            run.Tick();
            restored.Tick(InputFrame.Empty);
            Assert.Equal(run.Sim.StateHash(), restored.StateHash());
        }
        Assert.DoesNotContain(restored.World.RoomSellWaves, w => w.HasValue);
    }

    // ---- what cannot be sold ---------------------------------------------

    /// <summary>
    /// <b>Sellable means buildable</b>, so nothing in the rules names a dungeon
    /// heart. A keeper never bought their heart and cannot sell it.
    /// </summary>
    [Fact]
    public void ADungeonHeartCannotBeSold()
    {
        Run run = Start();
        Give(run, RoomTypeId.DungeonHeart, Keeper, new TilePos(2, 2));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(2, 2)));

        Assert.Equal(Dk2TerrainFixture.DungeonHeartTerrain, run.World.Tile(2, 2).TerrainId);
        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("NotSellable=1"));
    }

    [Fact]
    public void AKeeperCannotSellSomebodyElsesRoom()
    {
        Run run = Start();
        Give(run, RoomTypeId.Treasury, Rival, new TilePos(2, 2));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(2, 2)));

        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, run.World.Tile(2, 2).TerrainId);
        Assert.Equal(Rival, run.World.Tile(2, 2).OwnerPlayerId);
        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("NotYourRoom=1"));
    }

    [Fact]
    public void PlainFloorAndRockAreNotRoomsAndCannotBeSold()
    {
        Run run = Start();

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(2, 2), new TilePos(5, 5)));

        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("NoRoomHere=2"));
        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("tiles=0"));
    }

    [Fact]
    public void TilesOffTheMapAreRefusedRatherThanCrashing()
    {
        Run run = Start();

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(-1, 4), new TilePos(999, 999)));

        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("OffMap=2"));
    }

    // ---- what a keeper loses ---------------------------------------------

    /// <summary>Gold stored on a treasury tile that is sold stays on that tile as
    /// a pile on the floor. Exact, not plausible: selling walks the room's gold
    /// objects and for each makes a floor pile on the same tile, moves the amount
    /// across and subtracts it from the player's total, so the keeper is poorer by
    /// 3000 and the world is not (gold-on-the-floor.md §4). The pile is over the
    /// limit and stays there: a treasury tile holds 3000,
    /// <c>MaxGoldPileOutsideTreasury</c> is 2000, and nothing clamps on the way
    /// out — which is why that variable is not applied as an invariant.</summary>
    [Fact]
    public void GoldOnASoldTreasuryTileEndsUpOnTheFloorOfThatTile()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1));
        GoldStore.Deposit(run.World, database, Keeper, 3000);

        Assert.Equal(3000, GoldStore.Total(run.World, Keeper));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(1, 1)));

        // Off the keeper's books entirely -- floor gold belongs to nobody until
        // it is carried back in.
        Assert.Equal(0, GoldStore.Total(run.World, Keeper));

        int tile = (1 * run.World.Width) + 1;
        Assert.Equal(3000 + 100, FloorGold.OnTile(run.World, database, tile));
        Assert.Equal(3000 + 100, FloorGold.Total(run.World, database));

        Assert.Contains(run.Of("gold_displaced"), e => e.Detail.Contains("amount=3000"));
        Assert.Contains(run.Of("refund_overflowed"), e => e.Detail.Contains("amount=100"));

        // Over the outside-treasury limit, and left that way on purpose.
        ObjectState biggest = run.World.Objects
            .Where(o => FloorGold.IsPile(database, o))
            .OrderByDescending(o => o.GoldHeld).First();
        Assert.True(biggest.GoldHeld > FloorGold.MaxPile(database));
        Assert.False(FloorGold.AcceptsMore(database, biggest));
    }

    /// <summary>Selling a keeper's whole treasury moves every coin to the floor,
    /// and none of it is lost. The first tile's refund of 100 is banked into the
    /// second, the only store left; then the second tile is sold, so that 100 is
    /// displaced onto the floor along with anything else on it, and the second
    /// tile's own refund has nowhere to be banked and lands on the floor too. The
    /// keeper's total is zero and the world still holds 200.</summary>
    [Fact]
    public void SellingEveryStorePutsEveryRefundOnTheFloor()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1), new TilePos(2, 1));

        run.Tick(SellRoomCommand.Rect(Keeper, 1, 1, 2, 1));
        run.Tick();

        Assert.Equal(0, GoldStore.Total(run.World, Keeper));
        Assert.Equal(200, FloorGold.Total(run.World, database));

        // The first refund was banked and then displaced; the second never landed.
        Assert.Contains(run.Of("gold_displaced"), e => e.Detail.Contains("amount=100"));
        Assert.Contains(run.Of("refund_overflowed"), e => e.Detail.Contains("amount=100"));
    }

    /// <summary>A tile in column 0 or row 0 is <c>0x004BA420</c>'s direct credit (<c>0x004BA447</c>-<c>0x004BA45F</c>): the
    /// amount goes straight onto the keeper's books, nothing lands on the floor, and the sale (<c>0x004C5EB8</c>) ignores the
    /// return. So even with no store at all it is not an overflow. Known deviation: DK2 adds it to the keeper's balance
    /// (<c>+0x7E</c>); ours has no balance outside the stores (ADR-0015), so with no store space it is lost. Unreachable in
    /// shipped maps, whose edge rows are rock.</summary>
    [Fact]
    public void ARefundAtColumnZeroIsADirectCredit_NeverAnOverflow()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(0, 1));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(0, 1)));

        Assert.Contains(run.Of("sold"), e => e.Detail.Contains("refund=150"));
        Assert.Empty(run.Of("refund_overflowed"));
        Assert.Equal(0, FloorGold.Total(run.World, database));
    }

    /// <summary>With a store to take it, the column-0 refund is all credited to the keeper.</summary>
    [Fact]
    public void ARefundAtColumnZeroIsCreditedToTheKeepersStore()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(2, 2));
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(0, 1));

        run.Tick(SellRoomCommand.At(Keeper, new TilePos(0, 1)));

        Assert.Equal(150, GoldStore.Total(run.World, Keeper));
        Assert.Empty(run.Of("refund_overflowed"));
        Assert.Equal(0, FloorGold.Total(run.World, database));
    }

    /// <summary>
    /// The same sale with somewhere else to put the money keeps all of it: a
    /// lair sold beside a treasury that survives. This is the case that shows
    /// the losses above are about the missing floor pile and not about selling.
    /// </summary>
    [Fact]
    public void ARefundSurvivesWhenTheStoreDoes()
    {
        Run run = Start();
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(1, 1));
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(2, 1), new TilePos(3, 1));

        run.Tick(SellRoomCommand.Rect(Keeper, 2, 1, 3, 1));
        run.Tick();

        // Two lair tiles at 300 refund 150 each, and the treasury holds both.
        Assert.Equal(300, GoldStore.Total(run.World, Keeper));
        Assert.Empty(run.Of("refund_lost"));
        Assert.Empty(run.Of("gold_displaced"));
    }

    // ---- selling and building in one tick --------------------------------

    /// <summary>
    /// Selling runs before building, so a keeper can sell one room to afford
    /// another on the same tick. Ours, not measured — see
    /// <see cref="Systems.SimulationSystems"/> — but it is the friendlier of the
    /// two orderings and worth pinning so it cannot change unnoticed.
    /// </summary>
    [Fact]
    public void AKeeperCanSellToAffordSomethingElseOnTheSameTick()
    {
        Run run = Start();
        GameDatabase database = Dk2TerrainFixture.Database();

        // Two lairs at 300 a tile refund 150 each. A treasury tile costs 200,
        // so one lair alone would not pay for it and two do.
        Give(run, RoomTypeId.Lair, Keeper, new TilePos(1, 1), new TilePos(2, 1));
        Give(run, RoomTypeId.Treasury, Keeper, new TilePos(3, 1));

        Assert.Equal(150, RoomRules.RefundPerTile(database, database.Room(RoomTypeId.Lair)));

        run.Tick(
            SellRoomCommand.At(Keeper, new TilePos(1, 1), new TilePos(2, 1)),
            BuildRoomCommand.At(Keeper, RoomTypeId.Treasury, new TilePos(2, 2)));

        Assert.Equal(Dk2TerrainFixture.TreasuryTerrain, run.World.Tile(2, 2).TerrainId);
        Assert.Equal(100, GoldStore.Total(run.World, Keeper));
    }

    // ---- determinism -----------------------------------------------------

    [Fact]
    public void SellingChangesTheStateHash()
    {
        Run sold = Start();
        Run idle = Start();
        Give(sold, RoomTypeId.Treasury, Keeper, new TilePos(2, 2));
        Give(idle, RoomTypeId.Treasury, Keeper, new TilePos(2, 2));

        sold.Tick(SellRoomCommand.At(Keeper, new TilePos(2, 2)));
        idle.Tick();

        Assert.NotEqual(sold.Sim.StateHash(), idle.Sim.StateHash());
    }
}
