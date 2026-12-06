// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public sealed class WorldSoundTests
{
    [Theory]
    [InlineData(223)]
    [InlineData(214)]
    public void CreatureEventKeepsItsBankGroupPositionAndVoiceAfterCreatureRemoval(ushort group)
    {
        var events = new ListEventSink();
        var director = new WorldSoundDirector(events);
        director.Emit(Sound(SoundSourceId.Of(new CreatureId(42)), "CREATURE_GOBLIN", (ThingSoundEvent)group));
        Assert.True(director.TryTake(out SoundRequest sound));
        Assert.Equal("creature_goblin", sound.Category.Name);
        Assert.Equal((uint)group, sound.Id.Value);
        Assert.Equal(new Vector3(2, 1, -3), sound.World);   // where DungeonScene.Ground draws (2, 3) at height 1
        Assert.Equal(0x8000002Au, sound.Voice.Value);
        Assert.False(director.TryTake(out _));
        Assert.Single(events.Events);
    }

    [Fact]
    public void ThingsOfDifferentKindsWithTheSameIdKeepSeparateVoices()
    {
        const ushort doorFixtureEvent = 0xC4; // The fixture reuses the object's event value to exercise source identity.
        var director = new WorldSoundDirector();
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Creature, 7), "CREATURE_IMP", ThingSoundEvent.BattleCall));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Object, 7), "OBJECT_GOLD", ThingSoundEvent.Dropped));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Door, 7), "DOOR_WOOD", (ThingSoundEvent)doorFixtureEvent));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Room, 7), "ROOM_DUNGEON_HEART", ThingSoundEvent.HeartDamaged));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Player, 7), "ROOM_DUNGEON_HEART", ThingSoundEvent.HeartCollapsed));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Shot, 7), "SPELL_FIREBALL", ThingSoundEvent.SpellCast));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.ShotSecond, 7), "SPELL_FIREBALL", ThingSoundEvent.ShotMadeSecond));   // a shot's second handle
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Tremor, 7), "KEEPER_SPELL_TREMOR", ThingSoundEvent.TremorStarted));
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Corpse, 7), "OBJECT_FLIES", ThingSoundEvent.CorpseDestroyed));
        Assert.True(director.TryTake(out SoundRequest creature));
        Assert.True(director.TryTake(out SoundRequest gold));
        Assert.True(director.TryTake(out SoundRequest door));
        Assert.True(director.TryTake(out SoundRequest room));
        Assert.True(director.TryTake(out SoundRequest player));
        Assert.True(director.TryTake(out SoundRequest shot));
        Assert.True(director.TryTake(out SoundRequest shotSecond));
        Assert.True(director.TryTake(out SoundRequest tremor));
        Assert.True(director.TryTake(out SoundRequest corpse));
        Assert.Equal("object_gold", gold.Category.Name);
        SoundVoiceId[] voices = [creature.Voice, gold.Voice, door.Voice, room.Voice, player.Voice, shot.Voice, shotSecond.Voice, tremor.Voice, corpse.Voice];
        Assert.Equal(9, voices.Distinct().Count());   // the room's handle and the player's, a shot's two, a tremor slot's and a body's are different voices
        Assert.DoesNotContain(SoundVoiceId.None, voices);
    }

    [Fact]
    public void ARequestDK2MakesWithHandleZeroCarriesNoVoice()
    {
        var director = new WorldSoundDirector();
        var request = new ThingSoundRequest(SoundSourceId.Of(new CreatureId(5)), "CREATURE_IMP", ThingSoundEvent.PickedUp,
            new FpPosition3(new Fp32(4096), new Fp32(8192), new Fp32(4096)), Voiced: false);
        director.Emit(new SimEvent(default, "test", "thing_sound", "") { ThingSound = request });
        Assert.True(director.TryTake(out SoundRequest sound));
        Assert.Equal(SoundVoiceId.None, sound.Voice);
        Assert.Equal(new Vector3(1, 1, -2), sound.World);
    }

    [Fact]
    public void ATileSoundIsPlayedAtItsCentreOnTheGroundWithNoVoice()
    {
        var director = new WorldSoundDirector();
        director.Emit(new SimEvent(default, "test", "thing_sound", "")
        {
            ThingSound = new ThingSoundRequest(new SoundSourceId(SoundSourceKind.Terrain, 91), "TERRAIN_ROCK", ThingSoundEvent.TileBroken,
                new FpPosition3(new Fp32(0x1800), new Fp32(0x2800), new Fp32(0)), Voiced: false),
        });
        Assert.True(director.TryTake(out SoundRequest sound));
        Assert.Equal("terrain_rock", sound.Category.Name);
        Assert.Equal(0xF4u, sound.Id.Value);
        Assert.Equal(new Vector3(1.5f, 0, -2.5f), sound.World);
        Assert.Equal(SoundVoiceId.None, sound.Voice);
    }

    [Theory]
    [InlineData(3, 3, true)]
    [InlineData(3, 4, false)]
    [InlineData(3, null, false)]
    public void ARequestMarkedForTheLocalPlayersOwnThingPlaysOnlyForThatViewer(byte owner, int? viewer, bool plays)
    {
        var director = new WorldSoundDirector(null, viewer is int v ? new PlayerId((byte)v) : null);
        director.Emit(new SimEvent(default, "test", "thing_sound", "")
        {
            ThingSound = new ThingSoundRequest(new SoundSourceId(SoundSourceKind.Room, 7), "ROOM_DUNGEON_HEART", ThingSoundEvent.HeartOpened,
                new FpPosition3(new Fp32(0x1800), new Fp32(0x1800), new Fp32(0x1000)), Voiced: false, ViewerOnlyFor: new PlayerId(owner)),
        });
        Assert.Equal(plays, director.TryTake(out _));
    }

    /// <summary>Horny's readiness voice goes through the manager's slot +0x24, which takes no position: no place, no volume anchor, no voice.</summary>
    [Fact]
    public void ANonpositionalRequestCarriesNoPlaceAnchorOrVoice()
    {
        var director = new WorldSoundDirector(null, new PlayerId(4));
        director.Emit(new SimEvent(default, "test", "thing_sound", "")
        {
            ThingSound = new ThingSoundRequest(new SoundSourceId(SoundSourceKind.Player, 3), "SPEECH_HORNY", (ThingSoundEvent)1,
                default, Voiced: false, Nonpositional: true),
        });
        Assert.True(director.TryTake(out SoundRequest sound));
        Assert.Equal("speech_horny", sound.Category.Name);
        Assert.Equal(1u, sound.Id.Value);
        Assert.Null(sound.World);
        Assert.Null(sound.VolumeAnchor);
        Assert.Equal(SoundVoiceId.None, sound.Voice);
    }

    /// <summary>The flies voice is the body's own, apart from the creature's.</summary>
    [Fact]
    public void ACorpsesFliesVoiceIsTheBodysOwn()
    {
        var director = new WorldSoundDirector();
        director.Emit(Sound(new SoundSourceId(SoundSourceKind.Corpse, 7), "OBJECT_FLIES", ThingSoundEvent.CorpseFlies));
        Assert.True(director.TryTake(out SoundRequest flies));
        Assert.Equal(0x8000_0000u | ((uint)SoundSourceKind.Corpse << 24) | 7u, flies.Voice.Value);
        Assert.Equal(0x152u, flies.Id.Value);
    }

    [Fact]
    public void ARequestWithoutACategoryPlaysNothing()
    {
        var director = new WorldSoundDirector();
        director.Emit(Sound(SoundSourceId.Of(new CreatureId(1)), "", ThingSoundEvent.Sacked));
        Assert.False(director.TryTake(out _));
    }

    /// <summary>DK2 tests bit 0 of a global counter, then adds one, for every chicken step it offers (<c>0x0049FA70</c>,
    /// <c>0x0049FA9B</c>): the first is silent, the second plays, and so on; other requests do not count.</summary>
    [Fact]
    public void AnAlternatingRequestPlaysOnEverySecondOfferStartingWithTheSecondAndOthersDoNotCount()
    {
        var director = new WorldSoundDirector();
        var chicken = new SoundSourceId(SoundSourceKind.Object, 5);
        SimEvent Step()
        {
            return new SimEvent(default, "test", "thing_sound", "")
            {
                ThingSound = new ThingSoundRequest(chicken, "OBJECT_CHICKEN", ThingSoundEvent.ChickenStep, new FpPosition3(new Fp32(0), new Fp32(0), new Fp32(0)), Alternating: true),
            };
        }

        var played = new List<bool>();
        for (int i = 0; i < 4; i++)
        {
            director.Emit(Step());
            played.Add(director.TryTake(out _));
            director.Emit(Sound(new SoundSourceId(SoundSourceKind.Creature, 1), "CREATURE_IMP", ThingSoundEvent.BattleCall));
            Assert.True(director.TryTake(out _));   // an ordinary request always plays and never moves the counter
        }
        Assert.Equal([false, true, false, true], played);
    }

    private static SimEvent Sound(SoundSourceId source, string category, ThingSoundEvent sound)
    {
        return new SimEvent(default, "test", "thing_sound", "")
        {
            ThingSound = new ThingSoundRequest(source, category, sound, new FpPosition3(new Fp32(8192), new Fp32(12288), new Fp32(4096))),
        };
    }
}
