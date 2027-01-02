// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>The engine-free sound player (<see cref="ClassicSoundMixer"/>, moved from Unity's ClassicSoundPlayer): where and how loud
/// a request plays on the engine's sources (DK2's distance mapping, qmixer-distance.md), voice retention by priority, the stop
/// command, loops that end with their thing, the speech duck (<c>0x00568490</c>), the source pool and the streams.</summary>
public sealed class ClassicSoundMixerTests
{
    private static readonly SoundCategory Effects = new SoundCategory("effects");
    private static readonly SoundCategory Speech = new SoundCategory("speech_test");
    private static readonly SoundCategory Raw = new SoundCategory("mask_none");
    private static readonly SoundCategory VoiceTest = new SoundCategory("options_speech");
    private static readonly SoundCategory MusicTest = new SoundCategory("options_music");
    private const uint Placed = 0x100, HeadRelative = 0x101, Looping = 0x102, Low = 0x103, Deferred = 0x104, Parameterized = 0x105;

    private static FakeAssets Assets()
    {
        return new FakeAssets()
        .With(Effects, SoundMapBytes.Maps("Global\\Effects",
            new SoundMapBytes.Group(Placed, 5, 0, new SoundMapBytes.Item(20f, [(1, 1, 0)])),
            new SoundMapBytes.Group(HeadRelative, 5, 0x200, new SoundMapBytes.Item(20f, [(2, 1, 0)])),
            new SoundMapBytes.Group(Looping, 5, 0x08, new SoundMapBytes.Item(20f, [(3, 1, 0)])),
            new SoundMapBytes.Group(Low, 1, 0, new SoundMapBytes.Item(20f, [(4, 1, 0)])),
            new SoundMapBytes.Group(Deferred, 5, 0x201, new SoundMapBytes.Item(20f, [(2, 1, 0)])),
            new SoundMapBytes.Group(Parameterized, 5, 0x206, new SoundMapBytes.Item(20f, [(2, 1, 0)], Parameter: AnchoredVolume.ParameterId))))
        .With(Speech, SoundMapBytes.Maps("Speech\\Test", new SoundMapBytes.Group(1, 1, 0, new SoundMapBytes.Item(2f, [(1, 1, 0)]))))
        .With(Raw, SoundMapBytes.Maps("Global\\Raw", 0x00, new SoundMapBytes.Group(HeadRelative, 5, 0x200, new SoundMapBytes.Item(20f, [(1, 1, 0)]))))
        .With(VoiceTest, SoundMapBytes.Maps("Global\\Voice", 0x05, new SoundMapBytes.Group(HeadRelative, 5, 0x200, new SoundMapBytes.Item(20f, [(1, 1, 0)]))))
        .With(MusicTest, SoundMapBytes.Maps("Global\\Music", 0x03, new SoundMapBytes.Group(HeadRelative, 5, 0x200, new SoundMapBytes.Item(20f, [(1, 1, 0)]))));
    }

