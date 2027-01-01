// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>A Prison's door and a jail break (<c>jail-break.md</c>, ADR-0229). The door is the tile
/// north of the first interior tile whose three northern neighbours are not interior
/// (<c>0x004E32C0</c>). A rescuer stepping into an enemy Prison that holds an ally goes to 122: it
/// walks to the door, faces the cell, unlocks and opens the door, and releases its side's
/// creatures on the floor (<c>0x004E2E70</c>). A released creature walks out in 121 and, a prisoner,
/// is free once it stands off the cell's floor.</summary>
/// <remarks>Not built: the door objects' animations (the bar's states 46/47), the shut when the room's
/// tiles change (<c>0x004E2B7E</c>), message <c>0x42</c>, and the broken prison's redraw.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/jail-break.md")]
public static class JailBreakRules
{
    /// <summary>121 (<c>0x004739E0</c>): a released prisoner walking out through the door.</summary>
    public const int EscapingState = 121;

    /// <summary>122 (<c>0x00473C60</c>): a rescuer breaking a Prison open.</summary>
    public const int BreakingOutState = 122;

    /// <summary>The room's <c>Activation</c> (<c>+0x59</c>), <c>DoorOpen</c> (<c>+0x5D</c>) and
    /// <c>PrisonJailBroken</c> (<c>+0x4D</c>), as bits of <see cref="TileState.PrisonDoor"/>.</summary>
    public const byte Activated = 1, Open = 2, Broken = 4;

    /// <summary><c>0x004E32C0</c>: the door tile, or -1 when the room has none: north of the first
    /// floor tile, in the room's slab chain, whose N, NW and NE are not floor. The chain is build order
    /// (<see cref="SlabChain"/>), so a dragged Prison's door is at the released corner's end of the top
    /// interior row (room-slab-chain.md §5).</summary>
    public static int DoorTile(WorldState world, RoomInstance room)
    {
        int w = world.Width;
        foreach (int tile in SlabChain.Order(world, room))
        {
            if (!room.IsInterior(tile))
            {
                continue;
            }

            int x = tile % w, y = tile / w;
            if (y == 0)
            {
                continue;
            }

            int north = tile - w;
            if (room.IsInterior(north))
            {
                continue;
            }

            if (x > 0 && room.IsInterior(north - 1))
            {
                continue;
            }

            if (x < w - 1 && room.IsInterior(north + 1))
            {
                continue;
            }

            return north;
        }

        return -1;
    }

    public static ref byte DoorOf(WorldState world, RoomInstance room)
    {
        return ref world.TileAtIndex(room.TileIndices[0]).PrisonDoor;
    }

    /// <summary>Action136: unlock and open the prison, then release every side (0x00514420,0x004E2E60).</summary>
    public static void OpenByPossession(SimulationContext context, RoomInstance room)
    {
        ref byte flags = ref DoorOf(context.World, room);
        bool unlocking = (flags & Activated) == 0;
        if (unlocking)
        {
            ToggleLock(context, "possession", room, barEcho: false);
        }

        if ((flags & Open) == 0)
        {
            OpenOrShut(context, "possession", room);
        }

        // DK2's order (0x0051444D, 0x0051445B): 0xEA, the open's 0xE7 at once, then the bar's state 46 echo 0xE7 at its
        // next update. The two 0xE7 requests are identical, so the order is kept for fidelity, not for anything observable.
        if (unlocking)
        {
            BarEcho(context, "possession", room, locking: false);
        }

        Release(context, "possession", room, player: default, all: true, tellKeeper: true);
    }

    /// <summary><c>0x004E8660</c>'s Prison arm, for a creature already past the flag and worker tests:
    /// an occupied Prison of a keeper it is not allied with (or the neutral player's), itself not in a
    /// captive's state, not already breaking out and not fighting, with an ally held there. Whatever else it
    /// is at, it breaks off (<c>0x004E8722</c>-<c>0x004E8754</c>).</summary>
    public static bool StartsABreakOut(WorldState world, GameDatabase database, CreatureState rescuer, RoomInstance room)
    {
        if (room.Definition.TypeId != RoomTypeId.Prison)
        {
            return false;
        }

        if (world.AreAllied(rescuer.OwnerPlayerId, room.OwnerPlayerId) && room.OwnerPlayerId != PlayerIds.Neutral)
        {
            return false;
        }

        if (NeedRules.ResolvedCategory(rescuer) is CreatureStateCategory.Prison or CreatureStateCategory.Combat)
        {
            return false;
        }

        if (rescuer.Dk2StateId == BreakingOutState || rescuer.UtilityNewState == BreakingOutState)
        {
            return false;
        }

        return AlliedPrisoners(world, rescuer, room).Any();
    }

