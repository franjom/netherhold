// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The Torture Chamber: a captive dropped on a free device is strapped to it, and the
/// category 15 update hook <c>0x0047B590</c> hurts it and, once it has served its
/// <c>TortureTimeToConvert</c>, turns it to the keeper's side (ADR-0193,
/// <c>state-category-hooks.md</c> §3.3). The manual: enemies placed there "are likely to convert
/// or, failing that, release a valuable piece of information and die".</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/state-category-hooks.md")]
public static class TortureRules
{
    internal enum StrapResult
    {
        Refused,
        Strapped,
        KilledByChair,
    }

    private const int ChairFacing = 0;

    /// <summary>The two devices a creature is strapped to, the objects <c>0x004F2180</c> accepts by
    /// type: the Torture Wheel (8) and the Electric Chair (61). Coals and Water are decoration.</summary>
    public const byte WheelObjectId = 8;
    public const byte ElectricChairObjectId = 61;
    public const byte CoalsTroughObjectId = 62;
    public const byte WaterTroughObjectId = 63;

    /// <summary>The Torture Coals Effect and the Torture-Water Effect (<c>0x112</c>, <c>0x117</c>). The
    /// shipped 279 has no art and generates nothing, so only the coals show.</summary>
    public const ushort CoalsEffectId = 0x112;
    public const ushort WaterEffectId = 0x117;

    /// <summary>The roll band in which a wall wheel's trough raises its effect, <c>[0x3A0, 0x460)</c>.</summary>
    public const int TroughEffectFirstRoll = 0x3A0;
    public const int TroughEffectEndRoll = 0x460;

    /// <summary>A creature dropped from the hand on a Torture Chamber goes to 130, the room's drop
    /// state (<c>+0x19</c>), as the slap's reaction sends a Torture Chamber's place-holder; 130
    /// straps it to the device underfoot and moves to 131, being tortured.</summary>
    public const int StrappingState = 130;

    /// <summary>The creature type id 76's worker switch tests at <c>+0x36F</c>: the Imp.</summary>
    private const byte ImpTypeId = 1;
    public const int TorturedState = 131;

    /// <summary>135 (<c>0x00484CC0</c>): zeroes three animation words and returns 0, idle. The kick a
    /// willing torturee takes before a Call to Arms walk (<c>0x004BDF0E</c>) or the Heart's responder
    /// walk (<c>0x004D99E4</c>, not built), so its leave from category 15 frees the device; the owner
    /// change <c>0x0048D050</c> passes through it on a conversion (refused-states.md §7).</summary>
    public const int VoluntaryLeaveState = 135;

    /// <summary>What each act of the hook adds to <see cref="CreatureState.TorturedDuration"/>:
    /// variable 19.</summary>
    public const int DurationPerAct = CreatureStateMachine.HookCountdownSeed;

    /// <summary>The torturer's states, group 8 and category 0 (ADR-0196): 127 chooses in the
    /// chamber, 128 faces a victim, 129 whips it. 128 and 129 reach each other through idle,
    /// since a category-0 target in the same group is refused (ADR-0195).</summary>
    public const int TorturerChoosingState = 127;
    public const int TorturerFacingState = 128;
    public const int TorturerWhippingState = 129;

    /// <summary>136: taken off a device that went away (<c>0x00484CE0</c>). It gets onto another
    /// free one within reach, through 130, or goes idle.</summary>
    public const int ReleasedState = 136;

    /// <summary>The slap reaction's destination (77, <c>0x0046F1F0</c>) for a Horned Reaper (<c>IsHorny</c>, definition flag bit 14),
    /// whatever room it lands in: it is never strapped on.</summary>
    public const int HornyDropState = 238;

    /// <summary>Normal delay before action63's effect callback becomes due (<c>0x00499C20</c>).
    /// The counted animation completes independently; this is not the full action lifetime.</summary>
    public const int WhipTurns = 6;

