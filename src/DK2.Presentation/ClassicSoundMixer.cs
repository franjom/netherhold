// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Data.Media;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The classic sound player's decisions without an engine (ADR-0805): which request plays on which pooled source, at
/// what place and volume, the speech queue and its duck, the music and ambience streams and the terrain beds. The engine's
/// sources come through <see cref="ISoundOutput"/>. A frame calls <see cref="PlayDecoded"/> and <see cref="UpdateSpeech"/>
/// first, then the level's driver (<see cref="LevelSoundDriver.Update"/>) and the frame's requests. Clips are decoded off the
/// frame's thread (<see cref="SoundClipDecoder"/>); a frame that plays known clips allocates nothing.</summary>
public sealed class ClassicSoundMixer : IDisposable
{
    /// <summary>The effect sources the pool grows to; past it the first is taken over. Remake policy: DK2's voice limits are unread (Q678).</summary>
    public const int MaxEffectSources = 32;

    /// <summary>Remake policy: an effect is heard late by its decode, normally one or two frames for an effect clip of
    /// 2-10 ms; one that would come more than half a second late is dropped rather than heard out of step.</summary>
    private const uint MaxDecodeWaitMs = 500;

    /// <summary>The music and ambience segments' rate; the queue starts its next segment with a second left.</summary>
    private const int StreamRate = 22050;

    /// <summary>A voice's source is live while its clip plays or its player still has segments or nodes to come.</summary>
    private static readonly Func<Source, bool> Playing = source => source.Engine.IsPlaying || source.Player is { Ended: false };

    private readonly ISoundOutput _output;
    private readonly IClassicSoundAssets _assets;
    private readonly SoundClipDecoder _decoder;
    private readonly List<ResolvedSound> _warm = new List<ResolvedSound>();
    private readonly SoundRand _random = new SoundRand(1);
    private readonly Dictionary<SoundCategory, SoundResolver> _resolvers = new Dictionary<SoundCategory, SoundResolver>();
    private readonly SoundCategoryNames _categories = new SoundCategoryNames();
    private readonly List<Source> _effects = new List<Source>();
    private readonly SoundVoiceBindings<Source> _voices = new SoundVoiceBindings<Source>();
    private readonly SoundThrottle _throttle;
    private readonly List<DecodingSound> _decoding = new List<DecodingSound>();
    private readonly List<SoundVoiceId> _live = new List<SoundVoiceId>();
    private readonly Dictionary<string, SoundVoiceId> _terrainBeds = new Dictionary<string, SoundVoiceId>(StringComparer.Ordinal);
    private readonly HashSet<string> _terrainBedsWanted = new HashSet<string>(StringComparer.Ordinal);
    private readonly Source _speech;
    private readonly SpeechQueue _speechQueue = new SpeechQueue();
    private LinkedChannel? _music, _ambience;
    private float _master = 1, _speechVolume = 1;
    private int _musicPercent = 100, _effectPercent = 100;
    private bool _ducked, _speechOn = true, _musicOn = true, _effectsOn = true;
    /// <summary>The line the queue handed out whose clip is still decoding; the queue is not advanced until it plays.</summary>
    private SoundRequest? _speechDecoding;
    private ResolvedSound? _speechReference;

    /// <param name="nowMilliseconds">The frame clock the throttle starts from (<see cref="Now"/>).</param>
    public ClassicSoundMixer(ISoundOutput output, IClassicSoundAssets assets, long nowMilliseconds)
    {
        _output = output ?? throw new ArgumentNullException(nameof(output));
        _assets = assets ?? throw new ArgumentNullException(nameof(assets));
        _decoder = new SoundClipDecoder(assets);
        _throttle = new SoundThrottle(unchecked((uint)nowMilliseconds));
        Now = nowMilliseconds;
        _speech = new Source(output.CreateSource(SoundSourceRole.Speech));
    }

    /// <summary>The frame clock in milliseconds, as the last frame call passed it.</summary>
    public long Now { get; private set; }

    public int SoundQuality { get; set; }

    /// <summary>Raised when a request starts on a source, with the sample it plays (the speech line's too): the adapters' sound
    /// log (Godot's <c>--sound-log</c>). Nothing subscribes in play.</summary>
    public event Action<SoundRequest, ResolvedSound>? Started;
    public bool MusicEnabled
    {
        get
        {
            return _musicOn;
        }
    }

    public bool SpeechEnabled
    {
        get
        {
            return _speechOn;
        }
    }

    /// <summary>The line playing now, or null; subtitles are timed by it (<see cref="ScriptedViewDirector.SetSpeechPlayback"/>).</summary>
    public SoundRequest? CurrentSpeech
    {
        get
        {
            return _speech.Engine.IsPlaying ? _speechQueue.Current : null;
        }
    }

    /// <summary>Whether that line plays, decodes or waits its turn.</summary>
    public bool Speaks(SoundCategory category, SoundId id)
    {
        return _speechQueue.Holds(new SoundRequest(category, id));
    }

    /// <summary>Whether a line plays, decodes or waits its turn.</summary>
    public bool SpeechBusy
    {
        get
        {
            return _speechQueue.Current.HasValue || _speechQueue.WaitingCount > 0;
        }
    }

    /// <summary>The camera's point in the view's space, which a placed source and a distance-volume request measure from;
    /// none plays a placed source at the listener at full volume.</summary>
    public Vector3? ListenerFocus { get; set; }

    /// <summary>While a speech line plays DK2 runs music and effects at two thirds of their settings, set when the line is asked and restored when it ends (<c>0x00568490</c>, <c>0x005681D0</c>).</summary>
    private float MusicVolume
    {
        get
        {
            return (_ducked ? SpeechDuck.Percent(_musicPercent) : _musicPercent) / 100f;
        }
    }

    private float EffectVolume
    {
        get
        {
            return (_ducked ? SpeechDuck.Percent(_effectPercent) : _effectPercent) / 100f;
        }
    }

    /// <summary>The level's music (group 343, 344 or 345 by its track) and ambience bed (group 341), each a linked group
    /// streamed segment by segment (docs/research/music.md).</summary>
    public void StartMusic(byte track)
    {
        _music?.Stream.Dispose();
        _ambience?.Stream.Dispose();
        uint id = track == 3 ? 345u : track <= 1 ? 343u : 344u;
        _music = Linked(SoundCategory.Music, new SoundId(id), SoundStreamRole.Music);
        _ambience = Linked(SoundCategory.Ambience, new SoundId(341), SoundStreamRole.Ambience);
        ApplyVolumes();
    }

