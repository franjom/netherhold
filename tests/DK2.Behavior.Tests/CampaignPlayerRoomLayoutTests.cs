// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Simulation;
using DK2.Simulation.Players;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

public sealed class CampaignPlayerRoomLayoutTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public CampaignPlayerRoomLayoutTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }
    private static readonly PlayerId Keeper = new PlayerId(3);
    private static readonly Lazy<Layout> Level1 = new Lazy<Layout>(() => Play("level1"));
    private static readonly Lazy<Layout> Level2 = new Lazy<Layout>(() => Play("level2"));

    private sealed record RoomLayout(RoomTypeId Room, int MinX, int MinY, int MaxX, int MaxY, int Tiles, int BedCapacity, bool Walled)
    {
        public bool ConnectedToHeart { get; init; }

        /// <summary>The tiles of its rectangle that are not the room's.</summary>
        public IReadOnlyList<TilePos> Holes { get; init; } = [];

        /// <summary>The tiles of its wall ring that stand open.</summary>
        public IReadOnlyList<TilePos> Openings { get; init; } = [];

        /// <summary>One to four single doorways, none at a corner. Left out: a tile an intruder dug, and a corner that
        /// was open floor on the map, which the player could not see when it chose the site.</summary>
        public bool RingHolds(HashSet<string> byIntruders, HashSet<string> byPlayer)
        {
            TilePos[] doors = [.. Openings.Where(at => !byIntruders.Contains($"({at.X},{at.Y})")
                && (OnASide(at) || byPlayer.Contains($"({at.X},{at.Y})")))];
            return doors.Length is >= 1 and <= 4 && doors.All(OnASide)
                && doors.All(at => !doors.Any(other => Math.Abs(at.X - other.X) + Math.Abs(at.Y - other.Y) == 1));
        }

        private bool OnASide(TilePos at)
        {
            return (at.X >= MinX && at.X <= MaxX) || (at.Y >= MinY && at.Y <= MaxY);
        }
    }
    private sealed record Layout(bool Won, int DugOutside, int BedDemand, IReadOnlyList<RoomLayout> Rooms)
    {
        public string Diagnostic { get; init; } = "";
        public RoomLayout? Heart { get; init; }
    }

    [Fact]
    public void TheCompactBlockDistinguishesAChainOfSharedWallsFromARemoteWalledRoom()
    {
        var heart = new RoomLayout(RoomTypeId.DungeonHeart, 10, 10, 14, 14, 25, 0, true);
        var lair = new RoomLayout(RoomTypeId.Lair, 16, 10, 18, 14, 15, 15, true);
        var hatchery = new RoomLayout(RoomTypeId.Hatchery, 20, 11, 22, 13, 9, 0, true);
        RoomLayout remote = hatchery with { MinX = 29, MaxX = 31 };
        var compact = new Layout(true, 80, 13, [lair, hatchery]) { Heart = heart };

        Assert.Empty(RoomsOutsideCompactBlock(compact));
        Assert.Equal(remote, Assert.Single(RoomsOutsideCompactBlock(compact with { Rooms = [lair, remote] })));
    }

    [Fact]
    public void TheOwnersLevel2RoomsFormACompactBlockWithShortCorridors()
    {
        // The buildable rectangles and Heart from the Level 2 save in the R83 brief.
        var heart = new RoomLayout(RoomTypeId.DungeonHeart, 17, 36, 21, 40, 25, 0, true);
        RoomLayout[] rooms =
        [
            new RoomLayout(RoomTypeId.TrainingRoom, 22, 32, 25, 35, 16, 0, true),
            new RoomLayout(RoomTypeId.Lair, 17, 29, 20, 33, 20, 0, true),
            new RoomLayout(RoomTypeId.Library, 12, 31, 15, 34, 16, 0, true),
            new RoomLayout(RoomTypeId.Hatchery, 13, 27, 15, 29, 9, 0, true),
            new RoomLayout(RoomTypeId.Hatchery, 24, 37, 27, 39, 12, 0, true),
        ];

        Assert.Empty(RoomsOutsideCompactBlock(new Layout(true, 64, 0, rooms) { Heart = heart }));
    }

    private static IReadOnlyCollection<RoomLayout> RoomsOutsideCompactBlock(Layout layout)
    {
        RoomLayout heart = Assert.IsType<RoomLayout>(layout.Heart);
        var unconnected = new HashSet<RoomLayout>(layout.Rooms);
        var pending = new Queue<RoomLayout>();
        pending.Enqueue(heart);
        while (pending.TryDequeue(out RoomLayout? room))
        {
            foreach (RoomLayout neighbor in unconnected.Where(candidate => WallRingsMeet(room, candidate)).ToArray())
            {
                unconnected.Remove(neighbor);
                pending.Enqueue(neighbor);
            }
        }
        return unconnected;
    }

    private static bool WallRingsMeet(RoomLayout first, RoomLayout second)
    {
        const int wallThickness = 1;
        int horizontal = Math.Max(first.MinX, second.MinX) - Math.Min(first.MaxX, second.MaxX) - 2 * wallThickness;
        int vertical = Math.Max(first.MinY, second.MinY) - Math.Min(first.MaxY, second.MaxY) - 2 * wallThickness;
        return Math.Max(0, horizontal) + Math.Max(0, vertical) <= 1;
    }

    [InstallFact]
    public void Level1WinsWithWalledRoomsOnItsAuthoredHintsAndAtMostThirtyTilesDugOutsideThem()
    {
        Layout layout = Level1.Value;
        _output.WriteLine(layout.Diagnostic);
        Assert.True(layout.Won);
        Assert.InRange(layout.DugOutside, 0, 30);
        Assert.All(layout.Rooms, room => Assert.True(room.Walled, $"{room.Room} at {room.MinX},{room.MinY} has an open wall ring at {string.Join(' ', room.Openings)}"));
        RoomLayout lair = Assert.Single(layout.Rooms, room => room.Room == RoomTypeId.Lair);
        Assert.Equal((8, 26, 10, 30), (lair.MinX, lair.MinY, lair.MaxX, lair.MaxY));
        // Sited on the highlight; a hungry dungeon may grow it a row into rock by the win.
        RoomLayout hatchery = Assert.Single(layout.Rooms, room => room.Room == RoomTypeId.Hatchery);
        Assert.Equal((13, 32), (hatchery.MinX, hatchery.MinY));
        Assert.True(hatchery.MaxX >= 15 && hatchery.MaxY >= 34, $"Hatchery {hatchery.MinX},{hatchery.MinY}-{hatchery.MaxX},{hatchery.MaxY} does not contain the highlight");
    }

    [InstallFact]
    public void Level2WinsWithWalledRoomsOneLairAndAtMostNinetyTilesDugOutsideThem()
    {
        Layout layout = Level2.Value;
        _output.WriteLine(layout.Diagnostic);
        Assert.True(layout.Won);
        IReadOnlyCollection<RoomLayout> detached = RoomsOutsideCompactBlock(layout);
        _output.WriteLine($"Rooms outside the Heart block: {string.Join(", ", detached.Select(room => room.Room))}");
        RoomLayout[] unreachable = [.. layout.Rooms.Where(room => !room.ConnectedToHeart)];
        _output.WriteLine($"Rooms without an owned walkable path from the Heart: {string.Join(", ", unreachable.Select(room => room.Room))}");
        // Dug by the player, not the open ground Imps claim once a tunnel breaks into it: that part went from 38 to 82 here
        // when two dropped creatures stood 4 turns longer (Q1550), the dug part from 75 to 81.
        Assert.InRange(layout.DugOutside, 0, 90);
        Assert.Empty(detached);
        Assert.Empty(unreachable);
        Assert.All(layout.Rooms, room => Assert.True(room.Walled, $"{room.Room} at {room.MinX},{room.MinY} has an open wall ring at {string.Join(' ', room.Openings)}"));
        // R93: one Portal and no placed creatures need one Lair, sized for what the Portal can bring.
        RoomLayout lair = Assert.Single(layout.Rooms, room => room.Room == RoomTypeId.Lair);
        Assert.True(lair.Tiles > 9, $"the Lair has {lair.Tiles} tiles");
        Assert.True(lair.BedCapacity >= layout.BedDemand, $"{lair.BedCapacity} beds for demand {layout.BedDemand}");
    }

    private static Layout Play(string level)
    {
        string scenarioFile = level == "level1" ? "campaign-player/level1.yaml" : "campaign-player/level2/level2-seed1.yaml";
        Scenario scenario = ScenarioCorpus.Load(scenarioFile);
        Layout? layout = null;
        Layout? latest = null;
        HashSet<int>? rock = null;   // what was solid after the first tick, before any tile could be dug out
        int bedDemand = 0;
        int? placed = null;
        int freeBeds = new DK2.AI.Players.PlayerStrategy().FreeBeds;
        var hints = new Dictionary<string, string>();
        string? firstPlayingState = null;
        string? firstOwnedPortalState = null;
        var watchedRing = new HashSet<DK2.Core.TilePos>();
        if (level == "level1")
        {
            foreach (PlayerGuidanceRectangle rectangle in new PlayerGuidanceRectangle[]
            {
                new PlayerGuidanceRectangle(new DK2.Core.TilePos(8, 26), new DK2.Core.TilePos(10, 30)),
                new PlayerGuidanceRectangle(new DK2.Core.TilePos(13, 32), new DK2.Core.TilePos(15, 34)),
            })
            {
                for (int y = rectangle.Min.Y - 1; y <= rectangle.Max.Y + 1; y++)
                {
                    for (int x = rectangle.Min.X - 1; x <= rectangle.Max.X + 1; x++)
                    {
                        if (x < rectangle.Min.X || x > rectangle.Max.X || y < rectangle.Min.Y || y > rectangle.Max.Y)
                        {
                            watchedRing.Add(new DK2.Core.TilePos(x, y));
                        }
                    }
                }
            }
        }
        var ringState = new Dictionary<DK2.Core.TilePos, bool>();
        var ringChanges = new List<string>();
        string? knowledge = KeeperKnowledgeFile.DefaultDirectory(ScenarioCorpus.PathOf(scenarioFile));
        Assert.NotNull(knowledge);
        var spec = new CampaignPlayerSpec(Keeper, MaxTicks: scenario.DurationTicks, Knowledge: knowledge)
        {
            Playbook = Path.Combine(knowledge!, PlaybookFile.DirectoryName, level + ".yaml"),
        };
        spec = DK2.PlayerRuns.CampaignPlayerSetup.Prepare(spec, scenario.Map, scenario.SourcePath, Dk2InstallGate.Path, scenario.DurationTicks, _ => { });
        Assert.NotNull(spec.Researchable);
        DK2.PlayerRuns.PlayerRunOptions player = PlayerRunCommand.PlayerRunFor(ScenarioCorpus.Database, spec, new PlayerRunId($"{level}-room-layout"), null) with
        {
            Observed = (_, observation) =>
            {
                if (observation.Phase == PlayerPhase.Playing)
                {
                    // The finale summons Horny after Playing ends; that arrival is no new room demand for a stopped controller.
                    int nonWorkers = observation.Creatures.Count(creature =>
                        (ScenarioCorpus.Database.CreatureById(creature.Type.Value).Flags & CreatureFlags.IsWorker) == 0);
                    placed = Math.Min(placed ?? nonWorkers, nonWorkers);
                    // R93: the spare beds stop at the placed creatures plus what the owned Portals can bring.
                    int portals = observation.Rooms.Where(room => room.Type == RoomTypeId.Portal).Sum(room => room.Capacity);
                    bedDemand = portals > 0 ? Math.Max(nonWorkers, Math.Min(nonWorkers + freeBeds, placed.Value + portals)) : nonWorkers + freeBeds;
                    string population = $"tick {observation.Stamp.Tick.Value}, creatures {string.Join(',', observation.Creatures.GroupBy(creature => creature.Type).Select(group => $"{group.Key}:{group.Count()}"))}, "
                        + $"portals {string.Join(',', observation.Rooms.Where(room => room.Type == RoomTypeId.Portal).Select(room => room.Capacity))}";
                    firstPlayingState ??= population;
                    if (observation.Rooms.Any(room => room.Type == RoomTypeId.Portal)) { firstOwnedPortalState ??= population; }
                }
                foreach (PlayerGuidanceRectangle hint in observation.GuidanceRectangles)
                {
                    var cells = new List<string>();
                    for (int y = hint.Min.Y - 1; y <= hint.Max.Y + 1; y++)
                    {
                        for (int x = hint.Min.X - 1; x <= hint.Max.X + 1; x++)
                        {
                            var at = new DK2.Core.TilePos(x, y);
                            if (!observation.Tiles.Contains(at)) { continue; }
                            PlayerTile tile = observation.Tiles[at];
                            cells.Add($"{x},{y}:{tile.Flags}/{tile.Owner.Value}/{tile.Room}");
                        }
                    }
                    string key = $"{hint.Min}-{hint.Max}";
                    string snapshot = $"tick {observation.Stamp.Tick.Value}, offers {string.Join(',', observation.Offers.Rooms.Select(offer => offer.Room))}: {string.Join(' ', cells)}";
                    hints.TryAdd(key + ":first", snapshot);
                    hints[key + ":latest"] = snapshot;
                }
            },
        };
        ScenarioResult result = new ScenarioRunner(ScenarioCorpus.Database, Dk2InstallGate.Path).Run(scenario, new RunOptions
        {
            PlayerRun = player,
            AfterTick = (tick, simulation) =>
            {
                foreach (DK2.Core.TilePos at in watchedRing)
                {
                    ref readonly TileState tile = ref simulation.World.Tile(at);
                    bool solid = (simulation.Database.TerrainById(tile.TerrainId).Flags & TerrainFlags.Solid) != 0;
                    if (!ringState.TryGetValue(at, out bool before))
                    {
                        if (!solid) { ringChanges.Add($"initial open {at}, terrain {tile.TerrainId}, owner {tile.OwnerPlayerId}"); }
                    }
                    else if (before && !solid) { ringChanges.Add($"opened tick {tick}: {at}, terrain {tile.TerrainId}, owner {tile.OwnerPlayerId}"); }
                    ringState[at] = solid;
                }
                rock ??= SolidTiles(simulation);
                if (tick % 1000 == 0) { latest = ReadLayout(simulation, bedDemand, rock) with { Won = false }; }
                if (layout is null && simulation.World.Player(Keeper).Status == PlayerStatus.Won)
                {
                    layout = ReadLayout(simulation, bedDemand, rock);
                }
            },
        });
        Layout end = layout ?? latest ?? new Layout(false, 0, 0, []);
        // A hole in a room or its wall ring is the player's own, unless an intruder made it.
        SimEvent[] destroyed = [.. result.Events.Where(e => e.Kind == "destroyed")];
        HashSet<string> TilesOf(Func<string, bool> made)
        {
            return [.. destroyed.Where(e => made(e.Detail)).Select(e => e.Detail.Split(' ')[0])];
        }

        HashSet<string> byPlayer = TilesOf(detail => detail.Contains($" player={Keeper.Value} Dig ", StringComparison.Ordinal));
        HashSet<string> knockedOut = TilesOf(detail => detail.Contains(" AttackRoom ", StringComparison.Ordinal)
            || (detail.Contains(" Dig ", StringComparison.Ordinal) && !detail.Contains($" player={Keeper.Value} ", StringComparison.Ordinal)));
        end = end with
        {
            Rooms = [.. end.Rooms.Select(room => room with { Walled = room.Walled && room.RingHolds(knockedOut, byPlayer) && room.Holes.All(at => knockedOut.Contains($"({at.X},{at.Y})")) })],
        };
        string thoughts = string.Join('\n', result.PlayerRun!.Decisions.TakeLast(12).Select(decision =>
            $"tick {decision.Tick.Value}: {decision.Reason}; {string.Join(';', decision.Thoughts.Where(thought => thought.Routine == "room").Select(thought => thought.Note))}"));
        string orders = string.Join('\n', result.PlayerRun.Decisions.SelectMany(decision => decision.Requests
            .Where(request => request.Action is PlayerAction.TagArea mark && watchedRing.Any(at => at.X >= mark.From.X && at.X <= mark.To.X && at.Y >= mark.From.Y && at.Y <= mark.To.Y))
            .Select(request => $"ring order tick {decision.Tick.Value}: {request.Action}; {string.Join(';', decision.Thoughts.Where(thought => thought.Routine is "dig purpose" or "room").Select(thought => thought.Note))}")));
        string siteEvents = string.Join('\n', result.PlayerRun.Decisions.Where(decision =>
            decision.Thoughts.Any(thought => thought.Routine == "room site" || thought.Routine == "room" && (thought.Note.Contains("reserve", StringComparison.Ordinal) || thought.Note.Contains("kept", StringComparison.Ordinal)))
            || decision.Requests.Any(request => request.Action is PlayerAction.BuildRoom or PlayerAction.DropAt)
            || decision.Thoughts.Any(thought => thought.Routine == "dig purpose" && thought.Note.Contains("room site at", StringComparison.Ordinal)))
            .Select(decision => $"site work tick {decision.Tick.Value}: {string.Join(';', decision.Requests.Select(request => request.Action))}; "
                + $"receipts {string.Join(';', decision.Receipts)}; {string.Join(';', decision.Thoughts.Where(thought => thought.Routine is "room" or "room site" or "dig purpose").Select(thought => thought.Note))}"));
        return end with { Diagnostic = end.Diagnostic + $"; prepared researchable {spec.Researchable}; first playing [{firstPlayingState}]; first owned Portal [{firstOwnedPortalState}]\n" + string.Join('\n', ringChanges) + "\n" + orders + "\n"
            + siteEvents + "\n" + string.Join('\n', hints.Select(pair => $"hint {pair.Key}: {pair.Value}")) + "\n" + thoughts };
    }

    private static HashSet<int> SolidTiles(GameSimulation simulation)
    {
        WorldState world = simulation.World;
        return [.. Enumerable.Range(0, world.Width * world.Height).Where(index =>
            (simulation.Database.TerrainById(world.TileAtIndex(index).TerrainId).Flags & TerrainFlags.Solid) != 0)];
    }

    /// <summary><paramref name="rock"/> keeps open ground of the map that Imps only claimed out of the dug count.</summary>
    private static Layout ReadLayout(GameSimulation simulation, int bedDemand, HashSet<int> rock)
    {
        WorldState world = simulation.World;
        var rooms = new List<RoomLayout>();
        var observed = new List<string>();
        var roomTiles = new HashSet<int>();
        RoomLayout? heart = null;
        RoomInstance[] ownedRooms = [.. RoomIndex.Build(world, simulation.Database).Where(room => room.OwnerPlayerId == Keeper.Value)];
        HashSet<TilePos> reached = FloorReachableFromHeart(simulation, ownedRooms.Where(room => room.Definition.TypeId == RoomTypeId.DungeonHeart)
            .SelectMany(room => room.TileIndices.Select(world.TilePosition)));
        foreach (RoomInstance room in ownedRooms)
        {
            roomTiles.UnionWith(room.TileIndices);
            observed.Add($"{room.Definition.TypeId}/{room.Definition.Flags} at {room.MinX},{room.MinY}-{room.MaxX},{room.MaxY}");
            if (room.Definition.TypeId == RoomTypeId.DungeonHeart)
            {
                heart = new RoomLayout(RoomTypeId.DungeonHeart, room.MinX, room.MinY, room.MaxX, room.MaxY, room.TileCount, 0, Walled: false);
            }
            if ((room.Definition.Flags & RoomFlags.Buildable) == 0 || room.Definition.TypeId is RoomTypeId.WoodenBridge or RoomTypeId.StoneBridge)
            {
                continue;
            }
            int minX = room.MinX, maxX = room.MaxX;
            int minY = room.MinY, maxY = room.MaxY;
            bool walled = true;
            var openings = new List<TilePos>();
            for (int y = minY - 1; y <= maxY + 1; y++)
            {
                for (int x = minX - 1; x <= maxX + 1; x++)
                {
                    if (x != minX - 1 && x != maxX + 1 && y != minY - 1 && y != maxY + 1) { continue; }
                    if (x < 0 || y < 0 || x >= world.Width || y >= world.Height) { walled = false; continue; }
                    byte terrain = world.TileAtIndex(y * world.Width + x).TerrainId;
                    if ((simulation.Database.TerrainById(terrain).Flags & TerrainFlags.Solid) != 0) { continue; }
                    openings.Add(new TilePos(x, y));
                    walled &= simulation.Database.RoomByTerrain(terrain) is null;
                }
            }
            int beds = room.Definition.TypeId == RoomTypeId.Lair ? LairRules.Capacity(room) : 0;
            rooms.Add(new RoomLayout(room.Definition.TypeId!.Value, minX, minY, maxX, maxY, room.TileCount, beds, walled)
            {
                ConnectedToHeart = room.TileIndices.Any(index => reached.Contains(world.TilePosition(index))),
                Openings = openings,
                Holes = [.. from y in Enumerable.Range(minY, maxY - minY + 1)
                            from x in Enumerable.Range(minX, maxX - minX + 1)
                            where !room.TileIndices.Contains(world.TileIndex(new TilePos(x, y)))
                            select new TilePos(x, y)],
            });
        }
        int dug = 0;
        int claimed = 0;
        for (int index = 0; index < world.Width * world.Height; index++)
        {
            if (!roomTiles.Contains(index) && world.TileAtIndex(index).OwnerPlayerId == Keeper.Value
                && (simulation.Database.TerrainById(world.TileAtIndex(index).TerrainId).Flags & TerrainFlags.Solid) == 0)
            {
                _ = rock.Contains(index) ? dug++ : claimed++;
            }
        }
        int people = world.Creatures.Count(creature => creature.OwnerPlayerId == Keeper.Value && creature.Health > 0
            && (simulation.Database.CreatureById(creature.CreatureTypeId).Flags & CreatureFlags.IsWorker) == 0);
        return new Layout(true, dug, bedDemand, rooms)
        {
            Heart = heart,
            Diagnostic = $"owned rooms: {string.Join(';', observed)}; dug outside {dug}, open ground claimed {claimed}; last Playing bed demand {bedDemand}; first Won non-workers {people}",
        };
    }

    private static HashSet<TilePos> FloorReachableFromHeart(GameSimulation simulation, IEnumerable<TilePos> heartTiles)
    {
        WorldState world = simulation.World;
        GameDatabase database = simulation.Database;
        CreatureDef worker = database.Creatures.Values.First(creature => (creature.Flags & CreatureFlags.IsWorker) != 0);
        var path = new WorldPathGrid(database, world, worker);
        var reachable = new HashSet<TilePos>();
        var pending = new Queue<TilePos>();
        foreach (TilePos at in heartTiles) { Visit(at); }
        while (pending.TryDequeue(out TilePos at))
        {
            for (int direction = 0; direction < OwnFloorRules.NeighbourDx.Length; direction++)
            {
                Visit(new TilePos(at.X + OwnFloorRules.NeighbourDx[direction], at.Y + OwnFloorRules.NeighbourDy[direction]));
            }
        }
        return reachable;

        void Visit(TilePos at)
        {
            if (!world.Contains(at) || reachable.Contains(at) || !path.IsWalkable(at.X, at.Y)) { return; }
            ref readonly TileState tile = ref world.Tile(at);
            if (!OwnFloorRules.IsOwnFloor(database.TerrainById(tile.TerrainId), tile.OwnerPlayerId, Keeper)) { return; }
            reachable.Add(at);
            pending.Enqueue(at);
        }
    }
}
