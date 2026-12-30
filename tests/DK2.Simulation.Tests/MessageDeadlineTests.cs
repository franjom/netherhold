// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>The deadlines <c>0x004C5530</c> tests and <c>0x004C5650</c> sets (Q1558): 53 with Data1 1 for 300 seconds
/// and 75 for 600, per player, long after the 20 or 50 seconds the record itself lasts.</summary>
public sealed class MessageDeadlineTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = PlayerIds.FirstKeeper + 1;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static GameSimulation Open()
    {
        return new GameSimulation(Db, WorldState.FromMap(Db, Dk2TerrainFixture.Map(), [Keeper, Rival]), 1, []);
    }

    private static PlayerMessage? Post(GameSimulation sim, byte player, PlayerMessageKind kind, int data1)
    {
        return sim.World.Messages.Post(sim.World, player, kind, data1, 0);
    }

    [Theory]
    [InlineData(PlayerMessageKind.ManaShortfall, TrapRules.TrapNoManaSubtype, 300)]
    [InlineData(PlayerMessageKind.CasinoDrinking, 0, 600)]
    [InlineData(PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.NoGoldVariant, 120)]
    public void ANewRecordHoldsTheNextBackUntilItsDeadline_AcrossASaveAndForItsPlayerOnly(PlayerMessageKind kind, int data1, int seconds)
    {
        GameSimulation sim = Open();
        int deadline = seconds * SimulationTiming.TicksPerSecond;
        Assert.NotNull(Post(sim, Keeper, kind, data1));

        // Half way: the record is gone, the deadline is not, and a refused post does not move it.
        sim.Run(deadline / 2);
        Assert.Empty(sim.World.Messages.Entries);
        Assert.Null(Post(sim, Keeper, kind, data1));
        Assert.NotNull(Post(sim, Rival, kind, data1));

        GameSimulation loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(sim), Db);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        loaded.Run(deadline - (deadline / 2) - 1);
        Assert.Null(Post(loaded, Keeper, kind, data1));
        loaded.Tick();
        Assert.NotNull(Post(loaded, Keeper, kind, data1));
    }

    [Fact]
    public void OtherVariantsOf53AreNotHeldBack()
    {
        GameSimulation sim = Open();
        Post(sim, Keeper, PlayerMessageKind.ManaShortfall, TrapRules.TrapNoManaSubtype);
        Assert.NotNull(Post(sim, Keeper, PlayerMessageKind.ManaShortfall, 3));
        sim.Run(21 * SimulationTiming.TicksPerSecond);
        Assert.NotNull(Post(sim, Keeper, PlayerMessageKind.ManaShortfall, 3));
        Assert.Null(Post(sim, Keeper, PlayerMessageKind.ManaShortfall, TrapRules.TrapNoManaSubtype));
    }

    /// <summary>0x004C55BD, 0x004C5700: lines 10 and 27 of 89 are said once ever, each on its own; the others repeat.</summary>
    [Theory]
    [InlineData(PlayerMessageQueue.TenMistressesVariant, PlayerMessageQueue.TwentyImpsVariant)]
    [InlineData(PlayerMessageQueue.TwentyImpsVariant, PlayerMessageQueue.TenMistressesVariant)]
    public void ACountedRemarkIsMadeOnce_AcrossASave(int said, int other)
    {
        GameSimulation sim = Open();
        ulong before = sim.StateHash();
        Assert.NotNull(Post(sim, Keeper, PlayerMessageKind.MentorRemark, said));
        sim.Run(1000);
        GameSimulation loaded = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(sim), Db);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        Assert.NotEqual(before, loaded.StateHash());
        Assert.Null(Post(loaded, Keeper, PlayerMessageKind.MentorRemark, said));
        Assert.NotNull(Post(loaded, Keeper, PlayerMessageKind.MentorRemark, other));
        Assert.NotNull(Post(loaded, Rival, PlayerMessageKind.MentorRemark, said));
        Assert.NotNull(Post(loaded, Keeper, PlayerMessageKind.MentorRemark, 11));
        Assert.NotNull(Post(loaded, Keeper, PlayerMessageKind.MentorRemark, 11));
    }

    /// <summary>Both deadlines are part of the state a replay is compared by.</summary>
    [Fact]
    public void TheDeadlinesAreHashed()
    {
        GameSimulation plain = Open(), trap = Open(), casino = Open();
        trap.World.Player(Keeper).TrapManaPostedUntil = new GameTick(7);
        casino.World.Player(Keeper).CasinoDrinkingPostedUntil = new GameTick(7);
        GameSimulation mistresses = Open(), imps = Open();
        mistresses.World.Player(Keeper).TenMistressesPosted = true;
        imps.World.Player(Keeper).TwentyImpsPosted = true;
        Assert.Equal(5, new HashSet<ulong>
        {
            plain.StateHash(), trap.StateHash(), casino.StateHash(), mistresses.StateHash(), imps.StateHash(),
        }.Count);
    }
}
