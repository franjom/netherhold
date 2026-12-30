// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.AI.Tests;

/// <summary>The keeper's reactive half against the binary's rules: the message walk, the
/// position reader, the two event arms and the whole-tick allowance (ADR-0278).</summary>
public class KeeperThreatResponseTests
{
    private static readonly GameDatabase Db = KeeperWorld.Database();
    private const byte Keeper = KeeperWorld.Keeper;
    private const byte Hero = PlayerIds.Good;

    private static KeeperAI NewKeeper(byte speed = 1, bool withdraw = false, byte imprison = 0, ulong seed = 7)
    {
        return new KeeperAI(Keeper, KeeperWorld.Parameters(speed: speed, withdraw: withdraw, imprison: imprison), new SimRandom(seed));
    }

    private static GameSimulation Sim(WorldState world, params ISimulationSystem[] systems)
    {
        return new GameSimulation(Db, world, 1, systems.Length == 0 ? [new HandSystem(), new RescuePrioritySystem()] : systems);
    }

    private static CreatureState Fighter(WorldState world, byte owner, int x, int y)
    {
        return world.SpawnCreature(Db, KeeperWorld.FighterCreature, owner, new TilePos(x, y));
    }

    private static PlayerMessage Attack(WorldState world, int x, int y, PlayerMessageKind kind = PlayerMessageKind.CombatStarted)
    {
        return world.Messages.Post(world, Keeper, kind, x, y)!.Value;
    }

