// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The slap reaction's live-clip completion (Q1397's 0046F1F0 arm): action 19 ends on its clip's
/// first wrap poll, one turn earlier than the computed deadline, which survives only as the ActionUntilTick
/// compatibility marker the poll never reads (slap-states.md, ADR-0401).</summary>
public class SlapClipCompletionTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Goblin = Dk2TerrainFixture.GoblinCreatureId;
    private const int PhaseOne = 4096;   // the action clock's phase unit: 1/4096 of a segment

    private static GameDatabase Db(bool clip)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (clip)
        {
            // The fixture's recoil: 20 frames at 20 a second in art slot 4, which action 19 plays.
            slots[SlapRules.ReactionArtSlot] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        }
        // The possession the interruption regression casts: the record's spell 2 and its ProcessType-26 shot.
        var spell = new KeeperSpellDef
        {
            Name = "Possession", KeeperSpellId = PossessionRules.SpellId, ManaCost = 500,
            ManaUpkeepPerSecond = 25, ShotTypeId = 32, BonusShotTypeId = 32,
            CooldownRaw = 0, LocationSelector = 5, TargetSelector = 6,
        };
        var shot = new ShotDef(new byte[239])
        {
            Name = "Possess Creature", MeshResource = basis.Shots[4].MeshResource,
            Light = basis.Shots[4].Light, SoundCategory = "", ShotId = 32,
            Speed = 2048, Radius = 819, Health = 1, Flags = 6,
            ShotProcessFlags = 4, CollideType = 1, ProcessType = 26,
        };
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Goblin ? c with { ArtSlots = slots } : c),
            basis.Variables, [spell], objects: basis.Objects.Values, shots: basis.Shots.Values.Append(shot));
    }

    private static (GameSimulation Sim, CreatureState Goblin, ListEventSink Sink) Start(GameDatabase db)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        world.Player(Keeper).Mana = 1500;
        world.SetAvailability(Keeper, AvailabilityKind.Spell, PossessionRules.SpellId, 3);
        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 7, [new KeeperSpellSystem(), new ShotSystem(), new PossessionSystem(), new HandSystem(), new CreatureStatusSystem()]);
        sim.ObserveWith(sink);
        return (sim, goblin, sink);
    }

    /// <summary>How many turns after the reaction's entry the clip's first wrap poll ends it, from the clip's
    /// own data: the install's rate, the first advance that wraps, then the poll's turn. A rate-zero install
    /// (no clip) ends at its first poll, the install turn plus one.</summary>
    private static int EndAge(CreatureDef definition)
    {
        CreatureAnimationTiming art = definition.ArtSlot(SlapRules.ReactionArtSlot);
        if (art.ResourceType != 6 || art.FrameCount == 0 || art.FramesPerSecond == 0)
        {
            return 2;
        }

        int duration = art.FrameCount * PhaseOne / art.FramesPerSecond;
        int rate = Math.Min(PhaseOne - 1, (PhaseOne * PhaseOne) / (duration * SimulationTiming.OriginalTicksPerGameSecond));
        int wraps = PhaseOne / rate + (PhaseOne % rate == 0 ? 0 : 1);
        return wraps + 1;
    }

    [Fact]
    public void TheReactionEndsOnTheClipsFirstWrapPoll_OneTurnBeforeTheComputedDeadline()
    {
        GameDatabase db = Db(clip: true);
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(db);
        CreatureDef definition = db.CreatureById(Goblin);
        int endAge = EndAge(definition);
        int hold = AnimationTimingRules.CountedHoldTicks(definition, SlapRules.ReactionArtSlot, 0);
        Assert.Equal(endAge, hold);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        long entered = goblin.StateEnteredTick;
        sim.Tick();   // age 1: action 19 begins with its clip (0x0046F21D)
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        for (int i = 0; i < endAge - 2; i++)   // ages 2 to endAge-1: the clip runs, wrapping at the last
        {
            sim.Tick();
            Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        }
        Assert.True((goblin.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);   // the wrap: one turn before the end
        long until = goblin.ActionUntilTick;   // the compatibility marker, still unexpired at the end
        Assert.Equal(entered + 1 + hold, until);
        sim.Tick();   // age endAge: the poll (0x00496AA0) ends the action on the wrap
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(entered + endAge, sim.CurrentTick.Value - 1);
        Assert.Equal(until, sim.CurrentTick.Value);   // the marker expires one turn after the end: the end was the poll's, not the marker's
        Assert.Equal(1, sim.World.Player(Keeper).SlapCount);
        Assert.Contains(sink.Events, e => e.Kind == "slap_reaction");
    }

    [Fact]
    public void AReslapWhileTheClipRunsKeepsItsEntryAndEndsWhereTheClipWraps()
    {
        GameDatabase db = Db(clip: true);
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(db);
        int endAge = EndAge(db.CreatureById(Goblin));

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        long entered = goblin.StateEnteredTick;
        sim.Run(endAge - 3);   // ages 1 to endAge-3: the clip runs, not yet wrapped
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.Equal(ActionAnimationFlags.None, goblin.ActionAnimationFlags & (ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped));
        int health = goblin.Health;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));   // the re-slap
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.Equal(entered, goblin.StateEnteredTick);   // no restart: the running clip is kept (0x004967BA)
        Assert.True(goblin.Health < health);
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);   // the sound gate stays shut
        Assert.Equal(2, sim.World.Player(Keeper).SlapCount);

        sim.Run(endAge - 3);   // the clip wraps and its poll ends it where the first one did
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(entered + endAge, sim.CurrentTick.Value - 1);
    }

    [Fact]
    public void AReslapOnTheWrapTurnKeepsItsEntryAndEndsOnTheWrapPoll()
    {
        GameDatabase db = Db(clip: true);
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(db);
        int endAge = EndAge(db.CreatureById(Goblin));

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        long entered = goblin.StateEnteredTick;
        sim.Run(endAge - 2);   // ages 1 to endAge-2: the clip runs, not yet wrapped
        Assert.Equal(ActionAnimationFlags.None, goblin.ActionAnimationFlags & (ActionAnimationFlags.Complete | ActionAnimationFlags.Wrapped));
        int health = goblin.Health;

        // The re-slap lands on the wrap turn: the clip is still mid-play when the probe runs, and the
        // turn's advance wraps it after the handler. No restart, no second cry, the end is the wrap's poll.
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.Equal(entered, goblin.StateEnteredTick);
        Assert.True(goblin.Health < health);
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);
        Assert.True((goblin.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);   // this tick's advance wrapped the clip

        sim.Tick();   // the wrap's poll ends it
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(entered + endAge, sim.CurrentTick.Value - 1);
    }

    [Fact]
    public void AReslapOnTheEndTurnCriesAndEndsOnePollAfterTheKeptWrap()
    {
        GameDatabase db = Db(clip: true);
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(db);
        int endAge = EndAge(db.CreatureById(Goblin));

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        long entered = goblin.StateEnteredTick;
        sim.Run(endAge - 1);   // ages 1 to endAge-1: the last turn wraps the clip
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.True((goblin.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);

        // The re-slap lands on the end turn, before the poll that would end the first reaction: the probe
        // sees the wrapped clip, so the re-slap takes a fresh entry and cries again. The start turn's begin
        // keeps the wrapped looping clip (0x004967CC-DC retains a matching art while the loop stays set, even
        // wrapped; EndAction 0x00496D3E-74 clears the action block, not the clip flags), so the kept wrap
        // ends it one poll later, at the new entry plus two.
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.Equal(entered + endAge, goblin.StateEnteredTick);
        Assert.Equal(2, sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped));

        sim.Tick();   // the start turn: the wrapped looping clip is kept (0x004967CC-DC)
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.True((goblin.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);

        sim.Tick();   // the kept wrap's poll ends it
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal(entered + endAge + 2, sim.CurrentTick.Value - 1);
    }

    [Fact]
    public void APossessionLeftMidRecoilKeepsTheFiniteMarkerUntilItExpires()
    {
        GameDatabase db = Db(clip: true);
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(db);
        int hold = AnimationTimingRules.CountedHoldTicks(db.CreatureById(Goblin), SlapRules.ReactionArtSlot, 0);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        long entered = goblin.StateEnteredTick;
        sim.Run(2);   // ages 1 to 2: the clip runs, not yet wrapped
        long until = goblin.ActionUntilTick;
        Assert.Equal(entered + 1 + hold, until);
        Assert.True(CreatureCurrentAction.IsRunning(goblin, sim.CurrentTick));

        // The public interruption: possess the recoiling creature through the spell, leave it before the wrap.
        sim.Tick(InputFrame.Of(new CastSpellOnCreatureCommand(Keeper, PossessionRules.SpellId, goblin.Id)));
        Assert.True(goblin.Possessed);
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);

        sim.Tick(InputFrame.Of(new LeavePossessionCommand(Keeper)));
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.False(goblin.Possessed);
        Assert.Equal(until, goblin.ActionUntilTick);   // the previous implementation's leave kept the finite marker too
        Assert.True(CreatureCurrentAction.IsRunning(goblin, sim.CurrentTick));   // stranded on the idle off-state
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);   // no second cry

        // The marker expires on its own tick, as the previous implementation's did; no earlier off-state clearing is required.
        long remaining = until - sim.CurrentTick.Value;
        Assert.True(remaining >= 1);
        sim.Run((int)remaining);
        Assert.False(CreatureCurrentAction.IsRunning(goblin, sim.CurrentTick));
    }

    [Fact]
    public void ACreatureWithoutARecoilClipEndsAtItsFirstPoll()
    {
        GameDatabase db = Db(clip: false);
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(db);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        sim.Tick();   // age 1: the install leaves rate zero (0x00496700)
        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.Equal(0, goblin.ActionAnimationRate);
        sim.Tick();   // age 2: the first poll ends it — the rate-zero install's poll, not the marker
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
        Assert.Equal((0, 0), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY));
        Assert.Contains(sink.Events, e => e.Kind == "slap_reaction");
    }
}
