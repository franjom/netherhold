// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public sealed class SpecialIdleRenderingTests
{
    [InstallFact]
    public void TheSpecialProcessFeedsTheShippedSparkleaSpriteRecipe()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var tiles = new MapTile[64];
        Array.Fill(tiles, new MapTile(8, PlayerIds.FirstKeeper, 0, 0));
        var world = WorldState.FromMap(database, new LevelMap(8, 8, tiles),
            [PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        ObjectDef definition = database.Objects.Values.First(o => o.IsSpecial);
        ObjectState box = world.SpawnObject(database, definition.ObjectId, PlayerIds.Neutral,
            world.TileIndex(new TilePos(3, 3)));
        var simulation = new GameSimulation(database, world, new SimRandom(new Dk2Lcg(17)), [new ObjectMovementSystem()]);
        var effects = new EffectDrawList(database, 1, () => new EffectTime(0));
        simulation.ObserveWith(effects.Model);

        simulation.Run(16);
        effects.Model.AdvanceTo(new EffectTime(51));

        Assert.NotEmpty(effects.Model.Particles);
        Assert.All(effects.Model.Particles, sparkle =>
        {
            Assert.Equal(370, sparkle.Definition.EffectElementId);
            Assert.Equal(EffectGroupKind.Sprite, EffectDrawList.Classify(sparkle.Definition, null));
            Assert.Equal(AssetRef.ForEffectElement(sparkle.Definition.Name), effects.GroupKey(sparkle));
        });
        Assert.Equal(FloorHeightRules.Ordinary, box.PosZ);
        Assert.Equal(819, box.DrawHeightOffset.Raw);
    }
}
