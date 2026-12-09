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

public sealed class CreatureBankHeightTests
{
    [InstallTheory]
    [InlineData(-0xC00, -0xE00, 0x400, 0x200)]
    [InlineData(-0xE00, -0x1000, 0x200, 0)]
    [InlineData(-0x1000, -0xE00, 0, 0x200)]
    public void ADyingPitCreatureUsesItsTransportHeightInsteadOfBeingPinnedToTheFloor(
        int previousZ, int currentZ, int previousHeight, int currentHeight)
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                world.Tile(x, y).TerrainId = database.Room(RoomTypeId.CombatPit).TerrainId;
            }
        }

        creature.Dk2StateId = CreatureDeathRules.DyingState;
        creature.Health = 0;
        creature.LastPosZ = previousZ;
        creature.PosZ = currentZ;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((currentHeight, previousHeight), (rendered.Height, rendered.PreviousHeight));
    }

    [InstallTheory]
    [InlineData(-0x1000, -0xC00, 0, 0x400, 2)]
    [InlineData(-0x400, -0x800, 0xC00, 0x800, 1)]
    public void ASinkingOrRisingBodyIsDrawnAtItsOwnHeightInsteadOfBeingPinnedToTheFloor(
        int previousZ, int currentZ, int previousHeight, int currentHeight, int sinkState)
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                world.Tile(x, y).TerrainId = database.Room(RoomTypeId.Prison).TerrainId;
            }
        }

        CreatureDeathRules.BecomeCorpse(world, database, creature);
        creature.BodySinkState = (byte)sinkState;
        creature.LastPosZ = previousZ;
        creature.PosZ = currentZ;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((currentHeight, previousHeight), (rendered.Height, rendered.PreviousHeight));
    }

    // A created worker rises from just above its floor over the creation turn in its ordinary pose (HYPOTHESIS:
    // construction leaves the previous height there), then plays its slot-32 jump for the one update the chooser
    // sees it in 214, the one whose physical pass drops it (0x0048BE50's 214 arm, imp-create-position.md).
    [InstallFact]
    public void ACreatedWorkerRisesThenJumpsForTheOneUpdateThatDropsIt()
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        world.Tile(1, 1).TerrainId = database.Room(RoomTypeId.Lair).TerrainId;
        new GameSimulation(database, world, 1, Array.Empty<ISimulationSystem>()).Tick();   // tick 1: creation at a real tick
        creature.Dk2StateId = ImpCreationRules.FallingState;
        creature.StateEnteredTick = world.CurrentTick.Value;
        creature.PosZ = creature.LastPosZ = ImpCreationRules.BirthHeightAboveFloor;
        var view = new WorldView(database);
        var jump = AssetRef.ForCreature("Dwarf", AssetKind.Animation, "creation_jump");
        CreatureView born = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((6144, 4096 + 0x20), (born.Height, born.PreviousHeight));
        Assert.NotEqual(jump, born.Animation);

        // The next update: the physical pass has dropped it, still in 214.
        new GameSimulation(database, world, 1, Array.Empty<ISimulationSystem>()).Tick();
        creature.LastPosZ = ImpCreationRules.BirthHeightAboveFloor;
        creature.PosZ = 0;
        CreatureView falling = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((4096, 6144), (falling.Height, falling.PreviousHeight));
        Assert.Equal(jump, falling.Animation);
        Assert.False(falling.AnimationLoops);
        Assert.Equal(world.CurrentTick, falling.AnimationStartedAt);

        // Landed: state 11 takes the standing pose at once.
        creature.Dk2StateId = 11;
        Assert.NotEqual(jump, view.Creatures(world).Single(c => c.Id == creature.Id).Animation);
        // The Imp's slot 32 is imp-jump(iw): a type-6 clip of 20 frames at 20 fps.
        CreatureAnimationTiming clip = database.CreatureByName("Imp")!.ArtSlot(32);
        Assert.Equal((6, 20, 20), ((int)clip.ResourceType, (int)clip.FrameCount, (int)clip.FramesPerSecond));
    }

    [InstallFact]
    public void ACreationFallPreservesBothHeightsAboveTheGroundForInterpolation()
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch("Troll");
        world.Tile(1, 1).TerrainId = database.Room(RoomTypeId.Lair).TerrainId;
        creature.Dk2StateId = ImpCreationRules.FallingState;
        creature.PosZ = creature.LastPosZ = ImpCreationRules.BirthHeightAboveFloor;
        var view = new WorldView(database);
        CreatureView born = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(6144, born.Height);
        Assert.Equal(6144, born.PreviousHeight);
        creature.PosZ = 0;
        CreatureView fallen = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(4096, fallen.Height);
        Assert.Equal(6144, fallen.PreviousHeight);
    }

    [InstallTheory]
    [InlineData(2, 1, 0xC00, 0x800, 0xD33)]
    [InlineData(0, 1, 0x400, 0x800, 0xD33)]
    [InlineData(1, 0, 0x800, 0x400, 0xD33)]
    [InlineData(1, 2, 0x800, 0xC00, 0xD33)]
    [InlineData(2, 0, 0xC00, 0x600, 0xBCC)]
    [InlineData(2, 1, 0xC00, 0x600, 0xD33)]
    [InlineData(1, 0, 0x800, 0xC00, 0xA66)]
    public void GroundedCreatureRisesOnlyTowardItsBank(int landX, int landY,
        int offsetX, int offsetY, int expectedHeight)
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        world.Tile(landX, landY).TerrainId = database.Terrain.Values.First(t => !t.IsSolid && !t.IsWater && !t.IsLava
            && !database.RoomsByTerrain.ContainsKey(t.TerrainId)).TerrainId;
        creature.PosX = Fp32.One + offsetX;
        creature.PosY = Fp32.One + offsetY;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(expectedHeight, rendered.Height);
    }

    [InstallFact]
    public void ShoreCrossingRetainsBothGroundHeightsForInterpolation()
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        world.Tile(2, 1).TerrainId = database.Room(RoomTypeId.Lair).TerrainId;
        creature.LastPosX = Fp32.One + 0xC00;
        creature.LastPosY = Fp32.One + 0x800;
        creature.PosX = 2 * Fp32.One + 0x400;
        creature.PosY = creature.LastPosY;
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal(0xD33, rendered.PreviousHeight);
        Assert.Equal(Fp32.One, rendered.Height);
    }

    [InstallFact]
    public void ABridgeOverTheSameLiquidDoesNotBecomeAShoreBank()
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        world.Tile(2, 1).TerrainId = database.Room(RoomTypeId.StoneBridge).TerrainId;
        world.Tile(2, 1).Flags = BridgeRules.SpansWater;
        creature.PosX = Fp32.One + 0xC00;
        Assert.Equal(0xA66, new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id).Height);
    }

    // A hand drop (hand-drop-presentation.md section 3): released a tile above the ordinary floor and drawn down to
    // the fall's height over the drop's turn, then onto the ground over the landing's.
    [InstallFact]
    public void ADroppedCreatureIsDrawnFallingFromATileUpThenSettling()
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch();
        world.Tile(1, 1).TerrainId = database.Room(RoomTypeId.Lair).TerrainId;
        var view = new WorldView(database);
        var sim = new GameSimulation(database, world, 1, Array.Empty<ISimulationSystem>());
        sim.Tick();
        creature.DroppedTick = world.CurrentTick.Value;
        creature.LandingPending = true;
        creature.PosZ = DropLandingRules.FallingHeight;
        creature.LastPosZ = DropLandingRules.DropHeight - FloorHeightRules.Ordinary;
        sim.Tick();
        CreatureView falling = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((0x1100, 0x2000), (falling.Height, falling.PreviousHeight));

        creature.LandingPending = false;
        creature.PosZ = 0;
        creature.LastPosZ = DropLandingRules.FallingHeight;
        sim.Tick();
        CreatureView landed = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((Fp32.One, 0x1100), (landed.Height, landed.PreviousHeight));

        // A turn later the stale copy no longer reads as a landing.
        sim.Tick();
        CreatureView after = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((Fp32.One, Fp32.One), (after.Height, after.PreviousHeight));
    }

    // The stun a drop's landing sets keeps the clip the fall started, from the drop's turn (0x004967B7); a slapped
    // creature plays its recoil once from the slap's turn.
    [InstallFact]
    public void TheFallbackClipRunsFromTheDropIntoTheStunAndASlapPlaysTheRecoilOnce()
    {
        (GameDatabase? database, WorldState? world, CreatureState? creature) = WaterPatch("Goblin");
        world.Tile(1, 1).TerrainId = database.Room(RoomTypeId.Lair).TerrainId;
        var view = new WorldView(database);
        var fallback = AssetRef.ForCreature("Goblin", AssetKind.Animation, "landing");
        creature.DroppedTick = 40;
        creature.Dk2StateId = DropLandingRules.LandingState;
        creature.StateEnteredTick = 40;
        CreatureView falling = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((fallback, new GameTick(40), false, false),
            (falling.Animation, falling.AnimationStartedAt, falling.AnimationLoops, falling.AnimationDeferred));

        creature.Dk2StateId = DropLandingRules.StunnedState;
        creature.StateEnteredTick = 41;
        CreatureView stunned = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((fallback, new GameTick(40), false), (stunned.Animation, stunned.AnimationStartedAt, stunned.AnimationLoops));

        // A stun from anything else starts the clip itself.
        creature.StateEnteredTick = 90;
        CreatureView shot = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((AssetRef.ForCreature("Goblin", AssetKind.Animation, "stunned"), new GameTick(90)),
            (shot.Animation, shot.AnimationStartedAt));

        creature.Dk2StateId = SlapRules.ReactionState;
        creature.StateEnteredTick = 95;
        CreatureView slapped = view.Creatures(world).Single(c => c.Id == creature.Id);
        Assert.Equal((AssetRef.ForCreature("Goblin", AssetKind.Animation, "slapped"), new GameTick(95), false, true),
            (slapped.Animation, slapped.AnimationStartedAt, slapped.AnimationLoops, slapped.PlaysAnimation));
    }

    private static (GameDatabase, WorldState, CreatureState) WaterPatch(string creatureName = "Dwarf")
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "Level8");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(install, "Level8")!, [2, 3]);
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 3; x++)
            {
                world.Tile(x, y).TerrainId = database.WaterTerrain!.TerrainId;
            }
        }

        CreatureState creature = world.SpawnCreature(database,
            database.CreatureByName(creatureName)!.CreatureId, 2, new TilePos(1, 1));
        return (database, world, creature);
    }
}
