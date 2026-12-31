// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The spell arms and the shots they fire — docs/research/combat-spells.md and shots.md,
/// ADR-0167: a caster at range engages with its surveyed attack spell, casts when the cooldown
/// allows, and the shot leaves after the slot's wind-up, flies at the definition's speed, and
/// deals its data word flat on contact. The fixture Warlock carries the shipped Fireball and
/// Firebomb slots against Goblin-stat targets.</summary>
public class CombatSpellTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(20, 0, 1)]
    [InlineData(0, 20, 0)]
    public void AttackSurveyChoosesTheEarlierReadySpell(long fireballStamp, long firebombStamp, int expectedSlot)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        warlock.Level = 8;
        warlock.SpellStamps[0] = fireballStamp;
        warlock.SpellStamps[1] = firebombStamp;
        int selected = SpellRules.SurveyAttack(db, warlock, db.CreatureById(warlock.CreatureTypeId), 100, out CreatureSpellDef? spell);
        Assert.Equal(expectedSlot, selected);
        Assert.Equal(expectedSlot == 0 ? Dk2TerrainFixture.FireballSpellId : Dk2TerrainFixture.FirebombSpellId, spell!.CreatureSpellId);
    }
    [Fact]
    public void AttackSurveyKeepsTheFirstSlotWhenReadyTurnsTie()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        warlock.Level = 8;
        warlock.SpellStamps[0] = SpellRules.RechargeTicks(db.CreatureSpells[Dk2TerrainFixture.FirebombSpellId])
            - SpellRules.RechargeTicks(db.CreatureSpells[Dk2TerrainFixture.FireballSpellId]);
        warlock.SpellStamps[1] = 0;
        Assert.Equal(0, SpellRules.SurveyAttack(db, warlock, db.CreatureById(warlock.CreatureTypeId), 100, out _));
    }
    [Theory]
    [InlineData(6, 0)]
    [InlineData(7, 1)]
    public void AttackSurveyUsesThePossessedRechargeBeforeComparing(long fireballStamp, int expectedSlot)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var variables = new GlobalVariables();
        foreach (KeyValuePair<VariableTypeId, MiscVariable> entry in basis.Variables.Misc)
        {
            variables.Misc[entry.Key] = entry.Value;
        }

        variables.Misc[VariableTypeId.FirstPersonRechargeModifyPercentage] =
            new MiscVariable(VariableTypeId.FirstPersonRechargeModifyPercentage, 50, 0, 0);
        variables.CreatureStats.Add(new CreatureStatEntry((int)CreatureStatId.MeleeRecharge, 25, 9, true));
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, variables,
            creatureSpells: basis.CreatureSpells.Values);
        var warlock = new CreatureState { CreatureTypeId = Dk2TerrainFixture.WarlockCreatureId, Level = 8, Possessed = true };
        warlock.SpellStamps[0] = fireballStamp;
        warlock.SpellStamps[1] = 0;
        Assert.Equal(12, CombatRules.RechargeTicks(db, warlock, SpellRules.RechargeTicks(db.CreatureSpells[Dk2TerrainFixture.FireballSpellId])));
        Assert.Equal(18, CombatRules.RechargeTicks(db, warlock, SpellRules.RechargeTicks(db.CreatureSpells[Dk2TerrainFixture.FirebombSpellId])));
        Assert.Equal(expectedSlot, SpellRules.SurveyAttack(db, warlock, db.CreatureById(warlock.CreatureTypeId), 100, out _));
    }
    [Theory]
    [InlineData(2147483640)]
    [InlineData(-2147483640)]
    public void AttackSurveyComparesTheWrappingSigned32BitReadyTurn(long fireballStamp)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        warlock.Level = 8;
        warlock.SpellStamps[0] = fireballStamp;
        warlock.SpellStamps[1] = 0;
        Assert.Equal(0, SpellRules.SurveyAttack(db, warlock, db.CreatureById(warlock.CreatureTypeId), 100, out _, whileRecharging: true));
    }

    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(-1, false, false, false)]
    [InlineData(0, true, false, false)]
    [InlineData(0, false, true, false)]
    public void BattleUpdateRequiresCurrentEntryStampAndHostileMode(
        long stampOffset, bool allySpell, bool leaveBeforeUpdate, bool expected)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState creature = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        long tick = world.CurrentTick.Value;
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), creature, 199, tick + stampOffset));
        if (allySpell)
        {
            creature.AttackType = CombatRules.AttackMode.SpellAtAlly;
        }

        if (leaveBeforeUpdate)
        {
            Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, db), creature, 1, tick));
        }

        Assert.Empty(world.Messages.Entries);
        new GameSimulation(db, world, 1, [new CombatSystem()]).Tick();
        Assert.Equal(expected, world.Messages.Entries.Any(m => m.Kind == PlayerMessageKind.CombatStarted));
    }

    [Fact]
    public void TravelArrivalAloneDoesNotPostAndItsEntryStampSurvivesSnapshot()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState creature = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureStateMachine.BeginTravel(new StateHookContext(world, db), creature, 6, 199);
        Assert.True(CreatureStateMachine.Arrive(new StateHookContext(world, db), creature, world.CurrentTick.Value));
        Assert.Empty(world.Messages.Entries);
        var sim = new GameSimulation(db, world, 1, [new CombatSystem()]);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db, [new CombatSystem()]);
        Assert.Equal(creature.StateEnteredTick, restored.World.CreatureById(creature.Id)!.StateEnteredTick);
        sim.Tick(); restored.Tick();
        Assert.Single(world.Messages.Entries);
        Assert.Equal(sim.StateHash(), restored.StateHash());
    }

    [Fact]
    public void EnteringBattlePostsTheAttackersPositionWithoutRepeatingEveryTick()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        GameSimulation sim = Combat(db, world);
        sim.Tick();
        PlayerMessage message = Assert.Single(world.Messages.Entries, m => m.PlayerId == Keeper);
        Assert.Equal((PlayerMessageKind.CombatStarted, 5, 10), (message.Kind, message.Data1, message.Data2));
        sim.Tick();
        Assert.DoesNotContain(world.Messages.Entries, m => m.PlayerId == Keeper);
        Assert.Equal(CreatureActivity.Fighting, warlock.Activity);
    }

    [Fact]
    public void AWarlockThreeTilesFromAnEnemyEngagesWithItsFireball()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        GameSimulation sim = Combat(db, world);

        sim.Run(3);
        Assert.Equal(CreatureActivity.Fighting, warlock.Activity);
        Assert.Equal(goblin.Id, warlock.FightTargetId);
        Assert.Equal(CombatRules.AttackMode.SpellAtCreature, warlock.AttackType);
        Assert.Equal(0, warlock.AttackSpellSlot);
        Assert.Equal((16384 >> 12) * 16384, warlock.AttackRangeSquared);
        Assert.Contains(warlock.Id, goblin.EngagedRanged);
        Assert.DoesNotContain(warlock.Id, goblin.EngagedMelee);
    }

    // spFighting (0x0045F030) clears the body's blocker bit on entry and sets it on the attack path
    // (0x0045F667), so Separation does not push a fighter at its post; the fight's leave clears it
    // (0x0045AF8F). Level 5, turn 1844: Warlock 438 stepping back beside Warlock 437 was not pushed.
    [Fact]
    public void AFighterInReachBlocksSeparationUntilItsFightEnds()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        GameSimulation sim = Combat(db, world);

        bool blocked = false;
        for (int i = 0; i < 30 && !blocked; i++)
        {
            sim.Tick();
            blocked = warlock.Body.IsBlocker && !warlock.Body.IgnoreBlocker;
        }
        Assert.True(blocked);

        // The Combat leave hook alone (0x0045ADC0 through idle) clears both, with no further fight tick.
        warlock.Body.IgnoreBlocker = true;
        CombatRules.Disengage(new StateHookContext(world, db), warlock);
        Assert.False(warlock.Body.IsBlocker);
        Assert.False(warlock.Body.IgnoreBlocker);
    }

    [Fact]
    public void TheShotLeavesTwelveTicksAfterTheCastAndLandsThreeHundred()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        GameSimulation sim = Combat(db, world);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(40);
        SimEvent cast = sink.Events.First(e => e.Kind == "cast" && e.Detail.Contains("creature=" + warlock.Id) && e.Detail.Contains("slot=0"));
        SimEvent fired = sink.Events.First(e => e.Kind == "shot_fired" && e.Detail.Contains("creature=" + warlock.Id));
        // The wind-up is 11345/4096 s = 11 ticks; the shot leaves on the first tick past it.
        Assert.Equal(cast.Tick.Value + 12, fired.Tick.Value);
        // A Support re-acquires every tick and casts again when the recharge allows: the stamp is the latest cast's.
        Assert.True(warlock.SpellStamps[0] >= cast.Tick.Value);

        SimEvent hit = sink.Events.First(e => e.Kind == "shot_hit" && e.Detail.Contains("target=" + goblin.Id));
        Assert.Contains("damage=300", hit.Detail);
        Assert.Contains("landed=-300", hit.Detail);
        // A Fireball covers 3686 units a tick: the three tiles take four ticks.
        Assert.InRange(hit.Tick.Value - fired.Tick.Value, 1, 5);
        // The first shot is spent on the hit; a later recast may still be in flight.
        string shotId = fired.Detail.Split("shot=")[1].Split(' ')[0];
        Assert.Contains(sink.Events, e => e.Kind == "shot_died" && e.Detail.Contains("shot=" + shotId + " "));
    }

    [Fact]
    public void ARecastWaitsForTheRecharge_TwentyTicksStrictlyPast()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        // A frozen target stands and cannot close to melee, which would turn the struck Warlock to its fists.
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        goblin.FrozenTicks = 1000;
        StatePlacement.As(goblin, CreatureActivity.Frozen);
        GameSimulation sim = Combat(db, world);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(80);
        long[] casts = [.. sink.Events.Where(e => e.Kind == "cast" && e.Detail.Contains("creature=" + warlock.Id)).Select(e => e.Tick.Value)];
        Assert.True(casts.Length >= 2, "expected at least two casts: " + string.Join(",", casts));
        // stamp + 20 < now: the second cast is at least 21 ticks after the first.
        Assert.True(casts[1] - casts[0] >= 21, $"casts at {casts[0]} and {casts[1]}");
    }

    [Fact]
    public void AWarlockWhoseFireballIsRechargingKeepsTheSpellAndStandsOff_InsteadOfClosingToMelee()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        goblin.FrozenTicks = 1000;
        StatePlacement.As(goblin, CreatureActivity.Frozen);
        // Fireball cast this very tick: 25 ticks of recharge ahead, and nothing else to throw.
        warlock.SpellStamps[0] = world.CurrentTick.Value;
        GameSimulation sim = Combat(db, world);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(3);
        // 0x0045CB00's survey waives 0x0048C800 for a Support with an escape tile: the engagement is the spell's.
        Assert.Equal(CombatRules.AttackMode.SpellAtCreature, warlock.AttackType);
        Assert.Equal(0, warlock.AttackSpellSlot);
        Assert.Contains(warlock.Id, goblin.EngagedRanged);
        Assert.DoesNotContain(warlock.Id, goblin.EngagedMelee);

        sim.Run(30);
        // It stood three tiles off until the recharge, then cast; it never walked in or swung.
        Assert.Equal(new TilePos(5, 10), warlock.Tile);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "swing" && e.Detail.Contains("creature=" + warlock.Id + " "));
        Assert.Contains(sink.Events, e => e.Kind == "cast" && e.Detail.Contains("creature=" + warlock.Id + " "));
    }

    [Fact]
    public void ALevelEightWarlockThrowsTheFirebomb_WhoseExplosionInheritsAZeroRadius()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        warlock.Level = 8;
        // Keep the Firebomb first in readiness; this test checks its impact, not the survey.
        warlock.SpellStamps[0] = 20;
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 8, 10);
        CreatureState bystander = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 9, 10);
        GameSimulation sim = Combat(db, world);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(3);
        Assert.Equal(CombatRules.AttackMode.SpellAtCreature, warlock.AttackType);
        Assert.Equal(1, warlock.AttackSpellSlot);

        sim.Run(40);
        SimEvent hit = sink.Events.First(e => e.Kind == "shot_hit" && e.Detail.Contains("caster=" + warlock.Id));
        Assert.Contains("damage=600", hit.Detail);
        // The explosion chained on the hit carries the Firebomb spell's data words: 600 and 0 —
        // a zero-tile area that hurts nobody (shots.md §7, CONFIRMED from the binary and the owner).
        SimEvent chained = sink.Events.First(e => e.Kind == "shot_chained" && e.Detail.Contains("type=" + Dk2TerrainFixture.FirebombExplosionShotId));
        Assert.Contains("data1=600 data2=0", chained.Detail);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "shot_area_hit");
        Assert.True(goblin.Health < 1500 || bystander.Health < 1500, "a Goblin took the Firebomb on the nose");
    }

    [Fact]
    public void AFireballStopsAtAWallAndDies()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        // From the third tile westward: the border tile is impenetrable rock.
        ShotState shot = ShotRules.Spawn(world, fireball, Keeper, CreatureState.CentreOf(3), CreatureState.CentreOf(10), 300, 0,
            0, FightTargetKind.None, 0, 0, -1, CreatureState.CentreOf(0), CreatureState.CentreOf(10));
        ShotRules.Launch(shot, fireball, CreatureState.CentreOf(0), CreatureState.CentreOf(10));
        Assert.Equal(-3686, shot.VelX);
        Assert.Equal(0, shot.VelY);
        GameSimulation sim = Combat(db, world);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Run(6);
        Assert.Contains(sink.Events, e => e.Kind == "shot_stopped" && e.Detail.Contains("shot=" + shot.Id));
        Assert.Contains(sink.Events, e => e.Kind == "shot_died" && e.Detail.Contains("shot=" + shot.Id));
        Assert.Empty(world.Shots);
    }

    [Fact]
    public void AShotNeverHitsItsCaster_AndOnlyHitsEnemies()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureState friend = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Keeper, 6, 10);
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        ShotState shot = ShotRules.Spawn(world, fireball, Keeper, warlock.PosX, warlock.PosY, 300, 0,
            warlock.Id, FightTargetKind.None, 0, 0, -1, CreatureState.CentreOf(9), CreatureState.CentreOf(10));

        Assert.Null(ShotRules.FindHit(world, db, shot, fireball));
        shot.PosX = friend.PosX;
        Assert.Null(ShotRules.FindHit(world, db, shot, fireball));
        CreatureState enemy = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 6, 10);
        Assert.Same(enemy, ShotRules.FindHit(world, db, shot, fireball));
    }

    /// <summary>Q1005: neither predicate takes a thing off the map (<c>0x004B580C</c>, <c>0x004B58E9</c>). A creature in the hand keeps
    /// the point it was lifted from; a casualty in an Imp's grip stays on the map (Q924).</summary>
    [Theory]
    [InlineData(Rival, false)]
    [InlineData(Keeper, true)]
    public void AShotFliesThroughWhereAHeldCreatureWasLifted(byte owner, bool friends)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 5, 10);
        CreatureState lifted = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, owner, 6, 10);
        ShotDef definition = db.Shots[Dk2TerrainFixture.FireballShotId];
        if (friends)
        {
            definition = definition with { CollideType = 1 };
        }

        ShotState shot = ShotRules.Spawn(world, definition, Keeper, lifted.PosX, lifted.PosY, 300, 0,
            warlock.Id, FightTargetKind.None, 0, 0, -1, CreatureState.CentreOf(9), CreatureState.CentreOf(10));
        Assert.Same(lifted, ShotRules.FindHit(world, db, shot, definition));

        world.Tile(6, 10).OwnerPlayerId = owner;
        var hand = new GameSimulation(db, world, 1, [new HandSystem()]);
        hand.Tick(InputFrame.Of(new PickUpCreatureCommand(owner, lifted.Id)));
        hand.Run(2);
        Assert.True(lifted.InHand);
        Assert.Null(ShotRules.FindHit(world, db, shot, definition));

        lifted.InHand = false;
        lifted.CarriedByCreatureId = warlock.Id;
        Assert.Same(lifted, ShotRules.FindHit(world, db, shot, definition));
    }

    // 0x00451570 walks only the tiles within the shot's Radius of it, row by row, and takes the first
    // overlap. Level 5, turn 1841: a Fireball half a move on overlaps Thief 434 (x 19.97 tiles) by the
    // box, but its window starts at tile 20, and it flies on as the capture shows.
    [Fact]
    public void AShotFindsOnlyCreaturesOnTheTilesItsRadiusCovers_TheFirstInTileOrder()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        CreatureState edge = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 6, 10);
        edge.PosX = (7 << 12) - 10;
        ShotState shot = ShotRules.Spawn(world, fireball, Keeper, (7 << 12) + fireball.Radius, edge.PosY, 300, 0,
            0, FightTargetKind.None, 0, 0, -1, CreatureState.CentreOf(12), edge.PosY);
        Assert.True(ShotRules.Overlaps(shot, fireball, edge, db.CreatureById(edge.CreatureTypeId)));
        Assert.Null(ShotRules.FindHit(world, db, shot, fireball));
        shot.PosX--;
        Assert.Same(edge, ShotRules.FindHit(world, db, shot, fireball));

        // Both overlap; the one a row up comes first in the walk although it is further.
        CreatureState below = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 7, 10);
        below.PosX = shot.PosX;
        CreatureState above = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 7, 9);
        above.PosX = shot.PosX;
        above.PosY = (10 << 12) - 10;
        shot.PosY = (10 << 12) + 100;
        below.PosY = shot.PosY + 50;
        Assert.Same(above, ShotRules.FindHit(world, db, shot, fireball));
    }

    // 0x00451669: when caster and target are one, the walk looks at that creature only.
    // 0x004AC330: collide type 3 walks for enemies first and for friends only if that found nothing.
    [Fact]
    public void ASelfCastFindsOnlyItsCaster_AndBothTakesAnyEnemyBeforeAnEarlierFriend()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        CreatureState friend = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Keeper, 7, 9);
        CreatureState caster = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Keeper, 7, 10);
        // The friend is a row up (first in the walk) and as near as the caster or enemy.
        int y = (10 << 12) + 50;
        friend.PosY = y - 100;
        caster.PosY = y + 154;
        ShotDef both = fireball with { CollideType = ShotRules.CollideBoth };
        ShotState self = ShotRules.Spawn(world, both, Keeper, caster.PosX, y, 300, 0,
            caster.Id, FightTargetKind.Creature, caster.Id, 0, -1, caster.PosX, caster.PosY);
        Assert.Same(caster, ShotRules.FindHit(world, db, self, both));

        ShotState shot = ShotRules.Spawn(world, both, Keeper, caster.PosX, y, 300, 0,
            caster.Id, FightTargetKind.None, 0, 0, -1, caster.PosX, caster.PosY);
        CreatureState enemy = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 7, 10);
        enemy.PosY = y + 100;
        Assert.Same(enemy, ShotRules.FindHit(world, db, shot, both));
        world.RemoveCreature(enemy.Id);
        Assert.Same(friend, ShotRules.FindHit(world, db, shot, both));
    }

    // 0x004ABD60: the test is repeated half a move on; a thing there cuts the velocity to that half for
    // good and the shot strikes at the start of its next update. The hit then heads the creature by the
    // shot's angle distance from half a turn (0x004AC05B). Level 5, turns 1719 and 1720: two Fireballs
    // halve their velocity beside the Wizard, and the one that strikes leaves it heading 893.
    [Fact]
    public void AShotStopsHalfAMoveShortOfAThingAndStrikesNextTurn_AsTheCapturedFireballsDo()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        CreatureState enemy = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, 12, 10);
        enemy.Heading = 77;
        int health = enemy.Health;
        ShotState shot = ShotRules.Spawn(world, fireball, Keeper, CreatureState.CentreOf(5), enemy.PosY, 300, 7,
            3, FightTargetKind.Creature, enemy.Id, 0, -1, enemy.PosX, enemy.PosY);
        ShotRules.Launch(shot, fireball, enemy.PosX, enemy.PosY);
        int velocity = shot.VelX;
        shot.VelZ = 40;
        int height = shot.VelZ;
        shot.PosX = enemy.PosX - (velocity / 2);
        Assert.Null(ShotRules.FindHit(world, db, shot, fireball));
        GameSimulation sim = Combat(db, world);

        sim.Tick();
        Assert.Equal((velocity / 2, enemy.PosX - (velocity / 2) + (velocity / 2), health, 77),
            (shot.VelX, shot.PosX, enemy.Health, enemy.Heading));
        Assert.Equal(height / 2, shot.VelZ);

        sim.Tick();
        Assert.True(enemy.Health < health);
        Assert.Equal(DK2.Simulation.Steering.Bearing.Distance(shot.Heading, 0x400), enemy.Heading);
        Assert.Equal(512, enemy.Heading);
    }

    [Fact]
    public void AShotInFlightSurvivesASnapshot()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ShotDef fireball = db.Shots[Dk2TerrainFixture.FireballShotId];
        ShotState shot = ShotRules.Spawn(world, fireball, Keeper, CreatureState.CentreOf(5), CreatureState.CentreOf(10), 300, 7,
            3, FightTargetKind.Creature, 9, 0, -1, CreatureState.CentreOf(8), CreatureState.CentreOf(10));
        ShotRules.Launch(shot, fireball, CreatureState.CentreOf(8), CreatureState.CentreOf(10));
        GameSimulation original = Combat(db, world);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db, [new CombatSystem(), new ShotSystem()]);
        Assert.Equal(original.StateHash(), restored.StateHash());
        ShotState copy = Assert.Single(restored.World.Shots);
        Assert.Equal((shot.Id, shot.VelX, shot.VelY, shot.Data1, shot.Data2, shot.CasterId, shot.TargetId, shot.TargetX),
            (copy.Id, copy.VelX, copy.VelY, copy.Data1, copy.Data2, copy.CasterId, copy.TargetId, copy.TargetX));
    }

    // ------------------------------------------------------------------ helpers

    private static (GameDatabase, WorldState) OpenWorld()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(new TilePos(x, y));
                if (tile.TerrainId == Dk2TerrainFixture.Rock || tile.TerrainId == Dk2TerrainFixture.Gold
                    || tile.TerrainId == Dk2TerrainFixture.Gems)
                {
                    tile.TerrainId = Dk2TerrainFixture.DirtPath;
                }
            }
        }
        return (db, world);
    }

    private static CreatureState Spawn(GameDatabase db, WorldState world, byte type, byte owner, int x, int y)
    {
        return world.SpawnArrived(db, type, owner, new TilePos(x, y));
    }

    private static GameSimulation Combat(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, 1, [new CombatSystem(), new PreviousPositionStep(), new CreatureMovementSystem(), new ShotSystem()]);
    }
}
