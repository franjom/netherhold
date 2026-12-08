// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Data;
using DK2.Data.Model;
using DK2.Harness;
using DK2.Simulation.Players;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>The campaign player's knowledge (stage 3 plan, Task 3a): room facts generated from the
/// simulation's own rules on the shipped data, and the loader that turns them and the rules into
/// the player's options.</summary>
public class KeeperKnowledgeTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public KeeperKnowledgeTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    private static readonly Lazy<IReadOnlyList<KeeperKnowledgeCommand.RoomFacts>> Generated = new Lazy<IReadOnlyList<KeeperKnowledgeCommand.RoomFacts>>(() =>
        KeeperKnowledgeCommand.Measure(ScenarioCorpus.Database,
            GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "level1")!));

    private static KeeperKnowledgeCommand.SizeFacts At(RoomTypeId room, int side)
    {
        return Generated.Value.Single(r => r.Room == room).Sizes.Single(s => s.Side == side);
    }

    private static string KnowledgeDirectory
    {
        get
        {
            return Path.Combine(ScenarioCorpus.RepositoryRoot(), KeeperKnowledgeFile.DirectoryName);
        }
    }

    [InstallFact]
    public void GeneratedKnowledgeMeasuresRectangularLibraryAndTreasuryGeometry()
    {
        foreach (KeeperKnowledgeCommand.RoomFacts room in Generated.Value)
        {
            Assert.Equal(49, room.Rectangles.Count);
            Assert.Equal(49, room.Rectangles.Select(r => (r.Width, r.Height)).Distinct().Count());
            Assert.All(room.Rectangles, r =>
            {
                Assert.InRange(r.Width, 1, 7);
                Assert.InRange(r.Height, 1, 7);
            });
        }
        KeeperKnowledgeCommand.RoomFacts library = Generated.Value.Single(r => r.Room == RoomTypeId.Library);
        KeeperKnowledgeCommand.RectangleFacts shelves = library.Rectangles.Single(r => r.Width == 3 && r.Height == 4);
        Assert.Equal(2, shelves.FloorSlots);
        Assert.True(shelves.Capacity > shelves.OpenCapacity);
        KeeperKnowledgeCommand.RoomFacts treasury = Generated.Value.Single(r => r.Room == RoomTypeId.Treasury);
        Assert.Equal(12 * 3000, treasury.Rectangles.Single(r => r.Width == 3 && r.Height == 4).Gold);
        string yaml = KeeperKnowledgeCommand.Yaml(Generated.Value, ScenarioCorpus.Database);
        Assert.Contains("    rectangles:\n", yaml, StringComparison.Ordinal);
        Assert.Contains("{ width: 3, height: 4, tiles: 12, floor_slots: 2,", yaml, StringComparison.Ordinal);
        Assert.Contains("{ width: 4, height: 3, tiles: 12, floor_slots: 2,", yaml, StringComparison.Ordinal);
    }

    [Fact]
    public void PortalCapacityKnowledgePreservesTheLegacyConstructor()
    {
        var legacy = new KeeperKnowledge([]);
        Assert.Equal(0, legacy.FirstPortalCapacity);
        Assert.Equal(0, legacy.AdditionalPortalCapacity);
        Assert.Equal(0, KeeperKnowledge.None.FirstPortalCapacity);
        var explicitFacts = new KeeperKnowledge([], firstPortalCapacity: 23, additionalPortalCapacity: 7);
        Assert.Equal(23, explicitFacts.FirstPortalCapacity);
        Assert.Equal(7, explicitFacts.AdditionalPortalCapacity);
        Assert.Throws<ArgumentOutOfRangeException>(() => new KeeperKnowledge([], firstPortalCapacity: -1, additionalPortalCapacity: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new KeeperKnowledge([], firstPortalCapacity: 0, additionalPortalCapacity: -1));
    }

    [Fact]
    public void GeneratedPortalCapacityUsesTheCurrentDefinitions()
    {
        GameDatabase database = ScenarioTests.SyntheticDatabase();
        database.Variables.Misc[VariableTypeId.CreaturesSupportedByFirstPortal] = new MiscVariable(Id: VariableTypeId.CreaturesSupportedByFirstPortal, Value: 23, Unk1: 0, Unk2: 0);
        database.Variables.Misc[VariableTypeId.CreaturesSupportedPerAdditionalPortal] = new MiscVariable(Id: VariableTypeId.CreaturesSupportedPerAdditionalPortal, Value: 7, Unk1: 0, Unk2: 0);
        string yaml = KeeperKnowledgeCommand.Yaml([], database);
        Assert.Contains("portal_capacity: { first: 23, additional: 7 }\n", yaml, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(23, 7)]
    public void OptionalPortalCapacityLoadsAndLegacyOmissionStaysUnknown(int first, int additional)
    {
        string rooms = OneLibrary.Replace("rooms:", $"portal_capacity: {{ first: {first}, additional: {additional} }}\nrooms:", StringComparison.Ordinal);
        KeeperKnowledge loaded = KeeperKnowledgeFile.Load(Folder(rooms, "rules: []")).Knowledge;
        Assert.Equal(first, loaded.FirstPortalCapacity);
        Assert.Equal(additional, loaded.AdditionalPortalCapacity);
        Assert.Equal(3, Assert.Single(loaded.Room(RoomTypeId.Library)!.Sizes).Side);
        KeeperKnowledge legacy = KeeperKnowledgeFile.Load(Folder(OneLibrary, "rules: []")).Knowledge;
        Assert.Equal(0, legacy.FirstPortalCapacity);
        Assert.Equal(0, legacy.AdditionalPortalCapacity);
    }

    [Theory]
    [InlineData("first: -1, additional: 2")]
    [InlineData("first: 2, additional: -1")]
    [InlineData("first: 2")]
    [InlineData("additional: 2")]
    public void InvalidPortalCapacityDefinitionsAreRefused(string fields)
    {
        string rooms = OneLibrary.Replace("rooms:", $"portal_capacity: {{ {fields} }}\nrooms:", StringComparison.Ordinal);
        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => KeeperKnowledgeFile.Load(Folder(rooms, "rules: []")));
        Assert.Contains("portal_capacity", refused.Message, StringComparison.Ordinal);
    }

    [InstallFact]
    public void GeneratedPortalCapacityMatchesTheShippedDefinitionVariables()
    {
        GameDatabase database = ScenarioCorpus.Database;
        string yaml = KeeperKnowledgeCommand.Yaml(Generated.Value, database);
        KeeperKnowledge loaded = KeeperKnowledgeFile.Load(Folder(yaml, "rules: []")).Knowledge;
        Assert.Equal(database[VariableTypeId.CreaturesSupportedByFirstPortal], loaded.FirstPortalCapacity);
        Assert.Equal(database[VariableTypeId.CreaturesSupportedPerAdditionalPortal], loaded.AdditionalPortalCapacity);
    }

    [Fact]
    public void RectangularKnowledgeLoadsMeasuredMetricsAndKeepsLegacySquares()
    {
        string rooms = OneLibrary.Replace("    sizes:", "    rectangles: [ { width: 3, height: 4, tiles: 12, floor_slots: 2, capacity: 4, attraction: 4, gold: 0, furniture: 2, open_capacity: 4, open_attraction: 4, open_furniture: 2 } ]\n    sizes:", StringComparison.Ordinal);
        string dir = Folder(rooms, "rules: []");
        RoomFacts library = KeeperKnowledgeFile.Load(dir).Knowledge.Room(RoomTypeId.Library)!;
        Assert.Equal(new RoomRectangleFacts(width: 3, height: 4, floorSlots: 2, capacity: 4, attraction: 4, gold: 0), Assert.Single(library.Rectangles));
        Assert.Equal(3, Assert.Single(library.Sizes).Side);
        Assert.Empty(KeeperKnowledgeFile.Load(Folder(OneLibrary, "rules: []")).Knowledge.Room(RoomTypeId.Library)!.Rectangles);
    }

    [Theory]
    [InlineData("width: 0, height: 4, tiles: 0, floor_slots: 2, capacity: 4, attraction: 4, gold: 0, furniture: 2, open_capacity: 4, open_attraction: 4, open_furniture: 2")]
    [InlineData("width: 3, height: 4, tiles: 9, floor_slots: 2, capacity: 4, attraction: 4, gold: 0, furniture: 2, open_capacity: 4, open_attraction: 4, open_furniture: 2")]
    [InlineData("width: 3, height: 4, tiles: 12, floor_slots: -1, capacity: 4, attraction: 4, gold: 0, furniture: 2, open_capacity: 4, open_attraction: 4, open_furniture: 2")]
    [InlineData("width: 3, height: 4, tiles: 12, floor_slots: 2, capacity: -2, attraction: 4, gold: 0, furniture: 2, open_capacity: 4, open_attraction: 4, open_furniture: 2")]
    [InlineData("width: 3, height: 4, tiles: 12, floor_slots: 2, capacity: 4, attraction: 4, gold: 0, furniture: 2, open_capacity: 4, open_attraction: 4")]
    public void InvalidRectangleMeasurementsAreRefused(string fields)
    {
        string rooms = OneLibrary.Replace("    sizes:", $"    rectangles: [ {{ {fields} }} ]\n    sizes:", StringComparison.Ordinal);
        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => KeeperKnowledgeFile.Load(Folder(rooms, "rules: []")));
        Assert.Contains("rectangle", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateRectangleDimensionsAreRefused()
    {
        const string entry = "{ width: 3, height: 4, tiles: 12, floor_slots: 2, capacity: -1, attraction: 4, gold: 0, furniture: 2, open_capacity: -1, open_attraction: 4, open_furniture: 2 }";
        string one = OneLibrary.Replace("    sizes:", $"    rectangles: [ {entry} ]\n    sizes:", StringComparison.Ordinal);
        Assert.Equal(-1, Assert.Single(KeeperKnowledgeFile.Load(Folder(one, "rules: []")).Knowledge.Room(RoomTypeId.Library)!.Rectangles).Capacity);
        string repeated = OneLibrary.Replace("    sizes:", $"    rectangles: [ {entry}, {entry} ]\n    sizes:", StringComparison.Ordinal);
        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => KeeperKnowledgeFile.Load(Folder(repeated, "rules: []")));
        Assert.Contains("rectangle", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RoomFactsKeepsOldConstructorAndCopiesRectangles()
    {
        RoomSizeFacts[] sizes = [new RoomSizeFacts(3, 1, 2, 0)];
        Assert.Empty(new RoomFacts(RoomTypeId.Library, 600, sizes, true).Rectangles);
        RoomRectangleFacts[] rectangles = [new RoomRectangleFacts(width: 3, height: 4, floorSlots: 2, capacity: 4, attraction: 4, gold: 0)];
        var facts = new RoomFacts(RoomTypeId.Library, 600, sizes, true, rectangles);
        rectangles[0] = default;
        Assert.Equal(new RoomRectangleFacts(width: 3, height: 4, floorSlots: 2, capacity: 4, attraction: 4, gold: 0), Assert.Single(facts.Rectangles));
        Assert.Throws<NotSupportedException>(() => ((IList<RoomRectangleFacts>)facts.Rectangles)[0] = default);
    }

    [InstallFact]
    public void ALibrarysShelvesAndATemplesHandFollowTheirSquare()
    {
        Assert.Equal([1, 4, 9], [At(RoomTypeId.Library, 3).FloorSlots, At(RoomTypeId.Library, 4).FloorSlots, At(RoomTypeId.Library, 5).FloorSlots]);
        Assert.True(At(RoomTypeId.Library, 4).Attraction > At(RoomTypeId.Library, 3).Attraction);
        Assert.Equal([0, 0, 2], [At(RoomTypeId.Temple, 3).Attraction, At(RoomTypeId.Temple, 4).Attraction, At(RoomTypeId.Temple, 5).Attraction]);
        Assert.Equal(9 * 3000, At(RoomTypeId.Treasury, 3).Gold);
        Assert.DoesNotContain(Generated.Value, r => r.Room is RoomTypeId.DungeonHeart or RoomTypeId.Portal);
    }

    [InstallFact]
    public void TheCommittedFactsAreWhatTheRulesGenerateNow()
    {
        string committed = File.ReadAllText(Path.Combine(KnowledgeDirectory, KeeperKnowledgeFile.RoomsFile)).Replace("\r\n", "\n");
        Assert.Equal(KeeperKnowledgeCommand.Yaml(Generated.Value, ScenarioCorpus.Database), committed);
    }

    [InstallFact]
    public void EachLevelsResearchSetsTheLibrarysShelves()
    {
        var rows = new List<string>();
        foreach (string level in (string[])["level1", "level2", "level3", "level4", "level5", "level6a", "level6b", "level7", "level8", "level9", "level10"])
        {
            int researchable = KeeperKnowledgeFile.ResearchableItems(Dk2InstallGate.Path, "campaign:" + level, new PlayerId(3))!.Value;
            int slots = KeeperKnowledgeFile.ResearchSlots(researchable);
            KeeperKnowledgeCommand.SizeFacts? fits = Generated.Value.Single(r => r.Room == RoomTypeId.Library).Sizes.FirstOrDefault(s => s.FloorSlots >= slots);
            rows.Add($"{level}: {researchable} researchable, {slots} slots, Library {(fits is null ? "over 7x7" : $"{fits.Side}x{fits.Side}")}");
        }
        _output.WriteLine(string.Join("\n", rows));
        // Recorded 2026-11-14 at hash 519, research-list entries only: Levels 2 and 7 leave two items (a 4x4 Library).
        Assert.Equal(
        [
            "level1: 0 researchable, 1 slots, Library 3x3", "level2: 2 researchable, 2 slots, Library 4x4",
            "level3: 0 researchable, 1 slots, Library 3x3", "level4: 1 researchable, 1 slots, Library 3x3",
            "level5: 0 researchable, 1 slots, Library 3x3", "level6a: 1 researchable, 1 slots, Library 3x3",
            "level6b: 1 researchable, 1 slots, Library 3x3", "level7: 2 researchable, 2 slots, Library 4x4",
            "level8: 0 researchable, 1 slots, Library 3x3", "level9: 0 researchable, 1 slots, Library 3x3",
            "level10: 1 researchable, 1 slots, Library 3x3",
        ], rows);
        Assert.Null(KeeperKnowledgeFile.ResearchableItems(Dk2InstallGate.Path, "fixture:empty", new PlayerId(3)));
    }

    [InstallFact]
    public void TheRepositorysKnowledgeLoadsWithTheLibraryRuleActing()
    {
        KeeperKnowledgeFile.Loaded withoutLevel = KeeperKnowledgeFile.Load(KnowledgeDirectory);
        Assert.DoesNotContain("R2", withoutLevel.ActingRules);                // no level, no research count
        KeeperKnowledgeFile.Loaded loaded = KeeperKnowledgeFile.Load(KnowledgeDirectory, researchable: 7);
        Assert.Equal(4, loaded.SlotTargets[RoomTypeId.Library]);            // 7 books: 3 full slots, one with room
        Assert.Contains("R2", loaded.ActingRules);
        Assert.DoesNotContain("R4", loaded.ActingRules);                    // applies: playbook
        Assert.Equal(5, loaded.Knowledge.Room(RoomTypeId.Temple)!.SmallestUsefulSide);
        Assert.Equal(KnowledgeDirectory, KeeperKnowledgeFile.DefaultDirectory(ScenarioCorpus.PathOf("campaign-player/level1.yaml")));
    }

    private static string Folder(string rooms, string rules)
    {
        string dir = Path.Combine(Path.GetTempPath(), "dk2-knowledge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, KeeperKnowledgeFile.RoomsFile), rooms);
        File.WriteAllText(Path.Combine(dir, KeeperKnowledgeFile.RulesFile), rules);
        return dir;
    }

    private static readonly string OneLibrary = $$"""
        hash_version: {{DK2.Simulation.GameSimulation.CurrentHashVersion}}
        rooms:
          - room: Library
            cost_per_tile: 600
            sizes: [ { side: 3, floor_slots: 1, attraction: 2, gold: 0 } ]
            attracts: [ { capped_by_this_room: true, portal: true }, { capped_by_this_room: true, portal: false } ]
          - room: Graveyard
            cost_per_tile: 2000
            sizes: [ { side: 3, floor_slots: 1, attraction: 0, gold: 0 } ]
            attracts: [ { capped_by_this_room: true, portal: false } ]
        """;

    [Fact]
    public void OnlyRulesInForceActAndOnlyPortalCreaturesMakeARoomCapOne()
    {
        string dir = Folder(OneLibrary, """
            rules:
              - { id: A, rule: "a", source: owner, status: refuted, applies: always, form: { kind: attraction-target, room: Library, value: 9 } }
              - { id: B, rule: "b", source: owner, status: proposed, applies: playbook, form: { kind: tile-target, room: Hatchery, tiles: 25 } }
              - { id: C, rule: "c", source: owner, status: proposed, applies: always, form: { kind: attraction-target, room: Library, value: 2 } }
            """);
        try
        {
            KeeperKnowledgeFile.Loaded loaded = KeeperKnowledgeFile.Load(dir);
            Assert.Equal(["C"], loaded.ActingRules);
            Assert.Equal(2, loaded.AttractionTargets[RoomTypeId.Library]);
            Assert.Empty(loaded.TileTargets);
            Assert.True(loaded.Knowledge.Room(RoomTypeId.Library)!.CapsCreatures);
            Assert.False(loaded.Knowledge.Room(RoomTypeId.Graveyard)!.CapsCreatures);      // its creature never comes by portal
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void ANumberIsNoRoomNameAndATargetNeedsTheRoomsFacts()
    {
        string dir = Folder(OneLibrary, """
            rules:
              - { id: A, rule: "a", source: owner, status: proposed, applies: always, form: { kind: tile-target, room: "99", tiles: 3 } }
              - { id: B, rule: "b", source: owner, status: proposed, applies: always, form: { kind: attraction-target, room: Temple, value: 2 } }
              - { id: C, rule: "c", source: owner, status: proposed, applies: always, form: { kind: tile-target, room: "Hatchery,Library", tiles: 3 } }
              - { id: D, rule: "d", source: owner, status: proposed, applies: always, form: { kind: tile-target, room: " Library", tiles: 3 } }
              - { id: E, rule: "e", source: owner, status: proposed, applies: always, form: { kind: research-shelves, room: Library } }
              - { id: F, rule: "f", source: owner, status: proposed, applies: always, form: { kind: research-shelves, room: Library } }
            """);
        try
        {
            // No research count is given, yet the second shelves rule for one room is still refused.
            InvalidDataException refused = Assert.Throws<InvalidDataException>(() => KeeperKnowledgeFile.Load(dir));
            Assert.Contains("A names no known room", refused.Message, StringComparison.Ordinal);
            Assert.Contains("B targets Temple", refused.Message, StringComparison.Ordinal);
            Assert.Contains("C names no known room", refused.Message, StringComparison.Ordinal);   // a comma list ORs to a defined value
            Assert.Contains("D names no known room", refused.Message, StringComparison.Ordinal);
            Assert.Contains("F sets Library a second time", refused.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("E sets", refused.Message, StringComparison.Ordinal);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void BadRulesAreRefusedWithEveryProblemNamed()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dk2-knowledge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, KeeperKnowledgeFile.RoomsFile), """
                hash_version: 1
                rooms:
                  - { room: Library, cost_per_tile: -1, sizes: [ { side: 3, floor_slots: 1, attraction: 2, gold: 0 } ], attracts: [] }
                  - { room: Casino, cost_per_tile: 1, sizes: [ { side: 3, floor_slots: 1, attraction: -2, gold: 0 } ], attracts: [] }
                """);
            File.WriteAllText(Path.Combine(dir, KeeperKnowledgeFile.RulesFile), """
                rules:
                  - { id: A, rule: "x", source: owner, status: maybe, applies: always, form: { kind: attraction-target, room: Library, value: 5 } }
                  - { id: A, rule: "y", source: owner, status: proposed, applies: always, form: { kind: tile-target, room: Nowhere, tiles: 3 } }
                """);
            InvalidDataException refused = Assert.Throws<InvalidDataException>(() => KeeperKnowledgeFile.Load(dir));
            Assert.Contains("hash 1", refused.Message, StringComparison.Ordinal);
            Assert.Contains("status 'maybe'", refused.Message, StringComparison.Ordinal);
            Assert.Contains("'A' is missing or repeated", refused.Message, StringComparison.Ordinal);
            Assert.Contains("names no known room", refused.Message, StringComparison.Ordinal);
            Assert.Contains("Library has a negative cost_per_tile", refused.Message, StringComparison.Ordinal);
            Assert.Contains("Casino has a size with a bad or repeated side or a negative value", refused.Message, StringComparison.Ordinal);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
