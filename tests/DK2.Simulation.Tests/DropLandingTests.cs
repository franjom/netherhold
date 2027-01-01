// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>A creature put down by the hand: 76's stun, 257's room drop and 250 (hand-drop-landing.md, ADR-0226).</summary>
public class DropLandingTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte GoblinId = Dk2TerrainFixture.GoblinCreatureId;
    private static readonly TilePos Floor = new TilePos(2, 2);

    /// <summary>Off a room: stunned for the definition's <c>StunDuration</c> (Q201: drops flat,
    /// cannot fight, 2–3 s in the shipped data), up in 257 for the Goblin's eleven ticks (every
    /// Level 1–3 capture), then 250, playing action 43 until one ends fifty turns or more from getting up (<c>0x00481CF0</c>), then idle. The state word
    /// <c>+0x7E</c> is stamped by the drop (<c>0x004E8DA0</c>), so a stale deadline from long ago
    /// does not shorten the stand (ADR-0345; before it, three of Level 1 seed 13's six Goblins
    /// idled at once).</summary>
    [Fact]
    public void AnOwnCreatureDroppedOnPlainFloor_IsStunned_GetsUpForElevenTicks_ThenStandsFiftyAndToTheEndOfItsAction_WhateverTheOldDeadline()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        int stun = SimulationTiming.TicksFromSeconds((int)db.CreatureById(GoblinId).StunDuration.ToDouble());
        Assert.Equal(11, DropLandingRules.GetUpTicks(db.CreatureById(GoblinId)));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        goblin.StateDeadlineTick = sim.World.CurrentTick.Value - 1000;
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();
        long dropped = sim.World.CurrentTick.Value;
        Assert.Equal(255, goblin.Dk2StateId);

        while (goblin.Dk2StateId == 255 && sim.World.CurrentTick.Value < dropped + 200)
        {
            sim.Tick();
        }

        long up = sim.World.CurrentTick.Value;
        // 255 counts from the turn after it is set (Age 1, 0x004810E0): the Goblin's 1 s is four
        // turns in 255, as Level 1's capture measured.
        Assert.Equal(stun, up - dropped);
        Assert.Equal(257, goblin.Dk2StateId);
        Assert.Contains(sink.Events, e => e.Kind == "getting_up");

        while (goblin.Dk2StateId == 257 && sim.World.CurrentTick.Value < up + 40)
        {
            sim.Tick();
        }

        long stood = sim.World.CurrentTick.Value;
        Assert.Equal(11, stood - up);
        Assert.Equal(DropLandingRules.StandingState, goblin.Dk2StateId);
        // The counter has already moved past the tick whose systems stamped the word.
        long stamped = goblin.StateDeadlineTick;
        Assert.Equal(stood - 1, stamped);
        Assert.Contains(sink.Events, e => e.Kind == "standing" && e.Detail.EndsWith($"until={stamped + DropLandingRules.StandTicks}"));

        var begins = new List<long>();
        int phase = int.MaxValue;
        while (goblin.Dk2StateId == DropLandingRules.StandingState && sim.World.CurrentTick.Value < stood + 80)
        {
            sim.Tick();
            if (goblin.IdleAction == IdleActionId.First && goblin.ActionAnimationPhase < phase)
            {
                begins.Add(sim.World.CurrentTick.Value - 1);
            }

            phase = goblin.ActionAnimationPhase;
        }

        // The first action the turn after 257, then one on the turn each ends, until a turn 50 or more past the word.
        int length = (int)(begins[1] - begins[0]);
        Assert.Equal(stamped + 1, begins[0]);
        Assert.All(begins.Zip(begins.Skip(1)), pair => Assert.Equal(length, pair.Second - pair.First));
        long end = sim.World.CurrentTick.Value - 1;
        Assert.Equal(begins[^1] + length, end);
        Assert.True(begins[^1] < stamped + DropLandingRules.StandTicks && end > stamped + DropLandingRules.StandTicks, $"{stamped}: {string.Join(" ", begins)} end {end}");
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);
    }

    /// <summary>250's handler has no worker test, and a creature that lacks the action's clip idles on the handler's
    /// first turn (<c>0x00481D1B</c>).</summary>
    [Theory]
    [InlineData(Dk2TerrainFixture.ImpCreatureId, true)]
    [InlineData(GoblinId, true)]
    [InlineData(GoblinId, false)]
    public void AnyCreatureStandsIn250_ButOneWithoutTheClipIdlesAtOnce(byte type, bool clip)
    {
        GameDatabase db = clip ? Dk2TerrainFixture.DatabaseWithIdleClip() : Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        CreatureState creature = world.SpawnCreature(db, type, Keeper, Floor);
        StatePlacement.Place(creature, DropLandingRules.StandingState);
        creature.StateDeadlineTick = 0;
        var sim = new GameSimulation(db, world, 7, Dk2TerrainFixture.DefaultSystems());

        sim.Run(2);
        Assert.Equal(clip, creature.Dk2StateId == DropLandingRules.StandingState);
        if (clip)
        {
            sim.Run(DropLandingRules.StandTicks - 3);
            Assert.Equal(DropLandingRules.StandingState, creature.Dk2StateId);
            sim.Run(30);
            Assert.NotEqual(DropLandingRules.StandingState, creature.Dk2StateId);
        }
    }

    /// <summary>An action that ends on turn 50 is the last (<c>0x00481D0D</c>, JBE); one that ends a turn earlier is
    /// followed by another.</summary>
    [Theory]
    [InlineData(DropLandingRules.StandTicks - 1, true)]
    [InlineData(DropLandingRules.StandTicks, false)]
    public void NoFurtherActionBeginsInTheStandOnItsFiftiethTurn(int ends, bool another)
    {
        GameDatabase db = Dk2TerrainFixture.DatabaseWithIdleClip();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        CreatureState creature = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        StatePlacement.Place(creature, DropLandingRules.StandingState);
        creature.StateDeadlineTick = 0;
        creature.ActionUntilTick = ends;
        var sim = new GameSimulation(db, world, 7, [new CreatureStatusSystem()]);

        sim.Run(ends);   // turns 0 to ends - 1
        Assert.Equal((DropLandingRules.StandingState, (long)ends), (creature.Dk2StateId, creature.ActionUntilTick));
        sim.Tick();
        Assert.Equal(another ? DropLandingRules.StandingState : CreatureStateMachine.Idle, creature.Dk2StateId);
    }

    /// <summary>250's handler first runs on the turn after the state was set, as every handler does.</summary>
    [Fact]
    public void TheTurnThatSets250DoesNotRunItsHandler()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        CreatureState creature = world.SpawnCreature(db, GoblinId, Keeper, Floor);
        var sim = new GameSimulation(db, world, 7, [new CreatureStatusSystem()]);
        sim.Run(3);
        long now = world.CurrentTick.Value;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), creature, DropLandingRules.StandingState, now));

        sim.Tick();
        Assert.Equal(DropLandingRules.StandingState, creature.Dk2StateId);
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, creature.Dk2StateId);
    }

    /// <summary>The get-up length is the Getup animation's frames at its rate in four-tick seconds,
    /// rounded up, plus one; with no art it is one tick (ADR-0348).</summary>
    [Theory]
    [InlineData(69, 30, 11)]
    [InlineData(51, 30, 8)]
    [InlineData(16, 30, 4)]
    [InlineData(0, 0, 1)]
    public void GetUpTicks_IsTheGetupAnimationRoundedUpPlusOne(int frames, int fps, int ticks)
    {
        CreatureDef goblin = Dk2TerrainFixture.Database().CreatureById(GoblinId);
        Assert.Equal(ticks, DropLandingRules.GetUpTicks(goblin with { GetUpFrames = frames, GetUpFramesPerSecond = fps }));
    }

    // Twelve drops in the Level 5 seed-1 capture: state 76 for the drop's turn at height 4352 (256 over
    // the floor) on the packet's point, then the stun the turn after.
    [Fact]
    public void ADropFallsForItsOwnTurnAtTheCommandsPointAndLandsOnTheNext_ConfirmedInCapture()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        var point = new FpPosition2(new Fp32((Floor.X * Fp32.One) + 700), new Fp32((Floor.Y * Fp32.One) + 3100));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor, 0, point)));
        Assert.True(goblin.LandingPending);
        Assert.False(goblin.InHand);
        Assert.Equal((point.X.Raw, point.Y.Raw, DropLandingRules.FallingHeight), (goblin.PosX, goblin.PosY, goblin.PosZ));
        Assert.Equal(256, DropLandingRules.FallingHeight);
        Assert.NotEqual(255, goblin.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "dropped_stunned");
        ulong falling = sim.StateHash();
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db);
        CreatureState loaded = restored.World.CreatureById(goblin.Id)!;
        Assert.Equal((true, (byte)Keeper), (loaded.LandingPending, loaded.LandingDropperPlayerId));
        Assert.Equal(falling, restored.StateHash());
        goblin.LandingPending = false;
        Assert.NotEqual(falling, sim.StateHash());
        goblin.LandingPending = true;

        sim.Tick();
        Assert.False(goblin.LandingPending);
        Assert.Equal((point.X.Raw, point.Y.Raw, 0, 255), (goblin.PosX, goblin.PosY, goblin.PosZ, goblin.Dk2StateId));
        Assert.Contains(sink.Events, e => e.Kind == "dropped_stunned" && e.Tick.Value == sim.CurrentTick.Value - 1);
    }

    // The capture's two points, Warlocks turning 341 a turn: packet angle 1000 reads 659 in the drop
    // turn's frame and 134 reads 0. The read mechanism, not played: one Follow Path turn toward the
    // stop's bearing 0 (drop-heading.md).
    [Theory]
    [InlineData(1000, 659)]
    [InlineData(134, 0)]
    public void TheCapturedWarlockHeadingsAreTheAngleLessOneTurnTowardZero(int angle, int seen)
    {
        int heading = angle;
        DK2.Simulation.Steering.Bearing.TurnToward(ref heading, 0, 341);
        Assert.Equal(seen, heading);
    }

    // A drop without an angle keeping the heading is ours.
    [Theory]
    [InlineData(1000)]
    [InlineData(134)]
    [InlineData(1900)]
    public void ADropHeadsTheCreatureByTheCommandsAngleAndTurnsItOnceTowardZero(int angle)
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, _) = Simulation(db, world);
        int rate = SimulationTiming.TurnRatePerTick(db.CreatureById(GoblinId));
        Assert.InRange(rate, 1, 1023);
        int expected = angle <= 1024 ? Math.Max(angle - rate, 0) : (angle + rate >= 2048 ? 0 : angle + rate);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        goblin.Heading = 77;
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor, Heading: new Dk2Angle((ushort)angle))));
        Assert.Equal(expected, goblin.Heading);

        sim.Run(2);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        goblin.Heading = 77;
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        Assert.Equal(77, goblin.Heading);   // no angle: the heading is kept
    }

    // The update's steering gate skips type 1 (0x0048A225), so no path step turns a dropped Imp. Read
    // from the binary; no capture shows an Imp dropped.
    [Fact]
    public void ADroppedImpKeepsTheCommandsAngle_ReadNotCaptured()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, _) = Simulation(db, world);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, imp.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor, Heading: new Dk2Angle(1000))));
        Assert.Equal(1000, imp.Heading);
    }

    [Fact]
    public void APointOutsideTheCommandsTileIsRefused()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor, 0,
            new FpPosition2(new Fp32((Floor.X + 3) * Fp32.One), new Fp32(Floor.Y * Fp32.One)))));
        Assert.True(goblin.InHand);
        Assert.False(goblin.LandingPending);
        Assert.Contains(sink.Events, e => e.Kind == "drop_refused");
    }

    // While it falls the creature is out of the hand but cannot be attacked, looked up for a fight (even
    // forced: 0x0045A6D0 refuses state 76 outright), lifted with the cursor's permission or hit by a boulder's test.
    [Fact]
    public void AFallingCreatureIsUnattackableAndCannotBeLiftedByPermission()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        Assert.True(goblin.LandingPending);

        Assert.True(HandRules.IsHeld(goblin));
        Assert.False(Combat.CombatRules.IsAttackable(goblin));
        Assert.False(Combat.CombatRules.MayLookForAFight(world, db, goblin, force: true));
        Assert.False(HandRules.HasPickupPermission(world, db, goblin, new PlayerId(Keeper)));
        goblin.LandingPending = false;
        Assert.Equal(DropLandingRules.LandingState, goblin.Dk2StateId);
        Assert.False(HandRules.HasPickupPermission(world, db, goblin, new PlayerId(Keeper)));
        goblin.Dk2StateId = CreatureStateMachine.Idle;
        Assert.True(HandRules.HasPickupPermission(world, db, goblin, new PlayerId(Keeper)));
    }

    // A stored pick-up has no permission test, so it can lift a falling creature; the landing then
    // leaves it alone. A creature that died on the way down does not get the stun either.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALandingLeavesALiftedOrDeadCreatureAlone(bool lifted)
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, 7, [new HandSystem { StoredCommandPickups = true }, new CreatureStatusSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(lifted
            ? InputFrame.Of(new DropCommand(Keeper, Floor), new PickUpCreatureCommand(Keeper, goblin.Id))
            : InputFrame.Of(new DropCommand(Keeper, Floor)));
        if (!lifted)
        {
            goblin.Health = 0;
        }

        sim.Run(lifted ? 2 : 1);

        Assert.False(goblin.LandingPending);
        Assert.Equal(lifted, goblin.InHand);
        Assert.NotEqual(255, goblin.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "dropped_stunned");
    }

    [Fact]
    public void AWorkerIsNotStunned()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, _) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, imp.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();

        Assert.NotEqual(255, imp.Dk2StateId);
    }

    /// <summary>255's first call (Age 1, <c>0x004810E0</c>) asks once for the Creature Dazed Effect
    /// (101) at the creature, its owner's, tied to its head point (5000), which the view follows.</summary>
    [Fact]
    public void AStunnedCreature_AsksForTheDazedEffectOnce_TheTurnAfterItIsStunned()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();
        long stunnedOn = sim.World.CurrentTick.Value - 1;
        for (int i = 0; i < 20; i++)
        {
            sim.Tick();
        }

        var dazed = sink.Events.Where(e => e.EffectRequest?.EffectId.Value == Combat.StatusEffectRules.DazedEffectId).ToList();
        Assert.Single(dazed);
        Assert.Equal(stunnedOn + 1, dazed[0].Tick.Value);
        ViewEffectRequest request = dazed[0].EffectRequest!.Value;
        Assert.Equal(Keeper, request.Owner.Value);
        Assert.Equal(Floor, request.Tile);
        Assert.Equal(goblin.Id, request.AttachedCreatureId);
        Assert.Equal(Combat.StatusEffectRules.DazedAttachPoint, request.AttachPoint);
    }

    /// <summary>A prisoner put down outside a cell goes free and is stunned like any drop: 76 tests no
    /// prison field (0x004BC710, 0x0046EFA7). The owner, 2026-11-01: "stunned like any drop, their
    /// stunned timers differ by creature type". Q201's "prison releases exempt" is the walk-out.</summary>
    [Fact]
    public void AFreedPrisonerIsStunnedLikeAnyDrop_AndItsJailersToLiftUntilItGetsUp()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState captive = world.SpawnCreature(db, GoblinId, Keeper + 1, new TilePos(3, 3));
        captive.PrisonOwnerPlayerId = Keeper;
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, captive.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();

        Assert.Contains(sink.Events, e => e.Kind == "prisoner_freed");
        Assert.Equal(255, captive.Dk2StateId);

        // Stunned, it is still its jailer's to lift (+0x3CB kept); 255's end clears it (0x004811E5),
        // so once up it is not (owner, 2026-11-01).
        Assert.True(HandRules.HasPickupPermission(sim.World, db, captive, Keeper));
        while (captive.Dk2StateId == 255)
        {
            sim.Tick();
        }

        Assert.Equal(257, captive.Dk2StateId);
        Assert.False(PrisonRules.IsImprisoned(captive));
        Assert.False(HandRules.HasPickupPermission(sim.World, db, captive, Keeper));
    }

    /// <summary>76 never compares the creature's owner with the hand's: a non-worker (0x0046EFA7), or a
    /// worker of a player numbered below 3 (0x0046EFB7), is stunned at 0x0046F173. Another keeper's or a
    /// neutral's creature reaches the hand only through a stored pick-up (ADR-0616).</summary>
    [Theory]
    [InlineData(GoblinId, Keeper + 1, true)]
    [InlineData(Dk2TerrainFixture.ImpCreatureId, Keeper + 1, false)]
    [InlineData(Dk2TerrainFixture.ImpCreatureId, PlayerIds.Neutral, true)]
    public void AStoredPickUpsForeignCreatureLandsAs76SaysWhoeverDropsIt(byte type, int owner, bool stunned)
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState foreign = world.SpawnCreature(db, type, (byte)owner, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, 7,
            [new HandSystem { StoredCommandPickups = true }, new CreatureStatusSystem(), new CreatureMovementSystem(), new CreatureJobSystem()]);

        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, foreign.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command
        Assert.True(foreign.InHand);
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        sim.Tick();

        Assert.Equal(stunned, foreign.Dk2StateId == 255);
        Assert.Equal((byte)owner, foreign.OwnerPlayerId);
    }

    /// <summary>76's handler (<c>0x0046EAB0</c>) lands a drop in the creature's own update, so a
    /// newer creature updated before it that turn still finds it landing and not attackable. Level 5,
    /// turn 1811: a Thief updated before the Warlock dropped on 1810 and chose another target.</summary>
    [Fact]
    public void ADropLandsInItsOwnUpdate_ACreatureUpdatedBeforeItStillSeesItLanding()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState dropped = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        CreatureState newer = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 4));
        var seen = new List<(int Id, bool Attackable, int State)>();
        var sim = new GameSimulation(db, world, 7,
            [new HandSystem { LandsInCreatureUpdate = true }, new CreatureUpdateSystem(new Watch(dropped, seen))]);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, dropped.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        seen.Clear();

        sim.Tick();

        // In its own update the landed creature still holds the clear bit; 0x0048A037 stores it at the end.
        Assert.Equal([(newer.Id, false, DropLandingRules.LandingState), (dropped.Id, false, 255)],
#pragma warning disable IDE0305 // Preserve the original collection construction or overload.
            seen.Select(s => (s.Id, s.Attackable, s.State)).ToArray());
