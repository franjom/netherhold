// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class LastKeeperAwardTests
{
    private static readonly PlayerId A = new PlayerId(3);
    private static readonly PlayerId B = new PlayerId(4);
    private static readonly PlayerId C = new PlayerId(5);

    [InstallFact]
    public void AContinuedConqueredKeeperDoesNotPreventTheLastKeeperAward()
    {
        (GameSimulation sim, ListEventSink events) = Create(true, GameMode.Skirmish,
            (GameTick.Zero, A, B), (new GameTick(2), C, B));
        sim.Tick();
        AssertHeartFell(sim, A, B, GameTick.Zero);
        Assert.Equal(PlayerStatus.Conquered, sim.World.Player(A).Status);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(B).Status);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(C).Status);

        sim.Tick(InputFrame.Of(new ContinueAfterResultCommand(A)));
        AssertContinued(sim, A, conquered: true);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(B).Status);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(C).Status);
        sim.Tick();

        AssertHeartFell(sim, C, B, new GameTick(2));
        Assert.Equal(PlayerStatus.Won, sim.World.Player(B).Status);
        Assert.Contains(events.Events, e => e.Tick == new GameTick(2) && e.Kind == "won"
            && e.Detail == "player=4 last keeper standing");
    }

    [InstallFact]
    public void AContinuedWinnerIsNotAwardedAgainByTheRivalsNextFallenTail()
    {
        (GameSimulation sim, ListEventSink events) = Create(false, GameMode.Skirmish, (GameTick.Zero, B, A));
        sim.Tick();
        AssertHeartFell(sim, B, A, GameTick.Zero);
        Assert.Equal(PlayerStatus.Won, sim.World.Player(A).Status);
        sim.Run(DefeatRules.CreatureDelayTurns - 1);
        GameTick continuedAt = sim.World.CurrentTick;
        CreatureState witness = SpawnTailWitness(sim, B);

        sim.Tick(InputFrame.Of(new ContinueAfterResultCommand(A)));

        AssertTailKilled(events, witness, B, continuedAt);
        AssertContinued(sim, A, conquered: false);
        sim.Tick();
        AssertContinued(sim, A, conquered: false);
        Assert.DoesNotContain(events.Events, e => e.Tick >= continuedAt && e.Kind == "won");
    }

    [InstallFact]
    public void BitTwentyTwoWithoutBitNineteenStillCountsAsStanding()
    {
        var heroes = new PlayerId(PlayerIds.Good);
        (GameSimulation sim, ListEventSink events) = Create(true, GameMode.Skirmish,
            (GameTick.Zero, A, heroes), (new GameTick(2), C, B));
        sim.Tick();
        AssertHeartFell(sim, A, heroes, GameTick.Zero);
        Assert.Equal(PlayerStatus.Lost, sim.World.Player(A).Status);
        sim.Tick(InputFrame.Of(new ContinueAfterResultCommand(A)));
        AssertContinued(sim, A, conquered: false);

        sim.Tick();

        AssertHeartFell(sim, C, B, new GameTick(2));
        Assert.Equal(PlayerStatus.Conquered, sim.World.Player(C).Status);
        AssertContinued(sim, A, conquered: false);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(B).Status);
        Assert.DoesNotContain(events.Events, e => e.Kind == "won");
    }

    [InstallFact]
    public void TheOrdinaryLastKeeperStillWins()
    {
        (GameSimulation sim, _) = Create(false, GameMode.Skirmish, (GameTick.Zero, B, A));

        sim.Tick();

        AssertHeartFell(sim, B, A, GameTick.Zero);
        Assert.Equal(PlayerStatus.Won, sim.World.Player(A).Status);
        Assert.False(sim.World.Player(A).KeeperFrameAfterDefeat);
    }

    [InstallFact]
    public void TheCampaignNeverAwardsTheLastKeeperFromAFallenTail()
    {
        (GameSimulation sim, ListEventSink events) = Create(false, GameMode.Campaign, (GameTick.Zero, B, A));
        sim.Tick();
        AssertHeartFell(sim, B, A, GameTick.Zero);
        sim.Run(DefeatRules.CreatureDelayTurns - 1);
        GameTick tailAt = sim.World.CurrentTick;
        CreatureState witness = SpawnTailWitness(sim, B);

        sim.Tick();

        AssertTailKilled(events, witness, B, tailAt);
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(A).Status);
        Assert.DoesNotContain(events.Events, e => e.Kind == "won");
    }

    private static void AssertContinued(GameSimulation sim, PlayerId player, bool conquered)
    {
        Assert.Equal(PlayerStatus.Playing, sim.World.Player(player).Status);
        Assert.True(sim.World.Player(player).KeeperFrameAfterDefeat);
        Assert.NotEqual(0u, sim.World.Player(player).Finale.Flags & FinaleRules.Continued);
        Assert.Equal(conquered, (sim.World.Player(player).Finale.Flags & FinaleRules.ContinuedFromConquered) != 0);
    }

    private static CreatureState SpawnTailWitness(GameSimulation sim, PlayerId owner)
    {
        int heart = HeartSites.PositionOf(sim.World, sim.Database, owner);
        Assert.True(heart >= 0);
        var at = new TilePos(heart % sim.World.Width, heart / sim.World.Width);
        CreatureState worker = sim.World.SpawnCreature(sim.Database,
            sim.Database.CreatureByName("Imp")!.CreatureId, owner, at);
        Assert.True(worker.Health > 0);
        return worker;
    }

    private static void AssertTailKilled(ListEventSink events, CreatureState witness, PlayerId owner, GameTick tick)
    {
        Assert.Contains(events.Events, e => e.Tick == tick && e.System == "defeat" && e.Kind == "worker_killed"
            && e.Detail.Contains($"creature={witness.Id} ", StringComparison.Ordinal)
            && e.Detail.EndsWith($"player={owner}", StringComparison.Ordinal));
    }

    private static void AssertHeartFell(GameSimulation sim, PlayerId owner, PlayerId killer, GameTick at)
    {
        Assert.Equal(0, sim.World.Player(owner).HeartHealth);
        Assert.Equal(at, sim.World.Player(owner).HeartDiedTick);
        Assert.Equal(killer.Value, sim.World.Player(owner).KilledByPlayerId);
        Assert.Contains(sim.World.Messages.Entries,
            message => message.PlayerId == owner && message.Kind == PlayerMessageKind.HeartDestroyed);
    }

    private static (GameSimulation Sim, ListEventSink Events) Create(bool threeKeepers, GameMode mode,
        params (GameTick Tick, PlayerId Owner, PlayerId Killer)[] blows)
    {
        string install = Dk2InstallGate.Path;
        string level = threeKeepers ? "Level17" : "Level10";
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, level);
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, level)!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, level)!,
            players.Select(player => player.PlayerId), gameMode: mode);
        ThingProjection.Place(world, database, GameDatabaseLoader.LoadCampaignThings(install, level)!,
            players.ToDictionary(player => player.PlayerId, player => player.StartingGold));
        PlayerId[] expectedKeepers = threeKeepers ? [A, B, C] : [A, B];
        Assert.Equal(expectedKeepers,
            world.ActivePlayerOrder.Where(player => player.IsKeeper).OrderBy(player => player.Value));
        ISimulationSystem[] systems = [new ScheduledHeartBlows(blows), .. SimulationSystems.Default()];
        var sim = new GameSimulation(database, world, 1, systems);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, events);
    }

    private sealed class ScheduledHeartBlows : ISimulationSystem
    {
        private readonly (GameTick Tick, PlayerId Owner, PlayerId Killer)[] _blows;

        public ScheduledHeartBlows((GameTick Tick, PlayerId Owner, PlayerId Killer)[] blows)
        {
            _blows = blows;
        }

        public string Name
        {
            get { return "controlled Heart final blows"; }
        }

        public void Execute(SimulationContext context)
        {
            foreach ((GameTick tick, PlayerId owner, PlayerId killer) in _blows)
            {
                if (context.Tick != tick) { continue; }
                context.World.Player(owner).HeartInvulnerable = false;
                Assert.True(context.World.Player(owner).HeartHealth > 0);
                Assert.True(context.World.DamageHeart(owner, context.World.Player(owner).HeartHealth, killer));
            }
        }
    }
}
