// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.AI.Tests;

/// <summary>Tasks 2 and 3 over an accepted site (<c>0x004FD030</c>, <c>0x004FD2B0</c>; Q566, Q555): the
/// joining path before the rectangle's tags, and the build cursor that waits on each tile in turn.</summary>
public class KeeperRoomTaskTests
{
    private static readonly GameDatabase Db = KeeperWorld.Database();
    private const byte Keeper = KeeperWorld.Keeper;

    /// <summary>A 3x3 north of the heart's patch, walked from its south-west corner: east, then north.</summary>
    private static readonly TilePos Start = new TilePos(14, 11);

    private static KeeperAI AtTask(KeeperTask task, byte speed = 1)
    {
        var keeper = new KeeperAI(Keeper, KeeperWorld.Parameters(speed: speed), new SimRandom(7));
        KeeperAIState s = keeper.State;
        s.RectangleOrigin = new TilePos(14, 9);
        s.RectangleWidth = s.RectangleHeight = 3;
        s.RectangleStart = Start;
        s.RectangleStepX = 1;
        s.RectangleStepY = -1;
        s.JoinPathStart = new TilePos(15, 11);
        s.JoinPathEnd = KeeperWorld.HeartAt;
        s.CurrentRoomToBuild = (byte)RoomTypeId.Lair;
        s.DigRoomAtCurrent = Start;
        s.BeginTask(task);
        return keeper;
    }

    private static WorldState World()
    {
        WorldState world = KeeperWorld.World(Db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        return world;
    }

    [Fact]
    public void TheSiteSearchStopsAtTheNearEdgesMiddleAndWalksTheSquareFromItsUnflippedCorner()
    {
        var view = new KeeperView(Db, World(), Keeper);

        SiteChoice choice = SiteFinder.Search(view, KeeperWorld.HeartAt, startDirection: 0, roomSize: 9,
            tilesBetweenRooms: 0, opennessPercent: 20, BuildArea.WholeMap(30, 30))!.Value;

        // North: the walk leaves the heart at (15,14); the square is laid from one tile west of it,
        // east along x and north along y, so its corner is the south-west one.
        Assert.Equal(new TilePos(15, 14), choice.JoinPoint);
        Assert.Equal(new TilePos(14, 14), choice.Start);
        Assert.Equal((1, -1), (choice.StepX, choice.StepY));
        Assert.Equal(new RoomSite(new TilePos(14, 12), 3, 3), choice.Site);
    }

    [Fact]
    public void AWestwardSiteIsWalkedFromItsEasternCornerWestward()
    {
        var view = new KeeperView(Db, World(), Keeper);

        SiteChoice choice = SiteFinder.Search(view, KeeperWorld.HeartAt, startDirection: 1, roomSize: 9,
            tilesBetweenRooms: 0, opennessPercent: 20, BuildArea.WholeMap(30, 30))!.Value;

        // West (-1,0,-1,1): the walk stops at (14,15); the corner is one row north of it.
        Assert.Equal(new TilePos(14, 15), choice.JoinPoint);
        Assert.Equal(new TilePos(14, 14), choice.Start);
        Assert.Equal((-1, 1), (choice.StepX, choice.StepY));
        Assert.Equal(new RoomSite(new TilePos(12, 14), 3, 3), choice.Site);
    }

    [Fact]
    public void AFoundSiteHandsTaskTwoItsJoiningPath()
    {
        var keeper = new KeeperAI(Keeper, KeeperWorld.Parameters(), new SimRandom(7));
        keeper.State.SearchOrigin = KeeperWorld.HeartAt;
        keeper.State.SearchDirection = 2;
        keeper.State.CurrentRoomToBuild = (byte)RoomTypeId.Lair;
        keeper.State.BeginTask(KeeperTask.FindSite);

        keeper.Think(Db, World());

        Assert.Equal(KeeperTask.DigRectangle, keeper.State.Task);
        Assert.True(keeper.State.JoinPathPending);
        Assert.Equal(KeeperWorld.HeartAt, keeper.State.JoinPathEnd);
        // South (0,1,-1,1): the walk stops at (15,16), the corner one column east of it.
        Assert.Equal(new TilePos(15, 16), keeper.State.JoinPathStart);
        Assert.Equal(new TilePos(16, 16), keeper.State.RectangleStart);
        Assert.Equal((-1, 1), (keeper.State.RectangleStepX, keeper.State.RectangleStepY));
    }

    [Fact]
    public void AnAcceptedSiteDigsItsJoiningPathBeforeAnyRectangleTag()
    {
        KeeperAI keeper = AtTask(KeeperTask.DigRectangle);
        keeper.State.JoinPathPending = true;

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, World());

        // Task 7 from the search's origin to where its walk stopped, with task 2 to follow.
        Assert.Equal(KeeperTask.DigPath, keeper.State.Task);
        Assert.Equal(KeeperTask.DigRectangle, keeper.State.NextTask);
        Assert.Equal(new TilePos(15, 11), keeper.State.DigRoomAt);
        Assert.False(keeper.State.JoinPathPending);
        Assert.DoesNotContain(commands.OfType<TagTilesCommand>(), c => c.Tiles.Contains(new TilePos(14, 9)));
    }

