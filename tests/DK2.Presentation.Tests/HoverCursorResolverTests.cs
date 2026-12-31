// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>World hover to cursor, moved out of Unity's runner (plan step 2d): the cursor, the placement, the hovered
/// creature, the spell refusal that gates the cast hand, the fog gate and the hand light's point.</summary>
public sealed class HoverCursorResolverTests
{
    private static readonly PlayerId Keeper = PressFixture.Keeper;
    private static readonly BottomPanelChoiceKey Fireball = new BottomPanelChoiceKey(BottomPanelChoiceKind.Spell, 3);

    private sealed class Floor : INavByteGrid
    {
        private readonly int _width;
        private readonly int _height;

        public Floor(int width, int height)
        {
            _width = width;
            _height = height;
        }

        public int Width
        {
            get
            {
                return _width;
            }
        }

        public int Height
        {
            get
            {
                return _height;
            }
        }

        public byte NavByte(int x, int y)
        {
            return NavBytes.Floor;
        }
    }

    private sealed record Rig(GameDatabase Database, WorldState World, HudToolState Tools, PlayerInputTranslator Input,
        ClassicHudControls Controls, WorldView View, HandCursorFeedback Cursor, HoverCursorResolver Resolver)
    {
        public HoverFeedback Resolve(WorldHoverHit? hit = null, bool allowed = true, bool overHud = false, long milliseconds = 0)
        {
            return Resolver.Resolve(World, Database, new Floor(World.Width, World.Height),
                new HoverCursorInput(hit, Allowed: allowed, OverHud: overHud, PrimaryHeld: false, Gold: 0,
                    Milliseconds: milliseconds, PointerWorld: null));
        }
    }

    private static Rig Build(GameDatabase db, WorldState world)
    {
        var tools = new HudToolState();
        var input = new PlayerInputTranslator();
        var controls = new ClassicHudControls();
        var view = new WorldView(db, Keeper);
        var cursor = new HandCursorFeedback();
        return new Rig(db, world, tools, input, controls, view, cursor,
            new HoverCursorResolver(tools, input, controls, PressFixture.Panel(db), view, cursor, Keeper));
    }

    private static Rig Synthetic()
    {
        GameDatabase db = PressFixture.Database(PressFixture.Spell(3, 0));
        return Build(db, PressFixture.World(db));
    }