    /// <summary>Clears rock to unowned floor so creatures can stand and see there.</summary>
    private static void Open(WorldState world, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                KeeperWorld.Set(world, Db, new TilePos(x, y), KeeperWorld.DirtPath);
            }
        }
    }

    [Fact]
    public void AReinforcementOnAnOwnedDropSiteIsAcknowledgedDebitsThreatAndMovesNobody()
    {
        WorldState world = KeeperWorld.World(Db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        CreatureState own = Fighter(world, Keeper, 14, 15);
        Fighter(world, Hero, 16, 15);
        PlayerMessage message = Attack(world, 16, 15);
        KeeperAI keeper = NewKeeper(speed: 3);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        // Enemy 50 within ten tiles, allies 50 within four: a zero residual is a real event,
        // dispatched through the reinforcement arm. The nearest owned open tile is the attacked
        // tile itself, so DK2 moves nobody and still debits the fighter's threat, retiring it.
        Assert.Equal(message.Id, Assert.Single(commands.OfType<AcknowledgePlayerMessageCommand>()).MessageId);
        Assert.DoesNotContain(commands, c => c is TakeCreatureCommand or DropCommand);
        Assert.True(keeper.State.FightGoingOn);
        Assert.True(keeper.State.HaveBeenAttacked);
        Assert.Equal(Hero, keeper.State.AttackingPlayerId);
        Assert.Equal(0, keeper.State.Responses.Count);
        // The event returned zero allowance: the task machine did not run this tick.
        Assert.DoesNotContain(commands, c => c is TagTilesCommand);
        Assert.Equal(KeeperTask.Decide, keeper.State.Task);
        WorldState quiet = KeeperWorld.World(Db);
        quiet.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        KeeperAI control = NewKeeper(speed: 3);
        control.Think(Db, quiet);
        Assert.NotEqual(KeeperTask.Decide, control.State.Task);
        Assert.False(own.InHand);
    }

    [Fact]
    public void AnAcknowledgedMessageIsNotEvaluatedAgainAndAFullQueueLeavesItUnhandled()
    {
        WorldState world = KeeperWorld.World(Db);
        Fighter(world, Keeper, 14, 15);
        Fighter(world, Hero, 16, 15);
        PlayerMessage message = Attack(world, 16, 15, PlayerMessageKind.HeartAttacked);
        GameSimulation sim = Sim(world);
        KeeperAI keeper = NewKeeper(speed: 0);
        for (int i = 0; i < 3; i++)
        {
            Assert.True(keeper.State.Responses.TryReceive(() => new KeeperThreatResponse(9, new TilePos(1, 1))));
        }

        IReadOnlyList<PlayerCommand> refused = keeper.Think(Db, world);
        Assert.DoesNotContain(refused, c => c is AcknowledgePlayerMessageCommand);
        Assert.True(keeper.State.FightGoingOn);
        Assert.False(keeper.State.HaveBeenAttacked);
        sim.Tick(new InputFrame(refused));
        Assert.False(Assert.Single(world.Messages.Entries).Handled);

        keeper.State.Responses.Dispatch(1, _ => new KeeperResponseAttempt(false, null));
        IReadOnlyList<PlayerCommand> accepted = keeper.Think(Db, world);
        Assert.Equal(message.Id, Assert.Single(accepted.OfType<AcknowledgePlayerMessageCommand>()).MessageId);
        Assert.Equal(3, keeper.State.Responses.Count);
        sim.Tick(new InputFrame(accepted));
        Assert.True(Assert.Single(world.Messages.Entries).Handled);

        // Retained for 120 seconds but handled: the walk skips it from now on.
        Assert.DoesNotContain(keeper.Think(Db, world), c => c is AcknowledgePlayerMessageCommand);
        Assert.Equal(3, keeper.State.Responses.Count);
    }

    [Fact]
    public void ACancelledReservationStillAcknowledgesTheMessage()
    {
        WorldState world = KeeperWorld.World(Db);
        Fighter(world, Keeper, 14, 15);
        Fighter(world, Keeper, 15, 14);
        Fighter(world, Hero, 16, 15);
        PlayerMessage message = Attack(world, 16, 15);
        KeeperAI keeper = NewKeeper();

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        // Allies 100 against 50 wanted: a negative deficit with a drop site cancels the slot.
        Assert.Equal(message.Id, Assert.Single(commands.OfType<AcknowledgePlayerMessageCommand>()).MessageId);
        Assert.Equal(0, keeper.State.Responses.Count);
        // The walk set the fight flag; with nothing dispatched, the battle step ran in the same
        // tick and cleared it again, nobody of the keeper's fighting (ADR-0283).
        Assert.False(keeper.State.FightGoingOn);
    }

    [Fact]
    public void WithdrawalPicksUpTheNearbyCreatureInListOrderAndDropsItOnTheHeart()
    {
        WorldState world = KeeperWorld.World(Db);
        Open(world, 3, 3, 9, 9);
        CreatureState first = Fighter(world, Keeper, 6, 5);
        CreatureState second = Fighter(world, Keeper, 5, 7);
        Fighter(world, Hero, 7, 5);
        Fighter(world, Hero, 7, 6);
        Fighter(world, Hero, 7, 7);
        Attack(world, 5, 5);
        KeeperAI keeper = NewKeeper(speed: 3, withdraw: true);
        GameSimulation sim = Sim(world);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        // No owned tile within five of (5,5): 150 wanted against 100 allies withdraws -100.
        // The list is most recently acquired first, so the second fighter goes first; both
        // moves add 50 and the event retires at zero, ending the tick's allowance.
        Assert.Equal(
            [second.Id, first.Id],
#pragma warning disable IDE0305 // Preserve the original collection construction or overload.
            commands.OfType<TakeCreatureCommand>().Select(c => c.CreatureId).ToArray());
#pragma warning restore IDE0305
        Assert.All(commands.OfType<DropCommand>(), d => Assert.Equal(KeeperWorld.HeartAt, d.Tile));
        Assert.Equal(2, commands.OfType<DropCommand>().Count());
        Assert.Equal(0, keeper.State.Responses.Count);
        Assert.DoesNotContain(commands, c => c is TagTilesCommand);

        sim.Tick(new InputFrame(commands));
        Assert.Equal(KeeperWorld.HeartAt, first.Tile);
        Assert.Equal(KeeperWorld.HeartAt, second.Tile);
        Assert.False(first.InHand);
        Assert.Empty(world.Player(Keeper).Hand);
    }

    [Fact]
    public void WithdrawalLeavesARecentlyDroppedCreatureAloneOnceTheLevelIsPastTurnThreeHundred()
    {
        WorldState world = KeeperWorld.World(Db);
        Open(world, 3, 3, 9, 9);
        CreatureState settled = Fighter(world, Keeper, 6, 5);
        GameSimulation sim = Sim(world);
        sim.Run(400);
        // Spawned now: its counter is zero, and it heads the list.
        CreatureState fresh = Fighter(world, Keeper, 5, 6);
        Fighter(world, Hero, 7, 5);
        Fighter(world, Hero, 7, 6);
        Fighter(world, Hero, 7, 7);
        Attack(world, 5, 5);
        KeeperAI keeper = NewKeeper(speed: 2, withdraw: true);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.Equal(settled.Id, Assert.Single(commands.OfType<TakeCreatureCommand>()).CreatureId);
        Assert.NotEqual(fresh.Id, settled.Id);
        // One move of 50 against -100 leaves -50; the second attempt finds nobody and retires.
        Assert.Equal(0, keeper.State.Responses.Count);
    }

    [Fact]
    public void ARefusedPickupPermissionSpendsTheAttemptWithoutThreat()
    {
        WorldState world = KeeperWorld.World(Db);
        CreatureState own = Fighter(world, Keeper, 14, 15);
        own.ManaRemovalStamp = 5; // 0x0048E6A0 refuses any stamped creature
        Fighter(world, Hero, 16, 15);
        Fighter(world, Hero, 16, 14);
        Attack(world, 16, 15);
        KeeperAI keeper = NewKeeper(speed: 2);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.DoesNotContain(commands, c => c is TakeCreatureCommand or DropCommand);
        KeeperThreatResponse current = Assert.NotNull(keeper.State.Responses.Current);
        Assert.Equal(50, current.RemainingThreat);
        Assert.Equal(1, keeper.State.Responses.Count);
        Assert.DoesNotContain(commands, c => c is TagTilesCommand);
    }

    [Fact]
    public void ImprisonmentIsRerolledForEveryEnemyOnlyWhenTheKeeperOwnsAPrison()
    {
        WorldState world = KeeperWorld.World(Db);
        Fighter(world, Keeper, 14, 15);
        CreatureState near = Fighter(world, Hero, 16, 15);
        CreatureState far = Fighter(world, Hero, 3, 3);
        GameSimulation sim = Sim(world);
        Attack(world, 16, 15);
        Assert.DoesNotContain(NewKeeper(imprison: 100).Think(Db, world), c => c is SetKeeperRescuePriorityCommand);
        sim.Tick(); // a zero-timeout message is swept, never retained as a duplicate

        KeeperWorld.Set(world, Db, new TilePos(13, 13), KeeperWorld.PrisonFloor, Keeper);
        Attack(world, 16, 15);
        IReadOnlyList<PlayerCommand> marks = NewKeeper(imprison: 100).Think(Db, world);
#pragma warning disable IDE0305 // Preserve the original collection construction or overload.
        Assert.Equal([near.Id, far.Id], marks.OfType<SetKeeperRescuePriorityCommand>()
            .OrderBy(c => c.CreatureId.Value).Select(c => c.CreatureId.Value).ToArray());
#pragma warning restore IDE0305
        Assert.All(marks.OfType<SetKeeperRescuePriorityCommand>(), c => Assert.True(c.Enabled));
        sim.Tick(new InputFrame(marks));
        Assert.Equal(1 << (Keeper - 1), near.RescuePriorityMask);

        // A zero percentage clears a mark it finds set and says nothing about the rest.
        Attack(world, 16, 15);
        IReadOnlyList<PlayerCommand> clears = NewKeeper(imprison: 0).Think(Db, world);
        Assert.Equal(2, clears.OfType<SetKeeperRescuePriorityCommand>().Count());
        Assert.All(clears.OfType<SetKeeperRescuePriorityCommand>(), c => Assert.False(c.Enabled));
    }

    [Fact]
    public void AnUnownedPayloadSpiralsToTheFirstOwnedOpenTileNotTheNearest()
    {
        WorldState world = KeeperWorld.World(Db);
        CreatureState own = Fighter(world, Keeper, 14, 15);
        var view = new KeeperView(Db, world, Keeper);
        KeeperAI keeper = NewKeeper();
        var responder = new KeeperThreatResponder(view, keeper.State, KeeperWorld.Parameters(), new SimRandom(1), []);

        // From (19,15) the walk goes right, down, left, up and right again: (17,17) is the first
        // owned tile it meets, two rows below the nearer (17,15).
        Assert.Equal(new TilePos(17, 17), responder.ReplacementSite(new TilePos(19, 15)));
        Assert.Equal(new TilePos(16, 15), responder.ReplacementSite(new TilePos(16, 15)));
        Assert.True(view.IsMine(Assert.NotNull(responder.ReplacementSite(new TilePos(1, 1)))));

        Assert.True(keeper.State.Responses.TryReceive(() => new KeeperThreatResponse(60, new TilePos(19, 15))));
        IReadOnlyList<PlayerCommand> commands = keeper.Think(view);
        Assert.Equal(own.Id, Assert.Single(commands.OfType<TakeCreatureCommand>()).CreatureId);
        Assert.Equal(new TilePos(17, 17), Assert.Single(commands.OfType<DropCommand>()).Tile);
        Assert.Equal(new KeeperThreatResponse(10, new TilePos(17, 17)), keeper.State.Responses.Current);
    }

    [Fact]
    public void ReinforcementEligibilityFollowsTheBinaryTests()
    {
        WorldState world = KeeperWorld.World(Db);
        Open(world, 3, 3, 9, 9);
        // Far from the fight, so none of these counts as an ally, but every one is a candidate.
        world.SpawnCreature(Db, KeeperWorld.WorkerCreature, Keeper, new TilePos(4, 4));
        CreatureState weak = Fighter(world, Keeper, 5, 4);
        weak.Health = 750; // exactly half: not strictly above
        CreatureState stunned = Fighter(world, Keeper, 6, 4);
        Assert.True(CreatureStateMachine.TrySetState(new StateHookContext(world, Db), stunned, 255)); // the landing stun, 0x0048F350
        CreatureState fit = Fighter(world, Keeper, 15, 14);
        Fighter(world, Hero, 16, 15);
        Fighter(world, Hero, 16, 14);
        Fighter(world, Hero, 16, 16);
        Attack(world, 16, 15);

        // 150 wanted against the fit fighter's 50: residual 100, and one attempt debits 50.
        GameSimulation sim = Sim(world);
        KeeperAI keeper = NewKeeper();
        keeper.Think(Db, world);
        Assert.Equal(50, Assert.NotNull(keeper.State.Responses.Current).RemainingThreat);
        sim.Tick();

        // Just above half qualifies the weak one too; the worker and the stunned one never do.
        weak.Health = 751;
        Attack(world, 16, 15);
        KeeperAI second = NewKeeper(speed: 2);
        second.Think(Db, world);
        Assert.Equal(0, second.State.Responses.Count);
        sim.Tick();

        // Nobody eligible once the fit one is at a quarter: the first attempt finds no candidate
        // and retires the event as it is.
        weak.Health = 750;
        fit.Health = 375;
        Attack(world, 16, 15);
        KeeperAI third = NewKeeper();
        third.Think(Db, world);
        Assert.Equal(0, third.State.Responses.Count);
    }

    [Fact]
    public void TheObservationCarriesTheNewCreatureFactsAcrossAPacket()
    {
        WorldState world = KeeperWorld.World(Db);
        Open(world, 3, 3, 9, 9);
        CreatureState older = Fighter(world, Keeper, 6, 5);
        GameSimulation sim = Sim(world);
        sim.Run(9);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, older.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command
        CreatureState newer = Fighter(world, Keeper, 5, 6);
        sim.Tick();

        KeeperView view = KeeperViewSnapshot.FromBytes(
            KeeperViewSnapshot.ToBytes(new KeeperView(Db, world, Keeper)), Db);
        KeeperCreatureView held = Assert.Single(view.Creatures, c => c.Id == older.Id);
        KeeperCreatureView fresh = Assert.Single(view.Creatures, c => c.Id == newer.Id);
        Assert.True(held.InMyHand);
        Assert.Equal(0, held.LastDroppedCounter);
        Assert.Equal(1, held.OwnershipRank);
        Assert.Equal(0, fresh.OwnershipRank);
        Assert.Equal(1, fresh.LastDroppedCounter);
        Assert.Equal(1500, fresh.MaxHealth);
        Assert.True(fresh.MayFight);
        Assert.Equal(1, fresh.StateId);
        Assert.Equal(1, fresh.ResolvedStateId);

        // Dropped during tick 13: the next tick's keeper reads one, as DK2's does the turn after.
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(15, 15))));
        Assert.Equal(1, HandRules.LastDroppedCounter(older, world.CurrentTick.Value));
        sim.Run(3);
        Assert.Equal(4, HandRules.LastDroppedCounter(older, world.CurrentTick.Value));
    }

    [Fact]
    public void AnAttackTriggersAnUnaidedWithdrawalThroughTheLiveCombatMessage()
    {
        WorldState world = KeeperWorld.World(Db);
        Open(world, 3, 3, 9, 9);
        CreatureState defender = Fighter(world, Keeper, 5, 5);
        Fighter(world, Hero, 7, 5);
        Fighter(world, Hero, 5, 7);
        // As if each had just stepped onto its tile, so the first scan is due at once rather than at
        // its phase (a made creature holds its creation tile, ADR-0645).
        foreach (CreatureState creature in world.Creatures)
        {
            creature.LastFightScanTileIndex = -1;
        }

        var sim = new GameSimulation(Db, world, 1, [new CombatSystem(), new HandSystem(), new RescuePrioritySystem()]);
        KeeperAI keeper = NewKeeper(speed: 2, withdraw: true);
        var log = new List<(long Tick, PlayerCommand Command)>();

        for (int tick = 0; tick < 6; tick++)
        {
            IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);
            foreach (PlayerCommand command in commands)
            {
                log.Add((tick, command));
            }

            sim.Tick(new InputFrame(commands));
        }

        // The defender engages on the first tick and its keeper receives type 6 for its tile;
        // outnumbered two to one with no owned tile in reach, the keeper pulls it back.
        (long Tick, PlayerCommand Command) pick = Assert.Single(log, e => e.Command is TakeCreatureCommand);
        Assert.Equal(defender.Id, ((TakeCreatureCommand)pick.Command).CreatureId);
        Assert.Contains(log, e => e.Tick == pick.Tick && e.Command is AcknowledgePlayerMessageCommand);
        var drop = (DropCommand)Assert.Single(log, e => e.Command is DropCommand).Command;
        Assert.Equal(KeeperWorld.HeartAt, drop.Tile);
        Assert.Equal(KeeperWorld.HeartAt, defender.Tile);
        // Lifted out of the fight, the defender no longer holds the flag up (ADR-0283).
        Assert.False(keeper.State.FightGoingOn);
    }

    [Fact]
    public void WithdrawalDoesNotFreeAnOwnCreatureFromAnotherKeepersPrison()
    {
        WorldState world = KeeperWorld.World(Db);
        Open(world, 3, 3, 9, 9);
        KeeperWorld.Set(world, Db, new TilePos(6, 5), KeeperWorld.PrisonFloor, Hero);
        CreatureState jailed = Fighter(world, Keeper, 6, 5);
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, Db), jailed, Hero, (5 * world.Width) + 6));
        Fighter(world, Hero, 7, 5);
        Fighter(world, Hero, 7, 6);
        Fighter(world, Hero, 7, 7);
        Attack(world, 5, 5);
        KeeperAI keeper = NewKeeper(speed: 2, withdraw: true);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        // Its stored room is the hero's Prison (0x0047B740 writes the membership 0x0048E6A0
        // reads): the walk finds it, permission refuses it, both attempts are spent for nothing.
        Assert.False(Assert.Single(new KeeperView(Db, world, Keeper).Creatures, c => c.Id == jailed.Id).PickupPermitted);
        Assert.DoesNotContain(commands, c => c is TakeCreatureCommand or DropCommand);
        Assert.Equal(1, keeper.State.Responses.Count);
        Assert.Equal(-50, Assert.NotNull(keeper.State.Responses.Current).RemainingThreat);
    }

    [Fact]
    public void TwoRerollsInOneTickLeaveTheLastRollsMark()
    {
        // Find a seed whose two rolls disagree, so the last one is visible. Each message's
        // Prison test draws its room (0x004C6460) before the roll.
        ulong seed = 1;
        while (true)
        {
            var probe = new SimRandom(seed);
            probe.NextInt(1);
            bool first = probe.NextInt(100) < 50;
            probe.NextInt(1);
            bool second = probe.NextInt(100) < 50;
            if (first != second)
            {
                break;
            }

            seed++;
        }
        var replay = new SimRandom(seed);
        replay.NextInt(1);
        replay.NextInt(100);
        replay.NextInt(1);
        bool expected = replay.NextInt(100) < 50;

        WorldState world = KeeperWorld.World(Db);
        KeeperWorld.Set(world, Db, new TilePos(13, 13), KeeperWorld.PrisonFloor, Keeper);
        Fighter(world, Keeper, 14, 15);
        CreatureState enemy = Fighter(world, Hero, 16, 15);
        Attack(world, 16, 15);
        Attack(world, 16, 14);
        GameSimulation sim = Sim(world);
        KeeperAI keeper = NewKeeper(speed: 0, imprison: 50, seed: seed);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);
        sim.Tick(new InputFrame(commands));

        Assert.Equal(2, commands.OfType<AcknowledgePlayerMessageCommand>().Count());
        Assert.Equal(expected, (enemy.RescuePriorityMask & (1 << (Keeper - 1))) != 0);
        Assert.Equal(expected, commands.OfType<SetKeeperRescuePriorityCommand>().Last().Enabled);
    }

    [Fact]
    public void AFullHandLeavesTheCreatureWhereItStandsAndTheNextAttemptTakesItAgain()
    {
        GameDatabase db = KeeperWorld.Database(handCapacity: 1);
        WorldState world = KeeperWorld.World(db);
        Open(world, 3, 3, 9, 9);
        CreatureState held = world.SpawnCreature(db, KeeperWorld.FighterCreature, Keeper, new TilePos(14, 15));
        CreatureState near = world.SpawnCreature(db, KeeperWorld.FighterCreature, Keeper, new TilePos(6, 5));
        var sim = new GameSimulation(db, world, 1, [new HandSystem()]);
        sim.Tick(InputFrame.Of(new PickUpCreatureCommand(Keeper, held.Id)));
        sim.Run(2); // hand state 1 takes the prepared creature two turns after the command
        Assert.True(held.InHand);
        sim.Run(398);
        // Counts as an ally at the fight but, just spawned past turn 300, is never withdrawn.
        world.SpawnCreature(db, KeeperWorld.FighterCreature, Keeper, new TilePos(5, 6));
        for (int i = 0; i < 4; i++)
        {
            world.SpawnCreature(db, KeeperWorld.FighterCreature, Hero, new TilePos(7, 4 + i));
        }

        Attack(world, 5, 5);
        KeeperAI keeper = NewKeeper(speed: 2, withdraw: true);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(db, world);

        // 200 wanted against 100 allies withdraws -100. Permission passes and the hand refuses
        // (0x004BC500): DK2 debits the same creature's 50 on both attempts, -100 to 0, and
        // retires; the creature is asked for twice and never dropped.
#pragma warning disable IDE0305 // Preserve the original collection construction or overload.
        Assert.Equal([near.Id, near.Id], commands.OfType<TakeCreatureCommand>().Select(c => c.CreatureId).ToArray());
#pragma warning restore IDE0305
        Assert.DoesNotContain(commands, c => c is DropCommand);
        Assert.Equal(0, keeper.State.Responses.Count);
        sim.Tick(new InputFrame(commands));
        Assert.Equal(new TilePos(6, 5), near.Tile);
    }

    [Fact]
    public void ACreatureUnderItsKeepersCallToArmsIsCapturedAsSuchAndNeverReinforces()
    {
        WorldState world = KeeperWorld.World(Db);
        CreatureState called = Fighter(world, Keeper, 14, 15);
        CreatureState free = Fighter(world, Keeper, 15, 14);
        called.HeedingCallToArms = true; // bit 20, as the flag's recruit sets it
        Fighter(world, Hero, 16, 15);
        Fighter(world, Hero, 16, 14);
        Fighter(world, Hero, 16, 16);
        Attack(world, 16, 15);
        KeeperView view = KeeperViewSnapshot.FromBytes(KeeperViewSnapshot.ToBytes(new KeeperView(Db, world, Keeper)), Db);
        Assert.True(Assert.Single(view.Creatures, c => c.Id == called.Id).UnderCallToArms);
        Assert.False(Assert.Single(view.Creatures, c => c.Id == free.Id).UnderCallToArms);
        Assert.False(view.CallToArms.On);

        // 150 wanted against 100 allies: residual 50; the called one heads the list and is
        // skipped (0x004888C0), so the free one's 50 retires the event.
        KeeperAI keeper = NewKeeper();
        keeper.Think(Db, world);
        Assert.Equal(0, keeper.State.Responses.Count);

        // With the keeper's own call on, every creature of its counts as under it and nobody reinforces.
        ref PlayerState player = ref world.Player(Keeper);
        player.CallToArms = player.CallToArms with { On = true, X = 15, Y = 15 };
        Attack(world, 16, 14);
        KeeperAI another = NewKeeper();
        another.Think(Db, world);
        Assert.Equal(50, Assert.NotNull(another.State.Responses.Current).RemainingThreat);
        var on = new KeeperView(Db, world, Keeper);
        Assert.True(on.CallToArms.On);
        Assert.All(on.Creatures.Where(c => c.OwnerPlayerId == Keeper), c => Assert.True(c.UnderCallToArms));
    }

    [Fact]
    public void SameSeedsGiveTheSameCommandStreamUnderAttack()
    {
        static ulong Run(ulong seed)
        {
            WorldState world = KeeperWorld.World(Db);
            KeeperWorld.Set(world, Db, new TilePos(13, 13), KeeperWorld.PrisonFloor, Keeper);
            Fighter(world, Keeper, 14, 15);
            for (int i = 0; i < 4; i++)
            {
                Fighter(world, Hero, 16 + (i % 2), 14 + (i / 2));
            }

            GameSimulation sim = Sim(world);
            KeeperAI keeper = NewKeeper(speed: 2, withdraw: true, imprison: 50, seed: seed);
            var hash = Hash64.Start();
            for (int tick = 0; tick < 40; tick++)
            {
                if (tick % 5 == 0)
                {
                    Attack(world, 16, 15, tick % 10 == 0 ? PlayerMessageKind.CombatStarted : PlayerMessageKind.HeartAttacked);
                }

                var frame = new InputFrame(keeper.Think(Db, world));
                frame.HashInto(ref hash);
                sim.Tick(frame);
            }
            return hash.Value;
        }

        Assert.Equal(Run(42), Run(42));
        Assert.NotEqual(Run(42), Run(43));
    }
    [Theory]
    [InlineData(PlayerMessageKind.WallBreached)]
    [InlineData(PlayerMessageKind.AlarmRaised)]
    public void WallBreachAndAlarmGoThroughThePositionReaderAtTheirTile(PlayerMessageKind kind)
    {
        WorldState world = KeeperWorld.World(Db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        Fighter(world, Keeper, 14, 15);
        Fighter(world, Hero, 16, 15);
        PlayerMessage message = Attack(world, 16, 15, kind);
        KeeperAI keeper = NewKeeper(speed: 3);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.Equal(message.Id, Assert.Single(commands.OfType<AcknowledgePlayerMessageCommand>()).MessageId);
        Assert.True(keeper.State.HaveBeenAttacked);
        Assert.Equal(Hero, keeper.State.AttackingPlayerId);
    }

    [Fact]
    public void ARoomAttackRerollsImprisonmentWithNoPrisonAndReadsTheRoomByItsFirstSlab()
    {
        WorldState world = KeeperWorld.World(Db);
        for (int x = 13; x <= 14; x++)
        {
            KeeperWorld.Set(world, Db, new TilePos(x, 13), KeeperWorld.LairFloor, Keeper);
        }

        Fighter(world, Keeper, 14, 15);
        CreatureState hero = Fighter(world, Hero, 14, 14);
        int tag = (13 * world.Width) + 13;
        PlayerMessage message = world.Messages.Post(world, Keeper, PlayerMessageKind.RoomAttacked, (int)RoomTypeId.Lair, tag)!.Value;
        KeeperAI keeper = NewKeeper(imprison: 100);

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.Equal(message.Id, Assert.Single(commands.OfType<AcknowledgePlayerMessageCommand>()).MessageId);
        Assert.Equal(new CreatureId(hero.Id), Assert.Single(commands.OfType<SetKeeperRescuePriorityCommand>()).CreatureId);
        Assert.Equal(Hero, keeper.State.AttackingPlayerId);
        Sim(world).Tick(new InputFrame(commands));
        Assert.Equal((ushort)4, hero.RescuePriorityMask);
    }

    /// <summary>A room keeps the slab it was founded on as its first (<c>+0x2D</c>) when tiles join it
    /// further north, and the attack message names it by that slab.</summary>
    [Fact]
    public void ARoomExtendedNorthwardIsStillFoundByItsFoundingSlab()
    {
        WorldState world = KeeperWorld.World(Db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 5000;
        var sim = new GameSimulation(Db, world, 1, [new RoomBuildSystem()]);
        sim.Tick(InputFrame.Of(new BuildRoomCommand(Keeper, RoomTypeId.Lair, [new TilePos(13, 14)])));
        sim.Tick(InputFrame.Of(new BuildRoomCommand(Keeper, RoomTypeId.Lair, [new TilePos(13, 13)])));
        Fighter(world, Hero, 14, 14);
        RoomInstance lair = RoomIndex.RoomAt(world, Db, (13 * world.Width) + 13)!;
        world.Messages.PostOwnership(world, Keeper, PlayerMessageKind.RoomAttacked, RoomTypeId.Lair, SlabChain.FirstSlab(world, lair));
        KeeperAI keeper = NewKeeper();

        keeper.Think(Db, world);

        var view = new KeeperView(Db, world, Keeper);
        Assert.Equal(new TilePos(13, 14), view.FirstSlabOf(view.OwnRooms.Single(r => r.Definition.TypeId == RoomTypeId.Lair)));
        Assert.Equal((true, Hero), (keeper.State.HaveBeenAttacked, keeper.State.AttackingPlayerId));
    }

    /// <summary>DK2 dereferences the tag with no test; ours cancels when no room has it.</summary>
    [Fact]
    public void ARoomAttackNamingNoStandingRoomIsHandledAsCancelled_OursGuardsWhatDk2DoesNot()
    {
        WorldState world = KeeperWorld.World(Db);
        Fighter(world, Hero, 14, 14);
        PlayerMessage message = world.Messages.Post(world, Keeper, PlayerMessageKind.RoomAttacked, (int)RoomTypeId.Lair, 1)!.Value;
        KeeperAI keeper = NewKeeper();

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.Equal(message.Id, Assert.Single(commands.OfType<AcknowledgePlayerMessageCommand>()).MessageId);
        Assert.False(keeper.State.HaveBeenAttacked);
        Assert.Equal(0, keeper.State.Responses.Count);
    }

    [Fact]
    public void ThePrisonTestDrawsOneRoomBeforeTheRollsAndARuinedPrisonSkipsThem()
    {
        WorldState world = KeeperWorld.World(Db);
        Fighter(world, Keeper, 14, 15);
        Fighter(world, Hero, 16, 15);
        Fighter(world, Hero, 3, 3);
        KeeperWorld.Set(world, Db, new TilePos(13, 13), KeeperWorld.PrisonFloor, Keeper);
        KeeperAI keeper = NewKeeper();

        // 0x004C6460 draws random(count) among the unruined Prisons, then each enemy rolls once.
        var used = new SimRandom(11);
        new KeeperThreatResponder(new KeeperView(Db, world, Keeper), keeper.State,
            KeeperWorld.Parameters(imprison: 50), used, []).EvaluatePosition(new TilePos(16, 15));
        var expected = new SimRandom(11);
        expected.NextInt(1);
        expected.NextInt(100);
        expected.NextInt(100);
        Assert.Equal(expected.NextInt(1 << 20), used.NextInt(1 << 20));

        // A keeper whose only Prison is ruined counts none: no draw and no reroll.
        world.Tile(new TilePos(13, 13)).RoomRuined = true;
        var ruined = new SimRandom(11);
        var commands = new List<PlayerCommand>();
        new KeeperThreatResponder(new KeeperView(Db, world, Keeper), keeper.State,
            KeeperWorld.Parameters(imprison: 100), ruined, commands).EvaluatePosition(new TilePos(16, 15));
        Assert.DoesNotContain(commands, c => c is SetKeeperRescuePriorityCommand);
        Assert.Equal(new SimRandom(11).NextInt(1 << 20), ruined.NextInt(1 << 20));
    }

    [Fact]
    public void TheResponseSpiralRefusesAFloorSlotThatThePositionReaderAccepts()
    {
        WorldState world = KeeperWorld.World(Db);
        for (int y = 4; y <= 6; y++)
        {
            for (int x = 21; x <= 23; x++)
            {
                KeeperWorld.Set(world, Db, new TilePos(x, y), KeeperWorld.LairFloor, Keeper);
            }
        }
        var view = new KeeperView(Db, world, Keeper);
        var responder = new KeeperThreatResponder(view, NewKeeper().State, KeeperWorld.Parameters(), new SimRandom(1), []);
        var centre = new TilePos(22, 5);

        // 0x00454110 accepts a Lair's interior cell and not its rim.
        Assert.True(view.IsFloorSlot(centre));
        Assert.False(view.IsFloorSlot(new TilePos(23, 5)));
        Assert.True(view.IsThreatDropCandidate(centre));
        Assert.False(view.IsResponseDropCandidate(centre));
        // So the spiral passes over the centre to the first rim tile, right of it.
        Assert.Equal(new TilePos(23, 5), responder.ReplacementSite(centre));
        // A view rebuilt from its snapshot answers the same.
        KeeperView restored = KeeperViewSnapshot.FromBytes(KeeperViewSnapshot.ToBytes(view), Db);
        Assert.True(restored.IsFloorSlot(centre));
        Assert.False(restored.IsResponseDropCandidate(centre));
    }

    [Fact]
    public void APortalsInteriorIsNoFloorSlotSoTheSpiralTakesIt()
    {
        WorldState world = KeeperWorld.World(Db);
        for (int y = 4; y <= 6; y++)
        {
            for (int x = 21; x <= 23; x++)
            {
                KeeperWorld.Set(world, Db, new TilePos(x, y), KeeperWorld.PortalFloor, Keeper);
            }
        }
        var view = new KeeperView(Db, world, Keeper);
        var responder = new KeeperThreatResponder(view, NewKeeper().State, KeeperWorld.Parameters(), new SimRandom(1), []);
        var centre = new TilePos(22, 5);

        // 0x00454110 refuses every cell of a Portal, the Heart and the bridges, interior included.
        Assert.False(view.IsFloorSlot(centre));
        Assert.True(view.IsResponseDropCandidate(centre));
        Assert.Equal(centre, responder.ReplacementSite(centre));
    }

    [Fact]
    public void AReplacementInColumnZeroEndsTheSearchAsNoneFoundAndStillDebitsTheThreat()
    {
        WorldState world = KeeperWorld.World(Db);
        Fighter(world, Keeper, 14, 15);
        // From (1,5) the spiral tests (2,5), (2,6), (1,6), then (0,6); (2,4) comes later.
        KeeperWorld.Set(world, Db, new TilePos(0, 6), KeeperWorld.ClaimedPath, Keeper);
        KeeperWorld.Set(world, Db, new TilePos(2, 4), KeeperWorld.ClaimedPath, Keeper);
        var view = new KeeperView(Db, world, Keeper);
        KeeperAI keeper = NewKeeper();
        var responder = new KeeperThreatResponder(view, keeper.State, KeeperWorld.Parameters(), new SimRandom(1), []);
        var payload = new TilePos(1, 5);

        // DK2 keeps the found X as its found flag (0x004FE7FB): the column-0 hit stops the spiral.
        Assert.Null(responder.ReplacementSite(payload));

        Assert.True(keeper.State.Responses.TryReceive(() => new KeeperThreatResponse(60, payload)));
        IReadOnlyList<PlayerCommand> commands = keeper.Think(view);
        Assert.DoesNotContain(commands, c => c is TakeCreatureCommand or DropCommand);
        Assert.Equal(new KeeperThreatResponse(10, payload), keeper.State.Responses.Current);
    }
}