    [Fact]
    public void TheRectangleIsTaggedInWalkingOrderAndTaskThreeStartsAtItsCorner()
    {
        KeeperAI keeper = AtTask(KeeperTask.DigRectangle);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, World());

        TagTilesCommand tags = Assert.Single(commands.OfType<TagTilesCommand>());
        Assert.Equal(
            [new TilePos(14, 11), new TilePos(15, 11), new TilePos(16, 11), new TilePos(14, 10), new TilePos(15, 10), new TilePos(16, 10), new TilePos(14, 9), new TilePos(15, 9), new TilePos(16, 9)],
            tags.Tiles);
        Assert.Equal(KeeperTask.PlaceRoom, keeper.State.Task);
        Assert.Equal(Start, keeper.State.DigRoomAtCurrent);
    }

    [Fact]
    public void TaskThreeWaitsOnItsCursorTileWhileALaterTileIsReady()
    {
        WorldState world = World();
        KeeperWorld.Set(world, Db, new TilePos(15, 11), KeeperWorld.ClaimedPath, Keeper);
        KeeperAI keeper = AtTask(KeeperTask.PlaceRoom, speed: 5);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        // The corner is still rock: nothing is built, though (15,11) could take the room.
        Assert.Empty(commands.OfType<BuildRoomCommand>());
        Assert.Equal(Start, keeper.State.DigRoomAtCurrent);

        KeeperWorld.Set(world, Db, Start, KeeperWorld.ClaimedPath, Keeper);
        commands = keeper.Think(Db, world);

        // Five units: the corner built, a step, (15,11) built, a step, and the rock at (16,11) tagged.
        Assert.Equal([Start, new TilePos(15, 11)], commands.OfType<BuildRoomCommand>().Select(b => Assert.Single(b.Tiles)));
        Assert.Equal(new TilePos(16, 11), keeper.State.DigRoomAtCurrent);
    }

    /// <summary>A tile is laid at once and the turn goes on with the allowance left (<c>0x004FD550</c>):
    /// one unit lays, the next steps past.</summary>
    [Theory]
    [InlineData(1, new[] { 1, 0, 1, 0 })]
    [InlineData(2, new[] { 1, 1, 1, 1 })]
    [InlineData(3, new[] { 2, 1, 2, 1 })]
    [InlineData(4, new[] { 2, 2, 2, 2 })]
    public void TheAllowanceSetsHowManyTilesATurnLays(byte speed, int[] expected)
    {
        WorldState world = World();
        foreach (TilePos t in new RoomSite(new TilePos(14, 9), 3, 3).Tiles())
        {
            KeeperWorld.Set(world, Db, t, KeeperWorld.ClaimedPath, Keeper);
        }

        var sim = new GameSimulation(Db, world, 1, [new RoomBuildSystem()]);
        KeeperAI keeper = AtTask(KeeperTask.PlaceRoom, speed);
        var laid = new List<int>();
        foreach (int _ in expected)
        {
            IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);
            sim.Tick(new InputFrame(commands));
            laid.Add(commands.OfType<BuildRoomCommand>().Count());
        }

        Assert.Equal(expected, laid);
        Assert.Equal(expected.Sum(), new KeeperView(Db, world, Keeper).OwnRooms.Single(r => r.Definition.TypeId == RoomTypeId.Lair).TileIndices.Count);
    }

    /// <summary>Task 3 asks for no gold (<c>0x004FD56E</c>): a tile the money does not cover is laid free by the wrapper
    /// <c>0x004C5B40</c>, and the cursor goes on (Q2615).</summary>
    [Fact]
    public void ATileTheGoldDoesNotCoverIsLaidFree()
    {
        WorldState world = World();
        foreach (TilePos t in new RoomSite(new TilePos(14, 9), 3, 3).Tiles())
        {
            KeeperWorld.Set(world, Db, t, KeeperWorld.ClaimedPath, Keeper);
        }

        int price = RoomRules.CostPerTile(Db.RoomById((byte)RoomTypeId.Lair));
        world.Tile(KeeperWorld.HeartAt).GoldHeld = (2 * price) - 1;
        KeeperAI keeper = AtTask(KeeperTask.PlaceRoom, speed: 5);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);
        Assert.Equal(3, commands.OfType<BuildRoomCommand>().Count());
        new GameSimulation(Db, world, 1, [new RoomBuildSystem()]).Tick(new InputFrame(commands));

        Assert.Equal(3, new KeeperView(Db, world, Keeper).OwnRooms.Single(r => r.Definition.TypeId == RoomTypeId.Lair).TileIndices.Count);
        Assert.Equal(price - 1, world.Tile(KeeperWorld.HeartAt).GoldHeld);
    }

    /// <summary>Another player's creature on its feet stops a tile going down (<c>0x0044F800</c>) and the
    /// cursor moves on; the keeper's own, an Imp or a downed one does not.</summary>
    [Theory]
    [InlineData(KeeperWorld.FighterCreature, 4, false, true)]
    [InlineData(KeeperWorld.FighterCreature, 4, true, false)]
    [InlineData(KeeperWorld.FighterCreature, 3, false, false)]
    [InlineData((byte)1, 4, false, false)]
    public void ATileAnotherKeepersCreatureStandsOnIsSteppedPast(byte type, byte owner, bool down, bool steppedPast)
    {
        WorldState world = World();
        foreach (TilePos t in new RoomSite(new TilePos(14, 9), 3, 3).Tiles())
        {
            KeeperWorld.Set(world, Db, t, KeeperWorld.ClaimedPath, Keeper);
        }

        CreatureState creature = world.SpawnCreature(Db, type, owner, Start);
        if (down)
        {
            creature.Health = 0;
        }

        KeeperAI keeper = AtTask(KeeperTask.PlaceRoom, speed: 2);

        // Two units: past the creature and (15,11) laid, or the corner laid and stepped past.
        BuildRoomCommand build = Assert.Single(keeper.Think(Db, world).OfType<BuildRoomCommand>());
        Assert.Equal(steppedPast ? new TilePos(15, 11) : Start, Assert.Single(build.Tiles));
    }

    /// <summary>A trap stops one too, whoever owns it.</summary>
    [Fact]
    public void ATileWithATrapOnItIsSteppedPast()
    {
        GameDatabase db = KeeperWorld.Database(workshop: true);
        WorldState world = KeeperWorld.World(db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        foreach (TilePos t in new RoomSite(new TilePos(14, 9), 3, 3).Tiles())
        {
            KeeperWorld.Set(world, db, t, KeeperWorld.ClaimedPath, Keeper);
        }

        ThingProjection.Place(world, db, [new TrapThing(new byte[16])
        {
            X = Start.X, Y = Start.Y, PlayerId = Keeper, TrapId = KeeperWorld.BoulderTrapId, NumberOfShots = 1,
        }]);

        BuildRoomCommand build = Assert.Single(AtTask(KeeperTask.PlaceRoom, speed: 2).Think(db, world).OfType<BuildRoomCommand>());
        Assert.Equal(new TilePos(15, 11), Assert.Single(build.Tiles));
    }

    /// <summary>Every failure exit of <c>0x004FCE70</c> returns no allowance (<c>0x004FCEDB</c>): one
    /// direction a turn, whatever the tendancy's speed.</summary>
    [Fact]
    public void AFailedSiteSearchEndsTheTurn()
    {
        WorldState world = World();
        for (int i = 11; i <= 19; i++)
        {
            foreach (TilePos t in new[] { new TilePos(i, 12), new TilePos(i, 18), new TilePos(12, i), new TilePos(18, i) })
            {
                KeeperWorld.Set(world, Db, t, KeeperWorld.Impenetrable);
            }
        }

        KeeperAI keeper = AtTask(KeeperTask.Stop, speed: 4);
        keeper.Think(Db, world); // the first turn sets the keeper's directions
        int preferred = keeper.State.DefendDirection; // a Lair's
        (keeper.State.SearchDirection, keeper.State.SearchOrigin) = (preferred, KeeperWorld.HeartAt);
        keeper.State.BeginTask(KeeperTask.FindSite);

        foreach (int next in new[] { 1, 3, 2 })
        {
            keeper.Think(Db, world);
            Assert.Equal((KeeperTask.FindSite, (preferred + next) & 3), (keeper.State.Task, keeper.State.SearchDirection));
        }
    }

    /// <summary>The square takes taggable terrain, gems too, and unclaimed path that heals into another
    /// type (<c>0x00501589</c>, <c>0x00501592</c>); water it refuses.</summary>
    [Theory]
    [InlineData(KeeperWorld.DirtPath, true)]
    [InlineData(KeeperWorld.Gold, true)]
    [InlineData(KeeperWorld.Water, false)]
    public void ASiteMayCoverNeutralPathAndGems(byte terrain, bool taken)
    {
        // The shipped flags: Dirt Path is not ownable and heals into claimed path; Gems cannot be dug out.
        var db = new GameDatabase(Db.Terrain.Values.Select(t => t.TerrainId switch
        {
            KeeperWorld.DirtPath => t with { Flags = t.Flags & ~TerrainFlags.Ownable, StartingHealth = 50 },
            KeeperWorld.Gold => t with { Flags = t.Flags | TerrainFlags.Impenetrable },
            _ => t,
        }), Db.Rooms.Values, Db.Creatures.Values, Db.Variables, Db.KeeperSpells.Values, Db.Objects.Values,
            Db.Doors.Values, Db.Traps.Values, Db.CreatureSpells.Values, Db.Shots.Values);
        WorldState world = KeeperWorld.World(db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        KeeperWorld.Set(world, db, new TilePos(15, 18), terrain); // in the row past the claimed patch
        KeeperAI keeper = AtTask(KeeperTask.Stop);
        keeper.Think(db, world);
        (keeper.State.SearchDirection, keeper.State.SearchOrigin) = (2, KeeperWorld.HeartAt);
        keeper.State.BeginTask(KeeperTask.FindSite);

        keeper.Think(db, world);

        Assert.Equal(taken ? KeeperTask.DigRectangle : KeeperTask.FindSite, keeper.State.Task);
    }

    [Fact]
    public void ARockCursorIsTaggedAndHoldsTheWholeAllowance()
    {
        KeeperAI keeper = AtTask(KeeperTask.PlaceRoom, speed: 5);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, World());

        TagTilesCommand tag = Assert.Single(commands.OfType<TagTilesCommand>());
        Assert.Equal([Start], tag.Tiles);
        Assert.Equal(Start, keeper.State.DigRoomAtCurrent);
        Assert.Equal(KeeperTask.PlaceRoom, keeper.State.Task);
    }

    [Fact]
    public void ABuiltTileAdvancesTheCursorAndTheLastEndsTheTask()
    {
        WorldState world = World();
        KeeperAI keeper = AtTask(KeeperTask.PlaceRoom, speed: 5);
        foreach (TilePos t in new RoomSite(new TilePos(14, 9), 3, 3).Tiles())
        {
            KeeperWorld.Set(world, Db, t, KeeperWorld.LairFloor, Keeper);
        }

        keeper.Think(Db, world);

        // Five allowance units over nine built tiles: the cursor stops on the sixth.
        Assert.Equal(KeeperTask.PlaceRoom, keeper.State.Task);
        Assert.Equal(new TilePos(16, 10), keeper.State.DigRoomAtCurrent);
        keeper.Think(Db, world);
        Assert.Equal(KeeperTask.Done, keeper.State.Task);
        Assert.Equal(Start, keeper.State.DigRoomAtCurrent);
    }
}
