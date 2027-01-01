// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Buffers.Binary;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Tools;

namespace DK2.Tools.Tests;

public sealed class PacketLogTests
{
    [Fact]
    public void ManaGiftTargetAboveTheTypedRangeDoesNotAliasAnotherPlayer()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0x0103, 200, 0, 120));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Throws<InvalidDataException>(() => packet.At(1, new PacketEntityMap()));
        }
        finally
        {
            File.Delete(path);
        }
    }
    [Fact]
    public void ManaAndGoldGiftPacketsPreserveSignedAmountAndTargetWord()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0xFEED0004, unchecked((uint)-200), 0, 120), (0xFEED0004, unchecked((uint)-200), 0, 119));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            IReadOnlyList<PlayerCommand> gifts = [.. packet.At(1, new PacketEntityMap()).All];
            Assert.Equal(2, gifts.Count);
            GiveManaCommand command = Assert.IsType<GiveManaCommand>(gifts[0]);
            Assert.Equal(new GiveGoldCommand(new PlayerId(3), new PlayerId(4), new GoldAmount(-200)) { TargetHighWord = 0xFEED }, gifts[1]);
            Assert.Equal(new PlayerId(3), command.PlayerId);
            Assert.Equal(new PlayerId(4), command.Target);
            Assert.Equal(new ManaAmount(-200), command.Amount);
            Assert.Equal(0xFEED, command.TargetHighWord);
            Assert.Equal(unchecked((int)0xFEED0004), command.TargetMessageData);
        }
        finally
        {
            File.Delete(path);
        }
    }
    [Fact]
    public void ObjectAndTrapSlapPacketsResolveTheTargetWordAndPreserveHeading()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0xFEED0047, 0xFFFF06CD, 0, 63), (0xFADE0048, 0xDEAD0123, 0, 64));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Contains((1L, 71u, PacketEntityKind.Object), packet.EntityReferences);
            Assert.Contains((1L, 72u, PacketEntityKind.Trap), packet.EntityReferences);
            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(71, 1, 171, PacketEntityKind.Object);
            map.Add(72, 1, 172, PacketEntityKind.Trap);
            IReadOnlyList<PlayerCommand> commands = packet.At(1, map).All;
            SlapObjectCommand slapObject = Assert.IsType<SlapObjectCommand>(commands[0]);
            SlapTrapCommand slapTrap = Assert.IsType<SlapTrapCommand>(commands[1]);
            Assert.Equal(new PlayerId(3), slapObject.PlayerId);
            Assert.Equal(new ObjectId(171), slapObject.ObjectId);
            Assert.Equal(new Dk2Angle(0x6CD), slapObject.Angle);
            Assert.Equal(new PlayerId(3), slapTrap.PlayerId);
            Assert.Equal(172, slapTrap.TrapId.Value);
            Assert.Equal(new Dk2Angle(0x123), slapTrap.Heading);
        }
        finally
        {
            File.Delete(path);
        }
    }
    [Fact]
    public void TempleSpellPacketPreservesTheSpellByteAndWorldPoint()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0xFEED0007, 8192, 12288, 135));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            OfferSpellToTempleCommand command = Assert.IsType<OfferSpellToTempleCommand>(Assert.Single(packet.At(1, new PacketEntityMap()).All));
            Assert.Equal(7, command.SpellId);
            Assert.Equal(new FpPosition2(new Fp32(8192), new Fp32(12288)), command.Position);
        }
        finally
        {
            File.Delete(path);
        }
    }
    [Fact]
    public void RescuePriorityPacketUsesTheTargetWordAndWholeEnableDword()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0xFEED0047, 0x80000000, 0, 106), (0xFADE0047, 0, 0, 106));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Contains((1L, 71u, PacketEntityKind.Creature), packet.EntityReferences);
            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(71, 1, 171, PacketEntityKind.Creature);
            IReadOnlyList<PlayerCommand> commands = packet.At(1, map).All;
            SetRescuePriorityCommand set = Assert.IsType<SetRescuePriorityCommand>(commands[0]);
            Assert.Equal(new PlayerId(3), set.PlayerId);
            Assert.Equal(171, set.CreatureId);
            Assert.True(set.Enabled);
            Assert.False(Assert.IsType<SetRescuePriorityCommand>(commands[1]).Enabled);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ObjectSpellPacketRequiresAnObjectMapAndPreservesSpellAndFlags()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0x00060002, 0xFEED0047, 0, 56));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Contains((1L, 71u, PacketEntityKind.Object), packet.EntityReferences);
            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(71, 1, 171, PacketEntityKind.Creature);
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Set(71, 1, 271, PacketEntityKind.Object);
            CastSpellOnObjectCommand command = Assert.IsType<CastSpellOnObjectCommand>(Assert.Single(packet.At(1, map).All));
            Assert.Equal(new PlayerId(3), command.PlayerId);
            Assert.Equal(2, command.SpellId);
            Assert.Equal(new ObjectId(271), command.ObjectId);
            Assert.Equal(KeeperSpellCastFlags.InterfaceTile | KeeperSpellCastFlags.AlternateTarget, command.Flags);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void PossessionSpecialPacketsKeepTheirFlagsAndRequireBothObservedFearIds()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0, 0, 0, 30), (0, 0, 0, 31), (1, 0, 0, 39),
            (0xFEED0047, 0xFADE0048, 0x123407D0, 137), (5, 6, 0, 29),
            (0x20005800, 0x20006800, 0x1000, 27), (0, 0, 0, 38), (2, 0, 0, 39), (3, 0, 0, 39));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Contains((1L, 71u, PacketEntityKind.Creature), packet.EntityReferences);
            Assert.Contains((1L, 72u, PacketEntityKind.Creature), packet.EntityReferences);
            var map = new PacketEntityMap();
            map.Add(71, 1, 171, PacketEntityKind.Creature);
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(72, 1, 172, PacketEntityKind.Creature);
            IReadOnlyList<PlayerCommand> commands = packet.At(1, map).All;
            Assert.IsType<TogglePossessionFormCommand>(commands[0]);
            Assert.IsType<TogglePossessionPrayerCommand>(commands[1]);
            Assert.True(Assert.IsType<SetSniperModeCommand>(commands[2]).On);
            FrightenPossessedCreatureCommand fear = Assert.IsType<FrightenPossessedCreatureCommand>(commands[3]);
            Assert.Equal((new CreatureId(171), new CreatureId(172), new FearAmount(2000)),
                (fear.Target, fear.Source, fear.Amount));
            Assert.Equal((5, 6), (Assert.IsType<ToggleSneakCommand>(commands[4]).TileX,
                Assert.IsType<ToggleSneakCommand>(commands[4]).TileY));
            Assert.Equal(new PossessionAim(new FpPosition3(new Fp32(0x5800), new Fp32(0x6800), new Fp32(0x1000)), new Dk2Angle(0x200), new Dk2Angle(0x200)),
                Assert.IsType<HypnotiseCommand>(commands[5]).Aim);
            Assert.IsType<DismissFollowersCommand>(commands[6]);
            Assert.False(Assert.IsType<SetSniperModeCommand>(commands[7]).On);
            Assert.True(Assert.IsType<SetSniperModeCommand>(commands[8]).On);
        }
        finally { File.Delete(path); }
    }
    [Theory]
    [InlineData(122351u, 221220u)]
    [InlineData(111273u, 222521u)]
    public void CreateImpCastsWithinOneTileRetainDistinctInputs(uint x, uint y)
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (4, x, y, 54), (4, x + 1, y + 1, 54));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            IReadOnlyList<PlayerCommand> commands = PacketLog.Read(path, 1, 69).At(1, new PacketEntityMap()).All;
            CreateImpCommand first = Assert.IsType<CreateImpCommand>(commands[0]);
            CreateImpCommand second = Assert.IsType<CreateImpCommand>(commands[1]);
            Assert.Equal(first.At, second.At);
            Assert.NotEqual(first, second);
            Assert.Equal(new FpPosition2(new Fp32((int)x), new Fp32((int)y)), first.Position);
            var firstHash = Hash64.Start();
            var secondHash = Hash64.Start();
            first.HashInto(ref firstHash);
            second.HashInto(ref secondHash);
            Assert.NotEqual(firstHash.Value, secondHash.Value);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AGuiButtonPacketCarriesTheCategoryThenTheId_AndAWideValueMatchesNothing()
    {
        // 114 (0x00513EB0): the category in the dword at +0x0, the id at +0x4 (ADR-0670). 0x004C7A50
        // compares each whole with a body byte, so a value above 255 fires no record.
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (3, 6, 0, 114), (0x103, 6, 0, 114));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            GuiButtonCommand press = Assert.IsType<GuiButtonCommand>(Assert.Single(
                PacketLog.Read(path, 1, 69).At(1, new PacketEntityMap()).All));
            Assert.Equal(GuiButtonTarget.Door(6), press.Target);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void CreateImpPacketKeepsSignedCoordinatesOutsideTheMap()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (4, uint.MaxValue, 1337, 54));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            CreateImpCommand cast = Assert.IsType<CreateImpCommand>(Assert.Single(
                PacketLog.Read(path, 1, 69).At(1, new PacketEntityMap()).All));
            Assert.Equal(new FpPosition2(new Fp32(-1), new Fp32(1337)), cast.Position);
            Assert.Equal(new TilePos(-1, 0), cast.At);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ReadsRecordedTurnsAndRequiresObservedCreatureIds()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (Pack(12, 20), Pack(13, 21), 0, 40), (453, 0, 0, 57));
        Turn(bytes, 3, (453, 0, 0, 57), (7u << 12, 9u << 12, 1u << 24, 61));
        Turn(bytes, 4);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 2, 69);
            Assert.Equal(4, packet.ActionCount);

            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(2, map));
            map.Add(453, 1, 8, PacketEntityKind.Creature);
            map.Add(453, 2, 9, PacketEntityKind.Creature);

            IReadOnlyList<PlayerCommand> early = packet.At(1, map).All;
            TagTilesCommand tag = Assert.IsType<TagTilesCommand>(early[0]);
            Assert.Equal(4, tag.Tiles.Count);
            Assert.Equal(8, Assert.IsType<PickUpCreatureCommand>(early[1]).CreatureId);

            IReadOnlyList<PlayerCommand> hand = packet.At(2, map).All;
            Assert.Equal(9, Assert.IsType<PickUpCreatureCommand>(hand[0]).CreatureId);
            DropCommand drop = Assert.IsType<DropCommand>(hand[1]);
            Assert.Equal((7, 9), (drop.Tile.X, drop.Tile.Y));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SpecialActivationRequiresObservedObjectMapping()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (1128, 0, 0, 88));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Contains(packet.EntityReferences, reference =>
                reference == (1L, 1128u, PacketEntityKind.Object));
            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(1128, 1, 1, PacketEntityKind.Creature);
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Set(1128, 1, 1, PacketEntityKind.Object);
            ActivateSpecialCommand command = Assert.IsType<ActivateSpecialCommand>(Assert.Single(packet.At(1, map).All));
            Assert.Equal((new PlayerId(3), 1, 0), (command.PlayerId, command.ObjectId, command.TargetId));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AResyncsPairReplacesTheMapsFromItsTurn_EarlierTurnsKeepTheMaps()
    {
        var map = new PacketEntityMap();
        map.Add(435, 3000, 16, PacketEntityKind.Creature);
        map.Add(435, 3521, 70, PacketEntityKind.Creature);

        map.Set(435, 3521, 52, PacketEntityKind.Creature);

        Assert.True(map.TryResolve(435, 3520, PacketEntityKind.Creature, out int before));
        Assert.True(map.TryResolve(435, 3600, PacketEntityKind.Creature, out int after));
        Assert.Equal((16, 52), (before, after));
    }

    [Fact]
    public void SpecialActivationCarriesItsTargetCreatureFromTheWordField()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (1128, 0x00070000u | 447, 0, 88));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Contains(packet.EntityReferences, reference =>
                reference == (1L, 447u, PacketEntityKind.Creature));
            var map = new PacketEntityMap();
            map.Set(1128, 1, 1, PacketEntityKind.Object);
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(447, 1, 12, PacketEntityKind.Creature);
            ActivateSpecialCommand command = Assert.IsType<ActivateSpecialCommand>(Assert.Single(packet.At(1, map).All));
            Assert.Equal((1, 12), (command.ObjectId, command.TargetId));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SelectedHeaderOffsetRebasesPlaybackAndRequiresEnoughCompleteRecords()
    {
        var bytes = new List<byte>(new byte[83]);
        for (uint turn = 100; turn <= 10100; turn++)
        {
            Turn(bytes, turn);
        }

        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            Assert.Equal(0, PacketLog.Read(path, 10001, 83).ActionCount);
            Assert.Throws<InvalidDataException>(() => PacketLog.Read(path, 10002, 83));
            Assert.Throws<InvalidDataException>(() => PacketLog.Read(path, 10002, 69));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void CsvRequiresTypesAndUsesTheLatestSlotOccupant()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "original,from_turn,ours\n450,2,1\n");
            Assert.Throws<InvalidDataException>(() => PacketEntityMap.Read(path));
            File.WriteAllText(path, "original,from_turn,ours,kind\n450,2,1,Creature\n450,10,1,Object\n");
            var map = PacketEntityMap.Read(path);
            Assert.True(map.TryResolve(450, 9, PacketEntityKind.Creature, out int creature));
            Assert.Equal(1, creature);
            Assert.False(map.TryResolve(450, 10, PacketEntityKind.Creature, out _));
            Assert.True(map.TryResolve(450, 10, PacketEntityKind.Object, out int item));
            Assert.Equal(1, item);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void CreatureSpellUsesSecondFieldMappingAndPreservesPackedFlags()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (6u | (4u << 16), 442, 0, 55));
        Turn(bytes, 3, (6, 442, 0, 55));
        Turn(bytes, 4);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 2, 69);
            Assert.Equal(new[] { (1L, 442u, PacketEntityKind.Creature), (2L, 442u, PacketEntityKind.Creature) }, packet.EntityReferences);
            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(442, 1, 7, PacketEntityKind.Object);
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map = new PacketEntityMap();
            map.Add(442, 1, 8, PacketEntityKind.Creature);
            map.Add(442, 2, 9, PacketEntityKind.Creature);
            Assert.Equal(new CastSpellOnCreatureCommand(3, 6, 8, 4), Assert.Single(packet.At(1, map).All));
            Assert.Equal(new CastSpellOnCreatureCommand(3, 6, 9), Assert.Single(packet.At(2, map).All));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The owner's Level 2 casts: spell 4 at (97305, 173923) in 1/4096 tile is
    /// tile (23, 42), where the probe saw the new imp appear.</summary>
    [Fact]
    public void CreateImpAtAPlaceRetainsItsPoint_AndASpellWithoutAPlaceCastIsNotDecoded()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (4, 97305, 173923, 54));
        Turn(bytes, 3, (6, 97305, 173923, 54));
        Turn(bytes, 4);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 2, 69);
            Assert.Empty(packet.EntityReferences);
            var map = new PacketEntityMap();
            Assert.Equal(new CreateImpCommand(3, new FpPosition2(new Fp32(97305), new Fp32(173923))),
                Assert.Single(packet.At(1, map).All));
            Assert.Throws<InvalidDataException>(() => packet.At(2, map));
        }
        finally { File.Delete(path); }
    }

    private static PacketLog Packet(params (uint First, uint Second, uint Third, uint Kind)[] actions)
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, actions);
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            return PacketLog.Read(path, 1, 69);
        }
        finally { File.Delete(path); }
    }

    /// <summary>Action 54 (0x005132D0): spell byte, flag word, then x and y whole.</summary>
    [Theory]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(5u)]
    [InlineData((uint)KeeperSpellRules.Inferno)]
    [InlineData((uint)TremorRules.SpellId)]
    [InlineData(13u)]
    [InlineData(14u)]
    public void APlaceCastKeepsItsSpellAndPoint_AndAFlaggedOneStops(uint spell)
    {
        var map = new PacketEntityMap();
        Assert.Equal(new CastSpellAtPlaceCommand(3, (byte)spell, 97305, -5),
            Assert.Single(Packet((spell | 0xAB00, 97305, unchecked((uint)-5), 54)).At(1, map).All));
        Assert.Throws<InvalidDataException>(() => Packet((spell | 1 << 16, 97305, 173923, 54)).At(1, map));
    }

    [Fact]
    public void AFlaggedCreateImpIsNotDecoded()
    {
        Assert.Throws<InvalidDataException>(() => Packet((4 | 1 << 16, 97305, 173923, 54)).At(1, new PacketEntityMap()));
    }

    /// <summary>The lever (0x00513E50), the bar (0x00514280) and the Prison (0x00514420) are slots in the word at +0x0.</summary>
    [Fact]
    public void LeverBarAndPrisonSlotsResolveToTheirTile()
    {
        PacketLog packet = Packet((0xABCD0000u | 700, 1, 2, 113), (0xABCD0000u | 701, 1, 2, 124), (0xABCD0000u | 702, 1, 2, 136));
        Assert.Equal(new[] { (1L, 700u, PacketEntityKind.RoomTile), (1L, 701u, PacketEntityKind.RoomTile), (1L, 702u, PacketEntityKind.RoomTile) },
            packet.EntityReferences);
        var map = new PacketEntityMap();
        Assert.Throws<InvalidDataException>(() => packet.At(1, map));
        map.Add(700, 1, 9 | 26 << 16, PacketEntityKind.RoomTile);
        map.Add(701, 1, 10 | 27 << 16, PacketEntityKind.RoomTile);
        map.Add(702, 1, 11 | 28 << 16, PacketEntityKind.RoomTile);
        Assert.Equal(new PlayerCommand[]
        {
            new PullCasinoLeverCommand(3, new TilePos(9, 26)),
            new TogglePrisonCommand(3, new TilePos(10, 27)),
            new OpenPossessedPrisonCommand(3, new TilePos(11, 28)),
        }, packet.At(1, map).All);
    }

    /// <summary>129 (0x005142E0), 105 (0x00513CE0), 122 (0x00513F60) and 123 (0x00513FF0).</summary>
    [Fact]
    public void CancelGoldAndAlliancePacketsKeepTheirFields()
    {
        var map = new PacketEntityMap();
        Assert.Equal(new PlayerCommand[]
        {
            new RemoveCallToArmsCommand(3),
            new WithdrawCounterGoldCommand(3, new GoldAmount(100000)),
            new SetAllianceCommand(3, 4, false),
            new SetAllianceCommand(3, 5, true),
        }, Packet((812, 7, 8, 129), (100000, 7, 8, 105), (0xABCD0004u, 7, 8, 122), (0xABCD0005u, 7, 8, 123)).At(1, map).All);
        Assert.Throws<InvalidDataException>(() => Packet((0x104, 0, 0, 123)).At(1, map));
    }

    /// <summary>Action 48 (0x00512890) sells one tile at once; 49 is the dragged wave.</summary>
    [Fact]
    public void AOneTileSaleIsDirect()
    {
        SellRoomCommand sale = Assert.IsType<SellRoomCommand>(Assert.Single(Packet((9 | 26 << 16, 7, 8, 48)).At(1, new PacketEntityMap()).All));
        Assert.Equal(RoomSellMode.Direct, sale.Mode);
        Assert.Equal(new PlayerId(3), sale.PlayerId);
        Assert.Equal(new TilePos(9, 26), Assert.Single(sale.Tiles));
    }

    [Theory]
    [InlineData(66u, DeveloperCheat.GrantEverything)]
    [InlineData(73u, DeveloperCheat.CompleteTraps)]
    [InlineData(74u, DeveloperCheat.CompleteDoors)]
    [InlineData(76u, DeveloperCheat.HeartInvulnerable)]
    [InlineData(79u, DeveloperCheat.KillHeroes)]
    [InlineData(82u, DeveloperCheat.KillOthersCreatures)]
    [InlineData(83u, DeveloperCheat.DestroyOtherHearts)]
    public void ACheatWithACommandIsDecoded(uint kind, DeveloperCheat cheat)
    {
        Assert.Equal(new DeveloperCheatCommand(3, cheat), Assert.Single(Packet((1, 2, 3, kind)).At(1, new PacketEntityMap()).All));
    }

    /// <summary>The no-op handler (32, 44), the quick save (100), and a game speed action that leaves the speed at 4:
    /// 45 adds its dword, 46 sets it, and neither stores a speed outside 4 to 15.</summary>
    [Theory]
    [InlineData(32u, 5u)]
    [InlineData(44u, 5u)]
    [InlineData(100u, 5u)]
    [InlineData(45u, 0u)]
    [InlineData(45u, 12u)]
    [InlineData(45u, 0xFFFFFFFFu)]
    [InlineData(45u, 0xFFFFFFFCu)]
    [InlineData(45u, 0xFFFFFFFBu)]
    [InlineData(46u, 3u)]
    [InlineData(46u, 4u)]
    [InlineData(46u, 16u)]
    public void AnActionThatChangesNoTurnIsSkipped(uint kind, uint first)
    {
        Assert.Empty(Packet((first, 6, 7, kind)).At(1, new PacketEntityMap()).All);
    }

    /// <summary>DK2's turns read the game speed (0x004D62A2, 0x004E070A) and ours is fixed, so a change stops.</summary>
    [Theory]
    [InlineData(45u, 1u)]
    [InlineData(45u, 11u)]
    [InlineData(46u, 5u)]
    [InlineData(46u, 15u)]
    public void AGameSpeedChangeStops(uint kind, uint first)
    {
        Assert.Throws<InvalidDataException>(() => Packet((first, 6, 7, kind)).At(1, new PacketEntityMap()));
    }

    /// <summary>The ids of game-actions.md section 4.1 that stop the replay say why.</summary>
    [Fact]
    public void AnUndecodedActionStopsWithItsReason()
    {
        uint[] undecoded = [1, 20, 33, 37, 42, 43, 45, 46, 58, 60, 67, 68, 69, 70, 71, 72, 77, 78, 80, 81, 84, 85, 101, 102, 118, 121, 125, 130];
        Assert.Equal(undecoded, Enumerable.Range(0, 256).Select(id => (uint)id).Where(id => PacketLog.WhyNotDecoded((PacketActionKind)id) is not null));
        Assert.All(undecoded, kind => Assert.Contains(PacketLog.WhyNotDecoded((PacketActionKind)kind)!,
            Assert.Throws<InvalidDataException>(() => Packet((5, 2, 3, kind)).At(1, new PacketEntityMap())).Message));
        Assert.Contains("no handler", Assert.Throws<InvalidDataException>(() => Packet((1, 2, 3, 200)).At(1, new PacketEntityMap())).Message);
    }

    /// <summary>Gold is mapped to the tile its DK2 pile lay on, and the pile picked up is
    /// whichever of ours the resolver finds there; none there still yields a pickup, of
    /// nothing, which the hand ignores and the replay's resolver counts as a miss.</summary>
    [Fact]
    public void GoldIntoTheHandResolvesByTile_AndLocalInterfaceActionsAreIgnored()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (1176, 0, 0, 59), (0, 0, 0, 75), (1, 0, 0, 92), (0, 0, 0, 134));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 1, 69);
            Assert.Equal(new[] { (1L, 1176u, PacketEntityKind.GoldTile) }, packet.EntityReferences);
            var map = new PacketEntityMap();
            map.Add(1176, 1, 33 * 40 + 19, PacketEntityKind.GoldTile);
            Assert.Throws<InvalidOperationException>(() => packet.At(1, map));
            Assert.Equal(new PickUpObjectCommand(3, 77),
                Assert.Single(packet.At(1, map, tile => tile == 33 * 40 + 19 ? 77 : 0).All));
            Assert.Equal(new PickUpObjectCommand(3, 0), Assert.Single(packet.At(1, map, _ => 0).All));
        }
        finally { File.Delete(path); }
    }

    /// <summary>Actions 51 and 53 sell the door and the trap on a packed tile (0x00513240, 0x005132A0).</summary>
    [Fact]
    public void ASaleNamesTheDoorsOrTrapsTile()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 10, (9 | 26 << 16, 0, 0, 51));
        Turn(bytes, 11, (9 | 26 << 16, 0, 0, 53));
        Turn(bytes, 12);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 2, 69);
            Assert.Equal(new SellDoorCommand(new PlayerId(3), new TilePos(9, 26)), Assert.Single(packet.At(1, new PacketEntityMap()).All));
            Assert.Equal(new SellTrapCommand(new PlayerId(3), new TilePos(9, 26)), Assert.Single(packet.At(2, new PacketEntityMap()).All));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The owner's Level 5 door lock (<c>l5live.sav</c>, turns 4013 and 4071): action 93 names
    /// door slot 1982, at (9,26) in the capture, with 1 then 0 in the second field. The handler
    /// <c>0x00513800</c> reads only the slot word (+0x0) and the player (+0x10), then toggles.</summary>
    [Fact]
    public void DoorLockResolvesTheDoorsTile_AndIgnoresTheSecondField()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 4013, (1982, 1, 0, 93));
        Turn(bytes, 4014, (0xABCD0000u | 1982, 0, 0, 93));
        Turn(bytes, 4015);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 2, 69);
            Assert.Equal(new[] { (1L, 1982u, PacketEntityKind.DoorTile), (2L, 1982u, PacketEntityKind.DoorTile) },
                packet.EntityReferences);
            var map = new PacketEntityMap();
            Assert.Throws<InvalidDataException>(() => packet.At(1, map));
            map.Add(1982, 1, 9 | 26 << 16, PacketEntityKind.DoorTile);
            var expected = new LockDoorCommand(new PlayerId(3), new TilePos(9, 26));
            Assert.Equal(expected, Assert.Single(packet.At(1, map).All));
            Assert.Equal(expected, Assert.Single(packet.At(2, map).All));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The owner's Level 4 possession (<c>l4live.sav</c>, turns 6282, 6300, 6312 and 6388):
    /// action 25's word splits into Z and heading; 26 packs X with yaw, Y with pitch, and Z with
    /// the melee bit and the slot nibble; 21 carries nothing the command reads.</summary>
    [Fact]
    public void PossessionStreamDecodesMoveActAndLeave()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (51187, 41704, 0x04000A3D, 25), (0x2160DDC3, 0x1C40B974, 0x30001A3D, 26));
        Turn(bytes, 3, (0x2160DDC3, 0x1C40B974, 0x380017D0, 26), (0, 0, 3, 21));
        Turn(bytes, 4);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var packet = PacketLog.Read(path, 2, 69);
            Assert.Empty(packet.EntityReferences);
            var map = new PacketEntityMap();

            IReadOnlyList<PlayerCommand> first = packet.At(1, map).All;
            Assert.Equal(new MovePossessedCreatureCommand(3, new PossessionPose(
                new FpPosition3(new Fp32(51187), new Fp32(41704), new Fp32(0xA3D)), new Dk2Angle(0x400))), first[0]);
            ActPossessedCreatureCommand act = Assert.IsType<ActPossessedCreatureCommand>(first[1]);
            Assert.Equal((0xDDC3, 0xB974, 0x1A3D), act.Aim.PacketOrigin);
            Assert.Equal((0x216, 0x1C4), (act.Aim.Yaw.Value, act.Aim.Pitch.Value));
            Assert.Equal((false, 3), (act.Melee, (int)act.Slot.Value));

            IReadOnlyList<PlayerCommand> second = packet.At(2, map).All;
            ActPossessedCreatureCommand melee = Assert.IsType<ActPossessedCreatureCommand>(second[0]);
            Assert.Equal((true, 3, 0x17D0), (melee.Melee, (int)melee.Slot.Value, melee.Aim.PacketOrigin.Z));
            Assert.Equal(new LeavePossessionCommand(3), second[1]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void PossessedSlotNibbleIsSigned()
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0, 0, 0xF0000000, 26));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            ActPossessedCreatureCommand act = Assert.IsType<ActPossessedCreatureCommand>(
                Assert.Single(PacketLog.Read(path, 1, 69).At(1, new PacketEntityMap()).All));
            Assert.Equal(-1, act.Slot.Value);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RecordProvenanceIncludesEmptyRecordsAndDoesNotScheduleByStoredStamps()
    {
        var bytes = new List<byte>(new byte[83]);
        Turn(bytes, 4013);
        Turn(bytes, 9000, (453, 0, 0, 57));
        Turn(bytes, 7);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            var log = PacketLog.Read(path, 3, 83);
            Assert.Equal(new[]
            {
                new PacketLog.PacketRecordStamp(new GameTick(1), 4013, 83),
                new PacketLog.PacketRecordStamp(new GameTick(2), 9000, 112),
                new PacketLog.PacketRecordStamp(new GameTick(3), 7, 159),
            }, log.Records);
            Assert.Equal(new[] { (2L, 453u, PacketEntityKind.Creature) }, log.EntityReferences);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(30)]
    [InlineData(46)]
    public void CountFramingRejectsTruncatedRecordsWithoutSearchingForAnotherHeader(int missingBytes)
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (453, 0, 0, 57));
        string path = Path.GetTempFileName();
        try
        {
            // Remove the helper's next-count placeholder, then truncate this record.
            File.WriteAllBytes(path, [.. bytes.Take(bytes.Count - 1 - missingBytes)]);
            Assert.Throws<InvalidDataException>(() => PacketLog.Read(path, 1, 69));
        }
        finally { File.Delete(path); }
    }

    private static uint Pack(uint x, uint y)
    {
        return x | y << 16;
    }

    [Theory]
    [InlineData(40u)]
    [InlineData(41u)]
    public void ATagsCornersAreSignedAndCutToTheMap(uint kind)
    {
        var bytes = new List<byte>(new byte[69]);
        Turn(bytes, 2, (0x0001FFFF, 0x7FFF0001, 0, kind));
        Turn(bytes, 3);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, [.. bytes]);
            TagTilesCommand command = Assert.IsType<TagTilesCommand>(Assert.Single(
                PacketLog.Read(path, 1, 69).At(1, new PacketEntityMap(), mapWidth: 4, mapHeight: 3).All));
            Assert.Equal(kind == 40, command.Tagged);
            Assert.Equal([new TilePos(0, 1), new TilePos(0, 2), new TilePos(1, 1), new TilePos(1, 2)],
                command.Tiles.OrderBy(t => t.X).ThenBy(t => t.Y));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Turn(List<byte> bytes, uint turn,
        params (uint First, uint Second, uint Third, uint Kind)[] actions)
    {
        bytes[^1] = checked((byte)actions.Length);
        byte[] header = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(header, turn);
        header[12] = 1;
        header[13] = 1;
        bytes.AddRange(header);
        foreach ((uint First, uint Second, uint Third, uint Kind) action in actions)
        {
            byte[] body = new byte[18];
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0, 4), action.First);
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4, 4), action.Second);
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8, 4), action.Third);
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(12, 4), action.Kind);
            BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(16, 2), 3);
            bytes.AddRange(body);
        }
        bytes.AddRange(new byte[13]);
    }
}
