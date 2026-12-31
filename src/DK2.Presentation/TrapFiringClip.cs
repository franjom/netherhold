// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Generic;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>When a trap shows its firing art. A shot installs it at once unless it is already shown
/// (<c>0x004A8314</c>-<c>0x004A835E</c>); the trap's update puts the resting art back once the clip has run through
/// (<c>0x004A8C6B</c>-<c>0x004A8CCC</c>), then steps the clip. The turn of the shot is read off the recharge, so the
/// simulation keeps nothing for it.</summary>
public sealed class TrapFiringClip
{
    /// <summary>Definition flag <c>0x200</c> (<c>0x004A8C90</c>): the firing art is never taken down.</summary>
    private const uint KeepsFiringArt = 0x200;

    private const byte AnimatedMesh = 6;

    private readonly Dictionary<int, long> _installed = [];
    private WorldState? _world;

    /// <summary>The turn <paramref name="trap"/>'s shown art was installed in and whether that is the firing art; no turn
    /// for a resting art that no shot has replaced yet.</summary>
    public (bool Firing, GameTick? InstalledAt) Shown(WorldState world, TrapState trap, TrapDef definition)
    {
        if (!ReferenceEquals(world, _world))
        {
            _world = world;
            _installed.Clear();
        }

        int turns = Turns(definition);
        if (turns == 0 || trap.RechargeAt == 0)
        {
            return (false, null);
        }

        long shot = trap.RechargeAt - SimulationTiming.LoaderFixedSecondsToTicks(definition.RechargeSecondsRaw);
        bool kept = (definition.Flags & KeepsFiringArt) != 0;
        // A shot while the art is up, its last update included, does not start it again.
        if (!_installed.TryGetValue(trap.Id, out long installed) || shot < installed || (!kept && shot > installed + turns))
        {
            _installed[trap.Id] = installed = shot;
        }

        long updated = world.CurrentTick.Value - 1;
        return kept || updated < installed + turns
            ? (true, new GameTick(installed))
            : (false, new GameTick(installed + turns));
    }

    /// <summary>The updates the firing clip needs to run through; 0 when the art is no clip, which the update of the
    /// same turn takes down again.</summary>
    public static int Turns(TrapDef definition)
    {
        if (definition.FiringArtType != AnimatedMesh || definition.FiringFrames == 0 || definition.FiringFramesPerSecond == 0)
        {
            return 0;
        }

        int step = AnimationTimingRules.ClipStep(definition.FiringFrames, definition.FiringFramesPerSecond);
        return step == 0 ? 0 : (Fp32.One + step - 1) / step;
    }
}
