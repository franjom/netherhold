// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q1041: a shot shows the trap's firing art until its clip has run through (<c>0x004A8314</c>, <c>0x004A8C6B</c>).</summary>
public sealed class TrapFiringClipTests
{
    private const int Fired = 20;

    /// <summary>The Spike Trap's 30 frames at 30 a second: 0x400 of 0x1000 an update, so the updates of turns 20 to 23 step
    /// it and the one of turn 24 puts the plain slab back, whose art starts then.</summary>
    [Fact]
    public void TheClipRunsThroughOnceAndTheRestingArtComesBack()
    {
        (WorldView view, GameSimulation game, TrapState trap) = Open(Trap(30, 30));
        Assert.Equal((AssetRef.ForTrap("Trap"), null), Drawn(view, game, trap, Fired - 1));
        Shoot(trap, Fired);
        for (int turn = Fired; turn < Fired + 4; turn++)
        {
            Assert.Equal((AssetRef.ForTrapFiring("Trap"), new GameTick(Fired)), Drawn(view, game, trap, turn));
        }

        Assert.Equal((AssetRef.ForTrap("Trap"), new GameTick(Fired + 4)), Drawn(view, game, trap, Fired + 4));
        Assert.Equal((AssetRef.ForTrap("Trap"), new GameTick(Fired + 4)), Drawn(view, game, trap, Fired + 90));
    }

    /// <summary>The numbers of the shipped traps: 35, 16, 60, 99 and 40 frames.</summary>
    [Theory]
    [InlineData(35, 30, 5)]
    [InlineData(16, 60, 2)]
    [InlineData(60, 45, 6)]
    [InlineData(99, 30, 14)]
    [InlineData(40, 20, 8)]
    [InlineData(0, 0, 0)]
    public void AClipTakesItsLengthInTurns(int frames, int framesPerSecond, int turns)
    {
        Assert.Equal(turns, TrapFiringClip.Turns(Trap(frames, framesPerSecond)));
    }

    /// <summary>A shot while the art is up does not start it again (<c>0x004A832F</c>), nor does one in the turn whose update
    /// takes it down; the next one does.</summary>
    [Fact]
    public void AShotDuringTheClipDoesNotStartItAgain()
    {
        (WorldView view, GameSimulation game, TrapState trap) = Open(Trap(40, 20));
        Shoot(trap, Fired);
        Assert.Equal(new GameTick(Fired), Drawn(view, game, trap, Fired).Started);
        Shoot(trap, Fired + 4);
        Assert.Equal((AssetRef.ForTrapFiring("Trap"), new GameTick(Fired)), Drawn(view, game, trap, Fired + 4));
        Shoot(trap, Fired + 8);
        Assert.Equal((AssetRef.ForTrap("Trap"), new GameTick(Fired + 8)), Drawn(view, game, trap, Fired + 8));
        Shoot(trap, Fired + 12);
        Assert.Equal((AssetRef.ForTrapFiring("Trap"), new GameTick(Fired + 12)), Drawn(view, game, trap, Fired + 12));
    }

    /// <summary>A firing art that is no clip goes in the update that installed it; flag 0x200 keeps a clip up.</summary>
    [Fact]
    public void AStillArtNeverShowsAndAKeptOneStays()
    {
        (WorldView view, GameSimulation game, TrapState trap) = Open(Trap(30, 30, type: 5));
        Shoot(trap, Fired);
        Assert.Equal(AssetRef.ForTrap("Trap"), Drawn(view, game, trap, Fired).Mesh);

        (view, game, trap) = Open(Trap(30, 30, flags: 0x200));
        Shoot(trap, Fired);
        Assert.Equal(AssetRef.ForTrapFiring("Trap"), Drawn(view, game, trap, Fired + 500).Mesh);
    }

    /// <summary>The shipped Spike Trap: the resting art has no spikes, the firing art is the clip that has them.</summary>
    [InstallFact]
    public void TheShippedSpikeTrapShowsItsSpikes()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        TrapDef spikes = database.Traps.Values.Single(value => value.Name == "Spike Trap");
        Assert.Equal((30, 30), (spikes.FiringFrames, spikes.FiringFramesPerSecond));
        Assert.Equal(0, TrapFiringClip.Turns(database.Traps[1]));
        ArtEntry[] entries = [.. ArtSourceMap.ForDatabase(database, Dk2ArtCatalogue.Load(Dk2InstallGate.Path))];
        Assert.Equal("TRAP_SPIKES_NOSPIKES", entries.Single(value => value.Reference == AssetRef.ForTrap("Spike Trap")).Source?.Name);
        Assert.Equal("Trap_spikes(activated)", entries.Single(value => value.Reference == AssetRef.ForTrapFiring("Spike Trap")).Source?.Name);
    }

    private static (AssetRef Mesh, GameTick? Started) Drawn(WorldView view, GameSimulation game, TrapState trap, int afterTurn)
    {
        while (game.World.CurrentTick.Value <= afterTurn)
        {
            game.Tick();
        }

        StructureView drawn = view.Structures(game.World).Single(value => value.Id == new StructureId(StructureKind.Trap, trap.Id));
        Assert.True(drawn.PlaysAnimation);
        return (drawn.Mesh, drawn.AnimationStartedAt);
    }

    private static void Shoot(TrapState trap, int turn)
    {
        trap.RechargeAt = turn + SimulationTiming.TicksPerSecond;
    }

    private static TrapDef Trap(int frames, int framesPerSecond, uint flags = 0, byte type = 6)
    {
        return new TrapDef()
        {
            Name = "Trap", TrapId = 1, Health = 100, GoldCost = 0, ManufactureRequired = 0, ShotTypeId = 13, ManaUpkeepPerSecond = 0,
            RechargeSecondsRaw = Fp32.One, Flags = flags,
            FiringArtType = type, FiringFrames = (ushort)frames, FiringFramesPerSecond = (ushort)framesPerSecond,
        };
    }

    private static (WorldView View, GameSimulation Game, TrapState Trap) Open(TrapDef definition)
    {
        GameDatabase database = PressFixture.Database([], [], [definition]);
        WorldState world = PressFixture.World(database);
        ThingProjection.Place(world, database, [new TrapThing(new byte[16]) { X = 2, Y = 2, TrapId = 1, PlayerId = PressFixture.Keeper.Value, NumberOfShots = 1 }]);
        world.Tile(2, 2).SetExploredBy(PressFixture.Keeper.Value);
        return (new WorldView(database, PressFixture.Keeper), new GameSimulation(database, world, 1, systems: []), world.Traps.Single());
    }
}