    /// <summary>An event's mask picks the volumes a voice multiplies and the switches that refuse it: 0x09 master and effects,
    /// 0x05 master and voice, 0x03 master and music, 0 none (<c>0x006196E0</c>, <c>0x0060ECE0</c>; OpenKeeper #1490, #1491).
    /// The product is a HYPOTHESIS: the link from the event's mask byte to the voice's multiply, and from the volume setter's
    /// array to the one the voice reads, is unread.</summary>
    [Theory]
    [InlineData("effects", 0.5f * 0.4f)]
    [InlineData("options_speech", 0.5f * 0.8f)]
    [InlineData("options_music", 0.5f * 0.6f)]
    [InlineData("mask_none", 1f)]
    public async Task TheEventsMaskPicksTheVolumesAVoiceMultiplies_AsTheUnprovenProductReadsIt(string category, float expected)
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.SetVolumes(master: 50, speech: 80, music: 60, effects: 40, speechOn: true, musicOn: true, effectsOn: true);
        mixer.Play(new SoundRequest(new SoundCategory(category), new SoundId(HeadRelative)));
        Assert.Equal(expected, Assert.Single(output.Effects).Volume, 5);
    }

    /// <summary>The Effects switch refuses every request first (<c>0x00567810</c>, <c>0x005678F0</c>, <c>0x00567730</c> test
    /// the manager's +0x5C), whatever the mask; past it, the music and speech switches refuse only the sounds whose mask names
    /// them (<c>0x0060ECE0</c>).</summary>
    [Theory]
    [InlineData("effects", false, true, true, false)]
    [InlineData("options_speech", true, false, true, false)]
    [InlineData("options_speech", true, true, false, true)]
    [InlineData("options_speech", false, true, true, false)]
    [InlineData("options_music", true, true, false, false)]
    [InlineData("options_music", false, true, true, false)]
    [InlineData("mask_none", true, false, false, true)]
    [InlineData("mask_none", false, true, true, false)]
    public async Task TheEffectsSwitchRefusesEverySound_TheOthersOnlyTheSoundsWhoseMaskNamesThem(string category, bool effectsOn, bool speechOn, bool musicOn, bool plays)
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn, musicOn, effectsOn);
        mixer.Play(new SoundRequest(new SoundCategory(category), new SoundId(HeadRelative)));
        Assert.Equal(plays, output.Effects.Any(e => e.Plays > 0));
    }

    /// <summary>Turning Effects off stops the playing voices whose mask has the effects bit (<c>0x006171B0</c> with flags
    /// 0x41, <c>0x00619660</c>); a mask-0 voice plays on at its level.</summary>
    [Fact]
    public async Task EffectsOffStopsOnlyTheEffectsClassVoicesAlreadyPlaying()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        mixer.Play(new SoundRequest(Raw, new SoundId(HeadRelative)));
        Assert.Equal(2, output.Effects.Count(e => e.IsPlaying));

        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);

        FakeSource raw = Assert.Single(output.Effects, e => e.IsPlaying);
        Assert.Equal(1f, raw.Volume, 5);
    }

    /// <summary>Turning Effects off also releases the terrain-ambience emitters (<c>0x00608800</c> calls <c>0x006099B0</c> before
    /// the class stop), whatever their mask; once Effects is back the ambient pass asks each again from the start.</summary>
    [Fact]
    public async Task EffectsOffReleasesTheTerrainBeds_AndTheNextPassAsksThemAgainOnceItIsBack()
    {
        var water = new SoundCategory("terrain_water");
        FakeAssets assets = Assets().With(water, SoundMapBytes.Maps("Terrain\\Water", 0x00,
            new SoundMapBytes.Group(0x2EA, 5, 0, new SoundMapBytes.Item(20f, [(1, 1, 0)]))));
        var output = new FakeOutput();
        var mixer = new ClassicSoundMixer(output, assets, 0);
        await mixer.Prefetch([water], 1);
        List<AmbienceGrid.Emitter> emitters = [new AmbienceGrid.Emitter("terrain_water", new Vector3(1f, 0f, 1f))];
        mixer.UpdateAmbience(emitters);
        Assert.Equal(1, output.Effects.Count(e => e.IsPlaying));

        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        mixer.UpdateAmbience(emitters);
        Assert.Equal(0, output.Effects.Count(e => e.IsPlaying));

        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        mixer.UpdateAmbience(emitters);
        Assert.Equal(1, output.Effects.Count(e => e.IsPlaying));
        Assert.Equal(2, output.Effects.Sum(e => e.Plays));
    }

    private static async Task<(ClassicSoundMixer Mixer, FakeOutput Output)> Mixer()
    {
        var output = new FakeOutput();
        var mixer = new ClassicSoundMixer(output, Assets(), 0);
        await mixer.Prefetch([Effects, Speech, Raw, VoiceTest, MusicTest], 1);
        return (mixer, output);
    }

    /// <summary>A queued group's sound is never the thing's (0x00608CE9-0x00608CF3): the next request plays beside it, and a
    /// stop on the thing's handle misses it.</summary>
    [Fact]
    public async Task AQueuedSoundBelongsToNoThing()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        var voice = new SoundVoiceId(9);
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred), Voice: voice));
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred), Voice: voice));
        Assert.Equal(2, output.Effects.Count(e => e.IsPlaying));
        mixer.Play(new SoundRequest(Effects, new SoundId(Low), Voice: voice));
        Assert.Equal(3, output.Effects.Count(e => e.IsPlaying));
        mixer.Play(new SoundRequest(SoundCategory.None, default, Voice: voice, Stop: true));
        Assert.Equal(2, output.Effects.Count(e => e.IsPlaying));
    }

    /// <summary>A queued request still meets the sound the thing holds: a lower one is stopped (0x00608CC3), an equal one refuses it.</summary>
    [Fact]
    public async Task AQueuedSoundStopsALowerOneOfItsThingAndIsRefusedByAnEqualOne()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        var voice = new SoundVoiceId(9);
        mixer.Play(new SoundRequest(Effects, new SoundId(Low), Voice: voice));
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred), Voice: voice));
        Assert.Single(output.Effects, e => e.IsPlaying);
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative), Voice: voice));
        Assert.Equal(2, output.Effects.Count(e => e.IsPlaying));
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred), Voice: voice));
        Assert.Equal(2, output.Effects.Count(e => e.IsPlaying));
    }

    /// <summary>The Casino party's music (0x316, volume 0 to 127 by parameter 0x0E): heard by the music setting and the camera's
    /// distance (0x004D6404-0x004D645F), then by its own mask's volumes.</summary>
    [Fact]
    public async Task APartysMusicIsHeardByTheCamerasDistance()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        WorldState world = EmptyWorld();
        mixer.SetVolumes(master: 100, speech: 100, music: 50, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        mixer.ListenerFocus = new Vector3(0f, 0f, 0f);
        mixer.Play(new SoundRequest(Effects, new SoundId(Parameterized), Voice: new SoundVoiceId(9), VolumeAnchor: new Vector3(9f, 0f, 0f)));
        FakeSource music = Assert.Single(output.Effects);
        Assert.Equal(50 / 127f, music.Volume, 5);           // 50 less a fifth is 40, and 127 * 40 / 100 is 50
        mixer.ListenerFocus = new Vector3(9f, 0f, 0f);
        mixer.FollowVoices(world);
        Assert.Equal(63 / 127f, music.Volume, 5);
        mixer.ListenerFocus = new Vector3(60f, 0f, 0f);
        mixer.FollowVoices(world);
        Assert.Equal(0f, music.Volume);
    }

    /// <summary>The Heart's dance music has no distance in it and follows the setting (<c>0x004DA01D</c>-<c>0x004DA03C</c>).</summary>
    [Fact]
    public async Task TheHeartsMusicIsHeardByTheMusicSettingWhereverTheCameraIs()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        WorldState world = EmptyWorld();
        mixer.SetVolumes(master: 100, speech: 100, music: 50, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        mixer.ListenerFocus = new Vector3(60f, 0f, 0f);
        mixer.Play(new SoundRequest(Effects, new SoundId(Parameterized), Voice: new SoundVoiceId(9), AtMusicSetting: true));
        FakeSource music = Assert.Single(output.Effects);
        Assert.Equal(63 / 127f, music.Volume, 5);
        mixer.SetVolumes(master: 100, speech: 100, music: 40, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        mixer.FollowVoices(world);
        Assert.Equal(50 / 127f, music.Volume, 5);
    }

    [Fact]
    public async Task APlacedRequestSoundsAtItsOffsetFromTheListenerAtTheMappingsGain()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.ListenerFocus = new Vector3(10f, 0f, -10f);

        mixer.Play(new SoundRequest(Effects, new SoundId(Placed), new Vector3(13f, 1f, -10f)));

        FakeSource source = Assert.Single(output.Effects);
        Assert.True(source.IsPlaying);
        Assert.False(source.Loop);
        Assert.Equal(new Vector2(3f, 0f), source.Offset);
        // Three tiles are six mixer units: 2 / (2 + 0.5 * (6 - 2)).
        Assert.Equal(.5f, source.Volume, 5);
    }

    [Fact]
    public async Task AHeadRelativeGroupPlaysWithoutAPlaceAtFullVolume()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.ListenerFocus = new Vector3(10f, 0f, -10f);

        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative), new Vector3(30f, 0f, -10f)));

        FakeSource source = Assert.Single(output.Effects);
        Assert.Null(source.Offset);
        Assert.Equal(1f, source.Volume);
    }

    [Fact]
    public async Task ASourcePastTheMappingsMaximumIsSilentAndFollowsTheListener()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.ListenerFocus = new Vector3(0f, 0f, 0f);
        mixer.Play(new SoundRequest(Effects, new SoundId(Placed), new Vector3(20f, 0f, 0f)));
        FakeSource source = Assert.Single(output.Effects);
        Assert.Equal(0f, source.Volume);

        mixer.ListenerFocus = new Vector3(19f, 0f, 0f);
        mixer.FollowVoices(EmptyWorld());

        Assert.Equal(new Vector2(1f, 0f), source.Offset);
        Assert.Equal(1f, source.Volume);
    }

    [Fact]
    public async Task APlayingVoiceKeepsItsSoundAgainstAnEqualOrLowerPriorityAndAStopEndsIt()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        SoundVoiceId voice = WorldSoundDirector.CreatureVoice(42);
        mixer.Play(new SoundRequest(Effects, new SoundId(Placed), null, voice));
        FakeSource source = Assert.Single(output.Effects);

        mixer.Play(new SoundRequest(Effects, new SoundId(Low), null, voice));
        mixer.Play(new SoundRequest(Effects, new SoundId(Placed), null, voice));
        Assert.Equal(1, source.Plays);

        mixer.Play(new SoundRequest(default, default, null, voice, Stop: true));
        Assert.False(source.IsPlaying);
    }

    [Fact]
    public async Task ALoopingVoiceWhoseThingHasLeftTheWorldStops()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.Play(new SoundRequest(Effects, new SoundId(Looping), null, WorldSoundDirector.CreatureVoice(42)));
        FakeSource source = Assert.Single(output.Effects);
        Assert.True(source.Loop);

        mixer.FollowVoices(EmptyWorld());

        Assert.False(source.IsPlaying);
    }

    [Fact]
    public async Task APrefetchedLineStartsOnTheFrameItIsQueued()
    {
        var output = new FakeOutput();
        var mixer = new ClassicSoundMixer(output, Assets(), 0);

        await mixer.PrefetchSpeech(Speech, new SoundId(1));
        mixer.QueueSpeech(Speech, new SoundId(1));
        mixer.UpdateSpeech(5_000);

        Assert.True(output.Speech!.IsPlaying);
    }

    [Fact]
    public void AnUnprefetchedLineWaitsForItsDecode()
    {
        var output = new FakeOutput();
        var assets = new HeldAssets(Assets());
        var mixer = new ClassicSoundMixer(output, assets, 0);

        mixer.QueueSpeech(Speech, new SoundId(1));
        mixer.UpdateSpeech(5_000);
        bool playing = output.Speech!.IsPlaying;
        assets.Release.Set();

        Assert.False(playing);
        Assert.True(mixer.SpeechBusy);
    }

    /// <summary>A sound asked before Effects went off and still decoding is judged by its mask alone when it lands: DK2 started
    /// it at the request, so a mask-0 voice plays on, and the class stop would have cut an effects-class one.</summary>
    [Fact]
    public void ADecodeThatLandsAfterEffectsWentOffStartsOnlyOutsideTheEffectsClass()
    {
        var output = new FakeOutput();
        var assets = new HeldAssets(Assets());
        var mixer = new ClassicSoundMixer(output, assets, 0);
        mixer.PlayDecoded(0);
        mixer.Play(new SoundRequest(Raw, new SoundId(HeadRelative)));
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        assets.Release.Set();
        LandEveryDecode(mixer);

        FakeSource raw = Assert.Single(output.Effects, e => e.IsPlaying);
        Assert.Equal(1f, raw.Volume, 5);
    }

    [Fact]
    public void AnEffectsDecodeIsStoppedWithTheClass_EvenWhenEffectsComeBackBeforeItLands_HypothesisThatDk2StartedItInTheRequest()
    {
        var output = new FakeOutput();
        var assets = new HeldAssets(Assets());
        var mixer = new ClassicSoundMixer(output, assets, 0);
        mixer.PlayDecoded(0);
        mixer.Play(new SoundRequest(Raw, new SoundId(HeadRelative)));
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        assets.Release.Set();
        LandEveryDecode(mixer);

        FakeSource raw = Assert.Single(output.Effects, e => e.IsPlaying);
        Assert.Equal(1f, raw.Volume, 5);
    }

    /// <summary>A group with flag bit 0 is queued for DK2's worker thread (<c>0x0060DA40</c>, <c>0x0060D7C0</c>), which the
    /// class stop misses, so its pending sound is kept and starts once Effects is back.</summary>
    [Fact]
    public void ADeferredGroupsDecodeSurvivesTheClassStop()
    {
        var output = new FakeOutput();
        var assets = new HeldAssets(Assets());
        var mixer = new ClassicSoundMixer(output, assets, 0);
        mixer.PlayDecoded(0);
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred)));
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        assets.Release.Set();
        LandEveryDecode(mixer);

        Assert.Single(output.Effects, e => e.IsPlaying);
    }

    /// <summary>The worker starts a queued sound with no switch test and the switch byte is not part of its volume
    /// (<c>0x0060D7C0</c>, <c>0x0060CDB0</c>, <c>0x006196E0</c>), so one asked for while Effects was on plays at its level
    /// even with Effects off. What is heard is a HYPOTHESIS: the code was read, not run.</summary>
    [Fact]
    public void ADeferredSoundAdmittedBeforeEffectsWentOffStillPlaysAtItsLevel()
    {
        var output = new FakeOutput();
        var assets = new HeldAssets(Assets());
        var mixer = new ClassicSoundMixer(output, assets, 0);
        mixer.PlayDecoded(0);
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred)));
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        assets.Release.Set();
        LandEveryDecode(mixer);

        Assert.Equal(1f, Assert.Single(output.Effects, e => e.IsPlaying).Volume, 5);
    }

    /// <summary>A sound asked for after Effects went off is refused at the request, queued kind or not
    /// (<c>0x00567810</c>).</summary>
    [Fact]
    public void ADeferredSoundAskedForWhileEffectsIsOffIsRefused()
    {
        var output = new FakeOutput();
        var assets = new HeldAssets(Assets());
        var mixer = new ClassicSoundMixer(output, assets, 0);
        mixer.PlayDecoded(0);
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        mixer.Play(new SoundRequest(Effects, new SoundId(Deferred)));
        assets.Release.Set();
        LandEveryDecode(mixer);

        Assert.DoesNotContain(output.Effects, e => e.IsPlaying);
    }

    /// <summary>Runs frames until no sound waits for its clip, so a test sees every decode's outcome.</summary>
    private static void LandEveryDecode(ClassicSoundMixer mixer)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (mixer.DecodingCount > 0 && clock.ElapsedMilliseconds < 5_000)
        {
            Thread.Sleep(10);
            mixer.PlayDecoded(10);
        }

        Assert.Equal(0, mixer.DecodingCount);
    }

    /// <summary>Clips whose decode waits for <see cref="Release"/>, so a test sees the frame before a decode lands.</summary>
    private sealed class HeldAssets : IClassicSoundAssets
    {
        private readonly FakeAssets _inner;

        public HeldAssets(FakeAssets inner)
        {
            _inner = inner;
        }

        public ManualResetEventSlim Release { get; } = new ManualResetEventSlim();
        public SoundMaps Maps(SoundCategory category)
        {
            return _inner.Maps(category);
        }

        public PcmClip? Clip(ResolvedSound reference)
        {
            Release.Wait();
            return _inner.Clip(reference);
        }
    }

    [Fact]
    public async Task WhileALinePlaysEffectsRunAtTwoThirdsOfTheirSetting()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        FakeSource effect = Assert.Single(output.Effects);

        mixer.QueueSpeech(Speech, new SoundId(1), subtitle: true);
        mixer.UpdateSpeech(5_000);

        Assert.True(output.Speech!.IsPlaying);
        Assert.Equal(new SoundRequest(Speech, new SoundId(1), Subtitle: true), mixer.CurrentSpeech);
        Assert.Equal(SpeechDuck.Percent(100) / 100f, effect.Volume, 5);

        output.Speech.End();
        mixer.UpdateSpeech(5_100);
        Assert.Null(mixer.CurrentSpeech);
        Assert.Equal(1f, effect.Volume);
    }

    [Fact]
    public async Task ThePoolGrowsToItsCapThenTakesOverTheFirstSource()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        for (int i = 0; i < ClassicSoundMixer.MaxEffectSources + 1; i++)
        {
            mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        }

        Assert.Equal(ClassicSoundMixer.MaxEffectSources, output.Effects.Count);
        Assert.Equal(2, output.Effects[0].Plays);
    }

    [Fact]
    public async Task TheSwitchesSilenceTheirSources()
    {
        (ClassicSoundMixer mixer, FakeOutput output) = await Mixer();
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        mixer.SetVolumes(master: 50, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: true);
        Assert.Equal(.5f, output.Effects[0].Volume);

        mixer.SetVolumes(master: 50, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: true, effectsOn: false);
        Assert.Equal(0f, output.Effects[0].Volume);
        mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
        Assert.Equal(1, output.Effects[0].Plays);
    }

    [Fact]
    public async Task AKnownClipPlaysWithoutAllocating()
    {
        (ClassicSoundMixer mixer, FakeOutput _) = await Mixer();
        WorldState world = EmptyWorld();
        var requests = new SoundRequests();
        mixer.ListenerFocus = Vector3.Zero;
        for (int i = 0; i < 40; i++)
        {
            requests.Add(new SoundRequest(Effects, new SoundId(Placed), new Vector3(i % 5, 0, 0)));
        }

        mixer.Play(requests);
        mixer.FollowVoices(world);
        mixer.UpdateSpeech(0);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 1; frame <= 50; frame++)
        {
            mixer.PlayDecoded(frame * 33);
            mixer.UpdateSpeech(frame * 33);
            mixer.Play(new SoundRequest(Effects, new SoundId(Placed), new Vector3(frame % 7, 0, 0)));
            mixer.Play(new SoundRequest(Effects, new SoundId(HeadRelative)));
            mixer.FollowVoices(world);
            mixer.UpdateThrottle(frame * 33);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public async Task TheMusicStreamQueuesItsFirstSegmentOnceItIsDecoded()
    {
        var output = new FakeOutput();
        FakeAssets assets = Assets().With(SoundCategory.Music, SoundMapBytes.Maps("Music\\Test",
            new SoundMapBytes.Group(343, 1, 0,
                new SoundMapBytes.Item(2f, [], [(2, 0, 127)]),
                new SoundMapBytes.Item(2f, [(1, 1, 0)], [(2, 0, 127)], Volume: 50))));
        var mixer = new ClassicSoundMixer(output, assets, 0);
        await mixer.Prefetch([SoundCategory.Music], 1);

        mixer.StartMusic(1);
        mixer.UpdateMusic(new MusicFrame(0, 0));

        FakeStream music = Assert.Single(output.Streams, s => s.Role == SoundStreamRole.Music);
        Assert.Equal(FakeAssets.ClipFrames, music.Samples.RemainingFrames);
        Assert.Equal(1f, music.Volume);
    }

    private static WorldState EmptyWorld()
    {
        var terrain = new TerrainDef()
        {
            Name = "test", TerrainId = 2, Flags = TerrainFlags.Solid, StartingHealth = 1, MaxHealth = 1, GoldValue = 0,
            ManaGain = 0, MaxManaGain = 0, Damage = 0, MaxHealthTypeTerrainId = 2, DestroyedTypeTerrainId = 2,
            Depth = new Fp32(0), NameStringId = 0, TooltipStringId = 0,
        };
        var variables = new GlobalVariables();
        foreach (VariableTypeId id in Enum.GetValues<VariableTypeId>())
        {
            variables.Misc[id] = new MiscVariable(id, 0, 0, 0);
        }

        var database = new GameDatabase([terrain], [], [], variables);
        var map = new LevelMap(4, 4, [.. Enumerable.Repeat(new MapTile(2, PlayerIds.Unowned, 0, 0), 16)]);
        return WorldState.FromMap(database, map, [PlayerIds.Good, PlayerIds.FirstKeeper]);
    }

    internal sealed class FakeAssets : IClassicSoundAssets
    {
        public const int ClipFrames = 64;
        private readonly Dictionary<SoundCategory, SoundMaps> _maps = new Dictionary<SoundCategory, SoundMaps>();

        public FakeAssets With(SoundCategory category, SoundMaps maps)
        {
            _maps[category] = maps;
            return this;
        }

        public SoundMaps Maps(SoundCategory category)
        {
            return _maps.TryGetValue(category, out SoundMaps? maps) ? maps : new SoundMaps(BankMap.Empty, SfxMap.Empty);
        }

        public PcmClip? Clip(ResolvedSound reference)
        {
            return new PcmClip(22050, 2, new short[ClipFrames * 2]);
        }
    }

    internal sealed class FakeOutput : ISoundOutput
    {
        public List<FakeSource> Effects { get; } = new List<FakeSource>();
        public FakeSource? Speech { get; private set; }
        public List<FakeStream> Streams { get; } = new List<FakeStream>();

        public ISoundSource CreateSource(SoundSourceRole role)
        {
            var source = new FakeSource();
            if (role == SoundSourceRole.Speech)
            {
                Speech = source;
            }
            else
            {
                Effects.Add(source);
            }

            return source;
        }

        public ISoundStream CreateStream(SoundStreamRole role, PcmAudioQueue samples)
        {
            var stream = new FakeStream(role, samples);
            Streams.Add(stream);
            return stream;
        }

        public void Warn(string message)
        {
            throw new InvalidOperationException(message);
        }
    }

    internal sealed class FakeSource : ISoundSource
    {
        public bool IsPlaying { get; private set; }
        public bool Loop { get; private set; }
        public int Plays { get; private set; }
        public float Volume { get; private set; } = float.NaN;
        public float Pitch { get; private set; } = 1f;
        public Vector2? Offset { get; private set; }

        public void Play(PcmClip clip, bool loop)
        {
            IsPlaying = true;
            Loop = loop;
            Plays++;
        }

        public void End()
        {
            IsPlaying = false;
        }

        public void Stop()
        {
            IsPlaying = false;
        }

        public void SetVolume(float volume)
        {
            Volume = volume;
        }

        public void SetPitch(float ratio)
        {
            Pitch = ratio;
        }

        public void Place(Vector2? offset)
        {
            Offset = offset;
        }
    }

    internal sealed class FakeStream : ISoundStream
    {
        public FakeStream(SoundStreamRole role, PcmAudioQueue samples)
        {
            Role = role;
            Samples = samples;
            Volume = float.NaN;
        }

        public SoundStreamRole Role { get; }
        public PcmAudioQueue Samples { get; }
        public float Volume { get; private set; }
        public void SetVolume(float volume)
        {
            Volume = volume;
        }

        public void Dispose() { }
    }
}