    private LinkedChannel? Linked(SoundCategory category, SoundId groupId, SoundStreamRole role)
    {
        SoundMaps maps = _assets.Maps(category);
        SoundGroup? group = null;
        foreach (SoundGroup candidate in maps.Effects.Groups)
        {
            if (candidate.Id == groupId) { group = candidate; break; }
        }

        if (group == null)
        {
            return null;
        }

        var samples = new PcmAudioQueue(StreamRate);
        return new LinkedChannel(_output.CreateStream(role, samples), samples, new MusicSegmentPicker(group, _random.Next),
            new SoundResolver(maps.Banks, maps.Effects));
    }

    public void UpdateMusic(MusicFrame frame)
    {
        if (_music != null)
        {
            Fill(_music, frame.MusicIntensity);
        }

        if (_ambience != null)
        {
            Fill(_ambience, frame.AmbienceIntensity);
        }
    }

    /// <summary>The next segment is picked when a second of audio is left; its decode (up to 270 ms for a minute-long segment)
    /// runs on a worker and the segment is queued when it is done, inside that second, so the stream does not gap. Only the
    /// level's first segment is heard late, by its decode time.</summary>
    private void Fill(LinkedChannel channel, int intensity)
    {
        channel.Picker.SetIntensity(intensity);
        if (channel.Decoding is ResolvedSound decoding)
        {
            if (!_decoder.TryGet(decoding, out PcmClip? decoded))
            {
                return;
            }

            channel.Decoding = null;
            if (decoded != null)
            {
                channel.Samples.Enqueue(decoded, channel.DecodingGain);
            }

            return;
        }
        if (channel.Samples.RemainingFrames > StreamRate)
        {
            return;
        }

        SoundItem? item = channel.Picker.Pick();
        if (item == null)
        {
            return;
        }

        ResolvedSound? reference = channel.Resolver.ResolveItem(item, _random);
        if (!reference.HasValue)
        {
            return;
        }

        // QMixer's volume is linear in v / 127 and refuses 128 or more (0x0061AEC0, table 0x006C7038), not v / 100.
        float gain = item.Unknown0x08.Length >= 5 ? SoundPlayers.Gain(item.Unknown0x08[4]) ?? 1f : 1f;
        if (!_decoder.TryGet(reference.Value, out PcmClip? clip)) { channel.Decoding = reference; channel.DecodingGain = gain; return; }
        if (clip != null)
        {
            channel.Samples.Enqueue(clip, gain);
        }
    }

    public void QueueSpeech(SoundCategory category, SoundId id, bool clearWaiting = false, bool subtitle = false)
    {
        if (clearWaiting)
        {
            _speechQueue.ClearWaiting();
        }

        if (_speechOn && _speechQueue.Enqueue(new SoundRequest(category, id, Subtitle: subtitle)))
        {
            // The line's clips start decoding now, while it waits its turn (at least a second after the line before), so a
            // queued line plays on time. The variant is still drawn when it plays.
            Resolver(category).SamplesOf(id, _warm);
            for (int i = 0; i < _warm.Count; i++)
            {
                _decoder.TryGet(_warm[i], out _);
            }
        }
    }

    /// <summary>Queues and clears <paramref name="requests"/>.</summary>
    public void QueueSpeech(SoundRequests requests)
    {
        IReadOnlyList<SoundRequest> pending = requests.Pending;
        for (int i = 0; i < pending.Count; i++)
        {
            QueueSpeech(pending[i].Category, pending[i].Id, subtitle: pending[i].Subtitle);
        }

        requests.Clear();
    }

    public void StopSpeech(long nowMilliseconds)
    {
        _speech.Engine.Stop();
        _speechQueue.Stop(nowMilliseconds);
        _speechDecoding = null;
        _speechReference = null;
    }

    /// <summary>Stops the running line and keeps the waiting ones (<see cref="SpeechQueue.StopCurrent"/>).</summary>
    public void StopCurrentLine()
    {
        _speech.Engine.Stop();
        _speechQueue.StopCurrent();
        _speechDecoding = null;
        _speechReference = null;
    }

    /// <summary>Once a frame: the next line when the last has ended and a second has passed, then the duck.</summary>
    public void UpdateSpeech(long nowMilliseconds)
    {
        Now = nowMilliseconds;
        // A line whose clip is decoding holds the queue: it is the queue's current line, and its audio is not playing yet,
        // which the queue would read as the line having ended.
        SoundRequest? next = _speechDecoding ?? _speechQueue.Update(nowMilliseconds, _speech.Engine.IsPlaying);
        _speechDecoding = null;
        ResolvedSound? reference = null;
        if (next.HasValue)
        {
            reference = _speechReference ?? Resolver(next.Value.Category).Resolve(next.Value.Id, _random);
        }

        _speechReference = null;
        if (reference.HasValue)
        {
            if (!_decoder.TryGet(reference.Value, out PcmClip? clip))
            {
                _speechDecoding = next;
                _speechReference = reference;
            }
            else if (clip != null)
            {
                _speech.SetVolume(_speechOn ? _master * _speechVolume : 0);
                _speech.Engine.Place(null);
                _speech.Engine.Play(clip, loop: false);
                Started?.Invoke(next!.Value, reference.Value);
            }
        }
        bool speaking = _speech.Engine.IsPlaying;
        if (speaking == _ducked)
        {
            return;
        }

        _ducked = speaking;
        ApplyVolumes();
    }

    /// <summary>The settings' volumes (percent) and switches; turning speech off stops the line and its queue.</summary>
    public void SetVolumes(int master, int speech, int music, int effects, bool speechOn, bool musicOn, bool effectsOn)
    {
        _master = Clamp01(master / 100f);
        _speechVolume = Clamp01(speech / 100f);
        _musicPercent = Math.Min(Math.Max(music, 0), 100);
        _effectPercent = Math.Min(Math.Max(effects, 0), 100);
        if (!speechOn && _speechOn)
        {
            StopSpeech(Now);
        }

        if (!effectsOn && _effectsOn)
        {
            StopEffectsClass();
        }

        _speechOn = speechOn;
        _musicOn = musicOn;
        _effectsOn = effectsOn;
        ApplyVolumes();
    }

    private static float Clamp01(float value)
    {
        return value < 0 ? 0 : value > 1 ? 1 : value;
    }

    private void ApplyVolumes()
    {
        for (int i = 0; i < _effects.Count; i++)
        {
            _effects[i].SetVolume(EffectGain(_effects[i]));
        }

        _speech.SetVolume(_speechOn ? _master * _speechVolume : 0);
        _music?.Stream.SetVolume(_musicOn ? _master * MusicVolume : 0);
        _ambience?.Stream.SetVolume(_effectsOn ? _master * EffectVolume : 0);
    }

