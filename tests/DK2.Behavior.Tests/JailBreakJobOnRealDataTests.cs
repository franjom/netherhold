// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.TestSupport;
using Xunit.Abstractions;

namespace DK2.Behavior.Tests;

public class JailBreakJobOnRealDataTests
{
    private readonly ITestOutputHelper _output;

    public JailBreakJobOnRealDataTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [InstallFact]
    public void ShippedLevelsCannotAssignTheJailBreakJob()
    {
        string install = Dk2InstallGate.Path;
        string maps = Path.Combine(install, "Data", "editor", "maps");
        GameDatabase database = GameDatabaseLoader.Load(install);
        CreatureJobPreference[] preferences = [.. database.Creatures.Values.SelectMany(creature =>
            creature.HappyJobs.Concat(creature.UnhappyJobs).Concat(creature.AngryJobs))];
        Assert.NotEmpty(preferences);
        Assert.DoesNotContain(preferences, preference => preference.Job == JobType.JailBreak);

        string[] levels = [.. Directory.EnumerateFiles(maps, "*.kwd")
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .Order(StringComparer.OrdinalIgnoreCase)];
        Assert.Equal(66, levels.Length);
        foreach (string level in levels)
        {
            LevelDef? metadata = GameDatabaseLoader.LoadCampaignLevel(install, level);
            Assert.NotNull(metadata);
            KwdLevelFilePath creaturePath = Assert.Single(metadata.Paths,
                path => path.RecordType == KwdRecordType.Creatures);
            Assert.Equal("data/editor/creatures", creaturePath.Path.Replace('\\', '/').ToLowerInvariant());
            List<ThingRecord>? things = GameDatabaseLoader.LoadCampaignThings(install, level);
            List<TriggerRecord>? triggers = GameDatabaseLoader.LoadCampaignTriggers(install, level);
            Assert.NotNull(things);
            Assert.NotNull(triggers);
            int placed = things.OfType<GoodCreatureThing>()
                .Count(creature => creature.Objective == (byte)JobType.JailBreak);
            int party = things.OfType<HeroPartyThing>().SelectMany(group => group.Members)
                .Count(member => member.CreatureId != 0 && member.Objective == (byte)JobType.JailBreak);
            int scripted = triggers.OfType<ActionTriggerRecord>()
                .Count(trigger => trigger.Type == 15
                    && trigger.Parameters["ObjectiveType"] == (byte)JobType.JailBreak);
            _output.WriteLine($"{level}: placed={placed}, party={party}, triggers={scripted}");
            Assert.Equal((0, 0, 0), (placed, party, scripted));
        }
    }
}
