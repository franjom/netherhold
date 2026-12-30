// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The frames of the neutral player and the heroes, at their places in the active list. Both make the player's
/// notifications first (<see cref="PlayerNotificationSystem"/>). The heroes' then ends (<c>0x004B9F3A</c>); the neutral
/// player's returns through <c>Player_GenerateAmbientEffect</c> (<c>0x004BB130</c>), which draws an interior tile from
/// the world stream, <c>random(width - 2) + 1</c> then <c>random(height - 2) + 1</c>, and on a Lava tile
/// <c>random(1000)</c>: 0 to 3 pick effects 316 to 319 on the floor, anything else effect 302 at height 0x1000; then
/// <c>random(0x800)</c> is the heading. So a lava hit costs four draws and a miss two (ADR-0646); that creating the
/// effect draws nothing more is STRONGLY INFERRED (neutral-ambient-effect.md).
/// <para>Ours runs after the keepers' frames and verdicts, which is that place when the PLAYERS records list the
/// neutral player before every keeper, as the level files do (the active list is their reverse).</para></summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/neutral-ambient-effect.md")]
public sealed class NeutralAmbientEffectSystem : ISimulationSystem
{
    private const int LavaRareRange = 1000;
    private const int RareEffectCount = 4;
    private const int FirstRareEffect = 316;
    private const int CommonEffect = 302;
    private static readonly Fp32 CommonEffectHeight = new Fp32(0x1000);

    public string Name
    {
        get
        {
            return "neutral ambient";
        }
    }

    public void Execute(SimulationContext context)
    {
        IReadOnlyList<PlayerId> order = context.World.ActivePlayerOrder;
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i].Value >= PlayerIds.FirstKeeper)
            {
                continue;
            }

            PlayerNotificationSystem.Notify(context, order[i]);
            if (order[i].Value == PlayerIds.Neutral)
            {
                Ambient(context);
            }
        }
    }

    private void Ambient(SimulationContext context)
    {
        WorldState world = context.World;
        int x = context.Rng.NextInt(world.Width - 2) + 1;
        int y = context.Rng.NextInt(world.Height - 2) + 1;
        TerrainDef? lava = context.Database.LavaTerrain;
        if (lava is null || world.Tile(new TilePos(x, y)).TerrainId != lava.TerrainId)
        {
            return;
        }

        int roll = context.Rng.NextInt(LavaRareRange);
        (int effect, Fp32 height) = roll < RareEffectCount
            ? (FirstRareEffect + roll, new Fp32(0))
            : (CommonEffect, CommonEffectHeight);
        var heading = new Dk2Angle((ushort)(context.Rng.NextInt(0x800) & 0x7FF));
        context.RequestEffect(Name, ViewEffectRequest.AtTileCentre(new EffectId((ushort)effect),
            new PlayerId(PlayerIds.Neutral), new TilePos(x, y), height, heading));
    }
}
