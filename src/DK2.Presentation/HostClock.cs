// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>The PC's clock as the host gives it to the game (<c>0x0050A850</c> reads it inside each turn). It asks for a command
/// only when the time changes something: the Saturday-night dance begins or ends, which a loaded save may also find wrong, or
/// its message is due. A replay takes the recorded commands and never comes here (ADR-0860).</summary>
public static class HostClock
{
    /// <summary>The command for the next turn of <paramref name="world"/>, or null when the clock changes nothing.</summary>
    public static HostClockCommand? CommandFor(WorldState world, PlayerId player, DateTime local)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.GameMode == GameMode.Multiplayer)
        {
            return null;
        }

        (byte weekday, byte hour, byte minute, byte second) =
            ((byte)local.DayOfWeek, (byte)local.Hour, (byte)local.Minute, (byte)local.Second);
        return SaturdayDanceRules.IsDanceTime(weekday, hour, minute) != world.SaturdayDance
            || SaturdayDanceRules.Announces(weekday, hour, minute, second)
            ? new HostClockCommand(player, weekday, hour, minute, second)
            : null;
    }

    /// <summary><paramref name="input"/> with the clock's command, when there is one, after every other.</summary>
    public static InputFrame Added(InputFrame input, WorldState world, PlayerId player, DateTime local)
    {
        return CommandFor(world, player, local) is { } clock ? new InputFrame([.. input.All, clock]) : input;
    }
}
