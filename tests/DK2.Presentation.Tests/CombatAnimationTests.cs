// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Combat;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public class CombatAnimationTests
{
    private const int ReportingDangerState = 254;
    private const int RespondingToThreatState = 251;

    [InstallTheory]
    [InlineData(ReportingDangerState)]
    [InlineData(RespondingToThreatState)]
    public void ARunningDarkElfResponderPlaysMovementInsteadOfGliding(int resumeState)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        byte floor = database.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId;
        var world = WorldState.FromMap(database, new LevelMap(5, 5,
            [.. Enumerable.Repeat(new MapTile(floor, PlayerIds.FirstKeeper, 0, 0), 25)]), [PlayerIds.FirstKeeper]);
        CreatureState creature = world.SpawnCreature(database, database.CreatureByName("Dark Elf")!.CreatureId,
            PlayerIds.FirstKeeper, new TilePos(2, 2));
        creature.Dk2StateId = 6;
        creature.UtilityNewState = resumeState;
        creature.Running = true;
        creature.Body.PathTotalCount = 1;
        creature.Body.PathTotalDist = 0x10000;
        creature.Body.PathFinished = false;
        creature.Body.Vel = new Fixed16Vector(65536, 0);

        CreatureView rendered = new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id);
        Assert.True(rendered.PlaysAnimation);
        Assert.Equal(AssetRef.ForCreature("Dark Elf", AssetKind.Animation, "running"), rendered.Animation);
        Assert.Equal(new Fp32(4096), rendered.AnimationMovementSpeed);
    }

    [InstallTheory]
    [InlineData("Guard")]
    [InlineData("Dwarf")]
    [InlineData("Salamander")]
    public void ABlowDoesNotReleaseTheMeleeActionBeforeItsAuthoredAnimationEnds(string name)
    {
        (GameDatabase? database, WorldState? world, CreatureState? attacker, CreatureState? target) = Fighters(name);
        CreatureDef definition = database.CreatureById(attacker.CreatureTypeId);
        var simulation = new GameSimulation(database, world, 7, [new CombatSystem()]);
        var view = new WorldView(database);
        for (int i = 0; i < 20 && !attacker.SwingInProgress; i++)
        {
            simulation.Tick();
        }

        Assert.True(attacker.SwingInProgress);
        long started = attacker.SwingStartTick;
        int hold = AnimationTimingRules.ActionHoldTicks(definition.ArtSlot(5));
        int delay = CombatRules.TicksOf(definition.MeleeHitDelay);
        simulation.Run(delay);
        Assert.False(attacker.SwingInProgress);
        Assert.True(target.Health < 30000);
        target.PosX += 3 * Fp32.One;
        while (world.CurrentTick.Value < started + hold - 1)
        {
            Assert.True(FightRules.MeleeActionIsRunning(attacker, definition, world.CurrentTick));
            simulation.Tick();
            Assert.False(attacker.HasRoute);
            Assert.Equal(started, attacker.SwingStartTick);
            CreatureView pose = view.Creatures(world).Single(c => c.Id == attacker.Id);
            Assert.Equal(AssetRef.ForCreature(name, AssetKind.Animation, "fighting"), pose.Animation);
            Assert.Equal(new GameTick(started), pose.AnimationStartedAt);
        }
        // The clip has played; the completion poll is the next turn, the one the hold counts to with the
        // start turn included, so the action is busy through started + hold - 1 and free at started + hold,
        // as the victory pause's same count ends (Q376, ADR-0598).
        Assert.True(FightRules.MeleeActionIsRunning(attacker, definition, world.CurrentTick));
        Assert.False(FightRules.MeleeActionIsRunning(attacker, definition, new GameTick(started + hold)));
        target.PosX = attacker.PosX - 1300;
        simulation.Tick();
        Assert.Equal(0x200, attacker.Heading);   // started + hold - 1, the last busy turn
        simulation.Tick();
        Assert.NotEqual(0x200, attacker.Heading);
    }

    [InstallTheory]
    [InlineData("Guard")]
    [InlineData("Dwarf")]
    [InlineData("Salamander")]
    public void AStationaryFighterTurnsToItsTargetBeforeStartingMelee(string name)
    {
        (GameDatabase? database, WorldState? world, CreatureState? attacker, CreatureState _) = Fighters(name);
        CreatureDef definition = database.CreatureById(attacker.CreatureTypeId);
        attacker.Heading = 0x600;
        var simulation = new GameSimulation(database, world, 7, [new CombatSystem()]);
        int expected = 0x600;
        for (int i = 0; i < 8; i++)
        {
            int left = Bearing.TurnToward(ref expected, 0x200, SimulationTiming.TurnRatePerTick(definition));
            simulation.Tick();
            Assert.Equal(expected, attacker.Heading);
            if (left != 0)
            {
                Assert.False(attacker.SwingInProgress);
            }

            if (attacker.SwingInProgress)
            {
                break;
            }
        }
        Assert.True(attacker.SwingInProgress);
        Assert.Equal(0x200, attacker.Heading);
    }

    /// <summary>A fighter in reach turns <c>def+0x6A0</c> a tick, the file's turn rate over variable 19
    /// (<c>0x00492320</c>): the largest one-turn heading change of a hero closing on an Imp in DK2's
    /// Level 4 captures is Guard 256, Thief 512 and Dwarf 341 (swingstart-native-sNN.tsv,
    /// F:/DK2Evidence/studies/l04-celebration--2026-10-30--001/payload). Turning by the file's 1024, 2048 and 1365, ours
    /// faced any target in one turn and swung a turn or two sooner (ADR-0602).</summary>
    [InstallTheory]
    [InlineData("Guard", 256, 4)]
    [InlineData("Thief", 512, 2)]
    [InlineData("Dwarf", 341, 4)]
    public void AFighterFacingAwayTurnsItsCapturedRateATick_AndSwingsOnceItFaces(string name, int perTick, int turns)
    {
        (GameDatabase? database, WorldState? world, CreatureState? attacker, CreatureState _) = Fighters(name, "Imp");
        attacker.Heading = 0x600;   // the target lies at 0x200, half a circle round
        var simulation = new GameSimulation(database, world, 7, [new CombatSystem()]);
        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        long begin = world.CurrentTick.Value;
        simulation.Tick();
        Assert.Equal(0x400 - perTick, Bearing.Distance(attacker.Heading, 0x200));
        simulation.Run(8);
        long first = sink.Events.First(e => e.Kind == "swing" && e.Detail.Contains("creature=" + attacker.Id + " ")).Tick.Value;
        Assert.Equal(begin + turns - 1, first);
    }

    /// <summary>The commonest interval between one hero's consecutive blows on one keeper creature in
    /// DK2's eight Level 4 recordings (F:/DK2Evidence/studies/l04-celebration--2026-10-30--001/payload, hitinterval-all.out):
    /// Guard 11 (its recharge), Dwarf 8 and Thief 10 (their melee clips' holds). Released a turn early,
    /// ours struck the Dwarf's and Thief's at 7 and 9 (ADR-0598).</summary>
    [InstallTheory]
    [InlineData("Guard", "Guard", 11)]
    [InlineData("Dwarf", "Imp", 8)]
    [InlineData("Thief", "Imp", 10)]
    public void ConsecutiveSwingsAreTheRechargeOrTheClipApart_AsDk2sRecordingsShow(string name, string targetName, int interval)
    {
        // A low-threat Imp keeps the Dwarf and Thief from backing off in fear; any target serves the clock.
        (GameDatabase? database, WorldState? world, CreatureState? attacker, CreatureState _) = Fighters(name, targetName);
        var simulation = new GameSimulation(database, world, 7, [new CombatSystem()]);
        var sink = new ListEventSink();
        simulation.ObserveWith(sink);
        simulation.Run(80);
        long[] starts = [.. sink.Events.Where(e => e.Kind == "swing" && e.Detail.Contains("creature=" + attacker.Id + " ")).Select(e => e.Tick.Value)];
        Assert.True(starts.Length >= 3, $"swings {starts.Length}");
        Assert.Equal(interval, starts[1] - starts[0]);
        Assert.Equal(interval, starts[2] - starts[1]);
    }

    private static (GameDatabase, WorldState, CreatureState, CreatureState) Fighters(string name, string targetName = "Guard")
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        byte path = database.Terrain.Values.Single(t => t.Name.Trim() == "Dirt Path").TerrainId;
        var map = new LevelMap(12, 12, [.. Enumerable.Repeat(new MapTile(path, 1, 0, 0), 144)]);
        var world = WorldState.FromMap(database, map, [0, 1]);
        new GameSimulation(database, world, 7, []).Tick();
        CreatureState attacker = world.SpawnCreature(database, database.CreatureByName(name)!.CreatureId,
            1, new TilePos(5, 5));
        CreatureState target = world.SpawnCreature(database, database.CreatureByName(targetName)!.CreatureId,
            0, new TilePos(5, 5));
        target.PosX = attacker.PosX + 1300;
        target.Health = 30000;
        target.Possessed = true;
        attacker.Heading = 0x200;
        CreatureStateMachine.TrySetState(new StateHookContext(world, database), attacker, 200, currentTick: 0);
        attacker.FightTargetKind = FightTargetKind.Creature;
        attacker.FightTargetId = target.Id;
        attacker.AttackType = CombatRules.AttackMode.MeleeAtCreature;
        attacker.AttackAbnormalTargets = true;
        attacker.AttackRangeSquared = CombatRules.MeleeReachSquared(database.CreatureById(attacker.CreatureTypeId),
            database.CreatureById(target.CreatureTypeId));
        return (database, world, attacker, target);
    }
}
