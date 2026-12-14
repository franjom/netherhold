// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Object process36 (004A2C00): stateful lava visibility and tag-staggered effect204.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/special-object-display.md")]
public static class SpecialIdleRules
{
    public const byte Process = 36;
    public const int CadenceTicks = 16;
    public static readonly EffectId IdleEffect = new EffectId(204);
    private const string SystemName = "special idle";

    public static void Tick(SimulationContext context, ObjectState thing)
    {
        thing.ProcessAgeTicks++;
        if (!thing.BeingDragged)
        {
            TileState tile = context.World.TileAtIndex(thing.TileIndex);
            thing.DrawEnabled = !context.Database.TerrainById(tile.TerrainId).IsLava;
            if (!thing.DrawEnabled)
            {
                return;
            }
        }
        GameTick nativeTurn = context.Tick.Next;
        if (thing.NativeTag.IsNone
            || (nativeTurn.Value % CadenceTicks + thing.NativeTag.Value) % CadenceTicks != 0)
        {
            return;
        }
        var position = new FpPosition3(new Fp32(thing.PosX), new Fp32(thing.PosY), new Fp32(thing.PosZ));
        context.RequestEffect(SystemName, new ViewEffectRequest(IdleEffect, new PlayerId(thing.OwnerPlayerId), position));
    }
}
