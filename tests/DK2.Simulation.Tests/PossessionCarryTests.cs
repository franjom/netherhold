// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Action 28 (<c>0x00516EC0</c>) and states 247 to 249: a possessed Giant or Bile Demon takes up a worker or a
/// book and throws it (Q2241).</summary>
public sealed class PossessionCarryTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = PlayerIds.FirstKeeper + 1;
    private const byte Imp = Dk2TerrainFixture.ImpCreatureId, Goblin = Dk2TerrainFixture.GoblinCreatureId;
    private const ushort East = 0x200;

    private static (GameDatabase Db, WorldState World, CreatureState Me) Open(int eyeHeight = 3000)
    {
        GameDatabase db = Dk2TerrainFixture.Database(Dk2TerrainFixture.Possessor() with { FootprintRadius = new Fp32(1740), EyeHeight = new Fp32(eyeHeight) });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20),
            [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        CreatureState me = world.SpawnCreature(db, Dk2TerrainFixture.PossessorCreatureId, Keeper, new TilePos(10, 10));
        me.Possessed = true;
        me.Heading = East;
        world.Player(Keeper).PossessedCreatureId = me.Id;
        return (db, world, me);
    }

    private static CreatureState Worker(GameDatabase db, WorldState world, CreatureState me, int dx, int dy = 0, byte owner = Keeper, byte type = Imp)
    {
        CreatureState worker = world.SpawnCreature(db, type, owner, new TilePos(10, 10));
        (worker.PosX, worker.PosY) = (me.PosX + dx, me.PosY + dy);
        return worker;
    }

    private static InputFrame Press(CreatureState me, ushort yaw = East)
    {
        return InputFrame.Of(new CarryPossessedCommand(Keeper, new PossessionAim(
            new FpPosition3(new Fp32(me.PosX), new Fp32(me.PosY), new Fp32(Fp32.One + me.PosZ)), new Dk2Angle(yaw), new Dk2Angle(0x200))));
    }

    /// <summary>The action, the state handlers and the physical pass, without the jobs.</summary>
    private static GameSimulation Sim(GameDatabase db, WorldState world)
    {
        var sim = new GameSimulation(db, world, 1, [new PossessionSystem(), new PossessionCarryStep()]);
        sim.Run(2);
        return sim;
    }

    private static void InTheAir(GameDatabase db, WorldState world, CreatureState body, int vx, int vy, int vz)
    {
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), body, PossessionCarryRules.ThrownState, 0));
        body.PosZ = 2000;
        (body.PhysicalVelocityX, body.PhysicalVelocityY, body.CreationVelocityZ) = (vx, vy, vz);
        (body.ThrowLastVelocityX, body.ThrowLastVelocityY) = (vx, vy);
    }

    [Theory]
    [InlineData(4095, 0, Keeper, Imp, true)]
    [InlineData(4096, 0, Keeper, Imp, false)] // one tile is out of reach
    [InlineData(-1000, 0, Keeper, Imp, false)] // behind
    [InlineData(1000, 0, Rival, Imp, false)]
    [InlineData(1000, 0, Keeper, Goblin, false)] // no worker
    public void OnlyAnOwnWorkerInTheConeUnderATileAwayIsTakenUp(int dx, int dy, byte owner, byte type, bool taken)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, dx, dy, owner, type);
        GameSimulation sim = Sim(db, world);
        me.TimeLastUsedMelee = -5;
        me.MeleeStampDelay = 3;
        long now = sim.CurrentTick.Value;

        sim.Tick(Press(me));

        Assert.Equal(taken ? worker.Id : 0, world.Player(Keeper).PossessionCarriedId);
        Assert.Equal(taken, worker.Dk2StateId == PossessionCarryRules.CarriedState);
        Assert.Equal(taken ? (now, 0) : (-5L, 3), ((long)me.TimeLastUsedMelee, (int)me.MeleeStampDelay));
    }

    [Fact]
    public void TheNearerOfTwoWorkersIsTaken()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        Worker(db, world, me, 2000);
        CreatureState near = Worker(db, world, me, 1200);
        Worker(db, world, me, 1800);
        GameSimulation sim = Sim(db, world);
        sim.Tick(Press(me));
        Assert.Equal(near.Id, world.Player(Keeper).PossessionCarriedId);
    }

    [Fact]
    public void TheWorkerRidesHalfATileAheadAtItsBearersEyeHeight()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, 1000);
        GameSimulation sim = Sim(db, world);
        sim.Tick(Press(me));
        me.PosX += 5000;
        me.Heading = 0x400;
        sim.Tick();
        Assert.Equal((me.PosX, me.PosY + 0x800), (worker.PosX, worker.PosY));
        Assert.Equal(me.PosZ + 3000, worker.PosZ);
        Assert.Equal(CreatureActivity.PossessionCarried, worker.Activity);
        Assert.True(StatusEffectRules.IsIncapacitated(worker));
    }

    [Fact]
    public void ASecondPressThrowsTheWorkerAlongTheAim()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, 1000);
        GameSimulation sim = Sim(db, world);
        sim.Tick(Press(me));
        sim.Tick();
        me.TimeLastUsedMelee = -5;
        long now = sim.CurrentTick.Value;

        sim.Tick(Press(me));

        Assert.Equal(0, world.Player(Keeper).PossessionCarriedId);
        Assert.Equal(now, (long)me.TimeLastUsedMelee);
        Assert.Equal(PossessionCarryRules.ThrownState, worker.Dk2StateId);
        Assert.Equal((0x20000, 0, 0x4000), (worker.PhysicalVelocityX, worker.PhysicalVelocityY, worker.CreationVelocityZ));
    }

    /// <summary>The first turn's change from rest adds the health to the landing (<c>0x004834E4</c>), so a throw kills.</summary>
    [Fact]
    public void AThrownWorkerDiesWhereItLands()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, 1000);
        GameSimulation sim = Sim(db, world);
        sim.Tick(Press(me));
        sim.Tick();
        sim.Tick(Press(me));
        int health = worker.Health;
        sim.Tick();
        Assert.Equal(health, worker.ThrowDamage);
        Assert.InRange(worker.ThrowSpin, -1000, 999);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        worker.PosZ = 0;
        sim.Tick();
        Assert.True(worker.Health <= 0);
        Assert.Contains(sink.Events, e => e.EffectRequest?.EffectId == new EffectId(117));
    }

    [Fact]
    public void AWorkerWhoseBearerIsGoneFallsForFiftyAndLies_ThenIdles()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, 1000);
        GameSimulation sim = Sim(db, world);
        sim.Tick(Press(me));
        sim.Tick();
        world.Player(Keeper).PossessedCreatureId = 0;
        sim.Tick();
        Assert.Equal(0, world.Player(Keeper).PossessionCarriedId);
        Assert.Equal(PossessionCarryRules.ThrownState, worker.Dk2StateId);
        Assert.Equal((0, 0), (worker.PhysicalVelocityX, worker.PhysicalVelocityY));
        int health = worker.Health;
        worker.PosZ = 0;
        sim.Tick();
        Assert.Equal(health - 50, worker.Health);
        Assert.Equal(PossessionCarryRules.LandedState, worker.Dk2StateId);
        (worker.PhysicalVelocityX, worker.PhysicalVelocityY) = (5, 5);
        sim.Tick();
        Assert.Equal(PossessionCarryRules.LandedState, worker.Dk2StateId);
        worker.PhysicalVelocityY = 0;
        sim.Tick();
        Assert.Equal(CreatureStateMachine.Idle, worker.Dk2StateId);
    }

    [Theory]
    [InlineData(Rival)]
    [InlineData(Keeper)] // a friend is struck too, when no enemy is
    public void AThrownWorkerStrikesWhatItMeetsAndPassesItsVelocityOn(byte owner)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState body = Worker(db, world, me, 12000);
        CreatureState struck = Worker(db, world, me, 12300, 0, owner, Goblin);
        GameSimulation sim = Sim(db, world);
        InTheAir(db, world, body, 700, 90, 30);
        int speed = body.Body.MaxSpeed >> 4, health = struck.Health, own = body.Health;

        sim.Tick();

        Assert.True(speed >> 6 > 0);
        Assert.Equal(health - (speed >> 6), struck.Health);
        Assert.Equal((700, 90, 30), (struck.PhysicalVelocityX, struck.PhysicalVelocityY, struck.CreationVelocityZ));
        Assert.Equal((700 - speed, 90), (body.PhysicalVelocityX, body.PhysicalVelocityY));
        Assert.Equal((own, own), (body.Health, body.ThrowDamage));
    }

    /// <summary>Whole turns, the physical pass included: a worker in the arms has no weight (<c>0x0048ED40</c>), one let go
    /// has it at once, 0x4000 less 240 * 256 in its first turn. Shipped eye heights: the Giant's 3072, the Bile Demon's 1515.</summary>
    [Theory]
    [InlineData(3072, 256)]
    [InlineData(1515, 0)]
    public void InWholeTurnsACarriedWorkerStaysUp_AndAThrownOneFliesTwoTilesFalling(int eyeHeight, int afterOneTurn)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open(eyeHeight);
        CreatureState worker = Worker(db, world, me, 1000);
        var sim = new GameSimulation(db, world, 1, SimulationSystems.Default());
        sim.Tick(Press(me));
        sim.Run(5);
        CreatureDef imp = db.CreatureById(Imp);
        Assert.Equal((me.PosX + 0x800, me.PosZ + eyeHeight), (worker.PosX, worker.PosZ));
        Assert.True(WaterSpeedRules.IsFlying(imp, worker));
        int from = worker.PosX, health = worker.Health;

        sim.Tick(Press(me));

        Assert.False(WaterSpeedRules.IsFlying(imp, worker));
        Assert.Equal((from + 0x2000, afterOneTurn), (worker.PosX, worker.PosZ));
        Assert.Equal(health, worker.Health);
        sim.Run(2);
        Assert.True(worker.Health <= 0);
    }

    /// <summary>A Giant's throw is still in the air after its first turn, and strikes who stands there; a Bile Demon's is down.</summary>
    [Theory]
    [InlineData(3072, true)]
    [InlineData(1515, false)]
    public void InWholeTurnsOnlyAThrowFromHighUpStrikesWhoStandsWhereItComesDown(int eyeHeight, bool strikes)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open(eyeHeight);
        CreatureState worker = Worker(db, world, me, 1000);
        var sim = new GameSimulation(db, world, 1, SimulationSystems.Default());
        sim.Tick(Press(me));
        sim.Tick();
        CreatureState struck = Worker(db, world, me, 0x2800, 0, Keeper, Goblin);
        int health = struck.Health;
        sim.Tick(Press(me));
        (struck.PosX, struck.PosY) = (worker.PosX, worker.PosY);
        sim.Tick();
        Assert.Equal(strikes ? health - (worker.Body.MaxSpeed >> 10) : health, struck.Health);
    }

    /// <summary>The enemies predicate walks every tile (<c>0x004835CE</c>) before the friends one starts (<c>0x004835EE</c>), so where the chain
    /// puts the two does not matter.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OfTwoItOverlapsTheEnemyIsStruck(bool ownFirst)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState body = Worker(db, world, me, 12000);
        CreatureState first = Worker(db, world, me, 12300, 0, ownFirst ? Keeper : Rival, Goblin);
        CreatureState second = Worker(db, world, me, 12300, 0, ownFirst ? Rival : Keeper, Goblin);
        (CreatureState own, CreatureState enemy) = ownFirst ? (first, second) : (second, first);
        GameSimulation sim = Sim(db, world);
        InTheAir(db, world, body, 700, 90, 30);
        (int ownHealth, int enemyHealth) = (own.Health, enemy.Health);

        sim.Tick();

        Assert.Equal((ownHealth, enemyHealth - (body.Body.MaxSpeed >> 10)), (own.Health, enemy.Health));
    }

    [Theory]
    [InlineData(Rival)]
    [InlineData(Keeper)]
    public void ADownedCreatureIsPassedOver(byte owner)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState body = Worker(db, world, me, 12000);
        CreatureState downed = Worker(db, world, me, 12300, 0, owner, Goblin);
        GameSimulation sim = Sim(db, world);
        InTheAir(db, world, body, 700, 90, 30);
        downed.Health = 0;

        sim.Tick();

        Assert.Equal((0, 0), (downed.PhysicalVelocityX, downed.PhysicalVelocityY));
        Assert.Equal((700, 0), (body.PhysicalVelocityX, body.ThrowDamage));
    }

    [Theory]
    [InlineData(PossessionCarryRules.CarriedState)]
    [InlineData(PossessionCarryRules.ThrownState)]
    [InlineData(PossessionCarryRules.LandedState)]
    public void AHeldThrownOrLandedWorkerIsIncapacitated(int state)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, 1000);
        Assert.False(StatusEffectRules.IsIncapacitated(worker));
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), worker, state, 0));
        Assert.True(StatusEffectRules.IsIncapacitated(worker));
    }

    private static readonly TilePos Aside = new TilePos(14, 14);

    /// <summary>A body in the air at <paramref name="z"/> over a point beside <paramref name="at"/>, one turn on.</summary>
    private static CreatureState FlyOver(GameDatabase db, WorldState world, CreatureState me, int x, int y, int z)
    {
        CreatureState body = Worker(db, world, me, 0);
        (body.PosX, body.PosY) = (x - 200, y);
        GameSimulation sim = Sim(db, world);
        InTheAir(db, world, body, 700, 90, 30);
        body.PosZ = z;
        sim.Tick();
        return body;
    }

    [Theory]
    [InlineData(1, Rival, false, 2000, true)]
    [InlineData(1, Keeper, false, 2000, true)] // the thrower's own door too
    [InlineData(1, Rival, true, 2000, false)] // open
    [InlineData(1, Rival, false, 2048, false)] // a door has no height, the Imp 2048
    [InlineData(6, Rival, false, 2000, false)] // a Barricade
    public void AThrownWorkerStrikesAClosedDoor(byte doorId, byte owner, bool open, int z, bool struck)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        ref TileState tile = ref world.Tile(Aside);
        tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
        tile.OwnerPlayerId = owner;
        ThingProjection.Place(world, db, [new DoorThing(new byte[20]) { X = Aside.X, Y = Aside.Y, PlayerId = owner, DoorId = doorId, Unknown_0011 = new byte[3] }]);
        DoorState door = Assert.Single(world.Doors);
        door.Open = open;
        int health = door.Health;

        CreatureState body = FlyOver(db, world, me, CreatureState.CentreOf(14), CreatureState.CentreOf(14), z);

        int speed = body.Body.MaxSpeed >> 4;
        Assert.Equal(struck ? health - (speed >> 6) : health, door.Health);
        Assert.Equal(struck ? 700 - speed : 700, body.PhysicalVelocityX);
    }

    [Theory]
    [InlineData(Rival, 2500, 0, true)] // an enemy's trap counts its own height
    [InlineData(Rival, 3048, 0, false)]
    [InlineData(Rival, 2000, 1000, true)] // and half a tile of width
    [InlineData(Rival, 2000, 1200, false)]
    [InlineData(Keeper, 2000, 0, true)] // one's own is a point
    [InlineData(Keeper, 2500, 0, false)]
    [InlineData(Keeper, 2000, 1000, false)]
    public void AThrownWorkerStrikesATrapUnderTheSummedSizes(byte owner, int z, int aside, bool struck)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        var traps = (IDictionary<byte, TrapDef>)db.Traps;
        traps[Dk2TerrainFixture.SentryTrapId] = traps[Dk2TerrainFixture.SentryTrapId] with { Height = 1000 };
        ref TileState tile = ref world.Tile(Aside);
        tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
        tile.OwnerPlayerId = owner;
        ThingProjection.Place(world, db, [new TrapThing(new byte[16]) { X = Aside.X, Y = Aside.Y, TrapId = Dk2TerrainFixture.SentryTrapId, PlayerId = owner, NumberOfShots = 1 }]);
        TrapState trap = Assert.Single(world.Traps);
        int health = trap.Health;
        CreatureState body = FlyOver(db, world, me, trap.PosX - aside, trap.PosY, z);
        Assert.Equal(struck ? health - (body.Body.MaxSpeed >> 10) : health, trap.Health);
    }

    [Theory]
    [InlineData(Rival, true)]
    [InlineData(Keeper, false)]
    public void AnArchPillarHandsTheBlowToAnotherKeepersHeart(byte owner, bool struck)
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), db.Room(RoomTypeId.DungeonHeart), owner);
            }
        }

        world.Player(owner).HeartHealth = 5000;
        var hearts = new HeartSites();
        hearts.Refresh(world, db);
        HeartPillarTarget pillar = hearts.SiteOf(owner)!.Value.Pillars[0];
        CreatureState body = FlyOver(db, world, me, pillar.X.Raw, pillar.Y.Raw, 1500);
        Assert.Equal(struck ? 5000 - (body.Body.MaxSpeed >> 10) : 5000, world.Player(owner).HeartHealth);
    }

    /// <summary>A Boulder is damageable, so it loses the blow flat (<c>0x004B324A</c>).</summary>
    [Fact]
    public void ABoulderLosesTheBlowAndTurnsTheBodyAway()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        ObjectState boulder = world.SpawnObject(db, BoulderRules.ObjectId, Rival, world.TileIndex(Aside));
        boulder.Health = 100;
        CreatureState body = FlyOver(db, world, me, CreatureState.CentreOf(14), CreatureState.CentreOf(14), 1500);
        Assert.Equal((700, 90), (boulder.PhysicalVelocityX, boulder.PhysicalVelocityY));
        Assert.Equal((100 - (body.Body.MaxSpeed >> 10), 700 - (body.Body.MaxSpeed >> 4)), (boulder.Health, body.PhysicalVelocityX));
    }

    [Fact]
    public void AThrownWorkerPassesThroughItsBearer()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState body = Worker(db, world, me, 300);
        GameSimulation sim = Sim(db, world);
        InTheAir(db, world, body, 700, 90, 30);
        int health = me.Health;
        sim.Tick();
        Assert.Equal((health, 0, 700), (me.Health, body.ThrowDamage, body.PhysicalVelocityX));
    }

    [Fact]
    public void ABookIsTakenFromABookCaseAndThrownAsAnEffect()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        ObjectState bookCase = world.SpawnObject(db, 64, Keeper, (10 * world.Width) + 11);
        me.PosX = CreatureState.CentreOf(11) - 1800;
        Worker(db, world, me, 1000);
        GameSimulation sim = Sim(db, world);

        sim.Tick(Press(me));
        Assert.True(world.Player(Keeper).PossessionHoldsBook);
        Assert.Equal(0, world.Player(Keeper).PossessionCarriedId); // the book comes before the worker
        Assert.Contains(bookCase, world.Objects);

        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick(Press(me));
        Assert.False(world.Player(Keeper).PossessionHoldsBook);
        ViewEffectRequest book = Assert.Single(sink.Events, e => e.EffectRequest?.EffectId == new EffectId(222)).EffectRequest!.Value;
        Assert.Equal(new FpPosition3(new Fp32(0x4000), new Fp32(0), new Fp32(0x2000)), book.LaunchVelocity);
        Assert.Equal(East, book.Heading.Raw);
    }

    [Fact]
    public void WhatIsHeldAndThrownSurvivesASnapshot()
    {
        (GameDatabase db, WorldState world, CreatureState me) = Open();
        CreatureState worker = Worker(db, world, me, 1000);
        GameSimulation sim = Sim(db, world);
        sim.Tick(Press(me));
        world.Player(Keeper).PossessionHoldsBook = true;
        worker.PossessionThrown = true;
        worker.ThrowHeading = 0x123;
        (worker.ThrowDamage, worker.ThrowSpin, worker.ThrowLastVelocityX, worker.ThrowLastVelocityY) = (11, -12, 13, -14);

        GameSimulation copy = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, [new PossessionSystem(), new PossessionCarryStep()]);

        CreatureState back = copy.World.CreatureById(worker.Id)!;
        Assert.Equal((true, (ushort)0x123, 11, -12, 13, -14), (back.PossessionThrown, back.ThrowHeading, back.ThrowDamage,
            back.ThrowSpin, back.ThrowLastVelocityX, back.ThrowLastVelocityY));
        Assert.Equal((worker.Id, true), (copy.World.Player(Keeper).PossessionCarriedId, copy.World.Player(Keeper).PossessionHoldsBook));
        Assert.Equal(sim.StateHash(), copy.StateHash());
    }
}
