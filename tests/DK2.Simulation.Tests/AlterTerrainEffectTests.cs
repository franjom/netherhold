// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Tests;

/// <summary>Trigger action 22 (Alter Terrain) ends both changed paths with effect <c>0x146</c> at the
/// tile centre through world slot <c>+0x38C</c> (<c>0x0051965B</c>-<c>0x005196AB</c>); a tile that already
/// carries the terrain returns before it (<c>0x00519484</c>).</summary>
public sealed class AlterTerrainEffectTests
{
    private const int OneBasedX = 5;
    private const int OneBasedY = 5;

    private static ListEventSink Run(byte terrainId, int x = OneBasedX, int y = OneBasedY)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.FirstKeeper]);
        TriggerRecord action = new ActionTriggerRecord(new byte[16])
        {
            Body = new byte[8], TriggerId = 0xFFFF, Type = 22,
            Parameters = new Dictionary<string, long>
            {
                ["TerrainId"] = terrainId, ["PlayerId"] = PlayerIds.FirstKeeper, ["PosX"] = x, ["PosY"] = y,
            },
        };
        var simulation = new GameSimulation(database, world, seed: 42, [], new TriggerTree([action], action.TriggerId));
        var events = new ListEventSink();
        simulation.ObserveWith(events);
        simulation.Tick();
        return events;
    }

    [Theory]
    [InlineData(Dk2TerrainFixture.ClaimedPath)]
    [InlineData(Dk2TerrainFixture.LairTerrain)]
    public void AChangedTileRequestsEffect326AtItsCentre(byte terrainId)
    {
        ListEventSink events = Run(terrainId);

        ViewEffectRequest request = Assert.Single(events.Events, e => e.EffectRequest is not null).EffectRequest!.Value;
        Assert.Equal(new EffectId(0x146), request.EffectId);
        Assert.Equal(PlayerIds.FirstKeeper, request.Owner.Value);
        Assert.Equal(CreatureState.CentreOf(OneBasedX - 1), request.Position.X.Raw);
        Assert.Equal(CreatureState.CentreOf(OneBasedY - 1), request.Position.Y.Raw);
        Assert.Equal(0, request.Height.Raw);
    }

    [Fact]
    public void ATileAlreadyCarryingTheTerrainRequestsNothing()
    {
        ListEventSink events = Run(Dk2TerrainFixture.Rock);

        Assert.DoesNotContain(events.Events, e => e.EffectRequest is not null);
    }

    [Fact]
    public void AnOffMapTileRequestsNothing()
    {
        ListEventSink events = Run(Dk2TerrainFixture.ClaimedPath, x: 500, y: 500);

        Assert.DoesNotContain(events.Events, e => e.EffectRequest is not null);
    }
}
