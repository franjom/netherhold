// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Objects crossing the presentation boundary: beds, coops, eggs and
/// piles of gold have been in <see cref="WorldState"/> since ADR-0054, and until
/// these tests every renderer drew a bare floor where one stood. They run against
/// the real install for the reason <c>WorldViewTests</c> gives: the mapping's job
/// is to be right for 145 object definitions it did not choose.</summary>
public class ObjectViewTests
{
    [InstallTheory]
    [InlineData(1, 0, 2, 0xD54, 0x2AA)]
    [InlineData(1, 0, 8, 0xD54, 0xD54)]
    [InlineData(1, 16, 4, 0x600, 0x900)]
    [InlineData(2, 16, 4, 0x600, 0x900)]
    [InlineData(3, 16, 4, 0x600, 0x900)]
    public void GoldUsesItsRepresentedLandingPosition(byte type, byte process, byte cell, int offsetX, int offsetY)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        const int index = 40;
        ObjectState pile = world.SpawnObject(database, type, PlayerIds.Neutral, index);
        pile.ProcessState = process;
        pile.Cell = cell;
        pile.PosX = (index % world.Width) * Fp32.One + offsetX;
        pile.PosY = (index / world.Width) * Fp32.One + offsetY;

        ObjectView drawn = new WorldView(database).Objects(world).Single(o => o.Id == pile.Id);

