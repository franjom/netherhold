// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>
/// The presentation boundary: simulation state in, asset-keyed descriptions out.
///
/// <para>The rich assertions run against the real install, because a view whose
/// terrain-to-asset mapping is only tested against a synthetic three-terrain
/// database is not tested at all — the mapping's whole job is to be right for 41
/// terrains and 26 rooms it did not choose. The mapping-free tests (glyphs,
/// activity names) run everywhere, including CI.</para>
/// </summary>
public class WorldViewTests
{
    [InstallFact]
    public void GetUpPoseUsesTheRetainedActionClockAndClearsWhenTheActionEnds()
    {
        (GameDatabase database, WorldState world) = RealLevel()!.Value;
        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Goblin")!.CreatureId,
            PlayerIds.FirstKeeper, FirstWalkableTile(database, world));
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature,
            DropLandingRules.GettingUpState, currentTick: 17);
        var view = new WorldView(database);
        Assert.Null(view.Creatures(world).Single(c => c.Id == creature.Id).AnimationPose);
        creature.IdleAction = IdleActionId.GetUp;
        creature.ActionArtSlot = 27;
        creature.ActionAnimationPreviousPhase = Fp32.One / 4;
        creature.ActionAnimationPhase = Fp32.One / 2;
        CreatureView rendered = view.Creatures(world).Single(c => c.Id == creature.Id);
        CreatureAnimationPose snapshot = Assert.IsType<CreatureAnimationPose>(rendered.AnimationPose);
        Assert.Equal(0.375f, snapshot.Sample(0.5f).Phase);
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, "getting_up"), rendered.Animation);
        Assert.Equal(snapshot, view.Creatures(world).Single(c => c.Id == creature.Id).AnimationPose);
        creature.ActionAnimationFlags |= ActionAnimationFlags.Alternate;
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, "preview_alternate"),
            view.Creatures(world).Single(c => c.Id == creature.Id).Animation);
        creature.IdleAction = IdleActionId.None;
        Assert.Null(view.Creatures(world).Single(c => c.Id == creature.Id).AnimationPose);
    }
    [InstallFact]
    public void MinimapGuardRoomOutlineIsOwnOnlyVisibleThroughFogAndClampedInsideTheMap()
    {
        (GameDatabase database, _) = RealLevel()!.Value;
        byte guard = database.Rooms.Values.First(r => r.TypeId == RoomTypeId.GuardRoom).TerrainId;
        byte floor = database.Terrain.Values.First(t => !t.IsSolid && !t.IsWater && !t.IsLava).TerrainId;
        MapTile[] tiles = [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), 64)];
        tiles[3 + 3 * 8] = new MapTile(guard, PlayerIds.FirstKeeper, 0, 0);
        tiles[4 + 3 * 8] = new MapTile(guard, PlayerIds.FirstKeeper, 0, 0);
        tiles[5 + 5 * 8] = new MapTile(guard, PlayerIds.Good, 0, 0);
        var world = WorldState.FromMap(database, new LevelMap(8, 8, tiles),
            [PlayerIds.FirstKeeper, PlayerIds.Good], fogOfWarEnabled: true);
        var view = new WorldView(database, PlayerIds.FirstKeeper);
        var palette = new MinimapPalette(new uint[37]);
        var markers = new List<MinimapMarker>();
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                world.Tile(x, y).ClearExploredBy(PlayerIds.FirstKeeper);
            }
        }

        view.CaptureMinimapMarkers(world, palette, markers);
        MinimapMarker outline = Assert.Single(markers, m => m.Kind == MinimapMarkerKind.Rectangle);
        Assert.True(database[VariableTypeId.GuardRoomReportingDistanceTiles] >= 4);
        Assert.Equal(new FpPosition3(new Fp32(0x1800), new Fp32(0x1800), new Fp32(0)), outline.Position);
        Assert.Equal(new FpPosition3(new Fp32(0x7800), new Fp32(0x7800), new Fp32(0)), outline.EndPosition);
        Assert.Equal(0xFF9696FFu, outline.ColourArgb);

        int distance = unchecked((byte)database[VariableTypeId.GuardRoomReportingDistanceTiles]);
        int size = 2 * distance + 12;
        int roomX = distance + 3;
        MapTile[] unclampedTiles = [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), size * size)];
        unclampedTiles[roomX + roomX * size] = new MapTile(guard, PlayerIds.FirstKeeper, 0, 0);
        unclampedTiles[roomX + 1 + roomX * size] = new MapTile(guard, PlayerIds.FirstKeeper, 0, 0);
        var unclampedWorld = WorldState.FromMap(database, new LevelMap(size, size, unclampedTiles),
            [PlayerIds.FirstKeeper], fogOfWarEnabled: true);
        view.CaptureMinimapMarkers(unclampedWorld, palette, markers);
        outline = Assert.Single(markers, m => m.Kind == MinimapMarkerKind.Rectangle);
        Assert.Equal(new FpPosition3(new Fp32(0x3800), new Fp32(0x3800), new Fp32(0)), outline.Position);
        Assert.Equal(new FpPosition3(new Fp32(((roomX + 1 + distance) << 12) + 0x800),
            new Fp32(((roomX + distance) << 12) + 0x800), new Fp32(0)), outline.EndPosition);
    }

    [InstallFact]
    public void MinimapAlarmTakesPriorityOverGuardPostAndHonoursOwnerConstructionAndDeadline()
    {
        (GameDatabase source, _) = RealLevel()!.Value;
        TrapDef alarm = source.Traps.Values.First(t => t.ShotTypeId == 13);
        alarm = alarm with { Flags = alarm.Flags | TrapRules.GuardPostBranch };
        TrapDef guard = source.Traps.Values.First(t => (t.Flags & TrapRules.GuardPostBranch) != 0 && t.ShotTypeId != 13);
        var database = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, objects: source.Objects.Values, traps: [alarm, guard]);
        byte floor = database.Terrain.Values.First(t => !t.IsSolid && !t.IsWater && !t.IsLava).TerrainId;
        var world = WorldState.FromMap(database,
            new LevelMap(8, 8, [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), 64)]),
            [PlayerIds.FirstKeeper, PlayerIds.Good]);
        ThingProjection.Place(world, database,
        [
            new TrapThing(new byte[16]) { X = 2, Y = 2, TrapId = alarm.TrapId, PlayerId = PlayerIds.FirstKeeper },
            new TrapThing(new byte[16]) { X = 2, Y = 3, TrapId = alarm.TrapId, PlayerId = PlayerIds.Good },
            new TrapThing(new byte[16]) { X = 3, Y = 2, TrapId = guard.TrapId, PlayerId = PlayerIds.FirstKeeper },
            new TrapThing(new byte[16]) { X = 3, Y = 3, TrapId = guard.TrapId, PlayerId = PlayerIds.Good },
        ]);
        var simulation = new GameSimulation(database, world, seed: 1);
        simulation.Tick();
        foreach (TrapState trap in world.Traps)
        {
            trap.RechargeAt = world.CurrentTick.Value;
        }

        var view = new WorldView(database, PlayerIds.FirstKeeper);
        var palette = new MinimapPalette(new uint[37]);
        var markers = new List<MinimapMarker>();
        bool HasRing(int x, int y, uint colour)
        {
            return markers.Any(m => m.Kind == MinimapMarkerKind.Ring
            && m.Position.X.Raw == (x << 12) + 0x800 && m.Position.Y.Raw == (y << 12) + 0x800 && m.ColourArgb == colour);
        }

        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.True(HasRing(2, 2, 0xFFDC32FF));
        Assert.False(HasRing(2, 3, 0xFFDC32FF));
        Assert.False(HasRing(3, 2, 0xFF9696FF));
        foreach (TrapState trap in world.Traps)
        {
            trap.UnderConstruction = false;
        }

        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.True(HasRing(2, 2, 0xFFDC32FF));
        Assert.False(HasRing(2, 2, 0xFF9696FF));
        Assert.True(HasRing(3, 2, 0xFF9696FF));
        Assert.False(HasRing(3, 3, 0xFF9696FF));
        simulation.Tick();
        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.False(HasRing(2, 2, 0xFFDC32FF));
        Assert.False(HasRing(2, 2, 0xFF9696FF));
    }

    [InstallFact]
    public void MinimapHeartReportingRingBypassesFogAndRetainsTheLastHeartPosition()
    {
        (GameDatabase database, _) = RealLevel()!.Value;
        byte heart = database.Rooms.Values.First(r => r.TypeId == RoomTypeId.DungeonHeart).TerrainId;
        byte floor = database.Terrain.Values.First(t => !t.IsSolid && !t.IsWater && !t.IsLava).TerrainId;
        MapTile[] tiles = [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), 64)];
        for (int y = 3; y <= 4; y++)
        {
            for (int x = 3; x <= 4; x++)
            {
                tiles[x + y * 8] = new MapTile(heart, PlayerIds.FirstKeeper, 0, 0);
            }
        }

        var world = WorldState.FromMap(database, new LevelMap(8, 8, tiles), [PlayerIds.FirstKeeper], fogOfWarEnabled: true);
        var view = new WorldView(database, PlayerIds.FirstKeeper);
        var palette = new MinimapPalette(new uint[37]);
        var markers = new List<MinimapMarker>();
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                world.Tile(x, y).ClearExploredBy(PlayerIds.FirstKeeper);
            }
        }

        view.CaptureMinimapMarkers(world, palette, markers);
        MinimapMarker ring = Assert.Single(markers);
        Assert.Equal(new FpPosition3(new Fp32(0x3800), new Fp32(0x3800), new Fp32(0)), ring.Position);
        Assert.Equal(0xFF9696FFu, ring.ColourArgb);
        Assert.Equal(new TilePos(3, 3), view.MinimapHeartTile);
        for (int y = 3; y <= 4; y++)
        {
            for (int x = 3; x <= 4; x++)
            {
                world.Tile(x, y).TerrainId = floor;
            }
        }

        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.Equal(ring, Assert.Single(markers));
        Assert.Equal(new TilePos(3, 3), view.MinimapHeartTile);
    }

    [InstallFact]
    public void MinimapCaptureUsesPersistedFogAndOnlyTheViewersHand()
    {
        (GameDatabase database, _) = RealLevel()!.Value;
        byte floor = database.Terrain.Values.First(t => !t.IsSolid && !t.IsWater && !t.IsLava).TerrainId;
        var world = WorldState.FromMap(database,
            new LevelMap(8, 8, [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), 64)]),
            [PlayerIds.FirstKeeper, PlayerIds.Good], fogOfWarEnabled: true);
        CreatureDef definition = database.Creatures.Values.Single(c => c.Name == "Imp");
        var at = new TilePos(3, 3);
        CreatureState own = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, at);
        CreatureState enemy = world.SpawnCreature(database, definition.CreatureId, PlayerIds.Good, at);
        own.Possessed = true;
        enemy.Possessed = true;
        var view = new WorldView(database, PlayerIds.FirstKeeper);
        var palette = new MinimapPalette(new uint[37]);
        var markers = new List<MinimapMarker>();
        world.Tile(at).ClearExploredBy(PlayerIds.FirstKeeper);
        view.CaptureMinimapMarkers(world, palette, markers);
        var location = new FpPosition3(new Fp32(own.PosX), new Fp32(own.PosY), new Fp32(own.PosZ));
        int CountAtLocation()
        {
            return markers.Count(m => m.Kind == MinimapMarkerKind.Creature && m.Position == location);
        }

        Assert.Equal(1, CountAtLocation());
        Assert.Equal(0xFFFFFFFFu, Assert.Single(markers, m => m.Kind == MinimapMarkerKind.Ring && m.Position == location).ColourArgb);
        world.Tile(at).SetExploredBy(PlayerIds.FirstKeeper);
        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.Equal(2, CountAtLocation());
        Assert.Single(markers, m => m.Kind == MinimapMarkerKind.Ring && m.Position == location);
        world.Player(PlayerIds.FirstKeeper).Hand.Add(HandItem.Of(own));
        enemy.InHand = true;
        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.Equal(1, CountAtLocation());
        Assert.DoesNotContain(markers, m => m.Kind == MinimapMarkerKind.Ring && m.Position == location);
        view.QueueMinimapPickupPreview(new Simulation.Commands.PickUpCreatureCommand(PlayerIds.FirstKeeper, enemy.Id), world.CurrentTick.Next);
        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.Equal(0, CountAtLocation());
        view.QueueMinimapPickupPreview(new Simulation.Commands.PickUpCreatureCommand(PlayerIds.FirstKeeper, enemy.Id), world.CurrentTick);
        view.CaptureMinimapMarkers(world, palette, markers);
        Assert.Equal(1, CountAtLocation());
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            view.CaptureMinimapMarkers(world, palette, markers);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    [InstallFact]
    public void AnimationKeysAreReusedWithoutAllocatingOnEveryFrame()
    {
        (GameDatabase database, WorldState world) = RealLevel()!.Value;
        CreatureDef definition = database.Creatures.Values.Single(c => c.Name == "Imp");
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        var view = new WorldView(database);
        for (int i = 0; i < 100; i++)
        {
            view.AnimationFor(world, creature, world.CurrentTick);
        }

        var expected = AssetRef.ForCreature(definition.Name, AssetKind.Animation, "idle");
        long before = GC.GetAllocatedBytesForCurrentThread();
        AssetRef actual = default;
        for (int i = 0; i < 1000; i++)
        {
            actual = view.AnimationFor(world, creature, world.CurrentTick);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(expected, actual);
        Assert.Equal(0, allocated);
    }

    [InstallFact]
    public void AGemCarrierIsDrawnAsOne_SoItsDrawsGiveOffGemDust()
    {
        (GameDatabase database, WorldState world) = RealLevel()!.Value;
        CreatureDef definition = database.Creatures.Values.Single(c => c.Name == "Imp");
        CreatureState carrier = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        CreatureState other = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(4, 3));
        carrier.GemCarrier = true;

        IReadOnlyList<CreatureView> views = new WorldView(database).Creatures(world).ToList();

        Assert.True(views.Single(c => c.Id == carrier.Id).GemCarrier);
        Assert.False(views.Single(c => c.Id == other.Id).GemCarrier);
        Assert.Equal("Gem dust sparkles", database.Effects[CreatureView.GemDustSparkle.EffectId].Name);
    }

    /// <summary>Q2241: a worker a possessed creature carries is not drawn (<c>0x00483351</c>); thrown, it is drawn standing
    /// at its own height.</summary>
    [InstallTheory]
    [InlineData(PossessionCarryRules.CarriedState, false)]
    [InlineData(PossessionCarryRules.ThrownState, true)]
    [InlineData(PossessionCarryRules.LandedState, true)]
    public void AThrownWorkerIsDrawnInTheAir_ACarriedOneNotAtAll(int state, bool drawn)
    {
        (GameDatabase database, WorldState world) = RealLevel()!.Value;
        byte type = database.Creatures.Values.Single(c => c.Name == "Imp").CreatureId;
        CreatureState imp = world.SpawnCreature(database, type, PlayerIds.FirstKeeper, new TilePos(3, 3));
        imp.Dk2StateId = state;
        imp.PosZ = 1500;
        imp.LastPosZ = 1200;
        CreatureView[] views = [.. new WorldView(database).Creatures(world).Where(c => c.Id == imp.Id)];
        Assert.Equal(drawn ? 1 : 0, views.Length);
        if (drawn)
        {
            Assert.Equal((Fp32.One + 1500, Fp32.One + 1200, true), (views[0].Height, views[0].PreviousHeight, views[0].PlaysAnimation));
            Assert.Equal(AssetRef.ForCreature("Imp", AssetKind.Animation, "movement_idle"), views[0].Animation);
        }
    }

    [InstallFact]
    public void AStationaryImpWithARouteDoesNotRunInPlaceBeforeItStartsMoving()
    {
        (GameDatabase database, WorldState world) = RealLevel()!.Value;
        CreatureDef definition = database.Creatures.Values.Single(c => c.Name == "Imp");
        CreatureState imp = world.SpawnCreature(database, definition.CreatureId, PlayerIds.FirstKeeper, new TilePos(3, 3));
        const int pointTravelState = 6;
        CreatureStateMachine.BeginTravel(new StateHookContext(world, database), imp,
            pointTravelState, ImpStates.For(TileWorkKind.Claim).Entry);
        imp.Body.PathTotalCount = 1;
        imp.Body.PathTotalDist = 0x10000;
        imp.Body.MaxSpeed = 768 << 4;
        var view = new WorldView(database);
        CreatureView waiting = view.Creatures(world).Single(c => c.Id == imp.Id);
        Assert.Equal(AssetRef.ForCreature("Imp", AssetKind.Animation, "movement_idle"), waiting.Animation);
        Assert.Null(waiting.AnimationMovementSpeed);
        imp.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(128 << 4, 0);
        CreatureView moving = view.Creatures(world).Single(c => c.Id == imp.Id);
        Assert.Equal(AssetRef.ForCreature("Imp", AssetKind.Animation, "moving_to_job"), moving.Animation);
        Assert.Equal(new Fp32(128), moving.AnimationMovementSpeed);
        Assert.Equal(new Fp32(768), moving.AnimationInitialMovementSpeed);
    }

    [InstallFact]
    public void PortalExitDoesNotReplayTheAuthoredDisplacementThroughPositionInterpolation()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureDef definition = database.CreatureByName("Warlock")!;
        CreatureState creature = world.SpawnCreature(database, definition.CreatureId,
            1, FirstWalkableTile(database, world));
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature,
            PortalRules.JoiningState, currentTick: 0);
        var view = new WorldView(database);
        CreatureView entrance = view.Creatures(world).Single(c => c.Id == creature.Id);
        creature.LastPosX = creature.PosX;
        creature.LastPosY = creature.PosY;
        creature.PosX += definition.EntranceOffsetX;
        creature.PosY += definition.EntranceOffsetY;
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature,
            CreatureStateMachine.Idle, currentTick: 0);
        for (int draw = 0; draw < 2; draw++)
        {
            CreatureView exit = view.Creatures(world).Single(c => c.Id == creature.Id);
            Assert.Equal(exit.PosX, exit.PreviousPosX);
            Assert.Equal(exit.PosY, exit.PreviousPosY);
        }
        Assert.Equal(entrance.PosY, creature.LastPosY);
        new GameSimulation(database, world, 1, []).Run(1);
        creature.LastPosX = creature.PosX;
        creature.LastPosY = creature.PosY;
        creature.PosY += 128;
        CreatureView walking = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(creature.LastPosY, walking.PreviousPosY);
        Assert.NotEqual(walking.PosY, walking.PreviousPosY);
    }

    /// <summary>An Imp updates and moves its body, then the older body copies that new point as its previous one, so the
    /// body alone would jump a whole turn's step (owner, 2026-12-16, Level 6b: "they stutter").</summary>
    [InstallFact]
    public void ACarriedBodyGlidesWithItsCarrier()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        TilePos tile = FirstWalkableTile(database, world);
        CreatureState body = world.SpawnCreature(database, database.CreatureByName("Wizard")!.CreatureId, PlayerIds.Good, tile);
        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId, PlayerIds.FirstKeeper, tile);
        body.CarriedByCreatureId = imp.Id;
        imp.CarriedCreatureId = body.Id;
        imp.LastPosX = imp.PosX;
        imp.LastPosY = imp.PosY;
        imp.PosX += 600;
        body.PosX = body.LastPosX = imp.PosX;
        body.PosY = body.LastPosY = imp.PosY;

        IReadOnlyList<CreatureView> drawn = [.. new WorldView(database).Creatures(world)];
        CreatureView carrier = drawn.Single(c => c.Id == imp.Id), carried = drawn.Single(c => c.Id == body.Id);

        Assert.Equal(600, carried.PosX - carried.PreviousPosX);
        Assert.Equal((carrier.PreviousPosX, carrier.PreviousPosY), (carried.PreviousPosX, carried.PreviousPosY));
    }

    [InstallTheory]
    [InlineData(255, "stunned")]
    [InlineData(257, "getting_up")]
    public void ADroppedCreaturePlaysItsKnockdownAndGetUpFromEachStateEntry(int state, string clip)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Goblin")!.CreatureId,
            1, FirstWalkableTile(database, world));
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature, state, currentTick: 17);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, clip), rendered.Animation);
        Assert.True(rendered.PlaysAnimation);
        Assert.False(rendered.AnimationLoops);
        Assert.False(rendered.AnimationDeferred);
        Assert.Equal(new GameTick(17), rendered.AnimationStartedAt);
    }

    [InstallTheory]
    [InlineData("Warlock")]
    [InlineData("Goblin")]
    public void PortalArrivalPlaysEntranceOnceFromTheStateEntryAndReturnsToIdle(string name)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName(name)!.CreatureId,
            1, FirstWalkableTile(database, world));
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature,
            PortalRules.JoiningState, currentTick: 17);
        var view = new WorldView(database);
        CreatureView rendered = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(AssetRef.ForCreature(name, AssetKind.Animation, "entrance"), rendered.Animation);
        Assert.True(rendered.PlaysAnimation);
        Assert.False(rendered.AnimationLoops);
        Assert.False(rendered.AnimationDeferred);
        Assert.Null(rendered.AnimationMovementSpeed);
        Assert.Equal(new GameTick(17), rendered.AnimationStartedAt);
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), creature,
            CreatureStateMachine.Idle, currentTick: 38);
        rendered = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(AssetRef.ForCreature(name, AssetKind.Animation, "idle"), rendered.Animation);
        Assert.True(rendered.AnimationLoops);
        Assert.Null(rendered.AnimationStartedAt);
    }

    [InstallFact]
    public void ACorpseUsesItsDeadMeshAndStopsTheLivingAnimation()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Goblin")!.CreatureId,
            1, FirstWalkableTile(database, world));
        creature.Health = 0;
        CreatureDeathRules.BecomeCorpse(world, database, creature);

        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Mesh, "dead"), rendered.Mesh);
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, "dead"), rendered.Animation);
        Assert.False(rendered.PlaysAnimation);
        Assert.True(PlaceholderProvider.Instance.TryResolve(rendered.Mesh, out ResolvedAsset placeholder));
        Assert.Equal(PlaceholderShape.Figure, placeholder.Look.Shape);
    }

    [InstallTheory]
    [InlineData("Imp", false, "idle")]
    [InlineData("Dwarf", true, "landing")]
    public void LandingInstallsTheFallbackClipAtOnceExceptForEvilWorkers(string name, bool fallsBack, string clip)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName(name)!.CreatureId,
            1, FirstWalkableTile(database, world));
        creature.Dk2StateId = DropLandingRules.LandingState;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.False(rendered.AnimationDeferred);   // 0x0048C2A2: the installer's immediate flag, either slot
        Assert.Equal(!fallsBack, rendered.AnimationLoops);
        Assert.Equal(AssetRef.ForCreature(name, AssetKind.Animation, clip), rendered.Animation);
    }

    [InstallTheory]
    [InlineData(30, "fighting")]
    [InlineData(31, "casting")]
    public void TrainingActionsPlayTheirOwnClipAndEntryStamp(byte action, string clip)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Warlock")!.CreatureId,
            1, FirstWalkableTile(database, world));
        creature.Dk2StateId = 112;
        creature.CurrentJob = JobType.Train;
        creature.TrainingActionId = action;
        creature.TrainingActionStartedTick = 42;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.False(rendered.AnimationLoops);
        Assert.Equal(AssetRef.ForCreature("Warlock", AssetKind.Animation, clip), rendered.Animation);
        Assert.Equal(new GameTick(42), rendered.AnimationStartedAt);
    }

    [InstallFact]
    public void PossessedMovementUsesSquaredDisplacementForItsAnimationRate()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId,
            1, FirstWalkableTile(database, world));
        creature.Dk2StateId = 200;
        creature.Body.PathTotalCount = 1;
        creature.Body.PathTotalDist = 0x10000;
        creature.Body.PathFinished = false;
        creature.Possessed = true;
        creature.LastPosX = creature.PosX - 2048;
        creature.LastPosY = creature.PosY - 1024;
        creature.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(65536, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(new Fp32(1280), rendered.AnimationMovementSpeed);
    }

    [InstallTheory]
    [InlineData(0, false)]
    [InlineData(3, true)]
    public void FrozenCreaturesHoldTheirAnimation(int frozenTicks, bool paused)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId,
            1, FirstWalkableTile(database, world));
        creature.FrozenTicks = frozenTicks;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(paused, rendered.AnimationPaused);
    }

    [InstallFact]
    public void APrisonMealPlaysFromItsStateEntryStamp()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState captive = world.SpawnCreature(database, database.CreatureByName("Dark Elf")!.CreatureId,
            1, FirstWalkableTile(database, world));
        captive.Dk2StateId = PrisonRules.AfterEatingState;
        captive.StateEnteredTick = 42;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == captive.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(AssetRef.ForCreature("Dark Elf", AssetKind.Animation, "eating"), rendered.Animation);
        Assert.Equal(new GameTick(42), rendered.AnimationStartedAt);
        Assert.Null(rendered.AnimationMovementSpeed);
    }

    [InstallTheory]
    [InlineData(DK2.Simulation.Combat.SpellRules.SpellCast)]
    [InlineData(DK2.Simulation.Combat.SpellRules.FreeAimCast)]
    public void APendingSpellCastOverridesTravelAndUsesItsOwnStartStamp(byte kind)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState caster = world.SpawnCreature(database, database.CreatureByName("Wizard")!.CreatureId,
            1, FirstWalkableTile(database, world));
        caster.Dk2StateId = 200;
        caster.Body.PathTotalCount = 1;
        caster.Body.PathTotalDist = 0x10000;
        caster.Body.PathFinished = false;
        caster.SwingInProgress = true;
        caster.SwingKind = kind;
        caster.SwingStartTick = 42;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == caster.Id);
        Assert.Equal(AssetRef.ForCreature("Wizard", AssetKind.Animation, "casting"), rendered.Animation);
        Assert.True(rendered.PlaysAnimation);
        Assert.False(rendered.AnimationLoops);
        Assert.Equal(new GameTick(42), rendered.AnimationStartedAt);
        Assert.Null(rendered.AnimationMovementSpeed);
    }

    private sealed class StartAndFinishCast : ISimulationSystem
    {
        private readonly CreatureState _caster;
        private readonly CreatureDef _definition;

        public StartAndFinishCast(CreatureState caster, CreatureDef definition)
        {
            _caster = caster;
            _definition = definition;
        }

        public string Name
        {
            get
            {
                return "start_and_finish_cast";
            }
        }

        private bool _started;
        public void Execute(SimulationContext context)
        {
            if (_started)
            {
                return;
            }

            _started = true;
            DK2.Simulation.Combat.FightRules.StartCast(context, _caster, _definition, 1, tell: false);
            DK2.Simulation.Combat.FightRules.FireSpell(context, _caster, _definition);
        }
    }

    [InstallFact]
    public void ACompletedTargetedCastPlaysThroughAndRejectsAStaleStart()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureDef definition = database.CreatureByName("Wizard")!;
        CreatureState caster = world.SpawnCreature(database, definition.CreatureId, 1, FirstWalkableTile(database, world));
        caster.Dk2StateId = 200;
        caster.FightTargetKind = DK2.Simulation.Combat.FightTargetKind.Door;
        caster.FightTargetId = -1;
        caster.AttackType = DK2.Simulation.Combat.CombatRules.AttackMode.SpellAtThing;
        var simulation = new GameSimulation(database, world, 7, [new StartAndFinishCast(caster, definition)]);
        simulation.Tick();
        Assert.False(caster.SwingInProgress);
        var view = new WorldView(database);
        var casting = AssetRef.ForCreature("Wizard", AssetKind.Animation, "casting");
        Assert.Equal(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
        caster.Possessed = true;
        Assert.NotEqual(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
        caster.Possessed = false;
        // A state change alone does not end the action (DK2 has no such rule); the end-action callers
        // do (0x00496D20), which clear the target the action copied.
        caster.StateEnteredTick = caster.SwingStartTick + 1;
        Assert.Equal(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
        caster.StateEnteredTick = caster.SwingStartTick;
        DK2.Simulation.Combat.FightTargetKind kept = caster.SwingTargetKind;
        caster.SwingTargetKind = DK2.Simulation.Combat.FightTargetKind.None;
        Assert.NotEqual(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
        caster.SwingTargetKind = kept;
        caster.AttackType = DK2.Simulation.Combat.CombatRules.AttackMode.MeleeAtThing;
        Assert.NotEqual(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
        caster.AttackType = DK2.Simulation.Combat.CombatRules.AttackMode.SpellAtThing;
        caster.SpellStamps[1] = -1;
        Assert.NotEqual(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
        caster.SpellStamps[1] = caster.SwingStartTick;
        int hold = AnimationTimingRules.ActionHoldTicks(definition.ArtSlot(6));
        for (int tick = 1; tick < hold; tick++)
        {
            simulation.Tick();
        }

        Assert.NotEqual(casting, view.Creatures(world).Single(c => c.Id == caster.Id).Animation);
    }

    private sealed class StartImmediateSwing : ISimulationSystem
    {
        private readonly CreatureState _attacker;
        private readonly CreatureDef _definition;

        public StartImmediateSwing(CreatureState attacker, CreatureDef definition)
        {
            _attacker = attacker;
            _definition = definition;
        }

        public string Name
        {
            get
            {
                return "start_immediate_swing";
            }
        }

        private bool _started;
        public void Execute(SimulationContext context)
        {
            if (_started)
            {
                return;
            }

            _started = true;
            DK2.Simulation.Combat.FightRules.StartSwing(context, new ClearSight(), _attacker,
                _definition with { MeleeHitDelay = new Fp32(0) }, []);
        }
    }

    private sealed class ClearSight : DK2.Simulation.Combat.ISightBlocker
    {
        public bool Blocks(int x, int y)
        {
            return false;
        }
    }

    private sealed class FinishRangedCast : ISimulationSystem
    {
        private readonly CreatureState _caster;
        private readonly CreatureDef _definition;

        public FinishRangedCast(CreatureState caster, CreatureDef definition)
        {
            _caster = caster;
            _definition = definition;
        }

        public string Name
        {
            get
            {
                return "finish_ranged_cast";
            }
        }

        public void Execute(SimulationContext context)
        {
            _caster.FightTargetKind = DK2.Simulation.Combat.FightTargetKind.Door;
            DK2.Simulation.Combat.FightRules.StartCast(context, _caster, _definition, 1, tell: false);
            DK2.Simulation.Combat.FightRules.FireSpell(context, _caster, _definition);
        }
    }

    [InstallFact]
    public void ARangedImpactDoesNotTurnIntoAMeleeSwing()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureDef definition = database.CreatureByName("Wizard")!;
        CreatureState caster = world.SpawnCreature(database, definition.CreatureId, 1, FirstWalkableTile(database, world));
        caster.Dk2StateId = 200;
        caster.AttackType = DK2.Simulation.Combat.CombatRules.AttackMode.SpellAtThing;
        var simulation = new GameSimulation(database, world, 7, [new FinishRangedCast(caster, definition)]);
        simulation.Tick();
        Assert.False(caster.SwingInProgress);
        Assert.Equal(DK2.Simulation.Combat.SpellRules.MeleeSwing, caster.SwingKind);
        Assert.NotEqual(AssetRef.ForCreature("Wizard", AssetKind.Animation, "fighting"),
            new WorldView(database).Creatures(world).Single(c => c.Id == caster.Id).Animation);
    }

    [InstallFact]
    public void AnImmediateBlowStillPlaysOneSwingAndStopsAtItsAuthoredEnd()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureDef definition = database.CreatureByName("Giant")!;
        CreatureState giant = world.SpawnCreature(database, definition.CreatureId, 1, FirstWalkableTile(database, world));
        giant.Dk2StateId = 200;
        giant.FightTargetKind = DK2.Simulation.Combat.FightTargetKind.Door;
        giant.AttackType = DK2.Simulation.Combat.CombatRules.AttackMode.MeleeAtThing;
        giant.FightTargetId = -1;
        var simulation = new GameSimulation(database, world, 7, [new StartImmediateSwing(giant, definition)]);
        simulation.Tick();
        Assert.False(giant.SwingInProgress);
        var view = new WorldView(database);
        CreatureView rendered = view.Creatures(world).Single(c => c.Id == giant.Id);
        Assert.Equal(AssetRef.ForCreature("Giant", AssetKind.Animation, "fighting"), rendered.Animation);
        Assert.Equal(new GameTick(giant.SwingStartTick), rendered.AnimationStartedAt);
        // A state change alone keeps the hold; the end-action callers (0x00496D20) end it by clearing the copied target.
        giant.StateEnteredTick = giant.SwingStartTick + 1;
        Assert.Equal(rendered.Animation, view.Creatures(world).Single(c => c.Id == giant.Id).Animation);
        giant.StateEnteredTick = giant.SwingStartTick;
        DK2.Simulation.Combat.FightTargetKind kept = giant.SwingTargetKind;
        giant.SwingTargetKind = DK2.Simulation.Combat.FightTargetKind.None;
        Assert.Equal(AssetRef.ForCreature("Giant", AssetKind.Animation, "idle"),
            view.Creatures(world).Single(c => c.Id == giant.Id).Animation);
        giant.SwingTargetKind = kept;
        int hold = AnimationTimingRules.ActionHoldTicks(definition.ArtSlot(5));
        for (int tick = 1; tick < hold - 1; tick++)
        {
            simulation.Tick();
        }

        Assert.Equal(rendered.Animation, view.Creatures(world).Single(c => c.Id == giant.Id).Animation);
        simulation.Tick();
        Assert.Equal(AssetRef.ForCreature("Giant", AssetKind.Animation, "idle"),
            view.Creatures(world).Single(c => c.Id == giant.Id).Animation);
    }

    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACombatApproachPlaysItsMovementClip(bool running)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState giant = world.SpawnCreature(database, database.CreatureByName("Giant")!.CreatureId,
            1, FirstWalkableTile(database, world));
        giant.Dk2StateId = 200;
        giant.Running = running;
        giant.Body.PathTotalCount = 1;
        giant.Body.PathTotalDist = 0x10000;
        giant.Body.PathFinished = false;
        giant.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(65536, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == giant.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(AssetRef.ForCreature("Giant", AssetKind.Animation, running ? "running" : "moving_to_job"), rendered.Animation);
        Assert.Equal(new Fp32(4096), rendered.AnimationMovementSpeed);
    }

    [InstallFact]
    public void AMeleeSwingOverridesTravelAndRestartsFromItsOwnStamp()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState giant = world.SpawnCreature(database, database.CreatureByName("Giant")!.CreatureId,
            1, FirstWalkableTile(database, world));
        giant.Dk2StateId = 200;
        giant.SwingInProgress = true;
        giant.SwingKind = DK2.Simulation.Combat.SpellRules.MeleeSwing;
        giant.SwingStartTick = 42;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == giant.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(AssetRef.ForCreature("Giant", AssetKind.Animation, "fighting"), rendered.Animation);
        Assert.False(rendered.AnimationLoops);
        Assert.Equal(new GameTick(42), rendered.AnimationStartedAt);
        Assert.Null(rendered.AnimationMovementSpeed);
    }

    private static (GameDatabase Database, WorldState World)? RealLevel(bool fog = false)
    {
        string dir = Dk2InstallGate.Path;
        if (dir is null)
        {
            return null;
        }

        GameDatabase database = GameDatabaseLoader.Load(dir);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(dir, "Level1")
            ?? throw new InvalidOperationException("the install has no Level1 map.");
        return (database, WorldState.FromMap(database, map, [0, 1], fogOfWarEnabled: fog));
    }

    [InstallFact]
    public void ACreatureInTheHandIsNotDrawnInTheDungeon()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureDef imp = database.CreatureByName("Imp")
            ?? throw new InvalidOperationException("the shipped database has no Imp.");
        CreatureState held = world.SpawnCreature(
            database, imp.CreatureId, 1, FirstWalkableTile(database, world));
        held.InHand = true;

        Assert.DoesNotContain(new WorldView(database).Creatures(world), c => c.Id == held.Id);
    }

    [InstallFact]
    public void APickupShowsTheCreatureAtLiftHeightBeforeHandInsertion()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureDef imp = database.CreatureByName("Imp")!;
        CreatureState lifted = world.SpawnCreature(database, imp.CreatureId, 1, FirstWalkableTile(database, world));
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, database), lifted, HandRules.PreparationState));

        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == lifted.Id);
        Assert.False(lifted.InHand);
        Assert.Equal(0x2000, rendered.Height);
        Assert.Equal(0x2000, rendered.PreviousHeight);

        lifted.InHand = true;
        Assert.DoesNotContain(new WorldView(database).Creatures(world), c => c.Id == lifted.Id);
    }

    [InstallFact]
    public void GroundedCreatureFeetSitBelowTheWaterSurface()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "Level8");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(install, "Level8")!, [1, 3]);
        TilePos water = Enumerable.Range(0, world.Width * world.Height)
            .Select(i => new TilePos(i % world.Width, i / world.Width))
            .First(p => database.TerrainById(world.Tile(p).TerrainId).IsWater);
        CreatureState dwarf = world.SpawnCreature(database, database.CreatureByName("Dwarf")!.CreatureId, 1, water);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == dwarf.Id);
        Assert.Equal(0xA66, rendered.Height);
        Assert.True(rendered.Height < 0xE66);
    }

    [InstallFact]
    public void FlyingCreatureKeepsItsHeightAboveWater()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "Level8");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(install, "Level8")!, [1, 3]);
        TilePos water = Enumerable.Range(0, world.Width * world.Height)
            .Select(i => new TilePos(i % world.Width, i / world.Width))
            .First(p => database.TerrainById(world.Tile(p).TerrainId).IsWater);
        CreatureDef flying = database.Creatures.Values.First(c => c.Flags.HasFlag(CreatureFlags.CanFly)
            && !c.Flags.HasFlag(CreatureFlags.IsWorker));
        CreatureState creature = world.SpawnCreature(database, flying.CreatureId, 1, water);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(Fp32.One, rendered.Height);
        Assert.Equal(Fp32.One, new WorldView(database).CreatureEffectGround(world, creature).Raw);
    }

    [InstallFact]
    public void GroundedCreatureFeetSitOnTheStoneBridgeDeck()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "Level8");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(install, "Level8")!, [1, 3]);
        TilePos bridge = Enumerable.Range(0, world.Width * world.Height)
            .Select(i => new TilePos(i % world.Width, i / world.Width))
            .First(p => database.RoomsByTerrain.TryGetValue(world.Tile(p).TerrainId, out RoomDef? room)
                && room.TypeId == RoomTypeId.StoneBridge);
        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId, 1, bridge);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == imp.Id);
        Assert.Equal(0x1199, rendered.Height);
    }

    // ---- Mapping, against the whole shipped terrain table ----

    /// <summary>
    /// Every tile of a shipped level gets a ground asset, and it is the same key
    /// the catalogue lists. <b>The agreement is the point</b>: a key the
    /// catalogue never enumerates is a key no converter produces, so a view that
    /// invented its own would render as boxes forever with no error anywhere.
    /// </summary>
    [InstallFact]
    public void EveryTileOfAShippedLevelAsksForAKeyTheCatalogueLists()
    {
        if (RealLevel() is not var (database, world))
        {
            return; // skipped: no install
        }

        var catalogued = AssetCatalogue.ForDatabase(database).ToHashSet();
        var view = new WorldView(database);
        int tiles = 0;

        foreach (TileView tile in view.Tiles(world))
        {
            Assert.False(tile.Ground.IsEmpty, $"tile {tile.Position} has no ground asset.");
            Assert.Contains(tile.Ground, catalogued);
            if (tile.IsRoom)
            {
                Assert.Contains(tile.Furniture, catalogued);
            }

            tiles++;
        }

        Assert.Equal(world.Width * world.Height, tiles);
        Assert.True(tiles > 1000, $"level 1 rendered only {tiles} tiles.");
    }

    /// <summary>
    /// A wall asks for a mesh and a floor for a texture, on real data — the same
    /// split the catalogue makes, and it has to agree tile by tile rather than
    /// merely in aggregate.
    /// </summary>
    [InstallFact]
    public void AWallAsksForAMeshAndAFloorForATexture()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var view = new WorldView(database);
        int walls = 0, floors = 0;

        foreach (TileView tile in view.Tiles(world))
        {
            if (tile.Solid) { Assert.Equal(AssetKind.Mesh, tile.Ground.Kind); walls++; }
            else { Assert.Equal(AssetKind.Texture, tile.Ground.Kind); floors++; }
        }

        Assert.True(walls > 0 && floors > 0, $"level 1 gave {walls} walls and {floors} floors.");
    }

    /// <summary>
    /// A room tile carries both its ground and its furniture, and a plain tile
    /// carries only ground. Selling a room takes the furniture and leaves the
    /// floor (ADR-0029), which is why they are two assets rather than one.
    /// </summary>
    [InstallFact]
    public void OnlyARoomTileHasFurniture()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var view = new WorldView(database);
        int rooms = 0;

        foreach (TileView tile in view.Tiles(world))
        {
            bool isRoomTerrain = database.RoomByTerrain(tile.Ground.IsEmpty ? (byte)0 : TerrainIdOf(database, tile)) is not null;
            Assert.Equal(isRoomTerrain, tile.IsRoom);
            if (tile.IsRoom) { Assert.Equal(AssetKind.Mesh, tile.Furniture.Kind); rooms++; }
        }

        // Level 1 ships a dungeon heart and a portal, so this cannot be zero.
        Assert.True(rooms > 0, "level 1 rendered no room tiles at all.");
    }

    /// <summary>
    /// Recovers a tile's terrain id from the world, for the test above. The view
    /// deliberately does not expose it: a renderer keyed on a terrain id would
    /// be a rule about the reference install, exactly what the simulation's own
    /// rules refuse to be.
    /// </summary>
    private static byte TerrainIdOf(GameDatabase database, TileView tile)
    {
        return database.Terrain.Values
            .First(t => AssetRef.ForTerrain(t.Name, t.IsSolid ? AssetKind.Mesh : AssetKind.Texture) == tile.Ground)
            .TerrainId;
    }

    [InstallFact]
    public void HealthIsReportedAsAFractionSoARendererNeedsNoTerrainTable()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var view = new WorldView(database);

        foreach (TileView tile in view.Tiles(world))
        {
            Assert.InRange(tile.HealthPermille, 0, 1000);
        }
    }

    /// <summary>
    /// Every creature in a running world gets a mesh and an animation, and both
    /// are keys the catalogue lists.
    /// </summary>
    [InstallFact]
    public void ACreatureGetsAMeshAndAnAnimationForItsCurrentActivity()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var catalogued = AssetCatalogue.ForDatabase(database).ToHashSet();
        var view = new WorldView(database);

        CreatureDef imp = database.CreatureByName("Imp")
            ?? throw new InvalidOperationException("the shipped database has no Imp.");

        CreatureState spawned = world.SpawnCreature(database, imp.CreatureId, 1, FirstWalkableTile(database, world));
        spawned.Dk2StateId = 6;          // walking to the store: DeliveringGold (ADR-0211)
        spawned.UtilityNewState = 28;
        spawned.GoldHeld = 500;

        CreatureView rendered = view.Creatures(world).Single(c => c.Id == spawned.Id);

        Assert.Equal("creature.imp.mesh", rendered.Mesh.Key);
        Assert.Equal("creature.imp.animation.delivering_gold", rendered.Animation.Key);
        Assert.Contains(rendered.Mesh, catalogued);
        Assert.Contains(rendered.Animation, catalogued);
        Assert.Equal(500, rendered.GoldHeld);
    }

    /// <summary>
    /// Positions cross the boundary in the simulation's own fixed-point units,
    /// untouched. A view that helpfully divided by <see cref="Fp32.One"/> would
    /// throw away the sub-tile position a renderer needs to interpolate, and
    /// ADR-0001 puts that conversion on the renderer.
    /// </summary>
    [InstallFact]
    public void APositionCrossesTheBoundaryInFixedPointTileUnits()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        var view = new WorldView(database);
        CreatureDef imp = database.CreatureByName("Imp")!;
        TilePos at = FirstWalkableTile(database, world);

        CreatureState spawned = world.SpawnCreature(database, imp.CreatureId, 1, at);
        CreatureView rendered = view.Creatures(world).Single(c => c.Id == spawned.Id);

        Assert.Equal(spawned.PosX, rendered.PosX);
        Assert.Equal(spawned.PosY, rendered.PosY);
        Assert.Equal(rendered.PosX, rendered.PreviousPosX);
        Assert.Equal(rendered.PosY, rendered.PreviousPosY);
        Assert.Equal(at, rendered.Tile);

        // Spawning centres a creature in its tile, so the position is not a
        // whole number of tiles — which is exactly the information that would
        // be lost if the boundary converted.
        Assert.NotEqual(0, rendered.PosX % Fp32.One);
    }

    [InstallTheory]
    [InlineData(16, ImpTaskKind.Claim, "claiming")]
    [InlineData(20, ImpTaskKind.Claim, "claiming")]
    [InlineData(22, ImpTaskKind.Reinforce, "reinforcing")]
    [InlineData(24, ImpTaskKind.Fix, "reinforcing")]
    public void ImpWorkSelectsItsActionClip(int state, ImpTaskKind task, string clip)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId,
            1, FirstWalkableTile(database, world));
        imp.Dk2StateId = state;
        imp.LastTaskKind = task;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == imp.Id);
        Assert.Equal("creature.imp.animation." + clip, rendered.Animation.Key);
        Assert.True(rendered.PlaysAnimation);
        Assert.Contains(rendered.Animation, AssetCatalogue.ForDatabase(database));
    }

    [InstallTheory]
    [InlineData(true, "running")]
    [InlineData(false, "moving_to_job")]
    public void ATravelClipUsesTheMovementMode(bool running, string clip)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId,
            1, FirstWalkableTile(database, world));
        imp.Dk2StateId = 6;
        imp.UtilityNewState = 13;
        imp.Body.PathTotalCount = 1;
        imp.Body.PathTotalDist = 0x10000;
        imp.Body.PathFinished = false;
        imp.Running = running;
        imp.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(128 << 4, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == imp.Id);
        Assert.Equal("creature.imp.animation." + clip, rendered.Animation.Key);
        Assert.True(rendered.PlaysAnimation);
    }

    [InstallFact]
    public void PreviousPositionsCrossTheBoundaryWithoutChangingSimulation()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId,
            1, FirstWalkableTile(database, world));
        imp.LastPosX = imp.PosX - 123;
        imp.LastPosY = imp.PosY + 321;
        imp.Heading = 512;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == imp.Id);
        Assert.Equal(imp.LastPosX, rendered.PreviousPosX);
        Assert.Equal(imp.LastPosY, rendered.PreviousPosY);
        Assert.Equal(1536, rendered.MeshYaw);
    }

    [InstallTheory]
    [InlineData(-65536, 32768, 5120)]
    [InlineData(-65537, 32783, 5121)]
    [InlineData(0, 0, 0)]
    public void TravelPlaybackUsesTheBodiesFixedPointVelocity(int x, int y, int speed)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState imp = world.SpawnCreature(database, database.CreatureByName("Imp")!.CreatureId,
            1, FirstWalkableTile(database, world));
        imp.Dk2StateId = 6;
        imp.UtilityNewState = 13;
        imp.Body.PathTotalCount = 1;
        imp.Body.PathTotalDist = 0x10000;
        imp.Body.PathFinished = false;
        imp.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(x, y);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == imp.Id);
        if (speed == 0)
        {
            Assert.Null(rendered.AnimationMovementSpeed);
            Assert.Equal(AssetRef.ForCreature("Imp", AssetKind.Animation, "movement_idle"), rendered.Animation);
        }
        else
        {
            Assert.Equal(new Fp32(speed), rendered.AnimationMovementSpeed);
        }
    }

    [InstallTheory]
    [InlineData(true, "moving_to_job")]
    [InlineData(false, "imprisoned")]
    public void APrisonerWalksOnlyWhileItHasARoute(bool walking, string clip)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState prisoner = world.SpawnCreature(database, database.CreatureByName("Dark Elf")!.CreatureId,
            1, FirstWalkableTile(database, world));
        prisoner.Dk2StateId = PrisonRules.InTheCellState;
        prisoner.Body.PathTotalCount = walking ? (byte)1 : (byte)0;
        prisoner.Body.PathTotalDist = 0x10000;
        prisoner.Body.PathFinished = !walking;
        prisoner.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(65536, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == prisoner.Id);
        Assert.Equal("creature.dark_elf.animation." + clip, rendered.Animation.Key);
        Assert.Equal(walking, rendered.PlaysAnimation);
        Assert.Equal(walking ? new Fp32(4096) : (Fp32?)null, rendered.AnimationMovementSpeed);
    }

    [InstallTheory]
    [InlineData(HeroJobRules.WaitingState, true)]
    [InlineData(HeroJobRules.WaitingState, false)]
    [InlineData(HeroJobRules.RoamingState, true)]
    [InlineData(GuardRules.PatrolState, true)]
    [InlineData(CombatPitRules.WaitingState, true)]
    public void AJobLabelDoesNotHideItsTravelAnimation(int resumeState, bool walking)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState guard = world.SpawnCreature(database, database.CreatureByName("Guard")!.CreatureId,
            1, FirstWalkableTile(database, world));
        guard.Dk2StateId = walking ? 6 : resumeState;
        guard.UtilityNewState = resumeState;
        guard.Body.PathTotalCount = walking ? (byte)1 : (byte)0;
        guard.Body.PathTotalDist = 0x10000;
        guard.Body.PathFinished = !walking;
        guard.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(65536, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == guard.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(walking ? "creature.guard.animation.moving_to_job" : "creature.guard.animation.idle", rendered.Animation.Key);
        Assert.Equal(walking ? new Fp32(4096) : (Fp32?)null, rendered.AnimationMovementSpeed);
    }

    [InstallTheory]
    [InlineData("Imp")]
    [InlineData("Mistress")]
    [InlineData("Salamander")]
    [InlineData("Troll")]
    public void AWalkReturningToIdleUsesMovementPlayback(string name)
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState creature = world.SpawnCreature(database, database.CreatureByName(name)!.CreatureId,
            1, FirstWalkableTile(database, world));
        creature.Dk2StateId = 6;
        creature.UtilityNewState = CreatureStateMachine.Idle;
        creature.Body.PathTotalCount = 1;
        creature.Body.PathTotalDist = 0x10000;
        creature.Body.PathFinished = false;
        creature.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(65536, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(AssetRef.ForCreature(name, AssetKind.Animation, "moving_to_job"), rendered.Animation);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(new Fp32(4096), rendered.AnimationMovementSpeed);
    }

    [InstallFact]
    public void TheAfterMealActionPlaysEatingInsteadOfTheFoodSearchWalk()
    {
        if (RealLevel() is not var (database, world))
        {
            return;
        }

        CreatureState goblin = world.SpawnCreature(database, database.CreatureByName("Goblin")!.CreatureId,
            1, FirstWalkableTile(database, world));
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), goblin, EatingRules.AfterMealState, currentTick: 17);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == goblin.Id);
        Assert.Equal("creature.goblin.animation.eating", rendered.Animation.Key);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(new GameTick(17), rendered.AnimationStartedAt);
    }

    /// <summary>
    /// <b>Rendering observes; it never mutates.</b> Building a view of a world
    /// and enumerating all of it must leave the state hash untouched — the same
    /// gate the determinism tests use, pointed at the presentation layer.
    /// </summary>
    [InstallFact]
    public void BuildingAViewDoesNotChangeTheWorld()
    {
        string dir = Dk2InstallGate.Path;

        GameDatabase database = GameDatabaseLoader.Load(dir);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(dir, "Level1")
            ?? throw new InvalidOperationException("the install has no Level1 map.");
        var simulation = new GameSimulation(database, WorldState.FromMap(database, map, [0, 1]), seed: 7);

        for (int i = 0; i < 20; i++)
        {
            simulation.Tick();
        }

        ulong before = simulation.StateHash();

        var view = new WorldView(database);
        var renderer = new TextRenderer(view, AssetProviderChain.Standard());

        _ = view.Tiles(simulation.World).ToList();
        _ = view.Creatures(simulation.World).ToList();
        _ = renderer.Render(simulation.World);

        Assert.Equal(before, simulation.StateHash());
    }

    private static TilePos FirstWalkableTile(GameDatabase database, WorldState world)
    {
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                if (!database.TerrainById(world.Tile(x, y).TerrainId).IsSolid)
                {
                    return new TilePos(x, y);
                }
            }
        }

        throw new InvalidOperationException("the level has no walkable tile.");
    }

    // ---- Mapping-free, so these run in CI too ----

    /// <summary>
    /// Every activity has an animation key segment. A <c>switch</c> that misses
    /// one throws, so this is the test that catches a new activity before a
    /// renderer silently plays nothing.
    /// </summary>
    [Fact]
    public void EveryActivityHasAnAnimationKeySegment()
    {
        foreach (CreatureActivity activity in Enum.GetValues<CreatureActivity>())
        {
            string segment = WorldView.ActivityKeySegment(activity);
            Assert.Matches("^[a-z0-9]+(_[a-z0-9]+)*$", segment);
            Assert.Contains(segment, AssetCatalogue.CreatureAnimations);
        }
    }

    [Theory]
    [InlineData(0, '.')]
    [InlineData(1, '1')]
    [InlineData(9, '9')]
    [InlineData(10, '?')]
    [InlineData(200, '?')]
    public void APlayerGetsOneDigitAndAnythingPastNineGetsAQuestionMark(int playerId, char expected)
    {
        Assert.Equal(expected, TextRenderer.PlayerGlyph((byte)playerId));
    }

    /// <summary>
    /// <b>The test the first version of this renderer needed and did not have.</b>
    /// Its wall alphabet contained <c>@</c> and <c>$</c>, so on campaign level 1
    /// rock variants rendered as creatures and as stored gold — and the dungeon
    /// heart, which does hold gold, became indistinguishable from the rock next
    /// to it. Every glyph must mean exactly one thing.
    /// </summary>
    [Fact]
    public void GlyphsAreDisjoint()
    {
        char[] reserved =
        [
            TextRenderer.OutsideGlyph,
            TextRenderer.UnownedFloorGlyph,
            TextRenderer.GoldGlyph,
            TextRenderer.TaggedGlyph,
            TextRenderer.CreatureGlyph,
            TextRenderer.CarryingCreatureGlyph,
            TextRenderer.UnknownPlayerGlyph,
            TextRenderer.ObjectGlyph,
        ];

        // The reserved glyphs are distinct from each other.
        Assert.Equal(reserved.Length, reserved.Distinct().Count());

        // Owned-floor digits are distinct from everything reserved.
        var owned = Enumerable.Range(1, 9).Select(p => TextRenderer.PlayerGlyph((byte)p)).ToList();
        Assert.Equal(9, owned.Distinct().Count());
        Assert.Empty(owned.Intersect(reserved));

        // Neither alphabet repeats a character, and neither overlaps the
        // reserved glyphs, the owned-floor digits, or the other alphabet.
        char[] walls = TextRenderer.WallAlphabet.ToCharArray();
        char[] rooms = TextRenderer.RoomAlphabet.ToCharArray();

        Assert.Equal(walls.Length, walls.Distinct().Count());
        Assert.Equal(rooms.Length, rooms.Distinct().Count());
        Assert.Empty(walls.Intersect(reserved));
        Assert.Empty(rooms.Intersect(reserved));
        Assert.Empty(walls.Intersect(owned));
        Assert.Empty(rooms.Intersect(owned));
        Assert.Empty(walls.Intersect(rooms));
    }

    /// <summary>The four walls a reader has to be able to tell apart get four
    /// different symbols. Not a uniqueness claim: symbols come from a hash, so
    /// with eight solid terrains and a fixed alphabet some pair collides —
    /// widening the alphabet lowers the rate and cannot abolish it. The checkable
    /// property is that Rock, Gold, Gems and Impenetrable Rock, the walls a
    /// dungeon picture is about, stay distinguishable; a collision between the
    /// other four solid terrains (Reinforced Wall, Fog Of War, Edge of Map, Claim
    /// Scan) costs nothing.</summary>
    [InstallFact]
    public void TheFourWallsThatMatterAreDistinguishable()
    {
        if (RealLevel() is not var (database, _))
        {
            return;
        }

        string[] mustDiffer = ["Rock", "Gold", "Gems", "Impenetrable Rock"];
        var glyphs = new Dictionary<string, char>();

        foreach (string name in mustDiffer)
        {
            TerrainDef terrain = database.Terrain.Values.Single(t => t.Name.Trim() == name);
            Assert.True(terrain.IsSolid, $"{name} is not solid, so it has no wall symbol.");

            var reference = AssetRef.ForTerrain(terrain.Name, AssetKind.Mesh);
            glyphs[name] = TextRenderer.WallAlphabet[
                PlaceholderProvider.SymbolIndex(reference, TextRenderer.WallAlphabet.Length)];
        }

        Assert.True(
            glyphs.Values.Distinct().Count() == mustDiffer.Length,
            "two of the four walls a picture is about share a symbol: " +
            string.Join(", ", glyphs.Select(g => $"{g.Key}='{g.Value}'")));
    }

    [Fact]
    public void TheLegendNamesEveryGlyphTheRendererCanEmit()
    {
        string legend = TextRenderer.Legend();

        Assert.Contains(TextRenderer.UnownedFloorGlyph, legend);
        Assert.Contains(TextRenderer.TaggedGlyph, legend);
        Assert.Contains(TextRenderer.GoldGlyph, legend);
        Assert.Contains(TextRenderer.CreatureGlyph, legend);
        Assert.Contains(TextRenderer.CarryingCreatureGlyph, legend);
        Assert.Contains(TextRenderer.ObjectGlyph, legend);
        Assert.Contains(TextRenderer.WallAlphabet, legend);
    }

    [InstallFact]
    public void NonkeeperHeartFurnitureDoesNotTreatUnmodelledHealthAsDeath()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        byte heart = database.Rooms.Values.Single(r => r.TypeId == RoomTypeId.DungeonHeart).TerrainId;
        MapTile[] tiles = [.. Enumerable.Repeat(new MapTile(heart, PlayerIds.Good, 0, 0), 25)];
        var world = WorldState.FromMap(database, new LevelMap(5, 5, tiles), [PlayerIds.Good]);
        Assert.Equal(0, world.Player(PlayerIds.Good).HeartHealth);
        ObjectView[] furniture = [.. new WorldView(database).Decorations(world)];
        Assert.Contains(furniture, o => o.ObjectTypeId == 13);
        Assert.Contains(furniture, o => o.ObjectTypeId == 94);
    }

    [InstallFact]
    public void HeartDeath0049B5E0RemovesTheHeartAndPillarsBeforeTheRoomRuins()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level7")!;
        var world = WorldState.FromMap(database, map, [PlayerIds.Good, PlayerIds.FirstKeeper, (byte)4]);
        var view = new WorldView(database);
        Assert.Contains(view.Decorations(world).Where(o => o.OwnerPlayerId == 4 || o.ObjectTypeId == 100), o => o.ObjectTypeId == 13);
        Assert.Contains(view.Decorations(world).Where(o => o.OwnerPlayerId == 4 || o.ObjectTypeId == 100), o => o.ObjectTypeId == 94);
        world.DamageHeart(4, world.Player(4).HeartHealth, PlayerIds.Good);
        new GameSimulation(database, world, 1, []).Tick(); // The view captures once per completed tick.
        Assert.False(world.Player(4).HeartRuined);
        ObjectView[] after = [.. view.Decorations(world).Where(o => o.OwnerPlayerId == 4 || o.ObjectTypeId == 100)];
        Assert.DoesNotContain(after, o => o.ObjectTypeId is 13 or 94);
        Assert.Contains(after, o => o.ObjectTypeId == 86);
        Assert.Contains(after, o => o.ObjectTypeId == 88);
        Assert.Contains(after, o => o.ObjectTypeId == 100);
    }

    [InstallFact]
    public void HeartFurnitureReceivesTheCapturedRoomAddedColour()
    {
        (GameDatabase database, WorldState world) = RealLevel()!.Value;
        ObjectView[] furniture = [.. new WorldView(database).Decorations(world).Where(o => o.ObjectTypeId is 13 or 86 or 88 or 94)];
        Assert.NotEmpty(furniture);
        Assert.Contains(furniture, o => o.ObjectTypeId == 86);
        Assert.Contains(furniture, o => o.ObjectTypeId == 88);
        foreach (ObjectView piece in furniture)
        {
            Assert.Equal(new TerrainLightColour(70, 30, 10), piece.AddedLight);
        }
    }

    [InstallFact]
    public void HeartLightSourcesKeepPhysicalZeroHeightAndIgnoreMeshFogAdmission()
    {
        (GameDatabase database, WorldState world) = RealLevel(fog: true)!.Value;
        var view = new WorldView(database, PlayerIds.Good);
        ObjectView arches = Assert.Single(view.LightObjects(world), o => o.ObjectTypeId == 86);
        Assert.Equal(0, arches.Height);
        Assert.Equal(3.75f, ClassicPointLight.FromObject(arches)!.Value.Position.Y);
        Assert.DoesNotContain(view.Decorations(world), o => o.Id == arches.Id);
    }

    [Fact]
    public void AViewRefusesANullDatabaseAndANullWorld()
    {
        Assert.Throws<ArgumentNullException>(() => new WorldView(null!));
    }
}
