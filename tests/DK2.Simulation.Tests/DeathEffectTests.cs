// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The death bookkeeping's effects (<c>Creature_DeathBookkeeping</c> <c>0x00487C70</c>, KB 00487C70), all under +0x3E6 bit 0x40
/// (uncounted) clear: a frozen creature (+0x447) asks effect 260 at its position, heading and owner and leaves no body
/// (<c>0x00487EBF</c>, <c>0x00487ECB</c>); otherwise the definition's death effect (+0x778, CREATURES byte 0xF40) is asked at the same
/// arguments (<c>0x00487F05</c>), and the body is made after either.</summary>
public sealed class DeathEffectTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const ushort FrozenBodyExplode = 260, GoblinDeathEffect = 77;

    private static (GameSimulation Sim, ListEventSink Events, CreatureState Goblin) Open(ushort deathEffect, int frozenTicks, bool uncounted = false, bool dyingWindow = false)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.GoblinCreatureId ? c with { DeathEffectId = deathEffect } : c),
            basis.Variables, basis.KeeperSpells.Values, basis.Objects.Values, basis.Doors.Values, basis.Traps.Values,
            basis.CreatureSpells.Values, basis.Shots.Values, basis.Effects.Values, basis.EffectElements.Values, basis.Level, basis.CameraPathFrames);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(new TilePos(x, y)).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(6, 6));
        goblin.Heading = 0x234;
        goblin.FrozenTicks = frozenTicks;
        goblin.DieInstantly = !dyingWindow;
        goblin.DeathUncounted = uncounted;
        goblin.Health = 0;
        var sim = new GameSimulation(db, world, 1, dyingWindow ? [new CreatureStatusSystem(), new CreatureHealthSystem()] : [new CreatureHealthSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events, goblin);
    }

    private static List<ViewEffectRequest> Asked(ListEventSink events, ushort effect)
    {
        return [.. events.Events.Where(e => e.EffectRequest?.EffectId == new EffectId(effect)).Select(e => e.EffectRequest!.Value)];
    }

    private static void AssertAtTheCreature(ViewEffectRequest request, CreatureState goblin)
    {
        Assert.Equal(Keeper, request.Owner.Value);
        Assert.Equal(new FpPosition3(new Fp32(goblin.PosX), new Fp32(goblin.PosY), new Fp32(goblin.PosZ + FloorHeightRules.Ordinary)), request.Position);
        Assert.Equal(new Dk2Angle(0x234), request.Heading);
        Assert.Equal(0, request.AttachedCreatureId);
    }

    [Fact]
    public void AFrozenCreatureThatDiesAsksEffect260OnceAndLeavesNoBodyAndNotItsDeathEffect()
    {
        (GameSimulation sim, ListEventSink events, CreatureState goblin) = Open(GoblinDeathEffect, frozenTicks: 20);

        sim.Run(8);

        Assert.Contains(events.Events, e => e.Kind == "creature_died");
        ViewEffectRequest burst = Assert.Single(Asked(events, FrozenBodyExplode));
        AssertAtTheCreature(burst, goblin);
        Assert.Empty(Asked(events, GoblinDeathEffect));
        Assert.DoesNotContain(sim.World.Creatures, c => c.Id == goblin.Id);
    }

    [Fact]
    public void ACreatureWhoseBodyIsMadeStillAsksItsDeathEffectAtItsPositionHeadingAndOwner()
    {
        (GameSimulation sim, ListEventSink events, CreatureState goblin) = Open(GoblinDeathEffect, frozenTicks: 0);

        sim.Run(8);

        AssertAtTheCreature(Assert.Single(Asked(events, GoblinDeathEffect)), goblin);
        Assert.Empty(Asked(events, FrozenBodyExplode));
        Assert.Contains(sim.World.Creatures, c => c.Id == goblin.Id && CreatureDeathRules.IsCorpse(c));
    }

    /// <summary>DK2 counts +0x447 down every turn, dying creatures included (<c>Creature_Update</c> calls <c>0x0048E160</c> unconditionally and the
    /// routine has no dying test), so a creature still frozen when its dying window ends dies frozen and one that thawed in it does not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFrozenCreatureDiesFrozenOnlyIfTheFreezeOutlastsTheDyingWindow(bool outlasts)
    {
        (GameSimulation sim, ListEventSink events, CreatureState goblin) = Open(GoblinDeathEffect, frozenTicks: 0, dyingWindow: true);
        int window = CreatureDeathRules.DyingWindowTicks(sim.Database);
        goblin.FrozenTicks = outlasts ? window + 40 : 8;

        sim.Run(4);
        Assert.True(CreatureDeathRules.IsDying(goblin));
        sim.Run(window + 8);

        Assert.Contains(events.Events, e => e.Kind == "creature_died");
        Assert.Equal(outlasts, Asked(events, FrozenBodyExplode).Count == 1);
        Assert.Equal(!outlasts, Asked(events, GoblinDeathEffect).Count == 1);
        Assert.Equal(!outlasts, sim.World.Creatures.Any(c => c.Id == goblin.Id && CreatureDeathRules.IsCorpse(c)));
    }

    [Fact]
    public void ACreatureWithNoDeathEffectAsksNone()
    {
        (GameSimulation sim, ListEventSink events, _) = Open(0, frozenTicks: 0);

        sim.Run(8);

        Assert.Empty(Asked(events, GoblinDeathEffect));
        Assert.Empty(Asked(events, FrozenBodyExplode));
    }

    /// <summary>Bit 0x40 jumps past the effects (0x00487E92) and also past the body (0x00487F11-0x00487F13): an uncounted removal leaves no body.</summary>
    [Fact]
    public void ARemovalThatCountsNothingAsksNeitherEffectAndLeavesNoBody_Bit0x40()
    {
        (GameSimulation sim, ListEventSink events, CreatureState goblin) = Open(GoblinDeathEffect, frozenTicks: 0, uncounted: true);

        sim.Run(8);

        Assert.Contains(events.Events, e => e.Kind == "creature_died");
        Assert.Empty(Asked(events, GoblinDeathEffect));
        Assert.Empty(Asked(events, FrozenBodyExplode));
        Assert.DoesNotContain(sim.World.Creatures, c => c.Id == goblin.Id);
    }

    private const ushort BloodPool = 140;

    /// <summary>The pool (<c>0x00487F97</c>-<c>0x00487FFD</c>) is asked after the body is made: effect 140 at the head's point 5000 with
    /// the floor's z under it, else the creature's position, heading and owner the creature's, tied to nothing, once.</summary>
    [Fact]
    public void ADeathThatLeavesABodyAsksTheBloodPoolOnceAtItsHeadPointWithTheFloorsHeightAfterTheDeathEffect()
    {
        (GameSimulation sim, ListEventSink events, CreatureState goblin) = Open(GoblinDeathEffect, frozenTicks: 0);

        sim.Run(8);

        Assert.Contains(sim.World.Creatures, c => c.Id == goblin.Id && CreatureDeathRules.IsCorpse(c));
        ViewEffectRequest pool = Assert.Single(Asked(events, BloodPool));
        Assert.Equal(Keeper, pool.Owner.Value);
        Assert.Equal(new Dk2Angle(0x234), pool.Heading);
        Assert.Equal(EffectPlacement.OnCreature(goblin.Id, 5000, EffectPlacementFlags.FloorUnderPoint), pool.Placement);
        // Without a head point the request keeps the creature's x and y and the floor under it.
        Assert.Equal(new FpPosition3(new Fp32(goblin.PosX), new Fp32(goblin.PosY),
            new Fp32(FloorHeightRules.At(sim.World, sim.Database, goblin.PosX, goblin.PosY))), pool.Position);
        Assert.Equal(0, pool.AttachedCreatureId);
        List<SimEvent> all = [.. events.Events];
        Assert.True(all.FindIndex(e => e.EffectRequest?.EffectId == new EffectId(GoblinDeathEffect))
            < all.FindIndex(e => e.EffectRequest?.EffectId == new EffectId(BloodPool)));
    }

    [Fact]
    public void ADeathThatLeavesNoBodyAsksNoBloodPool()
    {
        (GameSimulation frozen, ListEventSink frozenEvents, _) = Open(GoblinDeathEffect, frozenTicks: 20);
        frozen.Run(8);
        (GameSimulation uncounted, ListEventSink uncountedEvents, _) = Open(GoblinDeathEffect, frozenTicks: 0, uncounted: true);
        uncounted.Run(8);

        Assert.Contains(frozenEvents.Events, e => e.Kind == "creature_died");
        Assert.Empty(Asked(frozenEvents, BloodPool));
        Assert.Contains(uncountedEvents.Events, e => e.Kind == "creature_died");
        Assert.Empty(Asked(uncountedEvents, BloodPool));
    }
}
