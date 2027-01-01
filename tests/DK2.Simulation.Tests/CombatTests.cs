// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The fight itself — docs/research/combat-fight-state.md, ADR-0164: the two cadence gates,
/// the wind-up and the blow, the approach, retaliation, the four arms' scores and the heart as a
/// target. Creatures are placed touching where the swing is the subject, because a melee reach
/// is well under a tile.</summary>
public class CombatTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;

    [Fact]
    public void ASwingBeginsWhenTheRechargeAllows_AndLandsAfterTheWindUp()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        CreatureDef demonDef = db.CreatureById(demon.CreatureTypeId);
        int recharge = CombatRules.TicksOf(demonDef.MeleeRecharge);
        int delay = CombatRules.TicksOf(demonDef.MeleeHitDelay);
        Assert.Equal(14, recharge);
        Assert.Equal(5, delay);
        int expected = MeleeDamageRules.Blow(db, demonDef, 1, MeleeDamageRules.Stance.None,
            Bearing.Of(demon.PosX - goblin.PosX, demon.PosY - goblin.PosY), 0, 0);
        Assert.True(expected < 0);

        // Gate B (0x0048C9B0): a zero stamp swings at once, and the next swing waits the recharge
        // over the work rate — 14 ticks × 4096 / 0xCCC = 17 — strictly past the stamp.
        Assert.Equal(17, CombatRules.Scaled(recharge, demon, demonDef));
        GameSimulation sim = Combat(db, world);
        RunUntilSwing(sim, demon);
        long first = demon.TimeLastUsedMelee; // the tick the swing began; the world's counter is one past it
        Assert.InRange(first, 0, 3);
        Assert.Equal(1500, goblin.Health);

        sim.Run(delay - 1);
        Assert.Equal(1500, goblin.Health);
        sim.Run(1);
        Assert.False(demon.SwingInProgress);
        Assert.Equal(1500 + expected, goblin.Health);

        // Ticks up to first + 17 pass without a swing (1 + 17 < 18 is false); tick first + 18 swings.
        sim.Run((int)(first + 18 - sim.World.CurrentTick.Value));
        Assert.False(demon.SwingInProgress);
        sim.Run(1);
        Assert.True(demon.SwingInProgress);
        Assert.Equal(first + 18, demon.TimeLastUsedMelee);
    }

    /// <summary>Runs one tick at a time until the creature's swing begins, at most twenty ticks.</summary>
    private static long RunUntilSwing(GameSimulation sim, CreatureState creature)
    {
        for (int i = 0; i < 20 && !creature.SwingInProgress; i++)
        {
            sim.Run(1);
        }

        Assert.True(creature.SwingInProgress, "no swing within twenty ticks");
        return sim.World.CurrentTick.Value;
    }

    [Fact]
    public void TheBlowLandsOnTheTargetTheSwingWasStartedAt()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        GameSimulation sim = Combat(db, world);
        RunUntilSwing(sim, demon);

        // The target steps out of reach during the wind-up; DK2 checks liveness at the blow, not range.
        goblin.PosX += 3 * Fp32.One;
        sim.Run(5);

        Assert.True(goblin.Health < 1500);
    }

    [Fact]
    public void TheKillerFightsInOneNinetyNine_CelebratesInTwoSixty_AndGoesIdle()
    {
        // ADR-0208: 199 from idle, 260 on the victory arm, then state 1, which hands over to 89
        // (ADR-0574); with nothing to do, 89 parks it in 3 (ADR-0228).
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon).DieInstantly = true;
        // With the systems that hand back a state id their creature has left beside it.
        var sim = new GameSimulation(db, world, 1,
            [new CreatureJobSystem(), new CreatureSleepSystem(), new CombatSystem(), new CreatureHealthSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        Assert.Equal([199, 260, CreatureStateMachine.Idle, CreatureJobSystem.IdleChooserState, CreatureJobSystem.DoingNothingState],
            StateTrace.States(sim, demon, 120).Take(5));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "state_refused");
    }

    [Fact]
    public void ThreeBlowsKillAGoblin_AndTheKillerCelebratesThenLetsGo()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        goblin.DieInstantly = true; // only an outright death gives the victory (Q511)
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new CreatureHealthSystem()]);

        for (int i = 0; i < 60 && !CreatureDeathRules.IsDown(goblin); i++)
        {
            sim.Run(1);
        }

        Assert.True(CreatureDeathRules.IsDown(goblin), $"health {goblin.Health}");

        // The death unlink, then the victory arm (combat-approach-and-victory.md §5): a pause, then idle.
        sim.Run(1);
        Assert.Equal(CreatureActivity.Celebrating, demon.Activity);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        sim.Run(VictoryRules.PauseTicks(db, demon));
        Assert.Equal(CreatureActivity.Idle, demon.Activity);
    }

    /// <summary>Q511: a victim that collapses gives no victory. Step 5 finds it not attackable
    /// (<c>0x0045F2DB</c>) and the attacker lets it go with no nibble; only an outright death sets
    /// it (<c>0x0045E4A0</c>), which ours reads as a death with no dying state (STRONGLY INFERRED).
    /// Ours celebrated over a Goblin that had only collapsed.</summary>
    [Fact]
    public void AVictimThatCollapsesGivesNoVictory()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new CreatureHealthSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        for (int i = 0; i < 60 && !CreatureDeathRules.IsDown(goblin); i++)
        {
            sim.Run(1);
        }

        sim.Run(8);

        Assert.Contains(sink.Events, e => e.Kind == "target_down" && e.Detail.Contains("victim=" + goblin.Id));
        Assert.DoesNotContain(sink.Events, e => e.Kind is "target_died" or "celebrates");
        Assert.NotEqual(CombatRules.AttackMode.Victorious, demon.AttackType);
    }

    // Q1654: the death bookkeeping (0x0048833E -> 0x00487C00 -> 0x0045E4A0) walks the victim's
    // attacker slots at the removal and marks each attacker whose target word names it, so the
    // attacker of a creature that leaves no body still takes the victory arm. Ours removed the
    // victim first and let the attacker drop the stale target with no nibble.
    [Fact]
    public void ARegisteredAttackerOfABodilessVictimCelebratesWhenNoReplacementExists()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState imp = Touching(db, world, Dk2TerrainFixture.ImpCreatureId, Rival, demon);
        SeedFight(db, demon, imp);

        // Registered and targeting before the shot: the nibble is owed to this one attacker.
        Assert.Equal(imp.Id, demon.FightTargetId);
        Assert.Contains(demon.Id, imp.EngagedMelee);

        // The Sentry's cannon ball: a contact-damage hit, the fixture's own 250 word.
        ShotDef shotDef = db.Shots[Dk2TerrainFixture.CannonBallShotId];
        Assert.Equal(ShotRules.ContactDamageType, shotDef.DamageType);
        ShotState shot = world.SpawnShot(Dk2TerrainFixture.CannonBallShotId, Keeper, imp.PosX, imp.PosY);
        shot.Data1 = 250;
        var sim = new GameSimulation(db, world, 1,
            [new CombatSystem(), new ShotHitProbe(shot, shotDef, imp), new CollapseSystem(), new CreatureHealthSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Tick(InputFrame.Empty);

        Assert.Contains(sink.Events, e => e.Kind == "shot_hit" && e.Detail.Contains("target=" + imp.Id));
        Assert.True(imp.Health <= 0, $"imp health {imp.Health}");
        Assert.Null(world.CreatureById(imp.Id)); // the Imp leaves no body and is removed
        Assert.Equal(CombatRules.AttackMode.Victorious, demon.AttackType);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        Assert.Equal(FightTargetKind.None, demon.FightTargetKind);

        // The later fight step seeks a replacement first and finds none: the victory arm.
        sim.Run(1);
        Assert.Equal(CreatureActivity.Celebrating, demon.Activity);
        Assert.Contains(sink.Events, e => e.Kind == "celebrates" && e.Detail.Contains("creature=" + demon.Id));
        sim.Run(VictoryRules.PauseTicks(db, demon));
        Assert.Equal(CreatureActivity.Idle, demon.Activity);
    }

    // Q1654: the per-attacker step (0x0045E4A0) marks only an engagement whose target word names
    // the victim; a nearby creature with no engagement gets nothing.
    [Fact]
    public void ANearbyAllyWithoutAnEngagementGetsNoVictoryWhenTheBodilessVictimDies()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState imp = Spawn(db, world, Dk2TerrainFixture.ImpCreatureId, Rival, 5, 5);
        CreatureState ally = Touching(db, world, Dk2TerrainFixture.BileDemonCreatureId, Rival, imp);
        ShotDef shotDef = db.Shots[Dk2TerrainFixture.CannonBallShotId];
        ShotState shot = world.SpawnShot(Dk2TerrainFixture.CannonBallShotId, Keeper, imp.PosX, imp.PosY);
        shot.Data1 = 250;
        var sim = new GameSimulation(db, world, 1,
            [new ShotHitProbe(shot, shotDef, imp), new CollapseSystem(), new CreatureHealthSystem()]);

        sim.Tick(InputFrame.Empty);

        Assert.Null(world.CreatureById(imp.Id));
        Assert.NotEqual(CombatRules.AttackMode.Victorious, ally.AttackType);
        Assert.Equal(CombatRules.NoTarget, ally.FightTargetId);
        Assert.Equal(FightTargetKind.None, ally.FightTargetKind);
    }

    // Q1654: a registered attacker whose target word names someone else keeps its target and gets
    // no nibble when the other victim is removed.
    [Fact]
    public void ARegisteredAttackerTargetingAnotherVictimKeepsItsTargetWhenTheBodilessVictimDies()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState imp = Spawn(db, world, Dk2TerrainFixture.ImpCreatureId, Rival, 5, 5);
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Keeper, 8, 8);
        CreatureState demon = Touching(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, goblin);
        SeedFight(db, demon, goblin);
        Assert.True(CombatRules.Register(imp, demon.Id, ranged: false));
        ShotDef shotDef = db.Shots[Dk2TerrainFixture.CannonBallShotId];
        ShotState shot = world.SpawnShot(Dk2TerrainFixture.CannonBallShotId, Keeper, imp.PosX, imp.PosY);
        shot.Data1 = 250;
        var sim = new GameSimulation(db, world, 1,
            [new CombatSystem(), new ShotHitProbe(shot, shotDef, imp), new CollapseSystem(), new CreatureHealthSystem()]);

        sim.Tick(InputFrame.Empty);

        Assert.Null(world.CreatureById(imp.Id));
        Assert.Equal(goblin.Id, demon.FightTargetId);
        Assert.Equal(CombatRules.AttackMode.MeleeAtCreature, demon.AttackType);
        Assert.Equal(CreatureActivity.Fighting, demon.Activity);
    }

    // Q1654: with a replacement enemy in reach the marked attacker seeks it on its next step; the
    // victim search comes before the victory arm, so nothing is celebrated (0x0045F1C1).
    [Fact]
    public void ARegisteredAttackerSeeksAReplacementVictimWithoutCelebrating()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState imp = Spawn(db, world, Dk2TerrainFixture.ImpCreatureId, Rival, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, imp);
        CreatureState demon = Touching(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, imp);
        SeedFight(db, demon, imp);
        ShotDef shotDef = db.Shots[Dk2TerrainFixture.CannonBallShotId];
        ShotState shot = world.SpawnShot(Dk2TerrainFixture.CannonBallShotId, Keeper, imp.PosX, imp.PosY);
        shot.Data1 = 250;
        var sim = new GameSimulation(db, world, 1,
            [new CombatSystem(), new ShotHitProbe(shot, shotDef, imp), new CollapseSystem(), new CreatureHealthSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Tick(InputFrame.Empty);

        Assert.Null(world.CreatureById(imp.Id));
        Assert.Equal(CombatRules.AttackMode.Victorious, demon.AttackType);
        sim.Run(1);
        Assert.Equal(goblin.Id, demon.FightTargetId);
        Assert.NotEqual(CreatureActivity.Celebrating, demon.Activity);
        Assert.DoesNotContain(sink.Events, e => e.Kind == "celebrates" && e.Detail.Contains("creature=" + demon.Id));
    }

    // Level 5 seed 1, turn 1721: the Wizard collapsed on 1720; the Warlock whose cast had ended is idle
    // on 1721, the three still casting clear the target on 1721 and are idle on 1722 (step 5, then 7).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFighterWithNoActionLeavesACollapsedTargetAtOnce_ABusyOneTheTurnAfter_ConfirmedInCapture(bool busy)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        // The victim lies stunned (the Wizard was getting up): out of Combat, so its collapse releases nobody.
        var sim = new GameSimulation(db, world, 1, [new CombatSystem()]);
        new GameSimulation(db, world, sim.Rng, [new Lambda(context =>
            CreatureStateMachine.TrySetState(context.Hooks, goblin, DropLandingRules.StunnedState, context.Tick.Value))]).Tick();
        for (int i = 0; i < 20 && demon.FightTargetId != goblin.Id; i++)
        {
            sim.Run(1);
        }

        Assert.Equal((goblin.Id, DropLandingRules.StunnedState), (demon.FightTargetId, goblin.Dk2StateId));
        goblin.Health = 0;
        goblin.CollapseDue = true;
        new GameSimulation(db, world, sim.Rng, [new CollapseSystem()]).Tick();
        Assert.True(CreatureDeathRules.IsDown(goblin));
        Assert.Equal(goblin.Id, demon.FightTargetId);

        // Held busy by a counted action for this turn, or free of every action.
        demon.SwingInProgress = false;
        demon.SwingTargetKind = FightTargetKind.None;
        demon.ActionUntilTick = busy ? sim.CurrentTick.Value + 1 : 0;
        sim.Run(1);

        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        Assert.Equal(busy, demon.Activity == CreatureActivity.Fighting);
        sim.Run(1);
        Assert.NotEqual(CreatureActivity.Fighting, demon.Activity);
    }

    // 0x0045F30B clears an invalid target without stopping the body, and 0x0045F632 returns for a
    // running action before any victim is sought: the second enemy is taken the turn after.
    [Fact]
    public void ABusyFighterWhoseTargetIsTakenAwaySeeksOnlyWhenItsActionEnds()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState goblin = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        var sim = new GameSimulation(db, world, 1, [new CombatSystem()]);
        // Both enemies lie stunned: out of Combat, so neither starts a fight nor releases its attacker.
        new GameSimulation(db, world, sim.Rng, [new Lambda(context =>
            CreatureStateMachine.TrySetState(context.Hooks, goblin, DropLandingRules.StunnedState, context.Tick.Value))]).Tick();
        for (int i = 0; i < 20 && demon.FightTargetId != goblin.Id; i++)
        {
            sim.Run(1);
        }

        Assert.Equal(goblin.Id, demon.FightTargetId);
        CreatureState other = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        new GameSimulation(db, world, sim.Rng, [new Lambda(context =>
            CreatureStateMachine.TrySetState(context.Hooks, other, DropLandingRules.StunnedState, context.Tick.Value))]).Tick();

        goblin.InHand = true;
        demon.SwingInProgress = false;
        demon.SwingTargetKind = FightTargetKind.None;
        demon.ActionUntilTick = sim.CurrentTick.Value + 1;
        demon.FightProcessCounter = 0;   // the update's own scan is not due in these two turns
        CombatRules.AttackMode attack = demon.AttackType;
        int reach = demon.AttackRangeSquared;
        demon.Body.Vel = new DK2.Simulation.Steering.Fixed16Vector(123, 0);
        sim.Run(1);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        Assert.Equal(CreatureActivity.Fighting, demon.Activity);
        // The clear writes the target alone: nibble, reach and body are as they were.
        Assert.Equal((attack, reach, 123), (demon.AttackType, demon.AttackRangeSquared, demon.Body.Vel.X));

        sim.Run(1);
        Assert.Equal(other.Id, demon.FightTargetId);
    }

    private sealed class Lambda : ISimulationSystem
    {
        private readonly Action<SimulationContext> _body;

        public Lambda(Action<SimulationContext> body)
        {
            _body = body;
        }

        public string Name
        {
            get
            {
                return "test step";
            }
        }

        public void Execute(SimulationContext context)
        {
            _body(context);
        }
    }

    [Fact]
    public void AFighterWalksIntoReachBeforeItSwings()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        CreatureState knight = Spawn(db, world, Dk2TerrainFixture.KnightCreatureId, Rival, 8, 5);
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new CreatureMovementSystem()]);

        sim.Run(2);
        Assert.Equal(CreatureActivity.Fighting, demon.Activity);
        Assert.True(demon.IsRouted, "the approach requests a route toward the target");

        sim.Run(200);
        Assert.True(knight.Health < 1500 || demon.Health < 6000, "somebody has landed a blow");
    }

    [Fact]
    public void ACreatureAlreadyFightingTurnsOnItsAttacker_OnlyWhenItsOwnTargetIsCrowded()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        // The Rival's Knight and Warlock both fight the Keeper's Goblin; the Keeper's Bile Demon
        // takes the Knight. When the demon's swing begins, the Knight's target is double-teamed.
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Keeper, 5, 5);
        CreatureState knight = Touching(db, world, Dk2TerrainFixture.KnightCreatureId, Rival, goblin);
        CreatureState warlock = Touching(db, world, Dk2TerrainFixture.WarlockCreatureId, Rival, goblin, dy: 1);
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        demon.PosX = knight.PosX + 1500;
        demon.PosY = knight.PosY;
        // Both strikers already face their targets, the demon the Knight (-x) and the Goblin the Warlock
        // (+y), so each swings in this update: they turn 170 and 512 a tick (ADR-0602).
        demon.Heading = 0x600;
        goblin.Heading = 0x400;
        GameSimulation sim = Combat(db, world);

        SeedFight(db, knight, goblin);
        SeedFight(db, warlock, goblin);
        // The demon engages the Knight and, in reach, begins its swing in the same update (its fight
        // state runs after the scan, ADR-0555); the swing is what turns the Knight.
        sim.Run(1);
        Assert.Equal(goblin.Id, warlock.FightTargetId);
        Assert.Equal(knight.Id, demon.FightTargetId);
        Assert.True(demon.SwingInProgress);
        Assert.Equal(demon.Id, knight.FightTargetId);
        Assert.Contains(knight.Id, demon.EngagedMelee);
        Assert.DoesNotContain(knight.Id, goblin.EngagedMelee);
    }

    [Fact]
    public void ACreatureFightingAloneKeepsItsTargetWhenStruck()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState goblin = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Keeper, 5, 5);
        CreatureState knight = Touching(db, world, Dk2TerrainFixture.KnightCreatureId, Rival, goblin);
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        demon.PosX = knight.PosX + 1500;
        demon.PosY = knight.PosY;
        GameSimulation sim = Combat(db, world);

        SeedFight(db, knight, goblin);
        RunUntilSwing(sim, demon);
        Assert.Equal(goblin.Id, knight.FightTargetId);
    }

    /// <summary><c>0x0045AA20</c>'s walk toward the attacker runs only when the attacker is a trap
    /// (<c>0x0045AD68</c> compares its class with 3): struck by a creature, one not fighting stays put.</summary>
    [Fact]
    public void ACreatureNotFightingDoesNotWalkTowardACreatureThatStrikesIt()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        // Touching across a tile boundary, so a walk toward the attacker would be a route and not a standstill.
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        demon.PosX = CreatureState.CentreOf(5) + 1800;
        CreatureState bystander = Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.Neutral, demon);
        GameSimulation sim = Combat(db, world);

        RunUntilSwing(sim, demon);
        Assert.False(bystander.IsRouted && bystander.Destination == demon.Tile);
    }

    [Fact]
    public void ABlitzerDivesAtTheBackline_AndAFlankerJoinsTheMelee()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState blitzer = Spawn(db, world, Dk2TerrainFixture.GoblinCreatureId, Keeper, 5, 5);
        CreatureState frontliner = Spawn(db, world, Dk2TerrainFixture.KnightCreatureId, Rival, 7, 5);
        CreatureState warlock = Spawn(db, world, Dk2TerrainFixture.WarlockCreatureId, Rival, 5, 8);
        foreach (CreatureState candidate in new[] { frontliner, warlock })
        {
            candidate.LastFightScanTileIndex = candidate.Tile.Y * world.Width + candidate.Tile.X;
            candidate.FightProcessCounter = 0;
        }

        CreatureState nearer = Spawn(db, world, Dk2TerrainFixture.KnightCreatureId, Rival, 10, 3);
        CreatureState skeleton = Spawn(db, world, Dk2TerrainFixture.SkeletonCreatureId, Keeper, 10, 5);
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 12, 5);
        // Newest first: Knight and Demon engage each other before the Flanker scans;
        // the nearer Knight has not updated yet, so its empty melee count loses.
        CreatureState engaged = Touching(db, world, Dk2TerrainFixture.KnightCreatureId, Rival, demon);

        Combat(db, world).Run(1);

        Assert.Equal(warlock.Id, blitzer.FightTargetId);
        Assert.Equal(engaged.Id, demon.FightTargetId);
        Assert.True(CombatRules.DistanceSquared(skeleton.PosX, skeleton.PosY, nearer.PosX, nearer.PosY)
            < CombatRules.DistanceSquared(skeleton.PosX, skeleton.PosY, engaged.PosX, engaged.PosY));
        Assert.Equal(engaged.Id, skeleton.FightTargetId);
    }

    [Fact]
    public void AnEnemyHeartInSightIsAttacked_AndDamageHeartIsCalled()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        RoomDef heart = db.Room(RoomTypeId.DungeonHeart);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), heart, Rival);
            }
        }

        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 9, 5);
        int before = world.Player(Rival).HeartHealth;
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new CreatureMovementSystem()]);

        sim.Run(1);
        Assert.Equal(FightTargetKind.Heart, demon.FightTargetKind);
        Assert.Equal(Rival, demon.FightTargetPlayerId);
        Assert.Equal((6 * world.Width) + 11, demon.FightTargetTileIndex);
        Assert.Equal(((6 * world.Width + 11) * 3) + 1, demon.FightTargetId);
        Assert.True(FightRules.TargetPosition(world, db, demon, out int targetX, out int targetY, out _));
        Assert.Equal((11 << 12) + 0x667, targetX);
        Assert.Equal((6 << 12) + 0x19A, targetY);
        Assert.Equal(CombatRules.AttackMode.MeleeAtThing, demon.AttackType);
        // The pillar is an object, class 2, and takes the commit's default half tile (0x0045E098), not a trap's quarter.
        int reach = db.CreatureById(demon.CreatureTypeId).MeleeRange.Raw + 0x800;
        Assert.Equal((reach * reach) >> 12, demon.AttackRangeSquared);

        for (int tick = 0; tick < 120; tick++)
        {
            sim.Tick();
            long dx = demon.PosX - CreatureState.CentreOf(12);
            long dy = demon.PosY - CreatureState.CentreOf(5);
            Assert.True(dx * dx + dy * dy >= (Fp32.One / 2L) * (Fp32.One / 2L));
        }
        Assert.True(world.Player(Rival).HeartHealth < before, $"heart {world.Player(Rival).HeartHealth}");
    }

    [Fact]
    public void EquidistantHeartPillarsAreScannedNewestFirst()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        RoomDef heart = db.Room(RoomTypeId.DungeonHeart);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), heart, Rival);
            }
        }

        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 12, 7);
        new GameSimulation(db, world, 1, [new CombatSystem()]).Tick();
        Assert.Equal(FightTargetKind.Heart, demon.FightTargetKind);
        Assert.Equal((6 * world.Width) + 13, demon.FightTargetTileIndex);
        Assert.Equal(((6 * world.Width + 13) * 3) + 2, demon.FightTargetId);
    }

    /// <summary>The commit's melee rule is blind to the target's class (<c>0x0045DE6E</c>): a caster that
    /// is not a Support closes to melee on the heart's pillar within a tile, and casts from further off.</summary>
    [Theory]
    [InlineData(0x0C00, CombatRules.AttackMode.MeleeAtThing)]
    [InlineData(0x2000, CombatRules.AttackMode.SpellAtThing)]
    public void ACasterThatIsNotASupportMeleesTheHeartWithinATile(int offset, CombatRules.AttackMode expected)
    {
        CreatureDef caster = Dk2TerrainFixture.Goblin() with
        {
            Name = "Caster", CreatureId = 61, FightStyle = FightStyle.Blitzer, Spells = Dk2TerrainFixture.Warlock().Spells,
        };
        GameDatabase db = Dk2TerrainFixture.Database(caster);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        RoomDef heart = db.Room(RoomTypeId.DungeonHeart);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), heart, Rival);
            }
        }

        CreatureState me = world.SpawnArrived(db, 61, Keeper, new TilePos(9, 5));
        me.PosX = (11 << 12) + 0x667 - offset;
        me.PosY = (6 << 12) + 0x19A;
        new GameSimulation(db, world, 1, [new CombatSystem()]).Run(1);

        Assert.Equal(FightTargetKind.Heart, me.FightTargetKind);
        Assert.Equal(expected, me.AttackType);
    }

    /// <summary>Q510: a forced creature target (<c>AttackingId</c>) leaves the commit's running best at
    /// <c>0x7FFFFFFF</c> (<c>0x0045CF05</c>), so a surveyed spell is cast even within a tile, where
    /// an ordinary target gets melee. Ours had the shortcut for a forced creature too.</summary>
    [Theory]
    [InlineData(false, CombatRules.AttackMode.MeleeAtCreature)]
    [InlineData(true, CombatRules.AttackMode.SpellAtCreature)]
    public void AForcedCreatureTargetWithinATileGetsTheSpell(bool forced, CombatRules.AttackMode expected)
    {
        CreatureDef caster = Dk2TerrainFixture.Goblin() with
        {
            Name = "Caster", CreatureId = 61, FightStyle = FightStyle.Blitzer, Spells = Dk2TerrainFixture.Warlock().Spells,
        };
        GameDatabase db = Dk2TerrainFixture.Database(caster);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }

        CreatureState me = world.SpawnArrived(db, 61, Keeper, new TilePos(5, 5));
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(5, 5));
        goblin.PosX = me.PosX + 0x0C00;
        if (forced)
        {
            me.AttackAbnormalTargets = true;
            me.AttackingId = goblin.Id;
            me.AttackingKind = FightTargetKind.Creature;
        }
        new GameSimulation(db, world, 1, [new CombatSystem()]).Run(1);

        Assert.Equal(goblin.Id, me.FightTargetId);
        Assert.Equal(expected, me.AttackType);
    }

    [Fact]
    public void TheBlowThatFellsAHeartConquersItsKeeper()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        RoomDef heart = db.Room(RoomTypeId.DungeonHeart);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), heart, Rival);
            }
        }

        world.Player(Rival).HeartHealth = 1;
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 10, 4);
        demon.PosX = (12 << 12) + 0x800 - 300;
        demon.PosY = (4 << 12) + 0x4CD;
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new DungeonHeartSystem()]);

        sim.Run(14 + 5 + 2);

        Assert.Equal(0, world.Player(Rival).HeartHealth);
        Assert.Equal(Keeper, world.Player(Rival).KilledByPlayerId);
        Assert.Equal(PlayerStatus.Conquered, world.Player(Rival).Status);
        // A campaign world: the last keeper standing is not awarded the win there (ADR-0547).
        Assert.Equal(PlayerStatus.Playing, world.Player(Keeper).Status);
        Assert.Equal(CreatureActivity.Idle, demon.Activity);
    }

    [Fact]
    public void ABlowOnAHeartAndTheBlowThatFellsItRequestThePlayerHeartHealthRoutinesSounds()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        RoomDef heart = db.Room(RoomTypeId.DungeonHeart);
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(new TilePos(x, y)), heart, Rival);
            }
        }

        world.Player(Rival).HeartHealth = 1;
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 10, 4);
        demon.PosX = (12 << 12) + 0x800 - 300;
        demon.PosY = (4 << 12) + 0x4CD;
        var sim = new GameSimulation(db, world, 1, [new CombatSystem(), new DungeonHeartSystem()]);
        var events = new ListEventSink();
        sim.ObserveWith(events);

        sim.Run(14 + 5 + 2);

        // 0x329 then 0xDA, both in the heart's category (docs/research/sound-effects.md section 8).
        ThingSoundEvent[] heard = [.. events.Events.Where(e => e.ThingSound is { Event: ThingSoundEvent.HeartDamaged or ThingSoundEvent.HeartDestroyed }).Select(e => e.ThingSound!.Value.Event)];
        Assert.Equal([ThingSoundEvent.HeartDamaged, ThingSoundEvent.HeartDestroyed], heard);
    }

    [Fact]
    public void AFightSurvivesASnapshot()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = Spawn(db, world, Dk2TerrainFixture.BileDemonCreatureId, Keeper, 5, 5);
        Touching(db, world, Dk2TerrainFixture.GoblinCreatureId, Rival, demon);
        GameSimulation original = Combat(db, world);
        RunUntilSwing(original, demon);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db, [new CombatSystem()]);

        CreatureState after = restored.World.CreatureById(demon.Id)!;
        Assert.Equal(demon.TimeLastUsedMelee, after.TimeLastUsedMelee);
        Assert.Equal(demon.SwingStartTick, after.SwingStartTick);
        Assert.Equal(demon.SwingTargetId, after.SwingTargetId);
        Assert.Equal(original.StateHash(), restored.StateHash());
        original.Run(10);
        restored.Run(10);
        Assert.Equal(original.StateHash(), restored.StateHash());
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Runs the shot's own contact-damage step (0x004AC420) on its target until the target
    /// is down, as the shot pipeline does on contact; the flight and the collision stay out of scope.</summary>
    private sealed class ShotHitProbe : ISimulationSystem
    {
        private readonly ShotState _shot;
        private readonly ShotDef _definition;
        private readonly CreatureState _target;

        public ShotHitProbe(ShotState shot, ShotDef definition, CreatureState target)
        {
            _shot = shot;
            _definition = definition;
            _target = target;
        }

        public string Name
        {
            get
            {
                return "shot_hit";
            }
        }

        public void Execute(SimulationContext context)
        {
            for (int i = 0; i < 10 && !CreatureDeathRules.IsDown(_target); i++)
            {
                ShotRules.ContactDamage(context, _shot, _definition, _target);
            }
        }
    }

    private static void SeedFight(GameDatabase db, CreatureState attacker, CreatureState target)
    {
        StatePlacement.Place(attacker, 199);
        attacker.FightTargetKind = FightTargetKind.Creature;
        attacker.FightTargetId = target.Id;
        attacker.AttackType = CombatRules.AttackMode.MeleeAtCreature;
        attacker.AttackRangeSquared = CombatRules.MeleeReachSquared(db.CreatureById(attacker.CreatureTypeId), db.CreatureById(target.CreatureTypeId));
        Assert.True(CombatRules.Register(target, attacker.Id, ranged: false));
    }

    private static (GameDatabase, WorldState) OpenWorld()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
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

    /// <summary>A creature a third of a tile from <paramref name="other"/>: inside every melee reach.</summary>
    private static CreatureState Touching(GameDatabase db, WorldState world, byte type, byte owner, CreatureState other, int dy = 0)
    {
        CreatureState c = world.SpawnArrived(db, type, owner, other.Tile);
        c.PosX = other.PosX + (dy == 0 ? 1300 : 0);
        c.PosY = other.PosY + (dy * 1300);
        return c;
    }

    private static GameSimulation Combat(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, 1, [new CombatSystem()]);
    }
}
