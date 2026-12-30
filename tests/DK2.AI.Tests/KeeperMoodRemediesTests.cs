// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.AI.Tests;

/// <summary>The keeper's make-happy remedy <c>0x004F9710</c> and the walk's 17/18 arms
/// (computer-keeper-management.md §13, ADR-0353).</summary>
public class KeeperMoodRemediesTests
{
    private static readonly GameDatabase Db = KeeperWorld.Database();
    private const byte Keeper = KeeperWorld.Keeper;

    private static KeeperAIParameters Happy(bool unhappy = true, bool angry = true)
    {
        return KeeperWorld.Parameters() with { UnhappyCreaturesHappy = unhappy, AngryCreaturesHappy = angry };
    }

    private static (WorldState World, CreatureState Creature) Moody(AngerBucket largest, int amount = 20000, bool abroad = false)
    {
        WorldState world = KeeperWorld.World(Db);
        for (int i = 0; abroad && i < 25; i++)
        {
            KeeperWorld.Set(world, Db, new TilePos(4 + (i % 5), 4 + (i / 5)), KeeperWorld.DirtPath);
        }

        CreatureState creature = world.SpawnCreature(Db, KeeperWorld.MoodyCreature, Keeper, abroad ? new TilePos(6, 5) : new TilePos(14, 14));
        creature.Anger[largest] = amount;
        return (world, creature);
    }

    private static void Paint(WorldState world, byte floor, int x0, int y0)
    {
        for (int y = y0; y < y0 + 3; y++)
        {
            for (int x = x0; x < x0 + 3; x++)
            {
                KeeperWorld.Set(world, Db, new TilePos(x, y), floor, Keeper);
            }
        }
    }

    private static (bool Handled, List<PlayerCommand> Commands, KeeperView View) Remedy(
        WorldState world, PlayerMessage message, KeeperAIParameters? p = null, KeeperAIState? state = null)
    {
        var commands = new List<PlayerCommand>();
        var view = new KeeperView(Db, world, Keeper);
        var remedies = new KeeperMoodRemedies(view, state ?? new KeeperAIState(), p ?? Happy(), new SimRandom(7), commands);
        bool handled = message.Kind == PlayerMessageKind.CreatureAngry ? remedies.Angry(message) : remedies.Unhappy(message);
        return (handled, commands, view);
    }

    private static PlayerMessage Post(WorldState world, PlayerMessageKind kind, AngerComplaint complaint, int creature)
    {
        return world.Messages.Post(world, Keeper, kind, (int)complaint, creature)!.Value;
    }

