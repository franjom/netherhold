// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>A captive on a torture device: the category 15 update hook <c>0x0047B590</c>, every
/// fifth turn from being strapped on (ADR-0193).</summary>
/// <remarks>Each act adds variable 19 to <see cref="CreatureState.TorturedDuration"/> and applies
/// the definition's <c>TortureHpChange</c> through the health routine. <c>TortureMoodChange</c>
/// goes to bucket 5 only when the chamber is the creature's own keeper's, so never for a
/// captive. Past the level-scaled <see cref="TortureRules.ConversionThreshold"/> the duration
/// resets, and an enemy dies on a <c>TortureChanceOfDyingWhenConverted</c> roll (shipped 0) or
/// else joins the chamber's keeper.
/// <para>Reincarnation is tried before testing for an information reward. A lethal act awards
/// information, releases the device and settles death immediately without a rescue window
/// (<see cref="TortureInformationRules"/>, ADR-0230). A convert is released and stands idle
/// as its new keeper's, and beds down like any other creature (owner, Q425).</para></remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/state-category-hooks.md")]
public sealed class TortureSystem : ICreatureUpdateStep
{
    private const string SystemName = "Torture";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        UpdateDevice(context, creature);
    }

    internal static void UpdateCategory(SimulationContext context, CreatureState creature)
    {
        if (!context.TortureCategoryUpdatedThisTick.Add(creature))
        {
            return;
        }
        if (creature.Possessed || !TortureRules.IsBeingTortured(creature) || HandRules.IsHeld(creature))
        {
            return;
        }
        // DK2 kicks the holders at once (0x004F1FE9), ours at the victim's own step after this hook, so
        // a kicked victim takes no act for the chamber's old keeper.
        if (CreatureStateMachine.UpdatingCategory(creature) == CreatureStateCategory.Torture
            && !RoomEvictRules.Kicked(context.World, context.Database, creature, RoomTypeId.TortureChamber)
            && CreatureStateMachine.HookFires(creature, CreatureStateMachine.HookCountdownSeed))
        {
            Act(context, creature, TortureRules.KeeperOf(creature));
        }
    }

    private static bool UpdateDevice(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (creature.Possessed)
        {
            return false;
        }

        if (HandRules.IsHeld(creature))
        {
            return false;
        }

        if (creature.Dk2StateId == TortureRules.StrappingState)
        {
            if (context.Tick.Value > creature.StateEnteredTick)
            {
                if (!TortureRules.TryStrapAtCurrentDevice(context.Hooks, creature))
                {
                    TortureRules.Unstrap(context.Hooks, creature);
                }
                else if (creature.CurrentJob == JobType.Torture)
                {
                    context.Emit(SystemName, "torturer_strapped",
                        $"creature={creature.Id} at=({creature.Tile.X},{creature.Tile.Y})");
                }
            }
            return true;
        }

        if (!TortureRules.IsBeingTortured(creature)
            || creature.StateEnteredTick == context.Tick.Value)
        {
            return false;
        }
        // The chamber freed, taken (0x004F1FB0), rebuilt (0x004F1F10) or beside a changed tile
        // (0x004E44E0) kicks its holders to 136 as a lost device does (ADR-0406). 131 stops at the
        // missing art 17 (0x004845DB); the kick and 136 do not ask for it.
        bool kicked = RoomEvictRules.Kicked(world, database, creature, RoomTypeId.TortureChamber);
        if (!kicked && !AnimationTimingRules.ResolvesPresent(database.CreatureById(creature.CreatureTypeId), TortureActionRules.WheelArtSlot))
        {
            return true;
        }

        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        byte keeper = TortureRules.KeeperOf(creature);
        ObjectState? device = null;
        if (kicked
            || (device = TortureRules.FreeDeviceAt(world, database, keeper, here, creature.Id)) is null)
        {
            // The device is gone: 131 goes to 136, which gets onto another free one within
            // reach (ADR-0200), in a captured chamber as its new owner's (Q1753). Failing that, or
            // with the chamber gone, a captive standing outside its keeper's prison is not one any more.
            int next = TortureRules.DeviceWithinReach(world, database, creature);
            if (next >= 0)
            {
                TortureRules.Restrap(context.Hooks, creature, next);
                context.Emit(SystemName, "restrapped",
                    $"creature={creature.Id} at=({next % world.Width},{next / world.Width})");
                // 136's own positioning arm runs the chair test too, and zeroes the roll words first.
                if (TortureRules.FreeDeviceAt(world, database, TortureRules.KeeperOf(creature), next, creature.Id) is ObjectState taken)
                {
                    ElectrocuteIfUnfit(context, creature, taken);
                }

                return false;
            }

            creature.TortureRoll = 0; // 136's failure tail (0x00484CE0)
            Free(context, creature, "device_gone");
            return false;
        }

        if (creature.Dk2StateId == TortureRules.TorturedState)
        {
            if (!CreatureCurrentAction.IsRunning(creature, context.Tick))
            {
                TortureActionRules.Begin(context.Hooks, creature, device);
                context.IdleActionsPolledThisTick.Add(creature);
            }
            if (ElectrocuteIfUnfit(context, creature, device))
            {
                return false;
            }
            SeatOnTheChair(context, creature, device, here);
            TurnTheWheel(context, creature, device, here);
        }

        return true;
    }

    /// <summary>The chair arm of 130 and 131 (<c>0x004844FA</c>, <c>0x00484868</c>) for a victim the chair does not
    /// kill: on a floor slot it is put at the tile's centre and its heading <c>+0xF4</c> is zeroed, every turn, so
    /// it sits the way the chair faces whatever way it was dropped. The strap already stands it on the centre
    /// (<see cref="AutoFurnitureRules.FurniturePosition"/>); DK2 also zeroes the draw offsets <c>+0x95..+0x99</c>,
    /// which ours never sets for a chair.</summary>
    private static void SeatOnTheChair(SimulationContext context, CreatureState creature, ObjectState device, int here)
    {
        if (device.ObjectTypeId == TortureRules.ElectricChairObjectId
            && RoomIndex.RoomAt(context.World, context.Database, here) is RoomInstance room
            && AutoFurnitureRules.IsFloorSlot(context.World, room, device.TileIndex))
        {
            creature.PosX = CreatureState.CentreOf(creature.Tile.X);
            creature.PosY = CreatureState.CentreOf(creature.Tile.Y);
            creature.Heading = ChairFacing;
        }
    }

    /// <summary>The heading a chair's victim is given (<c>MOV word ptr [+0xF4],0</c> in both handlers).</summary>
    private const int ChairFacing = 0;

    private static void TurnTheWheel(SimulationContext context, CreatureState creature, ObjectState device, int here)
    {
        if (RoomIndex.RoomAt(context.World, context.Database, here) is RoomInstance room
            && TortureRules.OnWallWheel(context.World, room, device))
        {
            TortureRules.Roll(context.World, creature, device.TileIndex);
        }
    }

    private static void Act(SimulationContext context, CreatureState creature, byte keeper)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);

        creature.TorturedDuration += TortureRules.DurationPerAct;
        int hurt = definition.TortureHpChange < 0
            // 0x0047B5E1 passes the victim's own owner as the source.
            ? Combat.StatusEffectRules.Hurt(world, database, definition, creature, -definition.TortureHpChange, creature.OwnerPlayerId)
            : CreatureHealthRules.Apply(database, definition, creature, definition.TortureHpChange, creature.OwnerPlayerId);

        if (creature.Health <= 0 && CreatureDeathRules.CanBeResurrected(definition)
            && CreatureDeathRules.TryReincarnate(context, definition, creature))
        {
            context.Emit(SystemName, "creature_reincarnated",
                $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} " +
                $"level={creature.Level} at=({creature.Tile.X},{creature.Tile.Y})");
        }

        // Only a creature tortured in its own keeper's chamber takes the mood: selector 8, bucket 5.
        if (creature.OwnerPlayerId == keeper)
        {
            CreatureAngerRules.Apply(world, definition, creature, AngerBucket.Treatment, definition.TortureMoodChange,
                AngerComplaint.Tortured);
        }

        if (creature.Health <= 0)
        {
            // An enemy that dies here tells its torturer's keeper something (0x004F2370, ADR-0230).
            string information = "none";
            if (creature.OwnerPlayerId != keeper)
            {
                (int reward, RevealResult revealed) = TortureInformationRules.Award(
                    world, database, context.Rng, definition, creature.OwnerPlayerId, keeper,
                    message => context.Events.Emit(new SimEvent(context.Tick, SystemName, "death_message",
                        $"creature={creature.Id} message={message.Id} kind={message.Kind}")
                    {
                        TortureMessage = new TortureDeathMessage(message, new CreatureId(creature.Id), new CreatureTypeId(creature.CreatureTypeId), new KwdTriggerId(creature.TriggerId)),
                    }));
                information = reward.ToString(System.Globalization.CultureInfo.InvariantCulture);
                context.Emit(SystemName, "information",
                    $"keeper={keeper} about={creature.OwnerPlayerId} reward={reward}" +
                    (reward == TortureInformationRules.Reveal ? $" reveal={revealed}" : ""));
            }
            context.Emit(SystemName, "tortured_to_death",
                $"creature={creature.Id} type={definition.Name} owner={creature.OwnerPlayerId} " +
                $"keeper={keeper} duration={creature.TorturedDuration} information={information}");
            Free(context, creature, "health_gone");
            // A Torture Chamber skips the unconscious window; detaching first must not turn death into rescue.
            creature.CollapseDue = false;
            CreatureHealthSystem.Die(context, SystemName, definition, creature);
            return;
        }

        int threshold = TortureRules.ConversionThreshold(database, definition, creature.Level);
        context.Emit(SystemName, "tortured",
            $"creature={creature.Id} type={definition.Name} health={creature.Health} " +
            $"hurt={hurt} duration={creature.TorturedDuration}/{threshold}");
        if (creature.TorturedDuration <= threshold)
        {
            return;
        }

        creature.TorturedDuration = 0;
        if (creature.OwnerPlayerId == keeper)
        {
            return;
        }

        if (CreatureAngerRules.RollPercent(context.Rng) < database[VariableTypeId.TortureChanceOfDyingWhenConverted])
        {
            creature.Health = 0;
            context.Emit(SystemName, "died_converting",
                $"creature={creature.Id} type={definition.Name} owner={creature.OwnerPlayerId} keeper={keeper}");
            Free(context, creature, "died_converting");
            return;
        }

        // 0x004F2800, in its order: message 57 to the old owner, the owner change, every grievance
        // wiped, the converting keeper's rescue bit cleared, message 58 to the new owner, creature
        // event 9 on the convert (its tree now reads the new owner), then the statistic.
        byte from = creature.OwnerPlayerId;
        if (world.HasPlayer(from))
        {
            world.Messages.Post(world, from, PlayerMessageKind.CreatureConvertedAway, creature.Id, 0);
        }

        world.ChangeCreatureOwner(database, creature, keeper);
        CreatureAngerRules.ForgetAll(world, definition, creature);
        RescuePriorityRules.Set(creature, keeper, false);
        world.Messages.Post(world, keeper, PlayerMessageKind.CreatureConverted, creature.Id, 0);
        context.FireCreatureEvent(creature, CreatureTriggerEvent.Converted);
        creature.TortureRoll = 0; // 0x004F28E9
        world.Player(keeper).Statistics.CreaturesConverted++; // 0x004F28FC
        context.Emit(SystemName, "converted",
            $"creature={creature.Id} type={definition.Name} from={from} to={keeper} " +
            $"at=({creature.Tile.X},{creature.Tile.Y})");
        Free(context, creature, "converted");
    }

    /// <summary>A creature that cannot be electrocuted, on an Electric Chair: 131's and 136's chair
    /// arm (<c>0x00484590</c>, <c>0x00484CE0</c>) calls its slot <c>+0x20</c>, which writes health 0 and
    /// nothing else (<c>0x004B2AD0</c>); the cleanup pass after the update takes it through
    /// <c>0x00487C70</c> (our Die), with no information reward and no unconscious window. Returns
    /// whether it died.</summary>
    private static bool ElectrocuteIfUnfit(SimulationContext context, CreatureState creature, ObjectState device)
    {
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        RoomInstance? room = RoomIndex.RoomAt(context.World, context.Database, device.TileIndex);
        if (!TortureRules.KillsOnChair(device, definition) || room is null
            || !AutoFurnitureRules.IsFloorSlot(context.World, room, device.TileIndex))
        {
            return false;
        }

        creature.TortureRoll = 0; // 136 zeroes +0x64/+0x66/+0x68 before the call (0x00484CE0)
        creature.Health = 0;
        context.Emit(SystemName, "electrocuted_unfit",
            $"creature={creature.Id} type={definition.Name} owner={creature.OwnerPlayerId}");
        Free(context, creature, "electrocuted_unfit");
        creature.CollapseDue = false;
        CreatureHealthSystem.Die(context, SystemName, definition, creature);
        return true;
    }

    /// <summary>Off the device and out of captivity.</summary>
    private static void Free(SimulationContext context, CreatureState creature, string reason)
    {
        TortureRules.Unstrap(context.Hooks, creature);
        PrisonRules.Release(context.Hooks, creature);
        context.Emit(SystemName, "released",
            $"creature={creature.Id} owner={creature.OwnerPlayerId} reason={reason}");
    }
}
