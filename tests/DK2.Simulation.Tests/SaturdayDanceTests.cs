// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.IO;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>The Saturday-night dance: the clock <c>0x0050A850</c>, the kick <c>0x004C5780</c>, state 158 <c>0x004576E0</c> and the
/// Heart's music <c>0x004D9F87</c> (Q571, ADR-0860).</summary>
public sealed class SaturdayDanceTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const byte FighterId = 90, WorkerId = 91;
    private const byte DanceArt = 28, CheerArt = 8;
    private const int ClipTurns = 8;
    private static readonly TilePos At = new TilePos(5, 5);
    private static readonly PlayerId Host = new PlayerId(Keeper);

    private static InputFrame Clock(byte weekday, byte hour, byte minute, byte second)
    {
        return InputFrame.Of(new HostClockCommand(Host, weekday, hour, minute, second));
    }

    private static InputFrame Begin()
    {
        return Clock(6, 0, 58, 1);
    }

    private static InputFrame End()
    {
        return Clock(6, 1, 0, 0);
    }

    [Theory]
    [InlineData(6, 0, 57, 59, false)]
    [InlineData(6, 0, 58, 0, true)]
    [InlineData(6, 0, 59, 59, true)]
    [InlineData(6, 1, 0, 0, false)]
    [InlineData(6, 1, 58, 0, false)]
    [InlineData(6, 12, 58, 0, false)]
    [InlineData(0, 0, 58, 0, false)]
    [InlineData(5, 0, 59, 0, false)]
    public void OnlyTheLastTwoMinutesOfSaturdaysFirstHourSetTheFlag(byte weekday, byte hour, byte minute, byte second, bool on)
    {
        (GameDatabase db, WorldState world) = Open();
        world.SaturdayDance = !on;

        new GameSimulation(db, world, 1, [new HostClockSystem()]).Tick(Clock(weekday, hour, minute, second));

        Assert.Equal(on, world.SaturdayDance);
    }

    /// <summary>Game mode 3 returns before the flag is cleared (<c>0x0050A858</c>).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiplayerNeverTouchesTheFlag(bool before)
    {
        (GameDatabase db, WorldState world) = Open(mode: GameMode.Multiplayer);
        world.SaturdayDance = before;

        new GameSimulation(db, world, 1, [new HostClockSystem()]).Tick(before ? End() : Clock(6, 0, 58, 0));

        Assert.Equal(before, world.SaturdayDance);
        Assert.Empty(world.Messages.Entries);
    }

    /// <summary>Message 98, to the local player alone, from 00:58:00 itself; its row allows no duplicates, so the other turns of
    /// that second leave the one record.</summary>
    [Fact]
    public void TheMessageIsPostedInTheFirstSecondOnly()
    {
        (GameDatabase db, WorldState world) = Open();
        var sim = new GameSimulation(db, world, 1, [new HostClockSystem()]);

        sim.Tick(Clock(6, 0, 58, 1));
        sim.Tick(Clock(6, 0, 59, 0));
        Assert.Empty(world.Messages.Entries);

        for (int i = 0; i < 4; i++)
        {
            sim.Tick(Clock(6, 0, 58, 0));
        }

        PlayerMessage posted = Assert.Single(world.Messages.Entries);
        Assert.Equal((PlayerMessageKind.SaturdayDance, Keeper), (posted.Kind, posted.PlayerId.Value));
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(240), posted.Timeout);
    }

    /// <summary>Each turn of 00:58:00 asks: once the record has run out, the next one posts another.</summary>
    [Fact]
    public void EachTurnOfTheFirstSecondAsksForTheMessage()
    {
        (GameDatabase db, WorldState world) = Open();
        var sim = new GameSimulation(db, world, 1, [new HostClockSystem()]);
        sim.Tick(Clock(6, 0, 58, 0));
        uint first = Assert.Single(world.Messages.Entries).Id;
        sim.Run(SimulationTiming.TicksFromSeconds(240) + 2);
        Assert.Empty(world.Messages.Entries);

        sim.Tick(Clock(6, 0, 58, 0));

        Assert.NotEqual(first, Assert.Single(world.Messages.Entries).Id);
    }

    /// <summary>In the whole game: the flag is read before the creatures and the kick comes after them, so the first turn ends with
    /// everyone in 158 and no dance begun; the next begins it, and it goes on, clip after clip.</summary>
    [Fact]
    public void AFighterAndAWorkerAreKickedAfterTheirTurnAndDanceFromTheNext()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        CreatureState worker = world.SpawnCreature(db, WorkerId, Rival, new TilePos(8, 5));
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Tick();

        sim.Tick(Begin());

        foreach (CreatureState c in new[] { fighter, worker })
        {
            Assert.Equal((SaturdayDanceRules.DancingState, CreatureActivity.Dancing), (c.Dk2StateId, c.Activity));
            Assert.Equal(IdleActionId.None, c.IdleAction);
        }

        (int x, int y) = (fighter.PosX, fighter.PosY);
        sim.Tick();
        Assert.Equal((IdleActionId.Dance, IdleActionId.Dance), (fighter.IdleAction, worker.IdleAction));
        Assert.Equal(DanceArt, fighter.ActionArtSlot);
        int begun = 1;
        byte plays = fighter.ActionCount;
        for (int i = 0; i < ClipTurns * 6; i++)
        {
            sim.Tick();
            Assert.Equal(SaturdayDanceRules.DancingState, fighter.Dk2StateId);
            Assert.Equal(SaturdayDanceRules.DancingState, worker.Dk2StateId);
            Assert.Equal(IdleActionId.Dance, fighter.IdleAction);
            begun += fighter.ActionCount > plays ? 1 : 0;
            plays = fighter.ActionCount;
        }

        Assert.Equal(1 + (ClipTurns * 6 / (ClipTurns + 1)), begun);   // a clip, then the turn that sees its end and the next begun
        Assert.Equal((x, y), (fighter.PosX, fighter.PosY));
    }

    /// <summary>The flag is clear before the creatures of the turn that reads 01:00:00, so they stop in it.</summary>
    [Fact]
    public void AtOneTheyStopInTheSameTurn()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Tick(Begin());
        sim.Run(3);
        Assert.Equal(SaturdayDanceRules.DancingState, fighter.Dk2StateId);

        sim.Tick(End());

        Assert.NotEqual(SaturdayDanceRules.DancingState, fighter.Dk2StateId);
        sim.Run(ClipTurns * 2);
        Assert.NotEqual(SaturdayDanceRules.DancingState, fighter.Dk2StateId);
        Assert.NotEqual(IdleActionId.Dance, fighter.IdleAction);
    }

    /// <summary>The command of the turn is applied after the others of it, wherever it stands among them.</summary>
    [Fact]
    public void TheClockIsReadAfterTheTurnsOtherCommands()
    {
        IReadOnlyList<ISimulationSystem> order = SimulationSystems.Default();
        int At(Type type)
        {
            return order.ToList().FindIndex(s => s.GetType() == type);
        }

        Assert.True(At(typeof(PossessionSystem)) < At(typeof(HostClockSystem)));
        Assert.True(At(typeof(KeeperSpellSystem)) < At(typeof(HostClockSystem)));
        Assert.True(At(typeof(HostClockSystem)) < At(typeof(CreatureUpdateSystem)));
        Assert.True(At(typeof(RoomTickSystem)) < At(typeof(SaturdayDanceKickSystem)));
        Assert.True(At(typeof(SaturdayDanceKickSystem)) < At(typeof(PlayerNotificationSystem)));
    }

    /// <summary>A fighter leaves its fight: the category's leave hook lets its target go.</summary>
    [Fact]
    public void AFightIsLeft()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        CreatureState enemy = world.SpawnCreature(db, FighterId, Rival, new TilePos(6, 5));
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        for (int i = 0; i < 40 && !(CombatRules.IsFighting(fighter) && CombatRules.IsFighting(enemy)); i++)
        {
            sim.Tick();
        }

        Assert.True(CombatRules.IsFighting(fighter) && CombatRules.IsFighting(enemy));
        sim.Tick(Begin());
        sim.Run(4);
        (int mine, int theirs) = (fighter.Health, enemy.Health);
        sim.Run(40);

        Assert.Equal((SaturdayDanceRules.DancingState, SaturdayDanceRules.DancingState), (fighter.Dk2StateId, enemy.Dk2StateId));
        Assert.True(fighter.Health >= mine && enemy.Health >= theirs);
    }

    /// <summary>The kick leaves group 1 (here 115, a captive's), a held creature, whose state never changes in the hand, and a body.</summary>
    [Fact]
    public void ACaptiveAHeldOneAndABodyAreLeftAlone()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState captive = world.SpawnCreature(db, FighterId, Keeper, At);
        captive.Dk2StateId = PrisonRules.DecidingState;
        CreatureState held = world.SpawnCreature(db, FighterId, Keeper, At);
        held.Dk2StateId = HandRules.HeldState;
        held.InHand = true;
        CreatureState body = world.SpawnCreature(db, FighterId, Keeper, At);
        CreatureDeathRules.BecomeCorpse(world, db, body);
        CreatureState idle = world.SpawnCreature(db, FighterId, Keeper, At);
        world.SaturdayDance = true;

        new GameSimulation(db, world, 1, [new SaturdayDanceKickSystem()]).Tick();

        Assert.Equal(PrisonRules.DecidingState, captive.Dk2StateId);
        Assert.Equal(HandRules.HeldState, held.Dk2StateId);
        Assert.True(CreatureDeathRules.IsCorpse(body));
        Assert.Equal(SaturdayDanceRules.DancingState, idle.Dk2StateId);
    }

    /// <summary>The kick takes the dying too, but the head of their next update makes them fall again (<c>0x00488A5E</c>): they lie
    /// through the dance, turned each turn, with the countdown standing, and go on dying after it. They collapse once.</summary>
    [Fact]
    public void ADyingOneNeverDancesAndItsCountdownStandsStill()
    {
        (GameDatabase db, WorldState world) = Open();
        for (int i = 0; i < 9; i++)
        {
            world.Tile(At.X - 1 + (i % 3), At.Y - 1 + (i / 3)).TerrainId = Dk2TerrainFixture.DirtPath;
        }

        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.ObserveWith(events);
        (fighter.Health, fighter.CollapseDue) = (0, true);
        for (int i = 0; i < 400 && fighter.DyingTicks < 10; i++)
        {
            sim.Tick();
        }

        Assert.Equal(10, fighter.DyingTicks);
        sim.Tick(Begin());
        int lain = fighter.DyingTicks;
        Assert.Equal(11, lain);   // the kick comes after the turn's own count
        var headings = new HashSet<int>();
        for (int i = 0; i < 40; i++)
        {
            sim.Tick();
            Assert.True(CreatureDeathRules.IsDying(fighter));
            Assert.Equal((lain, 0), (fighter.DyingTicks, fighter.Health));
            Assert.NotEqual(IdleActionId.Dance, fighter.IdleAction);
            headings.Add(fighter.Heading);
        }

        Assert.True(headings.Count > 10);
        GameSimulation loaded = WorldSnapshot.Read(new MemoryStream(WorldSnapshot.ToBytes(sim)), db, SimulationSystems.Default());
        sim.Tick(End());   // falls a last time
        loaded.Tick(End());
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.Equal((lain, CreatureDeathRules.DyingState), (fighter.DyingTicks, fighter.Dk2StateId));
        int heading = fighter.Heading;
        sim.Run(5);
        Assert.Equal((lain + 5, heading), (fighter.DyingTicks, fighter.Heading));
        Assert.Single(events.Events, e => e.Kind == "creature_collapsed");
    }

    /// <summary>The entry clears the handler's word (<c>0x00459623</c>), so a body sinking in a Combat Pit starts over.</summary>
    [Fact]
    public void FallingAgainBreaksOffThePitsTransport()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        (fighter.Health, fighter.Dk2StateId, fighter.DyingTicks) = (0, CreatureDeathRules.DyingState, 7);
        (fighter.PitTransportPhase, fighter.KickedWhileDying) = (PitTransportPhase.Sinking, true);
        var sim = new GameSimulation(db, world, 1, [new CreatureUpdateSystem(new SaturdayDanceStep())]);

        sim.Tick();

        Assert.Equal((CreatureDeathRules.FallingState, PitTransportPhase.None, 7),
            (fighter.Dk2StateId, fighter.PitTransportPhase, fighter.DyingTicks));
        ulong before = sim.StateHash();
        fighter.KickedWhileDying = true;
        Assert.NotEqual(before, sim.StateHash());
    }

    /// <summary>A rescue between the kick and the next update ends the dying, and the fall with it.</summary>
    [Fact]
    public void OneNoLongerDyingDoesNotFallAgain()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        fighter.KickedWhileDying = true;

        new GameSimulation(db, world, 1, [new CreatureUpdateSystem(new SaturdayDanceStep())]).Tick();

        Assert.Equal((CreatureStateMachine.Idle, false), (fighter.Dk2StateId, fighter.KickedWhileDying));
    }

    /// <summary>The player's frame ends before the kick once the player has won or lost (<c>0x004B9759</c>); the others' go on.</summary>
    [Theory]
    [InlineData(PlayerStatus.Won)]
    [InlineData(PlayerStatus.Lost)]
    public void ThePlayerWhoseGameIsOverKicksNobody(byte status)
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState over = world.SpawnCreature(db, FighterId, Keeper, At);
        CreatureState playing = world.SpawnCreature(db, FighterId, Rival, At);
        CreatureState neutral = world.SpawnCreature(db, FighterId, PlayerIds.Neutral, At);
        world.Player(Host).Status = status;
        world.SaturdayDance = true;

        new GameSimulation(db, world, 1, [new SaturdayDanceKickSystem()]).Tick();

        Assert.Equal((CreatureStateMachine.Idle, SaturdayDanceRules.DancingState, SaturdayDanceRules.DancingState),
            (over.Dk2StateId, playing.Dk2StateId, neutral.Dk2StateId));
    }

    /// <summary>World option bit 2, which trigger action 51 clears, ends every player's frame first (<c>0x004B974C</c>).</summary>
    [Fact]
    public void WithTheTimerSpeechOffNobodyIsKicked()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        world.SaturdayDance = true;
        TriggerRecord action = new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = 0xFFFF, Type = 51,
            Parameters = new Dictionary<string, long>
            {
                ["Available"] = 0, ["Unreached_0001"] = 0, ["Unreached_0002"] = 0, ["Unreached_0004"] = 0,
            },
        };

        new GameSimulation(db, world, 1, [new SaturdayDanceKickSystem()], new TriggerTree([action], action.TriggerId)).Tick();

        Assert.False(world.Triggers.TimerSpeechEnabled);
        Assert.Equal(CreatureStateMachine.Idle, fighter.Dk2StateId);
    }

    /// <summary>DK2 sets 1 before 158. No state outside group 1 that lets 1 in refuses 158 itself, so the step between decides
    /// nothing about who is kicked.</summary>
    [Fact]
    public void NoStateTheKickTakesRefuses158Itself()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState probe = world.SpawnCreature(db, FighterId, Keeper, At);
        int refusedDirectly = 0;
        for (int state = 0; state < 281; state++)
        {
            probe.Dk2StateId = state;
            if (CreatureStateTable.Get(state).Group != 1
                && CreatureStateMachine.Classify(probe, CreatureStateMachine.Idle) != StateTransition.Refused
                && CreatureStateMachine.Classify(probe, SaturdayDanceRules.DancingState) == StateTransition.Refused)
            {
                refusedDirectly++;
            }
        }

        Assert.Equal(0, refusedDirectly);
    }

    [Fact]
    public void ASaveWithAnImpossibleFlagIsRefused()
    {
        (GameDatabase db, WorldState world) = Open();
        var sim = new GameSimulation(db, world, 1, []);
        byte[] off = WorldSnapshot.ToBytes(sim);
        world.SaturdayDance = true;
        byte[] on = WorldSnapshot.ToBytes(sim);
        int at = Enumerable.Range(0, off.Length).First(i => off[i] == 0 && on[i] == 1);
        on[at] = 2;

        Assert.Equal(SaveIncompatibleReason.OutOfRange,
            Assert.Throws<SaveIncompatibleException>(() => WorldSnapshot.FromBytes(on, db)).Reason);
    }

    /// <summary>A kicked creature forgets its errand and stands; one already dancing is not entered again.</summary>
    [Fact]
    public void TheKickEndsTheErrandAndEntersOnce()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState worker = world.SpawnCreature(db, WorkerId, Keeper, At);
        worker.CurrentJob = JobType.Train;
        worker.JobTileIndex = 7;
        worker.TargetTileIndex = 9;
        world.SaturdayDance = true;
        var sim = new GameSimulation(db, world, 1, [new SaturdayDanceKickSystem()]);

        sim.Tick();
        sim.Tick();

        Assert.Equal((JobType.None, -1, -1), (worker.CurrentJob, worker.JobTileIndex, worker.TargetTileIndex));
        Assert.Equal((SaturdayDanceRules.DancingState, 0L), (worker.Dk2StateId, worker.StateEnteredTick));
    }

    /// <summary>One slapped out of 158 is back in it at the end of the same turn's player frame.</summary>
    [Fact]
    public void OneThatLeavesTheDanceIsKickedBackInTheSameTurn()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Tick(Begin());
        sim.Run(3);
        long entered = fighter.StateEnteredTick;
        fighter.Dk2StateId = CreatureStateMachine.Idle;

        sim.Tick();

        Assert.Equal(SaturdayDanceRules.DancingState, fighter.Dk2StateId);
        Assert.Equal(sim.World.CurrentTick.Value - 1, fighter.StateEnteredTick);
        Assert.NotEqual(entered, fighter.StateEnteredTick);
    }

    /// <summary>At age 1 the action it came with is ended; a later turn lets a running one finish.</summary>
    [Fact]
    public void TheFirstTurnEndsTheActionItCameWith()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = Dancer(db, world);
        fighter.ActionUntilTick = 50;
        var sim = new GameSimulation(db, world, 1, [new SaturdayDanceStep()]);

        sim.Tick();
        Assert.Equal(IdleActionId.None, fighter.IdleAction);   // age 0 waits

        sim.Tick();
        Assert.Equal((IdleActionId.Dance, 0L), (fighter.IdleAction, fighter.ActionUntilTick));

        fighter.IdleAction = IdleActionId.None;
        fighter.ActionUntilTick = 50;
        sim.Tick();
        Assert.Equal((IdleActionId.None, 50L), (fighter.IdleAction, fighter.ActionUntilTick));
    }

    /// <summary>Without clip 28 DK2's own fallback gives clip 8 to action 57 (<c>0x00494880</c>), so 35 never begins; with neither it
    /// goes idle.</summary>
    [Theory]
    [InlineData(DanceArt, SaturdayDanceRules.DancingState, IdleActionId.Dance)]
    [InlineData(CheerArt, SaturdayDanceRules.DancingState, IdleActionId.Dance)]
    [InlineData(-1, CreatureStateMachine.Idle, IdleActionId.None)]
    public void TheClipItHasDecides(int art, int state, IdleActionId action)
    {
        (GameDatabase db, WorldState world) = Open(art);
        CreatureState fighter = Dancer(db, world);

        new GameSimulation(db, world, 1, [new SaturdayDanceStep()]).Tick();

        Assert.Equal((state, action), (fighter.Dk2StateId, fighter.IdleAction));
    }

    /// <summary>A possessed creature takes the state and runs no handler.</summary>
    [Fact]
    public void APossessedOneIsKickedButDoesNotDance()
    {
        (GameDatabase db, WorldState world) = Open();
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        fighter.Possessed = true;
        world.SaturdayDance = true;
        var sim = new GameSimulation(db, world, 1, [new SaturdayDanceStep(), new SaturdayDanceKickSystem()]);

        sim.Run(3);

        Assert.Equal((SaturdayDanceRules.DancingState, IdleActionId.None), (fighter.Dk2StateId, fighter.IdleAction));
    }

    /// <summary>A save made in the dance holds it. Loaded at another time it dances until the host's clock says no.</summary>
    [Fact]
    public void ASaveHoldsTheDance()
    {
        (GameDatabase db, WorldState world) = Open();
        int id = world.SpawnCreature(db, FighterId, Keeper, At).Id;
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        sim.Tick(Clock(6, 0, 59, 0));
        sim.Run(2);

        GameSimulation loaded = WorldSnapshot.Read(new MemoryStream(WorldSnapshot.ToBytes(sim)), db, SimulationSystems.Default());

        Assert.True(loaded.World.SaturdayDance);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        loaded.Tick();
        sim.Tick();
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.Equal(SaturdayDanceRules.DancingState, loaded.World.CreatureById(id)!.Dk2StateId);
        loaded.Tick(Clock(2, 15, 30, 0));
        Assert.False(loaded.World.SaturdayDance);
        Assert.NotEqual(SaturdayDanceRules.DancingState, loaded.World.CreatureById(id)!.Dk2StateId);
    }

    [Fact]
    public void TheFlagIsHashed()
    {
        (GameDatabase db, WorldState world) = Open();
        var sim = new GameSimulation(db, world, 1, []);
        ulong before = sim.StateHash();
        world.SaturdayDance = true;
        Assert.NotEqual(before, sim.StateHash());
    }

    /// <summary>The recorded commands repeat the run.</summary>
    [Fact]
    public void TheRecordedClockRepeatsTheRun()
    {
        Assert.Equal(Played(recode: false), Played(recode: true));
    }

    private static ulong Played(bool recode)
    {
        (GameDatabase db, WorldState world) = Open();
        world.SpawnCreature(db, FighterId, Keeper, At);
        world.SpawnCreature(db, WorkerId, Rival, new TilePos(8, 5));
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        for (int i = 0; i < 40; i++)
        {
            HostClockCommand? clock = i switch
            {
                3 or 4 => new HostClockCommand(Host, 6, 0, 58, 0),
                30 => new HostClockCommand(Host, 6, 1, 0, 0),
                _ => null,
            };
            sim.Tick(clock is null ? InputFrame.Empty : InputFrame.Of(recode ? Recoded(clock) : clock));
        }

        return sim.StateHash();
    }

    private static PlayerCommand Recoded(PlayerCommand command)
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            CommandCodec.Write(w, command);
        }

        stream.Position = 0;
        using var r = new BinaryReader(stream);
        return CommandCodec.Read(r);
    }

    /// <summary>A journal's impossible time is refused, each part by its own limit.</summary>
    [Theory]
    [InlineData(7, 0, 0, 0)]
    [InlineData(0, 24, 0, 0)]
    [InlineData(0, 0, 60, 0)]
    [InlineData(0, 0, 0, 60)]
    public void AnImpossibleTimeIsRefused(byte weekday, byte hour, byte minute, byte second)
    {
        using var r = new BinaryReader(new MemoryStream([57, 0, Keeper, weekday, hour, minute, second]));
        Assert.Throws<InvalidDataException>(() => CommandCodec.Read(r));
    }

    /// <summary>The Heart's music while the flag is set, at the camera and at no distance, in the Casino's category; then, once, the stop
    /// and the party's end at the room's tile.</summary>
    [Fact]
    public void TheHeartPlaysTheCasinosMusicAndThenItsEndOnce()
    {
        (GameDatabase db, WorldState world) = Open();
        Dk2TerrainFixture.HeartRoom(world, db, Keeper);
        string casino = db.TerrainById(0x18).SoundCategory;
        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 1, [new HostClockSystem(), new HeartFrameStep()]);
        sim.ObserveWith(events);
        List<ThingSoundRequest> Heard()
        {
            var heard = events.Events.Where(e => e.ThingSound is { Source.Kind: SoundSourceKind.Room, Event: not ThingSoundEvent.ObjectMade }).Select(e => e.ThingSound!.Value).ToList();
            events.Clear();
            return heard;
        }

        sim.Tick();
        Assert.Empty(Heard());
        sim.Tick(Begin());
        sim.Tick();
        List<ThingSoundRequest> music = Heard();
        Assert.Equal(2, music.Count);
        Assert.All(music, m => Assert.Equal((ThingSoundEvent.PartyMusic, casino, true, true, true),
            (m.Event, m.Category, m.ListenerRelative, m.Nonpositional, m.Voiced)));

        sim.Tick(End());
        List<ThingSoundRequest> end = Heard();
        Assert.Equal(2, end.Count);
        Assert.Equal((true, music[0].Source), (end[0].Stop, end[0].Source));
        Assert.Equal((ThingSoundEvent.PartyEnded, casino, false, music[0].Source), (end[1].Event, end[1].Category, end[1].ListenerRelative, end[1].Source));
        sim.Tick();
        Assert.Empty(Heard());
    }

    /// <summary>A ruined Heart skips its own frame, not the dance (<c>0x004D9B09</c>), also once another keeper has taken it.</summary>
    [Theory]
    [InlineData(Keeper)]
    [InlineData(Rival)]
    [InlineData(PlayerIds.Neutral)]
    public void ARuinedHeartPlaysTheMusicWhoeverOwnsIt(byte owner)
    {
        (GameDatabase db, WorldState world) = Open();
        Dk2TerrainFixture.HeartRoom(world, db, Keeper);
        RoomInstance room = RoomIndex.Build(world, db).Single(r => r.Definition.TypeId == RoomTypeId.DungeonHeart);
        RoomRules.Ruin(world, room);
        world.Player(Host).HeartRuined = true;
        world.Player(Host).HeartHealth = 0;
        foreach (int index in room.TileIndices)
        {
            world.TileAtIndex(index).OwnerPlayerId = owner;
        }

        var events = new ListEventSink();
        var sim = new GameSimulation(db, world, 1, [new HostClockSystem(), new HeartFrameStep()]);
        sim.ObserveWith(events);

        sim.Tick(Begin());
        sim.Tick(End());

        Assert.Equal([ThingSoundEvent.PartyMusic, ThingSoundEvent.PartyEnded],
            events.Events.Where(e => e.ThingSound is { Stop: false, Event: ThingSoundEvent.PartyMusic or ThingSoundEvent.PartyEnded })
                .Select(e => e.ThingSound!.Value.Event));
    }

    private static CreatureState Dancer(GameDatabase db, WorldState world)
    {
        CreatureState fighter = world.SpawnCreature(db, FighterId, Keeper, At);
        fighter.Dk2StateId = SaturdayDanceRules.DancingState;
        fighter.StateEnteredTick = 0;
        world.SaturdayDance = true;
        return fighter;
    }

    private static (GameDatabase, WorldState) Open(int art = DanceArt, GameMode mode = GameMode.Campaign)
    {
        CreatureDef goblin = Dk2TerrainFixture.Goblin(), imp = Dk2TerrainFixture.Imp();
        GameDatabase db = Dk2TerrainFixture.Database(goblin with { CreatureId = FighterId, ArtSlots = Slots(goblin, art) },
            imp with { CreatureId = WorkerId, ArtSlots = Slots(imp, art) });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, Keeper, Rival], gameMode: mode);
        world.LocalPlayerId = Host;
        return (db, world);
    }

    private static CreatureAnimationTiming[] Slots(CreatureDef definition, int art)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = i is DanceArt or CheerArt or 0 ? default : definition.ArtSlot(i);
        }

        var clip = new CreatureAnimationTiming
        {
            ResourceType = 6, FrameCount = ClipTurns * 5, FramesPerSecond = 20, Flags = CreatureAnimationFlags.Present,
        };
        slots[39] = clip;
        if (art >= 0)
        {
            slots[art] = clip;
        }

        return slots;
    }
}
