// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The gold handler (<c>0x0046B6D0</c>): a tile's piles are one task, which a strictly nearer Imp of
/// the same keeper takes from its holder. One corridor in rock nobody can dig or reinforce.</summary>
public sealed class FloorGoldTaskTests
{
    private const byte Keeper = 3, Rival = 4;
    private const int Row = 6, Width = 20;

    [Fact]
    public void ANearerImpTakesTheTaskAndItsHolderChoosesAgain()
    {
        (GameSimulation sim, CreatureState holder) = Start(1);
        Drop(sim, 12);
        RunUntilFetching(sim, holder, 12);
        CreatureState nearer = Spawn(sim, 14, Keeper);

        sim.Run(3);

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 12)), (nearer.Activity, nearer.TargetTileIndex));
        Assert.NotEqual(CreatureActivity.FetchingGold, holder.Activity);
    }

    [Fact]
    public void AFartherImpLeavesTheTaskWithItsHolder()
    {
        (GameSimulation sim, CreatureState holder) = Start(9);
        Drop(sim, 12);
        RunUntilFetching(sim, holder, 12);
        CreatureState farther = Spawn(sim, 18, Keeper);

        sim.Run(3);

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 12)), (holder.Activity, holder.TargetTileIndex));
        Assert.NotEqual(CreatureActivity.FetchingGold, farther.Activity);
    }

    /// <summary>Both choose on one turn, the same distance from the pile: nearer is strict.</summary>
    [Fact]
    public void AnImpAsNearAsTheHolderDoesNotTakeIt()
    {
        (GameSimulation sim, CreatureState one) = Start(9);
        CreatureState two = Spawn(sim, 15, Keeper);
        ObjectState pile = Drop(sim, 12);
        (pile.PosX, pile.PosY) = (CreatureState.CentreOf(12), CreatureState.CentreOf(Row));

        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(2);

        Assert.Single(sink.Events, e => e.Kind == "fetch_taken");
        Assert.Single(new[] { one, two }, c => c.Activity == CreatureActivity.FetchingGold);
    }

    /// <summary>The rival stands nearer to the pile than the asker, so counted as a holder it would keep it.</summary>
    [Fact]
    public void AnotherKeepersImpDoesNotHoldThisKeepersTask()
    {
        (GameSimulation sim, CreatureState rival) = Start(9, Rival);
        Drop(sim, 12);
        RunUntilFetching(sim, rival, 12);
        for (int x = 1; x < Width - 1; x++)
        {
            sim.World.Tile(x, Row).OwnerPlayerId = Keeper;
        }

        CreatureState asker = Spawn(sim, 18, Keeper);

        sim.Run(3);

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 12)), (asker.Activity, asker.TargetTileIndex));
    }

    /// <summary>An Imp there for a crate, nearer to the pile than the asker, holds no gold task (<c>0x0046B789</c>).</summary>
    [Fact]
    public void AnImpOnAnotherJobAtTheTileDoesNotHoldTheGold()
    {
        (GameSimulation sim, CreatureState other) = Start(9);
        CreatureState asker = Spawn(sim, 18, Keeper);
        Drop(sim, 12);
        for (int i = 0; i < 3; i++)
        {
            (other.Dk2StateId, other.UtilityNewState, other.TargetTileIndex) = (ImpStates.TeleportingOut, ImpStates.PickingUpObject, Tile(sim, 12));
            sim.Tick();
        }

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 12)), (asker.Activity, asker.TargetTileIndex));
    }

    /// <summary>The holder of the left tile's task is nearer to the right pile than the asker, and holds nothing there.</summary>
    [Fact]
    public void AnImpFetchingFromAnotherTileHoldsNothingHere()
    {
        (GameSimulation sim, CreatureState left) = Start(5);
        CreatureState asker = Spawn(sim, 13, Keeper);
        Drop(sim, 3);
        Drop(sim, 9);

        sim.Run(2);

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 3)), (left.Activity, left.TargetTileIndex));
        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 9)), (asker.Activity, asker.TargetTileIndex));
    }

    /// <summary>The list starts at the newest pile of the tile, so the walk ends at its point.</summary>
    [Fact]
    public void TheWalkGoesToTheNewestPileOfTheTile()
    {
        (GameSimulation sim, CreatureState imp) = Start(5);
        ObjectState oldest = Drop(sim, 12), middle = Drop(sim, 12), newest = Drop(sim, 12);
        (oldest.Cell, middle.Cell, newest.Cell) = (3, 7, 2);   // left, bottom and the top right corner

        for (int i = 0; i < 200 && imp.Dk2StateId != ImpStates.PickingUpGold; i++)
        {
            sim.Tick();
        }

        Assert.Equal(ImpStates.PickingUpGold, imp.Dk2StateId);
        Assert.InRange(Math.Abs(imp.PosX - ((12 << 12) + 3412)) + Math.Abs(imp.PosY - ((Row << 12) + 682)), 0, 0x200);
    }

    /// <summary>A holder in 51 or 52 keeps its task (<c>0x0046B824</c>-<c>0x0046B859</c>).</summary>
    [Theory]
    [InlineData(ImpStates.TeleportingOut)]
    [InlineData(ImpStates.TeleportingIn)]
    public void ATeleportingHolderKeepsTheTask(int state)
    {
        (GameSimulation sim, CreatureState holder) = Start(1);
        Drop(sim, 12);
        RunUntilFetching(sim, holder, 12);
        holder.Dk2StateId = state;
        CreatureState nearer = Spawn(sim, 14, Keeper);

        for (int i = 0; i < 6 && holder.Dk2StateId is ImpStates.TeleportingOut or ImpStates.TeleportingIn; i++)
        {
            sim.Tick();
            Assert.NotEqual(CreatureActivity.FetchingGold, nearer.Activity);
        }

        Assert.Equal(Tile(sim, 12), holder.TargetTileIndex);
    }

    /// <summary>A nearer Imp with no route to the pile's point leaves the holder its task (<c>0x0046B7EF</c>).</summary>
    [Fact]
    public void ANearerImpWithNoRouteToThePileDoesNotTakeTheTask()
    {
        (GameSimulation sim, CreatureState holder) = Start(1);
        ObjectState pile = Drop(sim, 12);
        RunUntilFetching(sim, holder, 12);
        PutInTheRock(pile);
        CreatureState nearer = Spawn(sim, 14, Keeper);

        sim.Run(3);

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, 12)), (holder.Activity, holder.TargetTileIndex));
        Assert.NotEqual(CreatureActivity.FetchingGold, nearer.Activity);
    }

    /// <summary>A walk that cannot start tries the tile's next pile (<c>0x0046B931</c>).</summary>
    [Fact]
    public void APileThatCannotBeWalkedToIsPassedOverForTheNext()
    {
        (GameSimulation sim, CreatureState imp) = Start(5);
        Drop(sim, 12);
        PutInTheRock(Drop(sim, 12));

        RunUntilFetching(sim, imp, 12);
    }

    /// <summary>A lifted pile has left the tile's list, so it is not the next one to try.</summary>
    [Fact]
    public void APileInTheHandIsNotOnItsTile()
    {
        (GameSimulation sim, CreatureState imp) = Start(5);
        PutInTheRock(Drop(sim, 12));
        Drop(sim, 12).InHand = true;

        for (int i = 0; i < 10; i++)
        {
            sim.Tick();
            Assert.NotEqual(CreatureActivity.FetchingGold, imp.Activity);
        }
    }

    [Fact]
    public void AKeepersOwnPileIsNotFetched()
    {
        (GameSimulation sim, CreatureState imp) = Start(5);
        FloorGold.Drop(sim.World, sim.Database, Tile(sim, 12), 50, Keeper);

        for (int i = 0; i < 10; i++)
        {
            sim.Tick();
            Assert.NotEqual(CreatureActivity.FetchingGold, imp.Activity);
        }
    }

    private static void PutInTheRock(ObjectState pile)
    {
        (pile.PosX, pile.PosY) = (CreatureState.CentreOf(12), CreatureState.CentreOf(Row + 2));
        pile.PosZ = 1;   // a point of its own (FloorGoldLandingRules.HasPosition)
    }

    /// <summary>State 27 walks the same list (<c>0x004669E4</c>): after the pick-up in passing took the small pile on
    /// top, the newest left fills the hands and the middle one stays whole.</summary>
    [Fact]
    public void TheTakeStartsAtTheNewestPile()
    {
        (GameSimulation sim, CreatureState imp) = Start(12);
        int hands = sim.Database.CreatureById(Dk2TerrainFixture.ImpCreatureId).MaxGoldHeld;
        ObjectState middle = Drop(sim, 12), newest = Drop(sim, 12), small = Drop(sim, 12);
        (middle.GoldHeld, newest.GoldHeld) = (hands, hands);
        imp.TargetTileIndex = Tile(sim, 12);
        StatePlacement.Place(imp, ImpStates.PickingUpGold);

        sim.Run(2);

        Assert.Equal((0, hands, 50), (small.GoldHeld, middle.GoldHeld, newest.GoldHeld));
        Assert.Equal(hands, imp.GoldHeld);
    }

    private static void RunUntilFetching(GameSimulation sim, CreatureState imp, int x)
    {
        for (int i = 0; i < 20 && imp.Activity != CreatureActivity.FetchingGold; i++)
        {
            sim.Tick();
        }

        Assert.Equal((CreatureActivity.FetchingGold, Tile(sim, x)), (imp.Activity, imp.TargetTileIndex));
    }

    private static int Tile(GameSimulation sim, int x)
    {
        return (Row * sim.World.Width) + x;
    }

    private static ObjectState Drop(GameSimulation sim, int x)
    {
        return FloorGold.Drop(sim.World, sim.Database, Tile(sim, x), 50)!;
    }

    private static CreatureState Spawn(GameSimulation sim, int x, byte owner)
    {
        return sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.ImpCreatureId, owner, new TilePos(x, Row));
    }

    private static (GameSimulation Sim, CreatureState Imp) Start(int x, byte owner = Keeper)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(Width, 12), [0, PlayerIds.Neutral, Keeper, Rival]);
        for (int ty = 0; ty < world.Height; ty++)
        {
            for (int tx = 0; tx < world.Width; tx++)
            {
                bool floor = ty == Row && tx is > 0 and < Width - 1;
                byte terrain = floor ? Dk2TerrainFixture.ClaimedPath : Dk2TerrainFixture.ImpenetrableRock;
                world.Tile(tx, ty) = new TileState
                {
                    TerrainId = terrain, OwnerPlayerId = floor ? owner : PlayerIds.Unowned,
                    Health = db.TerrainById(terrain).MaxHealth,
                };
            }
        }

        var sim = new GameSimulation(db, world, 99, Dk2TerrainFixture.DefaultSystems());
        return (sim, Spawn(sim, x, owner));
    }
}
