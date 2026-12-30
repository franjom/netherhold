// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Campaign;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.TestSupport;

namespace DK2.Assets.Tests;

public class ClassicSoundAssetsTests
{
    [InstallFact]
    public void TheProviderReadsInstalledMapsAndRetainsDecodedClips()
    {
        IClassicSoundAssets assets = new InstallClassicSoundAssets(Dk2InstallGate.Path);
        Assert.Equal(4, assets.Maps(SoundCategory.FrontEnd).Effects.Groups.Count);
        var reference = new ResolvedSound(@"Global\FrontEnd", new SoundEntryId(0));
        PcmClip? clip = assets.Clip(reference);
        Assert.NotNull(clip);
        Assert.Equal(26112, clip.Samples.Length);
        Assert.Same(clip, assets.Clip(reference));
    }

    [InstallFact]
    public void EveryBriefingAndResultLineIsInTheMentorsBank()
    {
        IClassicSoundAssets assets = new InstallClassicSoundAssets(Dk2InstallGate.Path);
        SoundMaps mentor = assets.Maps(SoundCategory.Mentor);
        var resolver = new SoundResolver(mentor.Banks, mentor.Effects);
        foreach (int slot in Enumerable.Range(1, 24))
        {
            CampaignBriefing briefing = CampaignBriefingLoader.Load(Dk2InstallGate.Path, new CampaignSlot(slot));
            foreach (ushort line in new[] { briefing.SpeechId, briefing.WonSpeechId, briefing.LostSpeechId })
            {
                ResolvedSound? sound = resolver.Resolve(new SoundId(line), new SoundRand(1));
                Assert.True(sound is not null, $"slot {slot}: line {line}");
                Assert.True(assets.Clip(sound.Value) is { Samples.Length: > 22050 }, $"slot {slot}: line {line}");
            }
        }
    }

    // A level's categories decode on workers while it loads; afterwards a clip is ready without a decode.
    [InstallFact]
    public async Task APrefetchedCategoryIsReadyWithoutADecode()
    {
        var decoder = new SoundClipDecoder(new InstallClassicSoundAssets(Dk2InstallGate.Path));
        await decoder.Prefetch(new[] { SoundCategory.FrontEnd }, 2).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(decoder.TryGet(new ResolvedSound(@"Global\FrontEnd", new SoundEntryId(0)), out PcmClip? clip));
        Assert.Equal(26112, clip!.Samples.Length);
        Assert.False(decoder.TryTakeFailure(out _));
    }

    // Object 29 Training Target names OBJECT_TRAINING_TARGET, which the install does not ship; its requests
    // resolve to nothing instead of throwing on every request.
    [InstallFact]
    public void ACategoryTheInstallDoesNotShipHasEmptyMaps()
    {
        IClassicSoundAssets assets = new InstallClassicSoundAssets(Dk2InstallGate.Path);
        SoundMaps maps = assets.Maps(new SoundCategory("object_training_target"));
        Assert.Empty(maps.Banks.Archives);
        Assert.Empty(maps.Effects.Groups);
    }

    // The Electric Chair's pulse asks 0xFB in the chair's category and 0x156 in the victim's (0x00499634, 0x0049965D):
    // the install has both groups for a Wizard, so the requests are not dropped for want of a sample.
    [InstallFact]
    public void TheElectricChairAndAWizardShipTheirPulseSounds()
    {
        DK2.Data.Model.GameDatabase database = DK2.Data.GameDatabaseLoader.Load(Dk2InstallGate.Path);
        IClassicSoundAssets assets = new InstallClassicSoundAssets(Dk2InstallGate.Path);
        var names = new SoundCategoryNames();
        string chair = database.ObjectById(DK2.Simulation.TortureRules.ElectricChairObjectId)!.SoundCategory;
        string wizard = database.Creatures.Values.Single(c => c.Name == "Wizard").SoundCategory;
        Assert.Contains(assets.Maps(names.Of(chair)).Effects.Groups,
            g => g.Id == new SoundId((uint)DK2.Simulation.ThingSoundEvent.TortureDevice) && g.Items.Count > 0);
        Assert.Contains(assets.Maps(names.Of(wizard)).Effects.Groups,
            g => g.Id == new SoundId((uint)DK2.Simulation.ThingSoundEvent.TortureChairPain) && g.Items.Count > 0);
    }

    [Fact]
    public void ArchiveAndCategoryNamesCannotEscapeTheInstall()
    {
        var assets = new InstallClassicSoundAssets(".");
        Assert.Throws<ArgumentException>(() => assets.Maps(new SoundCategory("../outside")));
        Assert.Throws<ArgumentException>(() => assets.Clip(new ResolvedSound("../outside", new SoundEntryId(0))));
    }
}
