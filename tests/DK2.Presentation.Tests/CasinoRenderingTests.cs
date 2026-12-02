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

public sealed class CasinoRenderingTests
{
    [InstallFact]
    public void TheRawCasinoAssetKeysBindAuthoredFourteenAndTheSingleHopFallback()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(entry => entry.Reference);
        CreatureDef authored = database.Creatures.Values.First(c => c.ArtSlot(14).ResourceType != 0);
        var authoredKey = AssetRef.ForCreature(authored.Name, AssetKind.Animation, AssetCatalogue.CreaturePreviewAnimation(14));
        Assert.Equal(art.Creatures[authored.CreatureId][13], entries[authoredKey].Source);
        CreatureDef goblin = database.CreatureById(7);
        Assert.Equal(0, goblin.ArtSlot(14).ResourceType);
        Assert.NotEqual(0, goblin.ArtSlot(5).ResourceType);
        var fallbackKey = AssetRef.ForCreature(goblin.Name, AssetKind.Animation, AssetCatalogue.CreaturePreviewAnimation(5));
        Assert.Equal(art.Creatures[7][4], entries[fallbackKey].Source);
    }

    [InstallTheory]
    [InlineData(IdleActionId.CasinoSpecial, 14)]
    [InlineData(IdleActionId.CasinoHappy, 8)]
    [InlineData(IdleActionId.CasinoUnhappy, 9)]
    [InlineData(IdleActionId.CasinoStand, 20)]
    public void TheViewProjectsTheResolvedCasinoMeshAndAuthoritativeWrappedAndTerminalPhases(IdleActionId action, byte slot)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        const int size = 8;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, 7, PlayerIds.FirstKeeper, new TilePos(3, 3));
        creature.IdleAction = action;
        creature.ActionArtSlot = slot;
        creature.ActionAnimationPhase = 300;
        creature.ActionAnimationPreviousPhase = 3800;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        var view = new WorldView(database);
        int resolved = AnimationTimingRules.ResolveArtSlot(database.CreatureById(7), slot);
        var expected = AssetRef.ForCreature(database.CreatureById(7).Name, AssetKind.Animation,
            AssetCatalogue.CreaturePreviewAnimation(resolved));
        CreatureView projected = Assert.Single(view.Creatures(world));
        Assert.Equal(expected, projected.Animation);
        Assert.Equal(expected, projected.Mesh);
        Assert.True(projected.PlaysAnimation);
        Assert.False(projected.AnimationLoops);
        CreatureAnimationPose pose = Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
        Assert.Equal(300 / (float)Fp32.One, pose.Sample(1).Phase);
        creature.ActionAnimationPreviousPhase = 4000;
        creature.ActionAnimationPhase = Fp32.One;
        creature.ActionAnimationFlags = ActionAnimationFlags.Complete;
        projected = Assert.Single(view.Creatures(world));
        pose = Assert.IsType<CreatureAnimationPose>(projected.AnimationPose);
        Assert.Equal(1, pose.Sample(1).Phase);
        Assert.False(projected.AnimationLoops);
        creature.ActionAnimationFlags |= ActionAnimationFlags.Alternate;
        projected = Assert.Single(view.Creatures(world));
        var alternate = AssetRef.ForCreature(database.CreatureById(7).Name, AssetKind.Animation, "preview_alternate");
        Assert.Equal(alternate, projected.Animation);
        Assert.Equal(alternate, projected.Mesh);
    }
}
