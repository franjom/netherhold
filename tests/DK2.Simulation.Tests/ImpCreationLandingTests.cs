// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

public class ImpCreationLandingTests
{
    private static GameSimulation Staffed(int gravity = 240)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        db.Variables.Misc[VariableTypeId.GravityConstant] = new MiscVariable(VariableTypeId.GravityConstant, gravity, 0, 0);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(),
            [PlayerIds.Neutral, PlayerIds.Good, PlayerIds.FirstKeeper]);
        ref TileState heart = ref world.Tile(2, 2);
        heart.TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
        heart.OwnerPlayerId = PlayerIds.FirstKeeper;
        heart.Health = db.TerrainById(heart.TerrainId).StartingHealth;
        world.Player(PlayerIds.FirstKeeper).Mana = 100_000;
        world.SetAvailability(PlayerIds.FirstKeeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, 3);
        var sim = new GameSimulation(db, world, 5, Dk2TerrainFixture.DefaultSystems());
        sim.Run(ImpSupplyRules.FreeImpIntervalTicks(db) * 5);
        return sim;
    }

    private static CreatureState Cast(GameSimulation sim)
    {
        sim.Tick(InputFrame.Of(new CreateImpCommand(PlayerIds.FirstKeeper,
            new FpPosition2(new Fp32(2 * Fp32.One + 681), new Fp32(3 * Fp32.One + 1337)))));
        // The cast comes before the thing pass, so its shot dies and makes the imp this turn (ADR-0635).
        return sim.World.Creatures[^1];
    }

    [Fact]
    public void ACreatedImpFallsThenInitializesBeforeChoosingItsFirstTask()
    {
        GameSimulation sim = Staffed();
        CreatureState imp = Cast(sim);
        (int PosX, int PosY) point = (imp.PosX, imp.PosY);
        Assert.Equal((214, 2048), (imp.Dk2StateId, imp.PosZ));
        Assert.False(imp.JustDropped);

        sim.Tick();
        Assert.Equal((214, 0), (imp.Dk2StateId, imp.PosZ));
        Assert.Equal(2048, imp.LastPosZ);
        sim.Tick();
        Assert.Equal((11, 0), (imp.Dk2StateId, imp.PosZ));
        Assert.False(imp.JustDropped);
        sim.Tick();
        Assert.Equal((10, 0), (imp.Dk2StateId, imp.PosZ));
        Assert.True(imp.JustDropped);
        Assert.Equal(point, (imp.PosX, imp.PosY));
        Assert.False(imp.HasRoute);
        Assert.Equal(-1, imp.TargetTileIndex);
        sim.Tick();
        Assert.NotEqual(10, imp.Dk2StateId);
    }

    /// <summary>0x00481750 makes effect 29, Imp Birth Trail, when the fall reaches the floor, at the
    /// imp's point with its owner's tag; none while it is still falling.</summary>
    [Fact]
    public void LandingAsksForTheImpBirthTrailAtTheLandingPoint()
    {
        GameSimulation sim = Staffed(gravity: 16);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        CreatureState imp = Cast(sim);
        sim.Run(4);
        Assert.Equal((214, 0), (imp.Dk2StateId, imp.PosZ));
        Assert.DoesNotContain(sink.Events, e => e.EffectRequest?.EffectId == ImpCreationRules.BirthEffect);

        sim.Tick();
        ViewEffectRequest effect = Assert.Single(sink.Events,
            e => e.EffectRequest?.EffectId == ImpCreationRules.BirthEffect).EffectRequest!.Value;
        Assert.Equal(PlayerIds.FirstKeeper, effect.Owner.Value);
        Assert.Equal((imp.PosX, imp.PosY, 0), (effect.Position.X.Raw, effect.Position.Y.Raw, effect.Position.Z.Raw));
    }

    [Fact]
    public void LandingAsksForContactSoundOnceAtTheAbsoluteLandingPoint()
    {
        GameSimulation sim = Staffed(gravity: 16);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        CreatureState imp = Cast(sim);
        var source = SoundSourceId.Of(new CreatureId(imp.Id));
        var expectedPoint = new FpPosition3(new Fp32(imp.PosX), new Fp32(imp.PosY), new Fp32(Fp32.One));
        ThingSoundRequest[] LandingSounds()
        {
            return [.. sink.Events.Where(e => e.ThingSound is { Event: ThingSoundEvent.DropLanded } request && request.Source == source)
                .Select(e => e.ThingSound!.Value)];
        }

        Assert.Equal((ImpCreationRules.FallingState, ImpCreationRules.BirthHeightAboveFloor), (imp.Dk2StateId, imp.PosZ));
        Assert.Empty(LandingSounds());
        sim.Run(4);
        Assert.Equal((ImpCreationRules.FallingState, 0), (imp.Dk2StateId, imp.PosZ));
        Assert.Empty(LandingSounds());
        sim.Tick();
        Assert.Equal(ImpStates.AfterDrop, imp.Dk2StateId);
        ThingSoundRequest landed = Assert.Single(LandingSounds());
        Assert.Equal("CREATURE_IMP", landed.Category);
        Assert.Equal(source, landed.Source);
        Assert.Equal(ThingSoundEvent.DropLanded, landed.Event);
        Assert.True(landed.Voiced);
        Assert.Equal(expectedPoint, landed.Position);
        sim.Run(2);
        Assert.Single(LandingSounds());
    }

    [Fact]
    public void ZeroGravityDoesNotTurnTheFallIntoAFixedWait()
    {
        GameSimulation sim = Staffed(gravity: 0);
        CreatureState imp = Cast(sim);
        sim.Run(12);
        Assert.Equal((214, 2048), (imp.Dk2StateId, imp.PosZ));
        Assert.False(imp.HasRoute);
        Assert.False(imp.JustDropped);
    }

    [Fact]
    public void LowerGravityAccumulatesVelocityAndClampsAtTheFloor()
    {
        GameSimulation sim = Staffed(gravity: 16);
        CreatureState imp = Cast(sim);
        foreach (int height in new[] { 1792, 1280, 512, 0 })
        {
            sim.Tick();
            Assert.Equal((214, height), (imp.Dk2StateId, imp.PosZ));
        }
        sim.Tick();
        Assert.Equal((11, 0), (imp.Dk2StateId, imp.PosZ));
    }

    [Fact]
    public void ASavedFallResumesWithTheSameVelocityAndFirstChoice()
    {
        GameSimulation sim = Staffed(gravity: 16);
        CreatureState imp = Cast(sim);
        sim.Tick();
        Assert.Equal(1792, imp.PosZ);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim),
            sim.Database, Dk2TerrainFixture.DefaultSystems());
        for (int i = 0; i < 12; i++)
        {
            sim.Tick();
            restored.Tick();
            Assert.Equal(sim.StateHash(), restored.StateHash());
        }
    }

    [Fact]
    public void ThePersistentFallVelocityContributesToTheStateHash()
    {
        GameSimulation sim = Staffed(gravity: 16);
        CreatureState imp = Cast(sim);
        sim.Tick();
        ulong before = sim.StateHash();
        imp.CreationVelocityZ += 256;
        Assert.NotEqual(before, sim.StateHash());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TileAndDefaultHeartCastsDropInToo(bool tileCast)
    {
        // Every Create Imp is a shot whose death process makes the imp, so a cast that names only a
        // tile, or none (the heart), drops in from the tile's centre like an exact one (ADR-0635).
        GameSimulation sim = Staffed();
        sim.Tick(InputFrame.Of(new CreateImpCommand(PlayerIds.FirstKeeper,
            tileCast ? new TilePos(2, 3) : null)));
        CreatureState imp = sim.World.Creatures[^1];
        Assert.Equal((ImpCreationRules.FallingState, ImpCreationRules.BirthHeightAboveFloor), (imp.Dk2StateId, imp.PosZ));
        Assert.Equal((CreatureState.CentreOf(imp.Tile.X), CreatureState.CentreOf(imp.Tile.Y)), (imp.PosX, imp.PosY));
        if (tileCast)
        {
            Assert.Equal(new TilePos(2, 3), imp.Tile);
        }
    }

    [Theory]
    [InlineData(240, 0)]
    [InlineData(16, 1)]
    public void PickingUpAnAirborneNewbornEndsItsCreationOnlyElevation(int gravity, int fallingTicks)
    {
        GameSimulation sim = Staffed(gravity);
        CreatureState imp = Cast(sim);
        sim.Run(fallingTicks);
        Assert.True(imp.PosZ > 0);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(PlayerIds.FirstKeeper, imp.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command
        Assert.True(imp.InHand);
        Assert.NotEqual(214, imp.Dk2StateId);
        Assert.Equal((0, 0, 0), (imp.PosZ, imp.LastPosZ, imp.CreationVelocityZ));
    }
}