    /// <summary>The Prison's captives the rescuer would free: not down, of an allied side that is
    /// not the neutral player's.</summary>
    public static IEnumerable<CreatureState> AlliedPrisoners(WorldState world, CreatureState rescuer, RoomInstance room)
    {
        foreach (CreatureState c in world.Creatures)
        {
            if (c.Id == rescuer.Id || (!PrisonRules.HasKeeperBinding(c) || !PrisonRules.IsPrisonInmate(c)) || c.PrisonOwnerPlayerId != room.OwnerPlayerId)
            {
                continue;
            }

            if (HandRules.IsHeld(c) || CreatureDeathRules.IsDown(c) || c.OwnerPlayerId == PlayerIds.Neutral)
            {
                continue;
            }

            if (!room.Contains((c.Tile.Y * world.Width) + c.Tile.X))
            {
                continue;
            }

            if (world.AreAllied(rescuer.OwnerPlayerId, c.OwnerPlayerId))
            {
                yield return c;
            }
        }
    }

    /// <summary>122 (<c>0x00473C60</c>). On a Prison with a door: walk to the door, resuming 122;
    /// there, turn to the room's centre; then unlock it (<c>0x004E3680</c>) and open it
    /// (<c>0x004E35C0</c>), which takes the turn; with it open, release the rescuer's side
    /// (<c>0x004E2E70(1, owner, 0)</c>) and wander (1, then 87). False is idle.</summary>
    public static bool BreakOut(SimulationContext context, string system, CreatureState rescuer)
    {
        WorldState world = context.World;
        int here = (rescuer.Tile.Y * world.Width) + rescuer.Tile.X;
        if (RoomIndex.RoomAt(world, context.Database, here) is not { } room || room.Definition.TypeId != RoomTypeId.Prison)
        {
            return false;
        }

        int door = DoorTile(world, room);
        if (door < 0)
        {
            return false;
        }

        if (door != here)
        {
            if (!context.Navigation.TryRouteTo(rescuer, CreatureState.CentreOf(door % world.Width), CreatureState.CentreOf(door / world.Width), Navigation.MoveOptions.Loose))
            {
                return false;
            }

            CreatureStateMachine.BeginTravel(context.Hooks, rescuer, StateShadow.TravelToPoint, BreakingOutState);
            context.Emit(system, "rescuer_to_door", $"creature={rescuer.Id} door=({door % world.Width},{door / world.Width})");
            return true;
        }

        (int cx, int cy) = CombatPitSpectatorRules.Middle(room);
        int heading = rescuer.Heading;
        int left = Steering.Bearing.TurnToward(ref heading,
            Steering.Bearing.Of(CreatureState.CentreOf(cx) - rescuer.PosX, CreatureState.CentreOf(cy) - rescuer.PosY),
            SimulationTiming.TurnRatePerTick(context.Database.CreatureById(rescuer.CreatureTypeId)));
        rescuer.Heading = heading;
        if (left != 0)
        {
            return true;
        }

        ref byte flags = ref DoorOf(world, room);
        if ((flags & Activated) == 0)
        {
            ToggleLock(context, system, room);
        }

        if ((flags & Open) == 0)
        {
            OpenOrShut(context, system, room);
            context.Emit(system, "prison_door_opened", $"creature={rescuer.Id} player={room.OwnerPlayerId} door=({door % world.Width},{door / world.Width})");
            return true;
        }

        Release(context, system, room, rescuer.OwnerPlayerId, all: false, tellKeeper: true);
        StateShadow.Move(context, system, rescuer, CreatureStateMachine.Idle);
        StateShadow.Move(context, system, rescuer, ImpStates.Wandering);
        return true;
    }

