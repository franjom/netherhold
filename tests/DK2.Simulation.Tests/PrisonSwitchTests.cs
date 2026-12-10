// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The keeper's Prison switch (action <c>0x7C</c>, <c>0x00514280</c>) and the lock toggle it shares
/// with the jail break, <c>Prison_ToggleDoor</c> (<c>0x004E3680</c>): OpenKeeper #1524 and #1527.</summary>
public sealed class PrisonSwitchTests
{
    private const byte Keeper = 4;
    private const byte Rival = 5;

    // A 5x5 Prison at (4..8, 2..6), placed row-major, so its door (and the Door Bar) is (5, 2): JailBreakTests.
    private static readonly TilePos Door = new TilePos(5, 2);
    private static readonly TilePos Cell = new TilePos(6, 4);

    private static (GameDatabase, WorldState) World(int size = 5)
    {
        GameDatabase db = Dk2TerrainFixture.WalledPrisonDatabase();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y <= 8; y++)
        {
            for (int x = 1; x <= 12; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = Keeper;
            }
        }

        for (int y = 2; y < 2 + size; y++)
        {
            for (int x = 4; x < 4 + size; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Prison), Keeper);
            }
        }

        return (db, world);
    }

    private static (GameSimulation, ListEventSink) Simulation(GameDatabase db, WorldState world)
    {
        var sim = new GameSimulation(db, world, seed: 42, [new PrisonSwitchSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        return (sim, sink);
    }

    private static RoomInstance Prison(GameDatabase db, WorldState world)
    {
        return RoomIndex.RoomAt(world, db, (Cell.Y * world.Width) + Cell.X)!;
    }

    private static ThingSoundRequest[] Sounds(ListEventSink sink)
    {
        return [.. sink.Events.Where(e => e.ThingSound.HasValue).Select(e => e.ThingSound!.Value)];
    }

    private static PlayerMessageKind[] Messages(WorldState world)
    {
        return [.. world.Messages.Entries.Where(m => m.PlayerId == Keeper).Select(m => m.Kind)];
    }

    [Fact]
    public void TheSwitchLocksABuiltPrisonThenUnlocksIt_WithMessages62And63AndSoundsE9AndEa()
    {
        (GameDatabase db, WorldState world) = World();
        Assert.True(PrisonRules.IsActivated(world, Prison(db, world)));   // a Prison is built unlocked
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new TogglePrisonCommand(Keeper, Door)));
        Assert.False(PrisonRules.IsActivated(world, Prison(db, world)));
        // The lock's 0xE9, then the bar's state 47 asking 0xE8 on the same voice (0x004A38E9).
        Assert.Equal([ThingSoundEvent.DoorLocked, ThingSoundEvent.DoorClosed], Sounds(sink).Select(r => r.Event));
        ThingSoundRequest locked = Sounds(sink)[0];
        Assert.Equal((ThingSoundEvent.DoorLocked, "ROOM_PRISON"), (locked.Event, locked.Category));
        Assert.Equal(new SoundSourceId(SoundSourceKind.Room, Prison(db, world).TileIndices[0]), locked.Source);
        Assert.Equal((CreatureState.CentreOf(Door.X), CreatureState.CentreOf(Door.Y)), (locked.Position.X.Raw, locked.Position.Y.Raw));

        sim.Tick(InputFrame.Of(new TogglePrisonCommand(Keeper, Door)));
        Assert.True(PrisonRules.IsActivated(world, Prison(db, world)));
        Assert.Equal([ThingSoundEvent.DoorUnlocked, ThingSoundEvent.DoorOpened], Sounds(sink).Skip(2).Select(r => r.Event));
        // The unlock message frees the lock message first (0x004C53F0): only the latest stands.
        Assert.Equal([PlayerMessageKind.PrisonUnlocked], Messages(world));
    }

    [Fact]
    public void LockingAnOpenDoorShutsIt_AndEitherWayClearsTheBrokenMark()
    {
        (GameDatabase db, WorldState world) = World();
        JailBreakRules.DoorOf(world, Prison(db, world)) |= (byte)(JailBreakRules.Open | JailBreakRules.Broken);
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new TogglePrisonCommand(Keeper, Door)));

        Assert.Equal(0, JailBreakRules.DoorOf(world, Prison(db, world)));
        // 0x004E35C0 shuts the door (0xE8) before the lock's own sound (0xE9), then the bar's state 47 asks 0xE8 again.
        Assert.Equal([ThingSoundEvent.DoorClosed, ThingSoundEvent.DoorLocked, ThingSoundEvent.DoorClosed], Sounds(sink).Select(r => r.Event));
        Assert.All(Sounds(sink), r => Assert.Equal("ROOM_PRISON", r.Category));
    }

    [Fact]
    public void UnlockingALockedDoorAlsoClearsTheBrokenMark_AndLeavesItShut()
    {
        (GameDatabase db, WorldState world) = World();
        JailBreakRules.DoorOf(world, Prison(db, world)) = JailBreakRules.Broken;
        (GameSimulation sim, ListEventSink _) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new TogglePrisonCommand(Keeper, Door)));

        Assert.Equal(JailBreakRules.Activated, JailBreakRules.DoorOf(world, Prison(db, world)));
    }

    /// <summary>With no door tile <c>0x004E32C0</c> leaves the Door Bar at tile (0, 0) (<c>0x004E32EB</c>-<c>0x004E32F1</c>),
    /// so the possessed Pick Lock still unlocks the room, its sound at that tile.</summary>
    [Fact]
    public void APrisonWithNoDoorStillUnlocks_ItsBarAtTheMapsFirstTile()
    {
        (GameDatabase db, WorldState world) = World(size: 2);
        RoomInstance small = RoomIndex.RoomAt(world, db, (2 * world.Width) + 4)!;
        Assert.Equal(-1, JailBreakRules.DoorTile(world, small));
        JailBreakRules.DoorOf(world, small) = 0;
        var sim = new GameSimulation(db, world, seed: 42, [new PossessionSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        sim.Tick(InputFrame.Of(new OpenPossessedPrisonCommand(Keeper, new TilePos(4, 2))));

        Assert.True(PrisonRules.IsActivated(world, small));
        Assert.Equal([PlayerMessageKind.PrisonUnlocked], Messages(world));
        // 0x00514444: unlock (0xEA), the open (0xE7), then the bar's state 46 asking 0xE7, all at tile (0, 0).
        Assert.Equal([ThingSoundEvent.DoorUnlocked, ThingSoundEvent.DoorOpened, ThingSoundEvent.DoorOpened], Sounds(sink).Select(r => r.Event));
        Assert.All(Sounds(sink), r => Assert.Equal((CreatureState.CentreOf(0), CreatureState.CentreOf(0)), (r.Position.X.Raw, r.Position.Y.Raw)));
    }

    [Fact]
    public void AnotherKeepersSwitch_OrATileThatIsNotTheBar_DoesNothing()
    {
        (GameDatabase db, WorldState world) = World();
        (GameSimulation sim, ListEventSink sink) = Simulation(db, world);

        sim.Tick(InputFrame.Of(new TogglePrisonCommand(Rival, Door)));
        sim.Tick(InputFrame.Of(new TogglePrisonCommand(Keeper, Cell)));

        Assert.True(PrisonRules.IsActivated(world, Prison(db, world)));
        Assert.Empty(Sounds(sink));
        Assert.Empty(Messages(world));
    }
}
