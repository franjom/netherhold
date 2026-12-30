// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>
/// Q1595: DK2 pays each swing at a finite seam as the difference of the two
/// healths' independent shares of the seam's gold — floor(old x G/H) minus
/// floor(new x G/H), each division separate (0x00497347-0x00497385) — not the
/// difference of two truncated running totals. On the fixture's 3000/660 seam,
/// swung 60 health a time, that is 273 on eight swings and 272 on three, 3000
/// in total (docs/research/functions/004971D0.md).
/// </summary>
public sealed class Q1595MiningRoundingTests
{
    private static readonly TilePos Seam = new TilePos(5, 5);

    [Fact]
    public void TheFirstSwingOfAFreshSeamPaysItsIndependentShare()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        ref TileState tile = ref world.Tile(Seam);
        TerrainDef terrain = db.TerrainById(tile.TerrainId);

        // The seam the owner measured: 3000 gold over 660 health.
        Assert.Equal(3000, terrain.GoldValue);
        Assert.Equal(660, terrain.MaxHealth);
        Assert.Equal(660, tile.Health);

        tile.SetTaggedBy(PlayerIds.FirstKeeper, true);
        int oldHealth = tile.Health;
        TileWorkResult result = TileWorkRules.Apply(
            db, ref tile, TileWorkKind.MineGold, PlayerIds.FirstKeeper);
        int newHealth = oldHealth + result.HealthDelta;

        // DK2's per-swing share (0x00497347-0x00497385), computed independently
        // of the production helper: each health's share of the gold, floored,
        // then differenced.
        int expected = (int)((long)oldHealth * terrain.GoldValue / terrain.MaxHealth)
            - (int)((long)newHealth * terrain.GoldValue / terrain.MaxHealth);

        Assert.Equal(-60, result.HealthDelta);
        Assert.Equal(273, expected);
        Assert.Equal(expected, result.GoldReleased);
    }

    [Fact]
    public void EverySwingPaysItsOwnShareInOrderAndTheSeamIsWorthExactlyItsGold()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, PlayerIds.FirstKeeper]);
        ref TileState tile = ref world.Tile(Seam);
        TerrainDef terrain = db.TerrainById(tile.TerrainId);

        tile.SetTaggedBy(PlayerIds.FirstKeeper, true);

        var payouts = new List<int>();
        int total = 0;
        while (tile.TerrainId == Dk2TerrainFixture.Gold && payouts.Count < 100)
        {
            int oldHealth = tile.Health;
            TileWorkResult result = TileWorkRules.Apply(
                db, ref tile, TileWorkKind.MineGold, PlayerIds.FirstKeeper);
            // The final swing converts the tile, so the health after comes from
            // the applied delta, never the converted tile's reset health.
            int newHealth = oldHealth + result.HealthDelta;

            int expected = (int)((long)oldHealth * terrain.GoldValue / terrain.MaxHealth)
                - (int)((long)newHealth * terrain.GoldValue / terrain.MaxHealth);
            Assert.Equal(expected, result.GoldReleased);

            payouts.Add(result.GoldReleased);
            total += result.GoldReleased;
        }

        // The ordered sequence the per-swing shares give on 3000/660 at 60 a
        // swing, and the seam's whole worth.
        Assert.Equal([273, 273, 273, 272, 273, 273, 273, 272, 273, 273, 272], payouts);
        Assert.Equal(3000, total);
    }
}
