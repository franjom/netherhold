// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Data.Tests;

public sealed class ObjectTriggerCensusTests
{
    [InstallFact]
    public void ShippedLevelsHaveNoPlacedObjectTriggerRoots()
    {
        string install = Dk2InstallGate.Path;
        string maps = Path.Combine(install, "Data", "editor", "maps");
        string[] levels = [.. Directory.EnumerateFiles(maps, "*.kwd").OrderBy(Path.GetFileName)];
        Assert.Equal(66, levels.Length);
        int objectCount = 0;
        foreach (string file in levels)
        {
            string level = Path.GetFileNameWithoutExtension(file);
            List<ThingRecord>? things = GameDatabaseLoader.LoadCampaignThings(install, level);
            Assert.NotNull(things);
            foreach (ObjectThing placed in things.OfType<ObjectThing>())
            {
                objectCount++;
                Assert.True(placed.TriggerId == 0,
                    $"{level}: object {placed.ObjectId} at ({placed.X},{placed.Y}) has trigger root {placed.TriggerId}");
            }
        }
        Assert.Equal(788, objectCount);
    }
}