    /// <summary>A voice's level: its own gains times the volumes its event's mask selects, or 0 while a selected switch is
    /// off (<see cref="SoundEvent.Mask"/>; <c>0x006196E0</c>, <c>0x0060ECE0</c>). A voice outside the effects class plays
    /// on when Effects goes off (<see cref="StopEffectsClass"/>). A queued sound started after its switch went off plays at
    /// its level (<see cref="Source.Admitted"/>).</summary>
    private float EffectGain(Source source)
    {
        return Passes(source.Mask) || source.Admitted ? ClassGain(source.Mask) * source.ItemGain * source.DistanceGain : 0;
    }

    /// <summary>Effects switched off (<c>0x00567DE0</c>'s command <c>0x0066F98C</c>, the service's slot +0x14 =
    /// <c>0x00608800</c>): first the terrain-ambience emitters are released (<c>0x006099B0</c>; DK2 releases only alternate
    /// nodes, ours every bed, so each is asked again from the start once Effects is back); then every voice whose mask has the effects bit (voice <c>+0x90</c>) is stopped and
    /// freed (<c>0x00608FB0</c>, <c>0x0060ECA0(3)</c>, pool <c>0x006171B0(1 &lt;&lt; 3, 0x41)</c>). Other mask-0, speech and
    /// music voices play on; only new requests are refused.</summary>
    private void StopEffectsClass()
    {
        foreach (SoundVoiceId bed in _terrainBeds.Values)
        {
            DropDecoding(bed);
            if (_voices.Release(bed) is Source source && StopPlayer(source))
            {
                source.Engine.Stop();
            }
        }

        _voices.Voices(_live);
        for (int i = 0; i < _live.Count; i++)
        {
            if (_voices.TryGet(_live[i], out _, out Source? bound) && bound != null && (bound.Mask & MaskEffects) != 0)
            {
                _voices.Release(_live[i]);
                DropDecoding(_live[i]);
            }
        }

        // A sound of the effects class still waiting for its clip is stopped with the rest when its group starts in the
        // request: 0x00608C20 creates the player there for a group whose flag word +0x10 has bit 0 clear, so the class
        // stop catches it. A group with the bit set (266 of the shipped effects groups, the Prison door sounds among them)
        // is queued for the worker thread (0x0060DA40, 0x0060D7C0), which the class stop misses; it is kept and starts
        // when its clip lands (PlayDecoded).
        for (int i = _decoding.Count - 1; i >= 0; i--)
        {
            SoundRequest waiting = _decoding[i].Request;
            SoundResolver resolver = Resolver(waiting.Category);
            if ((resolver.MaskOf(waiting.Id) & MaskEffects) != 0
                && (resolver.GroupOf(waiting.Id) is not { } group || (SoundPlayers.FlagsOf(group) & DeferredStart) == 0))
            {
                _decoding.RemoveAt(i);
            }
        }

        for (int i = 0; i < _effects.Count; i++)
        {
            Source source = _effects[i];
            if ((source.Mask & MaskEffects) != 0 && (source.Engine.IsPlaying || source.Player != null))
            {
                // By the voice's mask, not its handle: a chain's unlinked clip stops too.
                _ = StopPlayer(source);
                source.Engine.Stop();
                source.FollowAnchor = null;
            }
        }
    }

    /// <summary><c>0x0060ECE0</c>: bits 1 to 3 of the mask need the music, voice and effects switches; master is never a
    /// switch. DK2 also tests bit 4, which reads the low byte of the master volume (a probable original off-by-one); no
    /// shipped sound map sets it, so ours ignores it.</summary>
    private bool Passes(byte mask)
    {
        return ((mask & MaskMusic) == 0 || _musicOn) && ((mask & MaskVoice) == 0 || _speechOn)
            && ((mask & MaskEffects) == 0 || _effectsOn);
    }

    private float ClassGain(byte mask)
    {
        float gain = 1f;
        if ((mask & MaskMaster) != 0)
        {
            gain *= _master;
        }

        if ((mask & MaskMusic) != 0)
        {
            gain *= MusicVolume;
        }

        if ((mask & MaskVoice) != 0)
        {
            gain *= _speechVolume;
        }

        if ((mask & MaskEffects) != 0)
        {
            gain *= EffectVolume;
        }

        return gain;
    }

    private const byte MaskMaster = 1, MaskMusic = 2, MaskVoice = 4, MaskEffects = 8;

    /// <summary>Group flag bit 0: <c>0x00608C20</c> queues the player for the service's worker thread instead of creating it
    /// in the request (<c>0x0060DA40</c>).</summary>
    private const int DeferredStart = 0x01;

    /// <summary>Plays and clears <paramref name="requests"/>.</summary>
    public void Play(SoundRequests requests)
    {
        IReadOnlyList<SoundRequest> pending = requests.Pending;
        for (int i = 0; i < pending.Count; i++)
        {
            Play(pending[i]);
        }

        requests.Clear();
    }

    public void Play(in SoundRequest request)
    {
        if (request.Stop)
        {
            // DK2's stop command on a handle (slot +0x38): the voice's source ends and is free. It is not a sound, so no
            // throttle or priority applies.
            Stop(request.Voice);
            return;
        }
        // Every request slot of DK2's sound manager (0x00567810, 0x005678F0, 0x00567730) refuses while its Effects switch
        // (+0x5C, written by 0x00567DE0) is off, before the throttle and before the event's mask is read.
        if (!_effectsOn || request.Category.IsNone)
        {
            return;
        }
        // The same sound already waiting on its voice is that request still on its way, not a new one (the ambient pass asks
        // each frame until its bed plays).
        if (request.Voice != SoundVoiceId.None && IsDecoding(request.Voice, request.Id))
        {
            return;
        }

        if (!_throttle.Admit(request.Id))
        {
            return;
        }

        SoundResolver resolver = Resolver(request.Category);
        // 0x00608C20 refuses a request whose event's mask names a switch that is off (0x0060ECE0).
        if (!Passes(resolver.MaskOf(request.Id)))
        {
            return;
        }

        SoundPriority? priority = resolver.PriorityOf(request.Id);
        if (!priority.HasValue || _voices.CanRetain(request.Voice, priority.Value, Playing))
        {
            return;
        }
        // A sound waiting for its decode holds its voice as a playing one would.
        if (request.Voice != SoundVoiceId.None && DecodingPriority(request.Voice) is SoundPriority waiting
            && waiting.Value >= priority.Value.Value)
        {
            return;
        }

        if (resolver.GroupOf(request.Id) is not { } group || !Plan(group, resolver, out SoundPlan plan))
        {
            return;
        }

        SoundRequest started = request;
        if (request.Voice != SoundVoiceId.None && (SoundPlayers.FlagsOf(group) & DeferredStart) != 0)
        {
            // 0x00608C20 marks the older sound for its stop (0x00608CC3), queues this one and returns the caller's old
            // handle (0x00608CF3): the thing never holds the queued sound, so its later sounds neither see nor cut it.
            Stop(request.Voice);
            started = request with { Voice = SoundVoiceId.None };
        }

        if (!_decoder.TryGet(plan.Reference, out PcmClip? clip))
        {
            DropDecoding(started.Voice);
            _decoding.Add(new DecodingSound(started, plan, priority.Value, unchecked((uint)Now)));
            return;
        }
        if (clip != null)
        {
            Start(started, plan, clip, resolver, priority.Value, admitted: false);
        }
    }

