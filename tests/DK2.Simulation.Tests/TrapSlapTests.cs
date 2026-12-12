// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class TrapSlapTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = Keeper + 1;

    private static (GameSimulation Simulation, TrapState Trap) Setup(ushort effect = 0)
    {
        GameDatabase source = Dk2TerrainFixture.Database();
        var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values,
            source.Variables, traps: source.Traps.Values.Select(t => t with { NoManaEffectId = effect }),
            shots: source.Shots.Values, objects: source.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(12, 12), [0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        world.Player(Keeper).Mana = 1000;
        ThingProjection.Place(world, db, [new TrapThing(new byte[16])
        {
            X = 5, Y = 5, TrapId = Dk2TerrainFixture.SentryTrapId, PlayerId = Keeper, NumberOfShots = 1,
        }]);
        return (new GameSimulation(db, world, 1, [new HandSystem()]), world.Traps[0]);
    }

    [Theory]
    [InlineData(0, 0, -4096)]
    [InlineData(512, 4096, 0)]
    [InlineData(1024, 0, 4096)]
    [InlineData(1536, -4096, 0)]
    [InlineData(137, 1671, -3739)]
    [InlineData(2185, 1671, -3739)]
    public void ReadySlapAimsOneTileAlongThePacketHeadingAndCountsForOwner(ushort heading, int dx, int dy)
    {
        (GameSimulation sim, TrapState trap) = Setup();
        sim.Tick(InputFrame.Of(new SlapTrapCommand(Rival, new TrapInstanceId(trap.Id), new Dk2Angle(heading))));

        ShotState shot = Assert.Single(sim.World.Shots);
        Assert.Equal((trap.PosX + dx, trap.PosY + dy), (shot.TargetX, shot.TargetY));
        Assert.Equal((trap.PosX, trap.PosY - 2048), (shot.PosX, shot.PosY));
        Assert.Equal(0, shot.TargetId);
        Assert.Equal(FightTargetKind.None, shot.TargetKind);
        Assert.Equal(1, sim.World.Player(Keeper).SlapCount);
        Assert.Equal(0, sim.World.Player(Rival).SlapCount);
        Assert.Equal(750, sim.World.Player(Keeper).Mana);
        Assert.Equal(250, sim.World.Player(Keeper).OneShotManaSpent);
        Assert.Equal(24, trap.RechargeAt);
    }

    [Theory]
    [InlineData(true, 0, 1000)]
    [InlineData(false, 10, 1000)]
    [InlineData(true, 10, 0)]
    public void ConstructionAndRechargeDoNothingButStillCount(bool construction, long recharge, int mana)
    {
        (GameSimulation sim, TrapState trap) = Setup();
        trap.UnderConstruction = construction;
        trap.RechargeAt = recharge;
        sim.World.Player(Keeper).Mana = mana;
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new SlapTrapCommand(Rival, new TrapInstanceId(trap.Id))));
        Assert.Empty(sim.World.Shots);
        Assert.Equal(1, sim.World.Player(Keeper).SlapCount);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "trap_no_mana");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(19)]
    public void ManaShortfallRequestsOptionalEffectAndWarningAndStillCounts(ushort effect)
    {
        (GameSimulation sim, TrapState trap) = Setup(effect);
        sim.World.Player(Keeper).Mana = 0;
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new SlapTrapCommand(Rival, new TrapInstanceId(trap.Id))));
        Assert.Empty(sim.World.Shots);
        Assert.Equal(1, sim.World.Player(Keeper).SlapCount);
        Assert.Contains(sink.Events, e => e.Kind == "trap_no_mana");
        Assert.Equal(effect == 0 ? 0 : 1, sink.Events.Count(e => e.Kind == "effect_requested"));
        Assert.Equal(60, sim.World.Player(Keeper).TrapNoManaMessageAt);
    }

    [Fact]
    public void PacketDoesNotRejectAZeroHealthTrap()
    {
        (GameSimulation sim, TrapState trap) = Setup();
        trap.Health = 0;
        sim.Tick(InputFrame.Of(new SlapTrapCommand(Rival, new TrapInstanceId(trap.Id))));
        Assert.Single(sim.World.Shots);
        Assert.Equal(1, sim.World.Player(Keeper).SlapCount);
    }

    [Fact]
    public void ManaPrecedesDisarmerAndDisarmerPreventsReady()
    {
        (GameSimulation sim, TrapState trap) = Setup();
        TrapDef definition = sim.Database.Traps[trap.TrapId];
        Assert.Equal(TrapReadiness.InsufficientMana,
            TrapActivationRules.Readiness(definition, Keeper, false, 0, 0, 0, true));
        Assert.Equal(TrapReadiness.BeingDisarmed,
            TrapActivationRules.Readiness(definition, Keeper, false, 0, 0, 1000, true));
    }
}
