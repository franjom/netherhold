// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>What a slap shows and sounds: the knock-back, the turn to face the camera, the definition's effect
/// and the reaction's cry (slap-states.md section 4, Q902).</summary>
public class SlapShowTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Goblin = Dk2TerrainFixture.GoblinCreatureId;
    private const int Force = 1024;   // the shipped ForceAppliedToSlappedCreature

    private static GameDatabase Db(ushort slapEffect = 19)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        slots[SlapRules.ReactionArtSlot] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        GlobalVariables variables = Dk2TerrainFixture.Variables();
        variables.Misc[VariableTypeId.ForceAppliedToSlappedCreature] =
            new MiscVariable(VariableTypeId.ForceAppliedToSlappedCreature, Force, 0, 0);
        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Goblin ? c with { ArtSlots = slots, SlapEffectId = slapEffect, AirFriction = 327 } : c),
            variables, objects: basis.Objects.Values, shots: basis.Shots.Values);
    }

    private static (GameSimulation Sim, CreatureState Goblin, ListEventSink Sink) Start(GameDatabase db, params ISimulationSystem[] more)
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

        CreatureState goblin = world.SpawnCreature(db, Goblin, Keeper, new TilePos(9, 9));
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        var sink = new ListEventSink();
        var sim = new GameSimulation(db, world, seed: 7, [new HandSystem(), new CreatureStatusSystem(), .. more]);
        sim.ObserveWith(sink);
        sim.Run(8);   // past the first second: DK2's gate reads the last slap's turn, zero at birth
        return (sim, goblin, sink);
    }

    [Theory]
    [InlineData(0, 0, -(Force << 4))]            // angle 0 looks north: (sin, -cos)
    [InlineData(0x200, Force << 4, 0)]           // a quarter turn: east
    [InlineData(0x400, 0, Force << 4)]           // south
    public void ASlapKnocksTheCreatureAlongTheAngleAndTurnsItToFaceTheOtherWay(int angle, int vx, int vy)
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db());
        goblin.Heading = 77;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle((ushort)angle))));

        Assert.Equal((vx, vy), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY));
        Assert.Equal((angle - 0x400) & 0x7FF, goblin.Heading);
    }

    [Fact]
    public void ASlapWithoutAnAngleLeavesTheCreatureWhereItStandsAndFacing()
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db());
        goblin.Heading = 77;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));

        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.Equal((0, 0, 77), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY, goblin.Heading));
    }

    /// <summary>The window (variable 19 turns since the last slap) guards the impulse alone: the heading is written
    /// outside it (0x0048BBA2), and so are the damage and the rest.</summary>
    [Fact]
    public void ASecondSlapInsideTheWindowTurnsTheCreatureButDoesNotPushItAgain()
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db());
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        goblin.PhysicalVelocityX = goblin.PhysicalVelocityY = 0;
        StatePlacement.Place(goblin, CreatureStateMachine.Idle);
        int health = goblin.Health;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0x200))));

        Assert.Equal((0, 0), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY));
        Assert.Equal(0x600, goblin.Heading);
        Assert.True(goblin.Health < health);
    }

    [Fact]
    public void ACombatPitFighterIsNotPushed()
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db());
        goblin.CombatPitFighter = true;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));

        Assert.Equal((0, 0), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY));
        Assert.Equal(0x400, goblin.Heading);
    }

    [Fact]
    public void TheSlapAsksTheDefinitionsEffectAtTheCreatureWithItsNewHeading()
    {
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(Db(slapEffect: 238));

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0x200))));

        ViewEffectRequest effect = Assert.Single(sink.Events, e => e.EffectRequest.HasValue).EffectRequest!.Value;
        Assert.Equal(new EffectId(238), effect.EffectId);
        Assert.Equal(Keeper, effect.Owner.Value);
        Assert.Equal(new Dk2Angle(0x600), effect.Heading);
        Assert.Equal(new FpPosition3(new Fp32(goblin.PosX), new Fp32(goblin.PosY), new Fp32(Fp32.One)), effect.Position);
    }

    [Fact]
    public void ADefinitionWithoutASlapEffectAsksNone()
    {
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(Db(slapEffect: 0));

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id)));

        Assert.Equal(SlapRules.ReactionState, goblin.Dk2StateId);
        Assert.DoesNotContain(sink.Events, e => e.EffectRequest.HasValue);
    }

    /// <summary>The short path (states 209 and 255) creates the effect too and writes no velocity and no heading.</summary>
    [Fact]
    public void AStunnedCreatureSlappedShowsTheEffectButIsNeitherPushedNorTurned()
    {
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(Db());
        StatePlacement.Place(goblin, DropLandingRules.StunnedState);
        goblin.Heading = 77;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));

        Assert.Contains(sink.Events, e => e.EffectRequest?.EffectId == new EffectId(19));
        Assert.Equal((0, 0, 77), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY, goblin.Heading));
    }

    /// <summary>Action 19's table sound, 0xC5 in the creature's own category, on the slap's turn and once.</summary>
    [Fact]
    public void TheReactionCriesOnceOnTheSlapsTurn()
    {
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(Db());

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        long slapped = sim.CurrentTick.Value - 1;
        sim.Run(6);

        SimEvent cry = Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);
        Assert.Equal(slapped, cry.Tick.Value);
    }

    /// <summary>A slap that lands while the recoil still plays: DK2's action starter keeps the running clip and its
    /// sound gate stays shut (0x004967BA, 0x004968AC), so there is no second cry and the end comes where the clip
    /// does. The re-slap below lands on the wrap turn: the probe still sees a mid-play clip, the turn's advance
    /// wraps it, and the wrap's poll ends the reaction one turn later, before the compatibility marker expires.</summary>
    [Fact]
    public void ASlapDuringTheRecoilNeitherCriesAgainNorRestartsIt()
    {
        (GameSimulation sim, CreatureState goblin, ListEventSink sink) = Start(Db());
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        long entered = goblin.StateEnteredTick;
        sim.Run(3);   // ages 1 to 3: the clip runs, not yet wrapped
        Assert.Equal(ActionAnimationFlags.Loop, goblin.ActionAnimationFlags);
        long until = goblin.ActionUntilTick;
        Assert.True(sim.CurrentTick.Value < until);
        int health = goblin.Health;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));

        Assert.True(goblin.Health < health);
        Assert.Equal((SlapRules.ReactionState, entered, until), (goblin.Dk2StateId, goblin.StateEnteredTick, goblin.ActionUntilTick));
        Assert.Single(sink.Events, e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped);
        Assert.Equal(2, sim.World.Player(Keeper).SlapCount);
        Assert.True((goblin.ActionAnimationFlags & ActionAnimationFlags.Wrapped) != 0);   // this tick's advance wrapped the clip

        // The wrap's poll ends the reaction one turn later; once it is over a new slap cries again.
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, goblin.Dk2StateId);

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        Assert.Equal(2, sink.Events.Count(e => e.ThingSound?.Event == ThingSoundEvent.ObjectSlapped));
    }

    /// <summary>The window is DK2's turn counter against the last slap's turn: four turns on, the next slap pushes.</summary>
    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void TheKnockBackOpensAgainFourTurnsAfterTheLastSlap(int later, bool pushed)
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db());
        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0))));
        sim.Run(later - 1);
        goblin.PhysicalVelocityX = goblin.PhysicalVelocityY = 0;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0x200))));

        Assert.Equal(pushed, goblin.PhysicalVelocityX != 0);
    }

    /// <summary>The reaction's door loop runs from its first call (0x0046F2E8): a door on the creature's tile that is
    /// another keeper's, or locked, stops the knock-back; its own unlocked door does not.</summary>
    [Theory]
    [InlineData(Keeper, (byte)0, true)]
    [InlineData(Keeper, (byte)1, false)]
    [InlineData((byte)(Keeper + 1), (byte)0, false)]
    public void AForeignOrLockedDoorUnderTheCreatureStopsTheKnockBack(byte doorOwner, byte lockMode, bool slides)
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db());
        ThingProjection.Place(sim.World, sim.Database, [new DoorThing(new byte[20])
            { X = goblin.Tile.X, Y = goblin.Tile.Y, PlayerId = doorOwner, DoorId = 1, Unknown_0011 = new byte[3] }]);
        sim.World.Doors[0].LockMode = lockMode;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0x200))));

        Assert.Equal(slides, goblin.PhysicalVelocityX != 0);
    }

    /// <summary>The physical pass carries the creature a sixteenth of the vector a turn, less friction each turn, and
    /// the reaction zeroes what is left when its action ends (0x0046F230).</summary>
    [Fact]
    public void TheCreatureSlidesWhileTheReactionRunsAndStopsWhenItEnds()
    {
        (GameSimulation sim, CreatureState goblin, _) = Start(Db(), new CreatureMovementSystem());
        int startX = goblin.PosX, startY = goblin.PosY;

        sim.Tick(InputFrame.Of(new SlapCreatureCommand(Keeper, goblin.Id, new Dk2Angle(0x200))));
        Assert.True(goblin.PosX > startX);   // the physical pass follows the reaction in the same update
        Assert.Equal(startY, goblin.PosY);
        int first = goblin.PosX;
        Assert.InRange(goblin.PhysicalVelocityX, 1, (Force << 4) - 1);

        while (goblin.Dk2StateId == SlapRules.ReactionState)
        {
            sim.Tick();
        }

        Assert.Equal((0, 0), (goblin.PhysicalVelocityX, goblin.PhysicalVelocityY));
        Assert.True(goblin.PosX > first);
        Assert.Equal(startY, goblin.PosY);
        int rest = goblin.PosX;
        sim.Run(4);
        Assert.Equal(rest, goblin.PosX);
    }
}
