// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Art;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class DraggedCreatureRenderingTests
{
    [InstallFact]
    public void ABodyCarrierBindsTheAuthoredImpDragClipInsteadOfTheWalkClip()
    {
        const int dragSlot = 19;
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        CreatureDef imp = database.CreatureByName("Imp")!;
        var key = AssetRef.ForCreature(imp.Name, AssetKind.Animation, "carrying_body");
        ArtEntry entry = ArtSourceMap.ForDatabase(database, art).Single(e => e.Reference == key);
        Assert.Equal(art.Creatures[imp.CreatureId][dragSlot - 1], entry.Source);
        Assert.NotEqual(art.Creatures[imp.CreatureId][0], entry.Source);
    }

    [InstallTheory]
    [InlineData(65536, 0)]
    [InlineData(0, 0)]
    [InlineData(0, 39)]
    public void TheDragClipRunsAtItsNominalRateWithoutWalkSpeedScaling(int velocity, byte retainedArtSlot)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        CreatureDef imp = database.CreatureByName("Imp")!;
        byte floor = database.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId;
        var world = WorldState.FromMap(database, new LevelMap(5, 5,
            [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), 25)]), [PlayerIds.FirstKeeper]);
        CreatureState carrier = world.SpawnCreature(database, imp.CreatureId, PlayerIds.FirstKeeper, new TilePos(2, 2));
        CreatureState casualty = world.SpawnCreature(database, database.CreatureByName("Goblin")!.CreatureId,
            PlayerIds.FirstKeeper, new TilePos(2, 2));
        CarryRules.PickUp(carrier, casualty);
        carrier.Dk2StateId = ImpStates.CarryingToPrison;
        carrier.ActionArtSlot = retainedArtSlot;
        carrier.Running = true;
        carrier.Body.PathTotalCount = 1;
        carrier.Body.PathTotalDist = 0x10000;
        carrier.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(velocity, 0);
        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == carrier.Id);
        Assert.Equal(AssetRef.ForCreature(imp.Name, AssetKind.Animation, "carrying_body"), rendered.Animation);
        Assert.True(rendered.PlaysAnimation);
        Assert.Null(rendered.AnimationMovementSpeed);
        Assert.Null(rendered.AnimationInitialMovementSpeed);
        Dk2ArtResource resource = art.Creatures[imp.CreatureId][18];
        var clock = new RenderAnimationClock(new CreatureAnimationTiming
            { ResourceType = resource.Type, FrameCount = resource.FrameCount, FramesPerSecond = resource.FramesPerSecond }, true,
            CreatureAnimationArt.AuthoredMovementScale(resource, rendered.AnimationMovementSpeed));
        int initial = clock.Phase;
        clock.Advance();
        Assert.True(clock.Phase > initial);
    }

    [InstallFact]
    public void ADownedCasualtyUsesTheChoosersStaticDiePoseAfterItsCollapseEnds()
    {
        const byte downedPoseArtSlot = 41;
        (GameDatabase database, WorldState world, CreatureState casualty) = PressFixture.Goblin();
        casualty.Dk2StateId = CreatureDeathRules.DyingState;
        casualty.ActionArtSlot = downedPoseArtSlot;
        casualty.ActionAnimationFlags = ActionAnimationFlags.Complete;
        CreatureView rendered = Assert.Single(new WorldView(database).Creatures(world));
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Mesh, "dead"), rendered.Mesh);
        Assert.Equal(AssetRef.ForCreature("Goblin", AssetKind.Animation, "dead"), rendered.Animation);
        Assert.False(rendered.PlaysAnimation);
    }

}
