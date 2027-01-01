// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>An Imp leaving state 20 (<c>0x00465FE3</c>-<c>0x00466044</c>) clears the tile it stands on:
/// the walls round it lose their support, and its traps and doors all their health.</summary>
public sealed class AttackedFloorExitTests
{
    private const byte Keeper = 3, Rival = 4;
    private static readonly TilePos Own = new TilePos(5, 6), Attacked = new TilePos(6, 6);
    private static readonly TilePos Wall = new TilePos(6, 5), FarWall = new TilePos(4, 6);

    [Fact]
    public void TheWallsAreReleasedAsTheImpLeavesAndNotAsTheFloorFalls()
    {
        (GameSimulation sim, CreatureState imp) = Start();
        RunWhile(sim, () => sim.World.Tile(Attacked).TerrainId == Dk2TerrainFixture.ClaimedPath);
        Assert.Equal(ImpStates.For(TileWorkKind.AttackTile).Work, imp.Dk2StateId);
        Assert.Equal(Dk2TerrainFixture.ReinforcedWall, sim.World.Tile(Wall).TerrainId);

        RunWhile(sim, () => imp.Dk2StateId == ImpStates.For(TileWorkKind.AttackTile).Work);

        Assert.Equal(Dk2TerrainFixture.Rock, sim.World.Tile(Wall).TerrainId);
        Assert.Equal(Dk2TerrainFixture.ReinforcedWall, sim.World.Tile(FarWall).TerrainId);
    }

    /// <summary>Whoever owns them: the thing walk asks for the class alone.</summary>
    [Theory]
    [InlineData(Keeper)]
    [InlineData(Rival)]
    public void TheTrapAndDoorUnderTheImpLoseAllTheirHealthAndTheOthersKeepIt(byte owner)
    {
        (GameSimulation sim, CreatureState imp) = Start();
        ThingProjection.Place(sim.World, sim.Database, [Trap(Attacked, owner), Trap(Own, Rival), Door(Attacked, owner), Door(Own, Rival)]);
        TrapState[] traps = [.. sim.World.Traps];
        DoorState[] doors = [.. sim.World.Doors];

        RunWhile(sim, () => sim.World.Tile(Attacked).TerrainId == Dk2TerrainFixture.ClaimedPath);
        Assert.All(traps, t => Assert.True(t.Health > 0));
        RunWhile(sim, () => imp.Dk2StateId == ImpStates.For(TileWorkKind.AttackTile).Work);

        Assert.Equal((0, 0), (traps[0].Health, doors[0].Health));
        Assert.True(traps[1].Health > 0 && doors[1].Health > 0);
    }

    /// <summary>State 20 asks for its task and for enemy floor, not who owns it now (<c>0x00465F5C</c>-<c>0x00465FCD</c>):
    /// floor that became the keeper's some other way, which leaves the task alone, is cleared as well.</summary>
    [Fact]
    public void FloorThatBecameTheKeepersUnderTheImpIsClearedToo()
    {
        (GameSimulation sim, CreatureState imp) = Start();
        sim.Tick();
        sim.World.Tile(Attacked).OwnerPlayerId = Keeper;

        RunWhile(sim, () => imp.Dk2StateId == ImpStates.For(TileWorkKind.AttackTile).Work);

        Assert.Equal(Dk2TerrainFixture.Rock, sim.World.Tile(Wall).TerrainId);
    }

    /// <summary>A floor has one holder among a keeper's Imps, so none is still attacking floor another has claimed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneImpOfAKeeperHoldsAnAttackedFloor(bool shoved)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 4; y <= 8; y++)
        {
            for (int x = 4; x <= 10; x++)
            {
                Put(db, world, new TilePos(x, y), Dk2TerrainFixture.ClaimedPath, x < 6 ? Keeper : Rival);
            }
        }

