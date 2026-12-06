// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Players;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>The controlled player's Possession end to end on the shipped data (schema 13): the cast, the client driver's
/// steer along a corridor with the first-person step's collision, a strike on an enemy door and on an enemy creature,
/// the leave, and the refusals. Everything runs through <see cref="PlayerRunCoordinator"/> over a live simulation.</summary>
public class PlayerPossessionTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = Keeper + 1, ClaimedPath = 8, ImpenetrableRock = 1, Goblin = 7;
    private const int Width = 24, Height = 12, Row = 6, DoorX = 18;
    private static readonly PlayerId Me = new PlayerId(Keeper);
    private static readonly PlayerRunId Run = new PlayerRunId("possession-test");

    /// <summary>A corridor along row 6, x 2 to 17, the Keeper's, closed at x 18 by the Rival's door, with floor behind it.</summary>
    private sealed class Rig
    {
        public required GameDatabase Database { get; init; }
        public required WorldState World { get; init; }
        public required GameSimulation Simulation { get; init; }
        public required CreatureState Goblin { get; init; }
        public DoorState? Door { get; set; }
        public PlayerRunCoordinator? Coordinator { get; set; }
        public readonly List<PlayerObservation> Seen = [];
        public readonly List<PlayerCommand> Applied = [];
        public int Tick;
        public Func<PlayerObservation, PlayerAction[]> Act = _ => [];
        public IReadOnlyList<PlayerCommand> Pending = [];
    }

    private static Rig Corridor(int mana = 100_000, bool door = true, bool rivalGoblin = false)
    {
        GameDatabase db = ScenarioCorpus.Database;
        var tiles = new MapTile[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                bool floor = y == Row && x is >= 2 and <= 22;
                tiles[y * Width + x] = floor ? new MapTile(ClaimedPath, x < DoorX ? Keeper : Rival, 0, 0) : new MapTile(ImpenetrableRock, 0, 0, 0);
            }
        }

        var world = WorldState.FromMap(db, new LevelMap(Width, Height, tiles), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival], fogOfWarEnabled: false);
        world.Player(Me).Mana = mana;
        world.SetAvailability(Keeper, AvailabilityKind.Spell, PossessionRules.SpellId, 3);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(3, Row));
        DoorState? built = null;
        if (door)
        {
            ThingProjection.Place(world, db, [new DoorThing(new byte[20]) { X = DoorX, Y = Row, PlayerId = Rival, DoorId = 1, Unknown_0011 = new byte[3] }]);
            built = Assert.Single(world.Doors);
        }
        if (rivalGoblin)
        {
            world.SpawnCreature(db, Goblin, Rival, new TilePos(DoorX - 1, Row));
        }

        return new Rig { Database = db, World = world, Simulation = new GameSimulation(db, world, 42, SimulationSystems.Default()), Goblin = goblin, Door = built };
    }

    private sealed class Script : IPlayerController
    {
        private readonly Func<PlayerObservation, PlayerAction[]> _act;
        private readonly int _advance;

        public Script(Func<PlayerObservation, PlayerAction[]> act, int advance = 1)
        {
            _act = act;
            _advance = advance;
        }

        public PlayerDecision Decide(PlayerObservation observation)
        {
            return new PlayerDecision(_act(observation), _advance, "possession test");
        }
    }

    /// <summary>Runs <paramref name="ticks"/> ticks, the controller asked after each, until <paramref name="until"/> holds.</summary>
    private static void Play(Rig rig, Func<PlayerObservation, PlayerAction[]> act, int ticks, Func<bool>? until = null, int advance = 1)
    {
        rig.Act = act;
        rig.Coordinator ??= new PlayerRunCoordinator(rig.Database, new PlayerRunOptions(new Script(o => { rig.Seen.Add(o); return rig.Act(o); }, advance), Me, Run)
            { FinaleTicks = 0, MaxTicks = 100_000 });
        IReadOnlyList<PlayerCommand> next = rig.Pending;
        for (int i = 0; i < ticks && !(until?.Invoke() ?? false); i++, rig.Tick++)
        {
            rig.Simulation.Tick(new InputFrame(next));
            next = rig.Coordinator.AfterTick(rig.World, new GameTick(rig.World.CurrentTick.Value - 1));
            rig.Applied.AddRange(next);
            rig.Pending = next;
            Assert.False(rig.Coordinator.Stopped, rig.Coordinator.Limitation);
        }
    }

    private static PlayerAction[] CastPossession(PlayerObservation o)
    {
        return o.Possession is null && o.Creatures.Count > 0 && o.Creatures[0].Handle is { } handle
            ? [new PlayerAction.CastSpell(PossessionRules.SpellId, Target: handle)] : [];
    }

    /// <summary>Casts Possession and waits for the camera to land.</summary>
    private static PlayerObservation Possess(Rig rig, Func<PlayerObservation, PlayerAction[]>? then = null)
    {
        Play(rig, o => o.Possession is null ? CastPossession(o) : then?.Invoke(o) ?? [], 60,
            () => rig.Seen.Count > 0 && rig.Seen[^1].Possession is { Settled: true });
        return rig.Seen[^1];
    }

    [InstallFact]
    public void PossessionIsOfferedAsACreatureSpellAndTheCastStartsItsClient()
    {
        Rig rig = Corridor();
        Play(rig, _ => [], 1);
        PlayerSpellOffer offer = Assert.Single(rig.Seen[0].Offers.Spells, s => s.Spell == PossessionRules.SpellId);
        Assert.True(offer.OnCreature);
        Assert.True(offer.Affordable);
        Assert.Null(rig.Seen[0].Possession);
        Assert.Equal(PlayerActionKinds.None, rig.Seen[0].Offers.Actions & (PlayerActionKinds.PossessedSteer | PlayerActionKinds.LeavePossession));
        int mana = rig.World.Player(Me).Mana;

        PlayerObservation landed = Possess(rig);

        Assert.Equal(rig.Goblin.Id, rig.World.Player(Me).PossessedCreatureId);
        Assert.True(rig.World.Player(Me).Mana < mana, "the cast paid");
        // The camera flies in for two seconds (eight turns); until it lands only the ordinary HUD acts.
        PlayerObservation first = rig.Seen.First(o => o.Possession is not null);
        Assert.False(first.Possession!.Settled);
        Assert.Equal(PlayerActionKinds.None, first.Offers.Actions & PlayerActionKinds.PossessedSteer);
        PlayerPossession view = landed.Possession!;
        Assert.Equal(rig.Goblin.Id, view.CreatureId);
        Assert.Equal(new CreatureTypeId(Goblin), view.Type);
        Assert.Equal(new TilePos(3, Row), view.Tile);
        Assert.True(view.MeleeSelected);
        Assert.InRange(view.Health, 1, view.MaxHealth);
        Assert.Equal(
            PlayerActionKinds.PossessedSteer | PlayerActionKinds.PossessedStop | PlayerActionKinds.PossessedAttack | PlayerActionKinds.LeavePossession,
            landed.Offers.Actions);
        Assert.Empty(landed.Offers.Spells);
    }

    [InstallFact]
    public void ALongAdvanceIsShortenedWhilePossessingAndThePoseGoesEveryTurn()
    {
        Rig rig = Corridor();
        // Asked for 40 ticks at a time: free of a possession that is what it gets, in one it is cut to the possessed limit.
        Play(rig, CastPossession, 60, advance: 40);
        long[] ticks = [.. rig.Seen.Select(o => o.Stamp.Tick.Value)];
        long begun = rig.Seen.First(o => o.Possession is not null).Stamp.Tick.Value;
        Assert.Equal(1, ticks[0]);
        Assert.All(ticks.Zip(ticks.Skip(1)).Where(p => p.First >= begun), p => Assert.True(p.Second - p.First <= 2, $"{p.First} -> {p.Second}"));
        Assert.Equal(PlayerRunOptions.DefaultPossessedMaxAdvanceTicks, rig.Coordinator!.Options.PossessedMaxAdvanceTicks);
        Assert.All(rig.Coordinator.Decisions.Where(d => d.Tick.Value >= begun), d => Assert.True(d.AdvanceTicks <= 2));
        // Every settled turn sent exactly one pose; the fly-in turns sent none.
        Assert.Equal(rig.Tick - 9, rig.Applied.OfType<MovePossessedCreatureCommand>().Count());
    }

    [InstallFact]
    public void ASteerWalksTheCorridorWithTheClientsMovementAndStopsAtAWall()
    {
        Rig rig = Corridor();
        Possess(rig);
        PlayerPossession start = rig.Seen[^1].Possession!;
        rig.Applied.Clear();
        int ticksBefore = rig.Tick;

        var goal = new TilePos(9, Row);
        Play(rig, o => o.Possession is { Tile.X: < 9 } ? [new PlayerAction.PossessedSteer(goal, Run: false)] : [], 80,
            () => rig.Seen[^1].Possession is { Tile.X: >= 9 });

        PlayerPossession arrived = rig.Seen[^1].Possession!;
        Assert.Equal(goal, arrived.Tile);
        Assert.True(arrived.X > start.X);
        // One pose a turn, and the pose is the creature's place: the simulation never moved it by its own AI.
        List<MovePossessedCreatureCommand> poses = [.. rig.Applied.OfType<MovePossessedCreatureCommand>()];
        Assert.NotEmpty(poses);
        Assert.Equal(rig.Tick - ticksBefore, poses.Count);
        Assert.All(poses, p => Assert.Equal(Row, p.Pose.Position.Y.Raw >> 12));
        Assert.True(poses.Zip(poses.Skip(1)).All(pair => pair.Second.Pose.Position.X.Raw >= pair.First.Pose.Position.X.Raw));

        // The held steer toward the rock above the corridor: the step's collision keeps it in the corridor's row.
        Play(rig, o => [new PlayerAction.PossessedSteer(new TilePos(9, Row - 3), Run: true)], 24);
        Assert.Equal(Row, rig.Seen[^1].Possession!.Tile.Y);

        // A Stop releases the keys: an eastward run goes on until it, then the creature stands.
        Play(rig, o => [new PlayerAction.PossessedSteer(new TilePos(16, Row), Run: true)], 3);
        int running = rig.Seen[^1].Possession!.X;
        Play(rig, _ => [new PlayerAction.PossessedStop()], 3);
        int stopped = rig.Seen[^1].Possession!.X;
        Assert.True(stopped > running, "it was walking east");
        Play(rig, _ => [], 6);
        Assert.Equal(stopped, rig.Seen[^1].Possession!.X);
    }

    [InstallFact]
    public void AMeleeAttackStrikesTheEnemyDoorInFrontAndLeavingEndsThePossession()
    {
        Rig rig = Corridor();
        Possess(rig);
        var doorTile = new TilePos(DoorX, Row);
        var beside = new TilePos(DoorX - 1, Row);
        int health = rig.Door!.Health;

        // Walk to the tile before the door, then strike it: the door is closed, so the step cannot enter it.
        Play(rig, o => o.Possession is { } p && p.Tile != beside ? [new PlayerAction.PossessedSteer(beside, Run: true)] : [], 120,
            () => rig.Seen[^1].Possession is { } p && p.Tile == beside);
        Assert.Equal(beside, rig.Seen[^1].Possession!.Tile);
        Play(rig, o => [new PlayerAction.PossessedAttack(doorTile, Melee: true)], 12, () => rig.Door!.Health < health);
        Assert.True(rig.Door.Health < health, "the strike reached the door");
        Assert.Contains(rig.Applied, c => c is ActPossessedCreatureCommand { Melee: true });

        Play(rig, o => o.Possession is not null ? [new PlayerAction.LeavePossession()] : [], 10, () => rig.Seen[^1].Possession is null && rig.World.Player(Me).PossessedCreatureId == 0);
        Assert.Equal(0, rig.World.Player(Me).PossessedCreatureId);
        Assert.False(rig.Goblin.Possessed);
        Assert.Null(rig.Seen[^1].Possession);
        Assert.False(rig.Coordinator!.Session.Possession.Settled);
    }

    [InstallFact]
    public void AMeleeAttackStrikesAnAdjacentEnemyCreature()
    {
        Rig rig = Corridor(door: false, rivalGoblin: true);
        CreatureState enemy = rig.World.Creatures.Single(c => c.OwnerPlayerId == Rival);
        Possess(rig);
        var enemyTile = new TilePos(DoorX - 1, Row);
        int health = enemy.Health;

        Play(rig, o => o.Possession is { } p && p.Tile.X < DoorX - 2 ? [new PlayerAction.PossessedSteer(new TilePos(DoorX - 2, Row), Run: true)]
                : [new PlayerAction.PossessedAttack(enemyTile, Melee: true)], 200, () => enemy.Health < health);

        Assert.True(enemy.Health < health, "the possessed goblin's blow landed");
    }

    [InstallFact]
    public void ACastWithoutManaOrOnAnotherKeepersCreatureStartsNothing()
    {
        Rig poor = Corridor(mana: 0);
        Play(poor, CastPossession, 24);
        Assert.Equal(0, poor.World.Player(Me).PossessedCreatureId);
        Assert.Null(poor.Seen[^1].Possession);
        Assert.False(poor.Seen[0].Offers.Spells.Single(s => s.Spell == PossessionRules.SpellId).Affordable);

        Rig rival = Corridor(rivalGoblin: true);
        CreatureState enemy = rival.World.Creatures.Single(c => c.OwnerPlayerId == Rival);
        int mana = rival.World.Player(Me).Mana;
        Play(rival, o => o.Things.FirstOrDefault(t => t.Kind == PlayerThingKind.Creature && t.Owner.Value == Rival) is { } thing
            ? [new PlayerAction.CastSpell(PossessionRules.SpellId, Target: thing.Handle)] : [], 24);
        Assert.Equal(0, rival.World.Player(Me).PossessedCreatureId);
        Assert.False(enemy.Possessed);
        Assert.Contains(rival.Applied, c => c is CastSpellOnCreatureCommand);   // the click's command went out; the simulation refused it
        Assert.True(rival.World.Player(Me).Mana >= mana, "nothing was paid");
    }

    [InstallFact]
    public void PossessionActionsAreRefusedUnlessPossessingAndOnlyUnlockedSlotsAttack()
    {
        Rig rig = Corridor();
        var adapter = new PlayerActionAdapter(rig.Database, Me);
        var builder = new PlayerObservationBuilder(rig.Database, Me);
        PlayerObservationCapture idle = builder.Capture(rig.World, new PlayerStamp(Run, Me, rig.World.CurrentTick, new PlayerRevision(1)), []);
        Assert.All<PlayerAction>([new PlayerAction.PossessedSteer(new TilePos(5, Row)), new PlayerAction.PossessedStop(),
                new PlayerAction.PossessedAttack(new TilePos(5, Row)), new PlayerAction.LeavePossession()],
            a => Assert.Equal(PlayerRefusalReason.NotOffered, adapter.Resolve(idle, a).Refusal));

        rig.World.Player(Me).PossessedCreatureId = rig.Goblin.Id;
        rig.Goblin.Possessed = true;
        PlayerObservationCapture possessing = builder.Capture(rig.World, new PlayerStamp(Run, Me, rig.World.CurrentTick, new PlayerRevision(2)), []);
        Assert.Equal(PlayerRefusalReason.OutOfBounds, adapter.Resolve(possessing, new PlayerAction.PossessedSteer(new TilePos(-1, 0))).Refusal);
        Assert.Equal(PlayerRefusalReason.OutOfBounds, adapter.Resolve(possessing, new PlayerAction.PossessedAttack(new TilePos(Width, 0))).Refusal);
        Assert.IsType<LeavePossessionCommand>(Assert.Single(adapter.Resolve(possessing, new PlayerAction.LeavePossession()).Commands));
        PlayerActionResolution steer = adapter.Resolve(possessing, new PlayerAction.PossessedSteer(new TilePos(5, Row), Run: true));
        Assert.Empty(steer.Commands);
        Assert.Equal(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(5, Row), Run: true), steer.Order);
        int unlocked = possessing.Observation.Possession!.Slots.Count;
        Assert.Equal(PlayerRefusalReason.NotOffered,
            adapter.Resolve(possessing, new PlayerAction.PossessedAttack(new TilePos(5, Row), Melee: false, Slot: unlocked)).Refusal);
        Assert.Equal(PlayerRefusalReason.NotOffered,
            adapter.Resolve(possessing, new PlayerAction.PossessedAttack(new TilePos(5, Row), Melee: false, Slot: 3)).Refusal);
    }
}