        Assert.Equal(pile.PosX, drawn.PosX);
        Assert.Equal(pile.PosY, drawn.PosY);
    }

    [InstallTheory]
    [InlineData(RoomTypeId.DungeonHeart)]
    [InlineData(RoomTypeId.Treasury)]
    public void StoreGoldRetainsItsCreationDrawAcrossRefillsAndRestoration(RoomTypeId type)
    {
        if (RealLevel() is not var (database, _))
        {
            return;
        }

        byte terrain = database.Room(type).TerrainId;
        var map = new LevelMap(5, 5, [.. Enumerable.Repeat(
            new MapTile(terrain, PlayerIds.FirstKeeper, 0, 0), 25)]);
        var world = WorldState.FromMap(database, map, [PlayerIds.FirstKeeper], fogOfWarEnabled: false);
        RoomInstance room = RoomIndex.RoomAt(world, database, 0)!;
        var simulation = new GameSimulation(database, world, 7361, []);
        var expected = new SimRandom(7361);
        int heading = expected.NextInt(0x800);
        GoldStore.FillAlongChain(world, database, room, 100, simulation.Rng);
        var view = new WorldView(database);
        ObjectView before = Assert.Single(view.Decorations(world), o => WorldView.IsStorePile(o.Id));
        Assert.Equal(heading, before.Heading);

        GoldStore.FillAlongChain(world, database, room, type == RoomTypeId.DungeonHeart ? 800 : 2100, simulation.Rng);
        ObjectView filled = Assert.Single(new WorldView(database).Decorations(world), o => WorldView.IsStorePile(o.Id));
        Assert.Equal(heading, filled.Heading);
        Assert.NotEqual(before.Mesh, filled.Mesh);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, []);
        ObjectView saved = Assert.Single(new WorldView(database).Decorations(restored.World), o => WorldView.IsStorePile(o.Id));
        Assert.Equal(heading, saved.Heading);
        Assert.Equal(simulation.StateHash(), restored.StateHash());
    }

    [InstallFact]
    public void AnAirborneEggRetainsItsPreviousHeightAndTurnsForInterpolation()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState egg = world.SpawnObject(database, HatcheryRules.EggObjectId, 3, 40);
        egg.ProcessState = EggLaunchRules.LaunchProcess;
        egg.ProcessAgeTicks = EggLaunchRules.HiddenTicks;
        egg.PosZ = 5000;
        egg.DrawPitch = 64;
        var view = new WorldView(database);
        ObjectView before = view.Objects(world).Single(o => o.Id == egg.Id);
        view.CaptureObjectPositions(world);
        view.PresentObjectPositions(world);
        new GameSimulation(database, world, 7, []).Tick();
        egg.PosZ = 6000;
        egg.DrawPitch = 128;
        ObjectView after = view.Objects(world).Single(o => o.Id == egg.Id);
        Assert.Equal(before.Height, after.PreviousHeight);
        Assert.Equal(before.Pitch, after.PreviousPitch);
        Assert.Equal(before.Roll, after.PreviousRoll);
        Assert.NotEqual(after.Height, after.PreviousHeight);
    }

    [InstallFact]
    public void ACarriedBookIsDrawnAtItsCarriersPointAndInterpolatesWithIt()
    {
        // Creature_UpdateCarriedThing (0x0048B5F0): the thing takes the carrier's position each update, so
        // it is never left on the tile centre a tile behind.
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId, PlayerIds.FirstKeeper,
            new TilePos(40 % world.Width, 40 / world.Width));
        ObjectState book = world.SpawnObject(database, 4, PlayerIds.Unowned, 40);
        ObjectCarryRules.TakeHold(imp, book);
        imp.PosX += 0x700;
        imp.Heading = 0x200;
        ObjectCarryRules.FollowCarrier(world, imp, book);
        var view = new WorldView(database);
        view.CaptureObjectPositions(world);
        view.PresentObjectPositions(world);
        int previousX = imp.PosX;

        new GameSimulation(database, world, 7, []).Tick();
        imp.PosX += 0x100;
        ObjectCarryRules.FollowCarrier(world, imp, book);
        ObjectView drawn = view.Objects(world).Single(o => o.Id == book.Id);

        Assert.Equal(imp.PosX, drawn.PosX);
        Assert.Equal(imp.PosY, drawn.PosY);
        Assert.Equal(previousX, drawn.PreviousPosX);
        Assert.Equal(0x200 - 0x400 & 0x7FF, drawn.Heading);
    }

    [InstallFact]
    public void ADroppedBookIsDrawnWhereItWasSetDown_AndOneNeverHeldOnItsTileCentre()
    {
        // Creature_DropDraggedThing (0x0048B500) leaves the thing at the carrier's point and DK2 draws a thing at
        // its own +0x1A (object-drawing.md section 4): a dropped book must not jump to the tile centre.
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId, PlayerIds.FirstKeeper,
            new TilePos(40 % world.Width, 40 / world.Width));
        ObjectState book = world.SpawnObject(database, 4, PlayerIds.Unowned, 40);
        ObjectState untouched = world.SpawnObject(database, 4, PlayerIds.Unowned, 41);
        ObjectCarryRules.TakeHold(imp, book);
        imp.PosX += 0x500;
        imp.PosY -= 0x300;
        ObjectCarryRules.Drop(world, imp, book);
        var view = new WorldView(database);

        ObjectView dropped = view.Objects(world).Single(o => o.Id == book.Id);
        ObjectView lying = view.Objects(world).Single(o => o.Id == untouched.Id);

        Assert.Equal(imp.PosX, dropped.PosX);
        Assert.Equal(imp.PosY, dropped.PosY);
        Assert.Equal(book.Heading, dropped.Heading);
        Assert.NotEqual(CreatureState.CentreOf(40 % world.Width), dropped.PosX);
        Assert.Equal(CreatureState.CentreOf(41 % world.Width), lying.PosX);
        Assert.Equal(CreatureState.CentreOf(41 / world.Width), lying.PosY);
    }

    [InstallFact]
    public void APortalGemPickedUpThroughPickUpIsNotDrawnAtItsCarrier()
    {
        // 0x0048B350 (+0x3C3) is never attached by 0x0048B5F0: the gem stays off the tile chain, undrawn.
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState lord = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId, PlayerIds.FirstKeeper,
            new TilePos(40 % world.Width, 40 / world.Width));
        ObjectState gem = world.SpawnObject(database, TriggerExecutor.PortalGemObjectId, PlayerIds.Unowned, 40);
        ObjectCarryRules.PickUp(lord, gem);
        lord.PosX += 0x300;
        var view = new WorldView(database);
        view.CaptureObjectPositions(world);
        view.PresentObjectPositions(world);

        Assert.DoesNotContain(view.Objects(world), o => o.Id == gem.Id);
        Assert.Equal((0, 0), (gem.PosX, gem.PosY));
    }

    [InstallTheory]
    [InlineData(35, 29, 0, 5)]
    [InlineData(47, 32, 0, 0)]
    [InlineData(47, 32, 1, 5)]
    [InlineData(14, 18, 0, 5)]
    [InlineData(14, 18, 1, 0)]
    [InlineData(95, 48, 0, 5)]
    [InlineData(95, 49, 0, 6)]
    [InlineData(10, 12, 0, 0)]
    [InlineData(10, 15, 0, 7)]
    [InlineData(10, 19, 0, 6)]
    public void ObjectProcessSelectsItsArtAndRestartsAtItsSimulationStamp(byte type, byte process, byte artStage, int slot)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState thing = world.SpawnObject(database, type, 3, 40);
        thing.ProcessState = process;
        thing.ProcessAgeTicks = 1;
        thing.ProcessCount = artStage;
        thing.ProcessDeadline = 17;
        thing.AnimationStartedTick = 17;
        ObjectView rendered = new WorldView(database).Objects(world).Single(o => o.Id == thing.Id);
        Assert.Equal(slot == 0 ? AssetRef.ForObject(database.ObjectById(type)!.Name, AssetKind.Mesh)
            : AssetCatalogue.ObjectArt(database.ObjectById(type)!.Name, slot), rendered.Mesh);
        Assert.True(rendered.PlaysAnimation);
        Assert.False(rendered.AnimationLoops);
        Assert.Equal(new GameTick(17), rendered.AnimationStartedAt);
    }

    [InstallFact]
    public void ARepresentedDungeonHeartAlsoPlaysItsFloorAnimation()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState heart = world.SpawnObject(database, 13, 3, 40);
        ObjectView rendered = new WorldView(database).Objects(world).Single(o => o.Id == heart.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(AssetRef.ForObject(database.ObjectById(13)!.Name, AssetKind.Mesh), rendered.Mesh);
        Assert.Equal(EffectId.None, rendered.HeartVisual!.Value.ManaEffect);
    }

    [InstallFact]
    public void ChickenInterpolationKeepsOnlyTheLastSimulationStepAndStopsAfterLift()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState chicken = world.SpawnObject(database, 9, 3, 40);
        var view = new WorldView(database);
        var simulation = new GameSimulation(database, world, 7, []);
        for (int step = 0; step < 2; step++)
        {
            view.CaptureObjectPositions(world);
            view.PresentObjectPositions(world);
            int previousX = chicken.PosX;
            simulation.Tick();
            chicken.PosX += 100;
            chicken.Heading = (chicken.Heading + 100) & 2047;
            ObjectView rendered = view.Objects(world).Single(o => o.Id == chicken.Id);
            Assert.Equal(previousX, rendered.PreviousPosX);
            Assert.Equal(chicken.PosX, rendered.PosX);
            Assert.Equal((chicken.Heading - 100) & 2047, rendered.PreviousHeading);
        }
        chicken.InHand = true;
        view.CaptureObjectPositions(world);
        view.PresentObjectPositions(world);
        simulation.Tick();
        chicken.InHand = false;
        chicken.PosX += 8192;
        ObjectView dropped = view.Objects(world).Single(o => o.Id == chicken.Id);
        Assert.Equal(dropped.PosX, dropped.PreviousPosX);
    }

    [InstallTheory]
    [InlineData(false, 5)]
    [InlineData(true, 6)]
    public void AChickenReactionShowsItsAuthoredArt(bool scared, int slot)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState chicken = world.SpawnObject(database, 9, 3, 40);
        chicken.ProcessState = 8;
        chicken.ProcessAgeTicks = 1;
        chicken.ChickenScared = scared;
        ObjectView rendered = new WorldView(database).Objects(world).Single(o => o.Id == chicken.Id);
        Assert.Equal(AssetCatalogue.ObjectArt(database.ObjectById(9)!.Name, slot), rendered.Mesh);
        Assert.True(rendered.PlaysAnimation);
    }

    /// <summary>What the hand let go is drawn where it is in the air (Q1873), a chicken in its frightened clip
    /// (<c>0x0049F4B3</c>); on the floor nothing changes.</summary>
    [InstallTheory]
    [InlineData(1, 0)]
    [InlineData(9, 6)]
    [InlineData(117, 0)]
    public void AFallingObjectIsDrawnAtItsHeight(byte type, int slot)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState thing = world.SpawnObject(database, type, 3, 40);
        thing.ProcessState = ObjectLandingRules.FallingState;
        (thing.PosX, thing.PosY) = ((40 % world.Width * Fp32.One) + 0x300, (40 / world.Width * Fp32.One) + 0xC00);
        thing.PosZ = 0x1900;
        ObjectView rendered = new WorldView(database).Objects(world).Single(o => o.Id == thing.Id);
        Assert.Equal((thing.PosX, thing.PosY, 0x1900), (rendered.PosX, rendered.PosY, rendered.Height));
        ObjectState resting = world.SpawnObject(database, type, 3, 41);
        resting.ChickenScared = slot == 6;
        Assert.Equal(new WorldView(database).Objects(world).Single(o => o.Id == resting.Id).Mesh, rendered.Mesh);
    }

    private static (GameDatabase Database, WorldState World)? RealLevel()
    {
        string dir = Dk2InstallGate.Path;
        if (dir is null)
        {
            return null;
        }

        GameDatabase database = GameDatabaseLoader.Load(dir);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(dir, "Level1")
            ?? throw new InvalidOperationException("the install has no Level1 map.");
        return (database, WorldState.FromMap(database, map, [0, 1, 3]));
    }

    /// <summary>The cursor offers gold only off the keeper's own land (owner, Q196); the
    /// simulation itself lifts whatever a recorded action names (<c>HandRules.MayReachObject</c>).</summary>
    [InstallFact]
    public void TheHandIsOfferedGoldOnlyOffTheKeepersOwnLand()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        const byte keeper = 3;

        ObjectState pile = world.SpawnObject(database, 1, PlayerIds.Neutral, 40);
        bool Offered()
        {
            return PlayerInputSnapshot.Capture(new WorldView(database), world, keeper, database)
            .Targets.Any(t => t.Kind == PlayerInputTargetKind.Object && t.Id == pile.Id);
        }

        world.TileAtIndex(40).OwnerPlayerId = PlayerIds.Unowned;
        Assert.False(Offered());
        world.TileAtIndex(40).OwnerPlayerId = keeper;
        Assert.True(Offered());
    }

    [InstallFact]
    public void AnObjectInTheHandIsNotDrawnInTheDungeon()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        ObjectState held = world.SpawnObject(database, 1, PlayerIds.Neutral, 40);
        held.InHand = true;

        Assert.DoesNotContain(new WorldView(database).Objects(world), o => o.Id == held.Id);
    }

    /// <summary>
    /// Every object in the world gets a mesh key, and it is the same key the
    /// catalogue lists — the agreement that stops a view inventing keys no
    /// converter will ever produce.
    /// </summary>
    [InstallFact]
    public void EveryObjectAsksForAKeyTheCatalogueLists()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var catalogue = new HashSet<string>(
            AssetCatalogue.ForObjects(database).Select(k => k.Key), StringComparer.Ordinal);

        Assert.NotEmpty(catalogue);
        Assert.Equal(database.Objects.Count + database.Objects.Keys.Sum(id => AssetCatalogue.ObjectArtSlots(id).Count), catalogue.Count);

        // One of each kind the simulation can place today.
        world.SpawnObject(database, 1, PlayerIds.Neutral, 40);
        world.SpawnObject(database, 22, 3, 41);
        world.SpawnObject(database, 35, 3, 42);
        world.SpawnObject(database, 47, 3, 43);

        var view = new WorldView(database);
        var seen = view.Objects(world).ToList();

        Assert.Equal(4, seen.Count);
        foreach (ObjectView instance in seen)
        {
            Assert.False(instance.Mesh.IsEmpty, $"object {instance.ObjectTypeId} has no mesh key");
            Assert.Equal(AssetKind.Mesh, instance.Mesh.Kind);
            Assert.Contains(instance.Mesh.Key, catalogue);
        }
    }

    /// <summary>
    /// An object's key is built from its <i>name</i>, like every other key in
    /// this project — a name survives a mod and a re-extract where an id does
    /// not (the reasoning in <see cref="AssetRef"/>).
    /// </summary>
    [InstallFact]
    public void AKeyIsBuiltFromTheObjectsName()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        world.SpawnObject(database, 1, PlayerIds.Neutral, 40);
        ObjectView pile = new WorldView(database).Objects(world).Single();

        Assert.Equal("object.gold.mesh", pile.Mesh.Key);
    }

    /// <summary>
    /// A pile of gold carries its amount across the boundary, and everything
    /// else carries zero. A renderer needs the amount: DK2 draws a bigger heap
    /// for more gold.
    /// </summary>
    [InstallFact]
    public void OnlyGoldCrossesWithAnAmount()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        FloorGold.Drop(world, database, 40, 1750);
        world.SpawnObject(database, 22, 3, 41);

        var byType = new WorldView(database).Objects(world).ToDictionary(o => o.ObjectTypeId);

        Assert.Equal(1750, byType[1].GoldHeld);
        Assert.Equal(0, byType[22].GoldHeld);
        Assert.Equal(PlayerIds.Neutral, byType[1].OwnerPlayerId);
        Assert.Equal(3, byType[22].OwnerPlayerId);
    }

    /// <summary>The view reports the tile the object stands on, in world coordinates.</summary>
    [InstallFact]
    public void AnObjectReportsItsTile()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        int index = (7 * world.Width) + 5;
        world.SpawnObject(database, 1, PlayerIds.Neutral, index);

        Assert.Equal(new TilePos(5, 7), new WorldView(database).Objects(world).Single().Tile);
    }

    /// <summary>
    /// Spawn order, matching creatures, so a renderer diffing two frames sees a
    /// stable sequence.
    /// </summary>
    [InstallFact]
    public void ObjectsComeOutInSpawnOrder()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        world.SpawnObject(database, 1, PlayerIds.Neutral, 60);
        world.SpawnObject(database, 22, 3, 20);
        world.SpawnObject(database, 35, 3, 40);

        Assert.Equal(
            new byte[] { 1, 22, 35 },
            new WorldView(database).Objects(world).Select(o => o.ObjectTypeId).ToArray());
    }

    // ---- the text renderer -------------------------------------------------

    /// <summary>
    /// Gold draws as gold whether it is in a store or on the floor, and every
    /// other object draws as furniture.
    /// </summary>
    [InstallFact]
    public void GoldDrawsAsGoldAndEverythingElseAsFurniture()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var view = new WorldView(database);
        var renderer = new TextRenderer(view, new PlaceholderProvider());

        FloorGold.Drop(world, database, 40, 500);
        world.SpawnObject(database, 22, 3, 41);

        var glyphs = view.Objects(world)
            .ToDictionary(o => o.ObjectTypeId, renderer.GlyphFor);

        Assert.Equal(TextRenderer.GoldGlyph, glyphs[1]);
        Assert.Equal(TextRenderer.ObjectGlyph, glyphs[22]);
    }

    /// <summary>
    /// And it reaches the picture: an object on a tile changes the character
    /// drawn there. This is the test that would have failed before this work —
    /// the picture showed bare floor where a bed stood.
    /// </summary>
    [InstallFact]
    public void AnObjectChangesTheCharacterDrawnForItsTile()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var view = new WorldView(database);
        var renderer = new TextRenderer(view, new PlaceholderProvider());

        // A walkable tile, so the object is what changes rather than the wall.
        int x = -1, y = -1;
        for (int i = 0; i < world.TileCount && x < 0; i++)
        {
            if (database.TerrainById(world.TileAtIndex(i).TerrainId).IsSolid)
            {
                continue;
            }

            if (world.TileAtIndex(i).GoldHeld > 0)
            {
                continue;
            }

            x = i % world.Width;
            y = i / world.Width;
        }

        Assert.True(x >= 0, "the level has no plain walkable tile");

        string before = renderer.Render(world, x, y, 1, 1);
        world.SpawnObject(database, 22, 3, (y * world.Width) + x);
        string after = renderer.Render(world, x, y, 1, 1);

        Assert.NotEqual(before, after);
        Assert.Equal(TextRenderer.ObjectGlyph, after[0]);
    }

    /// <summary>
    /// A creature standing on an object hides it, not the other way round —
    /// the precedence the shared view owns so that two renderers cannot
    /// disagree about it.
    /// </summary>
    [InstallFact]
    public void ACreatureStandingOnAnObjectHidesIt()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var renderer = new TextRenderer(new WorldView(database), new PlaceholderProvider());

        int x = -1, y = -1;
        for (int i = 0; i < world.TileCount && x < 0; i++)
        {
            if (database.TerrainById(world.TileAtIndex(i).TerrainId).IsSolid)
            {
                continue;
            }

            x = i % world.Width;
            y = i / world.Width;
        }

        world.SpawnObject(database, 22, 3, (y * world.Width) + x);
        world.SpawnCreature(database, database.Creatures.Keys.First(), 3, new TilePos(x, y));

        Assert.Equal(TextRenderer.CreatureGlyph, renderer.Render(world, x, y, 1, 1)[0]);
    }
}
