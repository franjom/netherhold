// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.AI.Players;
using DK2.Core;
using DK2.Simulation.Players;

namespace DK2.AI.Tests.Players;

public partial class CampaignPlayerTests
{
    [Fact]
    public void AVisibleCorpseStartsNoDefenceResponse()
    {
        PlayerVisibleThing body = Raider(0, new TilePos(20, 4)) with { IsCorpse = true };
        PlayerVisibleThing[] party = [Defender(1, new TilePos(2, 2)), Defender(2, new TilePos(3, 2))];
        PlayerObservation view = Observe(1, map: DefenceMap, gold: 0, rooms: [], things: [body, .. party],
            creatures: [.. party.Select(p => Flower(p, 6))]);
        Assert.DoesNotContain(Player().Decide(view).Actions, a => a is PlayerAction.PickUp);
    }
}
