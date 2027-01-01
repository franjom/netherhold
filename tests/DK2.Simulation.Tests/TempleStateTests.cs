// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The Temple's states 101–107 (temple-states.md, ADR-0403).</summary>
public class TempleStateTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Vampire = Dk2TerrainFixture.VampireCreatureId;

    /// <summary>A Vampire with the prayer's art (slot 23) and the shipped step, 1257 ahead.</summary>
    private static GameDatabase Db(bool art = true)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 20, FramesPerSecond = 20 };
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        if (art)
        {
            slots[TempleStep.PrayerArtSlot] = clip;
        }

        return new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Vampire ? c with { ArtSlots = slots, PrayerStepY = -1257, SoundCategory = "CREATURE_VAMPIRE" } : c),
            basis.Variables, basis.KeeperSpells.Values, objects: basis.Objects.Values, shots: basis.Shots.Values);
    }

    /// <summary>A square Temple of the keeper's from (1,1); a 5×5 one has a 3×3 pool.</summary>
    private static WorldState World(GameDatabase db, int size)
    {
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        for (int y = 1; y <= size; y++)
        {
            for (int x = 1; x <= size; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Temple), Keeper);
            }
        }

        return world;
    }

    private static GameSimulation Simulation(GameDatabase db, WorldState world, int seed = 42)
    {
        return new GameSimulation(db, world, seed: (ulong)seed, [new CreatureMovementSystem(), new CreatureJobSystem()]);
    }

    private static CreatureState Worshipper(GameDatabase db, WorldState world, TilePos at, int state = TempleStep.EnteringState)
    {
        CreatureState it = world.SpawnCreature(db, Vampire, Keeper, at);
        Dk2TerrainFixture.SetKnownIdentities(world);
        it.CurrentJob = JobType.Praying;
        StatePlacement.As(it, CreatureActivity.AtWork);
        StatePlacement.Place(it, state);
        it.HeldPlace = new RoomPlace((at.Y * world.Width) + at.X, RoomCapacityRules.Units);   // the enter hook's claim
        return it;
    }


    [Fact]
    public void AWorshipperChoosesASpotFacesTheCentrePraysAndChoosesAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3));

        HashSet<int> seen = TestWorld.WatchCreatureStates(Simulation(db, world), it, 30 * SimulationTiming.TicksPerSecond);

        // 101 is left on the first turn, before the first sample.
        Assert.Superset(new HashSet<int> { TempleStep.ChoosingState, TempleStep.FacingState, TempleStep.PrayingState }, seen);
        Assert.Equal(JobType.Praying, it.CurrentJob);
    }

    [Fact]
    public void TheWorshipperFacesTheRoomsCentreToPray()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        GameSimulation sim = Simulation(db, world);
        for (int i = 0; i < 200 && it.Dk2StateId != TempleStep.PrayingState; i++)
        {
            sim.Tick();
        }

        // West of the centre (3,3), so it faces east.
        Assert.Equal(TempleStep.PrayingState, it.Dk2StateId);
        Assert.Equal(0x200, it.Heading);
    }

    /// <summary>A worshipper that stays on its tile walks back to the stand point a quarter tile out before it prays
    /// again (<c>0x00472BE3</c>-<c>0x00472C98</c>, Q1482): the prayer's step of 1257 never adds up.</summary>
    [Fact]
    public void EveryPrayerOnOneTileStartsFromTheSameStandPoint()
    {
        const int quarter = 0x400, arrival = 0xA0;
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        GameSimulation sim = Simulation(db, world);
        int onTheSameTile = 0;
        TilePos last = default;
        for (int i = 0; i < 6000 && onTheSameTile < 8; i++)
        {
            int before = it.Dk2StateId;
            sim.Tick();
            if (it.Dk2StateId != TempleStep.PrayingState || before == TempleStep.PrayingState)
            {
                continue;
            }

            bool again = it.Tile == last;
            last = it.Tile;
            if (!again)
            {
                continue;   // it came from a neighbour, and a walk may end short of its point
            }

            onTheSameTile++;
            int cx = CreatureState.CentreOf(it.Tile.X), cy = CreatureState.CentreOf(it.Tile.Y);
            int outward = Bearing.Of(cx - CreatureState.CentreOf(3), cy - CreatureState.CentreOf(3));
            Assert.InRange(it.PosX - cx - ((TrapRules.Sine(outward) * quarter) >> 16), -arrival, arrival);
            Assert.InRange(it.PosY - cy + ((TrapRules.Cosine(outward) * quarter) >> 16), -arrival, arrival);
        }

        Assert.Equal(8, onTheSameTile);
    }

    [Fact]
    public void ThePrayerIsActionTwentySevenTwoOrThreeMorePlays_AndWithoutItsArtThereIsNone()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);
        for (int i = 0; i < 200 && it.Dk2StateId != TempleStep.PrayingState; i++)
        {
            sim.Tick();
        }

        CreatureDef vampire = db.CreatureById(Vampire);
        SimEvent pray = Assert.Single(sink.Events, e => e.Kind == "temple_pray");
        int count = int.Parse(pray.Detail.Split(' ')[1]["count=".Length..]);
        Assert.InRange(count, 2, 3);
        Assert.Equal(sim.World.CurrentTick.Value - 1 + AnimationTimingRules.CountedHoldTicks(vampire, TempleStep.PrayerArtSlot, count),
            it.ActionUntilTick);

        GameDatabase bare = Db(art: false);
        WorldState world2 = World(bare, 5);
        CreatureState plain = Worshipper(bare, world2, new TilePos(1, 3), TempleStep.ChoosingState);
        var sink2 = new ListEventSink();
        GameSimulation sim2 = Simulation(bare, world2);
        sim2.ObserveWith(sink2);
        for (int i = 0; i < 200 && plain.Dk2StateId != TempleStep.PrayingState; i++)
        {
            sim2.Tick();
        }

        Assert.DoesNotContain(sink2.Events, e => e.Kind == "temple_pray");
    }

    [Fact]
    public void WhenThePrayerEndsTheWorshipperStepsItsPrayerStepAheadAndChoosesAgain()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.PrayingState);
        it.Heading = 0x200;   // east, into the rim tile's own row
        (it.WaitPosX, it.WaitPosY) = (it.PosX, it.PosY);
        it.ActionUntilTick = 0;
        int x = it.PosX;

        new GameSimulation(db, world, seed: 1, [new CreatureJobSystem()]).Tick();

        Assert.Equal(TempleStep.ChoosingState, it.Dk2StateId);
        Assert.Equal(x + ((TrapRules.Sine(0x200) * 1257) >> 16), it.PosX);
    }

    [Fact]
    public void TheStepIsTakenEvenIntoThePool_DK2sTileTestComparesItsOwnTileWithItself()
    {
        GameDatabase db = Db() is var d ? new GameDatabase(d.Terrain.Values, d.Rooms.Values,
            d.Creatures.Values.Select(c => c.CreatureId == Vampire ? c with { PrayerStepY = -4096 } : c),
            d.Variables, d.KeeperSpells.Values, objects: d.Objects.Values, shots: d.Shots.Values) : null!;
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.PrayingState);
        it.Heading = 0x200;   // east: (2,3) is the pool
        (it.WaitPosX, it.WaitPosY) = (it.PosX, it.PosY);

        new GameSimulation(db, world, seed: 1, [new CreatureJobSystem()]).Tick();

        Assert.Equal(TempleStep.ChoosingState, it.Dk2StateId);
        Assert.Equal(new TilePos(2, 3), it.Tile);
    }

    [Fact]
    public void AWorshipperMovedDuringItsPrayerGoesBackTo101AndEndsThePrayer()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.PrayingState);
        it.ActionUntilTick = long.MaxValue;
        (it.WaitPosX, it.WaitPosY) = (it.PosX - 100, it.PosY);
        it.StateEnteredTick = -5;

        new GameSimulation(db, world, seed: 1, [new CreatureJobSystem()]).Tick();

        Assert.Equal(TempleStep.EnteringState, it.Dk2StateId);
        Assert.Equal(0, it.ActionUntilTick);
    }

    [Fact]
    public void ASecondCreatureOnTheTileSendsTheChooserToAFreeRimNeighbour()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState first = Worshipper(db, world, new TilePos(1, 3), TempleStep.PrayingState);
        first.ActionUntilTick = long.MaxValue;
        (first.WaitPosX, first.WaitPosY) = (first.PosX, first.PosY);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        GameSimulation sim = Simulation(db, world);

        for (int i = 0; i < 100 && it.Dk2StateId != TempleStep.FacingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(TempleStep.FacingState, it.Dk2StateId);
        Assert.Contains(it.Tile, new[] { new TilePos(1, 2), new TilePos(1, 4) });   // never the pool at (2,3)
    }

    /// <summary>A creature the hand holds is off its old tile's thing list (0x004BC687), so 103's shared-tile
    /// test must not see it: with it the only other creature on the tile, the chooser follows its own
    /// <c>random(100)</c> and stays, it does not leave merely because of the held creature (Q1483, records
    /// 0x00472AC0 and 0x00472D30).</summary>
    [Fact]
    public void ASecondCreatureHeldInTheHandDoesNotSendTheChooserToANeighbour()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState held = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        held.InHand = true;   // lifted by the hand: off the tile's thing list, its tile kept, the job pass passes it by
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        GameSimulation sim = Simulation(db, world, seed: 5);

        // Demonstrate the actual draw rather than assume a seed: on its first turn (tick 1) the chooser is the
        // simulation's only Rng consumer, so its random(100) is the stream's first draw; above 35 it stays.
        var peek = SimRandom.Restore(sim.Rng.SaveState());
        int stayDraw = peek.NextInt(100);
        Assert.True(stayDraw > TempleStep.StayAbove, $"precondition: first draw {stayDraw} must stay above 35");

        for (int i = 0; i < 100 && it.Dk2StateId != TempleStep.FacingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(TempleStep.FacingState, it.Dk2StateId);
        Assert.Equal(new TilePos(1, 3), it.Tile);   // original: (1,4), the held creature counted on its tile
    }

    /// <summary>104's shared-tile test walks the tile's own thing list (0x00472D63-0x00472D8E), which the hand
    /// emptied: a held creature must not send the worshipper back to 103 (Q1483, record 0x00472D30).</summary>
    [Fact]
    public void ASecondCreatureHeldInTheHandDoesNotSendTheFaceBackTo103()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState held = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        held.InHand = true;
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.FacingState);
        GameSimulation sim = Simulation(db, world);

        for (int i = 0; i < 100 && it.Dk2StateId != TempleStep.PrayingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(TempleStep.PrayingState, it.Dk2StateId);   // original: 103 at once, then it prays at (1,4)
        Assert.Equal(new TilePos(1, 3), it.Tile);
    }

    /// <summary>103's free-tile search asks "no creature on it" of each neighbour (0x004E50F0), and the hand's
    /// unlinked creature is not on the tile any more: the search must accept the tile it was lifted from
    /// (Q1483, record 0x004E50F0). Demonstrated draws: the first walks to a neighbour, the second's rotation
    /// reaches the held one's tile (south) before the free northern rim.</summary>
    [Fact]
    public void TheFreeTileSearchAcceptsTheTileASecondCreatureWasLiftedFrom()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState held = Worshipper(db, world, new TilePos(1, 4), TempleStep.ChoosingState);
        held.InHand = true;
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        GameSimulation sim = Simulation(db, world, seed: 3);

        // Demonstrate the actual draws rather than assume a seed: the chooser is the simulation's only Rng
        // consumer, so its random(100) and the search's random(4) are the stream's first two draws.
        var peek = SimRandom.Restore(sim.Rng.SaveState());
        int stayDraw = peek.NextInt(100);
        int rotation = peek.NextInt(4);
        Assert.True(stayDraw <= TempleStep.StayAbove, $"precondition: first draw {stayDraw} must walk to a neighbour");
        Assert.True(rotation is 1 or 2, $"precondition: rotation {rotation} must reach the southern rim first");

        for (int i = 0; i < 100 && it.Dk2StateId != TempleStep.FacingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(TempleStep.FacingState, it.Dk2StateId);
        Assert.Equal(new TilePos(1, 4), it.Tile);   // original: (1,2), the search rejected (1,4) as occupied by the held creature
    }

    /// <summary>The drop lands the creature in the next turn's sweep with LandingPending still set (ADR-0831):
    /// that creature is not in the hand (InHand false), it stays on the tile's thing list, and all three
    /// Temple tests must count it, exactly as the on-ground control does. HandRules.IsHeld would also skip it;
    /// InHand does not (Q1483, record 0x004BC710).</summary>
    [Fact]
    public void ADroppedLandingPendingCreatureStillOccupiesItsTile()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        // 103: the landing-pending creature is the sole other occupant, and sends the chooser to a rim
        // neighbour; wrongly excluding it would leave the chooser on its own tile (seed 5 stays above 35).
        CreatureState landing = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        landing.LandingPending = true;
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        Assert.False(landing.InHand);                  // dropped: not in the hand any more
        Assert.True(HandRules.IsHeld(landing));        // IsHeld still covers the fall, so the fix must not use it
        Assert.True(it.Tile == landing.Tile);
        GameSimulation sim = Simulation(db, world, seed: 5);
        var peek = SimRandom.Restore(sim.Rng.SaveState());
        int stayDraw = peek.NextInt(100);
        Assert.True(stayDraw > TempleStep.StayAbove, $"precondition: first draw {stayDraw} must stay above 35");

        for (int i = 0; i < 100 && it.Dk2StateId != TempleStep.FacingState; i++)
        {
            sim.Tick();
        }

        Assert.Equal(TempleStep.FacingState, it.Dk2StateId);
        Assert.Contains(it.Tile, new[] { new TilePos(1, 2), new TilePos(1, 4) });

        // 104: the same creature sends the worshipper back to 103 at once, before any prayer could finish
        // and cycle it back to 103 on its own.
        WorldState world2 = World(db, 5);
        CreatureState landing2 = Worshipper(db, world2, new TilePos(1, 3), TempleStep.ChoosingState);
        landing2.LandingPending = true;
        CreatureState facing = Worshipper(db, world2, new TilePos(1, 3), TempleStep.FacingState);
        GameSimulation sim2 = Simulation(db, world2);
        sim2.Tick();

        Assert.Equal(TempleStep.ChoosingState, facing.Dk2StateId);

        // free-tile search: it blocks (1,4); seed 3's rotation reaches (1,4) first, so the block is the only
        // thing that sends the search to (1,2).
        WorldState world3 = World(db, 5);
        CreatureState blocking = Worshipper(db, world3, new TilePos(1, 4), TempleStep.ChoosingState);
        blocking.LandingPending = true;
        CreatureState chooser = Worshipper(db, world3, new TilePos(1, 3), TempleStep.ChoosingState);
        GameSimulation sim3 = Simulation(db, world3, seed: 3);
        var peek3 = SimRandom.Restore(sim3.Rng.SaveState());
        int stayDraw3 = peek3.NextInt(100);
        int rotation3 = peek3.NextInt(4);
        Assert.True(stayDraw3 <= TempleStep.StayAbove, $"precondition: first draw {stayDraw3} must walk to a neighbour");
        Assert.True(rotation3 is 1 or 2, $"precondition: rotation {rotation3} must reach the southern rim first");

        for (int i = 0; i < 100 && chooser.Dk2StateId != TempleStep.FacingState; i++)
        {
            sim3.Tick();
        }

        Assert.Equal(TempleStep.FacingState, chooser.Dk2StateId);
        Assert.Equal(new TilePos(1, 2), chooser.Tile);
    }

    /// <summary>101 on the pool (temple-states.md §3): the creature is the offering, as DK2's
    /// 101 makes it (<c>0x004F1600</c>), whatever the recipe says.</summary>
    [Fact]
    public void OnThePoolA101WorshipperIsTheOffering()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(3, 3));
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        sim.Run(2);

        Assert.Null(world.CreatureById(it.Id));
        Assert.Contains(sink.Events, e => e.Kind == "sacrificed_in_pool" && e.Detail.Contains($"creature={it.Id} "));
        Assert.Equal(1, Assert.Single(world.TempleSacrifices).Count);
    }

    [Fact]
    public void ATempleRebuiltUnderItsHoldersSendsThemTo107AndBackThrough101()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.PrayingState);
        it.ActionUntilTick = long.MaxValue;
        (it.WaitPosX, it.WaitPosY) = (it.PosX, it.PosY);
        GameSimulation sim = Simulation(db, world);
        sim.Tick();

        // A new tile joins the Temple, which stamps the rebuilt room (0x004E4480's slot +0x09).
        RoomRules.Place(db, ref world.Tile(6, 3), db.Room(RoomTypeId.Temple), Keeper);
        SlabChain.Changed(world, db, (3 * world.Width) + 6, Dk2TerrainFixture.ClaimedPath, Keeper);
        HashSet<int> seen = TestWorld.WatchCreatureStates(sim, it, 4);

        Assert.Contains(TempleStep.ReturningState, seen);
        Assert.Contains(TempleStep.EnteringState, seen);
        Assert.Equal(JobType.Praying, it.CurrentJob);
    }

    [Fact]
    public void In107OffAnyTempleOfItsOwnTheCreatureGoesIdle()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(8, 8), TempleStep.ReturningState);
        it.HeldPlace = RoomPlace.None;

        Simulation(db, world).Run(3);

        Assert.Equal(JobType.None, it.CurrentJob);
    }

    [Fact]
    public void ASummonedCreatureClaimsAPlaceAndWalksToARimTileThenIdles()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = world.SpawnCreature(db, Vampire, Keeper, new TilePos(1, 3));
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(new ListEventSink());
        var summon = new GameSimulation(db, world, seed: 1, [new SummonProbe(it)]);
        summon.Tick();
        Assert.Equal(TempleStep.SummonedState, it.Dk2StateId);
        Assert.True(it.HeldPlace.IsHeld);

        for (int i = 0; i < 20 * SimulationTiming.TicksPerSecond && it.Dk2StateId != CreatureStateMachine.Idle; i++)
        {
            sim.Tick();
        }

        // Off the pool, on a rim tile; the job ended when the walk began (its resume is 1).
        Assert.Equal(CreatureStateMachine.Idle, it.Dk2StateId);
        RoomInstance temple = RoomIndex.Build(world, db).Single();
        Assert.True(temple.Contains((it.Tile.Y * world.Width) + it.Tile.X));
        Assert.False(AutoFurnitureRules.IsFloorSlot(world, temple, (it.Tile.Y * world.Width) + it.Tile.X));
        Assert.Equal(JobType.None, it.CurrentJob);
    }

    private sealed class SummonProbe : ISimulationSystem
    {
        private readonly CreatureState _creature;

        public SummonProbe(CreatureState creature)
        {
            _creature = creature;
        }

        public string Name
        {
            get
            {
                return "Probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            if (_creature.Dk2StateId != TempleStep.SummonedState)
            {
                TempleStep.Summon(context, Name, _creature);
            }
        }
    }

    [Fact]
    public void SummonedRouteDoesNotCrossThePoolBoundary()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = world.SpawnCreature(db, Vampire, Keeper, new TilePos(3, 3));
        var summon = new GameSimulation(db, world, seed: 1, [new SummonProbe(it)]);
        summon.Tick();
        Assert.Equal(TempleStep.SummonedState, it.Dk2StateId);
        Simulation(db, world).Tick();
        Assert.Equal(CreatureStateMachine.Idle, it.Dk2StateId);
        Assert.Equal(new TilePos(3, 3), it.Tile);
    }

    private static ThingSoundRequest[] Sounds(ListEventSink sink)
    {
        return [.. sink.Events.Where(e => e.ThingSound.HasValue).Select(e => e.ThingSound!.Value)];
    }

    /// <summary>State 104 (<c>0x00472D30</c>) requests <c>0xD4</c> with the worshipper's handle when action 27 begins
    /// (it has the prayer art); without the art there is neither action nor sound.</summary>
    [Fact]
    public void ThePrayerBeginsWithD4InTheWorshippersCategoryAndNothingWithoutItsArt()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(1, 3), TempleStep.ChoosingState);
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);
        for (int i = 0; i < 200 && it.Dk2StateId != TempleStep.PrayingState; i++)
        {
            sim.Tick();
        }

        ThingSoundRequest sound = Assert.Single(Sounds(sink));
        Assert.Equal(ThingSoundEvent.Prayed, sound.Event);
        Assert.Equal((ushort)0xD4, (ushort)sound.Event);
        Assert.Equal("CREATURE_VAMPIRE", sound.Category);
        Assert.Equal(SoundSourceId.Of(new CreatureId(it.Id)), sound.Source);
        Assert.Equal(new FpPosition3(new Fp32(it.PosX), new Fp32(it.PosY), new Fp32(it.PosZ)), sound.Position);
        Assert.True(sound.Voiced);

        GameDatabase bare = Db(art: false);
        WorldState world2 = World(bare, 5);
        CreatureState plain = Worshipper(bare, world2, new TilePos(1, 3), TempleStep.ChoosingState);
        var sink2 = new ListEventSink();
        GameSimulation sim2 = Simulation(bare, world2);
        sim2.ObserveWith(sink2);
        for (int i = 0; i < 200 && plain.Dk2StateId != TempleStep.PrayingState; i++)
        {
            sim2.Tick();
        }

        Assert.Empty(Sounds(sink2));
    }

    /// <summary>State 101 (<c>0x00472930</c>) requests <c>0xE2</c> with the creature's handle at its position as it is
    /// offered in the pool, before the creature goes. DK2 enters 101 for a creature dropped on the pool after its
    /// stun; ours offers it at the drop through the same routine, so the hand's offering sounds at the drop (a
    /// timing deviation).</summary>
    [Fact]
    public void OfferingACreatureInThePoolRequestsE2AtItBeforeItGoes()
    {
        GameDatabase db = Db();
        WorldState world = World(db, 5);
        CreatureState it = Worshipper(db, world, new TilePos(3, 3));
        // The pool's floor is 0, a tile below the ordinary floor it was placed on: the first physical pass
        // drops it one step of gravity (0x004B2030, Q795) before the offering's sound.
        int fall = unchecked((byte)db[VariableTypeId.GravityConstant]) * 0x100 / 16;
        var at = new FpPosition3(new Fp32(it.PosX), new Fp32(it.PosY), new Fp32(it.PosZ - fall));
        var sink = new ListEventSink();
        GameSimulation sim = Simulation(db, world);
        sim.ObserveWith(sink);

        sim.Run(2);

        Assert.Null(world.CreatureById(it.Id));
        ThingSoundRequest sound = Assert.Single(Sounds(sink));
        Assert.Equal(ThingSoundEvent.Sacrificed, sound.Event);
        Assert.Equal((ushort)0xE2, (ushort)sound.Event);
        Assert.Equal("CREATURE_VAMPIRE", sound.Category);
        Assert.Equal(SoundSourceId.Of(new CreatureId(it.Id)), sound.Source);
        Assert.Equal(at, sound.Position);
        Assert.True(sound.Voiced);
    }
}