    private static (Rig Rig, ObjectState Box, WorldHoverHit Hit) SpecialFixture(
        PlayerId owner, PlayerId floorOwner, bool pickable = true)
    {
        GameDatabase source = PressFixture.Database();
        source.Variables.Misc[VariableTypeId.MaxNumberOfThingsInHand] =
            new MiscVariable(VariableTypeId.MaxNumberOfThingsInHand, 2, 0, 0);
        var definition = new ObjectDef
        {
            Name = "special fixture", ObjectId = 128,
            Flags = ObjectFlags.TypeSpecial | (pickable ? ObjectFlags.CanBePickedUp : ObjectFlags.None),
            Hp = 100, ManaValue = 0, RoomCapacity = 0, StartState = 36, PickUpPriority = 0,
            Width = new Fp32(1), Height = new Fp32(1), Mass = new Fp32(1), Speed = new Fp32(0),
            NameStringId = 0, TooltipStringId = 0,
        };
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: [definition]);
        WorldState world = PressFixture.World(database);
        var at = new TilePos(3, 3);
        world.Tile(at).OwnerPlayerId = floorOwner.Value;
        ObjectState box = world.SpawnObject(database, definition.ObjectId, owner, world.TileIndex(at));
        return (Build(database, world), box, new WorldHoverHit(WorldHoverKind.Object, at, box.Id));
    }

    /// <summary>A tag drag begun with a room chosen is tool mode 1 (0x004080FE): over rock and over the floor the pointer shows
    /// what the hand's own tag drag shows: no room icon, no price and nothing held (0x0040CFA8).</summary>
    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATagDragBegunWithARoomChosenShowsTheHands(bool holding)
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var tiles = new MapTile[16 * 16];
        Array.Fill(tiles, new MapTile(db.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId, Keeper.Value, 0, 0));
        tiles[3 * 16 + 3] = new MapTile(db.Terrain.Values.Single(t => t.Name == "Rock").TerrainId, 0, 0, 0);
        var world = WorldState.FromMap(db, new LevelMap(16, 16, tiles), [PlayerIds.Neutral, PlayerIds.Good, Keeper.Value],
            fogOfWarEnabled: false);
        TilePos rock = new TilePos(3, 3), floor = new TilePos(8, 8);
        if (holding)
        {
            CreatureState goblin = world.SpawnCreature(db, db.CreatureByName("Goblin")!.CreatureId, Keeper, new TilePos(8, 9));
            goblin.InHand = true;
            world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
            Assert.True(Build(db, world).Resolve(new WorldHoverHit(WorldHoverKind.Tile, floor)).Dangle);
        }

        HoverFeedback Dragged(PlayerToolMode armed, TilePos at)
        {
            Rig rig = Build(db, world);
            if (armed == PlayerToolMode.BuildRoom)
            {
                rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(BottomPanelChoiceKind.Room,
                    (byte)RoomTypeId.Lair), PlayerToolMode.BuildRoom, RoomTypeId.Lair), rig.Input, null);
            }

            rig.Input.Translate(new PlayerIntent(Keeper, armed, rock, PointerButtonTransition.Pressed, default),
                new PlayerInputSnapshot(false, excavation: new ExcavationTarget(rock, false)));
            return rig.Resolve(new WorldHoverHit(WorldHoverKind.Tile, at));
        }

        Assert.NotNull(Dragged(PlayerToolMode.Hand, rock).Placement.Cage);
        Assert.Equal(Dragged(PlayerToolMode.Hand, rock), Dragged(PlayerToolMode.BuildRoom, rock));
        HoverFeedback overFloor = Dragged(PlayerToolMode.Hand, floor);
        Assert.Equal(overFloor, Dragged(PlayerToolMode.BuildRoom, floor));
        Assert.Equal((PlacementIcon.None, false), (overFloor.Placement.Icon, overFloor.Dangle));
        // 0x0040B160 fills the drag's rectangle over any tile, and 0x0043CC30 draws it: one blue cage from the rock to the pointer.
        Assert.Equal((new TileRectangle(3, 3, 9, 9), true), (overFloor.Placement.Cage, overFloor.Placement.Valid));
    }

    [Theory]
    [InlineData(PlayerIds.Neutral, PlayerIds.FirstKeeper, true, false, true)]
    [InlineData(PlayerIds.FirstKeeper, PlayerIds.FirstKeeper, true, false, true)]
    [InlineData(PlayerIds.Unowned, PlayerIds.FirstKeeper, true, false, false)]
    [InlineData(PlayerIds.FirstKeeper + 1, PlayerIds.FirstKeeper, true, false, false)]
    [InlineData(PlayerIds.Neutral, PlayerIds.Neutral, true, false, false)]
    [InlineData(PlayerIds.FirstKeeper, PlayerIds.Neutral, true, false, false)]
    [InlineData(PlayerIds.Neutral, PlayerIds.FirstKeeper, false, false, false)]
    [InlineData(PlayerIds.Neutral, PlayerIds.FirstKeeper, true, true, false)]
    public void SpecialHoverSelectsTheUseFingerByOwnerFloorAndDragPermission(
        byte owner, byte floorOwner, bool pickable, bool dragged, bool permitted)
    {
        (Rig rig, ObjectState box, WorldHoverHit hit) = SpecialFixture(owner, floorOwner, pickable);
        if (dragged)
        {
            box.CarriedByCreatureId = 7;
            box.BeingDragged = true;
        }

        HoverFeedback feedback = rig.Resolve(hit);

        Assert.Equal(permitted ? HandCursorKind.Pickup : HandCursorKind.Point, feedback.Cursor);
        if (owner == PlayerIds.Neutral)
        {
            Assert.False(feedback.Tinted);
        }
        if (permitted)
        {
            Assert.Equal("Idle.png", HandCursor.Sprite(feedback.Cursor).FileName);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(100, true)]
    public void SpecialUsePermissionDoesNotTestHealthOrHandCapacity(int health, bool fullHand)
    {
        (Rig rig, ObjectState box, _) = SpecialFixture(PlayerIds.Neutral, Keeper);
        box.Health = health;
        int capacity = fullHand ? HandRules.Capacity(rig.Database) : 0;
        for (int i = 0; i < capacity; i++)
        {
            ObjectState held = rig.World.SpawnObject(rig.Database, box.ObjectTypeId, Keeper, box.TileIndex);
            held.InHand = true;
            rig.World.Player(Keeper).Hand.Add(HandItem.Of(held));
        }

        Assert.True(SpecialHover.CanUse(rig.World, rig.Database.ObjectById(box.ObjectTypeId)!, box, Keeper));
    }

    /// <summary>The small finger over the GUI in every tool is 0x0040BBE0's, a HYPOTHESIS with its producer partly read.</summary>
    [Fact]
    public void OverTheHudTheHandShowsTheSmallFingerAndNoIconAsHypothesised()
    {
        HoverFeedback feedback = Synthetic().Resolve(overHud: true);

        Assert.Equal(new HoverFeedback(HandCursorKind.SmallPoint, PlacementFeedback.None, CreatureQueryTarget.None, null, false, false),
            feedback);
        Assert.Equal(HandCursor.Reach(HandCursorKind.SmallPoint), feedback.TooltipReach);
    }

    [Fact]
    public void WithInputOffTheHandPointsAndNothingIsPlacedEvenOverTheHud()
    {
        HoverFeedback feedback = Synthetic().Resolve(new WorldHoverHit(WorldHoverKind.Creature, new TilePos(3, 3), 9),
            allowed: false, overHud: true);

        Assert.Equal(new HoverFeedback(HandCursorKind.Point, PlacementFeedback.None, CreatureQueryTarget.None, null, false, false),
            feedback);
    }

    [Fact]
    public void AHoveredCreatureIsStampedWithoutAPickupTintOrIcon()
    {
        // No creature 9 in the world: the hover id is still stamped, but nothing is picked up or tinted.
        HoverFeedback feedback = Synthetic().Resolve(new WorldHoverHit(WorldHoverKind.Creature, new TilePos(3, 3), 9));

        Assert.Equal(new HoverFeedback(HandCursorKind.Point, PlacementFeedback.None, new CreatureQueryTarget(9), null, false, false),
            feedback);
    }

    [Fact]
    public void OverTheHudADoorChoiceShowsItsIconWithNoGoAndNoCage()
    {
        GameDatabase db = PressFixture.Database([], [PressFixture.Door(2)], []);
        Rig rig = Build(db, PressFixture.World(db));
        rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(BottomPanelChoiceKind.Door, 2),
            PlayerToolMode.Hand, default), rig.Input, null);

        HoverFeedback feedback = rig.Resolve(overHud: true);

        Assert.Equal(HandCursorKind.SmallPoint, feedback.Cursor);
        Assert.Equal(new PlacementFeedback(null, false, 0, PlacementIcon.PlaceDoor, true, true), feedback.Placement);
        Assert.True(rig.Resolver.SpellRefused);
    }

    [Fact]
    public void ACastClickPlaysTheCastHandOnlyWhenTheLastHoverDidNotRefuseIt()
    {
        Rig rig = Synthetic();
        rig.Tools.SelectPanelChoice(new BottomPanelSelection(Fireball, PlayerToolMode.Hand, default), rig.Input, null);
        var cast = new CastSpellAtPlaceCommand(Keeper, 3, CreatureState.CentreOf(3), CreatureState.CentreOf(3));

        // Over the GUI the spell's icon takes No Go and the cursor stays the small finger.
        Assert.Equal(HandCursorKind.SmallPoint, rig.Resolve(overHud: true).Cursor);
        Assert.True(rig.Resolver.SpellRefused);
        rig.Resolver.CastPosted(cast, 100);
        Assert.Equal(HandCursorKind.SpellPoint, rig.Resolve(milliseconds: 150).Cursor);

        // Off the map nothing is refused, so the next cast plays the cast hand for its 12 frames at 30 per second.
        Assert.False(rig.Resolver.SpellRefused);
        rig.Resolver.CastPosted(cast, 200);
        Assert.Equal(HandCursorKind.SpellCast, rig.Resolve(milliseconds: 250).Cursor);
        Assert.Equal(HandCursorKind.SpellPoint, rig.Resolve(milliseconds: 600).Cursor);
        // A command that is not a cast plays nothing.
        rig.Resolver.CastPosted(new SlapCreatureCommand(Keeper, 5), 700);
        Assert.Equal(HandCursorKind.SpellPoint, rig.Resolve(milliseconds: 710).Cursor);

        // A second cast starts the hand over (0x0040E64D-0x0040E65A).
        rig.Resolver.CastPosted(cast, 1000);
        int first = rig.Resolve(milliseconds: 1000).Clip;
        rig.Resolver.CastPosted(cast, 1200);
        Assert.NotEqual(first, rig.Resolve(milliseconds: 1200).Clip);
    }

    [Fact]
    public void UnderFogAnUnexploredTileIsTheBareTile()
    {
        GameDatabase db = PressFixture.Database();
        var fogged = WorldState.FromMap(db, new LevelMap(8, 8, [.. Enumerable.Repeat(new MapTile(0, 0, 0, 0), 64)]),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value], fogOfWarEnabled: true);
        var tile = new TilePos(3, 4);

        Assert.Equal(new WorldHoverHit(WorldHoverKind.Tile, tile), HoverCursorResolver.FogHit(fogged, Keeper, tile));
        fogged.Tile(tile).SetExploredBy(Keeper);
        Assert.Null(HoverCursorResolver.FogHit(fogged, Keeper, tile));
        Assert.Null(HoverCursorResolver.FogHit(PressFixture.World(db), Keeper, new TilePos(5, 5)));
    }

    [Fact]
    public void TheObjectsOnlyKeyCountsOnlyWithOrdinaryInputAndNoModalMenu()
    {
        Assert.True(HoverCursorResolver.ObjectsOnlyKeyCounts(new HudVisibility(true, true), modal: false));
        Assert.False(HoverCursorResolver.ObjectsOnlyKeyCounts(new HudVisibility(true, true), modal: true));
        Assert.False(HoverCursorResolver.ObjectsOnlyKeyCounts(new HudVisibility(true, false), modal: false));
    }

    [Fact]
    public void TheHandLightTakesADoorsTileCentreAndLeavesATileToTheAdapter()
    {
        WorldState world = PressFixture.World(PressFixture.Database());

        Assert.True(HoverCursorResolver.TryHandLightPoint(world, new WorldHoverHit(WorldHoverKind.Door, new TilePos(3, 4)), out Vector2 door));
        Assert.Equal(new Vector2(3.5f, 4.5f), door);
        Assert.False(HoverCursorResolver.TryHandLightPoint(world, new WorldHoverHit(WorldHoverKind.Tile, new TilePos(3, 4)), out _));
        // A thing that is gone falls through to the adapter's ground point too.
        Assert.False(HoverCursorResolver.TryHandLightPoint(world, new WorldHoverHit(WorldHoverKind.Creature, new TilePos(3, 4), 9), out _));
        // Raised over a door, low over a tile; none on the map's edge.
        Assert.Equal(0x1E00 / (float)Fp32.One, HoverCursorResolver.HandLight(world, Keeper,
            new WorldHoverHit(WorldHoverKind.Door, new TilePos(3, 4)), door, false)!.Value.Position.Y);
        Assert.Equal(0x1C00 / (float)Fp32.One, HoverCursorResolver.HandLight(world, Keeper,
            new WorldHoverHit(WorldHoverKind.Tile, new TilePos(3, 4)), new Vector2(3.2f, 4.7f), false)!.Value.Position.Y);
        Assert.Null(HoverCursorResolver.HandLight(world, Keeper, new WorldHoverHit(WorldHoverKind.Tile, new TilePos(0, 4)),
            new Vector2(.5f, 4.5f), false));
    }

    [InstallFact]
    public void AHeldCreatureShowsTheDropCageAndItsIconsInTheWorldAndOnlyTheSmallFingerOverTheHud()
    {
        (GameDatabase? db, WorldState? world, CreatureState? goblin) = PressFixture.Goblin();
        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
        Rig rig = Build(db, world);

        HoverFeedback inWorld = rig.Resolve(new WorldHoverHit(WorldHoverKind.Tile, new TilePos(2, 2)));
        Assert.Equal(HandCursorKind.HoldThing, inWorld.Cursor);
        Assert.Equal(new TileRectangle(2, 2, 3, 3), inWorld.Placement.Cage);
        Assert.Equal(PlacementIcon.Held, inWorld.Placement.Icon);

        HoverFeedback overHud = rig.Resolve(overHud: true);
        // The GUI's small finger is on the channel drawn first (0x0040BCB6), and mode 0 skips the icons there (0x0040CB9A).
        Assert.Equal(HandCursorKind.SmallPoint, overHud.Cursor);
        Assert.Equal(PlacementFeedback.None, overHud.Placement);

        // With a modal menu the hand's own states are not resolved: the small finger stays.
        rig.Controls.Apply(ClassicHudAction.ToggleOptions);
        Assert.Equal(HandCursorKind.SmallPoint, rig.Resolve(overHud: true).Cursor);
    }

    // The install's Goblin on a claimed 5 x 5 floor (PressFixture.Goblin), with (4, 4) turned to neutral water, where no
    // creature may be dropped, and (1, 3) to a dig-taggable terrain.
    private static readonly TilePos Water = new TilePos(4, 4), Dig = new TilePos(1, 3), Floor22 = new TilePos(2, 2);

    private static (Rig Rig, CreatureState Goblin) Goblin()
    {
        (GameDatabase? db, WorldState? world, CreatureState? goblin) = PressFixture.Goblin();
        world.Tile(Water).TerrainId = db.Terrain.Values.Single(t => t.Name == "Water").TerrainId;
        world.Tile(Water).OwnerPlayerId = PlayerIds.Neutral;
        world.Tile(Dig).TerrainId = db.Terrain.Values.First(t => t.IsTaggable).TerrainId;
        return (Build(db, world), goblin);
    }

    [InstallFact]
    public void ThunderboltTintsItsPermittedCreatureAndClearsWhenTheTargetIsRefused()
    {
        (Rig rig, CreatureState goblin) = Goblin();
        goblin.OwnerPlayerId = PlayerIds.Good;
        rig.World.SetAvailability(Keeper, AvailabilityKind.Spell, KeeperSpellRules.Thunderbolt, 3);
        rig.World.Player(Keeper).Mana = 100000;
        rig.Tools.SelectPanelChoice(new BottomPanelSelection(
            new BottomPanelChoiceKey(BottomPanelChoiceKind.Spell, KeeperSpellRules.Thunderbolt),
            PlayerToolMode.Hand, default), rig.Input, null);
        var hit = new WorldHoverHit(WorldHoverKind.Creature, goblin.Tile, goblin.Id);

        HoverFeedback permitted = rig.Resolve(hit);
        Assert.True(permitted.Placement.Valid);
        Assert.True(permitted.Tinted);
        Assert.False(permitted.TintBlended);
        Assert.False(rig.Resolve(hit, overHud: true).Tinted);
        Assert.False(rig.Resolve(hit, allowed: false).Tinted);
        Assert.False(rig.Resolve(TileHit(goblin.Tile)).Tinted);

        // An own creature is refused, and keeps the ordinary hover's tint: the refusal skips only the spell's store (0x0040BA42).
        goblin.OwnerPlayerId = Keeper.Value;
        HoverFeedback own = rig.Resolve(hit);
        Assert.Equal((true, true), (own.Placement.NoGo, own.Tinted));
        goblin.OwnerPlayerId = PlayerIds.Good;

        rig.World.Player(Keeper).Mana = 0;
        HoverFeedback refused = rig.Resolve(hit);
        Assert.True(refused.Placement.NoGo);
        Assert.False(refused.Tinted);
    }

    private static void Hold(WorldState world, CreatureState goblin)
    {
        goblin.InHand = true;
        world.Player(Keeper).Hand.Add(HandItem.Of(goblin));
    }

    private static WorldHoverHit TileHit(TilePos tile)
    {
        return new WorldHoverHit(WorldHoverKind.Tile, tile);
    }

    private static readonly TilePos Rack = new TilePos(3, 1), BareChamber = new TilePos(3, 2);

    /// <summary>A Torture Chamber on (3, 1) and (3, 2) with a wheel on the first.</summary>
    private static ObjectState Chamber(Rig rig)
    {
        foreach (TilePos at in new[] { Rack, BareChamber })
        {
            RoomRules.Place(rig.Database, ref rig.World.Tile(at), rig.Database.Room(RoomTypeId.TortureChamber), Keeper);
        }

        return rig.World.SpawnObject(rig.Database, TortureRules.WheelObjectId, Keeper, rig.World.TileIndex(Rack));
    }

    [InstallFact]
    public void AHeldCreatureOverATortureChambersFreeDeviceTintsThatDevice()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        ObjectState wheel = Chamber(rig);
        var onTheWheel = new WorldHoverHit(WorldHoverKind.Object, Rack, wheel.Id);

        // An empty hand: the ordinary hover, no device tint.
        Assert.Null(rig.Resolve(TileHit(Rack)).DeviceTint);

        Hold(rig.World, goblin);
        Assert.Equal(onTheWheel, rig.Resolve(TileHit(Rack)).DeviceTint);
        Assert.Equal(onTheWheel, rig.Resolve(onTheWheel).DeviceTint);
        // The wheel takes the hover id, so nothing blended is tinted, even from a Fear Trap under the pointer.
        ThingProjection.Place(rig.World, rig.Database,
            [new TrapThing(new byte[16]) { X = Rack.X, Y = Rack.Y, PlayerId = Keeper.Value, TrapId = HoverTint.FlashMode1Type, NumberOfShots = 1 }]);
        HoverFeedback overTrap = rig.Resolve(new WorldHoverHit(WorldHoverKind.Trap, Rack, rig.World.Traps[^1].Id));
        Assert.Equal((onTheWheel, false), (overTrap.DeviceTint, overTrap.TintBlended));
        // Only the hovered tile's device (0x0040B0D9), and only in a Torture Chamber.
        Assert.Null(rig.Resolve(TileHit(BareChamber)).DeviceTint);
        Assert.Null(rig.Resolve(TileHit(Floor22)).DeviceTint);
        Assert.Null(rig.Resolve(TileHit(Rack), overHud: true).DeviceTint);

        // The Query tool is not the ordinary Hand mode (table 0x0040BD10, index 0).
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, PressFixture.Panel(rig.Database));
        Assert.Null(rig.Resolve(TileHit(Rack)).DeviceTint);
    }

    [InstallFact]
    public void TheDeviceTintAsksOnlyTheRoomsTypeNotItsOwnerOrWhetherTheDropLands()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        Chamber(rig);
        ObjectState chair = rig.World.SpawnObject(rig.Database, TortureRules.ElectricChairObjectId, Keeper, rig.World.TileIndex(BareChamber));
        // A wheel standing in a room of another type is no target.
        RoomRules.Place(rig.Database, ref rig.World.Tile(Floor22), rig.Database.Room(RoomTypeId.Prison), Keeper);
        rig.World.SpawnObject(rig.Database, TortureRules.WheelObjectId, Keeper, rig.World.TileIndex(Floor22));
        Hold(rig.World, goblin);

        Assert.Equal(new WorldHoverHit(WorldHoverKind.Object, BareChamber, chair.Id), rig.Resolve(TileHit(BareChamber)).DeviceTint);
        Assert.Null(rig.Resolve(TileHit(Floor22)).DeviceTint);

        // A chamber of the neutral player's: the drop is refused and the device is tinted all the same (0x0040B02E).
        foreach (TilePos at in new[] { Rack, BareChamber })
        {
            rig.World.Tile(at).OwnerPlayerId = PlayerIds.Neutral;
        }

        HoverFeedback refused = rig.Resolve(TileHit(BareChamber));
        Assert.True(refused.Placement.NoGo);
        Assert.Equal(chair.Id, refused.DeviceTint!.Value.EntityId);
    }

    /// <summary>Owner, DK2, 2026-12-16: over a Prison's Door Bar the pointer is the finger although the hand holds a creature.</summary>
    [InstallFact]
    public void AHeldCreatureOverAPrisonsDoorBarShowsTheFingerAndTheBarLit()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        Hold(rig.World, goblin);
        TilePos corner = Floor22;
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                RoomRules.Place(rig.Database, ref rig.World.Tile(corner.X + x, corner.Y + y), rig.Database.Room(RoomTypeId.Prison), Keeper);
            }
        }
        ObjectView bar = rig.View.Decorations(rig.World).Single(o => o.ObjectTypeId == WorldView.PrisonDoorBarObjectId);

        Assert.Equal(HandCursorKind.HoldThing, rig.Resolve(TileHit(bar.Tile)).Cursor);
        HoverFeedback lit = rig.Resolve(new WorldHoverHit(WorldHoverKind.Object, bar.Tile, bar.Id));
        Assert.Equal(HandCursorKind.Point, lit.Cursor);
        Assert.True(lit.Tinted);
        Assert.False(lit.Dangle);
    }

    [InstallFact]
    public void ADeviceWithAVictimOnItOrAHandWhoseTopIsNoCreatureTintsNothing()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        ObjectState wheel = Chamber(rig);
        Hold(rig.World, goblin);
        Assert.NotNull(HeldCreatureDeviceTint.For(rig.World, rig.Database, Keeper, Rack));

        // 0x004F2000 skips a device whose tile holds a creature in 131.
        CreatureState victim = rig.World.SpawnCreature(rig.Database, goblin.CreatureTypeId, Keeper, Rack);
        victim.Dk2StateId = TortureRules.TorturedState;
        Assert.Null(HeldCreatureDeviceTint.For(rig.World, rig.Database, Keeper, Rack));
        victim.Dk2StateId = CreatureStateMachine.Idle;
        Assert.NotNull(HeldCreatureDeviceTint.For(rig.World, rig.Database, Keeper, Rack));

        // The tested item is the top of the hand, and only a creature takes the arm (class 0).
        rig.World.Player(Keeper).Hand.Add(new HandItem(HandItemKind.Object, wheel.Id + 1000));
        Assert.Null(HeldCreatureDeviceTint.For(rig.World, rig.Database, Keeper, Rack));
    }

    [InstallFact]
    public void TheSpellRefusalIsTakenBeforeTheHeldIconGate()
    {
        // The goblin is in the hand but hidden: its pickup is pending with a deferred drop, so nothing is visibly held.
        (Rig? rig, CreatureState? goblin) = Goblin();
        Assert.True(rig.View.LocalPickups.TryQueue(rig.World, rig.Database, Keeper, new CreatureId(goblin.Id), 0));
        Assert.True(rig.View.LocalPickups.TryQueueDrop(new DropCommand(Keeper, Floor22)));
        Hold(rig.World, goblin);
        Assert.False(rig.View.LocalPickups.HasVisibleItems(rig.World, Keeper));
        Assert.True(PlacementCursor.HandDrop(rig.World, rig.Database, Keeper, Water).NoGo);

        HoverFeedback feedback = rig.Resolve(TileHit(Water));

        // The drop cage's No Go counts for the refusal; the gate then clears the held placement.
        Assert.True(rig.Resolver.SpellRefused);
        Assert.Equal(PlacementFeedback.None, feedback.Placement);
    }

    [InstallFact]
    public void AnOwnPickableCreatureIsStampedTintedSoundedAndTakesThePickupHand()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        var hit = new WorldHoverHit(WorldHoverKind.Creature, Floor22, goblin.Id);
        SoundRequest? expected = CreatureHoverSound.For(rig.World, rig.Database, hit, Keeper);
        Assert.NotNull(expected);

        HoverFeedback feedback = rig.Resolve(hit);

        Assert.Equal(new HoverFeedback(HandCursorKind.Pickup, PlacementFeedback.None, new CreatureQueryTarget(goblin.Id), expected,
            true, false), feedback);
        Assert.Equal(HandCursor.Reach(HandCursorKind.Pickup), feedback.TooltipReach);
        // Off the Hand all but the pickup hand stays: 0x0040C290 sets the hover id in every tool mode (0x0040C076).
        foreach (DungeonToolMode tool in new[] { DungeonToolMode.SellRoom, DungeonToolMode.BuildRoom, DungeonToolMode.CreateImp })
        {
            rig.Tools.StartWith(tool, RoomTypeId.Treasury);
            HoverFeedback armed = rig.Resolve(hit);
            Assert.Equal((tool == DungeonToolMode.CreateImp ? HandCursorKind.SpellPoint : HandCursorKind.Point,
                    new CreatureQueryTarget(goblin.Id), expected, true),
                (armed.Cursor, armed.HoveredCreature, armed.HoverSound, armed.Tinted));
        }
    }

    /// <summary>Q702: Sell over the viewer's trap or door shows its own refund and tints it in place of the pick, whatever stands on it
    /// (0x0040B727-0x0040B78A); another keeper's is nothing to sell, and a running room drag asks the rooms only.</summary>
    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SellPricesAndTintsTheOwnDoorOrTrapUnderWhateverStandsThere(bool door)
    {
        (Rig rig, CreatureState goblin) = Goblin();
        TilePos at = goblin.Tile;
        byte type = door ? (byte)1 : HoverTint.FlashMode1Type;
        int cost = door ? rig.Database.Doors[type].GoldCost : rig.Database.Traps[type].GoldCost;
        ThingProjection.Place(rig.World, rig.Database, [door
            ? new DoorThing(new byte[20]) { X = at.X, Y = at.Y, PlayerId = Keeper.Value, DoorId = type, Unknown_0011 = new byte[3] }
            : new TrapThing(new byte[16]) { X = at.X, Y = at.Y, PlayerId = Keeper.Value, TrapId = type, NumberOfShots = 1 }]);
        int id = door ? rig.World.Doors[^1].Id : rig.World.Traps[^1].Id;
        var hit = new WorldHoverHit(WorldHoverKind.Creature, at, goblin.Id);
        Assert.Null(rig.Resolve(hit).DeviceTint);

        rig.Tools.StartWith(DungeonToolMode.SellRoom, RoomTypeId.Treasury);
        HoverFeedback feedback = rig.Resolve(hit);
        Assert.Equal((true, false, cost / 2), (feedback.Placement.Valid, feedback.Placement.NoGo, feedback.Placement.Price));
        Assert.Equal(new WorldHoverHit(door ? WorldHoverKind.Door : WorldHoverKind.Trap, at, id), feedback.DeviceTint);
        // The Fear Trap is type 8, which tints its blended parts too.
        Assert.Equal(!door, feedback.TintBlended);

        var mine = PlayerInputSnapshot.Capture(rig.View, rig.World, Keeper, rig.Database, at);
        Assert.Equal(new SaleTarget(at, door), mine.Sale);
        Assert.Null(PlayerInputSnapshot.Capture(rig.View, rig.World, PlayerIds.Good, rig.Database, at).Sale);
        Assert.Null(PlacementCursor.SaleThing(rig.World, at, PlayerIds.Good));
        // Worth nothing, it is refused (0x0040B7B4).
        var free = new GameDatabase(rig.Database.Terrain.Values, rig.Database.Rooms.Values, rig.Database.Creatures.Values, rig.Database.Variables,
            objects: rig.Database.Objects.Values, doors: rig.Database.Doors.Values.Select(d => d with { GoldCost = 1 }),
            traps: rig.Database.Traps.Values.Select(t => t with { GoldCost = 1 }));
        PlacementFeedback worthless = PlacementCursor.Sell(rig.World, free, Keeper, at, null);
        Assert.Equal((false, true, 0), (worthless.Valid, worthless.NoGo, worthless.Price));

        rig.Input.Translate(new PlayerIntent(Keeper, PlayerToolMode.SellRoom, at, PointerButtonTransition.Pressed), new PlayerInputSnapshot(false));
        HoverFeedback dragged = rig.Resolve(hit);
        Assert.Null(dragged.DeviceTint);
        Assert.NotEqual(cost / 2, dragged.Placement.Price);
    }

    /// <summary>A door or trap armed (0x0040B3FB, 0x0040B52B) and Query (0x0040BB8C) ask the point every frame, whatever is hovered
    /// or held.</summary>
    [InstallTheory]
    [InlineData(BottomPanelChoiceKind.Door, false)]
    [InlineData(BottomPanelChoiceKind.Door, true)]
    [InlineData(BottomPanelChoiceKind.Trap, false)]
    [InlineData(BottomPanelChoiceKind.Trap, true)]
    [InlineData(null, false)]
    [InlineData(null, true)]
    public void AnArmedDoorTrapOrQueryAlwaysPoints(BottomPanelChoiceKind? armed, bool holding)
    {
        (Rig rig, CreatureState goblin) = Goblin();
        CreatureState other = rig.World.SpawnCreature(rig.Database, goblin.CreatureTypeId, Keeper, new TilePos(1, 1));
        if (holding)
        {
            Hold(rig.World, goblin);
        }

        if (armed is BottomPanelChoiceKind kind)
        {
            byte id = kind == BottomPanelChoiceKind.Door ? rig.Database.Doors.Keys.First() : rig.Database.Traps.Keys.First();
            rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(kind, id), PlayerToolMode.Hand, default),
                rig.Input, null);
        }
        else
        {
            rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, PressFixture.Panel(rig.Database));
        }

        Assert.Equal(HandCursorKind.Point, rig.Resolve(TileHit(Dig)).Cursor);
        Assert.Equal(HandCursorKind.Point, rig.Resolve(TileHit(Floor22)).Cursor);
        Assert.Equal(HandCursorKind.Point, rig.Resolve(new WorldHoverHit(WorldHoverKind.Creature, other.Tile, other.Id)).Cursor);
        Assert.Equal(HandCursorKind.SmallPoint, rig.Resolve(overHud: true).Cursor);
    }

    /// <summary>The pickaxe and the pickup hand stand before the carrying hand (0x0040ADA1), and neither test asks how full the hand is
    /// (0x0040C1E0). Over the dig tile the held icons are not drawn (0x0040AED7); over the creature they are.</summary>
    [InstallFact]
    public void AFullHandStillShowsThePickaxeOverRockAndThePickupHandOverACreature()
    {
        (Rig rig, CreatureState goblin) = Goblin();
        CreatureState other = rig.World.SpawnCreature(rig.Database, goblin.CreatureTypeId, Keeper, new TilePos(1, 1));
        Hold(rig.World, goblin);
        while (rig.World.Player(Keeper).Hand.Count < HandRules.Capacity(rig.Database))
        {
            Hold(rig.World, rig.World.SpawnCreature(rig.Database, goblin.CreatureTypeId, Keeper, Floor22));
        }

        Assert.False(HandRules.CanPickUp(rig.World, rig.Database, other, Keeper));
        HoverFeedback onRock = rig.Resolve(TileHit(Dig));
        Assert.Equal((HandCursorKind.Dig, PlacementIcon.None, new TileRectangle(1, 3, 2, 4)),
            (onRock.Cursor, onRock.Placement.Icon, onRock.Placement.Cage));
        HoverFeedback onCreature = rig.Resolve(new WorldHoverHit(WorldHoverKind.Creature, other.Tile, other.Id));
        Assert.Equal((HandCursorKind.Pickup, PlacementIcon.Held, false), (onCreature.Cursor, onCreature.Placement.Icon, onCreature.Dangle));
        Assert.Equal((HandCursorKind.HoldThing, PlacementIcon.Held),
            (rig.Resolve(TileHit(Floor22)).Cursor, rig.Resolve(TileHit(Floor22)).Placement.Icon));
    }

    /// <summary>A second slap past frame 3 sets the drawn swing back to its first frame (0x0040E5BA-0x0040E5C7).</summary>
    [Fact]
    public void ASecondSlapStartsTheDrawnSwingOver()
    {
        Rig rig = Synthetic();
        var drawn = new HandCursorAnimation();
        int Frame(long at)
        {
            HoverFeedback feedback = rig.Resolve(TileHit(new TilePos(3, 3)), milliseconds: at);
            Assert.Equal(HandCursorKind.Slap, feedback.Cursor);
            return drawn.Advance(feedback.Cursor, at, feedback.Clip);
        }

        rig.Cursor.Play(HandCursorKind.Slap, 1000);
        Assert.Equal(0, Frame(1000));
        Assert.Equal(5, Frame(1190));
        rig.Cursor.Play(HandCursorKind.Slap, 1200);
        Assert.Equal(0, Frame(1200));
        Assert.Equal(14, Frame(1690));
    }

    [InstallFact]
    public void OwnGoldAndSpecialBoxesBothTakeTheUseFinger()
    {
        (Rig? rig, CreatureState _) = Goblin();
        ObjectState gold = rig.World.SpawnObject(rig.Database, 1, Keeper, rig.World.TileIndex(new TilePos(1, 1)));
        byte specialType = rig.Database.Objects.Values.First(o => o.IsSpecial).ObjectId;
        ObjectState special = rig.World.SpawnObject(rig.Database, specialType, Keeper, rig.World.TileIndex(new TilePos(3, 1)));

        HoverFeedback onGold = rig.Resolve(new WorldHoverHit(WorldHoverKind.Object, new TilePos(1, 1), gold.Id));
        Assert.Equal((HandCursorKind.Pickup, true, CreatureQueryTarget.None), (onGold.Cursor, onGold.Tinted, onGold.HoveredCreature));
        Assert.Equal(HandCursorKind.Pickup,
            rig.Resolve(new WorldHoverHit(WorldHoverKind.Object, new TilePos(3, 1), special.Id)).Cursor);
    }

    [InstallFact]
    public void AnOwnStorePileTakesThePickupHandAndAForeignOneDoesNot()
    {
        (Rig? rig, CreatureState _) = Goblin();
        var store = new TilePos(3, 2);
        ref TileState tile = ref rig.World.Tile(store);
        tile.TerrainId = rig.Database.Room(RoomTypeId.Treasury).TerrainId;
        tile.GoldHeld = 500;
        int pile = Assert.Single(new WorldView(rig.Database).Decorations(rig.World), o => WorldView.IsStorePile(o.Id)).Id;
        var hit = new WorldHoverHit(WorldHoverKind.Object, store, pile);

        Assert.Equal(HandCursorKind.Pickup, rig.Resolve(hit).Cursor);
        rig.World.Tile(store).OwnerPlayerId = PlayerIds.Neutral;
        Assert.Equal(HandCursorKind.Point, rig.Resolve(hit).Cursor);
    }

    [InstallFact]
    public void InRoomModeADiggableTileTakesThePickaxeKeepsTheBlueCageAndDrawsNoIcon()
    {
        (Rig? rig, CreatureState _) = Goblin();
        rig.Tools.StartWith(DungeonToolMode.BuildRoom, RoomTypeId.Treasury);

        // The room arm asks the pickaxe there (0x0040B24B-0x0040B266).
        Assert.Equal(HandCursorKind.Dig, rig.Resolve(TileHit(Dig)).Cursor);
        Assert.Equal(HandCursorKind.Point, rig.Resolve(TileHit(new TilePos(3, 3))).Cursor);
        PlacementFeedback onDig = rig.Resolve(TileHit(Dig)).Placement;
        Assert.Equal(new PlacementFeedback(new TileRectangle(1, 3, 2, 4), true, 0, PlacementIcon.None, false, false), onDig);
        // Off a dig tile the room arm runs and prices the tile.
        Assert.Equal(PlacementIcon.PlaceRoom, rig.Resolve(TileHit(new TilePos(3, 3))).Placement.Icon);
    }

    [InstallFact]
    public void TheQueryToolKeepsItsIconAndTheHoverCursorWhileSomethingIsHeld()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        Hold(rig.World, goblin);
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, PressFixture.Panel(rig.Database));

        HoverFeedback feedback = rig.Resolve(TileHit(new TilePos(3, 3)));

        // Neither the held hand (the cursor gate) nor the held icons (HeldIcons' Query gate) replace Query's.
        Assert.Equal(HandCursorKind.Point, feedback.Cursor);
        Assert.Equal(PlacementCursor.Query(), feedback.Placement);
    }

    /// <summary>Tool mode 5 (0x0040CCF7) asks only which special it is; its cage shows over a dig tile only (0x0040C120).</summary>
    [InstallTheory]
    [InlineData(SpecialTargeting.KillCreatures, false, PlacementIcon.Kill)]
    [InlineData(SpecialTargeting.KillCreatures, true, PlacementIcon.Kill)]
    [InlineData(SpecialTargeting.TransferCreature, true, PlacementIcon.Transfer)]
    public void AWaitingSpecialKeepsItsIconWithAnEmptyAndWithAFullHand(byte special, bool full, PlacementIcon icon)
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        if (full)
        {
            Hold(rig.World, goblin);
        }

        rig.Input.ChooseStoredSpecial(Keeper, 8, special, PressFixture.Panel(rig.Database));

        PlacementFeedback floor = rig.Resolve(TileHit(new TilePos(3, 3))).Placement;
        Assert.Equal(icon, floor.Icon);
        Assert.Null(floor.Cage);
        Assert.False(floor.NoGo);
        PlacementFeedback dig = rig.Resolve(TileHit(Dig)).Placement;
        Assert.Equal(icon, dig.Icon);
        Assert.Equal(new TileRectangle(1, 3, 2, 4), dig.Cage);
        Assert.Equal(icon, rig.Resolve(null).Placement.Icon);       // off the map: 0x0040CCF7 asks no hover target
    }

    [InstallFact]
    public void ADoorChoiceKeepsItsIconOverTheHeldOnes()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        Hold(rig.World, goblin);
        byte door = rig.Database.Doors.Keys.First();
        rig.Tools.SelectPanelChoice(new BottomPanelSelection(new BottomPanelChoiceKey(BottomPanelChoiceKind.Door, door),
            PlayerToolMode.Hand, default), rig.Input, null);

        HoverFeedback feedback = rig.Resolve(TileHit(new TilePos(3, 3)));

        Assert.Equal(PlacementIcon.PlaceDoor, feedback.Placement.Icon);
        Assert.Equal(new TileRectangle(3, 3, 4, 4), feedback.Placement.Cage);
    }

    [InstallFact]
    public void TheFullMapHidesTheCageButNotTheHeldIconsWhileOptionsHidesBoth()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        Hold(rig.World, goblin);
        Assert.Equal(new TileRectangle(4, 4, 5, 5), rig.Resolve(TileHit(Water)).Placement.Cage);

        // HeldIcons, with the drop's No Go and no cage.
        rig.Controls.Apply(ClassicHudAction.ToggleFullMap);
        Assert.Equal(new PlacementFeedback(null, false, 0, PlacementIcon.Held, true, true), rig.Resolve(TileHit(Water)).Placement);

        // Only the final held gate, which keeps the empty placement's No Go and affordability.
        rig.Controls.Apply(ClassicHudAction.ToggleFullMap);
        rig.Controls.Apply(ClassicHudAction.ToggleOptions);
        Assert.Equal(new PlacementFeedback(null, false, 0, PlacementIcon.Held, false, false), rig.Resolve(TileHit(Water)).Placement);
    }

    [InstallFact]
    public void TheHoverCageShowsOnAnInnerDigTileOnlyWithoutPossessionOrAModalMenu()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        Assert.Equal(new TileRectangle(1, 3, 2, 4), rig.Resolve(TileHit(Dig)).Placement.Cage);
        Assert.True(rig.Resolve(TileHit(Dig)).Placement.Valid);
        // Not over a plain floor with an empty hand.
        Assert.Null(rig.Resolve(TileHit(new TilePos(3, 3))).Placement.Cage);

        rig.World.Player(Keeper).PossessedCreatureId = goblin.Id;
        Assert.Null(rig.Resolve(TileHit(Dig)).Placement.Cage);
        rig.World.Player(Keeper).PossessedCreatureId = 0;
        rig.Controls.Apply(ClassicHudAction.ToggleFullMap);
        Assert.Null(rig.Resolve(TileHit(Dig)).Placement.Cage);
        rig.Controls.Apply(ClassicHudAction.ToggleFullMap);

        // None on the map's border, though the tile is dig-taggable.
        rig.World.Tile(new TilePos(0, 3)).TerrainId = rig.World.Tile(Dig).TerrainId;
        Assert.Null(rig.Resolve(TileHit(new TilePos(0, 3))).Placement.Cage);
    }

    [InstallFact]
    public void TheHeldThingHangsFromThePointerOnlyInTheOrdinaryHandOffTheGuiAndOffAPickupTarget()
    {
        (Rig? rig, CreatureState? goblin) = Goblin();
        CreatureState other = rig.World.SpawnCreature(rig.Database, goblin.CreatureTypeId, Keeper, new TilePos(1, 1));
        var onTheOther = new WorldHoverHit(WorldHoverKind.Creature, new TilePos(1, 1), other.Id);

        // An empty hand hangs nothing.
        Assert.False(rig.Resolve(TileHit(Floor22)).Dangle);

        Hold(rig.World, goblin);
        Assert.True(rig.Resolve(TileHit(Floor22)).Dangle);
        // Not over something the hand may pick up (0x0040C1E0, 0x0040CBC0).
        Assert.False(rig.Resolve(onTheOther).Dangle);
        // A dig tile clears the bit that shows the held icons too (+0x132E bit 0x08), and the GUI hides both.
        Assert.False(rig.Resolve(TileHit(Dig)).Dangle);
        Assert.False(rig.Resolve(TileHit(Floor22), overHud: true).Dangle);

        // Only mode 0 of 0x0040CAE0 reaches the draw.
        rig.Tools.SelectCorner(ClassicHudAction.SelectQuery, rig.Input, PressFixture.Panel(rig.Database));
        Assert.False(rig.Resolve(TileHit(Floor22)).Dangle);
    }
}
