// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art.Kmf;
using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public sealed class CreatureHeadTableTests
{
    private static FpPosition3 P(int x)
    {
        return new FpPosition3(new Fp32(x), new Fp32(x + 1), new Fp32(x + 2));
    }

    /// <summary>The strike point (id 0, <c>0x00498F08</c>) is recorded beside the head and the held gem, and found as a creature's drawn point.</summary>
    [Fact]
    public void TheStrikePointIsRecordedBesideTheHeadAndTheHeldGem()
    {
        var heads = new CreatureHeadTable();
        var creature = new CreatureId(7);

        heads.Set(creature, P(10), P(20), P(30));

        Assert.Equal(P(10), heads.Attachment(creature, KmfControlPoint.Head).Point);
        Assert.Equal(P(20), heads.Attachment(creature, KmfControlPoint.HeldGem).Point);
        Assert.Equal(P(30), heads.Attachment(creature, 0).Point);
        Assert.Null(heads.Attachment(creature, 10002).Point);
        Assert.True(heads.Attachment(creature, 0).CreatureExists);
    }

    [Fact]
    public void AClipWithoutTheStrikePointHasNoneAndAnUntrackedCreatureIsGone()
    {
        var heads = new CreatureHeadTable();
        heads.Set(new CreatureId(7), P(10), null, null);

        Assert.Equal(EffectAttachment.NotFound, heads.Attachment(new CreatureId(7), 0));
        Assert.Equal(EffectAttachment.Gone, heads.Attachment(new CreatureId(8), 0));
        // A two-argument write (the older callers') leaves the strike point empty.
        heads.Set(new CreatureId(7), P(1), P(2));
        Assert.Equal(EffectAttachment.NotFound, heads.Attachment(new CreatureId(7), 0));
    }
}
