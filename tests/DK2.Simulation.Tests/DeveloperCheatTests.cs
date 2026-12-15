// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>DK2's seven unsent cheat actions, from the developer console (cheats.md §8).</summary>
public sealed class DeveloperCheatTests
{
    private static readonly PlayerId Keeper = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly PlayerId Rival = new PlayerId(PlayerIds.FirstKeeper + 1);

    private static (GameDatabase Database, WorldState World) Setup()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [PlayerIds.Good, PlayerIds.Neutral, Keeper.Value, Rival.Value]);
        return (database, world);
    }

    private static void Run(GameDatabase database, WorldState world, DeveloperCheat cheat, params ISimulationSystem[] systems)
    {
        new GameSimulation(database, world, 1, systems).Tick(InputFrame.Of(new DeveloperCheatCommand(Keeper, cheat)));
    }

    [Fact]
    public void TheGrantFillsGoldAndManaOpensEveryListedTypeAndShowsTheMap()
    {
        (GameDatabase database, WorldState world) = Setup();
        world.LocalPlayerId = Keeper;
        RoomRules.Place(database, ref world.Tile(5, 5), database.Room(RoomTypeId.Treasury), Keeper.Value);
        for (int i = 0; i < world.Player(Keeper).Availabilities.Count; i++)
        {
            world.Player(Keeper).Availabilities[i] = world.Player(Keeper).Availabilities[i] with { Value = 1 };
        }

        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Room, (int)RoomTypeId.Treasury, 1));
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Creature, 1, 1));
        world.Player(Keeper).Mana = 100;

        Run(database, world, DeveloperCheat.GrantEverything);

        Assert.Equal(Math.Min(10000, GoldStore.Capacity(world, database, world.TileIndex(new TilePos(5, 5)))),
            world.Tile(5, 5).GoldHeld);
        Assert.Equal(10100, world.Player(Keeper).Mana);
        Assert.Equal(RoomNeedRules.Available, world.Availability(Keeper, AvailabilityKind.Room, (int)RoomTypeId.Treasury));
        Assert.Equal(1, world.Availability(Keeper, AvailabilityKind.Creature, 1));
        Assert.True(world.Tile(0, 0).IsExploredBy(Keeper));
        Assert.Equal(0, world.Player(Rival).Mana);
        Assert.Equal(CheatFlags.ConsoleCommand, world.Player(Keeper).CheatFlags);
        Assert.Equal(CheatFlags.None, world.Player(Rival).CheatFlags);
    }

    [Theory]
    [InlineData(DeveloperCheat.CompleteTraps, false, true)]
    [InlineData(DeveloperCheat.CompleteDoors, true, false)]
    [InlineData(DeveloperCheat.GrantEverything, false, false)]
    public void BlueprintsOfTheIssuerAloneAreFinishedAndUnlisted(DeveloperCheat cheat, bool trapLeft, bool doorLeft)
    {
        (GameDatabase database, WorldState world) = Setup();
        Place(database, world, Keeper, new TilePos(3, 3));
        Place(database, world, Rival, new TilePos(7, 7));

        Run(database, world, cheat);

        Assert.Equal(trapLeft, world.Traps[0].UnderConstruction);
        Assert.Equal(doorLeft, world.Doors[0].UnderConstruction);
        Assert.Equal((trapLeft ? 1 : 0) + (doorLeft ? 1 : 0), world.Player(Keeper).Blueprints.Count);
        Assert.True(world.Traps[1].UnderConstruction);
        Assert.True(world.Doors[1].UnderConstruction);
        Assert.Equal(2, world.Player(Rival).Blueprints.Count);
    }

    [Fact]
    public void AnInvulnerableHeartTakesNoBlowAndNoRegenerationAndSurvivesASave()
    {
        (GameDatabase database, WorldState world) = Setup();
        int health = world.Player(Keeper).HeartHealth;
        var simulation = new GameSimulation(database, world, 1, []);
        simulation.Tick(InputFrame.Of(new DeveloperCheatCommand(Keeper, DeveloperCheat.HeartInvulnerable)));

        Assert.False(world.DamageHeart(Keeper, health, Rival));
        world.RegenerateHeart(Keeper, 5);

        Assert.Equal(health, world.Player(Keeper).HeartHealth);
        Assert.Equal(0, world.Player(Keeper).HeartLastAttackerPlayerId);
        Assert.True(world.DamageHeart(Rival, world.Player(Rival).HeartHealth, Keeper));
        ulong saved = simulation.StateHash();
        world.Player(Keeper).HeartInvulnerable = false;
        Assert.NotEqual(saved, simulation.StateHash());
        world.Player(Keeper).HeartInvulnerable = true;
        world.Player(Keeper).CheatFlags = CheatFlags.None;
        Assert.NotEqual(saved, simulation.StateHash());
        world.Player(Keeper).CheatFlags = CheatFlags.ConsoleCommand;
        WorldState copy = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(simulation), database, []).World;
        Assert.True(copy.Player(Keeper).HeartInvulnerable);
        Assert.Equal(CheatFlags.ConsoleCommand, copy.Player(Keeper).CheatFlags);
    }

    [Theory]
    [InlineData(DeveloperCheat.KillHeroes, false)]
    [InlineData(DeveloperCheat.KillOthersCreatures, true)]
    public void TheKillsTakeTheirPlayersCreaturesTheSameTurn(DeveloperCheat cheat, bool everyone)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState own = Spawn(database, world, Keeper.Value, 2);
        CreatureState hero = Spawn(database, world, PlayerIds.Good, 3);
        CreatureState neutral = Spawn(database, world, PlayerIds.Neutral, 4);
        CreatureState rival = Spawn(database, world, Rival.Value, 5);

        Run(database, world, cheat, new CreatureRemovalSystem());

        Assert.True(Alive(world, own));
        Assert.False(Alive(world, hero));
        Assert.Equal(!everyone, Alive(world, neutral));
        Assert.Equal(!everyone, Alive(world, rival));
    }

    [Fact]
    public void ACreatureAlreadyDyingIsKilledToo()
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState hero = Spawn(database, world, PlayerIds.Good, 3);
        hero.Health = 0;
        hero.Dk2StateId = CreatureDeathRules.DyingState;
        Assert.True(CreatureDeathRules.IsDying(hero));

        Run(database, world, DeveloperCheat.KillHeroes, new CreatureRemovalSystem());

        Assert.False(Alive(world, hero));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OtherHeartsFallToWhoeverStruckThemLastWhateverTheirInvulnerability(bool struck)
    {
        (GameDatabase database, WorldState world) = Setup();
        if (struck)
        {
            world.DamageHeart(Rival, 1, Keeper);
        }

        world.Player(Rival).HeartInvulnerable = true;
        int health = world.Player(Keeper).HeartHealth;

        Run(database, world, DeveloperCheat.DestroyOtherHearts);

        Assert.Equal(0, world.Player(Rival).HeartHealth);
        Assert.Equal(struck ? Keeper.Value : PlayerIds.Unowned, world.Player(Rival).KilledByPlayerId);
        Assert.Equal(health, world.Player(Keeper).HeartHealth);
    }

    [Fact]
    public void AHeartHealedSinceItsLastBlowFallsToItsOwnKeeper()
    {
        (GameDatabase database, WorldState world) = Setup();
        world.DamageHeart(Rival, 10, Keeper);
        world.RegenerateHeart(Rival, 5);

        Run(database, world, DeveloperCheat.DestroyOtherHearts);

        Assert.Equal(Rival.Value, world.Player(Rival).KilledByPlayerId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnImpOnItsOwnLandRegeneratesBeforeTheDeadAreRemoved(bool ownLand)
    {
        (GameDatabase database, WorldState world) = Setup();
        CreatureState imp = world.SpawnCreature(database, Dk2TerrainFixture.ImpCreatureId, Rival.Value, new TilePos(3, 3));
        for (int i = 0; i < world.TileCount; i++)
        {
            world.TileAtIndex(i).OwnerPlayerId = ownLand ? Rival.Value : PlayerIds.Neutral;
        }

        Run(database, world, DeveloperCheat.KillOthersCreatures, SimulationSystems.Default());

        Assert.Equal(ownLand, Alive(world, imp));
    }

    [Fact]
    public void ARuinedTreasuryTakesNoGrantedGold()
    {
        (GameDatabase database, WorldState world) = Setup();
        RoomRules.Place(database, ref world.Tile(5, 5), database.Room(RoomTypeId.Treasury), Keeper.Value);
        world.Tile(5, 5).RoomRuined = true;

        Run(database, world, DeveloperCheat.GrantEverything);

        Assert.Equal(0, world.Tile(5, 5).GoldHeld);
    }

    [Theory]
    [InlineData(Dk2TerrainFixture.SentryTrapId, RoomNeedRules.Available)]
    [InlineData(Dk2TerrainFixture.HeroSentryTrapId, 1)]
    public void TheGrantLeavesHeroTrapsLocked(byte trap, int expected)
    {
        (GameDatabase database, WorldState world) = Setup();
        world.Player(Keeper).Availabilities.RemoveAll(a => a.Kind == AvailabilityKind.Trap);
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Trap, trap, 1));

        Run(database, world, DeveloperCheat.GrantEverything);

        Assert.Equal(expected, world.Availability(Keeper, AvailabilityKind.Trap, trap));
    }

    private static bool Alive(WorldState world, CreatureState creature)
    {
        return world.Creatures.Contains(creature) && !CreatureDeathRules.IsCorpse(creature);
    }

    private static CreatureState Spawn(GameDatabase database, WorldState world, byte owner, int x)
    {
        return world.SpawnCreature(database, Dk2TerrainFixture.GoblinCreatureId, owner, new TilePos(x, 2));
    }

    private static void Place(GameDatabase database, WorldState world, PlayerId owner, TilePos at)
    {
        int doors = world.Doors.Count, traps = world.Traps.Count;
        ThingProjection.Place(world, database,
        [
            new DoorThing(new byte[20]) { X = at.X, Y = at.Y, DoorId = 1, PlayerId = owner.Value, Unknown_0011 = new byte[3] },
            new TrapThing(new byte[16]) { X = at.X, Y = at.Y, TrapId = 1, PlayerId = owner.Value, NumberOfShots = 1 },
        ]);
        world.Doors[doors].UnderConstruction = true;
        world.Traps[traps].UnderConstruction = true;
        CrateRules.Register(world, owner, new BlueprintRef(CrateRules.DoorKind, world.Doors[doors].Id));
        CrateRules.Register(world, owner, new BlueprintRef(CrateRules.TrapKind, world.Traps[traps].Id));
    }
}
