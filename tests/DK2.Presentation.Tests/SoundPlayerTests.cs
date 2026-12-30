// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Media;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>DK2's six sound players (<c>SoundService_CreatePlayer</c> <c>0x0060DA70</c>), the weighted item pick, the per-voice
/// volume, pitch and delay draws and the QMixer volume and rate (<see cref="SoundPlayers"/>), and the mixer that runs them.</summary>
public sealed class SoundPlayerTests
{
    [Theory]
    [InlineData(0x0000, SoundPlayerKind.Ordinary)]
    [InlineData(0x0221, SoundPlayerKind.Ordinary)]
    [InlineData(0x0012, SoundPlayerKind.Ordinary)]
    [InlineData(0x0008, SoundPlayerKind.Ordinary)]
    [InlineData(0x0004, SoundPlayerKind.Chain)]
    [InlineData(0x0204, SoundPlayerKind.Chain)]
    [InlineData(0x0604, SoundPlayerKind.LinkedChain)]
    [InlineData(0x0006, SoundPlayerKind.Stream)]
    [InlineData(0x0206, SoundPlayerKind.Stream)]
    [InlineData(0x0406, SoundPlayerKind.LinkedStream)]
    [InlineData(0x0016, SoundPlayerKind.Sequence)]
    [InlineData(0x021E, SoundPlayerKind.Sequence)]
    public void TheFactoryTestsFlag4FirstThen10Then2And400(ushort flags, SoundPlayerKind kind)
    {
        Assert.Equal(kind, SoundPlayers.KindOf(flags));
    }

    // The shipped groups the investigation named: the Tremor a sequence, the boulder's roll and the fairy streams, the firefly a
    // linked stream, the speech test a linked chain, the atmospheres and room beds chains; no item is louder than 127.
    [InstallTheory]
    [InlineData("keeper_spell_tremor", 0xFBu, SoundPlayerKind.Sequence, 3)]
    [InlineData("trap_boulder", 0x14Fu, SoundPlayerKind.Stream, 3)]
    [InlineData("creature_fairy", 0x152u, SoundPlayerKind.Stream, 4)]
    [InlineData("creature_firefly", 0x152u, SoundPlayerKind.LinkedStream, 6)]
    [InlineData("options_speech", 0x345u, SoundPlayerKind.LinkedChain, -1)]
    [InlineData("one_shot_atmos", 0x2EAu, SoundPlayerKind.Chain, -1)]
    [InlineData("room_prison", 0x2EAu, SoundPlayerKind.Chain, 3)]
    public void TheShippedGroupsGetTheirPlayers(string category, uint id, SoundPlayerKind kind, int items)
    {
        string root = Path.Combine(Dk2InstallGate.Path, "Data", "Sound", "Sfx", "Global");
        var map = SfxMap.Read(File.ReadAllBytes(Path.Combine(root, category + "SFX.map")));
        SoundGroup group = map.Groups.First(g => g.Id.Value == id);
        Assert.Equal(kind, SoundPlayers.KindOf(SoundPlayers.FlagsOf(group)));
        if (items >= 0)
        {
            Assert.Equal(items, group.Items.Count);
        }

        Assert.All(group.Items, item => Assert.True(item.Unknown0x08[4] <= 127 && item.Unknown0x08[5] <= 127));
    }

    private static SoundItem Item(ushort threshold = 0xFFFF, byte volumeMin = 127, byte volumeMax = 127, byte gate = 0)
    {
        byte[] bytes = new byte[34];
        bytes[0x0C - 8] = volumeMin;
        bytes[0x0D - 8] = volumeMax;
        bytes[0x18 - 8] = gate;
        BitConverter.GetBytes(threshold).CopyTo(bytes, 0x1E - 8);
        return new SoundItem([new SoundSample(1, new SoundArchiveId(1), 0, 100)], [], bytes);
    }

    private static SoundGroup Group(params SoundItem[] items)
    {
        return new SoundGroup(new SoundId(1), items, new byte[12]);
    }

    // 0x0060D060: the first item whose cumulative threshold is at least the 16-bit draw; none, the first item; one item, no draw.
    [Theory]
    [InlineData(1u)]
    [InlineData(7u)]
    [InlineData(123456u)]
    public void TheItemPickTakesTheFirstThresholdAtOrAboveTheDraw(uint seed)
    {
        SoundItem a = Item(21845), b = Item(43690), c = Item(65535);
        uint draw = new SoundRand(seed).Next() >> 16;
        SoundItem expected = draw <= 21845 ? a : draw <= 43690 ? b : c;
        Assert.Same(expected, SoundPlayers.PickItem(Group(a, b, c), new SoundRand(seed)));

        SoundItem low = Item(0), lower = Item(0);
        Assert.Same(low, SoundPlayers.PickItem(Group(low, lower), new SoundRand(seed)));   // the first, whether matched or fallen back to

        var random = new SoundRand(seed);
        Assert.Same(a, SoundPlayers.PickItem(Group(a), random));
        Assert.Equal(new SoundRand(seed).Next(), random.Next());   // one item draws nothing
    }

