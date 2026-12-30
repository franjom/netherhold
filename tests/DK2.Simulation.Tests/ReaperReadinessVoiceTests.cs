// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Horny's readiness voice, the block <c>0x004B9B25</c> to <c>0x004B9BD6</c> of <c>0x004B9740</c>: once per
/// player (latch <c>+0x76</c> bit <c>0x10000</c>), with spell 5 AVAILABLE and its cost zero or not above the mana, event 1
/// in <c>SPEECH_HORNY</c>, nonpositional, handle 0.</summary>
public sealed class ReaperReadinessVoiceTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const int Cost = 100000;

    private static GameDatabase Database(int cost)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var horny = new KeeperSpellDef()
        {
            Name = "Summon Horny", KeeperSpellId = ReaperRules.SpellId, ManaCost = cost,
            ManaUpkeepPerSecond = 2000, LocationSelector = 1, TargetSelector = 4, ShotTypeId = 46,
        };
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values,
            basis.Variables, [.. basis.KeeperSpells.Values, horny], objects: basis.Objects.Values, shots: basis.Shots.Values);
    }

    private static (GameSimulation Simulation, ListEventSink Events) Simulation(
        int cost = Cost, int mana = Cost, int state = 3, bool row = true, byte? action51 = null, bool observe = true)
    {
        GameDatabase database = Database(cost);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [Keeper, Rival]);
        foreach (byte player in new[] { Keeper, Rival })
        {
            world.Player(new PlayerId(player)).Mana = mana;
            if (row)
            {
                world.SetAvailability(new PlayerId(player), AvailabilityKind.Spell, ReaperRules.SpellId, state);
            }
        }

        TriggerTree? tree = null;
        if (action51 is byte available)
        {
            TriggerRecord action = new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 0xFFFF, Type = 51,
                Parameters = new Dictionary<string, long>
                {
                    ["Available"] = available, ["Unreached_0001"] = 0, ["Unreached_0002"] = 0, ["Unreached_0004"] = 0,
                },
            };
            tree = new TriggerTree([action], action.TriggerId);
        }

        var simulation = new GameSimulation(database, world, seed: 42, [new PlayerNotificationSystem()], tree);
        var events = new ListEventSink();
        if (observe)
        {
            simulation.ObserveWith(events);
        }

        return (simulation, events);
    }

    private static ThingSoundRequest[] Voices(ListEventSink events)
    {
        return [.. events.Events.Where(e => e.ThingSound is { Category: ReaperReadinessVoice.Category }).Select(e => e.ThingSound!.Value)];
    }

    /// <summary>Every player that meets the rule asks, with no human, AI or local-player test, and each asks once. Whether
    /// the manager plays a rival's request to the local listener is unread (slot <c>+0x24</c>).</summary>
    [Fact]
    public void EveryPlayerThatMeetsTheRuleAsksOnceForGroupOneUnplacedAndHandleless_WhetherARivalsIsHeardUnread()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation();

        simulation.Tick();
        simulation.Tick();
        simulation.Tick();

        ThingSoundRequest[] voices = Voices(events);
        Assert.Equal(2, voices.Length);
        Assert.All(voices, v =>
        {
            Assert.Equal((ThingSoundEvent)1, v.Event);
            Assert.True(v.Nonpositional);
            Assert.False(v.Voiced);
            Assert.Null(v.ViewerOnlyFor);
        });
        Assert.True(simulation.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
        Assert.True(simulation.World.Player(new PlayerId(Rival)).ReaperReadinessSpoken);
    }

    /// <summary>0x004C1740: equality passes; one short does not, and the latch stays clear until it does.</summary>
    [Fact]
    public void TheCostMustNotExceedTheManaAndEqualityPasses()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation(mana: Cost - 1);
        simulation.Tick();
        Assert.Empty(Voices(events));
        Assert.False(simulation.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);

        simulation.World.Player(new PlayerId(Keeper)).Mana = Cost;
        simulation.Tick();
        Assert.Single(Voices(events));
        Assert.True(simulation.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
    }

    [Fact]
    public void AZeroCostPassesWithNoMana()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation(cost: 0, mana: 0);
        simulation.Tick();
        Assert.Equal(2, Voices(events).Length);
    }

    /// <summary>Only AVAILABLE (3) goes on; a missing row reads as 1.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void OnlyAvailableSpeaks(int state)
    {
        (GameSimulation simulation, ListEventSink events) = Simulation(state: state);
        simulation.Tick();
        Assert.Empty(Voices(events));
    }

    [Fact]
    public void ANeverGrantedSpellIsSilent()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation(row: false);
        simulation.Tick();
        Assert.Empty(Voices(events));
    }

    /// <summary>The spell becoming available later is heard on that turn, once.</summary>
    [Fact]
    public void AResearchedSpellSpeaksWhenItBecomesAvailable()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation(state: 2);
        simulation.Tick();
        Assert.Empty(Voices(events));

        simulation.World.SetAvailability(new PlayerId(Keeper), AvailabilityKind.Spell, ReaperRules.SpellId, 3);
        simulation.Tick();
        simulation.Tick();

        ThingSoundRequest voice = Assert.Single(Voices(events));
        Assert.Equal((ThingSoundEvent)1, voice.Event);
    }

    /// <summary>The whole function returns while world option bit 2 is clear (action 51), and for a player with a result.</summary>
    [Fact]
    public void ActionFiftyOneSilencesIt()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation(action51: 0);
        simulation.Tick();
        Assert.Empty(Voices(events));
        Assert.False(simulation.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
    }

    [Fact]
    public void APlayerWithAResultIsSkipped()
    {
        (GameSimulation simulation, ListEventSink events) = Simulation();
        simulation.World.Player(new PlayerId(Keeper)).Status = (byte)PlayerStatus.Lost;
        simulation.Tick();

        Assert.Single(Voices(events));
        Assert.False(simulation.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
        Assert.True(simulation.World.Player(new PlayerId(Rival)).ReaperReadinessSpoken);
    }

    /// <summary>The latch is saved and hashed (hash/save 576), and it is set whether or not anything listens.</summary>
    [Fact]
    public void TheLatchIsSetWithNoListenerHashedAndSurvivesASave()
    {
        (GameSimulation spoken, _) = Simulation();
        (GameSimulation silent, _) = Simulation(mana: 0);
        (GameSimulation headless, _) = Simulation(observe: false);

        spoken.Tick();
        silent.Tick();

        Assert.NotEqual(silent.StateHash(), spoken.StateHash());
        Assert.True(spoken.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
        GameSimulation loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(spoken), spoken.Database);
        Assert.True(loaded.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
        Assert.Equal(spoken.StateHash(), loaded.StateHash());
        headless.Tick();
        Assert.True(headless.World.Player(new PlayerId(Keeper)).ReaperReadinessSpoken);
    }
}
