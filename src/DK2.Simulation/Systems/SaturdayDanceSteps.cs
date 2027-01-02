// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Systems;

/// <summary>The world turn's read of the clock (<c>0x0050A788</c>): after the players' actions, before the creatures.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0050A850.md")]
public sealed class HostClockSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "HostClock";
        }
    }

    public void Execute(SimulationContext context)
    {
        foreach (HostClockCommand clock in context.Commands<HostClockCommand>())
        {
            SaturdayDanceRules.ReadClock(context, clock);
        }
    }
}

/// <summary>The dispatcher's turn for state 158 (<see cref="SaturdayDanceRules.Dance"/>).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004576E0.md")]
public sealed class SaturdayDanceStep : ICreatureUpdateStep
{
    private const string SystemName = "SaturdayDance";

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
        // A possessed creature runs no handler (0x0048A026), and a lifted one is out of the state.
        if (creature.Dk2StateId != SaturdayDanceRules.DancingState || creature.Possessed || creature.InHand)
        {
            return;
        }

        if (!SaturdayDanceRules.Dance(context, creature))
        {
            StateShadow.ToIdle(context, SystemName, creature);
        }

        context.DispatchEndedThisTick.Add(creature);
    }
}

/// <summary>Each player frame's kick (<c>0x004B9B2B</c>-<c>0x004B9B36</c>), after the creatures and the rooms of the same turn.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004C5780.md")]
public sealed class SaturdayDanceKickSystem : ISimulationSystem
{
    public string Name
    {
        get
        {
            return "SaturdayDanceKick";
        }
    }

    public void Execute(SimulationContext context)
    {
        WorldState world = context.World;
        if (!world.SaturdayDance || !world.Triggers.TimerSpeechEnabled)   // 0x004B974C
        {
            return;
        }

        foreach (PlayerId player in world.ActivePlayerOrder)
        {
            if (world.HasPlayer(player) && world.Player(player).Status != PlayerStatus.Playing)   // 0x004B9759
            {
                continue;
            }

            SaturdayDanceRules.Kick(context, player);
        }
    }
}
