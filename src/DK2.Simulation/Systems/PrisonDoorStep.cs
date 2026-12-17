// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The Prison's tick handler (<c>0x004E2AC0</c>, slot <c>+0x15</c> of room type 11): the
/// door's auto-close count (<see cref="JailBreakRules.AutoClose"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004E2AC0.md")]
public sealed class PrisonDoorStep : IRoomTickStep
{
    public string Name
    {
        get
        {
            return "prison door";
        }
    }

    public bool Applies(SimulationContext context, RoomInstance room)
    {
        return room.Definition.TypeId == RoomTypeId.Prison;
    }

    public void Execute(SimulationContext context)
    {
        RoomTickSystem.RunAlone(context, this);
    }

    public void Tick(SimulationContext context, RoomInstance room)
    {
        JailBreakRules.AutoClose(context, Name, room);
    }
}
