// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class SpecialIdleTests
{
    [Fact]
    public void Process36Emits204OnTheNativeTagPhaseWithoutWorldRandomDraws()
    {
        (GameSimulation sim, ListEventSink sink, ObjectState box) = Start();
        Assert.Equal(36, box.ProcessState);
        Assert.Equal(819, box.DrawHeightOffset.Raw);
        uint seed = ((Dk2Lcg)sim.Rng.Algorithm).Seed;
        for (int step = 0; step < 32; step++)
        {
            long nativeTurn = sim.World.CurrentTick.Next.Value;
            int before = Requests(sink).Length;
            sim.Tick();
            ViewEffectRequest[] born = [.. Requests(sink).Skip(before)];
            bool due = (nativeTurn + box.NativeTag.Value) % 16 == 0;
            Assert.Equal(due ? 1 : 0, born.Length);
            if (due)
            {
                ViewEffectRequest request = Assert.Single(born);
                Assert.Equal(new EffectId(204), request.EffectId);
                Assert.Equal(new PlayerId(PlayerIds.Neutral), request.Owner);
                Assert.Equal(new FpPosition3(new Fp32(CreatureState.CentreOf(3)),
                    new Fp32(CreatureState.CentreOf(3)), new Fp32(FloorHeightRules.Ordinary)), request.Position);
                Assert.Equal(default, request.Heading);
            }
        }
        Assert.Equal(2, Requests(sink).Length);
        Assert.Equal(seed, ((Dk2Lcg)sim.Rng.Algorithm).Seed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DraggingRetainsThePreviousDrawBitButStillEmits(bool startsOnLava)
    {
        (GameSimulation sim, ListEventSink sink, ObjectState box) = Start(startsOnLava);
        sim.Run(16);
        Assert.Equal(!startsOnLava, box.DrawEnabled);
        int before = Requests(sink).Length;
        CreatureState worker = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.ImpCreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        ObjectCarryRules.TakeHold(worker, box);
        sim.World.TileAtIndex(box.TileIndex).TerrainId = startsOnLava ? Dk2TerrainFixture.ClaimedPath : Dk2TerrainFixture.Lava;

        sim.Run(16);

        Assert.True(box.BeingDragged);
        Assert.Equal(!startsOnLava, box.DrawEnabled);
        Assert.Equal(before + 1, Requests(sink).Length);
        ObjectCarryRules.PutDown(worker, box);
        sim.Tick();
        Assert.False(box.BeingDragged);
        Assert.Equal(startsOnLava, box.DrawEnabled);
    }

    [Fact]
    public void ZeroStateRestartsTheAuthoredProcessWithoutDispatchingUntilTheFollowingTick()
    {
        (GameSimulation sim, ListEventSink sink, ObjectState box) = Start();
        while ((sim.World.CurrentTick.Next.Value + box.NativeTag.Value) % 16 != 0) { sim.Tick(); }
        box.ProcessState = 0;
        box.ProcessAgeTicks = 99;
        int before = Requests(sink).Length;
        sim.Tick();
        Assert.Equal(36, box.ProcessState);
        Assert.Equal(0, box.ProcessAgeTicks);
        Assert.Equal(before, Requests(sink).Length);
        sim.Tick();
        Assert.Equal(1, box.ProcessAgeTicks);
    }

    [Fact]
    public void AHandDroppedSpecialLandsThenRestartsItsIdleProcess()
    {
        (GameSimulation sim, ListEventSink sink, ObjectState box) = Start();
        box.ProcessState = HandSystem.FallingObjectProcess;
        box.ProcessAgeTicks = 0;

        sim.Tick();
        Assert.Equal(0, box.ProcessState);
        sim.Tick();
        Assert.Equal(SpecialIdleRules.Process, box.ProcessState);
        Assert.Equal(0, box.ProcessAgeTicks);

        int before = Requests(sink).Length;
        sim.Run(SpecialIdleRules.CadenceTicks);
        Assert.Equal(before + 1, Requests(sink).Length);
    }

    [Fact]
    public void AFallingSpecialStillInTheHandDoesNotLand()
    {
        (GameSimulation sim, ListEventSink _, ObjectState box) = Start();
        box.ProcessState = HandSystem.FallingObjectProcess;
        box.InHand = true;
        sim.Run(4);
        Assert.Equal(HandSystem.FallingObjectProcess, box.ProcessState);
    }

    [Fact]
    public void ACarriedIdentityWithoutTheDraggedFlagDoesNotBypassLavaSuppression()
    {
        (GameSimulation sim, ListEventSink sink, ObjectState box) = Start(lava: true);
        CreatureState worker = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.ImpCreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        ObjectCarryRules.PickUp(worker, box);
        Assert.False(box.BeingDragged);
        sim.Run(16);
        Assert.False(box.DrawEnabled);
        Assert.Empty(Requests(sink));
    }

    [Fact]
    public void SnapshotPreservesTagPhaseFlagsAndTheNextSharedAllocation()
    {
        (GameSimulation sim, ListEventSink sink, ObjectState box) = Start(lava: true);
        sim.Tick();
        CreatureState worker = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.ImpCreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        worker.PosZ = 123;
        ObjectCarryRules.TakeHold(worker, box);
        ObjectAppearanceRules.StoreLibraryItem(sim.Database.ObjectById(box.ObjectTypeId)!, box);
        sim.Run(6);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [new ObjectMovementSystem()]);
        var restoredSink = new ListEventSink();
        restored.ObserveWith(restoredSink);
        ObjectState copy = Assert.Single(restored.World.Objects);
        Assert.Equal(box.NativeTag, copy.NativeTag);
        Assert.True(copy.BeingDragged);
        Assert.False(copy.DrawEnabled);
        Assert.Equal(FloorHeightRules.Ordinary + 123, copy.PosZ);
        Assert.Equal(new Fp32(2400), copy.RenderScaleOverride);
        Assert.Equal(new Fp32(4864), copy.DrawHeightOffset);
        int before = Requests(sink).Length;
        sim.Run(32);
        restored.Run(32);
        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(Requests(sink).Skip(before), Requests(restoredSink));
        ObjectState next = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.HealAllSpecialObjectId, PlayerIds.Neutral, box.TileIndex);
        ObjectState nextCopy = restored.World.SpawnObject(restored.Database, Dk2TerrainFixture.HealAllSpecialObjectId, PlayerIds.Neutral, box.TileIndex);
        Assert.Equal(next.NativeTag, nextCopy.NativeTag);
        Assert.Equal(sim.StateHash(), restored.StateHash());
    }

    [Fact]
    public void CreaturePoolReuseKeepsItsSharedReservationsWhileTheCorpseHasANewTag()
    {
        (GameSimulation sim, ListEventSink _, ObjectState box) = Start();
        CreatureState creature = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        ushort persistent = creature.NativeSlotTag;
        CreatureDeathRules.BecomeCorpse(sim.World, sim.Database, creature);
        NativeThingTag body = creature.BodyNativeTag;
        Assert.True(body.Value > 1127);
        Assert.NotEqual(box.NativeTag, body);
        CreatureState replacement = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId,
            PlayerIds.FirstKeeper, new TilePos(3, 3));
        Assert.Equal(persistent, replacement.NativeSlotTag);
        sim.World.RemoveCreature(creature.Id);
        ObjectState later = sim.World.SpawnObject(sim.Database, Dk2TerrainFixture.HealAllSpecialObjectId,
            PlayerIds.Neutral, box.TileIndex);
        Assert.True(later.NativeTag.Value > body.Value);
    }

    private static ViewEffectRequest[] Requests(ListEventSink sink)
    {
        return [.. sink.Events.Where(e => e.EffectRequest.HasValue).Select(e => e.EffectRequest!.Value)];
    }

    private static (GameSimulation Sim, ListEventSink Sink, ObjectState Box) Start(bool lava = false)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        var tile = new TilePos(3, 3);
        world.Tile(tile).TerrainId = lava ? Dk2TerrainFixture.Lava : Dk2TerrainFixture.ClaimedPath;
        ObjectState box = world.SpawnObject(database, Dk2TerrainFixture.HealAllSpecialObjectId, PlayerIds.Neutral, world.TileIndex(tile));
        var simulation = new GameSimulation(database, world, new SimRandom(new Dk2Lcg(17)), [new ObjectMovementSystem()]);
        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        return (simulation, sink, box);
    }
}
