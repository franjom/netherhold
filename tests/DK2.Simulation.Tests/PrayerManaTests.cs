// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>What a prayer earns its keeper (<c>0x0047BACD</c>-<c>0x0047BBA2</c>, temple-states.md).</summary>
public sealed class PrayerManaTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Enemy = 4;
    private const byte Vampire = Dk2TerrainFixture.VampireCreatureId;
    private const int Word = 20;
    private static readonly TilePos At = new TilePos(1, 3);

    private static (GameSimulation Sim, CreatureState Vampire, ListEventSink Events) Start(int word = Word, int level = 1, int bornTo = Keeper, int bonus = 0)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        GlobalVariables variables = basis.Variables;
        variables.CreatureStats.Add(new CreatureStatEntry((int)CreatureStatId.ManaGeneratedByPrayer, 150, 4, FirstPerson: false));
        variables.Misc[VariableTypeId.PercentageOfManaGainedBySacrificing] =
            new MiscVariable(VariableTypeId.PercentageOfManaGainedBySacrificing, bonus, 0, 0);
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Vampire ? c with { ManaGeneratedByPrayerPerSecond = (ushort)word } : c),
            variables, basis.KeeperSpells.Values, objects: basis.Objects.Values, shots: basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper, Enemy]);
        for (int y = 1; y <= 5; y++)
        {
            for (int x = 1; x <= 5; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Temple), Keeper);
            }
        }

        CreatureState it = world.SpawnCreature(db, Vampire, (byte)bornTo, At);
        if (bornTo != Keeper)
        {
            world.ChangeCreatureOwner(it, Keeper);
        }

        it.Level = level;
        it.CurrentJob = JobType.Praying;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, TempleStep.PrayingState);
        it.HeldPlace = new RoomPlace((At.Y * world.Width) + At.X, RoomCapacityRules.Units);
        world.Player(Keeper).Mana = 1000;
        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, [new CreatureJobSystem()]);
        sim.ObserveWith(events);
        return (sim, it, events);
    }

    /// <summary>The prayers so far: each heals or calms, and says so.</summary>
    private static int Prayers(ListEventSink events)
    {
        return events.Events.Count(e => e.Kind == "prayed");
    }

    [Fact]
    public void EachPrayerEarnsTheRecordsWord()
    {
        (GameSimulation sim, _, ListEventSink events) = Start();
        sim.Run(4);
        Assert.Equal((0, 1000), (Prayers(events), sim.World.Player(Keeper).Mana));
        sim.Run(8);
        Assert.Equal(2, Prayers(events));
        Assert.Equal(1000 + (2 * Word), sim.World.Player(Keeper).Mana);
        Assert.Equal(2 * Word, sim.World.Player(Keeper).OneShotManaGained);
        Assert.Equal(0, sim.World.Player(Enemy).OneShotManaGained);
    }

    [Theory]
    [InlineData(4, Keeper, 30)]     // 150 per cent of 20
    [InlineData(3, Keeper, 20)]
    [InlineData(1, Enemy, 40)]      // changed owner: x += x * (0 + 100) / 100
    [InlineData(4, Enemy, 60)]
    public void TheLevelScalesItAndAConvertedCreatureEarnsDouble(int level, int bornTo, int mana)
    {
        (GameSimulation sim, CreatureState vampire, ListEventSink events) = Start(level: level, bornTo: bornTo);
        Assert.Equal(bornTo != Keeper, vampire.HasBeenConverted);
        sim.Run(5);
        Assert.Equal(1, Prayers(events));
        Assert.Equal(1000 + mana, sim.World.Player(Keeper).Mana);
    }

    [Fact]
    public void TheVariableAddsToAConvertedCreaturesShare()
    {
        (GameSimulation sim, _, _) = Start(bornTo: Enemy, bonus: 50);
        sim.Run(5);
        Assert.Equal(1000 + 20 + 30, sim.World.Player(Keeper).Mana);
    }

    [Fact]
    public void AtTheCeilingTheManaIsLostButTheIncomeStillCountsIt()
    {
        (GameSimulation sim, _, _) = Start();
        int most = ManaRules.Threshold(sim.Database);
        sim.World.Player(Keeper).Mana = most - 5;
        sim.Run(5);
        Assert.Equal((most, Word), (sim.World.Player(Keeper).Mana, sim.World.Player(Keeper).OneShotManaGained));
    }

    [Fact]
    public void ItsAmountFloatsInBlueOverTheCreature()
    {
        (GameSimulation sim, CreatureState vampire, ListEventSink events) = Start();
        sim.Run(5);
        ViewEffectRequest shown = Assert.Single(
            events.Events.Where(e => e.EffectRequest?.Amount is not null).Select(e => e.EffectRequest!.Value));
        Assert.Equal(new EffectId(CostNumberRules.ManaEffectId), shown.EffectId);
        Assert.Equal((Word, new PlayerId(Keeper)), (shown.Amount, shown.Owner));
        Assert.Equal(vampire.Tile, shown.Tile);
    }

    [Fact]
    public void TheConvertedMarkIsHashedAndSaved_AndStaysWhenTheCreatureGoesBack()
    {
        (GameSimulation sim, CreatureState vampire, _) = Start();
        ulong before = sim.StateHash();
        vampire.HasBeenConverted = true;
        Assert.NotEqual(before, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database);
        Assert.True(Assert.Single(restored.World.Creatures).HasBeenConverted);
        Assert.Equal(sim.StateHash(), restored.StateHash());

        vampire.HasBeenConverted = false;
        sim.World.ChangeCreatureOwner(vampire, Keeper);
        Assert.False(vampire.HasBeenConverted);   // the same owner is no change
        sim.World.ChangeCreatureOwner(vampire, Enemy);
        sim.World.ChangeCreatureOwner(vampire, Keeper);
        Assert.True(vampire.HasBeenConverted);
    }
}