    [Fact]
    public void ARetainedHungerMessageWhileLairAngerIsLargestMovesTheCreatureToTheLair()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair);
        creature.Anger.Hunger = 19000;
        Paint(world, KeeperWorld.LairFloor, 10, 10);
        Paint(world, KeeperWorld.HatcheryFloor, 18, 10);
        world.SpawnObject(Db, HatcheryRules.ChickenObjectId, Keeper, 10 * world.Width + 18);

        (bool handled, List<PlayerCommand>? commands, KeeperView? view) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoFood, creature.Id));

        Assert.True(handled);
        KeeperRoomView lair = Assert.Single(view.OwnRooms, r => r.Definition.TypeId == RoomTypeId.Lair);
        Assert.Equal<PlayerCommand>([new TakeCreatureCommand(Keeper, creature.Id), DropCommand.ByComputerKeeper(Keeper, view.PositionOf(lair))], commands);
    }

    [Fact]
    public void EqualHungerAndLairAngerFeedTheHatcherysListHead_OursTakesTheHeadAsTheHighestIdChicken()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair);
        creature.Anger.Hunger = 20000;
        Paint(world, KeeperWorld.LairFloor, 10, 10);
        Paint(world, KeeperWorld.HatcheryFloor, 18, 10);
        ObjectState older = world.SpawnObject(Db, HatcheryRules.ChickenObjectId, Keeper, 10 * world.Width + 18);
        ObjectState newer = world.SpawnObject(Db, HatcheryRules.ChickenObjectId, Keeper, 11 * world.Width + 19);

        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoLair, creature.Id));

        Assert.True(handled);
        Assert.True(newer.Id > older.Id);
        Assert.Equal<PlayerCommand>([new PickUpObjectCommand(Keeper, newer.Id), new DropCommand(Keeper, creature.Tile, creature.Id) { ByComputer = true }], commands);
    }

    [Theory]
    [InlineData(AngerBucket.Company)]
    [InlineData(AngerBucket.Pay)]
    [InlineData(AngerBucket.Treatment)]
    public void BucketsZeroFourAndFivePayTheWageMintedIntoTheHand(AngerBucket bucket)
    {
        (WorldState? world, CreatureState? creature) = Moody(bucket);
        Paint(world, KeeperWorld.TreasuryFloor, 10, 10);
        world.Tile(10, 10).GoldHeld = 500;

        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.Money, creature.Id));

        Assert.True(handled);
        Assert.Equal<PlayerCommand>([new MintWageCommand(Keeper, creature.Id), new DropCommand(Keeper, creature.Tile, creature.Id) { ByComputer = true }], commands);
    }

    [Fact]
    public void PayWithNoTreasuryFailsAndIsHandledBelowThreeEventTasks()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Pay);
        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.Money, creature.Id));

        Assert.True(handled);
        Assert.Empty(commands);
    }

    [Fact]
    public void AFailedRemedyWithThreeEventTasksQueuedStaysUnhandledForRetry()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Pay);
        var state = new KeeperAIState();
        for (int i = 0; i < 3; i++)
        {
            Assert.True(state.Responses.TryReceive(() => new KeeperThreatResponse(1, new TilePos(i, 1))));
        }

        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.Money, creature.Id), state: state);

        Assert.False(handled);
        Assert.Empty(commands);
    }

    [Fact]
    public void WorkAngerWalksTheHappyTableAndSkipsAJobWhoseRoomIsMissing()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Work);
        Paint(world, KeeperWorld.TrainingFloor, 10, 10);

        (bool handled, List<PlayerCommand>? commands, KeeperView? view) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoWork, creature.Id));

        Assert.True(handled);
        KeeperRoomView training = Assert.Single(view.OwnRooms, r => r.Definition.TypeId == RoomTypeId.TrainingRoom);
        Assert.Equal<PlayerCommand>([new TakeCreatureCommand(Keeper, creature.Id), DropCommand.ByComputerKeeper(Keeper, view.PositionOf(training))], commands);
    }

    [Fact]
    public void AJobRoomMoveWaitsForTheDroppedCounterOnceTheGameIsPastThreeHundredTurns()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Work);
        Paint(world, KeeperWorld.TrainingFloor, 10, 10);
        var sim = new GameSimulation(Db, world, seed: 1, []);
        sim.Run(400);
        creature.DroppedTick = world.CurrentTick.Value - 100;

        (bool handled, List<PlayerCommand>? commands, KeeperView? view) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoWork, creature.Id));

        Assert.True(view.Creatures.Single(c => c.Id == creature.Id).LastDroppedCounter <= KeeperMoodRemedies.DroppedGraceTurns);
        Assert.True(handled);
        Assert.Empty(commands);
    }

    [Fact]
    public void AContentOrMissingCreatureIsHandledWithoutARemedy()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 100);
        Paint(world, KeeperWorld.LairFloor, 10, 10);
        (bool content, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoLair, creature.Id));
        (bool missing, List<PlayerCommand>? more, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, 999));

        Assert.True(content && missing);
        Assert.Empty(commands);
        Assert.Empty(more);
    }

    [Fact]
    public void WithoutUnhappyCreaturesHappyA17IsHandledAndNothingMoves()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair);
        Paint(world, KeeperWorld.LairFloor, 10, 10);
        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoLair, creature.Id),
            Happy(unhappy: false));

        Assert.True(handled);
        Assert.Empty(commands);
    }

    [Fact]
    public void An18IsMadeHappyUnderAngryCreaturesHappy()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 40000);
        Paint(world, KeeperWorld.LairFloor, 10, 10);
        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id),
            Happy(unhappy: false));

        Assert.True(handled);
        Assert.IsType<TakeCreatureCommand>(commands[0]);
    }

    private static KeeperAIParameters Disposing(byte method)
    {
        return KeeperWorld.Parameters() with { AngryCreaturesDisposeOf = true, AngryDisposalMethod = method, AngryCreaturesHappy = true };
    }

    [Fact]
    public void DisposalMethodOneDropsTheAngryCreatureOnATempleFloorSlot()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 40000);
        Paint(world, KeeperWorld.TempleFloor, 10, 10);
        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id),
            Disposing(1));

        Assert.True(handled);
        Assert.Equal<PlayerCommand>([new TakeCreatureCommand(Keeper, creature.Id), DropCommand.ByComputerKeeper(Keeper, new TilePos(11, 11))], commands);
    }

    [Fact]
    public void DisposalMethodZeroStillTakesATempleFirstAtItsPosition()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 40000);
        Paint(world, KeeperWorld.TempleFloor, 10, 10);
        Paint(world, KeeperWorld.PortalFloor, 20, 10);
        (bool handled, List<PlayerCommand>? commands, KeeperView? view) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id),
            Disposing(0));

        Assert.True(handled);
        KeeperRoomView temple = Assert.Single(view.OwnRooms, r => r.Definition.TypeId == RoomTypeId.Temple);
        Assert.Equal(DropCommand.ByComputerKeeper(Keeper, view.PositionOf(temple)), commands[^1]);
        // The point and angle the computer keeper's drop sites pass: centre + 0x100 on each axis, angle 0.
        TilePos at = view.PositionOf(temple);
        Assert.Equal(new DropCommand(Keeper, at, 0,
            new FpPosition2(new Fp32((at.X << 12) + 0x900), new Fp32((at.Y << 12) + 0x900)), new Dk2Angle(0)) { ByComputer = true }, commands[^1]);
    }

    [Theory]
    [InlineData(KeeperWorld.PortalFloor, RoomTypeId.Portal)]
    [InlineData(KeeperWorld.HeroPortalFloor, RoomTypeId.HeroPortal)]
    public void WithoutATempleTheCreatureIsDroppedAtAPortalOrElseAHeroPortal(byte floor, RoomTypeId type)
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 40000);
        Paint(world, floor, 20, 10);
        (bool handled, List<PlayerCommand>? commands, KeeperView? view) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id),
            Disposing(1));

        Assert.True(handled);
        KeeperRoomView portal = Assert.Single(view.OwnRooms, r => r.Definition.TypeId == type);
        Assert.Equal<PlayerCommand>([new TakeCreatureCommand(Keeper, creature.Id), DropCommand.ByComputerKeeper(Keeper, view.PositionOf(portal))], commands);
    }

    [Fact]
    public void WithNowhereToDisposeAtThe18StaysUnhandledForRetry()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 40000);
        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id),
            Disposing(1));

        Assert.False(handled);
        Assert.Empty(commands);
    }

    [Fact]
    public void ADisposalWhoseLiftIsRefusedStaysUnhandled()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Lair, amount: 40000);
        Paint(world, KeeperWorld.PortalFloor, 20, 10);
        creature.InHand = true;
        (bool handled, List<PlayerCommand>? commands, KeeperView _) = Remedy(world, Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id),
            Disposing(0));

        Assert.False(handled);
        Assert.Empty(commands);
    }

    /// <summary><c>0x004F9B5F</c> drops the wage or the chicken with no tile test, so it leaves the hand
    /// for a creature standing off the keeper's land too.</summary>
    [Theory]
    [InlineData(AngerBucket.Pay)]
    [InlineData(AngerBucket.Hunger)]
    public void ARemedyForACreatureOffTheKeepersLandLeavesTheHand(AngerBucket bucket)
    {
        (WorldState world, CreatureState creature) = Moody(bucket, abroad: true);
        Paint(world, KeeperWorld.TreasuryFloor, 11, 11);
        Paint(world, KeeperWorld.HatcheryFloor, 17, 11);
        world.Tile(11, 11).GoldHeld = 500;
        world.SpawnObject(Db, HatcheryRules.ChickenObjectId, Keeper, 11 * world.Width + 17);
        Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.Money, creature.Id);
        var keeper = new KeeperAI(Keeper, Happy(), new SimRandom(7));

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);
        new GameSimulation(Db, world, 1, [new HandSystem()]).Tick(new InputFrame(commands));

        Assert.Equal(new TilePos(6, 5), Assert.Single(commands.OfType<DropCommand>()).Tile);
        Assert.Empty(world.Player(Keeper).Hand);
    }

    /// <summary>A chicken put down in another keeper's Hatchery becomes that keeper's (<c>0x004BC846</c>-
    /// <c>0x004BC87A</c>), and stays the dropper's on its other floor.</summary>
    [Theory]
    [InlineData(KeeperWorld.HatcheryFloor, 1)]
    [InlineData(KeeperWorld.ClaimedPath, Keeper)]
    public void AChickenForACreatureInARivalsHatcheryBecomesTheRivals(byte floor, byte owner)
    {
        (WorldState world, CreatureState creature) = Moody(AngerBucket.Hunger, abroad: true);
        KeeperWorld.Set(world, Db, new TilePos(6, 5), floor, 1);
        Paint(world, KeeperWorld.HatcheryFloor, 17, 11);
        ObjectState chicken = world.SpawnObject(Db, HatcheryRules.ChickenObjectId, Keeper, 11 * world.Width + 17);
        Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoFood, creature.Id);

        IReadOnlyList<PlayerCommand> commands = new KeeperAI(Keeper, Happy(), new SimRandom(7)).Think(Db, world);
        new GameSimulation(Db, world, 1, [new HandSystem()]).Tick(new InputFrame(commands));

        Assert.False(chicken.InHand);
        Assert.Equal(new TilePos(6, 5), Assert.Single(commands.OfType<DropCommand>()).Tile);
        Assert.Equal(owner, chicken.OwnerPlayerId);
    }

    /// <summary>The creature the first message put down is landing (state 76), which the permission
    /// (<c>0x0048E6F6</c>), the attack's arms and the retreat all pass over that turn.</summary>
    [Theory]
    [InlineData(0)] // a second message
    [InlineData(1)] // a lost fight, which withdraws
    [InlineData(2)] // the retreat of the wounded
    public void ACreatureAMessageMovedIsNotLiftedAgainThatTurn(int next)
    {
        (WorldState world, CreatureState creature) = Moody(AngerBucket.Lair, abroad: next == 1);
        Paint(world, KeeperWorld.LairFloor, 11, 11);
        Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoLair, creature.Id);
        if (next == 0)
        {
            Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id);
        }
        else if (next == 1)
        {
            world.SpawnCreature(Db, KeeperWorld.FighterCreature, 1, new TilePos(7, 5));
            world.Messages.Post(world, Keeper, PlayerMessageKind.CombatStarted, 5, 5);
        }
        else
        {
            creature.Health = 100;
        }

        var keeper = new KeeperAI(Keeper, KeeperWorld.Parameters(speed: 4, withdraw: true) with
        {
            UnhappyCreaturesHappy = true, AngryCreaturesHappy = true, BARetreatHealth = 50,
        }, new SimRandom(7));

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.Equal(creature.Id, Assert.Single(commands.OfType<TakeCreatureCommand>()).CreatureId);
        Assert.Single(commands.OfType<DropCommand>());
    }

    /// <summary>The slap step (0x00502F38) finds a creature the retreat put down in state 76, whose
    /// activity is not the slappable one, so it draws nothing for it.</summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(90, false)]
    public void ACreatureTheRetreatMovedIsNotSlappedThatTurn(byte retreatHealth, bool slapped)
    {
        int slaps = 0;
        for (ulong seed = 1; seed <= 1500; seed++)
        {
            WorldState world = KeeperWorld.World(Db);
            Paint(world, KeeperWorld.LairFloor, 11, 11);
            CreatureState creature = world.SpawnCreature(Db, KeeperWorld.FighterCreature, Keeper, new TilePos(14, 14));
            creature.Health = creature.Health * 4 / 5;
            var keeper = new KeeperAI(Keeper, KeeperWorld.Parameters(speed: 4) with { BARetreatHealth = retreatHealth }, new SimRandom(seed));

            IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

            Assert.Equal(!slapped, commands.Any(c => c is TakeCreatureCommand));
            slaps += commands.OfType<SlapCreatureCommand>().Count(c => c.CreatureId == creature.Id);
        }

        Assert.Equal(slapped, slaps > 0);
    }

    /// <summary>A full hand (0x004BC500) leaves the creature in state 75, which the permission does not
    /// refuse (0x0048E6F6 asks for 76), so the next message asks for it again; nothing is dropped.</summary>
    [Fact]
    public void ACreatureAFullHandRefusedIsAskedForAgain()
    {
        (WorldState world, CreatureState creature) = Moody(AngerBucket.Lair);
        Paint(world, KeeperWorld.LairFloor, 11, 11);
        while (world.Player(Keeper).Hand.Count < HandRules.Capacity(Db))
        {
            CreatureState held = world.SpawnCreature(Db, KeeperWorld.FighterCreature, Keeper, new TilePos(5, 5));
            held.InHand = true;
            world.Player(Keeper).Hand.Add(HandItem.Of(held));
        }

        Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.NoLair, creature.Id);
        Post(world, PlayerMessageKind.CreatureAngry, AngerComplaint.NoLair, creature.Id);
        var keeper = new KeeperAI(Keeper, KeeperWorld.Parameters(speed: 4) with { UnhappyCreaturesHappy = true, AngryCreaturesHappy = true }, new SimRandom(7));

        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);

        Assert.Equal(2, commands.OfType<TakeCreatureCommand>().Count(c => c.CreatureId == creature.Id));
    }

    [Fact]
    public void TheWalkAcknowledgesAHandled17AndRetriesAnUnhandledOne()
    {
        (WorldState? world, CreatureState? creature) = Moody(AngerBucket.Pay);
        PlayerMessage message = Post(world, PlayerMessageKind.CreatureUnhappy, AngerComplaint.Money, creature.Id);
        var state = new KeeperAIState();
        for (int i = 0; i < 3; i++)
        {
            state.Responses.TryReceive(() => new KeeperThreatResponse(1, new TilePos(i, 1)));
        }

        var commands = new List<PlayerCommand>();
        var view = new KeeperView(Db, world, Keeper);
        var rng = new SimRandom(7);
        new KeeperThreatResponder(view, state, Happy(), rng, commands,
            mood: new KeeperMoodRemedies(view, state, Happy(), rng, commands)).HandleMessages();
        Assert.DoesNotContain(commands, c => c is AcknowledgePlayerMessageCommand);

        var fresh = new KeeperAIState();
        commands.Clear();
        new KeeperThreatResponder(view, fresh, Happy(), rng, commands,
            mood: new KeeperMoodRemedies(view, fresh, Happy(), rng, commands)).HandleMessages();
        Assert.Contains(new AcknowledgePlayerMessageCommand(Keeper, message.Id), commands);
    }
}
