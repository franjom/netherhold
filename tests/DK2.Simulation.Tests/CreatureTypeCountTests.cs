// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>A keeper's creature counts by type (<c>0x004BA7D0</c>, and the portal's walk of the list).</summary>
public sealed class CreatureTypeCountTests
{
    private const byte Goblin = Dk2TerrainFixture.GoblinCreatureId;
    private const byte Imp = Dk2TerrainFixture.ImpCreatureId;
    private const byte Grubb = 90;
    private const byte Dwarf = 91;

    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly PlayerId Rival = new PlayerId(PlayerIds.FirstKeeper + 1);

    private static (GameDatabase Database, WorldState World) Setup()
    {
        CreatureDef goblin = Dk2TerrainFixture.Goblin();
        CreatureDef imp = Dk2TerrainFixture.Imp();
        GameDatabase database = Dk2TerrainFixture.Database(
            goblin with { CreatureId = Grubb, Flags = goblin.Flags | CreatureFlags.IsUnique, UniqueBaseCreatureId = Goblin },
            imp with { CreatureId = Dwarf });
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value, Rival.Value]);
        return (database, world);
    }

    private static CreatureState Spawn(GameDatabase database, WorldState world, byte type)
    {
        return world.SpawnCreature(database, type, Keeper, new TilePos(2, 2));
    }

    [Fact]
    public void AUniqueCountsAsItsBaseTypeWhileOwnedAndAfterALoad()
    {
        (GameDatabase database, WorldState world) = Setup();
        Spawn(database, world, Goblin);
        CreatureState grubb = Spawn(database, world, Grubb);
        var simulation = new GameSimulation(database, world, 1, []);

        Assert.Equal(2, PortalRules.CreatureCountOfType(world, Keeper, Goblin));
        Assert.Equal(0, PortalRules.CreatureCountOfType(world, Keeper, Grubb));
        Assert.Equal(2, PrisonRules.SkeletonCount(world, Keeper.Value, Goblin));
        WorldState loaded = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, []).World;
        Assert.Equal(2, PortalRules.CreatureCountOfType(loaded, Keeper, Goblin));

        world.ChangeCreatureOwner(grubb, Rival);

        Assert.Equal(1, PortalRules.CreatureCountOfType(world, Keeper, Goblin));
        Assert.Equal(1, PortalRules.CreatureCountOfType(world, Rival, Goblin));
    }

    [Fact]
    public void ACorpseIsInNoCount()
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureDeathRules.BecomeCorpse(world, database, Spawn(database, world, Goblin));

        Assert.Equal(0, PortalRules.CreatureCountOfType(world, Keeper, Goblin));
        Assert.Equal(0, PrisonRules.SkeletonCount(world, Keeper.Value, Goblin));
    }

    [Fact]
    public void ADwarfIsNoImpToTheSupplyThePriceOrTheUpkeep()
    {
        (GameDatabase database, WorldState world) = Setup();
        int minimum = ImpSupplyRules.MinimumImps(database);
        for (int i = 0; i < minimum; i++)
        {
            Spawn(database, world, Imp);
        }

        int cost = ImpSupplyRules.CreateImpCost(world, database, Keeper);
        int index = Enumerable.Range(0, world.PlayerCount).Single(i => world.PlayerAtIndex(i).PlayerId == Keeper);
        int upkeep = ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex(world, database)[index];

        Spawn(database, world, Dwarf);

        Assert.Equal(minimum, ImpSupplyRules.ImpCount(world, Keeper));
        Assert.Equal(cost, ImpSupplyRules.CreateImpCost(world, database, Keeper));
        Assert.Equal(upkeep, ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex(world, database)[index]);
        Spawn(database, world, Imp);
        Assert.Equal(2 * cost, ImpSupplyRules.CreateImpCost(world, database, Keeper));
    }
}
