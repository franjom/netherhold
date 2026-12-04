// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Actions 36 and 37 share the device callback 0x00499300. Its nonzero result
/// keeps the action running independently of animation completion.</summary>
internal static class TortureActionRules
{
    internal const byte WheelArtSlot = 17;
    internal const byte ChairArtSlot = 25;

    /// <summary>The process a floor wheel is re-armed into on every poll (<c>0x0049EF60(30)</c>, <c>0x00499734</c>).</summary>
    private const byte FloorWheelSpinningProcess = 30;

    /// <summary>The chair's visual variants: six, or one when the gate is set and the creature names the
    /// alternate chair art (<c>def+0x87C</c> bit 0).</summary>
    private const int ChairVariants = 6;
    private const int SingleChairVariant = 1;

    /// <summary>Every torture sound is behind <c>0x00759ADC == 1</c>, the "Torture Details" option.</summary>
    private static bool SoundsPlay(WorldState world)
    {
        return world.TortureDetails == 1;
    }

    /// <summary>The chair's variant range tests the same global for any nonzero value.</summary>
    private static bool GateSet(WorldState world)
    {
        return world.TortureDetails != 0;
    }

    internal static void Begin(in StateHookContext hooks, CreatureState creature, ObjectState device)
    {
        if (hooks.Rng is not SimRandom random)
        {
            return;
        }
        bool chair = device.ObjectTypeId == TortureRules.ElectricChairObjectId;
        ActionAnimationClock.Begin(creature, hooks.Database.CreatureById(creature.CreatureTypeId),
            chair ? ChairArtSlot : WheelArtSlot, random);
        creature.IdleAction = chair ? IdleActionId.TortureChair : IdleActionId.TortureWheel;
        creature.ActionUntilTick = 0;
        creature.TortureActionStartedTick = hooks.World.CurrentTick;
        creature.ActionHandlerDone = false;
        hooks.IdleActionsPolledThisTick?.Add(creature);
    }

    internal static void Poll(SimulationContext context, CreatureState creature)
    {
        int here = (creature.Tile.Y * context.World.Width) + creature.Tile.X;
        RoomInstance? room = RoomIndex.RoomAt(context.World, context.Database, here);
        ObjectState? device = room is not null ? FreeDevice(context.World, context.Database, room, creature, here) : null;
        if (device is not null && context.World.Tile(creature.Tile).OwnerPlayerId != creature.OwnerPlayerId)
        {
            context.World.Messages.Post(context.World, creature.OwnerPlayerId,
                PlayerMessageKind.CreatureBeingTorturedAway, 0, 0);
        }
        if (device is null || device.TileIndex != here)
        {
            creature.StopMoving();
            creature.IdleAction = IdleActionId.None;
            creature.ActionCount = 0;
            creature.ActionUntilTick = 0;
            creature.ActionHandlerDone = false;
            creature.TortureActionStartedTick = GameTick.Zero;
            return;
        }
        bool floorSlot = AutoFurnitureRules.IsFloorSlot(context.World, room!, here);
        if (device.ObjectTypeId == TortureRules.ElectricChairObjectId && floorSlot)
        {
            PollChair(context, creature, device);
            return;
        }
        if (device.ObjectTypeId == TortureRules.WheelObjectId
            && floorSlot)
        {
            device.ProcessAgeTicks = 0;
            device.ProcessState = FloorWheelSpinningProcess;
            if (SoundsPlay(context.World))
            {
                ThingSoundRules.Request(context, nameof(TortureActionRules), creature, ThingSoundEvent.TorturePain);
            }
            return;
        }
        if (device.ObjectTypeId == TortureRules.WheelObjectId)
        {
            PollWallWheel(context, creature, device, room!, here);
        }
    }

