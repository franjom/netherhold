// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Assets;
using DK2.Data;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Convert.Tests;

public class FrontEndPreviewArtTests
{
    [InstallFact]
    public void EveryResolvedPreviewSlotAndAlternateHasTheExactShippedResource()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(entry => entry.Reference);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            foreach (int slot in AssetCatalogue.CreaturePreviewSlots)
            {
                Dk2ArtResource? expected = slot switch
                {
                    0 => null,
                    37 => art.CreatureArt37[creature.CreatureId],
                    38 => art.CreatureArt38[creature.CreatureId],
                    40 => art.CreatureArt40[creature.CreatureId],
                    _ => art.Creatures[creature.CreatureId][slot - 1],
                };
                ArtEntry entry = entries[AssetRef.ForCreature(creature.Name, AssetKind.Animation,
                    AssetCatalogue.CreaturePreviewAnimation(slot))];
                Assert.Equal(expected is not null && !expected.IsEmpty, entry.HasSource);
                if (entry.HasSource)
                {
                    Assert.Equal(expected, entry.Source);
                    Assert.Equal(creature.ArtSlot(slot).ResourceType, expected!.Type);
                    Assert.Equal(creature.ArtSlot(slot).FrameCount, expected.FrameCount);
                }
            }

            Dk2ArtResource alternate = art.CreatureAlternates[creature.CreatureId];
            ArtEntry alternateEntry = entries[AssetRef.ForCreature(creature.Name, AssetKind.Animation, "preview_alternate")];
            Assert.Equal(!alternate.IsEmpty, alternateEntry.HasSource);
            if (alternateEntry.HasSource)
            {
                Assert.Equal(alternate, alternateEntry.Source);
                Assert.Equal(creature.AlternateArt.FrameCount, alternate.FrameCount);
                Assert.Equal(creature.AlternateArt.Flags, alternate.AnimationFlags);
            }
        }
    }
}
