// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.AI.Tests;

/// <summary>Task 6 (<c>0x004FD750</c>) from the keeper's turn: the square spiral over a gold seam, one
/// tile an allowance, gone on with on the next turn and over after 49 tiles.</summary>
public class KeeperMineSeamTests
{
    private static readonly GameDatabase Db = KeeperWorld.Database();
    private const byte Keeper = KeeperWorld.Keeper;
    private static readonly TilePos Seam = new TilePos(8, 8);

    /// <summary>A keeper on task 6 with nothing else to do, on a map whose rock within
    /// <paramref name="radius"/> of the seam's middle is gold.</summary>
    private static (WorldState World, KeeperAI Keeper) Mining(byte speed, int radius = 7)
    {
        WorldState world = KeeperWorld.World(Db);
        world.Tile(KeeperWorld.HeartAt).GoldHeld = 1000;
        for (int y = Seam.Y - radius; y <= Seam.Y + radius; y++)
        {
            for (int x = Seam.X - radius; x <= Seam.X + radius; x++)
            {
                if (world.Tile(x, y).TerrainId == KeeperWorld.Rock)
                {
                    KeeperWorld.Set(world, Db, new TilePos(x, y), KeeperWorld.Gold);
                }
            }
        }

        foreach (RoomTypeId room in new[] { RoomTypeId.Treasury, RoomTypeId.Lair, RoomTypeId.Hatchery })
        {
            world.SetAvailability(Keeper, AvailabilityKind.Room, (byte)room, 1);
        }

        var keeper = new KeeperAI(Keeper, KeeperWorld.Parameters(speed: speed, money: 1000), new SimRandom(7));
        keeper.State.BeginTask(KeeperTask.MineSeam, KeeperTask.Done);
        keeper.State.DigRoomAt = keeper.State.DigRoomAtCurrent = Seam;
        return (world, keeper);
    }

    /// <summary>One turn: the keeper thinks and its marks land. The tiles it marked, in order.</summary>
    private static List<TilePos> Turn(GameSimulation sim, WorldState world, KeeperAI keeper)
    {
        IReadOnlyList<PlayerCommand> commands = keeper.Think(Db, world);
        sim.Tick(new InputFrame(commands));
        return [.. commands.OfType<TagTilesCommand>().Where(c => c.Tagged).SelectMany(c => c.Tiles)];
    }

    private static GameSimulation Simulation(WorldState world)
    {
        return new GameSimulation(Db, world, 1, [new TileTagSystem()]);
    }

    [Fact]
    public void ATurnMarksOneGoldTileForEachStepOfItsAllowanceAndTheNextTurnGoesOn()
    {
        (WorldState world, KeeperAI keeper) = Mining(speed: 4);
        GameSimulation sim = Simulation(world);

        Assert.Equal([new(8, 8), new(9, 8), new(9, 9), new(8, 9)], Turn(sim, world, keeper));
        Assert.Equal([new(7, 9), new(7, 8), new(7, 7), new(8, 7)], Turn(sim, world, keeper));
        Assert.Equal([new(9, 7), new(10, 7), new(10, 8), new(10, 9)], Turn(sim, world, keeper));
    }

    [Theory]
    [InlineData(1, 49)]
    [InlineData(5, 10)]
    public void TheSpiralMarksSevenBySevenTilesAndThenTheTaskIsOver(byte speed, int turns)
    {
        (WorldState world, KeeperAI keeper) = Mining(speed);
        GameSimulation sim = Simulation(world);
        var marked = new List<TilePos>();
        int taken = 0;
        while (keeper.State.Task == KeeperTask.MineSeam)
        {
            marked.AddRange(Turn(sim, world, keeper));
            taken++;
        }

        Assert.Equal((49, turns), (marked.Count, taken));
        Assert.Equal(49, marked.Distinct().Count());
        Assert.All(marked, t => Assert.True(Math.Abs(t.X - Seam.X) <= 3 && Math.Abs(t.Y - Seam.Y) <= 3, $"{t}"));
    }

    [Fact]
    public void PlainRockUsesUpItsStepUnmarked()
    {
        (WorldState world, KeeperAI keeper) = Mining(speed: 9, radius: 0);

        Assert.Equal([Seam], Turn(Simulation(world), world, keeper));
        Assert.Equal(new TilePos(10, 7), keeper.State.DigRoomAtCurrent);
    }

    [Fact]
    public void EveryGoldTilePassedRestartsTheUntagClockMarkedAlreadyOrNot()
    {
        (WorldState world, KeeperAI keeper) = Mining(speed: 1);
        world.Tile(Seam).SetTaggedBy(Keeper, true);
        keeper.State.UntagGoldCounter = 100;

        Assert.Empty(Turn(Simulation(world), world, keeper));
        Assert.Equal(KeeperAI.UntagGoldAfterTicks, keeper.State.UntagGoldCounter);
    }

    /// <summary>A path that ended short of the gold (no bridge over lava, say) leaves the cursor
    /// there. DK2 takes that for a spiral under way: after a finished one it walks a leg of seven
    /// along y and one of eight along x from the cursor, and stops (DK2-191).</summary>
    [Fact]
    public void AfterAFinishedSpiralAPathThatEndedShortMarksFifteenTilesFromItsEnd()
    {
        (WorldState world, KeeperAI keeper) = Mining(speed: 49);
        GameSimulation sim = Simulation(world);
        Turn(sim, world, keeper);
        Assert.Equal(KeeperTask.Decide, keeper.State.Task);
        for (int i = 0; i < world.TileCount; i++)
        {
            world.TileAtIndex(i).SetTaggedBy(Keeper, false);
        }

        keeper.State.BeginTask(KeeperTask.MineSeam, KeeperTask.Done);
        keeper.State.DigRoomAt = new TilePos(28, 28);
        keeper.State.DigRoomAtCurrent = new TilePos(12, 3);
        List<TilePos> marked = Turn(sim, world, keeper);

        Assert.Equal(KeeperTask.Decide, keeper.State.Task);
        Assert.Equal([.. Enumerable.Range(3, 7).Select(y => new TilePos(12, y)),
            .. Enumerable.Range(0, 8).Select(i => new TilePos(12 - i, 10))], marked);
    }
}