    // 0x0060CAA0: reversed endpoints swap; equal ones draw nothing; gate bit 0x01 takes the parameter.
    [Fact]
    public void TheVolumeDrawSwapsEqualsAndGates()
    {
        var random = new SoundRand(9);
        Assert.Equal(90, SoundPlayers.PickVolume(Item(volumeMin: 90, volumeMax: 90), random));
        Assert.Equal(new SoundRand(9).Next(), random.Next());

        uint next = new SoundRand(3).Next();
        Assert.Equal(40 + (int)(next % 60), SoundPlayers.PickVolume(Item(volumeMin: 100, volumeMax: 40), new SoundRand(3)));
        Assert.Equal(40, SoundPlayers.PickVolume(Item(volumeMin: 40, volumeMax: 100, gate: 0x01), new SoundRand(3)));
        Assert.Equal(55, SoundPlayers.PickVolume(Item(volumeMin: 40, volumeMax: 100, gate: 0x01), new SoundRand(3), new SoundParameters(25, 99)));
    }

    // 0x0061AEC0 and table 0x006C7038: linear in v / 127; 128 and above refused.
    [Fact]
    public void TheVolumeIsLinearToOneTwentySeventhsAndRefusesOneTwentyEightAndAbove()
    {
        Assert.Equal(1f, SoundPlayers.Gain(127));
        Assert.Equal(100 / 127f, SoundPlayers.Gain(100));
        Assert.Equal(0f, SoundPlayers.Gain(0));
        Assert.Null(SoundPlayers.Gain(128));
        Assert.Null(SoundPlayers.Gain(-1));
    }

    // 0x0061AD10 with 0x006C7138 and 0x006C7738: 2^((n + sign n) / 96).
    [Fact]
    public void ThePitchRatioIsNinetySixStepsAnOctaveWithTheTablesStepAtOne()
    {
        Assert.Equal(1f, SoundPlayers.Rate(0));
        Assert.Equal((float)Math.Pow(2, 2 / 96d), SoundPlayers.Rate(1));
        Assert.Equal((float)Math.Pow(2, -2 / 96d), SoundPlayers.Rate(-1));
        Assert.Equal(2f, SoundPlayers.Rate(95), 5);
    }

    private static readonly SoundCategory Fx = new SoundCategory("players");
    private const uint Sequence = 0x200, Stream = 0x201, Chain = 0x202, LastNode = 0x203, Quiet = 0x204, Pitched = 0x205,
        Linked = 0x206, Wrapping = 0x207, LinkedNodes = 0x208;
    private static readonly SoundVoiceId Voice = new SoundVoiceId(77);

    private static async Task<(ClassicSoundMixer Mixer, ClassicSoundMixerTests.FakeOutput Output, List<int> Started)> Mixer()
    {
        ClassicSoundMixerTests.FakeAssets assets = new ClassicSoundMixerTests.FakeAssets().With(Fx, SoundMapBytes.Maps("Global\\Players",
            new SoundMapBytes.Group(Sequence, 5, 0x16,
                new SoundMapBytes.Item(20f, [(1, 1, 0)]), new SoundMapBytes.Item(20f, [(2, 1, 0)]), new SoundMapBytes.Item(20f, [(3, 1, 0)])),
            new SoundMapBytes.Group(Stream, 5, 0x06,
                new SoundMapBytes.Item(20f, [(4, 1, 0)], Threshold: 0x7FFF), new SoundMapBytes.Item(20f, [(5, 1, 0)])),
            new SoundMapBytes.Group(Chain, 5, 0x04, new SoundMapBytes.Item(20f, [(6, 1, 0)], DelayMinimum: 1000, DelayMaximum: 1000)),
            new SoundMapBytes.Group(LastNode, 5, 0x04, new SoundMapBytes.Item(20f, [(7, 1, 0)])),
            new SoundMapBytes.Group(Quiet, 5, 0, new SoundMapBytes.Item(20f, [(8, 1, 0)], Volume: 100)),
            new SoundMapBytes.Group(Pitched, 5, 0, new SoundMapBytes.Item(20f, [(9, 1, 0)], PitchMinimum: 12, PitchMaximum: 12)),
            new SoundMapBytes.Group(Linked, 5, 0x406,
                new SoundMapBytes.Item(20f, [(10, 1, 0)], [(2, 0, 100)]), new SoundMapBytes.Item(20f, [(11, 1, 0)], [(3, 0, 100)]),
                new SoundMapBytes.Item(20f, [(12, 1, 0)])),
            new SoundMapBytes.Group(Wrapping, 5, 0x1C, new SoundMapBytes.Item(20f, [(13, 1, 0)]), new SoundMapBytes.Item(20f, [(14, 1, 0)])),
            new SoundMapBytes.Group(LinkedNodes, 5, 0x604,
                new SoundMapBytes.Item(20f, [(15, 1, 0)], [(2, 0, 100)], DelayMinimum: 1000, DelayMaximum: 1000),
                new SoundMapBytes.Item(20f, [(16, 1, 0)], DelayMinimum: 1000, DelayMaximum: 1000))));
        var output = new ClassicSoundMixerTests.FakeOutput();
        var mixer = new ClassicSoundMixer(output, assets, 0);
        await mixer.Prefetch([Fx], 1);
        var started = new List<int>();
        mixer.Started += (_, sound) => started.Add(sound.Entry.Value);
        return (mixer, output, started);
    }