    private void Stop(SoundVoiceId voice)
    {
        DropDecoding(voice);
        if (_voices.Release(voice) is not Source source)
        {
            return;
        }

        if (StopPlayer(source))
        {
            source.Engine.Stop();
        }

        source.FollowAnchor = null;
    }

    /// <summary>The manager's slot <c>+0x34</c> (<c>0x00608DE0</c>, <c>0x0060D990</c>): sets a playing voice's parameter; when its
    /// item uses it the volume and the pitch are picked again (<c>0x0060C750</c>). A volume past 127 leaves the last one.</summary>
    public void SetParameter(SoundVoiceId voice, byte id, byte value)
    {
        if (_voices.TryGet(voice, out _, out Source? source) && source != null && Playing(source))
        {
            SetParameter(source, id, value);
        }
    }

    private void SetParameter(Source source, byte id, byte value)
    {
        SoundParameters parameters = source.Parameters;
        if (source.Item is not SoundItem item || !SoundPlayers.Set(ref parameters, item, id, value))
        {
            return;
        }

        source.Parameters = parameters;
        source.ItemGain = SoundPlayers.Gain(SoundPlayers.PickVolume(item, _random, parameters)) ?? source.ItemGain;
        source.Engine.SetPitch(SoundPlayers.Rate(SoundPlayers.PickPitch(item, _random, parameters)));
        source.SetVolume(EffectGain(source));
    }

    /// <summary>A Casino party's music follows the camera by its parameter 0x0E, off the music setting (<c>0x004D6404</c>).</summary>
    private void SetAnchoredVolume(Source source, Vector3 anchor)
    {
        SetParameter(source, AnchoredVolume.ParameterId, AnchoredVolume.Of(anchor, ListenerFocus, _musicPercent));
    }

    /// <summary>The first voice of a group's player and its draws, in <c>SoundInstance_BindVoice</c>'s order (<c>0x0060CDB0</c>):
    /// the item (weighted, <c>0x0060D060</c>; a linked stream's first link, <c>0x006165D0</c>; the first item of a sequence or a
    /// linked chain), its sample, then the volume, the pitch and the delay.</summary>
    private bool Plan(SoundGroup group, SoundResolver resolver, out SoundPlan plan)
    {
        plan = default;
        SoundPlayerKind kind = SoundPlayers.KindOf(SoundPlayers.FlagsOf(group));
        MusicSegmentPicker? picker = kind is SoundPlayerKind.LinkedStream or SoundPlayerKind.LinkedChain
            ? new MusicSegmentPicker(group, _random.Next) : null;
        SoundItem? item = kind switch
        {
            SoundPlayerKind.LinkedStream => picker!.Pick(),
            SoundPlayerKind.LinkedChain or SoundPlayerKind.Sequence => group.Items.Count > 0 ? group.Items[0] : null,
            _ => SoundPlayers.PickItem(group, _random),
        };
        if (item == null || resolver.ResolveItem(item, _random) is not ResolvedSound reference)
        {
            return false;
        }

        int volume = SoundPlayers.PickVolume(item, _random), pitch = SoundPlayers.PickPitch(item, _random);
        // The linked stream's delay slot is a stub returning 0 (0x00402AD0): it draws none.
        uint delay = kind == SoundPlayerKind.LinkedStream ? 0 : SoundPlayers.PickDelay(item, _random);
        plan = new SoundPlan(group, kind, item, reference, volume, pitch, delay, picker);
        return true;
    }

    /// <summary>A player's first voice as <see cref="Plan"/> drew it.</summary>
    private readonly record struct SoundPlan(SoundGroup Group, SoundPlayerKind Kind, SoundItem Item, ResolvedSound Reference,
        int Volume, int Pitch, uint Delay, MusicSegmentPicker? Picker);

    /// <summary>A sound whose clip was not decoded when it was asked for: it plays when the decode is done
    /// (<see cref="PlayDecoded"/>), unless its voice is stopped or asked again first, or it waited longer than
    /// <see cref="MaxDecodeWaitMs"/>.</summary>
    private readonly struct DecodingSound
    {
        public DecodingSound(SoundRequest request, SoundPlan plan, SoundPriority priority, uint since)
        {
            Request = request;
            Plan = plan;
            Priority = priority;
            Since = since;
        }

        public SoundRequest Request { get; }
        public SoundPlan Plan { get; }
        public ResolvedSound Reference
        {
            get
            {
                return Plan.Reference;
            }
        }

        public SoundPriority Priority { get; }
        public uint Since { get; }
    }

    /// <summary>How many sounds wait for their clips; tests use it to know every decode has landed.</summary>
    internal int DecodingCount
    {
        get
        {
            return _decoding.Count;
        }
    }