    /// <summary><c>0x004E2E70(message, player, all)</c>: every thing in a floor tile's list that is a
    /// creature (class <c>+0x12</c> 0), not down (<c>+0x3E6</c> bit <c>0x200000</c>) and of
    /// <paramref name="player"/> (or any, with <paramref name="all"/>), sets out in 121: to a random
    /// point of the tile south of the door, or with no door to a random rim tile (<c>0x004E8430</c>).
    /// Captivity is not asked (<c>0x004E2EF2</c>-<c>0x004E2F1B</c>), so a worker or visitor in the cell
    /// walks out too. The room is marked broken (<c>0x004E2D40(1)</c>). A creature in the hand is off
    /// every tile list (the pick-up unlinks it); a rescue-dragged one keeps its link and is taken.
    /// <paramref name="tellKeeper"/> posts 66 to the Prison's keeper for each creature let out: a break-out,
    /// overcrowding and a possessed Pick Lock (<c>0x004E2E60</c>), not a change of owner.</summary>
    public static void Release(SimulationContext context, string system, RoomInstance room, PlayerId player, bool all, bool tellKeeper)
    {
        WorldState world = context.World;
        int door = DoorTile(world, room);
        int w = world.Width;
        foreach (CreatureState c in world.Creatures)
        {
            if (c.InHand || CreatureDeathRules.IsDown(c))
            {
                continue;
            }

            int at = (c.Tile.Y * w) + c.Tile.X;
            if (!room.IsInterior(at) || (!all && c.OwnerPlayerId != player))
            {
                continue;
            }

            int x, y;
            if (door < 0)
            {
                if (RimTile(context, room) is not int rim)
                {
                    continue;
                }

                x = CreatureState.CentreOf(rim % w);
                y = CreatureState.CentreOf(rim / w);
            }
            else
            {
                x = ((door % w) << 12) | context.Rng.NextInt(0x1000);
                y = (((door / w) + 1) << 12) | context.Rng.NextInt(0x1000);
            }
            // 0x004E2D40(1), once per creature released; with no door only when a rim was found.
            DoorOf(world, room) |= Broken;
            bool walks = Walk(context, c, x, y);
            if (tellKeeper)
            {
                world.Messages.Post(world, room.OwnerPlayerId, PlayerMessageKind.PrisonersReleased, room.TileIndices[0], 0);
            }

            if (!walks)
            {
                continue;
            }

            context.Emit(system, "prisoner_released", $"creature={c.Id} owner={c.OwnerPlayerId} held_by={c.PrisonOwnerPlayerId}");
        }
    }

    /// <summary>The Prison's slot <c>+0x0D</c> (<c>0x004E2C30</c>), after the kick of its place-holders
    /// (<see cref="SlabChain.Kick"/>): <c>0x004E2E70(0, room owner, 0)</c>. The owner is already the new
    /// one (<c>0x004E5650</c> writes it first), so the new keeper's creatures on the cell floor walk out.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E2C30.md")]
    internal static void OnOwnerChanged(SimulationContext context, string system, RoomInstance room, PlayerId newOwner)
    {
        if (room.Definition.TypeId == RoomTypeId.Prison)
        {
            Release(context, system, room, newOwner, all: false, tellKeeper: false);
        }
    }

    /// <summary>The auto-close count the imps' door arms set: twice <c>TicksPerSecond</c>
    /// (<c>[0x006F2590] &lt;&lt; 1</c>, stored in a byte).</summary>
    private static byte CloseCount(GameDatabase database)
    {
        return unchecked((byte)(CombatPitRules.NativeTicksPerGameSecond(database) * 2));
    }

    /// <summary>The worker arm <c>0x004E29E0</c>, which state 44 runs as it admits a captive
    /// (<c>0x00468124</c>): with a door off both map edges' zero and shut, an Imp (<c>+0x36F</c> 1) of the
    /// room's owner standing on the map on the tile south of the door unlocks a locked Prison (the bar
    /// to state 46, <c>Activation</c> on), opens the door (<see cref="OpenOrShut"/>) and arms the
    /// auto-close count. 44 tests <c>Activation</c> first, so the unlock does not happen from there.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E29E0.md")]
    internal static void WorkerOpensDoor(SimulationContext context, string system, RoomInstance room)
    {
        WorldState world = context.World;
        ref byte flags = ref DoorOf(world, room);
        if (!PrisonRules.HasEntryPoint(world, room) || (flags & Open) != 0)
        {
            return;
        }

        int door = DoorTile(world, room);
        if (!AnImpOfTheOwnerOn(world, room, door + world.Width, state: null))
        {
            return;
        }

        if ((flags & Activated) == 0)
        {
            flags |= Activated;
            BarEcho(context, system, room, locking: false);
        }

        OpenForImp(context, system, room);
    }