    // E (0x00616630, 0x00616680): the items in stored order, each started when the last ends, then the end.
    [Fact]
    public async Task ASequencePlaysItsItemsInStoredOrderThenStops()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, List<int> started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Sequence)));
        ClassicSoundMixerTests.FakeSource source = Assert.Single(output.Effects);
        for (int frame = 1; frame <= 5; frame++)
        {
            source.End();
            mixer.PlayDecoded(frame * 33);
        }

        Assert.Equal([0, 1, 2], started);
        Assert.False(source.IsPlaying);
    }

    // C (0x006162F0, 0x00616160): a weighted item again at each clip's end on the same source, until the voice is stopped; a
    // voiceless stream has nothing to stop it by and plays its first clip only.
    [Fact]
    public async Task AStreamRepicksAtEachClipEndUntilItsVoiceIsStopped()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, List<int> started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Stream), Voice: Voice));
        ClassicSoundMixerTests.FakeSource source = Assert.Single(output.Effects);
        for (int frame = 1; frame <= 6; frame++)
        {
            source.End();
            mixer.PlayDecoded(frame * 33);
        }

        Assert.Equal(7, started.Count);
        Assert.All(started, entry => Assert.Contains(entry, new[] { 3, 4 }));
        Assert.Equal(7, source.Plays);

        mixer.Play(new SoundRequest(SoundCategory.None, default, Voice: Voice, Stop: true));
        Assert.False(source.IsPlaying);
        mixer.PlayDecoded(1000);
        Assert.Equal(7, started.Count);

        (mixer, output, started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Stream)));
        Assert.Single(output.Effects).End();
        mixer.PlayDecoded(33);
        Assert.Single(started);
    }

    // A (0x00615EE0, 0x00615D60): the next node 250 ms plus the delay after the last starts, on another source while the first
    // still plays. At that moment the first node is unlinked without stopping its voice (0x0060D3D0), so a later stop
    // (0x006159E0, 0x0060D2A0) silences only the linked node and the first clip plays out. A zero delay ends the chain.
    [Fact]
    public async Task AChainStartsItsNextNodeTwoHundredFiftyMillisecondsPlusTheDelayLaterAndOverlaps()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, List<int> started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Chain), Voice: Voice));
        mixer.PlayDecoded(1249);
        Assert.Single(started);
        mixer.PlayDecoded(1250);
        Assert.Equal(2, started.Count);
        Assert.Equal(2, output.Effects.Count);
        Assert.All(output.Effects, source => Assert.True(source.IsPlaying));

        mixer.Play(new SoundRequest(SoundCategory.None, default, Voice: Voice, Stop: true));
        Assert.True(output.Effects[0].IsPlaying);
        Assert.False(output.Effects[1].IsPlaying);
        mixer.PlayDecoded(5000);
        Assert.Equal(2, started.Count);

        // Before its time is up the first node is still linked, and the stop silences it.
        (mixer, output, started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Chain), Voice: Voice));
        mixer.PlayDecoded(100);
        mixer.Play(new SoundRequest(SoundCategory.None, default, Voice: Voice, Stop: true));
        Assert.False(Assert.Single(output.Effects).IsPlaying);

        (mixer, output, started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(LastNode), Voice: Voice));
        Assert.Single(output.Effects).End();
        mixer.PlayDecoded(10_000);
        Assert.Single(started);
    }

    /// <summary>Each node has its parent's mask (0x00615AA3, 0x0060D317): the sliders and the Effects switch reach it.</summary>
    [Fact]
    public async Task AChainsNextNodeKeepsTheEventsMask()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, _) = await Mixer();
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 40, speechOn: true, musicOn: true, effectsOn: true);
        mixer.Play(new SoundRequest(Fx, new SoundId(Chain), Voice: Voice));
        mixer.PlayDecoded(1250);
        Assert.Equal([.4f, .4f], output.Effects.Select(e => e.Volume));
        mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 40, speechOn: true, musicOn: true, effectsOn: false);
        Assert.DoesNotContain(output.Effects, e => e.IsPlaying);
    }

    [Fact]
    public async Task WithEverySourceBusyAOneClipSoundGivesWayAndNotTheChain()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, _) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Chain), Voice: Voice));
        for (int i = 0; i < ClassicSoundMixer.MaxEffectSources; i++)
        {
            mixer.Play(new SoundRequest(Fx, new SoundId(Quiet)));
        }

        Assert.Equal([1, 2], output.Effects.Take(2).Select(e => e.Plays));
    }

    /// <summary>A node on a source another thing used last is not that thing's (DK2 builds a new instance, 0x00615DDE).</summary>
    [Fact]
    public async Task AChainsNextNodeIsNotHeldByTheThingThatUsedItsSource()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, _) = await Mixer();
        var creature = new SoundVoiceId(5);
        mixer.Play(new SoundRequest(Fx, new SoundId(Quiet), Voice: creature));
        mixer.Play(new SoundRequest(Fx, new SoundId(Chain), Voice: Voice));
        output.Effects[0].End();
        mixer.PlayDecoded(1250);
        Assert.Equal(2, output.Effects.Count);
        Assert.True(output.Effects[0].IsPlaying);
        mixer.Play(new SoundRequest(SoundCategory.None, default, Voice: creature, Stop: true));
        Assert.True(output.Effects[0].IsPlaying);
    }

    // D (0x006165E0, 0x006163C0): the first clip is item 1's link, then each item's link, until an item has none.
    [Fact]
    public async Task ALinkedStreamFollowsTheLinksFromTheFirstItemUntilOneHasNone()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, List<int> started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Linked), Voice: Voice));
        ClassicSoundMixerTests.FakeSource source = Assert.Single(output.Effects);
        for (int frame = 1; frame <= 4; frame++)
        {
            source.End();
            mixer.PlayDecoded(frame * 33);
        }

        Assert.Equal([10, 11], started);
    }

    // E with 0x08 (shipped: options_music 0x346, flags 0x21E): the start sets the repeat to 1 (0x00616294), so the sequence wraps.
    [Fact]
    public async Task ASequenceWithFlag8WrapsToItsFirstItem()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, List<int> started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Wrapping), Voice: Voice));
        ClassicSoundMixerTests.FakeSource source = Assert.Single(output.Effects);
        Assert.False(source.Loop);
        for (int frame = 1; frame <= 4; frame++)
        {
            source.End();
            mixer.PlayDecoded(frame * 33);
        }

        Assert.Equal([12, 13, 12, 13, 12], started);
    }

    // B (0x00616090, 0x00615680): the first node is item 1, each later node the last one's link, with the chain's timing.
    [Fact]
    public async Task ALinkedChainStartsAtItemOneAndFollowsLinksOnTheChainsClock()
    {
        (ClassicSoundMixer mixer, _, List<int> started) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(LinkedNodes), Voice: Voice));
        mixer.PlayDecoded(1250);
        mixer.PlayDecoded(2500);
        mixer.PlayDecoded(3750);
        Assert.Equal([14, 15], started);
    }

    [Fact]
    public void TheFrontEndsAtmosphereIsOneShotAtmos2EAOnItsOwnVoiceWithoutAPlace()
    {
        SoundRequest request = FrontEndAtmosphere.Request;
        Assert.Equal("one_shot_atmos", request.Category.Name);
        Assert.Equal(0x2EAu, request.Id.Value);
        Assert.Null(request.World);
        Assert.NotEqual(SoundVoiceId.None, request.Voice);
    }

    // The item's volume reaches the source as v / 127 and its pitch as the rate ratio.
    [Fact]
    public async Task TheItemsVolumeAndPitchReachTheSource()
    {
        (ClassicSoundMixer mixer, ClassicSoundMixerTests.FakeOutput output, _) = await Mixer();
        mixer.Play(new SoundRequest(Fx, new SoundId(Quiet)));
        Assert.Equal(100 / 127f, Assert.Single(output.Effects).Volume, 5);

        mixer.Play(new SoundRequest(Fx, new SoundId(Pitched)));
        ClassicSoundMixerTests.FakeSource pitched = output.Effects[^1];
        Assert.Equal((float)Math.Pow(2, 13 / 96d), pitched.Pitch, 5);
    }
}