        for (int i = 0; i < 5; i++)
        {
            world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(5, 4 + i));
        }

        var sim = new GameSimulation(db, world, 99, Dk2TerrainFixture.DefaultSystems());
        int attacks = 0;
        var twice = new List<string>();
        for (int i = 0; i < 1500; i++)
        {
            sim.Tick();
            CreatureState[] holders = [.. world.Creatures.Where(c => c.OwnerPlayerId == Keeper && c.TargetTileIndex >= 0
                && c.TargetWork is TileWorkKind.AttackTile or TileWorkKind.Claim && c.Dk2StateId is not 10)];
            attacks += holders.Count(c => c.Dk2StateId == 20);
            foreach (IGrouping<int, CreatureState> g in holders.GroupBy(c => c.TargetTileIndex).Where(g => g.Count() > 1))
            {
                twice.Add($"{i}:{g.Key}:" + string.Join(",", g.Select(c => $"{c.Id}/{c.Dk2StateId}/{c.Tile}")));
            }

            if (shoved && i % 7 == 0 && holders.FirstOrDefault(c => c.Dk2StateId == 20) is { } attacker)
            {
                attacker.PosX -= 4096;
            }
        }

        Assert.True(attacks > 20, $"attacks {attacks}");
        Assert.True(twice.Count == 0, twice.Count + " " + string.Join(" | ", twice.Take(8)));
    }

    private static TrapThing Trap(TilePos at, byte owner)
    {
        return new TrapThing(new byte[16]) { X = at.X, Y = at.Y, TrapId = Dk2TerrainFixture.SentryTrapId, PlayerId = owner, NumberOfShots = 1 };
    }

    private static DoorThing Door(TilePos at, byte owner)
    {
        return new DoorThing(new byte[20]) { X = at.X, Y = at.Y, DoorId = 1, PlayerId = owner, Unknown_0011 = new byte[3] };
    }

    private static void RunWhile(GameSimulation sim, Func<bool> condition)
    {
        int ticks = 0;
        while (condition())
        {
            Assert.True(ticks++ < 100);
            sim.Tick();
        }
    }

    private static (GameSimulation Sim, CreatureState Imp) Start()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[13] = new CreatureAnimationTiming { ResourceType = 6, Flags = CreatureAnimationFlags.Present, FrameCount = 11, FramesPerSecond = 20 };
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.ImpCreatureId ? c with { ArtSlots = art } : c),
            basis.Variables, basis.KeeperSpells.Values, traps: basis.Traps.Values, doors: basis.Doors.Values,
            objects: basis.Objects.Values, shots: basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [0, PlayerIds.Neutral, Keeper, Rival]);
        Put(db, world, Own, Dk2TerrainFixture.ClaimedPath, Keeper);
        Put(db, world, Attacked, Dk2TerrainFixture.ClaimedPath, Rival);
        Put(db, world, Wall, Dk2TerrainFixture.ReinforcedWall, Rival);
        Put(db, world, FarWall, Dk2TerrainFixture.ReinforcedWall, Rival);
        world.Tile(Attacked).Health = 300;
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, Attacked);
        imp.TargetWork = TileWorkKind.AttackTile;
        imp.TargetTileIndex = world.TileIndex(Attacked);
        imp.Dk2StateId = ImpStates.For(TileWorkKind.AttackTile).Work;
        imp.StateEnteredTick = -1;
        imp.TimerTicks = 2;
        imp.ActionArtSlot = 13;
        imp.ActionAnimationRate = 1862;
        imp.ActionAnimationFlags = ActionAnimationFlags.Loop;
        return (new GameSimulation(db, world, 99, [new ImpTaskSystem(), new TileWorkSystem()]), imp);
    }

    private static void Put(GameDatabase db, WorldState world, TilePos at, byte terrain, byte owner)
    {
        world.Tile(at) = new TileState { TerrainId = terrain, OwnerPlayerId = owner, Health = db.TerrainById(terrain).MaxHealth };
    }
}