    /// <summary>The carrier arm <c>0x004E2940</c>, which state 43 runs for an imp on a Prison tile that
    /// is not the door (<c>0x00467F4E</c>): with <c>Activation</c> on, a door off both map edges' zero
    /// and shut, and an Imp of the room's owner in state 43 standing on the map on the door tile itself,
    /// it opens the door and arms the auto-close count.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E2940.md")]
    public static void CarrierOpensDoor(SimulationContext context, string system, RoomInstance room)
    {
        WorldState world = context.World;
        byte flags = DoorOf(world, room);
        if ((flags & Activated) == 0 || (flags & Open) != 0 || !PrisonRules.HasEntryPoint(world, room))
        {
            return;
        }

        if (AnImpOfTheOwnerOn(world, room, DoorTile(world, room), ImpStates.CarryingToPrison))
        {
            OpenForImp(context, system, room);
        }
    }

    /// <summary>The Prison's tick handler <c>0x004E2AC0</c>: with the count armed and the door open,
    /// one less each turn the door object stands in process state 0; at none it shuts the door.
    /// Ours has no door object, so it counts from the turn of the opening, where DK2 waits for the
    /// opening clip (object state 44) to end (ADR-0834).</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E2AC0.md")]
    internal static void AutoClose(SimulationContext context, string system, RoomInstance room)
    {
        WorldState world = context.World;
        ref TileState tile = ref world.TileAtIndex(room.TileIndices[0]);
        if (tile.PrisonDoorCloseCount == 0 || (tile.PrisonDoor & Open) == 0)
        {
            return;
        }

        if (--tile.PrisonDoorCloseCount == 0)
        {
            OpenOrShut(context, system, room);
            context.Emit(system, "prison_door_closed", $"player={room.OwnerPlayerId}");
        }
    }

    private static void OpenForImp(SimulationContext context, string system, RoomInstance room)
    {
        OpenOrShut(context, system, room);
        context.World.TileAtIndex(room.TileIndices[0]).PrisonDoorCloseCount = CloseCount(context.Database);
        context.Emit(system, "prison_door_opened", $"player={room.OwnerPlayerId} by=imp");
    }

