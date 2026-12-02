// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Art;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class CombatPitSpectatorRenderingTests
{
    [InstallTheory]
    [InlineData(CombatPitActionId.SpectatorCheer)]
    [InlineData(CombatPitActionId.SpectatorOtherCheer)]
    public void TheViewBindsNativeCheerArtAndUsesTheAuthoritativeWrappedTerminalAndAlternatePhases(CombatPitActionId action)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var sources = ArtSourceMap.ForDatabase(database, art).ToDictionary(entry => entry.Reference);
        const int size = 8;
        var tiles = new MapTile[size * size];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(size, size, tiles),
            [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, 7, PlayerIds.FirstKeeper, new TilePos(3, 3));
        byte slot = action == CombatPitActionId.SpectatorCheer ? (byte)8 : (byte)20;
        creature.CombatPitAction = action;
        creature.ActionArtSlot = slot;
        creature.ActionAnimationPhase = 300;
        creature.ActionAnimationPreviousPhase = 3800;
        creature.ActionAnimationFlags = ActionAnimationFlags.Loop | ActionAnimationFlags.Wrapped;
        var view = new WorldView(database);
        CreatureDef definition = database.CreatureById(7);
        int resolved = AnimationTimingRules.ResolveArtSlot(definition, slot);
        var expected = AssetRef.ForCreature(definition.Name, AssetKind.Animation,
            AssetCatalogue.CreaturePreviewAnimation(resolved));
        Assert.Equal(art.Creatures[7][resolved - 1], sources[expected].Source);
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
        var alternate = AssetRef.ForCreature(definition.Name, AssetKind.Animation, "preview_alternate");
        Assert.Equal(alternate, projected.Animation);
        Assert.Equal(alternate, projected.Mesh);
        creature.CombatPitAction = CombatPitActionId.None;
        projected = Assert.Single(view.Creatures(world));
        Assert.Null(projected.AnimationPose);
        Assert.NotEqual(alternate, projected.Animation);
    }
}
