// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The heart's fall and the verdicts it brings — docs/research/win-and-defeat.md,
/// ADR-0162. The blow is dealt directly here (combat lands it in CombatTests), and what is
/// pinned is the heart's own routine and everything DK2 does after the fall.</summary>
public class DungeonHeartTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;

    [Theory]
    [InlineData(PlayerIds.Good)]
    [InlineData((byte)0)]
    public void ObjectUpdate0049BD20RequestsTheAuthoredHeartDeathEffectBeforeTheOpeningEnds(byte attacker)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        GameSimulation sim = Simulation(database, world);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, attacker);
        sim.Run(3);

        ViewEffectRequest effect = Assert.Single(events.Events, e => e.EffectRequest?.EffectId.Value == 76)
            .EffectRequest!.Value;
        Assert.Equal(Keeper, effect.Owner.Value);
        // Tile_FloorHeight 0x00454626: the Heart centre's piece 0x40 is the zero-height pit.
        Assert.Equal(new FpPosition3(new Fp32(0x5800), new Fp32(0x5800), new Fp32(0)), effect.Position);
        Assert.Equal(default, effect.Heading);
        Assert.False(world.Player(Keeper).HeartRuined);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), database);
        var replayed = new ListEventSink();
        restored.ObserveWith(replayed);
        restored.Run(3);
        Assert.DoesNotContain(replayed.Events, e => e.EffectRequest?.EffectId.Value == 76);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObjectUpdate0049BD20DoesNotExplodeAnInitialRuinOrANonlethalHeart(bool initialRuin)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        if (initialRuin)
        {
            world.Player(Keeper).HeartHealth = 0;
            HeartRuin.Set(world, Keeper, true);
        }
        else
        {
            world.DamageHeart(Keeper, 10, Rival);
        }

        GameSimulation sim = Simulation(database, world);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        sim.Run(3);
        Assert.DoesNotContain(events.Events, e => e.EffectRequest?.EffectId.Value == 76);
    }

    [Fact]
    public void HeartHealthObservationRetainsEveryAdvanceAndDoesNotChangeState()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState quiet = NewWorld(db), observed = NewWorld(db);
        var changes = new List<HeartHealthChange>();
        observed.HeartHealthChanged += changes.Add;
        int maximum = observed.Player(Keeper).HeartHealth;
        foreach (WorldState world in new[] { quiet, observed })
        {
            world.DamageHeart(Keeper, 10, Rival);
            world.DamageHeart(Keeper, 0, Rival);
            world.RegenerateHeart(Keeper, 5);
        }
        Assert.Equal(new[] { new HeartHealthChange(Keeper, maximum - 10),
            new HeartHealthChange(Keeper, maximum - 10), new HeartHealthChange(Keeper, maximum - 5) }, changes);
        Assert.Equal(Simulation(db, quiet).StateHash(), Simulation(db, observed).StateHash());
    }

    [Fact]
    public void RegenerationStampsTheOwnerAsTheLastSource_AndAFullHeartKeepsItsAttacker()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        world.DamageHeart(Keeper, 10, Rival);
        Assert.Equal(Rival, world.Player(Keeper).HeartLastAttackerPlayerId);
        GameSimulation sim = Simulation(database, world);
        SkipOpening(sim);

        // The room frame passes the owner's own tag as the source of the regeneration (0x004D9F4B).
        sim.Run(SimulationTiming.TicksPerSecond);
        Assert.Equal(Keeper, sim.World.Player(Keeper).HeartLastAttackerPlayerId);

        // Full again: the capped amount is zero and DK2 never makes the call, so a blow's stamp stays.
        sim.World.DamageHeart(Keeper, 0, Rival);
        sim.Run(SimulationTiming.TicksPerSecond * 2);
        Assert.Equal(database[VariableTypeId.DungeonHeartObjectHealth], sim.World.Player(Keeper).HeartHealth);
        Assert.Equal(Rival, sim.World.Player(Keeper).HeartLastAttackerPlayerId);
    }

    [Fact]
    public void AKeeperStartsWithAFullHeartAndNobodyElseHasOne()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);

        Assert.Equal(database[VariableTypeId.DungeonHeartObjectHealth], world.Player(Keeper).HeartHealth);
        Assert.Equal(0, world.Player(PlayerIds.Good).HeartHealth);
        Assert.Equal(0, world.Player(PlayerIds.Neutral).HeartHealth);
    }

    [Fact]
    public void TheHeartRegeneratesEveryFifthTurnAndNeverPastItsMaximum()
    {
        // 0x004D9A60: counter room+0x56 heals at 0 and is reset to var19 (4), so var19 + 1 turns apart.
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        int max = database[VariableTypeId.DungeonHeartObjectHealth];
        int regen = database[VariableTypeId.DungeonHeartHealthRegenerationPerSecond];
        int start = max - 3 * regen - 1;
        world.Player(Keeper).HeartHealth = start;
        GameSimulation sim = Simulation(database, world);

        // Nothing regenerates during the opening sequence (0x004D9BA5, heart-intro.md).
        while (!HeartIntroRules.SequenceOver(HeartIntroRules.Turn(sim.CurrentTick), database))
        {
            sim.Tick();
        }

        Assert.Equal(start, sim.World.Player(Keeper).HeartHealth);

        sim.Tick(); // the first ordinary frame finds the counter at 0
        Assert.Equal(start + regen, sim.World.Player(Keeper).HeartHealth);
        sim.Run(SimulationTiming.TicksPerSecond);
        Assert.Equal(start + regen, sim.World.Player(Keeper).HeartHealth);
        sim.Tick();
        Assert.Equal(start + 2 * regen, sim.World.Player(Keeper).HeartHealth);

        sim.Run((SimulationTiming.TicksPerSecond + 1) * 3);
        Assert.Equal(max, sim.World.Player(Keeper).HeartHealth);
    }

    [Fact]
    public void ADeadHeartDoesNotComeBack()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, PlayerIds.Good);
        GameSimulation sim = Simulation(database, world);

        sim.Run(SimulationTiming.TicksPerSecond * 3);

        Assert.Equal(0, sim.World.Player(Keeper).HeartHealth);
    }

    [Fact]
    public void TheKillingBlowStampsTheKillerAndTheTick()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);

        Assert.False(world.DamageHeart(Keeper, 10, Rival));
        Assert.Equal(0, world.Player(Keeper).KilledByPlayerId);
        Assert.True(world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, PlayerIds.Good));

        ref PlayerState keeper = ref world.Player(Keeper);
        Assert.Equal(0, keeper.HeartHealth);
        Assert.Equal(PlayerIds.Good, keeper.KilledByPlayerId);
        Assert.Equal(world.CurrentTick, keeper.HeartDiedTick);
        Assert.False(keeper.HeartRuined);
        Assert.Equal(PlayerStatus.Playing, keeper.Status);
    }

    [Fact]
    public void AHeartDestroyedByHeroesLosesTheGameAndRuinsTheRoomNextTurn()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, PlayerIds.Good);
        GameSimulation sim = Simulation(database, world);

        sim.Run(1);

        ref PlayerState keeper = ref sim.World.Player(Keeper);
        Assert.Equal(PlayerStatus.Lost, keeper.Status);
        Assert.Equal(new GameTick(0), keeper.StatusTick);
        // The room's own frame, which ruins it, waits for the opening sequence (heart-intro.md).
        Assert.False(keeper.HeartRuined);
        SkipOpening(sim);
        Assert.True(sim.World.Player(Keeper).HeartRuined);
        // And the room is the ruin, on every tile (ADR-0662).
        RoomInstance room = RoomIndex.Build(sim.World, database).Single(r => r.Definition.TypeId == RoomTypeId.DungeonHeart);
        Assert.All(room.TileIndices, i => Assert.True(sim.World.TileAtIndex(i).RoomRuined));
    }

    [Fact]
    public void AHeartDestroyedByAKeeperIsConquered_AndTheLastKeeperStandingWins()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database, GameMode.Skirmish);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        GameSimulation sim = Simulation(database, world);

        sim.Run(1);

        Assert.Equal(PlayerStatus.Conquered, sim.World.Player(Keeper).Status);
        Assert.Equal(PlayerStatus.Won, sim.World.Player(Rival).Status);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(PlayerIds.Good).Status);
    }

    /// <summary>The tail walks the active list (5, 4, 3 here), so when C's and A's hearts fall on one
    /// turn C is judged first: its loss leaves A and its ally B, who win together, before A's own
    /// verdict comes round. Walking by ascending id would judge A first and make B the sole winner.</summary>
    [Fact]
    public void TwoHeartsFallingOnOneTurnAreJudgedInActiveListOrder()
    {
        const byte a = 3, b = 4, c = 5;
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(),
            [(byte)0, PlayerIds.Good, PlayerIds.Neutral, a, b, c], gameMode: GameMode.Skirmish);
        world.SetAllied(a, b, allied: true);
        world.DamageHeart(a, world.Player(a).HeartHealth, PlayerIds.Good);
        world.DamageHeart(c, world.Player(c).HeartHealth, PlayerIds.Good);
        GameSimulation sim = Simulation(database, world);

        sim.Run(1);

        Assert.Equal((PlayerStatus.Won, PlayerStatus.Won, PlayerStatus.Lost),
            (world.Player(a).Status, world.Player(b).Status, world.Player(c).Status));
    }

    /// <summary>My Pet Dungeon (mode 4) carries no verdict through alliances (<c>0x004BE630</c> returns
    /// after its score block), so there the last keeper's win comes from the frame tail's award alone.</summary>
    [Fact]
    public void InMyPetDungeonTheAwardAloneMakesTheLastKeeperWin()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database, GameMode.MyPetDungeon);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        GameSimulation sim = Simulation(database, world);

        sim.Run(1);

        Assert.Equal(PlayerStatus.Conquered, sim.World.Player(Keeper).Status);
        Assert.Equal(PlayerStatus.Won, sim.World.Player(Rival).Status);
    }

    /// <summary>The frame tail's award is skipped in mode 1 (<c>0x004BB39A</c>): in the campaign the
    /// last keeper standing wins only when the level's script says so.</summary>
    [Fact]
    public void InTheCampaignTheLastKeeperStandingIsNotAwardedTheWin()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database, GameMode.Campaign);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        GameSimulation sim = Simulation(database, world);

        sim.Run(1);

        Assert.Equal(PlayerStatus.Conquered, sim.World.Player(Keeper).Status);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(Rival).Status);
    }

    [Fact]
    public void WithNoRivalNobodyIsAwardedTheWin()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            database, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, PlayerIds.Good);
        GameSimulation sim = Simulation(database, world);

        sim.Run(1);

        Assert.Equal(PlayerStatus.Lost, sim.World.Player(Keeper).Status);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(PlayerIds.Good).Status);
    }

    [Fact]
    public void TheFirstVerdictStands()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);

        Assert.True(world.EndGame(database, Keeper, PlayerStatus.Won));
        Assert.False(world.EndGame(database, Keeper, PlayerStatus.Lost));
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        Simulation(database, world).Run(2);

        Assert.Equal(PlayerStatus.Won, world.Player(Keeper).Status);
    }

    [Fact]
    public void ARuinedHeartStoresNoGoldAndCanBeClaimed()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database);
        // A real heart is 5x5 and only its inner 3x3, the centre platform, stores nothing.
        var heart = new List<TilePos>();
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                heart.Add(new TilePos(x, y));
            }
        }

        GiveHeart(world, database, Keeper, [.. heart]);
        int corner = 3 * world.Width + 3;
        ref TileState tile = ref world.TileAtIndex(corner);

        Assert.True(GoldStore.Capacity(world, database, corner) > 0);
        Assert.False(TileWorkRules.Applies(world, database, tile, TileWorkKind.ConvertRoom, Rival));

        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        SkipOpening(Simulation(database, world));

        Assert.True(world.Player(Keeper).HeartRuined);
        Assert.True(tile.RoomRuined);
        Assert.Equal(0, GoldStore.Capacity(world, database, corner));
        Assert.True(TileWorkRules.Applies(world, database, tile, TileWorkKind.ConvertRoom, Rival));
        Assert.False(TileWorkRules.Applies(world, database, tile, TileWorkKind.ConvertRoom, Keeper));
    }

    [Fact]
    public void TheVerdictAndTheHeartSurviveASnapshot()
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(database, GameMode.Skirmish);
        GiveHeart(world, database, Keeper, new TilePos(5, 5));
        world.DamageHeart(Keeper, world.Player(Keeper).HeartHealth, Rival);
        GameSimulation original = Simulation(database, world);
        original.Run(1);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), database);

        ref PlayerState before = ref original.World.Player(Keeper);
        ref PlayerState after = ref restored.World.Player(Keeper);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.StatusTick, after.StatusTick);
        Assert.Equal(before.HeartHealth, after.HeartHealth);
        Assert.Equal(before.HeartLastAttackerPlayerId, after.HeartLastAttackerPlayerId);
        Assert.Equal(before.HeartDiedTick, after.HeartDiedTick);
        Assert.Equal(before.HeartRuined, after.HeartRuined);
        Assert.Equal(PlayerStatus.Won, restored.World.Player(Rival).Status);
        Assert.Equal(GameMode.Skirmish, restored.World.GameMode);
        Assert.Equal(original.World.ActivePlayerOrder, restored.World.ActivePlayerOrder);
        Assert.Equal(original.StateHash(), restored.StateHash());
    }

    [Fact]
    public void AContactShotHurtsTheHeartAndRetainsItsAttackMessage()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(db);
        GiveHeart(world, db, Keeper, new TilePos(5, 5));
        int before = world.Player(Keeper).HeartHealth;
        var sim = new GameSimulation(db, world, 1, [new HeartShot()]);
        sim.Tick();
        Assert.Equal(before - 300, world.Player(Keeper).HeartHealth);
        PlayerMessage message = Assert.Single(world.Messages.Entries);
        Assert.Equal((Keeper, PlayerMessageKind.HeartAttacked, 5, 5),
            (message.PlayerId, message.Kind, message.Data1, message.Data2));
    }

    [Fact]
    public void AnInvulnerableHeartIsStruckWithoutDamageOrMessage()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(db);
        GiveHeart(world, db, Keeper, new TilePos(5, 5));
        world.Player(Keeper).HeartInvulnerable = true;
        int before = world.Player(Keeper).HeartHealth;

        new GameSimulation(db, world, 1, [new HeartShot()]).Tick();

        Assert.Equal(before, world.Player(Keeper).HeartHealth);
        Assert.Empty(world.Messages.Entries);
    }

    /// <summary>The Heart room's update tells its keeper at exactly 50 and 10 per cent of the whole health
    /// (<c>0x004D9A84</c>-<c>0x004D9AFD</c>), truncated, from the first turn on.</summary>
    [Theory]
    [InlineData(51, 0, null)]
    [InlineData(51, -1, PlayerMessageKind.HeartAtHalf)]
    [InlineData(50, 0, PlayerMessageKind.HeartAtHalf)]
    [InlineData(50, -1, null)]
    [InlineData(10, 0, PlayerMessageKind.HeartAtATenth)]
    [InlineData(10, -1, null)]
    public void AKeeperHearsItsHeartStandAtHalfAndATenth(int percent, int difference, PlayerMessageKind? expected)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(db);
        GiveHeart(world, db, Keeper, new TilePos(5, 5));
        world.Player(Keeper).HeartHealth = (db[VariableTypeId.DungeonHeartObjectHealth] * percent / 100) + difference;

        Simulation(db, world).Run(3);

        if (expected is PlayerMessageKind kind)
        {
            PlayerMessage message = Assert.Single(world.Messages.Entries);
            Assert.Equal((kind, Keeper, 0, 0), (message.Kind, message.PlayerId, message.Data1, message.Data2));
            Assert.Equal((uint)SimulationTiming.TicksFromSeconds(50), message.Timeout);
        }
        else
        {
            Assert.Empty(world.Messages.Entries);
        }
    }

    /// <summary><c>Heart_OnDestroyed</c> (<c>0x004DA560</c>) tells the owner (2, no tile), then whoever struck the Heart
    /// down (3, its tile), unless that was its owner.</summary>
    [Theory]
    [InlineData(Rival)]
    [InlineData(Keeper)]
    public void ADestroyedHeartTellsItsOwnerAndItsDestroyer(byte destroyer)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(db);
        GiveHeart(world, db, Keeper, new TilePos(5, 5));
        var simulation = new GameSimulation(db, world, 1, [new HeartDestructionSystem()]);
        simulation.Tick();
        world.DamageHeart(new PlayerId(Keeper), world.Player(Keeper).HeartHealth, new PlayerId(destroyer));
        simulation.Tick();

        (PlayerMessageKind, byte, int, int)[] told = [.. world.Messages.Entries.Select(m => (m.Kind, m.PlayerId.Value, m.Data1, m.Data2))];
        (PlayerMessageKind, byte, int, int) own = (PlayerMessageKind.HeartDestroyed, Keeper, 0, 0);
        Assert.Equal(destroyer == Keeper ? [own] : [own, (PlayerMessageKind.EnemyHeartDestroyed, destroyer, 5, 5)], told);
        Assert.Equal(destroyer == Keeper ? 0 : 1, world.Player(Rival).Statistics.DungeonHeartsDestroyed);
    }

    [Fact]
    public void MeleeHeartDamagePostsOnceWithoutRefreshingTheFirstPayload()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = NewWorld(db);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 3; x <= 7; x++)
            {
                GiveHeart(world, db, Keeper, new TilePos(x, y));
            }
        }

        CreatureState attacker = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(5, 5));
        attacker.SwingTargetKind = FightTargetKind.Heart;
        attacker.SwingTargetId = HeartPillarId.For(world, HeartPillarRules.At(new TilePos(5, 4), HeartPillar.First)).Value;
        attacker.SwingTargetPlayerId = Keeper;
        attacker.FightTargetTileIndex = 5 + 4 * world.Width;
        int before = world.Player(Keeper).HeartHealth;
        var sim = new GameSimulation(db, world, 1, [new HeartMelee(attacker)]);
        sim.Tick();
        Assert.True(world.Player(Keeper).HeartHealth < before);
        PlayerMessage first = Assert.Single(world.Messages.Entries);
        Assert.Equal((Keeper, PlayerMessageKind.HeartAttacked, 3, 3),
            (first.PlayerId, first.Kind, first.Data1, first.Data2));
        sim.Tick();
        PlayerMessage second = Assert.Single(world.Messages.Entries);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1u, second.Age);
    }

    private sealed class HeartMelee : ISimulationSystem
    {
        private readonly CreatureState _attacker;

        public HeartMelee(CreatureState attacker)
        {
            _attacker = attacker;
        }

        public string Name
        {
            get
            {
                return "test heart melee";
            }
        }

        public void Execute(SimulationContext context)
        {
            Combat.FightRules.LandBlow(
            context, _attacker, context.Database.CreatureById(_attacker.CreatureTypeId));
        }
    }

    private sealed class HeartShot : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "test heart shot";
            }
        }

        public void Execute(SimulationContext context)
        {
            Combat.ShotRules.ContactDamageHeart(context,
            new ShotState { TargetPlayerId = Keeper, OwnerPlayerId = Rival, Data1 = 300 },
            context.Database.Shots[Dk2TerrainFixture.FireballShotId]);
        }
    }

    private static WorldState NewWorld(GameDatabase database, GameMode mode = GameMode.Campaign)
    {
        return WorldState.FromMap(
            database, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival], gameMode: mode);
    }

    private static GameSimulation Simulation(GameDatabase database, WorldState world)
    {
        return new GameSimulation(database, world, 1, [new DungeonHeartSystem()]);
    }

    /// <summary>Runs past the Heart's opening sequence, before which the room's ordinary frame
    /// (regeneration, ruin) does not run (<see cref="HeartIntroRules.SequenceOver"/>).</summary>
    private static void SkipOpening(GameSimulation sim)
    {
        sim.Run(HeartIntroRules.SequenceSeconds * SimulationTiming.TicksPerSecond + 3);
    }

    private static void GiveHeart(WorldState world, GameDatabase database, byte player, params TilePos[] tiles)
    {
        RoomDef heart = database.Room(RoomTypeId.DungeonHeart);
        foreach (TilePos p in tiles)
        {
            RoomRules.Place(database, ref world.Tile(p), heart, player);
        }
    }
}
