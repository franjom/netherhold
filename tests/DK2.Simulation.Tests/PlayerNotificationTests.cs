// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The timed part of <c>0x004B9740</c>: which turns draw, for whom, in what order, and what is then said.</summary>
public sealed class PlayerNotificationTests
{
    private const byte Hero = PlayerIds.Good, Neutral = PlayerIds.Neutral;
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = PlayerIds.FirstKeeper + 1;
    private const byte GoblinId = Dk2TerrainFixture.GoblinCreatureId;
    private const byte ReaperId = 100;

    private static readonly GameDatabase Db = Database();

    private static GameDatabase Database()
    {
        GameDatabase basis = Dk2TerrainFixture.Database(Dk2TerrainFixture.Goblin() with
        {
            Name = "Reaper", CreatureId = ReaperId, Flags = Dk2TerrainFixture.Goblin().Flags | CreatureFlags.IsHorny,
        });
        return basis;
    }

    private static GameSimulation Open(params byte[] playing)
    {
        byte[] all = [Hero, Neutral, Keeper, Rival];
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(), all);
        foreach (byte player in all.Except(playing))
        {
            world.Player(player).Status = (byte)PlayerStatus.Lost;
        }

        return new GameSimulation(Db, world, new SimRandom(new Dk2Lcg(77)),
            [new PlayerNotificationSystem(), new NeutralAmbientEffectSystem()]);
    }

    private static uint SeedOf(GameSimulation sim)
    {
        return ((Dk2Lcg)sim.Rng.Algorithm).Seed;
    }

    /// <summary>How many draws a turn makes beside the neutral player's two for its tile.</summary>
    private static int DrawsOfTurn(GameSimulation sim)
    {
        var walk = new Dk2Lcg(SeedOf(sim));
        sim.Tick();
        for (int draws = 0; draws < 20; draws++)
        {
            if (walk.Seed == SeedOf(sim))
            {
                return draws - 2;
            }

            walk.NextInt(2);
        }

        return -1;
    }

    private static List<PlayerMessage> Heard(GameSimulation sim, byte player, PlayerMessageKind kind)
    {
        return [.. sim.World.Messages.Entries.Where(m => m.PlayerId == player && m.Kind == kind)];
    }

    /// <summary>One draw on every turn divisible by 6000 and one on every turn divisible by 9600, for whoever is still
    /// playing: 28800 is a multiple of 9600 only, 48000 of both. A player with no creature draws.</summary>
    [Theory]
    [InlineData(Hero)]
    [InlineData(Neutral)]
    [InlineData(Keeper)]
    public void APlayingPlayerOfAnyKindDrawsOnTheTimedTurnsOnly(byte player)
    {
        GameSimulation sim = Open(player);
        var drawn = new Dictionary<long, int>();
        for (long turn = 1; turn <= 48_000; turn++)
        {
            int draws = DrawsOfTurn(sim);
            if (draws != 0 || turn is 5999 or 6001 or 28_800)
            {
                drawn.Add(turn, draws);
            }
        }

        Assert.Equal(new Dictionary<long, int>
        {
            [5999] = 0, [6000] = 1, [6001] = 0, [9600] = 1, [12_000] = 1, [18_000] = 1, [19_200] = 1, [24_000] = 1,
            [28_800] = 1, [30_000] = 1, [36_000] = 1, [38_400] = 1, [42_000] = 1, [48_000] = 2,
        }, drawn);
    }

    /// <summary>Keepers first, in the active order, then the neutral player and the heroes at their own places, the
    /// neutral player's draw before its tile. The remark each hears is the one its draw names.</summary>
    [Fact]
    public void ThePlayersDrawInTheirOrder_TheNeutralBeforeItsTile()
    {
        GameSimulation sim = Open(Hero, Neutral, Keeper, Rival);
        sim.Run(5999);
        var walk = new Dk2Lcg(SeedOf(sim));
        var expected = new Dictionary<byte, int>();
        byte[] order = [.. sim.World.ActivePlayerOrder.Select(p => p.Value)];
        foreach (byte player in order.Where(p => p >= Keeper).Concat(order.Where(p => p < Keeper)))
        {
            expected[player] = walk.NextInt(8) + 1;
            if (player == Neutral)
            {
                walk.NextInt(sim.World.Width - 2);
                walk.NextInt(sim.World.Height - 2);
            }
        }

        sim.Tick();

        Assert.Equal(walk.Seed, SeedOf(sim));
        Assert.Equal(4, expected.Count);
        Assert.All(expected, e => Assert.Equal(e.Value, Assert.Single(Heard(sim, e.Key, PlayerMessageKind.ContentRemark)).Data1));
    }

    [Fact]
    public void TheFortyMinuteRemarkIsTheDrawPlusTwelve_AndComesBeforeTheContentOne()
    {
        GameSimulation sim = Open(Keeper);
        sim.Run(47_999);
        var walk = new Dk2Lcg(SeedOf(sim));
        sim.Tick();

        Assert.Equal(walk.NextInt(13) + 12, Heard(sim, Keeper, PlayerMessageKind.MentorRemark)[^1].Data1);
        Assert.Equal(walk.NextInt(8) + 1, Heard(sim, Keeper, PlayerMessageKind.ContentRemark)[^1].Data1);
    }

    /// <summary>0x004B9E35-0x004B9E45: a creature of its own that is unhappy, angry or dying stops the draw; a content
    /// one, or another player's, does not.</summary>
    [Theory]
    [InlineData(0, false, Keeper, 1)]
    [InlineData(1, false, Keeper, 0)]
    [InlineData(2, false, Keeper, 0)]
    [InlineData(0, true, Keeper, 0)]
    [InlineData(2, true, Rival, 1)]
    public void ADiscontentOrDyingCreatureStopsTheContentDraw(int mood, bool dying, byte owner, int draws)
    {
        GameSimulation sim = Open(Keeper);
        sim.Run(5999);
        sim.World.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
        CreatureState creature = sim.World.SpawnCreature(Db, GoblinId, owner, new TilePos(3, 3));
        creature.Anger.Lair = mood switch
        {
            0 => 0,
            1 => CreatureAngerRules.UnhappyAt(Db.CreatureById(GoblinId)),
            _ => CreatureAngerRules.Ceiling + 1,
        };
        if (dying)
        {
            creature.Dk2StateId = CreatureDeathRules.DyingState;
        }

        Assert.Equal(draws, DrawsOfTurn(sim));
        Assert.Equal(draws, Heard(sim, Keeper, PlayerMessageKind.ContentRemark).Count);
    }

    /// <summary>World option bit 2, which world action 51 clears, silences the whole function.</summary>
    [Fact]
    public void ActionFiftyOneStopsTheDrawsAndTheMessages()
    {
        TriggerRecord action = new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = 0xFFFF, Type = 51,
            Parameters = new Dictionary<string, long>
            {
                ["Available"] = 0, ["Unreached_0001"] = 0, ["Unreached_0002"] = 0, ["Unreached_0004"] = 0,
            },
        };
        var world = WorldState.FromMap(Db, Dk2TerrainFixture.Map(), [Keeper]);
        var sim = new GameSimulation(Db, world, new SimRandom(new Dk2Lcg(77)), [new PlayerNotificationSystem()],
            new TriggerTree([action], action.TriggerId));
        uint before = SeedOf(sim);

        sim.Run(9600);

        Assert.Equal(before, SeedOf(sim));
        Assert.Empty(world.Messages.Entries);
    }

    /// <summary>0x004B9C70-0x004B9D2F: turn 1200 with the one-shot Reaper spell available, and turn 28800.</summary>
    [Fact]
    public void TheFiveMinuteAndTwoHourMessagesComeOnTheirTurn()
    {
        GameSimulation sim = Open(Keeper, Rival);
        sim.World.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Spell, ReaperRules.OneShotSpellId, 3));
        sim.World.Player(Rival).Availabilities.Add(new AvailabilityState(AvailabilityKind.Spell, ReaperRules.OneShotSpellId, 2));
        sim.Run(1199);
        Assert.Empty(sim.World.Messages.Entries);
        sim.Tick();
        Assert.Single(Heard(sim, Keeper, PlayerMessageKind.OneShotReaperReady));
        Assert.Empty(Heard(sim, Rival, PlayerMessageKind.OneShotReaperReady));

        sim.Run(28_799 - 1200);
        Assert.DoesNotContain(Heard(sim, Keeper, PlayerMessageKind.MentorRemark), m => m.Data1 == 26);
        sim.Tick();
        List<PlayerMessage> remarks = Heard(sim, Keeper, PlayerMessageKind.MentorRemark);
        Assert.Equal(26, remarks[0].Data1);   // before the forty-minute one of the same turn
        Assert.Equal(2, remarks.Count);
    }

    /// <summary>0x004B9D4D-0x004B9D9E: workers do not count towards the five.</summary>
    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 0)]
    public void AKeeperWithFewerThanFiveCreaturesIsToldAtFiftyMinutes(int goblins, int expected)
    {
        GameSimulation sim = Open(Keeper);
        for (int i = 0; i < goblins; i++)
        {
            sim.World.SpawnCreature(Db, GoblinId, Keeper, new TilePos(2, 2));
        }

        for (int i = 0; i < 3; i++)
        {
            sim.World.SpawnCreature(Db, CombatRules.ImpCreatureTypeId, Keeper, new TilePos(2, 2));
        }

        sim.Run(12_000);

        Assert.Equal(expected, Heard(sim, Keeper, PlayerMessageKind.MentorRemark).Count(m => m.Data1 == 1));
    }

    /// <summary>0x004B9BD9-0x004B9C6B: below 25000 after the imps' upkeep, only with a Reaper, once ever.</summary>
    [Fact]
    public void AReapersKeeperIsWarnedOnceWhenItsManaRunsLow()
    {
        GameSimulation sim = Open(Keeper, Rival);
        sim.World.SpawnCreature(Db, CombatRules.ImpCreatureTypeId, Keeper, new TilePos(2, 2));
        int upkeep = ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex(sim.World, Db).Max();
        Assert.True(upkeep > 0);
        sim.World.Player(Keeper).Mana = 0;
        sim.World.Player(Rival).Mana = 0;
        sim.Tick();
        Assert.Empty(sim.World.Messages.Entries);

        sim.World.SpawnCreature(Db, ReaperId, Keeper, new TilePos(3, 3));
        sim.World.Player(Keeper).Mana = 25_000 + upkeep;
        sim.Tick();
        Assert.Empty(sim.World.Messages.Entries);

        ulong quiet = sim.StateHash();
        sim.World.Player(Keeper).ReaperManaWarned = true;
        Assert.NotEqual(quiet, sim.StateHash());
        sim.World.Player(Keeper).ReaperManaWarned = false;

        sim.World.Player(Keeper).Mana--;
        sim.Tick();
        Assert.Equal(Keeper, Assert.Single(sim.World.Messages.Entries).PlayerId.Value);
        Assert.Single(Heard(sim, Keeper, PlayerMessageKind.ReaperManaLow));

        GameSimulation loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(sim), Db);
        Assert.True(loaded.World.Player(Keeper).ReaperManaWarned);
        sim.Run(1000);
        Assert.Empty(Heard(sim, Keeper, PlayerMessageKind.ReaperManaLow));
    }

    /// <summary>0x004B9F19 comes before 0x004BB586: the Reaper's voice and warning see the Mana as the turn before left it.</summary>
    [Fact]
    public void TheNotificationsFollowTheTriggersAndPrecedeTheMana()
    {
        List<ISimulationSystem> systems = [.. SimulationSystems.Default()];
        int at = systems.FindIndex(s => s is PlayerNotificationSystem);
        Assert.Equal(systems.FindIndex(s => s is PlayerTriggerSystem) + 2, at);
        Assert.IsType<SaturdayDanceKickSystem>(systems[at - 1]);   // 0x004B9B36
        Assert.True(at < systems.FindIndex(s => s is ManaRemovalSystem));
        Assert.True(at < systems.FindIndex(s => s is ManaSystem));
    }
}
