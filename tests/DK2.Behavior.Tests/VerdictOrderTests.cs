// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class VerdictOrderTests
{
    private static readonly PlayerId Local = new PlayerId(PlayerIds.FirstKeeper);
    private static readonly PlayerId Rival = new PlayerId(PlayerIds.FirstKeeper + 1);

    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACampaignKeeperSamplesItsLandBeforeTheDeathTurnConsequences(bool rival)
    {
        Rig rig = Create(rival, GameMode.Campaign, transfer: false);

        rig.Simulation.Tick();

        AssertDeathTurn(rig);
        Assert.Equal(PlayerIds.Neutral, rig.Simulation.World.Tile(rig.Witness).OwnerPlayerId);
        Assert.True(CountLand(rig.Simulation.World, rig.Fallen) < rig.Probe.Land);
        Assert.Equal(rig.Probe.Land, rig.Simulation.World.Player(rig.Fallen).Statistics.LandOwned);
        AssertVerdictBeforeConsequences(rig);
        if (rival)
        {
            Assert.Equal(Rival, rig.Simulation.World.ActivePlayerOrder.First(player => player.IsKeeper));
            Assert.Equal(rig.Probe.RandomBefore, rig.Probe.RandomWhenReported);
        }
        Assert.Equal(rig.Probe.Mana, rig.Simulation.World.Player(rig.Fallen).Statistics.ManaStored);
        Assert.Equal(rig.Probe.Creatures, rig.Simulation.World.Player(rig.Fallen).Statistics.CreaturesCommanded);
        Assert.DoesNotContain(rig.Probe.Events, e => e.Kind == "won");

        int sampled = rig.Simulation.World.Player(rig.Fallen).Statistics.LandOwned;
        rig.Simulation.Tick();
        Assert.Equal(sampled, rig.Simulation.World.Player(rig.Fallen).Statistics.LandOwned);
    }

    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCampaignProfileKeepsTheLandSampledBeforeTheConsequences(bool rival)
    {
        Rig rig = Create(rival, GameMode.Campaign, transfer: false);
        string path = Path.Combine(Path.GetTempPath(), $"dk2-verdict-profile-{Guid.NewGuid():N}.dk2p");
        try
        {
            var played = CampaignSlot.ForLevel("Level10");
            CampaignProfileFile.Save(path, new CampaignProfile { LevelNumber = played.Value });
            var store = new CampaignProfileStore(null, () => new DateTime(2026, 12, 26));
            var session = new SessionContext("Level10", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
            var flow = new CampaignResultFlow(session, store,
                () => store.Load(path, GameSessionMode.Campaign, FrontEndPage.CampaignResults), new ClassicHudControls())
            {
                LevelTicksPerSecond = 4,
            };
            flow.Prepare(rig.Simulation, Local, resumed: false);
            Assert.Equal(played, session.PlayedSlot);

            rig.Simulation.Tick();
            AssertDeathTurn(rig);
            flow.Update(rig.Simulation.World, rig.Simulation.Database,
                new CampaignResultFrame(Local, PathPlaying: false, NowMilliseconds: 0, SpeechPlaying: null,
                    SpacePressed: false, EscapePressed: false), new List<PlayerCommand>());

            CampaignProfile saved = CampaignProfileFile.LoadOrCreate(path);
            Assert.Equal(1u, saved.PlayerStatisticsValid[rig.Fallen.Value]);
            var block = LevelStatisticsBlock.FromDwords(saved.PlayerStatistics, rig.Fallen.Value);
            Assert.Equal((uint)rig.Probe.Land, block.LandOwned);
            Assert.Equal(block.TotalEvilRating, saved.TotalEvilRating[played.Value - 1]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkirmishSamplesAfterTheEarlierHandoverAndStillAwardsTheSurvivor(bool transfer)
    {
        Rig rig = Create(rival: true, GameMode.Skirmish, transfer);

        rig.Simulation.Tick();

        AssertDeathTurn(rig);
        if (transfer)
        {
            Assert.True(rig.Probe.Land < rig.InitialLand);
            Assert.Equal(rig.Probe.Land, CountLand(rig.Simulation.World, rig.Fallen));
            Assert.True(CountLand(rig.Simulation.World, Local) > rig.InitialReceiverLand);
        }
        else
        {
            Assert.Equal(PlayerIds.Neutral, rig.Simulation.World.Tile(rig.Witness).OwnerPlayerId);
            Assert.True(CountLand(rig.Simulation.World, rig.Fallen) < rig.Probe.Land);
        }
        Assert.Equal(rig.Probe.Land, rig.Simulation.World.Player(rig.Fallen).Statistics.LandOwned);
        AssertVerdictBeforeConsequences(rig);
        Assert.Equal(Rival, rig.Simulation.World.ActivePlayerOrder.First(player => player.IsKeeper));
        Assert.Equal(rig.Probe.RandomBefore, rig.Probe.RandomWhenReported);
        Assert.Equal(PlayerStatus.Won, rig.Simulation.World.Player(Local).Status);
        Assert.Single(rig.Probe.Events, e => e.Kind == "won" && e.Detail.StartsWith($"player={Local} ", StringComparison.Ordinal));
    }

    private static void AssertDeathTurn(Rig rig)
    {
        WorldState world = rig.Simulation.World;
        ref PlayerState player = ref world.Player(rig.Fallen);
        Assert.Equal(0, player.HeartHealth);
        Assert.Equal(GameTick.Zero, player.HeartDiedTick);
        Assert.Equal(GameTick.Zero, player.StatusTick);
        Assert.Equal(0, player.Statistics.EndTurn);
        Assert.Equal(rig.Fallen == Local ? PlayerStatus.Lost : PlayerStatus.Conquered, player.Status);
        Assert.Contains(world.Messages.Entries, message => message.PlayerId == rig.Fallen && message.Kind == PlayerMessageKind.HeartDestroyed);
        Assert.Contains(rig.Probe.Events, e => e.Tick == GameTick.Zero && e.System == "defeat" && e.Kind == "dungeon_fell");
        Assert.True(rig.Probe.Land > 0);
    }

    private static void AssertVerdictBeforeConsequences(Rig rig)
    {
        SimEvent[] events = [.. rig.Probe.Events];
        int verdict = Array.FindIndex(events, e => e.System == "dungeon heart"
            && e.Kind is "lost" or "conquered" && e.Detail.StartsWith($"player={rig.Fallen} ", StringComparison.Ordinal));
        int consequences = Array.FindIndex(events, e => e.System == "defeat" && e.Kind == "dungeon_fell");
        Assert.True(verdict >= 0 && verdict < consequences);
        Assert.Equal(rig.Probe.Land, rig.Probe.LandWhenReported);
    }

    private static Rig Create(bool rival, GameMode mode, bool transfer)
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "Level10");
        List<PlayerDef> players = GameDatabaseLoader.LoadCampaignPlayers(install, "Level10")!;
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(install, "Level10")!,
            players.Select(player => player.PlayerId), gameMode: mode);
        ThingProjection.Place(world, database, GameDatabaseLoader.LoadCampaignThings(install, "Level10")!,
            players.ToDictionary(player => player.PlayerId, player => player.StartingGold));
        world.HeartDefeatDisposition = transfer ? HeartDefeatDisposition.TransferDungeon : HeartDefeatDisposition.None;
        PlayerId fallen = rival ? Rival : Local;
        PlayerId killer = rival ? Local : new PlayerId(PlayerIds.Good);
        TilePos witness = UnroomedLand(world, database, fallen);
        int initialLand = CountLand(world, fallen);
        var probe = new BeforeVerdictProbe(fallen);
        var systems = new List<ISimulationSystem> { new FinalBlow(fallen, killer) };
        foreach (ISimulationSystem system in SimulationSystems.Default())
        {
            if (system is DungeonHeartSystem) { systems.Add(probe); }
            systems.Add(system);
        }
        var simulation = new GameSimulation(database, world, 1, systems);
        simulation.ObserveWith(probe);
        return new Rig(simulation, probe, fallen, witness, initialLand, CountLand(world, Local));
    }

    private static int CountLand(WorldState world, PlayerId owner)
    {
        return Enumerable.Range(0, world.TileCount).Count(index => world.TileAtIndex(index).OwnerPlayerId == owner);
    }

    private static TilePos UnroomedLand(WorldState world, GameDatabase database, PlayerId owner)
    {
        OwnedAreaBounds bounds = world.Player(owner).OwnedArea;
        for (int y = bounds.Minimum.Y; y <= bounds.Maximum.Y; y++)
        {
            for (int x = bounds.Minimum.X; x <= bounds.Maximum.X; x++)
            {
                var at = new TilePos(x, y);
                TerrainDef terrain = database.TerrainById(world.Tile(at).TerrainId);
                if (world.Tile(at).OwnerPlayerId == owner && terrain.IsOwnable && !terrain.IsRoom)
                {
                    return at;
                }
            }
        }
        throw new InvalidOperationException("The shipped level must contain owned land outside a room.");
    }

    private sealed record Rig(GameSimulation Simulation, BeforeVerdictProbe Probe, PlayerId Fallen, TilePos Witness,
        int InitialLand, int InitialReceiverLand);

    private sealed class FinalBlow : ISimulationSystem
    {
        private readonly PlayerId _owner;
        private readonly PlayerId _killer;

        public FinalBlow(PlayerId owner, PlayerId killer)
        {
            _owner = owner;
            _killer = killer;
        }

        public string Name { get { return "controlled Heart final blow"; } }

        public void Execute(SimulationContext context)
        {
            if (context.Tick != GameTick.Zero) { return; }
            ref PlayerState player = ref context.World.Player(_owner);
            player.HeartInvulnerable = false;
            Assert.True(player.HeartHealth > 0);
            Assert.True(context.World.DamageHeart(_owner, player.HeartHealth, _killer));
        }
    }

    private sealed class BeforeVerdictProbe : ISimulationSystem, ISimulationEventSink
    {
        private readonly PlayerId _owner;
        private readonly List<SimEvent> _events = new List<SimEvent>();
        private SimulationContext? _context;

        public BeforeVerdictProbe(PlayerId owner)
        {
            _owner = owner;
        }

        public string Name { get { return "observe the pre-verdict world"; } }
        public IReadOnlyList<SimEvent> Events { get { return _events; } }
        public int Land { get; private set; }
        public int Mana { get; private set; }
        public int Creatures { get; private set; }
        public int LandWhenReported { get; private set; }
        public (ulong, ulong, ulong, ulong) RandomBefore { get; private set; }
        public (ulong, ulong, ulong, ulong) RandomWhenReported { get; private set; }

        public void Execute(SimulationContext context)
        {
            if (context.Tick != GameTick.Zero) { return; }
            _context = context;
            Land = CountLand(context.World, _owner);
            Mana = context.World.Player(_owner).Mana;
            Creatures = context.World.Creatures.Count(creature => creature.OwnerPlayerId == _owner && !CreatureDeathRules.IsCorpse(creature));
            RandomBefore = context.Rng.SaveState();
        }

        public void Emit(in SimEvent simEvent)
        {
            _events.Add(simEvent);
            if (_context is not null && simEvent.System == "dungeon heart" && simEvent.Kind is "lost" or "conquered"
                && simEvent.Detail.StartsWith($"player={_owner} ", StringComparison.Ordinal))
            {
                LandWhenReported = CountLand(_context.World, _owner);
                RandomWhenReported = _context.Rng.SaveState();
            }
        }
    }
}