    private static ObjectState? FreeDevice(WorldState world, GameDatabase database, RoomInstance room,
        CreatureState creature, int here)
    {
        ObjectState? nearest = null;
        long nearestDistance = long.MaxValue;
        foreach (ObjectState device in world.Objects)
        {
            if (device.InHand || !TortureRules.IsDevice(device.ObjectTypeId) || !EatingRules.Contains(room, device.TileIndex))
            {
                continue;
            }
            bool occupied = false;
            foreach (CreatureState other in world.Creatures)
            {
                if (other.Id != creature.Id && other.Dk2StateId is TortureRules.TorturedState or TortureRules.ReleasedState
                    && (other.Tile.Y * world.Width) + other.Tile.X == device.TileIndex)
                {
                    occupied = true;
                    break;
                }
            }
            if (occupied)
            {
                continue;
            }
            if (device.TileIndex == here)
            {
                return device;
            }
            (int x, int y) = AutoFurnitureRules.FurniturePosition(world, database, room, device);
            long dx = (long)x - creature.PosX;
            long dy = (long)y - creature.PosY;
            long distance = ((dx * dx) / Fp32.One) + ((dy * dy) / Fp32.One);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = device;
            }
        }
        return nearest;
    }

    /// <summary>The unsigned callback age deliberately underflows if polled on the begin turn.</summary>
    private static void PollChair(SimulationContext context, CreatureState creature, ObjectState device)
    {
        const uint pulseSeconds = 6;
        const uint resetSeconds = 3;
        uint age = unchecked((uint)context.Tick.Value - (uint)creature.TortureActionStartedTick.Value - 1);
        if (age % (pulseSeconds * SimulationTiming.OriginalTicksPerGameSecond) == 0)
        {
            device.TortureChairPulse = true;
            if (creature.TortureVisualVariant == CreatureState.NoTortureVisualVariant && SoundsPlay(context.World))
            {
                ThingSoundRules.Request(context, nameof(TortureActionRules), device, ThingSoundEvent.TortureDevice);
                ThingSoundRules.Request(context, nameof(TortureActionRules), creature, ThingSoundEvent.TortureChairPain);
            }
            bool singleVariant = GateSet(context.World)
                && context.Database.CreatureById(creature.CreatureTypeId).TortureChairAlternateArtName.Length != 0;
            creature.TortureVisualVariant = (byte)context.Rng.NextInt(singleVariant ? SingleChairVariant : ChairVariants);
        }
        else if (age % (resetSeconds * SimulationTiming.OriginalTicksPerGameSecond) == 0)
        {
            device.TortureChairPulse = false;
            creature.TortureVisualVariant = CreatureState.NoTortureVisualVariant;
        }
    }

    private static void PollWallWheel(SimulationContext context, CreatureState creature, ObjectState device,
        RoomInstance room, int here)
    {
        ObjectState? trough = Trough(context.World, here);
        bool soundEnabled = SoundsPlay(context.World);
        bool water = trough?.ObjectTypeId == TortureRules.WaterTroughObjectId;
        if (soundEnabled)
        {
            ThingSoundRules.Request(context, nameof(TortureActionRules), device,
                trough is not null && !water ? ThingSoundEvent.TortureCoals : ThingSoundEvent.TortureDevice);
            if (trough is null)
            {
                ThingSoundRules.Request(context, nameof(TortureActionRules), creature, ThingSoundEvent.TorturePain);
            }
        }
        if (trough is null || creature.TortureRoll is < TortureRules.TroughEffectFirstRoll or >= TortureRules.TroughEffectEndRoll
            || (context.Tick.Value + 1) % SimulationTiming.OriginalTicksPerGameSecond != 0)
        {
            return;
        }
        (int x, int y) = AutoFurnitureRules.FurniturePosition(context.World, context.Database, room, trough);
        int z = EggLaunchRules.FloorHeight(context.World, context.Database, new Fp32(x), new Fp32(y));
        context.RequestEffect(nameof(TortureActionRules), new ViewEffectRequest(
            new EffectId(water ? TortureRules.WaterEffectId : TortureRules.CoalsEffectId),
            new PlayerId(creature.OwnerPlayerId), new FpPosition3(new Fp32(x), new Fp32(y), new Fp32(z)),
            new Dk2Angle((ushort)creature.Heading)));
        if (soundEnabled)
        {
            ThingSoundRules.Request(context, nameof(TortureActionRules), creature,
                water ? ThingSoundEvent.TortureWaterPain : ThingSoundEvent.TortureCoals);
        }
    }

    /// <summary><c>0x004537E0</c> on the device's tile: a water trough, else a coals one.</summary>
    private static ObjectState? Trough(WorldState world, int tileIndex)
    {
        ObjectState? coals = null;
        foreach (ObjectState thing in world.Objects)
        {
            if (thing.TileIndex != tileIndex || thing.InHand)
            {
                continue;
            }

            if (thing.ObjectTypeId == TortureRules.WaterTroughObjectId)
            {
                return thing;
            }

            if (thing.ObjectTypeId == TortureRules.CoalsTroughObjectId)
            {
                coals ??= thing;
            }
        }
        return coals;
    }
}
