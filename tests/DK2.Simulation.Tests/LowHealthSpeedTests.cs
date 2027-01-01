// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Simulation.Tests;

/// <summary>Creature update's first speed modifier (<c>0x0048962C..0x004896C2</c>): under a fifth of
/// its level-scaled maximum health a creature moves at half speed. Level 5, turn 1851: Thief 434 at
/// 150 of 1500 approached at 4912 a tick, half its walk of 9824. The branch's stamp half
/// (<c>0x004896CE..0x00489705</c>) moves the four recharge stamps on DK2's odd game turns; the turn
/// is the project's tick plus one (<c>0x00517490</c>, GameSimulation.cs:388), so on ours' even ticks
/// (Q1773).</summary>
public class LowHealthSpeedTests
{
    [Fact]
    public void ACreatureUnderAFifthOfItsHealthHasHalfItsSpeed_AtAFifthItsWhole()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(10, 10), [(byte)0, PlayerIds.FirstKeeper]);
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.FirstKeeper, new TilePos(5, 5));
        CreatureDef definition = db.CreatureById(goblin.CreatureTypeId);
        int fifth = CreatureLevelRules.MaxHealth(db, definition, goblin.Level) * 20 / 100;
        const int cap = 614 << 4;

        goblin.Health = fifth;
        Assert.Equal(cap, LowHealthSpeedRules.SpeedCap(db, definition, goblin, cap));
        goblin.Health = fifth - 1;
        Assert.Equal(307 << 4, LowHealthSpeedRules.SpeedCap(db, definition, goblin, cap));

        // The maximum is the level-scaled one.
        goblin.Level = 5;
        int fifthAtFive = CreatureLevelRules.MaxHealth(db, definition, 5) * 20 / 100;
        Assert.NotEqual(fifth, fifthAtFive);
        goblin.Health = fifthAtFive;
        Assert.Equal(cap, LowHealthSpeedRules.SpeedCap(db, definition, goblin, cap));
        goblin.Health = fifthAtFive - 1;
        Assert.Equal(307 << 4, LowHealthSpeedRules.SpeedCap(db, definition, goblin, cap));
    }

    // 0x00489639: a worker skips the whole branch, whatever the turn — tick 102 here is the odd
    // native turn where a weak creature's stamps would move, and the worker still keeps them.
    [Fact]
    public void AnImpUnderAFifthOfItsHealthKeepsItsSpeedAndItsRecharge()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(10, 10), [(byte)0, PlayerIds.FirstKeeper]);
        CreatureState imp = world.SpawnArrived(db, Dk2TerrainFixture.ImpCreatureId, PlayerIds.FirstKeeper, new TilePos(5, 5));
        CreatureDef definition = db.CreatureById(imp.CreatureTypeId);
        imp.Health = 1;
        imp.TimeLastUsedMelee = 100;
        imp.SpellStamps[0] = 90;
        Assert.Equal(614 << 4, LowHealthSpeedRules.SpeedCap(db, definition, imp, 614 << 4));
        LowHealthSpeedRules.DelayRecharge(db, definition, imp, 102);
        Assert.Equal((100L, 90L, 0), (imp.TimeLastUsedMelee, imp.SpellStamps[0], imp.MeleeStampDelay));
    }

    // 0x004896CE: the turn read is World_GetGameTurn (0x00517490), the project's tick plus one, so
    // its odd turns are ours' even ticks, and only then do the four stamps move (Q1773).
    [Fact]
    public void AWeakCreatureMovesItsFourStampsOnAnOddNativeTurnAndHoldsThemOnAnEvenOne()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(10, 10), [(byte)0, PlayerIds.FirstKeeper]);
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.FirstKeeper, new TilePos(5, 5));
        CreatureDef definition = db.CreatureById(goblin.CreatureTypeId);
        // Weak input: a non-worker under a fifth of its level-scaled maximum.
        goblin.Level = 5;
        goblin.Health = CreatureLevelRules.MaxHealth(db, definition, 5) * 20 / 100 - 1;
        goblin.TimeLastUsedMelee = 100;
        goblin.SpellStamps[0] = 90;
        goblin.SpellStamps[1] = 91;
        goblin.SpellStamps[2] = 92;

        // Tick 102 is native turn 103, odd: all four stamps move, and the melee move is counted.
        LowHealthSpeedRules.DelayRecharge(db, definition, goblin, 102);
        Assert.Equal(
            (101L, 91L, 92L, 93L, 1),
            (goblin.TimeLastUsedMelee, goblin.SpellStamps[0], goblin.SpellStamps[1], goblin.SpellStamps[2], goblin.MeleeStampDelay));

        // Tick 103 is native turn 104, even: nothing moves, counted or otherwise.
        LowHealthSpeedRules.DelayRecharge(db, definition, goblin, 103);
        Assert.Equal(
            (101L, 91L, 92L, 93L, 1),
            (goblin.TimeLastUsedMelee, goblin.SpellStamps[0], goblin.SpellStamps[1], goblin.SpellStamps[2], goblin.MeleeStampDelay));
    }

    // The native increments have no zero guard (0x004896D7..0x00489705); ours keeps its NeverUsed
    // sentinel, and an untouched melee stamp moves the delay count nowhere.
    [Fact]
    public void AWeakCreatureKeepsItsNeverUsedStampsOnAnOddNativeTurn()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(10, 10), [(byte)0, PlayerIds.FirstKeeper]);
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.FirstKeeper, new TilePos(5, 5));
        CreatureDef definition = db.CreatureById(goblin.CreatureTypeId);
        goblin.Health = 1;
        goblin.SpellStamps[0] = 90;
        goblin.TimeLastUsedMelee = CreatureState.NeverUsed;

        LowHealthSpeedRules.DelayRecharge(db, definition, goblin, 102);

        Assert.Equal(
            (91L, CreatureState.NeverUsed, CreatureState.NeverUsed, CreatureState.NeverUsed, 0),
            (goblin.SpellStamps[0], goblin.SpellStamps[1], goblin.SpellStamps[2], goblin.TimeLastUsedMelee, goblin.MeleeStampDelay));
    }

    // The weak test is strict (0x004896A1 JLE skips at a fifth): a creature at a fifth of its
    // level-scaled maximum is not weak, so the odd native turn moves nothing of it either.
    [Fact]
    public void ACreatureAtAFifthOfItsHealthKeepsItsStampsOnAnOddNativeTurn()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(10, 10), [(byte)0, PlayerIds.FirstKeeper]);
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.FirstKeeper, new TilePos(5, 5));
        CreatureDef definition = db.CreatureById(goblin.CreatureTypeId);
        goblin.Level = 5;
        goblin.Health = CreatureLevelRules.MaxHealth(db, definition, 5) * 20 / 100;
        goblin.TimeLastUsedMelee = 100;
        goblin.SpellStamps[0] = 90;

        LowHealthSpeedRules.DelayRecharge(db, definition, goblin, 102);

        Assert.Equal(
            (100L, 90L, CreatureState.NeverUsed, CreatureState.NeverUsed, 0),
            (goblin.TimeLastUsedMelee, goblin.SpellStamps[0], goblin.SpellStamps[1], goblin.SpellStamps[2], goblin.MeleeStampDelay));
    }
}
