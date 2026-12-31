// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Convert;
using DK2.Data;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Convert.Tests;

public class ArtCatalogueTests
{
    [InstallFact]
    public void SimulationStandingArtMatchesTheShippedStaticPoseResource()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            Dk2ArtResource standing = art.CreatureStandingPoses[creature.CreatureId];
            Assert.Equal(standing.Type, creature.ArtSlot(39).ResourceType);
            if (standing.Type == 5)
            {
                Assert.Equal(0, creature.ArtSlot(39).FrameCount);
                Assert.Equal(0, creature.ArtSlot(39).FramesPerSecond);
            }
        }
    }

    /// <summary>Art slot 41, the collapse's lying art (0x0048BE50's dying arm), is the shipped die pose at file
    /// 0x148B that 0x00492320 copies to def+0x453.</summary>
    [InstallFact]
    public void SimulationLyingArtMatchesTheShippedDiePoseResource()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        int present = 0;
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            Dk2ArtResource corpse = art.CreatureCorpses[creature.CreatureId];
            Assert.Equal(corpse.Type, creature.ArtSlot(41).ResourceType);
            present += corpse.Type != 0 ? 1 : 0;
        }

        Assert.True(present > 0);
    }

    [InstallFact]
    public void StationaryMovementUsesTheShippedPoseFrameInsteadOfGuiIconsOrWalking()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(entry => entry.Reference.Key);
        CreatureDef imp = database.Creatures.Values.Single(c => c.Name == "Imp");
        Assert.Equal("Imp-PoseFrame", art.CreatureStandingPoses[imp.CreatureId].Name);
        Assert.Equal((byte)5, art.CreatureStandingPoses[imp.CreatureId].Type);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            Dk2ArtResource standing = art.CreatureStandingPoses[creature.CreatureId];
            Dk2ArtResource expected = standing.Type != 0 ? standing : art.Creatures[creature.CreatureId][0];
            ArtEntry entry = entries[DK2.Assets.AssetRef.ForCreature(creature.Name,
                DK2.Assets.AssetKind.Animation, "movement_idle").Key];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
            }
        }
    }

    [InstallTheory]
    [InlineData("stunned", 23, 3)]
    [InlineData("getting_up", 26, 0)]
    [InlineData("whipping", 31, 0)]
    [InlineData("electrocuted", 24, 8)]
    public void ActionAnimationsUseTheAuthoredResourcesOrTheirFallbacks(string clip, int slot, int fallback)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(e => e.Reference.Key);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            IReadOnlyList<Dk2ArtResource> resources = art.Creatures[creature.CreatureId];
            Dk2ArtResource expected = resources[slot].Type != 0 ? resources[slot] : resources[fallback];
            string key = DK2.Assets.AssetRef.ForCreature(creature.Name, DK2.Assets.AssetKind.Animation, clip).Key;
            Assert.Contains(key, entries.Keys);
            ArtEntry entry = entries[key];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
            }
        }
    }

    /// <summary>The chair's pulse art (0x0048C124): the creature's own where its record names one (file 0x8A8, built at
    /// 0x00494284), else the world's Electrocute1 to Electrocute6 by the variant drawn (0x00509D7F).</summary>
    [InstallFact]
    public void TheElectrocuteFlashIsTheCreaturesOwnArtOrTheSharedOneByVariant()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(e => e.Reference.Key);
        for (int variant = 0; variant < 6; variant++)
        {
            Assert.Equal(new Dk2ArtResource($"Electrocute{variant + 1}", 6), entries[DK2.Assets.AssetRef.ForCreature("Wizard",
                DK2.Assets.AssetKind.Animation, DK2.Assets.AssetCatalogue.ElectricChairAnimation(variant)).Key].Source);
            Assert.Equal(new Dk2ArtResource("BIL-Electrocute", 6), entries[DK2.Assets.AssetRef.ForCreature("Bile Demon",
                DK2.Assets.AssetKind.Animation, DK2.Assets.AssetCatalogue.ElectricChairAnimation(variant)).Key].Source);
        }
    }

    /// <summary>Action 32 plays art 22 and a creature without it falls back to the melee swing (0x00494880):
    /// the Troll's hammer is Troll_Melee.</summary>
    [InstallFact]
    public void WorkingIsArtTwentyTwoOrTheMeleeSwingItFallsBackTo()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(e => e.Reference.Key);
        foreach (CreatureDef? creature in database.Creatures.Values.Where(c => c.Name != "Imp"))
        {
            IReadOnlyList<Dk2ArtResource> resources = art.Creatures[creature.CreatureId];
            Dk2ArtResource expected = resources[21].Type != 0 ? resources[21] : resources[4];
            ArtEntry entry = entries[DK2.Assets.AssetRef.ForCreature(creature.Name,
                DK2.Assets.AssetKind.Animation, "working").Key];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
            }
        }

        CreatureDef troll = database.Creatures.Values.Single(c => c.Name == "Troll");
        Assert.Equal("Troll_Melee", entries[DK2.Assets.AssetRef.ForCreature("Troll",
            DK2.Assets.AssetKind.Animation, "working").Key].Source!.Name);
        Assert.True(art.Creatures[troll.CreatureId][21].IsEmpty);
    }

    [InstallFact]
    public void PortalEntranceUsesTheAuthoredBlockThirtyAndPreservesItsClockMetadata()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(e => e.Reference.Key);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            ArtEntry entry = entries[DK2.Assets.AssetRef.ForCreature(creature.Name,
                DK2.Assets.AssetKind.Animation, "entrance").Key];
            Dk2ArtResource expected = art.Creatures[creature.CreatureId][29];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
                Assert.Equal(creature.EntranceFrames, entry.Source!.FrameCount);
                Assert.Equal(creature.EntranceFramesPerSecond, entry.Source.FramesPerSecond);
            }
        }
    }

    [InstallFact]
    public void ADeadGoblinResolvesToItsCorpseMeshInsteadOfWalking()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        ArtEntry entry = ArtSourceMap.ForDatabase(database, art).Single(e =>
            e.Reference.Key == "creature.goblin.animation.dead");

        Assert.True(entry.HasSource);
        Assert.Equal("Goblin-DiePose", entry.Source!.Name);
        Assert.Equal((byte)5, entry.Source.Type);
        ArtEntry mesh = ArtSourceMap.ForDatabase(database, art).Single(e =>
            e.Reference.Key == "creature.goblin.mesh.dead");
        Assert.Equal(entry.Source, mesh.Source);
    }

    [InstallFact]
    public void LandingUsesArtTwentyFourOrItsSingleFallbackFour()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.Load(install);
        var art = Dk2ArtCatalogue.Load(install);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(e => e.Reference.Key);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            IReadOnlyList<Dk2ArtResource> resources = art.Creatures[creature.CreatureId];
            ArtEntry entry = entries[DK2.Assets.AssetRef.ForCreature(creature.Name,
                DK2.Assets.AssetKind.Animation, "landing").Key];
            Dk2ArtResource expected = resources[23].Type != 0 ? resources[23] : resources[3];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
            }
        }
    }

    [InstallFact]
    public void ASpellCastUsesArtSix()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.Load(install);
        var art = Dk2ArtCatalogue.Load(install);
        var entries = ArtSourceMap.ForDatabase(database, art).ToDictionary(e => e.Reference.Key);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            IReadOnlyList<Dk2ArtResource> resources = art.Creatures[creature.CreatureId];
            ArtEntry entry = entries[DK2.Assets.AssetRef.ForCreature(creature.Name,
                DK2.Assets.AssetKind.Animation, "casting").Key];
            Dk2ArtResource expected = resources[5].Type != 0 ? resources[5] : resources[4];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
            }
        }
    }

    [InstallFact]
    public void AGiantFightUsesTheMeleeResourceInsteadOfWalking()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.Load(install);
        var art = Dk2ArtCatalogue.Load(install);
        CreatureDef giant = database.CreatureByName("Giant")!;
        ArtEntry entry = ArtSourceMap.ForDatabase(database, art).Single(e =>
            e.Reference.Key == "creature.giant.animation.fighting");
        Assert.Equal(art.Creatures[giant.CreatureId][4], entry.Source);
    }

    [InstallTheory]
    [InlineData("running", 1)]
    [InlineData("claiming", 12)]
    [InlineData("reinforcing", 11)]
    public void ImpActionsResolveToTheAuthoredWorkAndRunResources(string action, int fileSlot)
    {
        string install = Dk2InstallGate.Path;
        var art = Dk2ArtCatalogue.Load(install);
        GameDatabase database = GameDatabaseLoader.Load(install);
        ArtEntry entry = ArtSourceMap.ForDatabase(database, art).Single(e =>
            e.Reference.Key == "creature.imp.animation." + action);
        Dk2ArtResource requested = art.Creatures[1][fileSlot];
        Assert.Equal(action == "running" && requested.Type == 0 ? art.Creatures[1][0] : requested, entry.Source);
        Assert.True(entry.HasSource);
        if (action != "running")
        {
            Assert.NotEqual(art.Creatures[1][0], entry.Source);
        }
    }

    [InstallFact]
    public void ShippedArtRecordsMatchGameplayDefinitionCounts()
    {
        string install = Dk2InstallGate.Path;

        var art = Dk2ArtCatalogue.Load(install);
        GameDatabase database = GameDatabaseLoader.Load(install);

        Assert.Equal(database.Terrain.Count, art.Terrains.Count);
        Assert.Equal(database.Rooms.Count, art.Rooms.Count);
        Assert.Equal(database.Creatures.Count, art.Creatures.Count);
        Assert.Equal(database.Objects.Count, art.Objects.Count);
        Assert.Equal("ROCK WALL", art.Terrains[2][1].Name);
        Assert.Equal("Imp_Idle1", art.Creatures[1][19].Name);
        Assert.Equal("Gold Pile", art.Objects[1][0].Name);
    }

    /// <summary>The loader's names: the Mana Vault's plain and claimed floors (<c>0x004F6DCB</c>) and the collapsed
    /// gates' pieces (<c>0x004EB535</c>, <c>0x004EB7AB</c>).</summary>
    [InstallFact]
    public void TheVaultFloorsAndTheCollapsedGatesTakeTheLoadersNames()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.Load(install);
        var entries = ArtSourceMap.ForDatabase(database, Dk2ArtCatalogue.Load(install)).ToDictionary(e => e.Reference.Key);
        string? Name(DK2.Assets.AssetRef key)
        {
            return entries[key.Key].Source?.Name;
        }

        string vault = database.TerrainById(DK2.Assets.AssetCatalogue.ManaVaultTerrainId).Name;
        Assert.Equal("MANA_VAULT", Name(DK2.Assets.AssetCatalogue.TerrainPiece(vault, DK2.Assets.AssetCatalogue.TerrainFloor)));
        Assert.Equal("MANA_VAULT_CLAIMED", Name(DK2.Assets.AssetCatalogue.TerrainPiece(vault, DK2.Assets.AssetCatalogue.TerrainClaimedFloor)));
        string two = database.Room(RoomTypeId.HeroGate2By2).Name, three = database.Room(RoomTypeId.HeroGate3By1).Name;
        Assert.Equal("Hero_GateDestroyed3", Name(DK2.Assets.AssetCatalogue.DestroyedGatePiece(two, 3)));
        Assert.Equal("3Tile_Hero_Gate6_DESTROYED", Name(DK2.Assets.AssetCatalogue.DestroyedGatePiece(three, 6)));
    }

    [InstallFact]
    public void MealsResolveToArtThirteenOrItsIdleFallback()
    {
        string install = Dk2InstallGate.Path;
        var art = Dk2ArtCatalogue.Load(install);
        GameDatabase database = GameDatabaseLoader.Load(install);
        foreach (CreatureDef creature in database.Creatures.Values)
        {
            ArtEntry entry = ArtSourceMap.ForDatabase(database, art).Single(e =>
                e.Reference.Key == DK2.Assets.AssetRef.ForCreature(creature.Name,
                    DK2.Assets.AssetKind.Animation, "eating").Key);
            IReadOnlyList<Dk2ArtResource> resources = art.Creatures[creature.CreatureId];
            Dk2ArtResource expected = resources[12].Type != 0 ? resources[12] : resources[7];
            if (expected.IsEmpty)
            {
                Assert.False(entry.HasSource);
            }
            else
            {
                Assert.Equal(expected, entry.Source);
            }
        }
    }

    /// <summary>A KMF clip's rate and frame count are its descriptor's words at <c>+0x48</c> and
    /// <c>+0x44</c>, the same fields the
    /// gameplay reader takes for the knockdown clock (catalogue index 23 is slot 24, Q442).</summary>
    [InstallFact]
    public void AnAnimationResourceCarriesItsDescriptorsRate()
    {
        string install = Dk2InstallGate.Path;
        var art = Dk2ArtCatalogue.Load(install);
        GameDatabase database = GameDatabaseLoader.Load(install);

        Dk2ArtResource knockdown = art.Creatures[1][23];
        Assert.Equal(6, knockdown.Type);
        Assert.True(knockdown.FramesPerSecond > 0);
        Assert.Equal(database.Creatures[1].KnockdownAnimation.FramesPerSecond, knockdown.FramesPerSecond);
        Assert.Equal(database.Creatures[1].KnockdownAnimation.FrameCount, knockdown.FrameCount);
        Assert.Equal(database.Creatures[1].KnockdownAnimation.Flags, knockdown.AnimationFlags);
        Assert.Equal(database.Creatures[1].KnockdownAnimation.StartSegmentFrames, knockdown.StartSegmentFrames);
        Assert.Equal(database.Creatures[1].KnockdownAnimation.EndSegmentFrames, knockdown.EndSegmentFrames);
    }

    [InstallFact]
    public void HeldItemIconsAreTheCreaturesIcon1ResourceAndTheObjectsGuiIconResource()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var art = Dk2ArtCatalogue.Load(Dk2InstallGate.Path);
        CreatureDef imp = database.Creatures.Values.Single(c => c.Name == "Imp");
        // Creatures.kwd file +0xC44, the compact definition's +0x510 that 0x0040D450 draws.
        Assert.Equal(@"gui\creatures\evil\imp", art.CreatureIcons[imp.CreatureId].Name);
        Assert.Equal(database.Creatures.Count, art.CreatureIcons.Count);
        // Objects.kwd file +0x74 is art 1 of the object list (art 0 is the mesh at +0x20).
        ObjectDef gold = database.Objects.Values.Single(o => o.Name == "Gold");
        ObjectDef flag = database.Objects.Values.Single(o => o.Name == "Call To Arms");
        Assert.Equal(@"gui\rooms\Treasury", art.Objects[gold.ObjectId][1].Name);
        Assert.Equal(@"gui\spells\call_to_arms", art.Objects[flag.ObjectId][1].Name);
    }
}
