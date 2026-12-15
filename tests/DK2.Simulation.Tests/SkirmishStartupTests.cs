// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The skirmish and multiplayer start <c>0x0050C800</c>, block by block
/// (docs/research/skirmish-startup.md).</summary>
public sealed class SkirmishStartupTests
{
    private static readonly PlayerId Human = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly PlayerId Second = new PlayerId(4);
    private static readonly PlayerId Third = new PlayerId(5);
    private static readonly PlayerId Good = new PlayerId(PlayerIds.Good);
    private static readonly PlayerId Neutral = new PlayerId(PlayerIds.Neutral);
    private static readonly IReadOnlySet<PlayerId> NoComputers = new HashSet<PlayerId>();

    /// <summary>All three keepers human, so no block but the one under test acts.</summary>
    private static readonly SkirmishSettings Plain = new SkirmishSettings
    {
        Slots = new Dictionary<PlayerId, SkirmishSlot> { [Second] = SkirmishSlot.Human, [Third] = SkirmishSlot.Human },
    };

    private static GameDatabase Database(Action<GlobalVariables>? edit = null)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        GlobalVariables variables = basis.Variables.MergedWith(null);
        edit?.Invoke(variables);
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, variables,
            basis.KeeperSpells.Values, basis.Objects.Values, basis.Doors.Values, basis.Traps.Values, shots: basis.Shots.Values);
    }

    private static WorldState World(GameDatabase database, GameMode mode = GameMode.Skirmish, params byte[] players)
    {
        return WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            players.Length > 0 ? players : [PlayerIds.Good, PlayerIds.Neutral, 3, 4, 5], fogOfWarEnabled: true, gameMode: mode);
    }

    private static int AvailabilityOf(WorldState world, PlayerId player, AvailabilityKind kind, int type)
    {
        return world.Player(player).Availabilities.Where(a => a.Kind == kind && a.TypeId == type)
            .Select(a => a.Value).SingleOrDefault(-1);
    }

    [Fact]
    public void NewSettingsHoldTheRegistryDefaultsAndTheLobbysOpeningSlots()
    {
        var settings = new SkirmishSettings();

        Assert.True(settings.FogOfWar);
        Assert.False(settings.Rules.ImpenetrableWalls);
        Assert.Equal(GoldDensity.Normal, settings.Rules.GoldDensity);
        Assert.Equal(HeartDefeatDisposition.None, settings.LoseHeart);
        Assert.Equal(0, settings.DurationMinutes);
        Assert.Equal(SkirmishSlot.Human, settings.SlotOf(Human));
        Assert.Equal(SkirmishSlot.Computer(0), settings.SlotOf(Second));
        Assert.Equal(SkirmishSlot.Empty, settings.SlotOf(Third));
        Assert.Empty(settings.Teams);
    }

    [Theory]
    [InlineData(GameMode.Campaign)]
    [InlineData(GameMode.MyPetDungeon)]
    public void TheCampaignAndPetDungeonSkipEveryBlock(GameMode mode)
    {
        GameDatabase database = Database();
        WorldState world = World(database, mode);

        SkirmishStartupRules.Apply(world, database, SkirmishSettings.ForMap(database) with
        {
            FogOfWar = false, DurationMinutes = 5, LoseHeart = HeartDefeatDisposition.TransferDungeon,
            Rules = new SessionRules { ImpenetrableWalls = true, GoldDensity = GoldDensity.Doubled },
        }, NoComputers);

        Assert.Equal(new GameSimulation(database, World(database, mode), 1, []).StateHash(),
            new GameSimulation(database, world, 1, []).StateHash());
    }

    // Block 3, 0x00451EF0.
    [Fact]
    public void FogOffExploresTheWholeMapForEveryone()
    {
        GameDatabase database = Database();
        WorldState world = World(database);

        SkirmishStartupRules.Apply(world, database, Plain with { FogOfWar = false }, NoComputers);

        for (int i = 0; i < world.TileCount; i++)
        {
            Assert.True(world.TileAtIndex(i).IsExploredBy(Human));
            Assert.True(world.TileAtIndex(i).IsExploredBy(Second));
        }
    }

    // Block 3, 0x00451FD0: own land is tiles 1..3 square, so row and column 4 join it and the edge is hidden.
    [Fact]
    public void FogOnShowsAHumanTheirOwnLandAndItsNeighboursButNeverTheMapsEdge()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        Assert.False(world.Tile(4, 2).IsExploredBy(Human));

        SkirmishStartupRules.Apply(world, database, Plain, NoComputers);

        Assert.True(world.Tile(2, 2).IsExploredBy(Human));
        Assert.True(world.Tile(4, 2).IsExploredBy(Human));
        Assert.True(world.Tile(2, 4).IsExploredBy(Human));
        Assert.False(world.Tile(4, 4).IsExploredBy(Human));
        Assert.False(world.Tile(0, 2).IsExploredBy(Human));
        Assert.False(world.Tile(2, 0).IsExploredBy(Human));
    }

    // The local player is seeded whatever its own record says; another keeper only when human.
    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void FogOnSeedsAComputerKeeperOnlyWhenItIsTheLocalPlayer(byte keeper, bool seeded)
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        var computer = new PlayerId(keeper);
        world.Tile(10, 6).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(10, 6).OwnerPlayerId = keeper;

        SkirmishStartupRules.Apply(world, database, Plain, new HashSet<PlayerId> { computer });

        Assert.Equal(seeded, world.Tile(11, 6).IsExploredBy(computer));
    }

    // Block 5 and the non-Imp's test at 0x00496E68.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ImpenetrableWallsStopAnImpAtAnEnemysWallAndAnyOtherDiggerAtAnyWall(bool impenetrable)
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        SkirmishStartupRules.Apply(world, database, Plain with { Rules = new SessionRules { ImpenetrableWalls = impenetrable } }, NoComputers);
        GameDatabase played = new GameSimulation(database, world, 1, []).Database;

        int imp = TileWorkRules.PerApplication(played, TileWorkKind.DigEnemyWall);
        int other = TileWorkRules.NonImpDigPerApplication(played, EfficiencyRules.BaseModifier);

        Assert.Equal(impenetrable, imp == 0);
        Assert.Equal(impenetrable, other == 0);
        Assert.NotEqual(0, TileWorkRules.PerApplication(played, TileWorkKind.DigOwnWall));
        Assert.NotEqual(0, database[VariableTypeId.DigEnemyWallHealth]);
    }

    // Block 6: terrain 6 only.
    [Theory]
    [InlineData(GoldDensity.Halved, 1500)]
    [InlineData(GoldDensity.Normal, 3000)]
    [InlineData(GoldDensity.Doubled, 6000)]
    public void GoldDensityScalesASeamAndLeavesGemsAlone(GoldDensity density, int expected)
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        SkirmishStartupRules.Apply(world, database, Plain with { Rules = new SessionRules { GoldDensity = density } }, NoComputers);

        GameDatabase played = new GameSimulation(database, world, 1, []).Database;

        Assert.Equal(expected, played.TerrainById(Dk2TerrainFixture.Gold).GoldValue);
        Assert.Equal(3000, played.TerrainById(Dk2TerrainFixture.Gems).GoldValue);
        Assert.Equal(density == GoldDensity.Normal, ReferenceEquals(database, played));
    }

    // Block 7: minutes x 60 x 4 turns.
    [Theory]
    [InlineData(0, 77)]
    [InlineData(10, 2400)]
    public void TheDurationBecomesTheLevelsTimeLimitUnlessItIsZero(ushort minutes, int expected)
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        world.Triggers.LevelTimeLimit = 77;

        SkirmishStartupRules.Apply(world, database, Plain with { DurationMinutes = minutes }, NoComputers);

        Assert.Equal(expected, world.Triggers.LevelTimeLimit);
    }

    // Block 8, rows 37 then 36: cleared, then added to, for every keeper.
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(9)]
    public void EachPoolIsClearedBeforeItsCountIsAdded(int count)
    {
        const byte goblin = Dk2TerrainFixture.GoblinCreatureId, warlock = Dk2TerrainFixture.WarlockCreatureId;
        GameDatabase database = Database(v =>
        {
            v.CreaturePool.Clear();
            v.CreaturePool.Add(new CreaturePoolEntry(goblin, 5, 4));
            v.CreaturePool.Add(new CreaturePoolEntry(warlock, 3, 4));
        });
        WorldState world = World(database);

        SkirmishStartupRules.Apply(world, database, Plain with { CreaturePools = [new SkirmishListRow(goblin, count)] }, NoComputers);

        Assert.Equal(count, PortalRules.PoolRemaining(world, database, Human, goblin));
        Assert.Equal(count, PortalRules.PoolRemaining(world, database, Second, goblin));
        Assert.Equal(3, PortalRules.PoolRemaining(world, database, Second, warlock));
        Assert.DoesNotContain(world.Player(Second).CreaturePoolDrawn, d => d.Drawn == 0);
    }

    // Block 8: one row of each list, for a type the level names and one it does not.
    [Theory]
    [InlineData(AvailabilityKind.Room)]
    [InlineData(AvailabilityKind.Door)]
    [InlineData(AvailabilityKind.Trap)]
    [InlineData(AvailabilityKind.Spell)]
    public void EachListSetsItsTypesForEveryKeeperAndLeavesTheRest(AvailabilityKind kind)
    {
        GameDatabase database = Database(v =>
        {
            v.Availabilities.Clear();
            v.Availabilities.Add(new AvailabilityEntry((ushort)kind, 4, 1, 1));
            v.Availabilities.Add(new AvailabilityEntry((ushort)kind, 4, 99, 2));
        });
        WorldState world = World(database);
        SkirmishListRow[] rows = [new SkirmishListRow(1, 3)];
        SkirmishSettings settings = kind switch
        {
            AvailabilityKind.Room => Plain with { Rooms = rows },
            AvailabilityKind.Door => Plain with { Doors = rows },
            AvailabilityKind.Trap => Plain with { Traps = rows },
            _ => Plain with { Spells = rows },
        };

        SkirmishStartupRules.Apply(world, database, settings, NoComputers);

        Assert.Equal(3, AvailabilityOf(world, Human, kind, 1));
        Assert.Equal(3, AvailabilityOf(world, Second, kind, 1));
        Assert.Equal(2, AvailabilityOf(world, Second, kind, 99));
        Assert.Equal(-1, AvailabilityOf(world, Good, kind, 1));
    }

    // 0x0050CAF7: the trap loop passes the row's number where the others pass its type.
    [Fact]
    public void ATrapRowSetsTheTrapOfItsPlaceInTheList()
    {
        GameDatabase database = Database(v => v.Availabilities.Clear());
        WorldState world = World(database);

        SkirmishStartupRules.Apply(world, database, Plain with
        {
            Traps = [new SkirmishListRow(1, 2), new SkirmishListRow(2, 1), new SkirmishListRow(Dk2TerrainFixture.JackInTheBoxTrapId, 3)],
        }, NoComputers);

        Assert.Equal(2, AvailabilityOf(world, Human, AvailabilityKind.Trap, 1));
        Assert.Equal(1, AvailabilityOf(world, Human, AvailabilityKind.Trap, 2));
        Assert.Equal(3, AvailabilityOf(world, Human, AvailabilityKind.Trap, 3));
        Assert.Equal(-1, AvailabilityOf(world, Human, AvailabilityKind.Trap, Dk2TerrainFixture.JackInTheBoxTrapId));
    }

    // 0x0053F600: player 0 and 3, the last record winning; 4 reads 1, 2 reads 3 but for a spell.
    [Fact]
    public void TheListsTakeTheMapsValuesForPlayerThree()
    {
        const byte goblin = Dk2TerrainFixture.GoblinCreatureId;
        GameDatabase database = Database(v =>
        {
            v.Availabilities.Clear();
            v.Availabilities.Add(new AvailabilityEntry((ushort)AvailabilityKind.Room, 0, (int)RoomTypeId.Lair, 2));
            v.Availabilities.Add(new AvailabilityEntry((ushort)AvailabilityKind.Room, 0, (int)RoomTypeId.Treasury, 3));
            v.Availabilities.Add(new AvailabilityEntry((ushort)AvailabilityKind.Room, 3, (int)RoomTypeId.Treasury, 4));
            v.Availabilities.Add(new AvailabilityEntry((ushort)AvailabilityKind.Room, 4, (int)RoomTypeId.Hatchery, 3));
            v.Availabilities.Add(new AvailabilityEntry((ushort)AvailabilityKind.Spell, 3, Dk2TerrainFixture.CreateImpSpellId, 2));
            v.CreaturePool.Clear();
            v.CreaturePool.Add(new CreaturePoolEntry(goblin, 4, 0));
            v.CreaturePool.Add(new CreaturePoolEntry(goblin, 7, 3));
            v.CreaturePool.Add(new CreaturePoolEntry(goblin, 9, 4));
        });

        var settings = SkirmishSettings.ForMap(database);

        Assert.Contains(new SkirmishListRow((byte)RoomTypeId.Lair, 3), settings.Rooms);
        Assert.Contains(new SkirmishListRow((byte)RoomTypeId.Treasury, 1), settings.Rooms);
        Assert.Contains(new SkirmishListRow((byte)RoomTypeId.Hatchery, 1), settings.Rooms);
        Assert.Contains(new SkirmishListRow(Dk2TerrainFixture.CreateImpSpellId, 2), settings.Spells);
        Assert.Equal(new SkirmishListRow(goblin, 7), Assert.Single(settings.CreaturePools, r => r.TypeId == goblin));
        Assert.DoesNotContain(settings.CreaturePools, r => r.TypeId == Dk2TerrainFixture.ImpCreatureId);
        Assert.DoesNotContain(settings.Rooms, r => r.TypeId == (byte)RoomTypeId.DungeonHeart);
    }

    // Block 9: 9 takes the Heart in the keeper's own name; a human or computer slot keeps it.
    [Fact]
    public void AnEmptySlotLosesItsHeartOnTheFirstTurnAndNobodyIsCredited()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        SkirmishStartupRules.Apply(world, database, Plain with
        {
            Slots = new Dictionary<PlayerId, SkirmishSlot> { [Second] = SkirmishSlot.Computer(3) },
        }, new HashSet<PlayerId> { Second });
        var sim = new GameSimulation(database, world, 1, [new HeartDestructionSystem(), new DungeonHeartSystem()]);
        Assert.Equal(database[VariableTypeId.DungeonHeartObjectHealth], world.Player(Second).HeartHealth);
        Assert.Equal(0, world.Player(Third).HeartHealth);

        sim.Tick();

        Assert.Equal(Third.Value, world.Player(Third).KilledByPlayerId);
        Assert.Equal(PlayerStatus.Conquered, world.Player(Third).Status);
        Assert.NotEqual(PlayerStatus.Won, world.Player(Human).Status);
        Assert.All(new[] { Human, Second, Third }, id => Assert.Equal(0u, (uint)world.Player(id).Statistics.DungeonHeartsDestroyed));
    }

    [Fact]
    public void WithEveryOtherSlotEmptyTheHumanWinsOnTheFirstTurn()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        SkirmishStartupRules.Apply(world, database, Plain with { Slots = new Dictionary<PlayerId, SkirmishSlot>() }, NoComputers);

        new GameSimulation(database, world, 1, [new HeartDestructionSystem(), new DungeonHeartSystem()]).Tick();

        Assert.Equal(PlayerStatus.Won, world.Player(Human).Status);
    }

    [Fact]
    public void AComputerSlotOrTheLevelsOwnFlagMakesAComputerKeeper()
    {
        SkirmishSettings settings = Plain with
        {
            Slots = new Dictionary<PlayerId, SkirmishSlot> { [Second] = SkirmishSlot.Human, [Third] = SkirmishSlot.Computer(8) },
        };

        Assert.Equal([Third], SkirmishStartupRules.ComputersOf(settings, [Player(3), Player(4), Player(5)]));
        Assert.Equal([Second, Third], SkirmishStartupRules.ComputersOf(settings, [Player(3), Player(4, ai: true), Player(5)]).Order());
        Assert.Throws<ArgumentOutOfRangeException>(() => SkirmishSlot.Computer(9));
    }

    // Block 10: either order of a pair; never a computer keeper.
    [Theory]
    [InlineData(3, 4, false, true)]
    [InlineData(4, 3, false, true)]
    [InlineData(3, 4, true, false)]
    public void TeamedHumansAreAlliedBothWays(byte first, byte second, bool secondIsComputer, bool allied)
    {
        GameDatabase database = Database(v => v.Alliances.Clear());
        WorldState world = World(database, GameMode.Multiplayer);

        SkirmishStartupRules.Apply(world, database, Plain with { Teams = [new SkirmishTeam(new PlayerId(first), new PlayerId(second))] },
            secondIsComputer ? new HashSet<PlayerId> { Second } : NoComputers);

        Assert.Equal(allied, world.AreAllied(Human, Second.Value));
        Assert.Equal(allied, world.AreAllied(Second, Human.Value));
        Assert.False(world.AreAllied(Human, Third.Value));
        foreach (PlayerId player in new[] { Good, Human, Second, Third })
        {
            Assert.True(world.AreAllied(player, PlayerIds.Neutral));
            Assert.True(world.AreAllied(Neutral, player.Value));
        }
    }

    // 0x0050CCC8 asks of the last human met. The list runs from the last PLAYERS record to the first, so a
    // computer keeper recorded just before the neutral player is left out.
    [Fact]
    public void AComputerKeeperMetStraightAfterTheNeutralPlayerIsNotAlliedWithIt()
    {
        GameDatabase database = Database(v => v.Alliances.Clear());
        WorldState world = World(database, GameMode.Skirmish, 4, PlayerIds.Neutral, 3);

        SkirmishStartupRules.Apply(world, database, Plain, new HashSet<PlayerId> { Second });

        Assert.True(world.AreAllied(Human, PlayerIds.Neutral));
        Assert.False(world.AreAllied(Second, PlayerIds.Neutral));
    }

    [Fact]
    public void ARestoredOrCopiedGameKeepsItsRulesItsTimeLeftAndItsDeadKeeper()
    {
        GameDatabase database = Database();
        WorldState world = World(database);
        SkirmishStartupRules.Apply(world, database, Plain with
        {
            Slots = new Dictionary<PlayerId, SkirmishSlot> { [Second] = SkirmishSlot.Human },
            DurationMinutes = 1, LoseHeart = HeartDefeatDisposition.TransferDungeon,
            Rules = new SessionRules { ImpenetrableWalls = true, GoldDensity = GoldDensity.Doubled },
        }, NoComputers);
        var sim = new GameSimulation(database, world, 1, []);
        sim.Run(10);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), database, []);

        Assert.Equal(sim.StateHash(), restored.StateHash());
        Assert.Equal(0, restored.World.Player(Third).HeartHealth);
        Assert.Equal(Third.Value, restored.World.Player(Third).KilledByPlayerId);
        Assert.True(restored.World.Player(Second).HeartHealth > 0);
        Assert.Equal(6000, GameSimulation.Resume(database, WorldState.CopyOf(world), new SimRandom(1), [])
            .Database.TerrainById(Dk2TerrainFixture.Gold).GoldValue);
        Assert.Equal(world.SessionRules, restored.World.SessionRules);
        Assert.Equal(6000, restored.Database.TerrainById(Dk2TerrainFixture.Gold).GoldValue);
        Assert.Equal(0, restored.Database[VariableTypeId.DigEnemyWallHealth]);
        Assert.Equal(230, restored.World.Triggers.LevelTimeLimit);
        Assert.Equal(HeartDefeatDisposition.TransferDungeon, restored.World.HeartDefeatDisposition);
        Assert.Equal(6000, WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, [])
            .Database.TerrainById(Dk2TerrainFixture.Gold).GoldValue);
    }

    [Fact]
    public void TheHashCoversEachSessionRule()
    {
        GameDatabase database = Database();
        var hashes = new HashSet<ulong>();
        foreach (SessionRules rules in new[]
        {
            SessionRules.Unchanged, new SessionRules { ImpenetrableWalls = true }, new SessionRules { GoldDensity = GoldDensity.Doubled },
        })
        {
            WorldState world = World(database);
            SkirmishStartupRules.Apply(world, database, Plain with { Rules = rules }, NoComputers);
            hashes.Add(new GameSimulation(database, world, 1, []).StateHash());
        }

        Assert.Equal(3, hashes.Count);
    }

    [Fact]
    public void ADatabaseTakesOneSetOfSessionRulesOnly()
    {
        GameDatabase doubled = Database().ForSession(new SessionRules { GoldDensity = GoldDensity.Doubled });

        Assert.Same(doubled, doubled.ForSession(new SessionRules { GoldDensity = GoldDensity.Doubled }));
        Assert.Throws<ArgumentException>(() => doubled.ForSession(SessionRules.Unchanged));
        Assert.Throws<InvalidOperationException>(() => doubled.ForLevel(new GlobalVariables()));
    }

    private static PlayerDef Player(byte id, bool ai = false)
    {
        return new PlayerDef
        {
            PlayerId = id, Name = "", StartingGold = 0, HasAiFlag = ai, TriggerId = 0, CameraX = 0, CameraY = 0, Ai = null!,
        };
    }
}
