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

/// <summary>The view's mesh-point flags (<see cref="FireyHead"/>, <see cref="ChairVictimArcs"/>) reach the views and the
/// presenter's change test.</summary>
public class MeshPointFlagViewTests
{
    [InstallFact]
    public void ABurningCreaturesViewCarriesTheHeadFireAndLosesItWithTheFire()
    {
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level2");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level2")!, [PlayerIds.Good, (byte)3]);
        CreatureState dwarf = world.SpawnCreature(database, database.CreatureByName("Dwarf")!.CreatureId,
            PlayerIds.Good, new TilePos(15, 13));
        var view = new WorldView(database);
        Assert.False(view.Creatures(world).Single(c => c.Id == dwarf.Id).HeadFire);
        dwarf.BurningTicks = 10;
        Assert.True(view.Creatures(world).Single(c => c.Id == dwarf.Id).HeadFire);
        Assert.False(view.Creatures(world).Single(c => c.Id == dwarf.Id).ChairCrackle);
    }

    [InstallFact]
    public void ASeatedChairVictimsViewCarriesTheChairCrackleUnderTheHypothesisTheFlagPersistsWhileSeated()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef wizard = database.Creatures.Values.Single(c => c.Name == "Wizard");
        (GameSimulation simulation, CreatureState victim, _) = ElectricChairRenderingTests.Seat(database, wizard);
        simulation.Tick();
        var view = new WorldView(database);

        Assert.Equal(IdleActionId.TortureChair, victim.IdleAction);
        Assert.True(view.Creatures(simulation.World).Single(c => c.Id == victim.Id).ChairCrackle);
    }

    [InstallFact]
    public void TheRollingBoulderOverLavaCarriesTheHeadFireAndNotOffIt()
    {
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level2");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level2")!, [PlayerIds.Good, (byte)3]);
        byte lava = database.Terrain.Values.First(t => t.IsLava).TerrainId;
        byte dry = database.Terrain.Values.First(t => !t.IsLava && !t.IsWater && !t.IsSolid).TerrainId;
        var at = new TilePos(15, 13);
        world.Tile(at).TerrainId = dry;
        ObjectState boulder = world.SpawnObject(database, BoulderRules.ObjectId, new PlayerId(3), (at.Y * world.Width) + at.X);
        boulder.ProcessState = BoulderRules.ProcessState;
        boulder.PosX = CreatureState.CentreOf(at.X);
        boulder.PosY = CreatureState.CentreOf(at.Y);
        var view = new WorldView(database);
        Assert.False(view.Objects(world).Single(o => o.Id == boulder.Id).HeadFire);

        world.Tile(at).TerrainId = lava;
        Assert.True(view.Objects(world).Single(o => o.Id == boulder.Id).HeadFire);
        boulder.ProcessState = 0;
        Assert.False(view.Objects(world).Single(o => o.Id == boulder.Id).HeadFire);
    }

    [Fact]
    public void ThePresentersChangeTestSeesTheHeadFireAndTheChairCrackle()
    {
        var pose = new CreatureView(7, new PlayerId(1), posX: 3 * Fp32.One, posY: 5 * Fp32.One, default, default, 0, height: 0);
        var plain = new ScenePresenter.CreatureVisual(pose);
        foreach (CreatureView changed in new[] { pose with { HeadFire = true }, pose with { ChairCrackle = true } })
        {
            var visual = new ScenePresenter.CreatureVisual(changed);
            Assert.False(plain.Equals(visual));
            Assert.NotEqual(plain.GetHashCode(), visual.GetHashCode());
        }

        var thing = new ObjectView(9, BoulderRules.ObjectId, new PlayerId(3), new TilePos(2, 2), default, 0,
            posX: 2 * Fp32.One, posY: 2 * Fp32.One, height: 0, heading: 0, scale: Fp32.One);
        var still = new ScenePresenter.ObjectVisual(thing);
        var burning = new ScenePresenter.ObjectVisual(thing with { HeadFire = true });
        Assert.False(still.Equals(burning));
        Assert.NotEqual(still.GetHashCode(), burning.GetHashCode());
        var raised = new ScenePresenter.ObjectVisual(thing with { DrawHeightOffset = new Fp32(819) });
        Assert.False(still.Equals(raised));
        Assert.NotEqual(still.GetHashCode(), raised.GetHashCode());
    }
}