    /// <summary>The arms' scan of one tile's thing list: a creature (class <c>+0x12</c> 0; one in the hand is off the list), the Imp's type, the room's owner,
    /// and with <paramref name="state"/> that state (<c>+0x25E</c>).</summary>
    private static bool AnImpOfTheOwnerOn(WorldState world, RoomInstance room, int tile, int? state)
    {
        var at = new TilePos(tile % world.Width, tile / world.Width);
        foreach (CreatureState c in world.Creatures)
        {
            if (c.Tile == at && !c.InHand && c.BaseTypeId == Combat.CombatRules.ImpCreatureTypeId
                && c.OwnerPlayerId == room.OwnerPlayerId && (state is null || c.Dk2StateId == state))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The Prison's lock toggle, <c>Prison_ToggleDoor</c> (<c>0x004E3680</c>), shared by the
    /// keeper's switch (action <c>0x7C</c>, <c>0x00514280</c>), the possessed Pick Lock
    /// (<c>0x00514420</c>) and the jail-break states 121, 122 and 124. It needs the room's Door Bar
    /// (object 116), which the door placement <c>0x004E32C0</c> puts on the door tile; with no door
    /// tile it puts the bar at tile (0, 0), and the toggle works the same with its sound there. It
    /// clears <see cref="Broken"/> (<c>0x004E2D40(0)</c>), then: locked to unlocked,
    /// <see cref="Activated"/> on (bar state 46), message 63 and sound <c>0xEA</c>; unlocked to
    /// locked, off (bar state 47), an open door shut (<see cref="OpenOrShut"/>, sound <c>0xE8</c>),
    /// message 62 and sound <c>0xE9</c>. The message goes to the room's owner; the sound is the room's voice, in the
    /// room terrain's category, at the bar (OpenKeeper #1524, #1527). Then <see cref="BarEcho"/>, unless
    /// <paramref name="barEcho"/> is false for a caller that does more in the same turn and asks it last.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E3680.md")]
    public static void ToggleLock(SimulationContext context, string system, RoomInstance room, bool barEcho = true)
    {
        WorldState world = context.World;
        int door = Math.Max(DoorTile(world, room), 0);
        ref byte flags = ref DoorOf(world, room);
        flags = (byte)(flags & ~Broken);
        bool locking = (flags & Activated) != 0;
        if (locking)
        {
            flags = (byte)(flags & ~Activated);
            if ((flags & Open) != 0)
            {
                OpenOrShut(context, system, room);
            }
        }
        else
        {
            flags |= Activated;
        }

        world.Messages.Post(world, room.OwnerPlayerId,
            locking ? PlayerMessageKind.PrisonLocked : PlayerMessageKind.PrisonUnlocked, 0, 0);
        RequestAtDoor(context, system, room, door, locking ? ThingSoundEvent.DoorLocked : ThingSoundEvent.DoorUnlocked);
        if (barEcho)
        {
            BarEcho(context, system, room, locking);
        }

        context.Emit(system, locking ? "prison_locked" : "prison_unlocked",
            $"player={room.OwnerPlayerId} door=({door % world.Width},{door / world.Width})");
    }

    /// <summary>The bar's new state (47 locked, <c>0x004A3840</c>; 46 unlocked, <c>0x004A3760</c>) asks again on the room's
    /// voice at its first update: <c>0xE8</c> or <c>0xE7</c> (<c>0x004A38E9</c>, <c>0x004A3819</c>). DK2 makes it on the
    /// bar's next update, ours in the same tick; the voice's live-handle priority rule decides whether it is heard. Known
    /// deviation: DK2 asks only while the bar is one update into its state, so two toggles before that update give one
    /// echo, the final state's; ours asks one per toggle.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004A3760.md")]
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004A3840.md")]
    internal static void BarEcho(SimulationContext context, string system, RoomInstance room, bool locking)
    {
        int door = Math.Max(DoorTile(context.World, room), 0);
        RequestAtDoor(context, system, room, door, locking ? ThingSoundEvent.DoorClosed : ThingSoundEvent.DoorOpened);
    }

    /// <summary>The keeper's switch, action <c>0x7C</c> (<c>0x00514280</c>): the thing must be an object
    /// the sender owns that names a room; ours names the Prison by its Door Bar's tile. The hand
    /// sends it for a click on object 116 (<c>Hand_Click</c>, <c>0x00407C92</c>-<c>0x00407CDF</c>).</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00514280.md")]
    internal static void SwitchPrisons(SimulationContext context)
    {
        foreach (TogglePrisonCommand request in context.Commands<TogglePrisonCommand>())
        {
            WorldState world = context.World;
            if (!world.Contains(request.Tile))
            {
                continue;
            }

            int tile = (request.Tile.Y * world.Width) + request.Tile.X;
            if (RoomIndex.RoomAt(world, context.Database, tile) is not { Definition.TypeId: RoomTypeId.Prison } prison
                || prison.OwnerPlayerId != request.PlayerId.Value || DoorTile(world, prison) != tile)
            {
                continue;
            }

            ToggleLock(context, "prison", prison);
        }
    }

    /// <summary>121 (<c>0x004739E0</c>), once a turn. Off the cell's floor, the prisoner is free
    /// (the handler's 0, idle). South of the door it steps onto the door, unlocking and opening it;
    /// elsewhere in the cell it walks to a random point of the tile south of the door; with no door,
    /// to a random rim tile.</summary>
    public static void Escape(SimulationContext context, string system, CreatureState prisoner)
    {
        WorldState world = context.World;
        int w = world.Width;
        int here = (prisoner.Tile.Y * w) + prisoner.Tile.X;
        RoomInstance? room = RoomIndex.RoomAt(world, context.Database, here);
        if (room is null || room.Definition.TypeId != RoomTypeId.Prison || !room.IsInterior(here))
        {
            context.Emit(system, "prisoner_freed",
                $"creature={prisoner.Id} owner={prisoner.OwnerPlayerId} was_held_by={prisoner.PrisonOwnerPlayerId} " +
                $"at=({prisoner.Tile.X},{prisoner.Tile.Y}) reason=walked_out");
            if (PrisonRules.HasKeeperBinding(prisoner))
            {
                PrisonRules.Release(context.Hooks, prisoner);
            }
            else
            {
                // A worker or visitor the release took (Q976): the handler's 0, idle.
                StateShadow.ToIdle(context, system, prisoner);
            }

            return;
        }

        int door = DoorTile(world, room);
        if (door < 0)
        {
            if (RimTile(context, room) is int rim)
            {
                Walk(context, prisoner, CreatureState.CentreOf(rim % w), CreatureState.CentreOf(rim / w));
            }

            return;
        }

        int dx = door % w, dy = door / w;
        if (prisoner.Tile.X == dx && prisoner.Tile.Y == dy + 1)
        {
            if (!Walk(context, prisoner, CreatureState.CentreOf(dx), CreatureState.CentreOf(dy)))
            {
                return;
            }

            ref byte flags = ref DoorOf(world, room);
            if ((flags & Activated) == 0)
            {
                ToggleLock(context, system, room);
            }

            if ((flags & Open) == 0)
            {
                OpenOrShut(context, system, room);
            }

            // 0x00473B5D: the accepted step onto the door forgets the dropped job (Q1719).
            prisoner.DroppedToDoJob = JobType.None;
            return;
        }

        Walk(context, prisoner, (dx << 12) | context.Rng.NextInt(0x1000), ((dy + 1) << 12) | context.Rng.NextInt(0x1000));
    }

    /// <summary><c>0x004E35C0</c>, the Prison door's open/shut toggle: with the door open, shut it (door object
    /// state 45) and ask for <c>0xE8</c>; otherwise open it (state 44) and ask for <c>0xE7</c>; the room's voice, in
    /// the room terrain's category, at the door object (on the door tile, or tile (0, 0) with none). DK2 does
    /// nothing for a room with no door object 109; ours assumes the placement made it (its failure is not modelled).
    /// Ours also stamps the door's animation, which DK2 starts from the door object's own state.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E35C0.md")]
    internal static void OpenOrShut(SimulationContext context, string system, RoomInstance room)
    {
        WorldState world = context.World;
        ref byte flags = ref DoorOf(world, room);
        bool shutting = (flags & Open) != 0;
        flags = shutting ? (byte)(flags & ~Open) : (byte)(flags | Open);
        StampDoor(world, room, context.Tick);
        RequestAtDoor(context, system, room, Math.Max(DoorTile(world, room), 0),
            shutting ? ThingSoundEvent.DoorClosed : ThingSoundEvent.DoorOpened);
    }

    /// <summary>A Prison door sound: the room's voice (<c>room+0x14</c>) in the room terrain's category, at the door tile's
    /// centre at floor height, where the door and bar objects stand. The lock sounds read the room's copy of it
    /// (<c>[room def+0x449]</c>), the open/shut sounds the terrain itself (<c>+0x44E</c>, then <c>+0x195</c>); the two
    /// agree while world <c>+0xA3C7</c> is 0, which ours assumes.</summary>
    private static void RequestAtDoor(SimulationContext context, string system, RoomInstance room, int door, ThingSoundEvent sound)
    {
        WorldState world = context.World;
        int x = CreatureState.CentreOf(door % world.Width), y = CreatureState.CentreOf(door / world.Width);
        ThingSoundRules.RequestTile(context, system, room.Definition.TerrainId, door, sound,
            EggLaunchRules.FloorHeight(world, context.Database, new Fp32(x), new Fp32(y)),
            SoundSourceKind.Room, voiced: true, source: new SoundSourceId(SoundSourceKind.Room, room.TileIndices[0]));
    }

    internal static void StampDoor(WorldState world, RoomInstance room, GameTick tick)
    {
        foreach (int tile in room.TileIndices)
        {
            world.TileAtIndex(tile).PrisonDoorAnimationTick = tick.Value;
        }
    }

    /// <summary><c>0x00471890(point, 121, 0x6C)</c>: bit 2 lets the step onto the door cross the cell's
    /// edge. DK2 asks <c>0x68</c> for the walk inside the cell when <c>0x0048EBF0</c> accepts the tile.
    /// A point on its own tile is walked to as any other: an arrival claims a place again, and may break the jail again.</summary>
    private static bool Walk(SimulationContext context, CreatureState creature, int x, int y)
    {
        if (!context.Navigation.TryRouteToStance(creature, x, y, Navigation.MoveOptions.CaptiveSpot))
        {
            return false;
        }

        CreatureStateMachine.BeginTravel(context.Hooks, creature, StateShadow.TravelToPoint, EscapingState);
        return true;
    }

    /// <summary><c>0x004E8430</c>, as both callers take it (<c>0x00473A86</c>, <c>0x004E2F51</c>): one draw
    /// among the room's tiles that are neither floor nor wall slots, its centre walked to as is (ADR-0676).</summary>
    private static int? RimTile(SimulationContext context, RoomInstance room)
    {
        return RoomWalkRules.RoomPoint(context.World, context.Database, room, context.Rng);
    }

    /// <summary>Whether a prisoner is walking out, so the cell's own states leave it alone.</summary>
    public static bool IsEscaping(CreatureState c)
    {
        return c.Dk2StateId == EscapingState || (StateShadow.IsTravelling(c) && c.UtilityNewState == EscapingState);
    }
}
