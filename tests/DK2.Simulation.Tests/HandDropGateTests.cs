// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>DK2's drop gate, <c>0x0040D8F0</c> with the map tests <c>0x00450910</c> and
/// <c>0x00450BE0</c> (placement-cursor.md, "The drop cage's colour"; ADR-0526), as
/// <see cref="HandRules.CanDrop"/> mirrors it, and the drop that obeys it.</summary>
public class HandDropGateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = 4;
    private const byte GoblinId = 7;

    private static GameDatabase Db
    {
        get
        {
            return Dk2TerrainFixture.Database();
        }
    }

    private static WorldState World(GameDatabase db)
    {
        return WorldState.FromMap(
        db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
    }

    private static void Set(WorldState world, int x0, int y0, int x1, int y1, byte terrain, byte owner)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = terrain;
                tile.OwnerPlayerId = owner;
            }
        }
    }

    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, int x0, int y0, int x1, int y1, byte owner = Keeper)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(type), owner);
            }
        }
    }

    private static bool CanDrop(WorldState world, GameDatabase db, CreatureState creature, int x, int y)
    {
        return HandRules.CanDrop(world, db, Keeper, HandItem.Of(creature), new TilePos(x, y));
    }

    private static bool CanDrop(WorldState world, GameDatabase db, ObjectState thing, int x, int y)
    {
        return HandRules.CanDrop(world, db, Keeper, HandItem.Of(thing), new TilePos(x, y));
    }

    [Fact]
    public void AnAllysGroundTakesACreature_ARivalsDoesNot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 5, 5, 6, 5, Dk2TerrainFixture.ClaimedPath, Rival);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, goblin, 5, 5));
        world.SetAllied(Keeper, Rival, true);
        Assert.True(CanDrop(world, db, goblin, 5, 5));
        Assert.True(CanDrop(world, db, goblin, 2, 2));
    }

    [Fact]
    public void AWallIsRefusedEvenWhenTheKeeperOwnsIt()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.ReinforcedWall, Keeper);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));
        ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(new TilePos(2, 2)));

        Assert.False(CanDrop(world, db, imp, 4, 2));
        Assert.False(CanDrop(world, db, chicken, 4, 2));
    }

    [Fact]
    public void AClosedDoorTileIsRefused_AnOpenOneIsFloor()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 6, 2, Dk2TerrainFixture.ClaimedPath, Keeper);
        ThingProjection.Place(world, db, [new DoorThing(new byte[20])
        {
            X = 5, Y = 2, DoorId = 1, PlayerId = Keeper, Flags = 0, Unknown_0011 = new byte[3],
        }]);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, goblin, 5, 2));
        Assert.True(CanDrop(world, db, goblin, 4, 2));

        world.DoorAt(5, 2)!.Open = true;
        Assert.True(CanDrop(world, db, goblin, 5, 2));
    }

    [Fact]
    public void AWorkerGoesOntoNeutralDryFloor_ANonWorkerDoesNot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.DirtPath, PlayerIds.Neutral);
        // Claimed floor the neutral player holds is neutral roomless dry ground too.
        Set(world, 5, 2, 5, 2, Dk2TerrainFixture.ClaimedPath, PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Assert.True(CanDrop(world, db, imp, 4, 2));
        Assert.True(CanDrop(world, db, imp, 5, 2));
        Assert.False(CanDrop(world, db, goblin, 4, 2));
        Assert.False(CanDrop(world, db, goblin, 5, 2));
    }

    [Fact]
    public void AWorkerIsRefusedWaterAndLava()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.Water, PlayerIds.Neutral);
        Set(world, 5, 2, 5, 2, Dk2TerrainFixture.Lava, PlayerIds.Neutral);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, imp, 4, 2));
        Assert.False(CanDrop(world, db, imp, 5, 2));
    }

    [Fact]
    public void ANonWorkerIsRefusedTheHeartsInnerThreeByThree_ButNotItsRing()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 7, 3, 13, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));

        for (int y = 5; y <= 7; y++)
        {
            for (int x = 9; x <= 11; x++)
            {
                Assert.False(CanDrop(world, db, goblin, x, y));
                // An Imp, evil and a worker, takes only the centre (DK2: all nine; ADR-0830).
                Assert.Equal(x == 10 && y == 6, CanDrop(world, db, imp, x, y));
            }
        }

        Assert.True(CanDrop(world, db, goblin, 8, 4));
        Assert.True(CanDrop(world, db, goblin, 12, 6));
        Assert.True(CanDrop(world, db, imp, 8, 4));
    }

    [Fact]
    public void ALiveHeartsInnerThreeByThreeTakesNoObject_ARuinedOneDoes()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 7, 3, 13, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        ObjectState gold = world.SpawnObject(db, FloorGold.FloorGoldObjectId, Keeper, world.TileIndex(new TilePos(2, 2)));

        for (int y = 5; y <= 7; y++)
        {
            for (int x = 9; x <= 11; x++)
            {
                Assert.False(CanDrop(world, db, gold, x, y));
            }
        }

        Assert.True(CanDrop(world, db, gold, 8, 4));
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                world.Tile(x, y).RoomRuined = true;
            }
        }

        Assert.True(CanDrop(world, db, gold, 10, 6));
    }

    [Fact]
    public void AChickenIsRefusedAPortalCentre_AndAGoblinARivalsOne()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 4, 9, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.Portal, 5, 5, 7, 7);
        ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(new TilePos(2, 2)));
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, chicken, 6, 6));
        Assert.True(CanDrop(world, db, chicken, 5, 5));
        // Our own Portal's centre takes a goblin: it is thrown out (DisposalRules).
        Assert.True(CanDrop(world, db, goblin, 6, 6));

        world.SetAllied(Keeper, Rival, true);
        Paint(db, world, RoomTypeId.Portal, 5, 5, 7, 7, owner: Rival);
        Assert.False(CanDrop(world, db, goblin, 6, 6));
        Assert.True(CanDrop(world, db, goblin, 5, 6));
    }

    [Fact]
    public void ACallToArmsGoesOntoAnyOpenTile()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.DirtPath, PlayerIds.Neutral);
        Set(world, 5, 2, 5, 2, Dk2TerrainFixture.ClaimedPath, Rival);
        Set(world, 6, 2, 6, 2, Dk2TerrainFixture.Water, PlayerIds.Neutral);
        ObjectState flag = world.SpawnObject(db, CallToArmsRules.ObjectTypeId, Keeper, world.TileIndex(new TilePos(2, 2)));
        ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(new TilePos(2, 2)));

        Assert.True(CanDrop(world, db, flag, 4, 2));
        Assert.True(CanDrop(world, db, flag, 5, 2));
        Assert.True(CanDrop(world, db, flag, 6, 2));
        Assert.False(CanDrop(world, db, flag, 7, 2));
        Assert.False(CanDrop(world, db, chicken, 5, 2));
    }

    [Fact]
    public void AnUnbeatenToolIsRefusedTheTortureChamber_KnockedOutIsOurPrisonerOrCollapsedGuess()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 4, 10, 10, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.TortureChamber, 5, 5, 7, 7);
        CreatureState tool = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        tool.IsTool = true;

        Assert.False(CanDrop(world, db, tool, 5, 5));
        Assert.True(CanDrop(world, db, tool, 9, 9));
        tool.PrisonOwnerPlayerId = Keeper;   // its own keeper's device or pit: nobody knocked it out
        Assert.False(CanDrop(world, db, tool, 5, 5));
        tool.PrisonOwnerPlayerId = PrisonRules.NoPrison;
        tool.IsTool = false;
        Assert.True(CanDrop(world, db, tool, 5, 5));
    }

    [Fact]
    public void AWorkerIsRefusedACombatPitFloorSlot_ButNotItsRim()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.CombatPit, 5, 3, 9, 7);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, imp, 7, 5));
        Assert.True(CanDrop(world, db, imp, 5, 3));
    }

    [Fact]
    public void ANonWorkerIsRefusedItsOwnCombatPitOnceEveryFloorSlotIsStoodOn()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.CombatPit, 5, 3, 9, 7);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        Assert.True(CanDrop(world, db, goblin, 7, 5));

        for (int y = 4; y <= 6; y++)
        {
            for (int x = 6; x <= 8; x++)
            {
                world.SpawnCreature(db, GoblinId, Keeper, new TilePos(x, y));
            }
        }

        Assert.False(CanDrop(world, db, goblin, 7, 5));
        Assert.True(CanDrop(world, db, goblin, 5, 3));

        // A rival's pit floor is refused even with an alliance: the free-slot test needs the player's own.
        world.SetAllied(Keeper, Rival, true);
        Paint(db, world, RoomTypeId.CombatPit, 5, 3, 9, 7, owner: Rival);
        Assert.False(CanDrop(world, db, goblin, 7, 5));
    }

    [Fact]
    public void AnEvilWorkerIsRefusedAPrisonFloorSlot()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.Prison, 5, 3, 9, 7);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, imp, 7, 5));
        Assert.True(CanDrop(world, db, imp, 5, 3));
        Assert.True(CanDrop(world, db, goblin, 7, 5));
    }

    [Fact]
    public void AWorkerIsRefusedAnAllysHeartInnerThreeByThree()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        world.SetAllied(Keeper, Rival, true);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8, owner: Rival);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, imp, 10, 6));
        Assert.False(CanDrop(world, db, imp, 9, 5));
        Assert.True(CanDrop(world, db, imp, 8, 4));
    }

    [Fact]
    public void AChickenIsRefusedTheHeartsInnerThreeByThree()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, world.TileIndex(new TilePos(2, 2)));

        Assert.False(CanDrop(world, db, chicken, 10, 6));
        Assert.False(CanDrop(world, db, chicken, 9, 7));
        Assert.True(CanDrop(world, db, chicken, 12, 8));
    }

    [Fact]
    public void AnUnbeatenToolGoesOntoHeroLairWhereTheMapTestRefused()
    {
        GameDatabase fixture = Db;
        TerrainDef lair = fixture.TerrainById(Dk2TerrainFixture.DirtPath) with { TerrainId = 35, Name = "Hero Lair" };
        var db = new GameDatabase(fixture.Terrain.Values.Append(lair), fixture.Rooms.Values,
            fixture.Creatures.Values, fixture.Variables, objects: fixture.Objects.Values);
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, 35, PlayerIds.Good);
        CreatureState tool = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));

        Assert.False(CanDrop(world, db, tool, 4, 2));
        tool.IsTool = true;
        Assert.True(CanDrop(world, db, tool, 4, 2));
    }

    [Fact]
    public void AnImpIsRefusedItsHeartsEightPlatformTiles_AndTheCentreDisposesOfIt()
    {
        // DK2 lands an Imp on the eight (owner's photos, 2026-10-23); ours keeps them off limits
        // (ADR-0830). The centre still sends a keeper's worker to 71 (0x0046F0BE).
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 7, 3, 13, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(7, 3));
        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new CreatureStatusSystem()]);
        sim.ObserveWith(events);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, imp.Id)));
        for (int y = 5; y <= 7; y++)
        {
            for (int x = 9; x <= 11; x++)
            {
                if (x == 10 && y == 6)
                {
                    continue;
                }

                Assert.False(CanDrop(world, db, imp, x, y));
                sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(x, y))));
                sim.Tick();
                Assert.True(imp.InHand);
            }
        }

        Assert.Equal(8, events.Events.Count(e => e.Kind == "drop_refused"));
        Assert.DoesNotContain(events.Events, e => e.Kind is "creature_left" or "worker_given_back");

        Assert.True(HandRules.DropLands(world, db, Keeper, HandItem.Of(imp), new TilePos(10, 6)));
        world.Player(Keeper).Mana = 100;
        imp.GoldHeld = 75;
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(10, 6))));
        sim.Tick();

        // The landing only sets 71 (0x0046F0CA); its handler gives the Imp back on its next update.
        Assert.Equal((DropLandingRules.HeartDropState, 75, 100), (imp.Dk2StateId, imp.GoldHeld, world.Player(Keeper).Mana));
        Assert.Same(imp, world.CreatureById(imp.Id));
        sim.Tick();
        Assert.Null(world.CreatureById(imp.Id));
        Assert.Contains(events.Events, e => e.Kind == "worker_given_back" && e.Detail.Contains("gold_lost=75"));

        // 71's give-back: Create Imp's mana cost to the tile owner (Player_AddMana, 0x004C19C0).
        int cost = db.RequireKeeperSpell(KeeperSpellName.CreateImp).ManaCost;
        Assert.Equal(100 + cost, world.Player(Keeper).Mana);
        Assert.Contains(events.Events, e => e.Kind == "worker_given_back" && e.Detail.Contains($"mana={cost}"));
        Assert.Empty(world.Objects);
        // The Imp is a creature lost (0x00459309, 0x00488336, Q2468), and its gold is spent, not spilled.
        Assert.Equal(1, world.Player(Keeper).Statistics.OwnCreaturesKilled);
        Assert.Contains(events.Events, e => e.ThingSound is { Event: ThingSoundEvent.CreatureFreed });
    }

    [Fact]
    public void AnImpGivenBackThroughTheHeartCentreCreditsManaOnlyUpToTheCeiling()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 7, 3, 13, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(7, 3));
        var sim = new GameSimulation(db, world, 42, [new HandSystem(), new CreatureStatusSystem()]);
        int ceiling = ManaRules.Threshold(db);
        world.Player(Keeper).Mana = ceiling - 1;

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, imp.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(10, 6))));
        sim.Run(2);

        Assert.Null(world.CreatureById(imp.Id));
        Assert.Equal(ceiling, world.Player(Keeper).Mana);
    }

    [Fact]
    public void AnImpDroppedOnARuinedHeartsCentreIsNeitherDisposedNorCredited()
    {
        // 71 finds no Heart object (type 13) in a ruined Heart and sends the worker to 11.
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 7, 3, 13, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        HeartRuin.Set(world, Keeper, true);
        world.Player(Keeper).Mana = 100;
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(7, 3));
        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [new HandSystem()]);
        sim.ObserveWith(events);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, imp.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(10, 6))));
        sim.Tick();

        Assert.Same(imp, world.CreatureById(imp.Id));
        Assert.Equal(100, world.Player(Keeper).Mana);
        Assert.DoesNotContain(events.Events, e => e.Kind is "creature_left" or "worker_given_back");
        // A ruined Heart blocks nothing (StructureBlocks), so the centre is an ordinary landing.
        Assert.False(imp.InHand);
        Assert.Equal(new TilePos(10, 6), imp.Tile);
    }

    [Fact]
    public void AGoblinsDropIsRefusedTheWholeInnerThreeByThree()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 7, 3, 13, 9, Dk2TerrainFixture.ClaimedPath, Keeper);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(7, 3));

        for (int y = 5; y <= 7; y++)
        {
            for (int x = 9; x <= 11; x++)
            {
                Assert.False(HandRules.DropLands(world, db, Keeper, HandItem.Of(goblin), new TilePos(x, y)));
            }
        }

        Assert.True(HandRules.DropLands(world, db, Keeper, HandItem.Of(goblin), new TilePos(8, 4)));
    }

    /// <summary><c>0x004BC710</c> tests no tile, so a computer keeper's drop lands on a rival's floor where a
    /// person's stays in the hand (Q541).</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AComputerKeepersDropLandsOffItsLand_APersonsDoesNot(bool byComputer, bool thing)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.ClaimedPath, Rival);
        HandItem item;
        if (thing)
        {
            ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, (2 * world.Width) + 2);
            (chicken.InHand, item) = (true, HandItem.Of(chicken));
        }
        else
        {
            CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
            (goblin.InHand, item) = (true, HandItem.Of(goblin));
        }

        world.Player(Keeper).Hand.Add(item);
        var sim = new GameSimulation(db, world, 42, [new HandSystem()]);

        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(4, 2)) { ByComputer = byComputer }));

        Assert.Equal(byComputer ? 0 : 1, world.Player(Keeper).Hand.Count);
    }

    /// <summary>A live Heart's inner 3x3 takes a computer keeper's own creature, which is pushed off as in DK2 (Q2034).
    /// Ours (ADR-0830): it takes no object, an Imp on the centre only, and nothing on another keeper's Heart.</summary>
    [Theory]
    [InlineData(Keeper)]
    [InlineData(Rival)]
    public void AComputerKeepersDropOnALiveHeartsPlatform(byte heartOwner)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        ObjectState chicken = world.SpawnObject(db, HatcheryRules.ChickenObjectId, Keeper, (2 * world.Width) + 2);
        CreatureState imp = world.SpawnCreature(db, DK2.Simulation.Combat.CombatRules.ImpCreatureTypeId, Keeper, new TilePos(2, 2));
        bool May(HandItem item, int x, int y)
        {
            return HandRules.ComputerMayDrop(world, db, Keeper, item, new TilePos(x, y));
        }

        bool own = heartOwner == Keeper;
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                world.Tile(x, y).OwnerPlayerId = heartOwner;
            }
        }

        for (int y = 4; y <= 8; y++)
        {
            for (int x = 8; x <= 12; x++)
            {
                bool rim = x is 8 or 12 || y is 4 or 8;
                Assert.Equal(rim || own, May(HandItem.Of(goblin), x, y));
                Assert.Equal(rim, May(HandItem.Of(chicken), x, y));
                Assert.Equal(rim || (own && x == 10 && y == 6), May(HandItem.Of(imp), x, y));
            }
        }
    }

    /// <summary>Neither our landing guard for a person's drop nor the tile keeps a computer keeper's
    /// creature in the hand on a tile it cannot stand on, nor does its own live Heart (Q2034).</summary>
    [Theory]
    [InlineData(4, 2)]
    [InlineData(9, 5)]
    public void AComputerKeepersCreatureMeetsNoTileGateOnItsOwnLand(int x, int y)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.Rock, PlayerIds.Neutral);
        Paint(db, world, RoomTypeId.DungeonHeart, 8, 4, 12, 8);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));

        new GameSimulation(db, world, 42, [new HandSystem()]).Tick(InputFrame.Of(DropCommand.ByComputerKeeper(Keeper, new TilePos(x, y))));

        Assert.Empty(world.Player(Keeper).Hand);
        Assert.False(goblin.InHand);
    }

    /// <summary>A creature put down on another keeper's Lair goes to that keeper (<c>0x004BC781</c>-
    /// <c>0x004BC7B1</c>); on its other floor it keeps its owner.</summary>
    [Theory]
    [InlineData(true, Rival)]
    [InlineData(false, Keeper)]
    public void ACreatureAComputerKeeperDropsOnARivalsLairBecomesTheRivals(bool lair, byte owner)
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, lair ? db.Rooms.Values.Single(r => r.TypeId == RoomTypeId.Lair).TerrainId : Dk2TerrainFixture.ClaimedPath, Rival);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));

        new GameSimulation(db, world, 42, [new HandSystem()]).Tick(InputFrame.Of(DropCommand.ByComputerKeeper(Keeper, new TilePos(4, 2))));

        Assert.False(goblin.InHand);
        Assert.Equal(owner, goblin.OwnerPlayerId);
    }

    [Fact]
    public void ARefusedDropStaysInTheHandAndTheCageIsRed()
    {
        GameDatabase db = Db;
        WorldState world = World(db);
        Set(world, 4, 2, 4, 2, Dk2TerrainFixture.DirtPath, PlayerIds.Neutral);
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 2));
        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [new HandSystem()]);
        sim.ObserveWith(events);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        Assert.False(HandRules.DropLands(world, db, Keeper, HandItem.Of(goblin), new TilePos(4, 2)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(4, 2))));

        Assert.True(goblin.InHand);
        Assert.Contains(events.Events, e => e.Kind == "drop_refused" && e.Detail.Contains("not_allowed"));
    }
}