    public static bool IsDevice(byte objectTypeId)
    {
        return objectTypeId is WheelObjectId or ElectricChairObjectId;
    }

    /// <summary>Whether this creature is on a device.</summary>
    public static bool IsBeingTortured(CreatureState creature)
    {
        return creature.Activity == CreatureActivity.BeingTortured;
    }

    /// <summary>The keeper whose chamber a creature on a device is in: the one it is bound to, or its own while
    /// it is not yet strapped.</summary>
    public static byte KeeperOf(CreatureState creature)
    {
        return PrisonRules.IsImprisoned(creature) ? (byte)creature.PrisonOwnerPlayerId : creature.OwnerPlayerId;
    }

    /// <summary>Whether this creature lacks the Electric Chair's required
    /// <see cref="CreatureFlags.CanBeElectrocuted"/> (definition <c>+0x686</c> bit 19).
    /// Callers qualify the floor slot. Admission and handler scope are in
    /// <c>00484110.md</c>, <c>00484590.md</c> and <c>00484CE0.md</c>; a wheel takes anyone.</summary>
    public static bool KillsOnChair(ObjectState device, CreatureDef creature)
    {
        return device.ObjectTypeId == ElectricChairObjectId && (creature.Flags & CreatureFlags.CanBeElectrocuted) == 0;
    }

    /// <summary>The time served that converts: the definition's <c>TortureTimeToConvert</c> in
    /// turns (the loader stores seconds × variable 19, <c>0x0049391A</c>), scaled by the level row
    /// 24. A Goblin's is 80 seconds, 320 turns of duration, reached after 80 acts.</summary>
    public static int ConversionThreshold(GameDatabase database, CreatureDef creature, int level)
    {
        return CreatureLevelRules.Scale(
            (int)(((long)creature.TortureTimeToConvert.Raw * CreatureStateMachine.HookCountdownSeed) >> 12),
            CreatureLevelRules.Percent(database, CreatureStatId.TortureTimeToConvert, level));
    }

