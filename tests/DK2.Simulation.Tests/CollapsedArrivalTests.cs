// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The <c>Flag</c> byte of world trigger action 1 (<c>0x00518B12</c>) and of a placed creature, whose
/// bit 7 makes the creature arrive lying down.</summary>
public sealed class CollapsedArrivalTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte ShippedFlag = 0xA9, StandingFlag = 0x29;

    private static (GameDatabase Db, WorldState World) Setup(ushort hp, CreatureFlags extra = 0)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.GoblinCreatureId ? c with { Hp = hp, Flags = c.Flags | extra } : c),
            basis.Variables, basis.KeeperSpells.Values, objects: basis.Objects.Values);
        return (db, WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Good, PlayerIds.Neutral, Keeper]));
    }

    /// <summary>A simulation whose first turn makes one Goblin through action 1.</summary>
    private static (GameSimulation Sim, CreatureState Goblin) Arrive(ushort hp, byte flag, byte player = PlayerIds.Good, CreatureFlags extra = 0)
    {
        (GameDatabase db, WorldState world) = Setup(hp, extra);
        TriggerRecord[] records =
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 5, Type = 1, RepeatCount = 1, ChildTriggerId = unchecked((ushort)-1),
                Parameters = new Dictionary<string, long>
                {
                    ["Comparison"] = 3, ["FlagId"] = 0, ["Flag"] = 1, ["IndirectFlagId"] = 0, ["Value"] = 0,
                },
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = unchecked((ushort)-1), Type = 1, ChildTriggerId = 0xFFFE,
                Parameters = new Dictionary<string, long>
                {
                    ["CreatureId"] = Dk2TerrainFixture.GoblinCreatureId, ["PlayerId"] = player, ["Level"] = 1,
                    ["Flag"] = flag, ["PosX"] = 4, ["PosY"] = 3,
                },
            },
        ];
        var sim = new GameSimulation(db, world, 1, SimulationSystems.Default(), new TriggerTree(records, 5, playerRoots: []));
        sim.Tick();
        Assert.Empty(sim.LastTriggerRun!.Partial);
        Assert.Empty(sim.LastTriggerRun.Unhandled);
        return (sim, Assert.Single(world.Creatures));
    }

    /// <summary>Turns the creature spends in state 217 before it dies.</summary>
    private static int TurnsLying(GameSimulation sim, CreatureState creature)
    {
        int lying = 0;
        for (int i = 0; i < 2000 && CreatureDeathRules.IsDying(creature) && sim.World.CreatureById(creature.Id) is not null; i++)
        {
            int before = creature.DyingTicks;
            sim.Tick();
            lying += creature.DyingTicks == before + 1 || CreatureDeathRules.IsCorpse(creature) ? 1 : 0;
        }

        return lying;
    }

    // 4000 / 6 = 666, longer than the ordinary 240; 600 / 6 = 100, shorter.
    [Theory]
    [InlineData(4000, 666)]
    [InlineData(1500, 250)]
    [InlineData(600, 100)]
    public void Bit7ArrivesDyingAndLiesAsManyTurnsAsASixthOfItsHealth(int hp, int window)
    {
        (GameSimulation sim, CreatureState goblin) = Arrive((ushort)hp, ShippedFlag);

        Assert.True(CreatureDeathRules.IsDying(goblin));
        Assert.Equal(window, CreatureDeathRules.DyingCountdown(sim.Database, goblin));
        Assert.Equal(window, TurnsLying(sim, goblin));
        Assert.True(CreatureDeathRules.IsCorpse(goblin));
    }

    [Fact]
    public void WithoutBit7TheCreatureStandsAtFullHealth()
    {
        (_, CreatureState goblin) = Arrive(4000, StandingFlag);

        Assert.False(CreatureDeathRules.IsDown(goblin));
        Assert.Equal(4000, goblin.Health);
        Assert.Equal(0, goblin.DyingTicks);
    }

    // Bits 0 and 3 to 7 are copied (0x00518BDB-0x00518C3F), 1 and 2 keep the constructor's zero.
    [Theory]
    [InlineData(0x00, 0x00, false, false)]
    [InlineData(0x29, 0x29, true, false)]
    [InlineData(0x7F, 0x79, true, true)]
    public void TheFlagByteLandsOnTheCreature(byte flag, byte expected, bool destroysRooms, bool diesInstantly)
    {
        (_, CreatureState goblin) = Arrive(4000, flag);

        Assert.Equal(expected, goblin.Flags);
        Assert.Equal(destroysRooms, goblin.DestroysRooms);
        Assert.Equal(diesInstantly, goblin.DieInstantly);
    }

    [Fact]
    public void ACreatureThatDiesInstantlyArrivesDead()
    {
        (_, CreatureState goblin) = Arrive(4000, ShippedFlag | 0x04);

        Assert.True(CreatureDeathRules.IsCorpse(goblin));
    }

    // The health routine refuses a Horned Reaper's loss (0x004B2D67), so it lies on its full health.
    [Fact]
    public void AHornedReaperIsLaidDownWithoutTheCut()
    {
        (GameSimulation sim, CreatureState goblin) = Arrive(600, ShippedFlag, extra: CreatureFlags.IsHorny);

        Assert.True(CreatureDeathRules.IsDying(goblin));
        Assert.Equal(600, CreatureDeathRules.DyingCountdown(sim.Database, goblin));
    }

    // State 44's admission adds a tenth of the maximum to what is left of the countdown (Q726).
    [Fact]
    public void PrisonAdmissionHealthCountsWhatIsLeftOfTheArrivalsOwnWindow()
    {
        (GameSimulation sim, CreatureState goblin) = Arrive(4000, ShippedFlag);

        CreatureDef definition = sim.Database.CreatureById(goblin.CreatureTypeId);
        Assert.Equal(666 + 400, PrisonRules.AdmissionHealth(sim.Database, definition, goblin));
    }

    [Fact]
    public void AnArrivalCanBeRescuedOnALairTile()
    {
        (GameSimulation sim, CreatureState goblin) = Arrive(4000, ShippedFlag, Keeper);
        var hooks = new StateHookContext(sim.World, sim.Database);
        Assert.False(CreatureDeathRules.Rescue(hooks, goblin));
        int bed = (5 * sim.World.Width) + 5;
        LairRules.PlaceBed(sim.World, sim.Database, goblin, bed);
        Assert.False(CreatureDeathRules.Rescue(hooks, goblin));
        RoomRules.Place(sim.Database, ref sim.World.Tile(5, 5), sim.Database.Room(RoomTypeId.Lair), Keeper);
        goblin.PosX = goblin.PosY = CreatureState.CentreOf(5);

        Assert.True(CreatureDeathRules.Rescue(hooks, goblin));

        Assert.False(CreatureDeathRules.IsDying(goblin));
        Assert.Equal(0, goblin.DyingTicks);
        Assert.Equal(LairRules.SelectingBedState, goblin.Dk2StateId);
    }

    [Fact]
    public void TheLongWindowSurvivesASave()
    {
        (GameSimulation sim, CreatureState goblin) = Arrive(4000, ShippedFlag);
        sim.Run(40);
        int left = CreatureDeathRules.DyingCountdown(sim.Database, goblin);
        Assert.InRange(left, 241, 665);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, SimulationSystems.Default());

        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(left, CreatureDeathRules.DyingCountdown(restored.Database, Assert.Single(restored.World.Creatures)));
    }

    // The keeper, good and neutral loaders share the tail (0x0052040F, 0x0052086C, 0x00520B6B); health
    // already under the sixth is kept (the JLE at 0x00520416).
    [Theory]
    [InlineData(100, 666)]
    [InlineData(5, 200)]
    [InlineData(0, 0)]
    public void APlacedCreatureWithBit7StartsTheLevelDying(int healthPercent, int window)
    {
        (GameDatabase db, WorldState world) = Setup(4000);
        ThingProjection.Place(world, db,
        [
            new KeeperCreatureThing(new byte[28])
            {
                X = 4, Y = 3, CreatureId = Dk2TerrainFixture.GoblinCreatureId, PlayerId = Keeper, Level = 1,
                InitialHealth = healthPercent, Flags = ShippedFlag,
            },
            new GoodCreatureThing(new byte[32])
            {
                X = 6, Y = 3, CreatureId = Dk2TerrainFixture.GoblinCreatureId, Level = 1,
                InitialHealth = healthPercent, Flags = ShippedFlag,
            },
            new NeutralCreatureThing(new byte[24])
            {
                X = 8, Y = 3, CreatureId = Dk2TerrainFixture.GoblinCreatureId, Level = 1,
                InitialHealth = healthPercent, Flags = ShippedFlag,
            },
        ]);

        _ = new GameSimulation(db, world, 1, SimulationSystems.Default());

        Assert.Equal(3, world.Creatures.Count);
        Assert.All(world.Creatures, c =>
        {
            Assert.True(CreatureDeathRules.IsDying(c));
            Assert.Equal(window, CreatureDeathRules.DyingCountdown(db, c));
        });
    }
}
