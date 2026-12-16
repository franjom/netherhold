// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Hunger put on a creature by a script (creature trigger action 29, <c>0x0049AE90</c>) or by a
/// shot (process 8, <c>0x004AE7C0</c>). No shipped trigger or shot does either.</summary>
public sealed class ScriptedHungerTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = 4, HungerShotId = 200;
    private const int ScaledLevel = 5;

    /// <summary>Goblins with a HungerFill of 3, which the level row makes 4 (4.5 truncated) at level 5.</summary>
    private static (GameDatabase Db, WorldState World, CreatureState Goblin) Setup(
        int level, uint processFlags = ShotRules.HitThingEvent, uint flags = 0, ushort health = 20, int speed = 0,
        byte collideType = ShotRules.CollideNone)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var variables = new GlobalVariables();
        foreach (KeyValuePair<VariableTypeId, MiscVariable> entry in basis.Variables.Misc)
        {
            variables.Misc[entry.Key] = entry.Value;
        }

        variables.CreatureStats.Add(new CreatureStatEntry((int)CreatureStatId.HungerFill, 150, ScaledLevel, FirstPerson: false));
        var shot = new ShotDef(new byte[239])
        {
            Name = "Hunger", MeshResource = basis.Shots[4].MeshResource, Light = basis.Shots[4].Light, SoundCategory = "",
            ShotId = HungerShotId, Speed = speed, Radius = 819, Health = health, Flags = flags,
            ShotProcessFlags = processFlags, CollideType = collideType, ProcessType = ShotRules.HungerProcess,
        };
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.GoblinCreatureId ? c with { HungerFill = 3 } : c),
            variables, objects: basis.Objects.Values, shots: basis.Shots.Values.Append(shot));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(new TilePos(x, y)).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(10, 10));
        goblin.Level = level;
        goblin.HungerNeed = 1;
        return (db, world, goblin);
    }

    private static ShotState Fire(GameDatabase db, WorldState world, FightTargetKind kind, int targetId, int tileX = 3)
    {
        int x = CreatureState.CentreOf(tileX), y = CreatureState.CentreOf(3);
        return ShotRules.Spawn(world, db.Shots[HungerShotId], Keeper, x, y, 0, 0, 0, kind, targetId, Rival, -1, x, y);
    }

    private static GameSimulation Shots(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, 1, [new ShotSystem()]);
    }

    [Theory]
    [InlineData(1, 1 + 3)]
    [InlineData(ScaledLevel, 1 + 4)]
    public void Action29AddsOneScaledHelping(int level, int expected)
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(level);
        goblin.TriggerId = 5;
        TriggerRecord[] records =
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 5, Type = 1, RepeatCount = 1, ChildTriggerId = unchecked((ushort)-1),
                Parameters = new Dictionary<string, long> { ["Comparison"] = 3, ["FlagId"] = 0, ["Flag"] = 1, ["IndirectFlagId"] = 0, ["Value"] = 0 },
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = unchecked((ushort)-1), Type = 29, ChildTriggerId = 0xFFFE,
                Parameters = new Dictionary<string, long>(),
            },
        ];

        TriggerRunResult run = new TriggerExecutor(new TriggerTree(records, 0), world.Triggers, world, db).Run(1);

        Assert.Equal((byte)29, Assert.Single(run.CreatureActions).Type);
        Assert.Equal(expected, goblin.HungerNeed);
        Assert.Empty(run.Partial);
        Assert.Empty(run.Unhandled);
    }

    // Scaled and truncated first, then multiplied: 4 x 5, not 22.
    [Theory]
    [InlineData(1, 1 + 15)]
    [InlineData(ScaledLevel, 1 + 20)]
    public void Process8AddsFiveScaledHelpings(int level, int expected)
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(level, ShotRules.FirstTickEvent);
        Fire(db, world, FightTargetKind.Creature, goblin.Id);

        Shots(db, world).Run(3);

        Assert.Equal(expected, goblin.HungerNeed);
        Assert.Single(world.Shots);
    }

    [Fact]
    public void Process8IgnoresADeadSlotAndAThingThatIsNoCreature()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(1, ShotRules.FirstTickEvent);
        Fire(db, world, FightTargetKind.Creature, goblin.Id + 1000);
        Fire(db, world, FightTargetKind.Body, goblin.Id);
        Fire(db, world, FightTargetKind.None, goblin.Id);

        Shots(db, world).Run(2);

        Assert.Equal(1, goblin.HungerNeed);
    }

    // A corpse is a class 6 thing in DK2 and is not fed; a dying creature is still class 0 and is.
    [Theory]
    [InlineData(false, 1 + 15)]
    [InlineData(true, 1)]
    public void Process8FeedsADyingCreatureButNotACorpse(bool corpse, int expected)
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(1, ShotRules.FirstTickEvent);
        Assert.True(CreatureDeathRules.Collapse(new StateHookContext(world, db), goblin));
        if (corpse)
        {
            CreatureDeathRules.BecomeCorpse(world, db, goblin);
        }

        Assert.Equal(corpse, CreatureDeathRules.IsCorpse(goblin));
        Fire(db, world, FightTargetKind.Creature, goblin.Id);

        Shots(db, world).Run(1);

        Assert.Equal(expected, goblin.HungerNeed);
    }

    // 0x004ABFC1 ignores the result: the shot that struck still dies on the thing.
    [Fact]
    public void Process8OnAHitFeedsTheStruckCreatureAndTheShotStillDiesOnIt()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(
            1, ShotRules.HitThingEvent, ShotRules.DiesOnThing, collideType: ShotRules.CollideEnemies);
        ShotState shot = Fire(db, world, FightTargetKind.None, 0);
        shot.PosX = goblin.PosX;
        shot.PosY = goblin.PosY;
        shot.PosZ = goblin.PosZ;

        Shots(db, world).Run(2);

        Assert.Equal(1 + 15, goblin.HungerNeed);
        Assert.Empty(world.Shots);
    }

    [Fact]
    public void ABounceRaisesNoHitSolidEvent()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(
            1, ShotRules.HitSolidEvent, ShotRules.Bounces, speed: 4096);
        ShotState shot = Fire(db, world, FightTargetKind.Creature, goblin.Id, tileX: 1);
        shot.VelX = -4096;

        new GameSimulation(db, world, 1, [new ShotBounceTests.NavigationRefresh(), new ShotSystem()]).Run(1);

        Assert.Equal(2048, shot.VelX);
        Assert.Equal(1, goblin.HungerNeed);
    }

    // 0x004AB314: a 0 from the pre-move event leaves before the move and the countdown.
    [Fact]
    public void Process8BeforeTheMoveFeedsEveryTurnAndTheShotNeitherMovesNorCountsDown()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(
            1, ShotRules.PreMoveEvent, ShotRules.CountsDown, health: 2, speed: 2048);
        ShotState shot = Fire(db, world, FightTargetKind.Creature, goblin.Id);
        shot.VelX = 2048;

        Shots(db, world).Run(4);

        Assert.Equal(1 + (4 * 15), goblin.HungerNeed);
        Assert.Equal((CreatureState.CentreOf(3), 2), (shot.PosX, shot.Health));
        Assert.Same(shot, Assert.Single(world.Shots));
    }

    // 0x004AB4AA: a 0 from the hit-solid event leaves before the die-on-solid test and the countdown,
    // and the standing shot raises it again the next turn.
    [Fact]
    public void Process8OnAWallKeepsTheShotAliveAndFeedsEveryTurn()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(
            1, ShotRules.HitSolidEvent, ShotRules.CountsDown | ShotRules.DiesOnSolid, health: 2, speed: 4096);
        ShotState shot = Fire(db, world, FightTargetKind.Creature, goblin.Id, tileX: 1);
        shot.VelX = -4096;

        Shots(db, world).Run(3);

        Assert.Equal(1 + (3 * 15), goblin.HungerNeed);
        Assert.Equal(2, shot.Health);
        Assert.Same(shot, Assert.Single(world.Shots));
    }

    [Fact]
    public void Process8AtDeathFeedsOnceAndTheShotIsGone()
    {
        (GameDatabase db, WorldState world, CreatureState goblin) = Setup(
            1, ShotRules.DeathEvent, ShotRules.CountsDown, health: 2);
        Fire(db, world, FightTargetKind.Creature, goblin.Id);

        Shots(db, world).Run(4);

        Assert.Equal(1 + 15, goblin.HungerNeed);
        Assert.Empty(world.Shots);
    }
}