    private bool IsDecoding(SoundVoiceId voice, SoundId id)
    {
        for (int i = 0; i < _decoding.Count; i++)
        {
            if (_decoding[i].Request.Voice == voice && _decoding[i].Request.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    private SoundPriority? DecodingPriority(SoundVoiceId voice)
    {
        for (int i = 0; i < _decoding.Count; i++)
        {
            if (_decoding[i].Request.Voice == voice)
            {
                return _decoding[i].Priority;
            }
        }

        return null;
    }

    private void DropDecoding(SoundVoiceId voice)
    {
        if (voice == SoundVoiceId.None)
        {
            return;
        }

        for (int i = _decoding.Count - 1; i >= 0; i--)
        {
            if (_decoding[i].Request.Voice == voice)
            {
                _decoding.RemoveAt(i);
            }
        }
    }

    /// <summary>Once a frame, before the frame's own requests: starts the sounds whose clips have finished decoding, and
    /// reports any clip that failed. A looping sound's thing may have gone meanwhile; <see cref="FollowVoices"/> stops it on
    /// its next pass. Allocation-free when nothing is waiting and nothing failed.</summary>
    public void PlayDecoded(long nowMilliseconds)
    {
        Now = nowMilliseconds;
        while (_decoder.TryTakeFailure(out string failure))
        {
            _output.Warn("sound clip could not be decoded - " + failure);
        }

        AdvancePlayers();
        if (_decoding.Count == 0)
        {
            return;
        }

        uint now = unchecked((uint)nowMilliseconds);
        for (int i = 0; i < _decoding.Count; i++)
        {
            DecodingSound waiting = _decoding[i];
            bool ready = _decoder.TryGet(waiting.Reference, out PcmClip? clip);
            bool late = now - waiting.Since > MaxDecodeWaitMs;
            if (!ready && !late)
            {
                continue;
            }

            _decoding.RemoveAt(i--);
            if (!ready || late || clip == null)
            {
                continue;
            }

            // A sound asked for while its switches were on was admitted (0x00608C20). A group with flag bit 0 is DK2's queued
            // kind (0x0060DA40): the worker 0x0060D7C0 starts it through BindVoice 0x0060CDB0 with no switch test, and the
            // switch byte is not part of its volume (0x006196E0), so it plays even if Effects went off meanwhile. Any other
            // group was started in the request, and a switch turned off since stopped it (StopEffectsClass).
            SoundResolver resolver = Resolver(waiting.Request.Category);
            bool queued = (SoundPlayers.FlagsOf(waiting.Plan.Group) & DeferredStart) != 0;
            if (queued || Passes(resolver.MaskOf(waiting.Request.Id)))
            {
                Start(waiting.Request, waiting.Plan, clip, resolver, waiting.Priority, admitted: queued);
            }
        }
    }

    /// <summary>The in-game manager's update runs this after the world frame, so a frame's requests are judged by the frame
    /// before (<c>0x00567500</c>). The front end never calls it.</summary>
    public void UpdateThrottle(long nowMilliseconds)
    {
        Now = nowMilliseconds;
        _throttle.BeginFrame(unchecked((uint)nowMilliseconds));
    }

    /// <summary>Decodes every variant of a speech line on a worker, for a host that knows the line is coming and can wait,
    /// as the front end waits for a won map's title-card line (<see cref="CampaignCutsceneRunner.TitleSpeech"/>).</summary>
    public Task PrefetchSpeech(SoundCategory category, SoundId id)
    {
        var samples = new List<ResolvedSound>();
        Resolver(category).SamplesOf(id, samples);
        return _decoder.Prefetch(samples);
    }

    /// <summary>Decodes the level's likely clips on workers while it loads (<see cref="LevelSoundPrefetch"/>).</summary>
    public Task Prefetch(IReadOnlyCollection<SoundCategory> categories, int workers)
    {
        return _decoder.Prefetch(categories, workers);
    }

    /// <summary>Megabytes of 16-bit samples decoded so far, for the startup log.</summary>
    public double DecodedMegabytes
    {
        get
        {
            return _decoder.DecodedSamples * 2 / (1024d * 1024d);
        }
    }

    private void Start(in SoundRequest request, in SoundPlan plan, PcmClip clip, SoundResolver resolver, SoundPriority priority,
        bool admitted)
    {
        _voices.TryGet(request.Voice, out _, out Source? source);
        source ??= IdleEffect() ?? NewEffect() ?? OneClipEffect() ?? _effects[0];
        _ = StopPlayer(source);
        source.NodeOf = null;
        source.Engine.Stop();
        // DK2's distance mapping (0x0060CDB0 into QMixer, qmixer-distance.md): full volume within a tile, 2 / (tiles + 1) out
        // to the item's own maximum, silence past it. A head-relative group (flag 0x200) has none and plays without a
        // position. No voice budget: DK2's voice limits and fades are unread (Q678).
        source.Mapping = request.World.HasValue ? SoundResolver.DistanceMappingOf(plan.Group, plan.Item) : null;
        source.Flat = request.World is Vector3 world ? new Vector2(world.X, world.Z) : null;
        source.HeldOffset = request.HoldsOffset && request.World is Vector3 held && ListenerFocus is Vector3 listener
            ? new Vector2(held.X - listener.X, held.Z - listener.Z) : null;
        source.Mask = resolver.MaskOf(request.Id);
        source.Admitted = admitted;
        source.FollowAnchor = request.Voice != SoundVoiceId.None ? request.VolumeAnchor : null;
        source.FollowsMusicSetting = request.Voice != SoundVoiceId.None && request.AtMusicSetting;
        Place(source);
        source.SetVolume(EffectGain(source));
        // A group whose flag word has bit 0x08 repeats on its own (repeat count 9999, 0x0060CDB0), until its thing's next
        // request or stop replaces it or its thing is gone (FollowVoices); every other sound plays its sample out and is
        // asked for again by its thing.
        // The stream, linked stream and chain players go on until they are stopped.
        // BindVoice's 9999 stays for the ordinary player and for chain nodes, which bind through it; the stream, linked stream and
        // sequence start sets 1 (0x00616294), so a sequence with 0x08 wraps instead (0x00616680). No shipped chain has 0x08.
        bool looping = resolver.IsLooping(request.Id);
        bool repeat = looping && plan.Kind is SoundPlayerKind.Ordinary or SoundPlayerKind.Chain or SoundPlayerKind.LinkedChain;
        bool endless = plan.Kind is SoundPlayerKind.Stream or SoundPlayerKind.LinkedStream or SoundPlayerKind.Chain
            or SoundPlayerKind.LinkedChain || looping && plan.Kind == SoundPlayerKind.Sequence;
        source.Loop = repeat;
        source.Endless = repeat || endless;
        source.ItemGain = SoundPlayers.Gain(plan.Volume) ?? source.ItemGain;
        source.Item = plan.Item;
        source.Parameters = default;
        source.SetVolume(EffectGain(source));
        source.Engine.SetPitch(SoundPlayers.Rate(plan.Pitch));
        // A request made at the camera's point with a distance volume (the Casino party's music, 0x004D63D0): nonspatial,
        // and its volume follows the camera while its voice plays.
        if (request.VolumeAnchor is Vector3 near)
        {
            SetAnchoredVolume(source, near);
        }
        else if (request.AtMusicSetting)
        {
            SetParameter(source, AnchoredVolume.ParameterId, (byte)_musicPercent);
        }

        source.Engine.Play(clip, repeat);
        // A player that continues needs a voice to be stopped by; a voiceless stream or chain plays its first clip only.
        if (plan.Kind == SoundPlayerKind.Sequence || plan.Kind != SoundPlayerKind.Ordinary && endless && request.Voice != SoundVoiceId.None)
        {
            bool chain = plan.Kind is SoundPlayerKind.Chain or SoundPlayerKind.LinkedChain;
            source.Player = new Player(plan, request, resolver, chain ? NextNodeAt(plan.Delay) : long.MaxValue, looping)
            {
                PrimaryExpiry = chain ? NodeExpiry(plan.Delay) : long.MaxValue,
            };
        }

        _voices.Assign(request.Voice, request.Id, source, priority);
        Started?.Invoke(request, plan.Reference);
    }

    /// <summary>With every source busy the first one-clip sound gives way, so a stream or chain that is asked for each frame
    /// (a torch, the atmosphere) is not cut and started again over and over. Ours: DK2's voice limits are unread (Q678).</summary>
    private Source? OneClipEffect()
    {
        foreach (Source source in _effects)
        {
            if (source.Player is null && source.NodeOf is null)
            {
                return source;
            }
        }

        return null;
    }

    private Source? NewEffect()
    {
        if (_effects.Count >= MaxEffectSources)
        {
            return null;
        }

        var source = new Source(_output.CreateSource(SoundSourceRole.Effect));
        _effects.Add(source);
        return source;
    }

    /// <summary>The chain's next node (<c>0x00615D60</c>): 250 ms plus the node's delay after it starts; a zero delay ends it.</summary>
    private long NextNodeAt(uint delay)
    {
        return delay == 0 ? long.MaxValue : NodeExpiry(delay);
    }

    /// <summary>When a chain node finishes (<c>0x00615D7A</c>): 250 ms plus its delay after it starts. It is then unlinked and
    /// destroyed without stopping its voice (<c>0x0060D3D0</c> to <c>0x0060C690</c>), so its clip plays out and a later stop no
    /// longer reaches it.</summary>
    private long NodeExpiry(uint delay)
    {
        return Now + SoundPlayers.ChainGapMilliseconds + delay;
    }

    /// <summary>Once a frame: each continuing player's next step. A stream, linked stream or sequence starts its next clip on its
    /// own source once the last has ended (DK2 queues it gaplessly through <c>0x00616160</c>; ours is late by up to a frame), with
    /// a new sample draw and no volume or pitch draw (<c>0x00616160</c> binds nothing; that the channel keeps the first voice's is
    /// HYPOTHESIS: the backend's queue path is unread). A chain starts a node on a free source when its time comes,
    /// with its own volume, pitch and delay draws; nodes overlap.</summary>
    private void AdvancePlayers()
    {
        int count = _effects.Count;
        for (int i = 0; i < count; i++)
        {
            Source source = _effects[i];
            if (source.Player is not { Ended: false } player)
            {
                continue;
            }

            PruneNodes(player);
            if (player.Kind is SoundPlayerKind.Chain or SoundPlayerKind.LinkedChain)
            {
                if (Now >= player.NextAt)
                {
                    SpawnNode(source, player);
                }
                // The parent finishes when its last node is unlinked (0x00615A10), whether or not their clips still sound.
                else if (player.NextAt == long.MaxValue && player.Pending == null && Now >= player.PrimaryExpiry && player.Nodes.Count == 0)
                {
                    EndPlayer(source);
                }
            }
            else if (!source.Engine.IsPlaying)
            {
                Continue(source, player);
            }
        }
    }

    /// <summary>Unlinks the nodes whose time is up (their clips play on) and forgets those taken by another sound (a loop, not
    /// a predicate: this runs every frame).</summary>
    private void PruneNodes(Player player)
    {
        List<Source> nodes = player.Nodes;
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            Source node = nodes[i];
            if (node.NodeOf != player)
            {
                nodes.RemoveAt(i);
            }
            else if (Now >= node.NodeExpiry)
            {
                node.NodeOf = null;
                nodes.RemoveAt(i);
            }
        }
    }

    private void Continue(Source source, Player player)
    {
        if (player.Pending == null)
        {
            SoundItem? next = player.Kind switch
            {
                SoundPlayerKind.Stream => SoundPlayers.PickItem(player.Group, _random),
                SoundPlayerKind.LinkedStream => player.Picker!.Pick(),
                _ => player.NextInSequence(),
            };
            if (next == null || player.Resolver.ResolveItem(next, _random) is not ResolvedSound reference)
            {
                EndPlayer(source);
                return;
            }

            player.Pending = new PendingVoice(reference, 0, 0, 0, next);
        }
        if (!_decoder.TryGet(player.Pending.Value.Reference, out PcmClip? clip))
        {
            return;
        }

        ResolvedSound started = player.Pending.Value.Reference;
        player.Pending = null;
        if (clip == null)
        {
            EndPlayer(source);
            return;
        }

        source.Engine.Play(clip, false);
        Started?.Invoke(player.Request, started);
    }

    private void SpawnNode(Source primary, Player player)
    {
        if (player.Pending == null)
        {
            SoundItem? next = player.Kind == SoundPlayerKind.Chain ? SoundPlayers.PickItem(player.Group, _random) : player.Picker!.Pick();
            if (next == null || player.Resolver.ResolveItem(next, _random) is not ResolvedSound reference)
            {
                player.NextAt = long.MaxValue;
                return;
            }

            int volume = SoundPlayers.PickVolume(next, _random), pitch = SoundPlayers.PickPitch(next, _random);
            player.Pending = new PendingVoice(reference, volume, pitch, SoundPlayers.PickDelay(next, _random), next);
        }
        if (!_decoder.TryGet(player.Pending.Value.Reference, out PcmClip? clip))
        {
            return;
        }

        PendingVoice node = player.Pending.Value;
        player.Pending = null;
        player.NextAt = NextNodeAt(node.Delay);
        if (clip == null || (IdleEffect() ?? NewEffect()) is not Source source)
        {
            return;
        }

        // DK2 builds a new instance (0x00615DDE): whatever thing last used this source has no hold on the node.
        _voices.Assign(SoundVoiceId.None, default, source, default);
        // The node gets its parent's mask (0x00615AA3, 0x0060D317).
        source.Mask = primary.Mask;
        source.Admitted = primary.Admitted;
        source.NodeOf = player;
        source.NodeExpiry = NodeExpiry(node.Delay);
        source.Loop = player.Looping;
        source.Endless = false;
        source.Mapping = primary.Mapping == null ? null : SoundResolver.DistanceMappingOf(player.Group, node.Item);
        source.Flat = primary.Flat;
        source.HeldOffset = primary.HeldOffset;
        source.FollowAnchor = null;
        source.FollowsMusicSetting = false;
        source.Item = node.Item;
        source.Parameters = default;
        source.ItemGain = SoundPlayers.Gain(node.Volume) ?? source.ItemGain;
        Place(source);
        source.SetVolume(EffectGain(source));
        source.Engine.SetPitch(SoundPlayers.Rate(node.Pitch));
        source.Engine.Play(clip, player.Looping);
        player.Nodes.Add(source);
        Started?.Invoke(player.Request, node.Reference);
    }

    private static void EndPlayer(Source source)
    {
        if (source.Player is Player player)
        {
            player.Ended = true;
        }

        source.Player = null;
        source.Endless = source.Loop;
    }

    /// <summary>The handle's stop (<c>0x006159E0</c>, then each linked node's own stop, <c>0x0060D2A0</c>): the nodes still linked
    /// stop; an unlinked node's clip plays out. Returns whether the voice's own source (the first node) should stop: always,
    /// but for a chain whose first node's time is up.</summary>
    private bool StopPlayer(Source source)
    {
        if (source.Player is not Player player)
        {
            return true;
        }

        PruneNodes(player);
        foreach (Source node in player.Nodes)
        {
            if (node.NodeOf == player)
            {
                node.Engine.Stop();
                node.NodeOf = null;
            }
        }

        player.Nodes.Clear();
        bool linked = Now < player.PrimaryExpiry;
        EndPlayer(source);
        source.Endless = false;
        return linked;
    }

    /// <summary>Moves a voice's source and its chain's nodes.</summary>
    private static void SetFlat(Source source, Vector2 flat)
    {
        source.Flat = flat;
        if (source.Player is Player player)
        {
            foreach (Source node in player.Nodes)
            {
                if (node.NodeOf == player)
                {
                    node.Flat = flat;
                }
            }
        }
    }

    private Source? IdleEffect()
    {
        for (int i = 0; i < _effects.Count; i++)
        {
            // A source between its player's clips is still that player's.
            if (!_effects[i].Engine.IsPlaying && _effects[i].Player is not { Ended: false })
            {
                return _effects[i];
            }
        }

        return null;
    }

    // DK2 hands the mixer each source flat and relative to its listener point, the camera's focus (0x005678F0: x and y less
    // the listener's +0x4C/+0x50, the vertical slot 0), and QMixer's listener sits at the origin. The engine's listener is the
    // camera, above and behind that focus, so each placed source stands beside it at its flat offset from the focus and its
    // gain is the mapping's at that distance: the distance is DK2's, and the pan follows the camera's turn (ADR-0772).
    private void Place(Source source)
    {
        if (source.Mapping is not SoundDistanceMapping mapping || source.Flat is not Vector2 flat)
        {
            source.DistanceGain = 1f;
            source.PlaceEngine(null);
            return;
        }
        Vector2 offset = source.HeldOffset is Vector2 held ? held : ListenerFocus is Vector3 focus ? new Vector2(flat.X - focus.X, flat.Y - focus.Z) : Vector2.Zero;
        source.DistanceGain = mapping.Factor(offset.Length() * SoundDistanceMapping.UnitsPerTile);
        source.PlaceEngine(offset);
    }

    private SoundCategory Category(string name)
    {
        return _categories.Of(name);
    }

    /// <summary>Whether a category has an ambient group (<c>0x2EA</c>) with samples to play, whichever its player.</summary>
    public bool HasAmbience(string category)
    {
        return !string.IsNullOrEmpty(category) && Resolver(Category(category)).IsPlayable(new SoundId(0x2EA));
    }

    /// <summary>The service's ambient pass (<c>0x00609A30</c>): each emitter's category plays group <c>0x2EA</c> with its own voice,
    /// moved to the emitter's point while it plays and asked again once the sample ends (DK2's dead handle is dropped and the next
    /// scan builds the emitter again), and a category that has left the grid is stopped. DK2 stops it with a command carrying
    /// <c>0x46</c>; ours stops it at once (remake policy). <c>0x2EB</c> is not asked.</summary>
    public void UpdateAmbience(List<AmbienceGrid.Emitter> emitters)
    {
        _terrainBedsWanted.Clear();
        for (int i = 0; i < emitters.Count; i++)
        {
            AmbienceGrid.Emitter emitter = emitters[i];
            _terrainBedsWanted.Add(emitter.Category);
            if (!_terrainBeds.TryGetValue(emitter.Category, out SoundVoiceId voice))
            {
                _terrainBeds[emitter.Category] = voice = new SoundVoiceId(0x80000000u | (0x7Eu << 24) | (uint)_terrainBeds.Count);
            }

            if (_voices.TryGet(voice, out _, out Source? source) && source != null && Playing(source))
            {
                SetFlat(source, new Vector2(emitter.Position.X, emitter.Position.Z));
                Place(source);
                source.SetVolume(EffectGain(source));
            }
            else
            {
                Play(new SoundRequest(Category(emitter.Category), new SoundId(0x2EA), emitter.Position, voice));
            }
        }
        foreach (KeyValuePair<string, SoundVoiceId> entry in _terrainBeds)
        {
            if (!_terrainBedsWanted.Contains(entry.Key))
            {
                DropDecoding(entry.Value);
                if (_voices.Release(entry.Value) is Source bed && StopPlayer(bed))
                {
                    bed.Engine.Stop();
                }
            }
        }
    }

    /// <summary>DK2 replays a playing handle at its thing's position on each update of the thing (slot +0x30, which returns 0
    /// once the instance has ended): ours moves each playing voice to where its thing now is, once a frame. A looping voice
    /// whose thing has left the world is stopped, so no loop outlives its thing. Each playing placed source then follows the
    /// listener. Remake policy, not DK2's (Q678): the voice budget and fades are not copied from OpenKeeper.</summary>
    public void FollowVoices(WorldState world)
    {
        _voices.Voices(_live);
        for (int i = 0; i < _live.Count; i++)
        {
            SoundVoiceId voice = _live[i];
            if (!_voices.TryGet(voice, out _, out Source? source) || source == null)
            {
                continue;
            }

            if (source.FollowAnchor is Vector3 anchor)
            {
                SetAnchoredVolume(source, anchor);
            }
            else if (source.FollowsMusicSetting)
            {
                SetParameter(source, AnchoredVolume.ParameterId, (byte)_musicPercent);
            }

            VoiceLocator.Fate fate = VoiceLocator.Locate(world, voice, out float x, out _, out float z);
            if (fate == VoiceLocator.Fate.Gone)
            {
                if (!source.Endless)
                {
                    continue;
                }

                if (StopPlayer(source))
                {
                    source.Engine.Stop();
                }

                _voices.Release(voice);
            }
            else if (fate == VoiceLocator.Fate.Moves && Playing(source))
            {
                SetFlat(source, new Vector2(x, z));
            }
        }
        for (int i = 0; i < _effects.Count; i++)
        {
            Source source = _effects[i];
            if (!source.Engine.IsPlaying)
            {
                continue;
            }

            Place(source);
            source.SetVolume(EffectGain(source));
        }
    }

    private SoundResolver Resolver(SoundCategory category)
    {
        if (!_resolvers.TryGetValue(category, out SoundResolver? resolver))
        {
            SoundMaps maps = _assets.Maps(category);
            resolver = new SoundResolver(maps.Banks, maps.Effects);
            _resolvers.Add(category, resolver);
        }
        return resolver;
    }

    public void Dispose()
    {
        for (int i = 0; i < _effects.Count; i++)
        {
            _effects[i].Engine.Stop();
        }

        _speech.Engine.Stop();
        _music?.Stream.Dispose();
        _ambience?.Stream.Dispose();
        _music = _ambience = null;
    }

    /// <summary>A pooled engine source and what the mixer knows of its sound: its place, mapping and gains, and the last
    /// volume and offset handed to the engine, so a frame that changes nothing calls the engine for nothing.</summary>
    private sealed class Source
    {
        public Source(ISoundSource engine)
        {
            Engine = engine;
            DistanceGain = 1f;
            ItemGain = 1f;
        }

        private float _volume = float.NaN;
        private Vector2? _offset;
        private bool _placed;

        public ISoundSource Engine { get; }
        public bool Loop { get; set; }
        /// <summary>Whether the sound goes on until it is stopped (a repeat, or a stream or chain player): FollowVoices stops it
        /// when its thing is gone.</summary>
        public bool Endless { get; set; }
        /// <summary>The item's volume as a gain (<see cref="SoundPlayers.Gain"/>); kept when a voice's volume is refused.</summary>
        public float ItemGain { get; set; }
        /// <summary>The continuing player this source is the voice of, or null.</summary>
        public Player? Player { get; set; }
        /// <summary>The chain this source plays a linked node of, or null.</summary>
        public Player? NodeOf { get; set; }
        /// <summary>When this source's chain node is unlinked (<see cref="NodeExpiry"/>).</summary>
        public long NodeExpiry { get; set; }
        public SoundDistanceMapping? Mapping { get; set; }
        public Vector2? Flat { get; set; }
        /// <summary>The offset from the listener a voice keeps from its request (<see cref="SoundRequest.HoldsOffset"/>), or null.</summary>
        public Vector2? HeldOffset { get; set; }
        /// <summary>The item and the parameters its volume and pitch were picked by.</summary>
        public SoundItem? Item { get; set; }
        public SoundParameters Parameters { get; set; }
        public Vector3? FollowAnchor { get; set; }
        /// <summary>Its volume is the music setting, wherever the camera is (<see cref="SoundRequest.AtMusicSetting"/>).</summary>
        public bool FollowsMusicSetting { get; set; }
        public float DistanceGain { get; set; }
        /// <summary>The volume-class mask of the event its sound came from (<see cref="SoundEvent.Mask"/>).</summary>
        public byte Mask { get; set; }
        /// <summary>A queued sound (group flag bit 0) started from its decode: admitted when asked for, it plays at its level
        /// whatever the switches say until the class stop catches it.</summary>
        public bool Admitted { get; set; }

        public void SetVolume(float volume)
        {
            if (volume == _volume)
            {
                return;
            }

            _volume = volume;
            Engine.SetVolume(volume);
        }

        public void PlaceEngine(Vector2? offset)
        {
            if (_placed && offset == _offset)
            {
                return;
            }

            _placed = true;
            _offset = offset;
            Engine.Place(offset);
        }
    }

    /// <summary>A voice drawn and waiting for its clip's decode: its sample, and for a chain node its own draws.</summary>
    private readonly record struct PendingVoice(ResolvedSound Reference, int Volume, int Pitch, uint Delay, SoundItem Item);

    /// <summary>A voice's player past its first clip (<see cref="SoundPlayerKind"/>): what it plays next and when.</summary>
    private sealed class Player
    {
        public Player(in SoundPlan plan, in SoundRequest request, SoundResolver resolver, long nextAt, bool looping)
        {
            Looping = looping;
            Kind = plan.Kind;
            Group = plan.Group;
            Picker = plan.Picker;
            Request = request;
            Resolver = resolver;
            NextAt = nextAt;
            _index = IndexOf(plan.Group, plan.Item);
            _wraps = (SoundPlayers.FlagsOf(plan.Group) & 0x08) != 0;
        }

        private int _index;
        private readonly bool _wraps;
        public SoundPlayerKind Kind { get; }
        public SoundGroup Group { get; }
        public MusicSegmentPicker? Picker { get; }
        public SoundRequest Request { get; }
        public SoundResolver Resolver { get; }
        public long NextAt { get; set; }
        /// <summary>When the first node (the voice's own source) is unlinked; never for the other players.</summary>
        public long PrimaryExpiry { get; init; }
        /// <summary>The group's <c>0x08</c>: chain nodes keep BindVoice's repeat.</summary>
        public bool Looping { get; }
        public PendingVoice? Pending { get; set; }
        public List<Source> Nodes { get; } = new List<Source>();
        public bool Ended { get; set; }

        /// <summary><c>0x00616680</c>: the next item in stored order; past the last, the end, or the first again while the
        /// group's flag <c>0x08</c> is set.</summary>
        public SoundItem? NextInSequence()
        {
            if (_index + 1 < Group.Items.Count)
            {
                return Group.Items[++_index];
            }

            if (!_wraps || Group.Items.Count == 0)
            {
                return null;
            }

            _index = 0;
            return Group.Items[0];
        }

        private static int IndexOf(SoundGroup group, SoundItem item)
        {
            for (int i = 0; i < group.Items.Count; i++)
            {
                if (ReferenceEquals(group.Items[i], item))
                {
                    return i;
                }
            }

            return 0;
        }
    }

    private sealed class LinkedChannel
    {
        public LinkedChannel(ISoundStream stream, PcmAudioQueue samples, MusicSegmentPicker picker, SoundResolver resolver)
        {
            Stream = stream;
            Samples = samples;
            Picker = picker;
            Resolver = resolver;
        }

        public ISoundStream Stream { get; }
        public PcmAudioQueue Samples { get; }
        public MusicSegmentPicker Picker { get; }
        public SoundResolver Resolver { get; }
        /// <summary>The segment picked and waiting for its decode, and its gain.</summary>
        public ResolvedSound? Decoding { get; set; }
        public float DecodingGain { get; set; }
    }
}
