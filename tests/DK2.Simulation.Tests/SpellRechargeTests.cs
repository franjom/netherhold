// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The keeper frame's walk over its spells (<c>0x004BB592</c>-<c>0x004BB609</c>): no recharge without the mana.</summary>
public sealed class SpellRechargeTests
{
    private const byte Keeper = 3;
    private const byte Spell = CallToArmsRules.SpellId;

    [Fact]
    public void ARechargeStandsStillWhileTheSpellCannotBePaidAndGoesOnWhereItStopped()
    {
        (GameSimulation sim, WorldState world, KeeperSpellDef spell) = Setup(mana: 5000);
        sim.Run(4);
        long left = Left(world, spell);
        Assert.Equal((1L, 4L), (Row(world).LastCastTick, Row(world).LastCheckedTick));

        world.Player(Keeper).Mana = 4999;
        sim.Run(60);
        Assert.Equal(left, Left(world, spell));
        Assert.Equal((61L, 64L), (Row(world).LastCastTick, Row(world).LastCheckedTick));

        world.Player(Keeper).Mana = 5000;
        sim.Run(5);
        Assert.Equal(left - 5, Left(world, spell));
    }

    [Fact]
    public void AFreeSpellAlwaysRechargesAndOneNeverCastKeepsNoStamp()
    {
        (GameSimulation sim, WorldState world, KeeperSpellDef _) = Setup(mana: -10, cost: 0);
        sim.Run(8);
        Assert.Equal((1L, 8L), (Row(world).LastCastTick, Row(world).LastCheckedTick));

        (sim, world, _) = Setup(mana: 0);
        world.Player(Keeper).Availabilities[0] = Row(world) with { LastCastTick = 0, LastCheckedTick = 0 };
        sim.Run(8);
        Assert.Equal((0L, 0L), (Row(world).LastCastTick, Row(world).LastCheckedTick));
    }

    /// <summary>A fallen keeper's frame ends before the walk (<c>0x004BB2AB</c>), unless it plays on.</summary>
    [Theory]
    [InlineData(false, 1, 1)]
    [InlineData(true, 8, 8)]
    public void AFallenKeepersStampsRest(bool playsOn, long cast, long looked)
    {
        (GameSimulation sim, WorldState world, KeeperSpellDef _) = Setup(mana: 0);
        world.Player(Keeper).KilledByPlayerId = 4;
        world.Player(Keeper).KeeperFrameAfterDefeat = playsOn;
        sim.Run(8);
        Assert.Equal((cast, looked), (Row(world).LastCastTick, Row(world).LastCheckedTick));
    }

    [Fact]
    public void TheKeeperFrameWalksItsSpellsAfterItsManaAndBeforeItsHand()
    {
        List<string> order = [.. SimulationSystems.Default().Select(s => s.GetType().Name)];
        int walk = order.IndexOf(nameof(SpellRechargeSystem));
        Assert.InRange(walk, order.IndexOf(nameof(ManaSystem)) + 1, order.IndexOf(nameof(HandActionSystem)) - 1);
    }

    private static AvailabilityState Row(WorldState world)
    {
        return Assert.Single(world.Player(Keeper).Availabilities);
    }

    private static long Left(WorldState world, KeeperSpellDef spell)
    {
        return KeeperSpellRules.CooldownRemaining(Row(world), spell, world.CurrentTick);
    }

    private static (GameSimulation Sim, WorldState World, KeeperSpellDef Spell) Setup(int mana, int cost = 5000)
    {
        GameDatabase fixture = Dk2TerrainFixture.Database();
        KeeperSpellDef spell = fixture.KeeperSpellById(Spell)! with { ManaCost = cost, CooldownRaw = 60 * Fp32.One };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: [spell], objects: fixture.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        world.Player(Keeper).Mana = mana;
        world.Player(Keeper).Availabilities.Clear();
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Spell, Spell, 3, LastCastTick: 1, LastCheckedTick: 1));
        return (new GameSimulation(db, world, 1, [new SpellRechargeSystem()]), world, spell);
    }
}