#pragma warning restore IDE0305
        Assert.True(DK2.Simulation.Combat.CombatRules.IsAttackable(dropped));
    }

    private sealed class Watch : ICreatureUpdateStep
    {
        private readonly CreatureState _watched;
        private readonly List<(int, bool, int)> _seen;

        public Watch(CreatureState watched, List<(int, bool, int)> seen)
        {
            _watched = watched;
            _seen = seen;
        }

        public string Name
        {
            get
            {
                return "watch";
            }
        }

        public void Execute(SimulationContext context) { }
        public void Update(SimulationContext context, CreatureState creature)
        {
            _seen.Add((creature.Id, Combat.CombatRules.IsAttackable(_watched), _watched.Dk2StateId));
        }
    }

    /// <summary>The fall's two previous heights (hand-drop-presentation.md section 3): Hand_Drop writes the previous
    /// position with its point, 0x2000 high (0x004BC7DC), and the landing turn's copy is the fall's height. The
    /// update's position copy leaves both alone, and takes the height again the turn after.</summary>
    [Fact]
    public void ADropKeepsThePreviousHeightOfEachFallTurnThroughTheUpdatesPositionCopy()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        var sim = new GameSimulation(db, world, 7, [new HandSystem { LandsInCreatureUpdate = true },
            new CreatureUpdateSystem(new PreviousPositionStep(), new CreatureStatusSystem())]);

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        Assert.True(goblin.LandingPending);
        Assert.Equal((DropLandingRules.FallingHeight, DropLandingRules.DropHeight - FloorHeightRules.Ordinary), (goblin.PosZ, goblin.LastPosZ));

        sim.Tick();
        Assert.False(goblin.LandingPending);
        Assert.Equal((0, DropLandingRules.FallingHeight), (goblin.PosZ, goblin.LastPosZ));

        sim.Tick();
        Assert.Equal((0, 0), (goblin.PosZ, goblin.LastPosZ));
    }

    [Fact]
    public void TheDropRetainsItsInputHeadingBeforeTheFirstStoppedRouteTurn()
    {
        (GameDatabase db, WorldState world) = World();
        CreatureState goblin = world.SpawnCreature(db, GoblinId, Keeper, new TilePos(3, 3));
        (GameSimulation sim, _) = Simulation(db, world);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor, Heading: new Dk2Angle(256))));
        Assert.True(goblin.LandingPending);
        Assert.Equal(256, goblin.PreviousHeading);
        Assert.NotEqual(goblin.PreviousHeading, goblin.Heading);
        int fallingHeading = goblin.Heading;
        sim.Tick();
        Assert.Equal(fallingHeading, goblin.PreviousHeading);
    }
    private static (GameDatabase, WorldState) World()
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[27] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 69, FramesPerSecond = 30 };
        slots[20] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 70, FramesPerSecond = 20 };
        slots[39] = new CreatureAnimationTiming { ResourceType = 5 };
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == GoblinId ? c with { ArtSlots = slots } : c),
            basis.Variables, objects: basis.Objects.Values, doors: basis.Doors.Values,
            shots: basis.Shots.Values, creatureSpells: basis.CreatureSpells.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Keeper + 1]);
        return (db, world);
    }

    private static (GameSimulation, ListEventSink) Simulation(GameDatabase db, WorldState world)
    {
        var sim = new GameSimulation(db, world, 7,
            [new HandSystem(), new CreatureStatusSystem(), new CreatureMovementSystem(), new CreatureJobSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }
}
