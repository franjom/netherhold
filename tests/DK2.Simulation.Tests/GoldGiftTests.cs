// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

/// <summary>Action 119, the multiplayer panel's gold gift (<c>0x00514100</c>).</summary>
public sealed class GoldGiftTests
{
    private static readonly PlayerId Issuer = new PlayerId(3), Target = new PlayerId(4);
    private static readonly TilePos IssuersStore = new TilePos(2, 2), TargetsHeart = new TilePos(6, 6);

    private static (GameDatabase Database, WorldState World) Start(int issuerGold, int targetGold)
    {
        GameDatabase database = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(), [PlayerIds.Neutral, Issuer.Value, Target.Value]);
        RoomRules.Place(database, ref world.Tile(IssuersStore), database.Room(RoomTypeId.Treasury), Issuer.Value);
        RoomRules.Place(database, ref world.Tile(TargetsHeart), database.Room(RoomTypeId.DungeonHeart), Target.Value);
        world.Tile(IssuersStore).GoldHeld = issuerGold;
        world.Tile(TargetsHeart).GoldHeld = targetGold;
        return (database, world);
    }

    private static int Gold(WorldState world, PlayerId player)
    {
        return GoldStore.Total(world, player);
    }

    /// <summary>The last row is a forged packet: its gold comes back from the target, into the issuer's store where
    /// DK2 pays outside any.</summary>
    [Theory]
    [InlineData(1000, 0, 200, 800, 200)]
    [InlineData(1000, 0, 5000, 0, 1000)]
    [InlineData(1000, 500, -200, 1200, 300)]
    public void AGiftMovesAtMostTheIssuersGoldAndTellsBoth(int issuerGold, int targetGold, int requested, int left, int received)
    {
        (GameDatabase database, WorldState world) = Start(issuerGold, targetGold);
        new GameSimulation(database, world, seed: 1, []).Tick(InputFrame.Of(
            new GiveGoldCommand(Issuer, Target, new GoldAmount(requested)) { TargetHighWord = 0xFEED }));

        Assert.Equal((left, received), (Gold(world, Issuer), Gold(world, Target)));
        Assert.Collection(world.Messages.Entries,
            message => Assert.Equal((Issuer, PlayerMessageKind.MultiplayerTransfer, 6, unchecked((int)0xFEED0004)),
                (message.PlayerId, message.Kind, message.Data1, message.Data2)),
            message => Assert.Equal((Target, PlayerMessageKind.MultiplayerTransfer, 7, 3),
                (message.PlayerId, message.Kind, message.Data1, message.Data2)));
    }

    /// <summary>What the target's stores cannot hold lies at its Heart, the place the gift is paid in at.</summary>
    [Fact]
    public void GoldTheTargetCannotStoreFallsAtItsHeart()
    {
        (GameDatabase database, WorldState world) = Start(3000, 0);
        int room = database[VariableTypeId.MaxGoldPerDungeonHeartTile];
        world.Tile(TargetsHeart).GoldHeld = room - 100;

        new GameSimulation(database, world, seed: 1, []).Tick(InputFrame.Of(new GiveGoldCommand(Issuer, Target, new GoldAmount(600))));

        Assert.Equal((2400, room), (Gold(world, Issuer), Gold(world, Target)));
        ObjectState pile = Assert.Single(world.Objects, o => o.ObjectTypeId == FloorGold.FloorGoldObjectId && o.TileIndex == world.TileIndex(TargetsHeart) && o.GoldHeld == 500);
        Assert.Equal(PlayerIds.Neutral, pile.OwnerPlayerId);
    }
}
