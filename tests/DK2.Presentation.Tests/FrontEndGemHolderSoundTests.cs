// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The Hero Gate room's gem holder sound (<c>0x004DF7F0</c>): group <c>0x2EA</c> in the category at the holder object's
/// definition <c>+0x10E</c>, at its position, with a voice that stays bound (the group is a stream).</summary>
public sealed class FrontEndGemHolderSoundTests
{
    [InstallFact]
    public void TheHolderAsksGroup0x2EAInItsObjectsCategoryAtItsPositionWithAStaticVoice()
    {
        (GameDatabase database, WorldState world) = Load();
        IReadOnlyList<FrontEndProp> scenery = FrontEndScenery.Create(world, database, new CampaignProfile(), new SimRandom(1));
        FrontEndProp holder = Assert.Single(scenery, p => p.View.ObjectTypeId == FrontEndGemHolderSound.HolderObjectType);

        SoundRequest request = FrontEndGemHolderSound.Create(scenery, database)!.Value;

        Assert.Equal(database.ObjectById(131)!.SoundCategory.ToLowerInvariant(), request.Category.Name);
        Assert.NotEqual("", request.Category.Name);
        Assert.Equal(0x2EAu, request.Id.Value);
        Assert.Equal(new Vector3(holder.View.PosX / 4096f, holder.View.Height / 4096f, -holder.View.PosY / 4096f), request.World);
        Assert.Equal(FrontEndGemHolderSound.Voice, request.Voice);
        Assert.NotEqual(SoundVoiceId.None, request.Voice);
        Assert.Equal(0u, request.Voice.Value & 0x80000000u);   // not a world thing's voice, so the locator leaves it alone
        Assert.NotEqual(FrontEndAtmosphere.Voice, request.Voice);
        Assert.False(request.Stop);
    }

    [InstallFact]
    public void ASceneryWithoutTheHolderAsksNothing()
    {
        (GameDatabase database, _) = Load();
        Assert.Null(FrontEndGemHolderSound.Create([], database));
    }

    /// <summary>The shipped group is a stream (flags 0x04 and 0x02), so the voice is what keeps it going.</summary>
    [InstallFact]
    public void TheHoldersShippedGroupIsAStreamInItsCategory()
    {
        (GameDatabase database, _) = Load();
        string category = database.ObjectById(131)!.SoundCategory.ToLowerInvariant();
        string path = Path.Combine(Dk2InstallGate.Path, "Data", "Sound", "Sfx", "Global", category + "SFX.map");
        SoundGroup group = SfxMap.Read(File.ReadAllBytes(path)).Groups.Single(g => g.Id.Value == 0x2EA);
        Assert.Equal(SoundPlayerKind.Stream, SoundPlayers.KindOf(SoundPlayers.FlagsOf(group)));
    }

    private static (GameDatabase, WorldState) Load()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(install, "FrontEnd3DLevel");
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(install, "FrontEnd3DLevel")!;
        return (database, WorldState.FromMap(database, map, new byte[] { 1, 2, 3 }, fogOfWarEnabled: false));
    }
}
