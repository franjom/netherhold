// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>State 209 (<c>0x00481020</c>), the turn between the Stun Imps special and the stun (Q1308).</summary>
public sealed class StunStarterTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const int Edge = 20;
    private static readonly TilePos At = new TilePos(5, 5);

    /// <summary>The special gives the state and no more: no sound, no action, no stun counting, and no draw beyond
    /// those it makes when the only Imp is in a hand and is left alone.</summary>
    [Fact]
    public void TheSpecialOnlySetsTheState()
    {
        Assert.Equal(SeedAfterTheSpecial(inHand: true), SeedAfterTheSpecial(inHand: false));
    }

    private static uint SeedAfterTheSpecial(bool inHand)
    {
        (GameDatabase db, WorldState world, CreatureState imp) = Open();
        imp.InHand = inHand;
        var lcg = new Dk2Lcg(9);
        var sim = new GameSimulation(db, world, new SimRandom(lcg), [new SpecialSystem(), new CreatureStatusSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        int heading = imp.Heading, x = imp.PosX;

        sim.Tick(Use(db, world));

        Assert.Equal(inHand ? CreatureStateMachine.Idle : StatusEffectRules.StunStarterState, imp.Dk2StateId);
        Assert.Equal(inHand ? CreatureActivity.Idle : CreatureActivity.Stunned, imp.Activity);
        Assert.Equal((IdleActionId.None, 0), (imp.IdleAction, imp.StunTicks));
        Assert.Equal((heading, x), (imp.Heading, imp.PosX));
        Assert.DoesNotContain(events.Events, e => e.ThingSound?.Event == ThingSoundEvent.KnockedDown);
        return lcg.Seed;
    }

    /// <summary>The whole pipeline: the special's own turn ends with the Imp stunned, lying along a heading drawn from
    /// the world stream and clear of the rock beside it.</summary>
    [Fact]
    public void TheImpsOwnTurnStunsItAndLaysItDown()
    {
        (GameDatabase db, WorldState world, CreatureState imp) = Open();
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        var events = new ListEventSink();
        sim.ObserveWith(events);
        int margin = ((ushort)db.CreatureById(imp.CreatureTypeId).FootprintRadius.Raw >> 1) + 0x80;
        int y = imp.PosY;

        sim.Tick(Use(db, world));

        Assert.Equal(DropLandingRules.StunnedState, imp.Dk2StateId);
        Assert.Equal(IdleActionId.Stun, imp.IdleAction);
        Assert.Equal(CombatRules.TicksOf(db.CreatureById(imp.CreatureTypeId).StunDuration), imp.StunTicks);
        Assert.Equal(((At.X << 12) + margin, y), (imp.PosX, imp.PosY));
        Assert.Single(events.Events, e => e.ThingSound?.Event == ThingSoundEvent.KnockedDown);
        // Only the east is open: the drawn heading lies in its sixteenth (0x0048F5EA).
        Assert.Equal(4, ((imp.Heading + 0x20) & 0x7FF) >> 7);

        sim.Tick();
        Assert.Equal(DropLandingRules.StunnedState, imp.Dk2StateId);
        Assert.Single(events.Events, e => e.ThingSound?.Event == ThingSoundEvent.KnockedDown);
    }

    /// <summary>One pick (<c>0x00481087</c>), not a collapse's two, and the previous position is not written.</summary>
    [Fact]
    public void TheHandlerPicksOneHeadingAndLeavesThePreviousPosition()
    {
        (GameDatabase db, WorldState world, CreatureState imp) = Open();
        imp.Dk2StateId = StatusEffectRules.StunStarterState;
        int lastX = imp.LastPosX = imp.PosX - 7;
        var lcg = new Dk2Lcg(31);
        var expected = new Dk2Lcg(31);
        int drawn;
        do
        {
            drawn = expected.NextInt(0x800);
        }
        while (((drawn + 0x20) & 0x7FF) >> 7 != 4);

        new GameSimulation(db, world, new SimRandom(lcg), [new StunStarterStep()]).Tick();

        Assert.Equal(DropLandingRules.StunnedState, imp.Dk2StateId);
        Assert.Equal((drawn, expected.Seed), (imp.Heading, lcg.Seed));
        Assert.Equal(lastX, imp.LastPosX);
    }

    /// <summary>A possessed creature runs no handler (<c>0x0048A026</c>); it is stunned once it is let go.</summary>
    [Fact]
    public void APossessedImpIsStunnedOnlyOnceItIsReleased()
    {
        (GameDatabase db, WorldState world, CreatureState imp) = Open();
        imp.Dk2StateId = StatusEffectRules.StunStarterState;
        imp.Possessed = true;
        var sim = new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new CreatureStatusSystem(), new StunStarterStep())]);

        sim.Run(3);
        Assert.Equal(StatusEffectRules.StunStarterState, imp.Dk2StateId);

        imp.Possessed = false;
        sim.Tick();
        Assert.Equal(DropLandingRules.StunnedState, imp.Dk2StateId);
    }

    private static InputFrame Use(GameDatabase db, WorldState world)
    {
        ObjectState box = world.SpawnObject(db, Dk2TerrainFixture.StunImpsSpecialObjectId, PlayerIds.Neutral, (2 * world.Width) + 2);
        return InputFrame.Of(new ActivateSpecialCommand(Keeper, box.Id));
    }

    /// <summary>A rival's Imp close to the west edge of a tile with rock all around but to the east.</summary>
    private static (GameDatabase, WorldState, CreatureState) Open()
    {
        CreatureDef definition = Dk2TerrainFixture.Imp() with { CreatureId = 60, StunDuration = Fp32.FromDouble(30) };
        GameDatabase db = Dk2TerrainFixture.Database(definition);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Unowned, PlayerIds.Neutral, Keeper, Rival]);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                world.Tile(At.X + dx, At.Y + dy).TerrainId = dy == 0 && dx >= 0 ? Dk2TerrainFixture.DirtPath : Dk2TerrainFixture.Rock;
            }
        }

        CreatureState imp = world.SpawnCreature(db, definition.CreatureId, Rival, At);
        imp.PosX = (At.X << 12) + Edge;
        return (db, world, imp);
    }
}
