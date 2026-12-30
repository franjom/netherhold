// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The effects a used Special asks for (0xBA and 0xBC to 0xC7, <c>0x004A3FC0</c> and its arms): the shipped
/// definition of each draws all the elements it names and ends by itself.</summary>
public sealed class SpecialUsedEffectTests
{
    [InstallTheory]
    [InlineData(0xBA, "Special increase level")]
    [InlineData(0xBC, "Special Reveal Map")]
    [InlineData(0xBD, "Special Make Safe")]
    [InlineData(0xBE, "Special Destroy walls")]
    [InlineData(0xBF, "Special Increase Gold")]
    [InlineData(0xC0, "Special Mana Boost")]
    [InlineData(0xC1, "Special Stun Imps")]
    [InlineData(0xC2, "Special Create Imps")]
    [InlineData(0xC3, "Special make happy")]
    [InlineData(0xC4, "Special Make Unhappy")]
    [InlineData(0xC5, "Special Kill Creature")]
    [InlineData(0xC6, "Special Hidden Land")]
    [InlineData(0xC7, "Special Heal All")]
    public void TheShippedEffectDrawsItsElementsAndEnds(int id, string name)
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        EffectDef effect = database.Effects[(ushort)id];
        Assert.Equal(name, effect.Name);
        long milliseconds = 0;
        var draw = new EffectDrawList(database, 7, () => new EffectTime(milliseconds), floorHeight: _ => default);
        draw.Model.Request(new ViewEffectRequest(new EffectId(effect.EffectId), new PlayerId(PlayerIds.Neutral),
            new FpPosition3(new Fp32(50000), new Fp32(60000), new Fp32(Fp32.One))));
        var drawn = new HashSet<ushort>();
        for (int step = 0; step < 100; step++)
        {
            draw.Advance();
            drawn.UnionWith(draw.Model.Particles.Select(p => p.Definition.EffectElementId));
            milliseconds += 50;
        }

        Assert.Subset(drawn, effect.GenerateIds.Where(e => e != 0).ToHashSet());
        Assert.Empty(draw.Model.Particles);
    }
}
