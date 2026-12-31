// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary><c>Attack_LookupImpactPair</c> (<c>0x004998A0</c>, KB 004998A0) asks effect <c>0xED</c> once the attack type has a record,
/// for any surface byte, then the surface's pair effect (<c>0x139</c> on surfaces 4 and 5 of the blade and scythe records, table
/// <c>0x0069DA38</c>), then the pair's sound for surfaces 1 to 7. Each stands at the attacker's mesh point 0 (<c>0x00498F08</c>) else the target's
/// position, heads with the attacker (<c>+0xF4</c>), is owned by its keeper and is tied to nothing.</summary>
public sealed class MeleeHitEffectTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const ushort Strike = 0xED, Slash = 0x139;

    private static (GameDatabase Db, WorldState World) Open(AttackType attack, byte surface, byte structureImpact = 0)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.GoblinCreatureId
                ? c with { MeleeAttackType = attack, ImpactKind = surface } : c),
            basis.Variables, basis.KeeperSpells.Values, basis.Objects.Values.Select(o => o with { ImpactKind = structureImpact }),
            basis.Doors.Values.Select(d => d with { ImpactKind = structureImpact }), basis.Traps.Values.Select(t => t with { ImpactKind = structureImpact }),
            basis.CreatureSpells.Values, basis.Shots.Values, basis.Effects.Values, basis.EffectElements.Values, basis.Level, basis.CameraPathFrames);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(new TilePos(x, y)).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        return (db, world);
    }

    private static ListEventSink Swing(GameDatabase db, WorldState world, CreatureState me, FightTargetKind kind, int id)
    {
        var sim = new GameSimulation(db, world, 1, [new Once(context =>
        {
            me.SwingInProgress = true;
            me.SwingKind = SpellRules.MeleeSwing;
            me.SwingTargetKind = kind;
            me.SwingTargetId = id;
            FightRules.LandBlow(context, me, context.Database.CreatureById(me.CreatureTypeId));
        }), new CreatureHealthSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);
        sim.Tick();
        return events;
    }

    private sealed class Once : ISimulationSystem
    {
        private readonly Action<SimulationContext> _rule;
        private bool _done;

        public Once(Action<SimulationContext> rule)
        {
            _rule = rule;
        }

        public string Name
        {
            get
            {
                return nameof(Once);
            }
        }

        public void Execute(SimulationContext context)
        {
            if (_done)
            {
                return;
            }

            _done = true;
            _rule(context);
        }
    }

    private static List<ViewEffectRequest> Asked(ListEventSink events)
    {
        return [.. events.Events.Where(e => e.EffectRequest is { EffectId.Value: Strike or Slash }).Select(e => e.EffectRequest!.Value)];
    }

    [Theory]
    [InlineData(AttackType.MeleeBlade, 1, false)]
    [InlineData(AttackType.MeleeBlade, 3, false)]
    [InlineData(AttackType.MeleeBlade, 4, true)]
    [InlineData(AttackType.MeleeBlade, 5, true)]
    [InlineData(AttackType.MeleeBlade, 6, false)]
    [InlineData(AttackType.MeleeScythe, 4, true)]
    [InlineData(AttackType.MeleeScythe, 5, true)]
    [InlineData(AttackType.MeleeScythe, 2, false)]
    [InlineData(AttackType.MeleeBlunt, 4, false)]
    [InlineData(AttackType.MeleeBlunt, 5, false)]
    [InlineData(AttackType.MeleeBody, 4, false)]
    [InlineData(AttackType.MeleeBody, 5, false)]
    public void ASwingAsksEffect0xEDAndOnlyTheBladeAndScytheOnSurfaces4And5AlsoAsk0x139(AttackType attack, byte surface, bool slash)
    {
        (GameDatabase db, WorldState world) = Open(attack, surface);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        CreatureState target = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(6, 5));

        ListEventSink events = Swing(db, world, me, FightTargetKind.Creature, target.Id);

        Assert.Equal(slash ? [Strike, Slash] : [Strike], Asked(events).Select(r => r.EffectId.Value));
    }

    /// <summary>The lookup finds a record by the attack type alone: the surface byte only picks the pair, so a surface outside 1 to 7
    /// asks 0xED and no sound (<c>0x004998E8</c> sends it to <c>0x00499993</c> with both pair words 0).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(255)]
    public void ASurfaceOutsideOneToSevenStillAsks0xEDAndNoSound(byte surface)
    {
        (GameDatabase db, WorldState world) = Open(AttackType.MeleeBlade, surface);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        CreatureState target = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(6, 5));

        ListEventSink events = Swing(db, world, me, FightTargetKind.Creature, target.Id);

        Assert.Equal(Strike, Assert.Single(Asked(events)).EffectId.Value);
        Assert.DoesNotContain(events.Events, e => e.ThingSound is { Category: "WEAPON_METAL" });
    }

    [Fact]
    public void AnAttackTypeWithNoRecordAsksNoEffect()
    {
        (GameDatabase db, WorldState world) = Open(AttackType.WizardFireball, 4);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        CreatureState target = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(6, 5));

        ListEventSink events = Swing(db, world, me, FightTargetKind.Creature, target.Id);

        Assert.Empty(Asked(events));
    }

    [Fact]
    public void TheEffectsStandAtTheAttackersStrikePointElseTheTargetWithTheAttackersHeadingAndOwnerAndAreTiedToNothing()
    {
        (GameDatabase db, WorldState world) = Open(AttackType.MeleeBlade, 4);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        CreatureState target = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(6, 5));
        me.Heading = 0x2A5;

        ListEventSink events = Swing(db, world, me, FightTargetKind.Creature, target.Id);

        List<ViewEffectRequest> asked = Asked(events);
        Assert.Equal(2, asked.Count);
        Assert.All(asked, request =>
        {
            Assert.Equal(new EffectPlacement(EffectPlacementKind.CreaturePoint, me.Id, 0), request.Placement);
            Assert.Equal(new FpPosition3(new Fp32(target.PosX), new Fp32(target.PosY), new Fp32(target.PosZ + FloorHeightRules.Ordinary)), request.Position);
            Assert.Equal(new Dk2Angle(0x2A5), request.Heading);
            Assert.Equal(Keeper, request.Owner.Value);
            Assert.Equal(0, request.AttachedCreatureId);
            Assert.Equal(ShotId.None, request.AttachedShotId);
        });
    }

    [Theory]
    [InlineData(0, Fp32.One)]
    [InlineData(Fp32.One / 2, Fp32.One + Fp32.One / 2)]
    public void TheEffectsPrecedeThePairsSoundAndTheSoundKeepsItsPositionAtTheAttacker(int heightAboveFloorRaw, int expectedHeightRaw)
    {
        (GameDatabase db, WorldState world) = Open(AttackType.MeleeBlade, 4);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(5, 5));
        me.PosZ = heightAboveFloorRaw;
        CreatureState target = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(6, 5));

        ListEventSink events = Swing(db, world, me, FightTargetKind.Creature, target.Id);

        int slash = events.Events.ToList().FindIndex(e => e.EffectRequest is { EffectId.Value: Slash });
        int sound = events.Events.ToList().FindIndex(e => e.ThingSound is { Category: "WEAPON_METAL" });
        Assert.InRange(slash, 0, sound - 1);
        Assert.Equal(new FpPosition3(new Fp32(me.PosX), new Fp32(me.PosY), new Fp32(expectedHeightRaw)), events.Events[sound].ThingSound!.Value.Position);
    }

    /// <summary>The swing asks no health of a door or trap, only a slot that always says yes (<c>0x00498ED5</c>), so one killed or
    /// sold earlier in the turn is struck all the same.</summary>
    [Theory]
    [InlineData(FightTargetKind.Door)]
    [InlineData(FightTargetKind.Trap)]
    public void ASwingStrikesADoorOrTrapThatDiedThisTurn(FightTargetKind kind)
    {
        (GameDatabase db, WorldState world) = Open(AttackType.MeleeScythe, 4, structureImpact: 4);
        world.Tile(10, 10).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(10, 10).OwnerPlayerId = Rival;
        ThingProjection.Place(world, db, [kind == FightTargetKind.Door
            ? new DoorThing(new byte[20]) { X = 10, Y = 10, PlayerId = Rival, DoorId = 1, Unknown_0011 = new byte[3] }
            : new TrapThing(new byte[16]) { X = 10, Y = 10, TrapId = Dk2TerrainFixture.AlarmTrapId, PlayerId = Rival, NumberOfShots = 1 }]);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 10));
        int id;
        if (kind == FightTargetKind.Door)
        {
            world.Doors[0].Health = 0;
            id = world.Doors[0].Id;
        }
        else
        {
            world.Traps[0].Health = 0;
            id = world.Traps[0].Id;
        }

        ListEventSink events = Swing(db, world, me, kind, id);

        Assert.Equal([Strike, Slash], Asked(events).Select(r => r.EffectId.Value));
        Assert.Contains(events.Events, e => e.Kind == (kind == FightTargetKind.Door ? "door_hit" : "trap_hit"));
    }

    /// <summary>A second blow in the turn a door or trap dies changes nothing that lasts: the whole state (gold, counts, the random
    /// stream) ends as after one, and it dies and goes once.</summary>
    [Theory]
    [InlineData(FightTargetKind.Door)]
    [InlineData(FightTargetKind.Trap)]
    public void BlowsOnTheAlreadyDeadLeaveNothingBehind(FightTargetKind kind)
    {
        (ulong once, ListEventSink first) = Turn(1);
        (ulong thrice, ListEventSink more) = Turn(3);

        Assert.Equal(once, thrice);
        foreach ((ListEventSink events, int blows) in new[] { (first, 1), (more, 3) })
        {
            Assert.Equal(blows, events.Events.Count(e => e.Kind == (kind == FightTargetKind.Door ? "door_hit" : "trap_hit")));
            Assert.Single(events.Events, e => e.EffectRequest?.EffectId.Value == 901);
            Assert.Single(events.Events, e => e.Kind == (kind == FightTargetKind.Door ? "door_destroyed" : "trap_removed"));
        }

        (ulong Hash, ListEventSink Events) Turn(int blows)
        {
            (GameDatabase source, WorldState world) = Open(AttackType.MeleeScythe, 4, structureImpact: 4);
            var db = new GameDatabase(source.Terrain.Values, source.Rooms.Values, source.Creatures.Values, source.Variables,
                objects: source.Objects.Values, doors: source.Doors.Values.Select(d => d with { DeathEffectId = 901 }),
                traps: source.Traps.Values.Select(t => t with { DeathEffectId = 901 }), shots: source.Shots.Values);
            world.Tile(10, 10).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(10, 10).OwnerPlayerId = Rival;
            ThingProjection.Place(world, db, [kind == FightTargetKind.Door
                ? new DoorThing(new byte[20]) { X = 10, Y = 10, PlayerId = Rival, DoorId = 6, Unknown_0011 = new byte[3] }
                : new TrapThing(new byte[16]) { X = 10, Y = 10, TrapId = Dk2TerrainFixture.AlarmTrapId, PlayerId = Rival, NumberOfShots = 1 }]);
            CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 10));
            foreach (DoorState door in world.Doors)
            {
                door.Health = 1;
            }

            foreach (TrapState trap in world.Traps)
            {
                trap.Health = 1;
            }

            int id = kind == FightTargetKind.Door ? world.Doors[0].Id : world.Traps[0].Id;
            var sim = new GameSimulation(db, world, 1, [new Once(context =>
            {
                for (int i = 0; i < blows; i++)
                {
                    me.SwingInProgress = true;
                    me.SwingKind = SpellRules.MeleeSwing;
                    me.SwingTargetKind = kind;
                    me.SwingTargetId = id;
                    FightRules.LandBlow(context, me, context.Database.CreatureById(me.CreatureTypeId));
                }
            }), new TrapSystem(), new DoorHealthSystem(), new TrapRemovalSystem(), new DoorRemovalSystem()]);
            var events = new ListEventSink();
            sim.ObserveWith(events);
            sim.Tick();
            return (sim.StateHash(), events);
        }
    }

    [Fact]
    public void ASwingAtADoorStandsTheEffectsAtTheDoorsTileWhenThereIsNoStrikePoint()
    {
        (GameDatabase db, WorldState world) = Open(AttackType.MeleeScythe, 4, structureImpact: 4);
        world.Tile(10, 10).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(10, 10).OwnerPlayerId = Rival;
        ThingProjection.Place(world, db, [new DoorThing(new byte[20])
            { X = 10, Y = 10, PlayerId = Rival, Flags = 0, DoorId = 1, Unknown_0011 = new byte[3] }]);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 10));

        ListEventSink events = Swing(db, world, me, FightTargetKind.Door, world.Doors[0].Id);

        List<ViewEffectRequest> asked = Asked(events);
        Assert.Equal([Strike, Slash], asked.Select(r => r.EffectId.Value));
        Assert.All(asked, r => Assert.Equal((CreatureState.CentreOf(10), CreatureState.CentreOf(10)), (r.Position.X.Raw, r.Position.Y.Raw)));
    }

    [Fact]
    public void ASwingAtATrapAndAtAnObjectAskTheSameEffectsAtTheirPositions()
    {
        (GameDatabase db, WorldState world) = Open(AttackType.MeleeBlade, 1, structureImpact: 5);
        world.Tile(10, 10).TerrainId = Dk2TerrainFixture.ClaimedPath;
        world.Tile(10, 10).OwnerPlayerId = Rival;
        ThingProjection.Place(world, db, [new TrapThing(new byte[16])
            { X = 10, Y = 10, TrapId = Dk2TerrainFixture.AlarmTrapId, PlayerId = Rival, NumberOfShots = 1 }]);
        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 10));

        ListEventSink trap = Swing(db, world, me, FightTargetKind.Trap, world.Traps[^1].Id);
        Assert.Equal([Strike, Slash], Asked(trap).Select(r => r.EffectId.Value));
        Assert.All(Asked(trap), r => Assert.Equal((CreatureState.CentreOf(10), CreatureState.CentreOf(10)), (r.Position.X.Raw, r.Position.Y.Raw)));

        (GameDatabase db2, WorldState world2) = Open(AttackType.MeleeBlade, 1, structureImpact: 5);
        ObjectState thing2 = world2.SpawnObject(db2, db2.Objects.Values.First().ObjectId, Rival, (12 * world2.Width) + 12);
        CreatureState me2 = world2.SpawnCreature(db2, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 10));
        ListEventSink obj = Swing(db2, world2, me2, FightTargetKind.Object, thing2.Id);
        Assert.Equal([Strike, Slash], Asked(obj).Select(r => r.EffectId.Value));
        Assert.All(Asked(obj), r => Assert.Equal((CreatureState.CentreOf(12), CreatureState.CentreOf(12)), (r.Position.X.Raw, r.Position.Y.Raw)));
    }
}
