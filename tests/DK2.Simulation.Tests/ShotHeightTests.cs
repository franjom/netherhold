// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class ShotHeightTests
{
    private static (GameDatabase Db, WorldState World, ShotDef Fireball) Open(GameDatabase? database = null)
    {
        GameDatabase db = database ?? Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(40, 40),
            [PlayerIds.Good, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        return (db, world, db.Shots[Dk2TerrainFixture.FireballShotId] with { Speed = 3686, Mass = 0, Flags = 0, AirFriction = 0 });
    }

    // Two Wizard Fireballs of the Level 5 seed-1 capture, launched 1310 above the floor at an Imp's
    // half height: DK2's shots stand at 5316 and 5373 a turn later, the floor at 4096.
    [Theory]
    [InlineData(64989, 140417, 73495, 136618, -1448, 5316)]
    [InlineData(65073, 145370, 63568, 125065, -543, 5373)]
    public void TheLaunchPitchesTheShotAtTheAimHeight_ConfirmedInCapture(int x, int y, int aimX, int aimY, int velocity, int nativeHeight)
    {
        (GameDatabase _, WorldState? world, ShotDef? fireball) = Open();
        ShotState shot = world.SpawnShot(fireball.ShotId, PlayerIds.Good, x, y);
        shot.PosZ = 1310;
        ShotRules.Launch(shot, fireball, aimX, aimY, 1024);
        Assert.Equal(velocity, shot.VelZ);
        Assert.Equal(nativeHeight - Fp32.One, shot.PosZ + (shot.VelZ / 16));
    }

    [Fact]
    public void AShotWithMassOrNoAimHeightKeepsItsHeight_OursNotDk2()
    {
        (GameDatabase _, WorldState? world, ShotDef? fireball) = Open();
        ShotState heavy = world.SpawnShot(fireball.ShotId, PlayerIds.Good, 64989, 140417);
        heavy.PosZ = 1310;
        ShotRules.Launch(heavy, fireball with { Mass = 8192 }, 73495, 136618, 1024);
        Assert.Equal(0, heavy.VelZ);
        ShotState flat = world.SpawnShot(fireball.ShotId, PlayerIds.Good, 64989, 140417);
        flat.PosZ = 1310;
        ShotRules.Launch(flat, fireball, 73495, 136618);
        Assert.Equal(0, flat.VelZ);
    }

    [Fact]
    public void ALobbedLaunchAddsItsUpwardWord()
    {
        (GameDatabase _, WorldState? world, ShotDef? fireball) = Open();
        ShotState shot = world.SpawnShot(fireball.ShotId, PlayerIds.Good, 64989, 140417);
        shot.PosZ = 1310;
        ShotRules.Launch(shot, fireball with { Flags = ShotRules.Lobbed }, 73495, 136618, 1024);
        Assert.Equal(-1448 + 0x400, shot.VelZ);
    }

    [Fact]
    public void EachTickAddsASixteenthOfTheVerticalVelocityTruncatedTowardZero()
    {
        (GameDatabase? db, WorldState? world, ShotDef _) = Open();
        ShotState shot = ShotRules.Spawn(world, db.Shots[Dk2TerrainFixture.FireballShotId], PlayerIds.Good, 20 * Fp32.One, 20 * Fp32.One,
            0, 0, -1, FightTargetKind.None, CombatRules.NoTarget, PlayerIds.Neutral, -1, 30 * Fp32.One, 20 * Fp32.One);
        shot.Health = 100;
        shot.PosZ = 1310;
        shot.VelX = 100;
        shot.VelZ = -1448;
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new CreatureMovementSystem(), new ShotSystem()]);
        sim.Tick();
        Assert.Equal(1220, shot.PosZ);
        sim.Tick();
        Assert.Equal(1130, shot.PosZ);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeightAndVerticalVelocityAreHashedSavedAndCopied(bool velocity)
    {
        (GameDatabase? db, WorldState? world, ShotDef _) = Open();
        ShotState shot = world.SpawnShot(Dk2TerrainFixture.FireballShotId, PlayerIds.Good, 20 * Fp32.One, 20 * Fp32.One);
        shot.Health = 100;
        var sim = new GameSimulation(db, world, 1, []);
        ulong before = sim.StateHash();
        if (velocity)
        {
            shot.VelZ = -77;
        }
        else
        {
            shot.PosZ = 1310;
        }

        Assert.NotEqual(before, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db);
        ShotState loaded = Assert.Single(restored.World.Shots);
        Assert.Equal((shot.PosZ, shot.VelZ), (loaded.PosZ, loaded.VelZ));
        Assert.Equal(sim.StateHash(), restored.StateHash());
        (GameDatabase _, WorldState? copy, ShotDef _) = Open();
        copy.CopyFrom(world);
        Assert.Equal((shot.PosZ, shot.VelZ), (Assert.Single(copy.Shots).PosZ, Assert.Single(copy.Shots).VelZ));
    }

    // Q398's creature clause (0x004B5590's height axis, restored): the vertical distance under the full
    // sum of the shot's height (2R, its 0x004B7E10 word) and the creature's level-scaled height
    // (0x004B5D80), strict. The shot stands at its placed height — VelZ 0 keeps it there, the airborne
    // pattern of this file; the goblin stands on the ordinary floor (PosZ 0). The bounds come from the
    // fixture's definition words and the database's stat table, never from the predicate under test.
    private const int ShotDamage = 300;

    private static (GameSimulation Sim, ShotState Shot, CreatureState Goblin) OpenStandingShot(GameDatabase db, WorldState world, Fp32 height)
    {
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.Good, new TilePos(20, 20));
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        ShotState shot = ShotRules.Spawn(world, fireball, PlayerIds.FirstKeeper, goblin.PosX, goblin.PosY,
            data1: ShotDamage, data2: 0, casterId: CombatRules.NoTarget, targetKind: FightTargetKind.None,
            targetId: CombatRules.NoTarget, targetPlayerId: PlayerIds.Neutral, targetTileIndex: CombatRules.NoTarget,
            targetX: goblin.PosX, targetY: goblin.PosY);
        shot.PosZ = height.Raw;
        Assert.Equal(goblin.PosX, shot.PosX);
        Assert.Equal(goblin.PosY, shot.PosY);
        return (new GameSimulation(db, world, 1, [new CombatSystem(), new CreatureMovementSystem(), new ShotSystem()]), shot, goblin);
    }

    private static (int ShotHeight, int StandingHeight) Bounds(GameDatabase db)
    {
        return (2 * db.Shots[Dk2TerrainFixture.FireballShotId].Radius, db.CreatureById(Dk2TerrainFixture.GoblinCreatureId).Height.Raw);
    }

    [Fact]
    public void HYPOTHESIS_BelowTheSumOfBothHeightsTheShotStrikesTheStandingCreature()
    {
        (GameDatabase db, WorldState world, ShotDef _) = Open();
        (int shotHeight, int goblinHeight) = Bounds(db);
        (GameSimulation sim, ShotState shot, CreatureState goblin) = OpenStandingShot(db, world, new Fp32(shotHeight + goblinHeight - 1));
        Assert.Equal(0, goblin.PosZ);
        int health = goblin.Health;
        sim.Tick();
        Assert.Equal(health - ShotDamage, goblin.Health);
        // The goblin never left the floor.
        Assert.Equal(0, goblin.PosZ);
        Assert.DoesNotContain(shot, world.Shots);
    }

    [Fact]
    public void HYPOTHESIS_AtExactlyTheSumOfBothHeightsTheShotPassesTheStandingCreature()
    {
        (GameDatabase db, WorldState world, ShotDef _) = Open();
        (int shotHeight, int goblinHeight) = Bounds(db);
        int height = shotHeight + goblinHeight;
        (GameSimulation sim, ShotState shot, CreatureState goblin) = OpenStandingShot(db, world, new Fp32(height));
        int health = goblin.Health;
        sim.Tick();
        // The sum itself is a miss: the native test is strict.
        Assert.Equal(health, goblin.Health);
        Assert.Equal(0, goblin.PosZ);
        // The shot keeps its placed height.
        Assert.Equal(height, shot.PosZ);
        Assert.Contains(shot, world.Shots);
    }

    [Fact]
    public void HYPOTHESIS_WellAboveTheSumOfBothHeightsTheShotPassesOverTheStandingCreature()
    {
        (GameDatabase db, WorldState world, ShotDef _) = Open();
        (int shotHeight, int goblinHeight) = Bounds(db);
        int height = shotHeight + goblinHeight + shotHeight;
        (GameSimulation sim, ShotState shot, CreatureState goblin) = OpenStandingShot(db, world, new Fp32(height));
        shot.VelX = 100;
        int start = shot.PosX;
        int health = goblin.Health;
        sim.Tick();
        sim.Tick();
        sim.Tick();
        // No contact, no damage.
        Assert.Equal(health, goblin.Health);
        Assert.Equal(0, goblin.PosZ);
        // The shot kept flying.
        Assert.True(shot.PosX > start);
        // The shot stayed at its placed height.
        Assert.Equal(height, shot.PosZ);
    }

    [Theory]
    [InlineData(4709, true)]
    [InlineData(4710, false)]
    public void HYPOTHESIS_AHigherLevelStandingCreatureUsesItsConfiguredHeight(int heightRaw, bool shouldHit)
    {
        const byte level = 3;
        const int heightPercent = 150;
        GameDatabase basis = Dk2TerrainFixture.Database();
        var levelVariables = new GlobalVariables();
        levelVariables.CreatureStats.AddRange(basis.Variables.CreatureStats);
        levelVariables.CreatureStats.Add(new CreatureStatEntry((int)CreatureStatId.HeightTiles, heightPercent, level, FirstPerson: false));
        (GameDatabase db, WorldState world, ShotDef _) = Open(basis.ForLevel(levelVariables));
        Assert.Equal(heightPercent, db.StatPercent(CreatureStatId.HeightTiles, level));
        (int shotHeight, int goblinHeight) = Bounds(db);
        Assert.Equal(1638, shotHeight);
        Assert.Equal(2048, goblinHeight);
        // The authored 150% height is 3072; adding the shot's 1638 gives the strict limit 4710.
        (GameSimulation sim, ShotState shot, CreatureState goblin) = OpenStandingShot(db, world, new Fp32(heightRaw));
        goblin.Level = level;
        int health = goblin.Health;
        sim.Tick();
        Assert.Equal(shouldHit ? health - ShotDamage : health, goblin.Health);
        Assert.Equal(0, goblin.PosZ);
        if (shouldHit)
        {
            Assert.DoesNotContain(shot, world.Shots);
        }
        else
        {
            Assert.Contains(shot, world.Shots);
        }
    }
}