    /// <summary>The free device on this tile of a Torture Chamber, whoever owns it, or null. A
    /// device is taken while another creature in 131 or 136 is on it (<c>0x004F2180</c>).</summary>
    public static ObjectState? FreeDeviceAt(WorldState world, GameDatabase database, int tileIndex, int exceptCreatureId)
    {
        RoomInstance? room = RoomIndex.RoomAt(world, database, tileIndex);
        if (room is null || room.Definition.TypeId != RoomTypeId.TortureChamber)
        {
            return null;
        }

        ObjectState? device = null;
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileIndex == tileIndex && !thing.InHand && IsDevice(thing.ObjectTypeId))
            {
                device = thing;
                break;
            }
        }

        if (device is null)
        {
            return null;
        }

        foreach (CreatureState other in world.Creatures)
        {
            if (other.Id == exceptCreatureId
                || other.Dk2StateId is not (TorturedState or ReleasedState)
                || HandRules.IsHeld(other))
            {
                continue;
            }

            if ((other.Tile.Y * world.Width) + other.Tile.X == tileIndex)
            {
                return null;
            }
        }

        return device;
    }

    /// <summary>A captive dropped on a free device enters 130 (76's enemy-room arm, ADR-0226).
    /// Its handler straps it on the next turn. It stays its keeper's captive; 130's enter hook
    /// claims a place (ADR-0309), and a refusal leaves it in 1.</summary>
    public static bool TryStrap(
        in StateHookContext hooks, CreatureState creature, PlayerId keeper, int tileIndex)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        ObjectState? device = FreeDeviceAt(world, database, tileIndex, creature.Id);
        if (device is null || RoomIndex.RoomAt(world, database, tileIndex)!.OwnerPlayerId != keeper)
        {
            return false;
        }

        creature.PrisonOwnerPlayerId = keeper.Value;
        return EnterStrappingState(hooks, creature);
    }

    /// <summary>Enters 130; its handler runs on the next turn (<c>0x004772AA</c>).</summary>
    private static bool EnterStrappingState(in StateHookContext hooks, CreatureState creature)
    {
        CreatureStateMachine.TrySetState(hooks, creature, CreatureStateMachine.Idle);
        return CreatureStateMachine.TrySetState(hooks, creature, StrappingState, hooks.World.CurrentTick.Value);
    }

    /// <summary>State 130's strap (<c>0x00484110</c>): 131, whose result it ignores, then creature
    /// event 8, Tortured (<c>0x004842BE</c>). So the event fires on every strap and every re-strap,
    /// for a captive and for a keeper's own creature alike.</summary>
    private static bool EnterTortured(in StateHookContext hooks, CreatureState creature, ObjectState device)
    {
        bool took = CreatureStateMachine.TrySetState(hooks, creature, TorturedState, hooks.World.CurrentTick.Value);
        hooks.FireCreatureEvent(creature, CreatureTriggerEvent.Tortured);
        if (RoomIndex.RoomAt(hooks.World, hooks.Database, device.TileIndex) is RoomInstance room
            && OnWallWheel(hooks.World, room, device))
        {
            Roll(hooks.World, creature, device.TileIndex);
            if (!CreatureCurrentAction.IsRunning(creature, hooks.World.CurrentTick))
            {
                TortureActionRules.Begin(hooks, creature, device);
            }
        }
        return took;
    }

    /// <summary>A keeper's own creature dropped on a free device enters 130, the room's drop
    /// state (76, <c>0x004E8DA0(0)</c>, ADR-0226); its handler straps it next turn. It
    /// stays its own and is not a prisoner. A Horned Reaper is not strapped, and neither is an Imp:
    /// a keeper's worker takes 76's own room switch, whose Torture Chamber case (<c>0x0046F034</c>)
    /// sets 130 only for type ids other than 1. Returns whether it took, as <see cref="TryStrap"/>.</summary>
    public static bool TryStrapOwn(
        in StateHookContext hooks, CreatureState creature, int tileIndex)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        if ((definition.Flags & CreatureFlags.IsHorny) != 0 || creature.CreatureTypeId == ImpTypeId)
        {
            return false;
        }

        ObjectState? device = FreeDeviceAt(world, database, tileIndex, creature.Id);
        if (device is null || RoomIndex.RoomAt(world, database, tileIndex)!.OwnerPlayerId != creature.OwnerPlayerId)
        {
            return false;
        }

        creature.CurrentJob = JobType.None;
        creature.JobTileIndex = -1;
        return EnterStrappingState(hooks, creature);
    }

    /// <summary>136's search: a free device, on its own tile or one
    /// orthogonally beside it. DK2 takes the nearest in the room and needs it within √1.5 of
    /// a tile (<c>0x1800</c> against the squared distance), which from a tile's centre is the
    /// tile itself or a side neighbour. The room is the chamber it stands in, whoever owns it now
    /// (<c>0x00484D16</c>); neither 136 nor the search tests the owner (Q1753). Ours, stated: a tie
    /// goes to the lower tile index.</summary>
    public static int DeviceWithinReach(WorldState world, GameDatabase database, CreatureState creature)
    {
        int x = creature.Tile.X, y = creature.Tile.Y;
        if (RoomIndex.RoomAt(world, database, (y * world.Width) + x) is not RoomInstance chamber
            || chamber.Definition.TypeId != RoomTypeId.TortureChamber)
        {
            return -1;
        }

        ReadOnlySpan<(int X, int Y)> order = [(x, y), (x, y - 1), (x - 1, y), (x + 1, y), (x, y + 1)];
        foreach ((int tx, int ty) in order)
        {
            if (tx < 0 || ty < 0 || tx >= world.Width || ty >= world.Height)
            {
                continue;
            }

            int index = (ty * world.Width) + tx;
            ObjectState? device = FreeDeviceAt(world, database, index, creature.Id);
            if (device is not null)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>131 found its device gone: 136 positions it on a device and sets 130, whose
    /// handler straps it next turn. The device is at
    /// <paramref name="tileIndex"/>. The creature is bound to the chamber's owner, a
    /// new one after a capture, its own keeper alike (<c>0x00484E51</c>..<c>0x00484E5D</c>, room <c>+0x1D</c> to creature
    /// <c>+0x3CB</c>, Q1753).</summary>
    public static void Restrap(in StateHookContext hooks, CreatureState creature, int tileIndex)
    {
        WorldState world = hooks.World;
        CreatureStateMachine.TrySetState(hooks, creature, ReleasedState);
        if (RoomIndex.RoomAt(world, hooks.Database, tileIndex) is not RoomInstance chamber
            || FreeDeviceAt(world, hooks.Database, tileIndex, creature.Id) is not ObjectState device)
        {
            return;
        }
        int stood = (creature.Tile.Y * world.Width) + creature.Tile.X;
        PositionOnDevice(hooks, creature, device);
        creature.PrisonOwnerPlayerId = chamber.OwnerPlayerId;
        CreatureStateMachine.EndAction(creature);
        TortureActionRules.Begin(hooks, creature, device);
        // 136's own wall-wheel arm (0x00484F8A) turns the victim a step from the tile it stands on,
        // then 130's handler turns it again from the device's next turn (0x0048439A).
        if (OnWallWheel(world, chamber, device))
        {
            Roll(world, creature, stood);
        }

        CreatureStateMachine.TrySetState(hooks, creature, StrappingState, world.CurrentTick.Value);
    }

    /// <summary>130's handler: position a dropped, placed or re-strapped victim, or a torturer
    /// that walked onto a free device, then enter 131 and fire Tortured. False means no device,
    /// a refused state change, or a fatal floor chair; the runtime settles the fatal result.</summary>
    public static bool TryStrapAtCurrentDevice(in StateHookContext hooks, CreatureState creature)
    {
        return StrapAtCurrentDevice(hooks, creature) == StrapResult.Strapped;
    }

    internal static StrapResult StrapAtCurrentDevice(in StateHookContext hooks, CreatureState creature)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        ObjectState? device = FreeDeviceAt(world, database, here, creature.Id);
        if (device is null)
        {
            return StrapResult.Refused;
        }

        PositionOnDevice(hooks, creature, device);
        bool took = EnterTortured(hooks, creature, device);
        // 0x004842C3: every strap binds it to the chamber's owner, an own creature too. Idle clears it (0x00477482).
        creature.PrisonOwnerPlayerId = RoomIndex.RoomAt(world, database, here)!.OwnerPlayerId;
        if (IsFloorChair(hooks, device))
        {
            if (KillsOnChair(device, database.CreatureById(creature.CreatureTypeId)))
            {
                creature.Health = 0;
                return StrapResult.KilledByChair;
            }
            SeatOnTheChair(hooks, creature, device);
        }
        return took ? StrapResult.Strapped : StrapResult.Refused;
    }

    internal static bool IsFloorChair(in StateHookContext hooks, ObjectState device)
    {
        return device.ObjectTypeId == ElectricChairObjectId
            && RoomIndex.RoomAt(hooks.World, hooks.Database, device.TileIndex) is RoomInstance room
            && AutoFurnitureRules.IsFloorSlot(hooks.World, room, device.TileIndex);
    }

    /// <summary>The floor-chair arm of 130 and 131 (<c>0x004844FA</c>, <c>0x00484868</c>):
    /// centre the victim, zero its height above the floor, and face it along the chair.</summary>
    internal static void SeatOnTheChair(in StateHookContext hooks, CreatureState creature, ObjectState device)
    {
        if (!IsFloorChair(hooks, device))
        {
            return;
        }
        TilePos at = hooks.World.TilePosition(device.TileIndex);
        creature.PosX = CreatureState.CentreOf(at.X);
        creature.PosY = CreatureState.CentreOf(at.Y);
        creature.PosZ = 0;
        creature.Heading = ChairFacing;
    }

    /// <summary>A wheel on a wall slot: the arm of 130 and 131 that turns its victim (a wheel on a
    /// floor slot turns itself, <c>0x0049EF60</c>, and a chair does neither).</summary>
    public static bool OnWallWheel(WorldState world, RoomInstance room, ObjectState device)
    {
        return device.ObjectTypeId == WheelObjectId && !AutoFurnitureRules.IsFloorSlot(world, room, device.TileIndex);
    }

    /// <summary>The wheel's turn a step, from its tile: <c>((x + y) &amp; 3) + 4</c> (<c>0x004F2930</c>),
    /// forward when x + y is odd and back when even (<c>0x004F2910</c>).</summary>
    public static int WheelStep(WorldState world, int tileIndex)
    {
        int sum = (tileIndex % world.Width) + (tileIndex / world.Width);
        int rate = (sum & 3) + 4;
        return (sum & 1) != 0 ? rate : -rate;
    }

    /// <summary>Adds one step to the victim's roll, masked to a turn.</summary>
    public static void Roll(WorldState world, CreatureState creature, int tileIndex)
    {
        creature.TortureRoll = (ushort)((creature.TortureRoll + WheelStep(world, tileIndex)) & 0x7FF);
    }

    private static void PositionOnDevice(in StateHookContext hooks, CreatureState creature, ObjectState device)
    {
        RoomInstance room = RoomIndex.RoomAt(hooks.World, hooks.Database, device.TileIndex)!;
        (creature.PosX, creature.PosY) = AutoFurnitureRules.FurniturePosition(hooks.World, hooks.Database, room, device);
        if (device.AutoPlaced && AutoFurnitureRules.IsWallFurniture(room.Definition, device))
        {
            int side = AutoFurnitureRules.WallSide(hooks.World, hooks.Database, room, device.TileIndex);
            if (side >= 0)
            {
                creature.Heading = ((side + 2) & 3) << 9;
            }
        }
        creature.StopMoving();
    }

    /// <summary>Takes a creature off its device, giving its state back. A captive is still its
    /// keeper's until something decides otherwise: the hand's drop, or
    /// <see cref="PrisonRules.Release"/>. A creature that got on by itself is idle.</summary>
    public static void Unstrap(in StateHookContext hooks, CreatureState creature)
    {
        if (!IsBeingTortured(creature) && creature.Dk2StateId != StrappingState)
        {
            return;
        }

        CreatureStateMachine.TrySetState(hooks, creature, CreatureStateMachine.Idle);
        if (PrisonRules.IsImprisoned(creature) && KeeperOf(creature) != creature.OwnerPlayerId)
        {
            return;
        }

        creature.CurrentJob = JobType.None;
        creature.JobTileIndex = -1;
        creature.ClearJob();
    }

    /// <summary>The leave hook <c>0x0047B4A0</c>, its simulation part: a creature that was not on
    /// its device by choice forgets the job it was dropped to do (<c>DroppedToDoJobId</c>, state
    /// <c>+0x6E</c>), then <see cref="CreatureState.TortureVoluntary"/> is cleared, then the release.
    /// Not modelled: its first two steps, which re-show the device and switch off an Electric
    /// Chair's sparks (draw and effect bits only, <c>leave-hook-bodies.md</c>).</summary>
    public static void Leave(in StateHookContext hooks, CreatureState creature)
    {
        int here = (creature.Tile.Y * hooks.World.Width) + creature.Tile.X;
        foreach (ObjectState device in hooks.World.Objects)
        {
            if (!device.InHand && device.TileIndex == here && device.ObjectTypeId == ElectricChairObjectId)
            {
                device.TortureChairPulse = false;
                break;
            }
        }
        if (!creature.TortureVoluntary)
        {
            creature.DroppedToDoJob = JobType.None;
        }

        creature.TortureVoluntary = false;
        RoomCapacityRules.Release(creature);
    }
}
