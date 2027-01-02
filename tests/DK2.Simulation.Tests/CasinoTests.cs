// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.Simulation.Steering;

namespace DK2.Simulation.Tests;

/// <summary>The Casino's lever and the gold it settles there (ADR-0188): generous calms and pays
/// the gambler at the keeper's cost, stingy angers and fleeces it and leaves the takings beneath
/// the lever.</summary>
public class CasinoTests
{
    private const byte Keeper = 4;
    private const byte Rival = 5;
    private const byte GoblinId = 7;
    private static readonly TilePos Gambling = new TilePos(2, 2);
    private static readonly TilePos LeverAt = new TilePos(2, 2);
    private static readonly TilePos Vault = new TilePos(5, 3);

    private static int Second
    {
        get
        {
            return SimulationTiming.TicksPerSecond;
        }
    }

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database();
        }
    }

    /// <summary>A 3×3 Casino over the fixture's claimed square, (1,1) to (3,3).</summary>
    private static WorldState World(GameDatabase db, int width = 3, int height = 3)
    {
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y <= height; y++)
        {
            for (int x = 1; x <= width; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Casino), Keeper);
            }
        }

        return world;
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, ListEventSink? sink = null)
    {
        var sim = new GameSimulation(db, world, seed: 42,
        [
            new LevelPlacedCreatureSystem(),
            new CasinoLeverSystem(),
            new CasinoSystem(),
            new CreatureMovementSystem(),
            new CreatureJobSystem(),
        ]);
        if (sink is not null)
        {
            sim.ObserveWith(sink);
        }

        return sim;
    }

    private static CreatureState Gambler(GameDatabase db, WorldState world, int purse)
    {
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, Gambling);
        goblin.CurrentJob = JobType.Drink;
        StatePlacement.As(goblin, CreatureActivity.AtWork);
        StatePlacement.Place(goblin, JobRules.StateFor(goblin.CurrentJob)!.Value);
        goblin.HeldPlace = new RoomPlace(Index(world, Gambling), RoomCapacityRules.Units);   // the enter hook's claim
        goblin.GoldHeld = purse;
        return goblin;
    }

    private static ObjectState Lever(WorldState world)
    {
        return world.Objects.Single(o => o.ObjectTypeId == AutoFurnitureRules.CasinoLeverObjectId);
    }

    private static int Index(WorldState world, TilePos at)
    {
        return (at.Y * world.Width) + at.X;
    }

    private static void Fund(WorldState world, int amount)
    {
        ref TileState tile = ref world.Tile(Vault.X, Vault.Y);
        RoomRules.Place(Db, ref tile, Db.Room(RoomTypeId.Treasury), Keeper);
        tile.GoldHeld = amount;
    }

    /// <summary>Ticks until the condition holds, failing after two settlements' worth.</summary>
    private static void RunUntil(GameSimulation sim, Func<bool> done)
    {
        for (int i = 0; i < 2 * CasinoRules.SettlementSeconds * Second; i++)
        {
            if (done())
            {
                return;
            }

            sim.Tick();
        }
        Assert.True(done(), "the condition never held");
    }

    private static void Pull(GameSimulation sim, byte player)
    {
        sim.Tick(InputFrame.Of(new PullCasinoLeverCommand(player, LeverAt)));
    }

    [Fact]
    public void TwoPullsInOneTickToggleAnIdleLeverOnlyOnce()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);

        sim.Tick(InputFrame.Of(new PullCasinoLeverCommand(Keeper, LeverAt),
            new PullCasinoLeverCommand(Keeper, LeverAt)));

        Assert.Equal(CasinoRules.Stingy, Lever(world).Setting);
        Assert.Equal((byte)49, Lever(world).ProcessState);
    }

    [Theory]
    [InlineData(48)]
    [InlineData(49)]
    public void ABusyLeverIgnoresPullsUntilItReturnsToIdle(byte processState)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        ObjectState lever = Lever(world);
        lever.ProcessState = processState;
        lever.ProcessAgeTicks = 7;

        Pull(sim, Keeper);

        Assert.Equal(CasinoRules.Generous, lever.Setting);
        Assert.Equal(processState, lever.ProcessState);
        Assert.Equal(7, lever.ProcessAgeTicks);
        lever.ProcessState = 0;
        Pull(sim, Keeper);
        Assert.Equal(CasinoRules.Stingy, lever.Setting);
    }

    [Fact]
    public void ASyntheticRoomWithTwoIdleLeversTogglesBothOnce()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Simulation(db, world).Run(1);
        ObjectState first = Lever(world);
        ObjectState second = world.SpawnObject(db, AutoFurnitureRules.CasinoLeverObjectId,
            Keeper, Index(world, new TilePos(3, 2)));
        second.AutoPlaced = true;
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, seed: 42, [new CasinoLeverSystem()]);

        Pull(sim, Keeper);

        Assert.Equal(CasinoRules.Stingy, first.Setting);
        Assert.Equal(CasinoRules.Stingy, second.Setting);
        Assert.Equal((byte)49, first.ProcessState);
        Assert.Equal((byte)49, second.ProcessState);
    }

    [Fact]
    public void TheRoomSettingWinsOverTheLeversDisplayedSetting()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        ObjectState lever = Lever(world);
        lever.Setting = CasinoRules.Stingy;

        Pull(sim, Keeper);

        Assert.Equal(CasinoRules.Stingy, lever.Setting);
        Assert.Equal(CasinoRules.Stingy, world.Tile(1, 1).CasinoSetting);
    }

    [Theory]
    [InlineData(0, 1, 49)]
    [InlineData(1, 0, 48)]
    [InlineData(2, 0, 48)]
    [InlineData(255, 0, 48)]
    public void APullUsesTheRoomByteAndNormalizesASyntheticInvalidSetting(byte before, byte after, byte process)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        world.Tile(1, 1).CasinoSetting = before;

        Pull(sim, Keeper);

        Assert.Equal(after, world.Tile(1, 1).CasinoSetting);
        Assert.Equal(after, Lever(world).Setting);
        Assert.Equal(process, Lever(world).ProcessState);
        Assert.Equal(Bearing.HalfTurn, Lever(world).Heading);
    }

    [Fact]
    public void AnObjectWithoutARoomAssociationCannotPullTheRoomsLevers()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Simulation(db, world).Run(1);
        ObjectState lever = Lever(world);
        lever.AutoPlaced = false;
        var sim = new GameSimulation(db, world, seed: 42, [new CasinoLeverSystem()]);

        Pull(sim, Keeper);

        Assert.Equal(CasinoRules.Generous, lever.Setting);
        Assert.Equal((byte)0, lever.ProcessState);
    }

    [Fact]
    public void AnOwnedNonleverRoomObjectCanSelectTheRoom()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Simulation(db, world).Run(1);
        var target = new TilePos(3, 2);
        ObjectState other = world.SpawnObject(db, 3, Keeper, world.TileIndex(target));
        other.AutoPlaced = true;
        GameSimulation sim = Dk2TerrainFixture.HandFurnished(db, world, seed: 42, [new CasinoLeverSystem()]);

        sim.Tick(InputFrame.Of(new PullCasinoLeverCommand(Keeper, target)));

        Assert.Equal(CasinoRules.Stingy, Lever(world).Setting);
    }

    [Fact]
    public void AMergeMakesANewLeverShowingTheJoinedRoomsSetting()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 5; x <= 7; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Casino), Keeper);
            }
        }
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        ObjectState old = world.Objects.Single(o => o.ObjectTypeId == AutoFurnitureRules.CasinoLeverObjectId
            && o.TileIndex == world.TileIndex(LeverAt));
        Pull(sim, Keeper);
        ref TileState joining = ref world.Tile(4, 2);
        byte before = joining.TerrainId;
        PlayerId owner = joining.OwnerPlayerId;
        RoomRules.Place(db, ref joining, db.Room(RoomTypeId.Casino), Keeper);
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(4, 2)), before, owner);

        sim.Tick();

        Assert.NotEqual(old.Id, Lever(world).Id);
        Assert.Equal(CasinoRules.Generous, world.Tile(1, 1).CasinoSetting);
        Assert.Equal(CasinoRules.Generous, Lever(world).Setting);
    }

    [Fact]
    public void RemovingARimTileMakesANewLeverWithItsDisplayReset()
    {
        GameDatabase db = Db;
        WorldState world = World(db, 5, 5);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        ObjectState old = Lever(world);
        Pull(sim, Keeper);
        ref TileState leaving = ref world.Tile(5, 5);
        byte before = leaving.TerrainId;
        leaving.TerrainId = Dk2TerrainFixture.ClaimedPath;
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(5, 5)), before, Keeper);

        sim.Tick();

        Assert.NotEqual(old.Id, Lever(world).Id);
        Assert.Equal(CasinoRules.Generous, Lever(world).Setting);
        Assert.Equal(CasinoRules.Generous, world.Tile(1, 1).CasinoSetting);
    }

    [Fact]
    public void AReplacementLeverInheritsTheRoomSetting()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        Pull(sim, Keeper);
        ref TileState joining = ref world.Tile(4, 1);   // a tile laid beside it makes the lever again
        byte before = joining.TerrainId;
        PlayerId owner = joining.OwnerPlayerId;
        RoomRules.Place(db, ref joining, db.Room(RoomTypeId.Casino), Keeper);
        SlabChain.Changed(world, db, world.TileIndex(new TilePos(4, 1)), before, owner);

        Assert.Equal(CasinoRules.Stingy, Lever(world).Setting);
        Assert.Equal((byte)0, Lever(world).ProcessState);
    }

    [Fact]
    public void TheCasinoSettingChangesTheHashAndSurvivesSnapshotAndWorldCopy()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        ulong before = sim.StateHash();
        world.Tile(1, 1).CasinoSetting = CasinoRules.Stingy;
        Assert.NotEqual(before, sim.StateHash());

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db);
        Assert.Equal(CasinoRules.Stingy, restored.World.Tile(1, 1).CasinoSetting);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        WorldState copy = World(db);
        copy.CopyFrom(world);
        Assert.Equal(CasinoRules.Stingy, copy.Tile(1, 1).CasinoSetting);
    }

    [Fact]
    public void ACasinosLeverStandsOnTheCentreOfAThreeByThreeAndStartsGenerous()
    {
        // 0x004D6ED0: the first furniture slot (an interior slab of the room's parity) whose
        // north-west, north and north-east neighbours are not slots. A 3x3 has one.
        GameDatabase db = Db;
        WorldState world = World(db);
        Simulation(db, world).Run(1);

        ObjectState lever = Lever(world);
        Assert.Equal(Index(world, LeverAt), lever.TileIndex);
        Assert.Equal(Keeper, lever.OwnerPlayerId);
        Assert.Equal(CasinoRules.Generous, lever.Setting);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    [InlineData(2, 3)]
    public void ACasinoWithNoInteriorHasNoLever(int width, int height)
    {
        // The owner: "lever appears only when a casino is at minimum 3x3".
        GameDatabase db = Db;
        WorldState world = World(db, width, height);
        Simulation(db, world).Run(1);

        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == AutoFurnitureRules.CasinoLeverObjectId);
    }

    [Fact]
    public void ABiggerCasinosLeverIsTheFirstSlotOfItsTopInteriorRowAndNoTableStandsOnIt()
    {
        // 5x5 over (1,1)-(5,5): its slots are the interior tiles of (2,2)'s parity, and the
        // first with no slot to its north-west and north-east is (2,2) itself.
        GameDatabase db = Db;
        WorldState world = World(db, 5, 5);
        Simulation(db, world).Run(1);

        int at = Index(world, new TilePos(2, 2));
        Assert.Equal(at, Lever(world).TileIndex);

        // The rule itself, since the fixture has no records for the tables: the other slots
        // get furniture, the lever's gets nothing else.
        var furniture = new List<(int TileIndex, byte ObjectTypeId)>();
        RoomInstance room = RoomIndex.Build(world, db).Single(r => r.Definition.TypeId == RoomTypeId.Casino);
        AutoFurnitureRules.DesiredFurniture(world, db, room, furniture);
        Assert.Equal([AutoFurnitureRules.CasinoLeverObjectId],
            furniture.Where(f => f.TileIndex == at).Select(f => f.ObjectTypeId));
        Assert.Contains(furniture, f => f.TileIndex == Index(world, new TilePos(3, 3)));
    }

    [Fact]
    public void PullingTheLeverTogglesItAndARivalsPullDoesNothing()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);

        Pull(sim, Keeper);
        Assert.Equal(CasinoRules.Stingy, Lever(world).Setting);
        Assert.Equal((byte)49, Lever(world).ProcessState);
        Assert.Equal(0, Lever(world).ProcessAgeTicks);
        Pull(sim, Rival);
        Assert.Equal(CasinoRules.Stingy, Lever(world).Setting);
        Lever(world).ProcessState = 0;
        Pull(sim, Keeper);
        Assert.Equal(CasinoRules.Generous, Lever(world).Setting);
        Assert.Equal((byte)48, Lever(world).ProcessState);
    }

    [Fact]
    public void AStingyCasinoAngersAndFleecesItsGamblerAndPutsThirtyTwoBeneathTheLever()
    {
        // Each second +100 to buckets 5, 0 and 3 and 8 out of the purse. Every four seconds the
        // room puts 4 x 8 = 32 on a pile at the lever, where no pile was before.
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        Pull(sim, Keeper);

        CreatureState goblin = Gambler(db, world, purse: 100);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        RunUntil(sim, () => sink.Events.Count(e => e.Kind == "settled") == 2);

        int seconds = sink.Events.Count(e => e.Kind == "gambled");
        Assert.Equal(100 - (8 * seconds), goblin.GoldHeld);
        Assert.Equal(seconds * 100, goblin.Anger.Work);
        Assert.Equal(goblin.Anger.Work, goblin.Anger.Treatment);
        Assert.Equal(goblin.Anger.Work, goblin.Anger.Company);
        Assert.Equal(0, goblin.Anger.Pay);
        Assert.Equal(64, FloorGold.OnTile(world, db, Index(world, LeverAt)));
        // The stingy lever's take floats nothing (only the generous branch counts at 0x004D67E6).
        Assert.DoesNotContain(sink.Events, e => e.EffectRequest?.Amount.HasValue == true);

        // Four game seconds apart: the room's turn modulo variable 19 x 4.
        long[] settled = [.. sink.Events.Where(e => e.Kind == "settled").Select(e => e.Tick.Value)];
        Assert.Equal(CasinoRules.SettlementSeconds * Second, settled[1] - settled[0]);
    }

    [Fact]
    public void AGenerousCasinoPaysOutFourAGamblerFromThePileBeneathTheLeverThenTheTreasury()
    {
        // 0x004D7180 with -4: the pile first, then the keeper's gold for the rest.
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        FloorGold.Drop(world, db, Index(world, LeverAt), 6);
        Fund(world, 1000);

        Gambler(db, world, purse: 100);
        Gambler(db, world, purse: 100);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        RunUntil(sim, () => sink.Events.Any(e => e.Kind == "settled"));

        // Two gamblers, 8 owed: 4 and 2 off the pile, which is then gone, and 2 from the vault.
        Assert.Equal(0, FloorGold.OnTile(world, db, Index(world, LeverAt)));
        Assert.Equal(998, world.Tile(Vault.X, Vault.Y).GoldHeld);
        Assert.Contains(sink.Events, e => e.Kind == "settled"
            && e.Detail.Contains("gamblers=2") && e.Detail.Contains("paid=8"));
        // The payout floats up once from the lever's tile for the owner, 4 a gambler (0x004D685D).
        ViewEffectRequest shown = Assert.Single(sink.Events, e => e.EffectRequest?.Amount.HasValue == true).EffectRequest!.Value;
        Assert.Equal((8, LeverAt, 0), ((int)shown.Amount!, shown.Tile, shown.Height.Raw));
    }

    [Fact]
    public void AStingyCasinoSendsItsGamblerIdleOnceThePurseIsDownToTheStake()
    {
        // 24 in the purse: 16 after one second, 8 after two, and the third second's test
        // fails the hook.
        GameDatabase db = Db;
        WorldState world = World(db);
        GameSimulation sim = Simulation(db, world);
        sim.Run(1);
        Pull(sim, Keeper);

        CreatureState goblin = Gambler(db, world, purse: 24);
        sim.Run(Second * 4);

        Assert.Equal(8, goblin.GoldHeld);
        Assert.Equal(JobType.None, goblin.CurrentJob);
        Assert.Equal(CreatureActivity.Idle, goblin.Activity);
    }
}
