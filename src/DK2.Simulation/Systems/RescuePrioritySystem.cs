// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Systems;

/// <summary>Applies priority commands before this tick's worker selection (ADR-0261).</summary>
public sealed class RescuePrioritySystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "rescue_priority";
        }
    }

    public void Execute(SimulationContext context)
    {
        IReadOnlyList<PlayerCommand> commands = context.Input.All;
        IReadOnlyList<RoomInstance>? rooms = null;
        for (int i = 0; i < commands.Count; i++)
        {
            PlayerCommand command = commands[i];
            if (!context.World.HasPlayer(command.PlayerId))
            {
                continue;
            }

            int target;
            bool enabled;
            switch (command)
            {
                case SetRescuePriorityCommand mark:
                    rooms ??= RoomIndex.Build(context.World, context.Database);
                    if (!OwnsPrison(rooms, mark.PlayerId))
                    {
                        continue;
                    }
                    target = mark.CreatureId;
                    enabled = mark.Enabled;
                    break;
                case SetKeeperRescuePriorityCommand mark:
                    target = mark.CreatureId.Value;
                    enabled = mark.Enabled;
                    break;
                default:
                    continue;
            }

            CreatureState? creature = context.World.CreatureById(target);
            // Corpses retain a CreatureState here but are class 6 in DK2 (ADR-0206).
            if (creature is not null && creature.Dk2StateId != CreatureStateMachine.NoState)
            {
                RescuePriorityRules.Set(creature, command.PlayerId, enabled);
            }
        }
    }

    /// <summary>0x004C5FD0 counts every owned room of the type, without size or usability tests.</summary>
    private static bool OwnsPrison(IReadOnlyList<RoomInstance> rooms, PlayerId player)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomInstance room = rooms[i];
            if (room.OwnerPlayerId == player && room.Definition.TypeId == RoomTypeId.Prison)
            {
                return true;
            }
        }
        return false;
    }
}
