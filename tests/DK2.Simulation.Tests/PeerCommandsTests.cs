// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Tests;

/// <summary>ADR-0724 R2 and R4: a command from another player is accepted only in the sender's own
/// name and only when a human may issue it.</summary>
public class PeerCommandsTests
{
    /// <summary>Command types a peer may never send, with the reason. Every other type is allowed.</summary>
    private static readonly HashSet<Type> Refused =
    [
        typeof(GiveGoldCommand), // as the mana gift
        typeof(GiveManaCommand), // until the session validates recipient membership and UI amount bounds
        typeof(GrantCreatureLevelCommand), // computer keeper only
        typeof(MintWageCommand), // computer keeper only
        typeof(MoveLocateCacheCommand), // the computer keepers' host
        typeof(HostClockCommand), // the host's clock; multiplayer has no dance
        typeof(TakeCreatureCommand), // computer keeper only
        typeof(SetKeeperRescuePriorityCommand), // native AI direct write
        typeof(RevealMapCommand), // result screen and cheat
        typeof(DeveloperCheatCommand), // the console only
        typeof(MovePossessedCreatureCommand), // until the simulation validates a pose
        typeof(SetAllianceCommand), // until alliance offers are modelled (consent)
    ];

    /// <summary>A refused type, or a computer keeper's drop: it skips the drop gate a person's own passes.</summary>
    private static bool IsRefused(PlayerCommand command)
    {
        return Refused.Contains(command.GetType()) || command is DropCommand { ByComputer: true };
    }

    /// <summary>Large enough for every codec sample's tiles.</summary>
    private const int MapSize = 16;

    [Fact]
    public void EveryCommandType_IsEitherAllowedOrNamedAsRefused()
    {
        // CommandCodecTests.EveryCommandType_HasASample keeps the samples complete, so a new
        // command type lands here and needs a decision.
        foreach (PlayerCommand command in CommandCodecTests.Samples())
        {
            Assert.True(PeerCommands.IsAllowedFromPeer(command) != IsRefused(command),
                $"{command.GetType().Name}: allowed and refused lists disagree");
        }
    }

    [Fact]
    public void AnAllowedCommand_FromItsOwnPlayer_DecodesUnchanged()
    {
        foreach (PlayerCommand command in CommandCodecTests.Samples().Where(PeerCommands.IsAllowedFromPeer))
        {
            Assert.Equal(Encode(command), Encode(Decode(command, command.PlayerId)));
        }
    }

    [Fact]
    public void ACommand_InAnotherPlayersName_IsRefused()
    {
        foreach (PlayerCommand command in CommandCodecTests.Samples().Where(PeerCommands.IsAllowedFromPeer))
        {
            var other = new PlayerId((byte)(command.PlayerId.Value + 1));
            Assert.Throws<InvalidDataException>(() => Decode(command, other));
        }
    }

    [Fact]
    public void ARefusedCommand_IsRefusedEvenFromItsOwnPlayer()
    {
        foreach (PlayerCommand command in CommandCodecTests.Samples().Where(IsRefused))
        {
            Assert.Throws<InvalidDataException>(() => Decode(command, command.PlayerId));
        }
    }

    /// <summary>The computer keeper's build lays a tile it cannot pay for free (Q2016), so a peer may not send one,
    /// nor a mode nobody has.</summary>
    [Theory]
    [InlineData(RoomBuildMode.Direct, true)]
    [InlineData(RoomBuildMode.ComputerKeeper, false)]
    [InlineData((RoomBuildMode)200, false)]
    public void AComputerKeepersRoomBuild_IsRefusedFromAPeer(RoomBuildMode mode, bool allowed)
    {
        BuildRoomCommand command = BuildRoomCommand.At(P, RoomTypeId.Treasury, new TilePos(1, 1)) with { Mode = mode };
        if (allowed)
        {
            Assert.Equal(Encode(command), Encode(Decode(command, P)));
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => Decode(command, P));
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, MapSize)]
    [InlineData(MapSize, 3)]
    [InlineData(int.MinValue, int.MaxValue)]
    public void ATileOffTheMap_IsRefused(int x, int y)
    {
        var off = new TilePos(x, y);
        PlayerCommand[] commands =
        [
            new TagTilesCommand(P, [new TilePos(1, 1), off], true),
            new BuildRoomCommand(P, RoomTypeId.Treasury, [off]),
            new SellRoomCommand(P, [off]),
        ];
        foreach (PlayerCommand command in commands)
        {
            Assert.Throws<InvalidDataException>(() => Decode(command, P));
        }
    }

    [Fact]
    public void MoreTilesThanTheMapHas_IsRefused()
    {
        TilePos[] tiles = [.. Enumerable.Repeat(new TilePos(1, 1), MapSize * MapSize + 1)];

        Assert.Throws<InvalidDataException>(() => Decode(new TagTilesCommand(P, tiles, true), P));
    }

    [Fact]
    public void ASellWaveReachingOffTheMap_IsRefused()
    {
        Assert.Throws<InvalidDataException>(() => Decode(SellRoomCommand.Rect(P, 2, 2, MapSize, 4), P));
        Assert.Equal(SellRoomCommand.Rect(P, 2, 2, MapSize - 1, 4).Max,
            ((SellRoomCommand)Decode(SellRoomCommand.Rect(P, 2, 2, MapSize - 1, 4), P)).Max);
    }

    private static readonly PlayerId P = new PlayerId(3);

    private static PlayerCommand Decode(PlayerCommand command, PlayerId sender)
    {
        return PeerCommands.Read(new BinaryReader(new MemoryStream(Encode(command))), sender, MapSize, MapSize);
    }

    private static byte[] Encode(PlayerCommand command)
    {
        var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream))
        {
            CommandCodec.Write(w, command);
        }

        return stream.ToArray();
    }
}
