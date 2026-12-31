// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation.Tests;

public class PlayerInputTests
{
    private const byte Keeper = 3;
    private readonly PlayerInputTranslator _translator = new PlayerInputTranslator();

    [Theory]
    [InlineData(PlayerToolMode.TagTiles, true)]
    [InlineData(PlayerToolMode.UntagTiles, false)]
    public void TagGestureEmitsOneNormalisedRectangle(PlayerToolMode tool, bool tagged)
    {
        Assert.Empty(Translate(tool, new TilePos(4, 3), PointerButtonTransition.Pressed).All);

        TagTilesCommand command = Assert.IsType<TagTilesCommand>(
            Assert.Single(Translate(tool, new TilePos(2, 1), PointerButtonTransition.Released).All));

        Assert.Equal(Keeper, command.PlayerId);
        Assert.Equal(tagged, command.Tagged);
        // Marking files the tiles in DK2's spiral from the corner the drag began at (ADR-0288);
        // unmarking has no order to keep.
        TilePos[] expected = tagged
            ? [new TilePos(4, 3), new TilePos(3, 3), new TilePos(3, 2), new TilePos(4, 2),
               new TilePos(4, 1), new TilePos(3, 1), new TilePos(2, 1), new TilePos(2, 2), new TilePos(2, 3)]
            : [new TilePos(2, 1), new TilePos(3, 1), new TilePos(4, 1),
               new TilePos(2, 2), new TilePos(3, 2), new TilePos(4, 2),
               new TilePos(2, 3), new TilePos(3, 3), new TilePos(4, 3)];
        Assert.Equal(expected, command.Tiles);
    }

    [Fact]
    public void BuildGestureKeepsTheRoomSelectedWhenTheDragStarted()
    {
        Translate(PlayerToolMode.BuildRoom, new TilePos(1, 2),
            PointerButtonTransition.Pressed, roomId: RoomTypeId.TrainingRoom);

        BuildRoomCommand command = Assert.IsType<BuildRoomCommand>(Assert.Single(
            Translate(PlayerToolMode.BuildRoom, new TilePos(2, 3),
                PointerButtonTransition.Released, roomId: RoomTypeId.TortureChamber).All));

        Assert.Equal(RoomTypeId.TrainingRoom, command.RoomId);
        // DK2's build wave: from the corner released, a diagonal at a time (room-slab-chain.md §2).
        Assert.Equal(
            [new TilePos(2, 3), new TilePos(2, 2), new TilePos(1, 3), new TilePos(1, 2)],
            command.Tiles);
    }

    [Fact]
    public void SellGestureEmitsTheRectangleOnRelease()
    {
        Translate(PlayerToolMode.SellRoom, new TilePos(5, 6), PointerButtonTransition.Pressed);

        SellRoomCommand command = Assert.IsType<SellRoomCommand>(Assert.Single(
            Translate(PlayerToolMode.SellRoom, new TilePos(6, 6),
                PointerButtonTransition.Released).All));

        Assert.Equal([new TilePos(6, 6), new TilePos(5, 6)], command.Tiles);
    }

    /// <summary>Q702: a sell press on the own door, or else trap, sells that thing alone (0x004082D9-0x00408390), whatever stands on
    /// it; no room drag starts, so the release posts nothing. Off that tile the drag starts as before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASellPressOnAnOwnDoorOrTrapSellsItAndStartsNoDrag(bool door)
    {
        var tile = new TilePos(5, 6);
        PlayerInputSnapshot snapshot = new PlayerInputSnapshot(false, [], sale: new SaleTarget(tile, door))
            .ForHover(new WorldHoverHit(WorldHoverKind.Creature, tile, 9));
        var input = new PlayerInputTranslator();

        PlayerCommand sold = Assert.Single(input.Translate(new PlayerIntent(3, PlayerToolMode.SellRoom, tile, PointerButtonTransition.Pressed), snapshot).All);
        Assert.Equal(door ? new SellDoorCommand(3, tile) : new SellTrapCommand(3, tile), sold);
        Assert.False(input.Dragging(PlayerToolMode.SellRoom));
        Assert.Empty(input.Translate(new PlayerIntent(3, PlayerToolMode.SellRoom, new TilePos(6, 6), PointerButtonTransition.Released), snapshot).All);

        Assert.Empty(input.Translate(new PlayerIntent(3, PlayerToolMode.SellRoom, new TilePos(6, 6), PointerButtonTransition.Pressed), snapshot).All);
        Assert.True(input.Dragging(PlayerToolMode.SellRoom));
        // Dragged onto the door it stays a room sale.
        Assert.IsType<SellRoomCommand>(Assert.Single(
            input.Translate(new PlayerIntent(3, PlayerToolMode.SellRoom, tile, PointerButtonTransition.Released), snapshot).All));
        // A second press on it ends a drag whose release never came.
        input.Translate(new PlayerIntent(3, PlayerToolMode.SellRoom, new TilePos(6, 6), PointerButtonTransition.Pressed), snapshot);
        Assert.Equal(sold, Assert.Single(input.Translate(new PlayerIntent(3, PlayerToolMode.SellRoom, tile, PointerButtonTransition.Pressed), snapshot).All));
        Assert.False(input.Dragging(PlayerToolMode.SellRoom));
        // With another tool the press is that tool's.
        Assert.Empty(input.Translate(new PlayerIntent(3, PlayerToolMode.TagTiles, tile, PointerButtonTransition.Pressed), snapshot).All);
    }

    [Fact]
    public void ChangingToolsCancelsAnUnfinishedDrag()
    {
        Translate(PlayerToolMode.TagTiles, new TilePos(1, 1), PointerButtonTransition.Pressed);

        Assert.Empty(Translate(PlayerToolMode.SellRoom, new TilePos(2, 2),
            PointerButtonTransition.Released).All);
    }

    // Hand_Click (0x004075E0), mode 0, hover kind 5: the press on a door posts action 93, the lock toggle.
    [Fact]
    public void HandPressOnAHoveredDoorTogglesItsLock()
    {
        var tile = new TilePos(6, 2);
        PlayerInputSnapshot snapshot = new PlayerInputSnapshot(false, []).ForHover(new WorldHoverHit(WorldHoverKind.Door, tile, 12));
        LockDoorCommand command = Assert.IsType<LockDoorCommand>(Assert.Single(
            Translate(PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed, snapshot).All));
        Assert.Equal(tile, command.Tile);
        Assert.Empty(Translate(PlayerToolMode.Slap, tile, PointerButtonTransition.Pressed, snapshot).All);
    }

    // Hand_Click's object arm (0x00407C92): a click on object 116, the Prison Door Bar, posts action 0x7C.
    [Fact]
    public void HandClickOnAPrisonsDoorBarTogglesItsLock_AndACreatureThereComesFirst()
    {
        var tile = new TilePos(5, 2);
        var bar = new PlayerInputTarget(PlayerInputTargetKind.PrisonSwitch, -300, tile, tile, TypeId: 116);
        TogglePrisonCommand command = Assert.IsType<TogglePrisonCommand>(Assert.Single(
            Translate(PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed, new PlayerInputSnapshot(false, [bar])).All));
        Assert.Equal(tile, command.Tile);

        var crowded = new PlayerInputSnapshot(false, [bar, new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, tile)]);
        Assert.IsType<PickUpCreatureCommand>(Assert.Single(
            Translate(PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed, crowded).All));
    }

    [Fact]
    public void HandClickPrefersCreatureToObjectOnTheSameTile()
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(false,
        [
            new PlayerInputTarget(PlayerInputTargetKind.Object, 70, tile),
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, tile),
        ]);

        PickUpCreatureCommand command = Assert.IsType<PickUpCreatureCommand>(Assert.Single(
            Translate(PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed, snapshot).All));

        Assert.Equal(40, command.CreatureId);
    }

    [Fact]
    public void HandClickPicksUpAnObjectWhenNoCreatureIsThere()
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(false,
        [
            new PlayerInputTarget(PlayerInputTargetKind.Object, 70, tile),
        ]);

        PickUpObjectCommand command = Assert.IsType<PickUpObjectCommand>(Assert.Single(
            Translate(PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed, snapshot).All));

        Assert.Equal(70, command.ObjectId);
    }

    [Fact]
    public void LeftHandClickWhileHoldingStillPicksUpAnotherCreature()
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(true,
        [new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, tile)]);
        PickUpCreatureCommand command = Assert.IsType<PickUpCreatureCommand>(Assert.Single(
            Translate(PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed, snapshot).All));
        Assert.Equal(40, command.CreatureId);
    }

    [Fact]
    public void RightHandClickDropsBeforeConsideringTargetsWhenHoldingSomething()
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(true,
        [
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, tile),
        ]);

        DropCommand command = Assert.IsType<DropCommand>(Assert.Single(
            _translator.Translate(new PlayerIntent(Keeper, PlayerToolMode.Hand, tile,
                PointerButtonTransition.None, SecondaryButton: PointerButtonTransition.Pressed), snapshot).All));

        Assert.Equal(tile, command.Tile);
        Assert.Equal(40, command.TargetCreatureId);
    }

    [Fact]
    public void RightHandClickRetainsThePointerPointForAnOffCentreGoldDrop()
    {
        var tile = new TilePos(4, 5);
        var point = new FpPosition2(new Fp32(tile.X * Fp32.One + 3412),
            new Fp32(tile.Y * Fp32.One + 682));
        var intent = new PlayerIntent(Keeper, PlayerToolMode.Hand, tile, PointerButtonTransition.None,
            SecondaryButton: PointerButtonTransition.Pressed, PointerPosition: point);
        DropCommand command = Assert.IsType<DropCommand>(Assert.Single(
            _translator.Translate(intent, new PlayerInputSnapshot(true)).All));
        Assert.Equal(point, command.Position);
    }

    [Fact]
    public void SlapClickTargetsTheFirstCreatureOnTheTile()
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(false,
        [
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, tile),
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 41, tile),
        ]);

        SlapCreatureCommand command = Assert.IsType<SlapCreatureCommand>(Assert.Single(
            Translate(PlayerToolMode.Slap, tile, PointerButtonTransition.Pressed, snapshot).All));

        Assert.Equal(40, command.CreatureId);
    }
    [Theory]
    [InlineData(PlayerInputTargetKind.Object, false)]
    [InlineData(PlayerInputTargetKind.Object, true)]
    [InlineData(PlayerInputTargetKind.Trap, false)]
    [InlineData(PlayerInputTargetKind.Trap, true)]
    public void SlapToolAndEmptyHandSecondaryClickPostTheHoveredSlap(PlayerInputTargetKind kind, bool secondary)
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(false, [new PlayerInputTarget(kind, 41, tile)]);
        var intent = new PlayerIntent(Keeper, secondary ? PlayerToolMode.Hand : PlayerToolMode.Slap, tile,
            secondary ? PointerButtonTransition.None : PointerButtonTransition.Pressed,
            SecondaryButton: secondary ? PointerButtonTransition.Pressed : PointerButtonTransition.None);
        PlayerCommand command = Assert.Single(_translator.Translate(intent, snapshot).All);
        Assert.Equal(new PlayerId(Keeper), command.PlayerId);
        if (kind == PlayerInputTargetKind.Object)
        {
            Assert.Equal(new ObjectId(41), Assert.IsType<SlapObjectCommand>(command).ObjectId);
        }
        else
        {
            Assert.Equal(41, Assert.IsType<SlapTrapCommand>(command).TrapId.Value);
        }
        Assert.Empty(_translator.Translate(intent with
        {
            PrimaryButton = PointerButtonTransition.None,
            SecondaryButton = PointerButtonTransition.None,
        }, snapshot).All);
    }
    [Fact]
    public void TrapHoverUsesItsEntityIdForTheSecondarySlap()
    {
        var tile = new TilePos(4, 5);
        PlayerInputSnapshot snapshot = new PlayerInputSnapshot(false, [new PlayerInputTarget(PlayerInputTargetKind.Trap, 72, tile)])
            .ForHover(new WorldHoverHit(WorldHoverKind.Trap, tile, 72));
        SlapTrapCommand command = Assert.IsType<SlapTrapCommand>(Assert.Single(_translator.Translate(
            new PlayerIntent(Keeper, PlayerToolMode.Hand, tile, PointerButtonTransition.None,
                SecondaryButton: PointerButtonTransition.Pressed), snapshot).All));
        Assert.Equal(72, command.TrapId.Value);
    }
    [Theory]
    [InlineData(PlayerInputTargetKind.Object)]
    [InlineData(PlayerInputTargetKind.Trap)]
    public void SlapClickRefusesATargetWhoseNativeGateRefusesSlapping(PlayerInputTargetKind kind)
    {
        var tile = new TilePos(4, 5);
        var snapshot = new PlayerInputSnapshot(false, [new PlayerInputTarget(kind, 41, tile, CanSlap: false)]);
        Assert.Empty(_translator.Translate(new PlayerIntent(Keeper, PlayerToolMode.Slap, tile,
            PointerButtonTransition.Pressed), snapshot).All);
        Assert.Empty(_translator.Translate(new PlayerIntent(Keeper, PlayerToolMode.Hand, tile,
            PointerButtonTransition.None, SecondaryButton: PointerButtonTransition.Pressed), snapshot).All);
    }
    [Fact]
    public void AnUnadmittedTrapHoverCannotCreateASlapTarget()
    {
        var tile = new TilePos(4, 5);
        PlayerInputSnapshot snapshot = new PlayerInputSnapshot(false).ForHover(new WorldHoverHit(WorldHoverKind.Trap, tile, 72));
        Assert.Empty(_translator.Translate(new PlayerIntent(Keeper, PlayerToolMode.Hand, tile,
            PointerButtonTransition.None, SecondaryButton: PointerButtonTransition.Pressed), snapshot).All);
    }

    [Fact]
    public void CreateImpCastsAtThePointerAndDoesNotRepeatWithoutAnEdge()
    {
        var point = new FpPosition2(new Fp32(4 * Fp32.One + 681), new Fp32(5 * Fp32.One + 1337));
        CreateImpCommand cast = Assert.IsType<CreateImpCommand>(Assert.Single(_translator.Translate(
            new PlayerIntent(Keeper, PlayerToolMode.CreateImp, point.Tile, PointerButtonTransition.Pressed,
                PointerPosition: point), new PlayerInputSnapshot(false)).All));
        Assert.Equal(point, cast.Position);

        CreateImpCommand centre = Assert.IsType<CreateImpCommand>(Assert.Single(
            Translate(PlayerToolMode.CreateImp, new TilePos(4, 5), PointerButtonTransition.Pressed).All));
        Assert.Equal(new FpPosition2(new Fp32(CreatureState.CentreOf(4)), new Fp32(CreatureState.CentreOf(5))),
            centre.Position);

        Assert.Empty(Translate(PlayerToolMode.CreateImp, null, PointerButtonTransition.Pressed).All);
        Assert.Empty(Translate(PlayerToolMode.CreateImp, new TilePos(4, 5), PointerButtonTransition.None).All);
    }

    private InputFrame Translate(
        PlayerToolMode tool,
        TilePos? tile,
        PointerButtonTransition transition,
        PlayerInputSnapshot? snapshot = null,
        RoomTypeId roomId = default)
    {
        return _translator.Translate(
            new PlayerIntent(Keeper, tool, tile, transition, roomId),
            snapshot ?? new PlayerInputSnapshot(false));
    }

    /// <summary>Tool mode 5 (0x00407BAE, 0x00408D07, 0x00408EE0): Kill Creatures and Transfer Creature wait
    /// for a creature; Transfer takes only the keeper's own, Kill only another's; the right button cancels.</summary>
    [Theory]
    [InlineData(SpecialTargeting.TransferCreature, true)]
    [InlineData(SpecialTargeting.KillCreatures, false)]
    public void ATargetedSpecialWaitsForTheRightCreature(byte typeId, bool own)
    {
        var box = new TilePos(2, 2);
        var mine = new TilePos(4, 4);
        var theirs = new TilePos(5, 5);
        var snapshot = new PlayerInputSnapshot(false,
        [
            new PlayerInputTarget(PlayerInputTargetKind.Special, 9, box, TypeId: typeId),
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, mine, Own: true),
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 41, theirs, Own: false),
        ]);
        InputFrame Click(TilePos tile)
        {
            return _translator.Translate(
            new PlayerIntent(new PlayerId(Keeper), PlayerToolMode.Hand, tile, PointerButtonTransition.Pressed), snapshot);
        }

        Assert.Empty(Click(box).All);
        Assert.Equal(new SpecialTargeting(9, typeId), _translator.Targeting);
        Assert.Empty(Click(own ? theirs : mine).All);                 // the wrong kind leaves the mode
        Assert.Empty(Click(new TilePos(0, 0)).All);
        ActivateSpecialCommand activate = Assert.IsType<ActivateSpecialCommand>(Assert.Single(Click(own ? mine : theirs).All));
        Assert.Equal((9, own ? 40 : 41), (activate.ObjectId, activate.TargetId));
        Assert.Null(_translator.Targeting);

        Assert.Empty(Click(box).All);
        Assert.Empty(_translator.Translate(new PlayerIntent(new PlayerId(Keeper), PlayerToolMode.Hand, mine,
            PointerButtonTransition.None, SecondaryButton: PointerButtonTransition.Pressed), snapshot).All);
        Assert.Null(_translator.Targeting);
        Click(box);
        _translator.SelectTool(new PlayerId(Keeper), PlayerToolMode.BuildRoom);
        Assert.Null(_translator.Targeting);
        Click(box);
        _translator.CancelTool();                                     // Query or a panel choice
        Assert.Null(_translator.Targeting);
    }

    /// <summary>A creature on the special's tile is lifted, as the hand's click has always chosen
    /// (approximating DK2's hover pick); the special does not enter targeting.</summary>
    [Fact]
    public void ACreatureOnTheSpecialsTileIsPickedUpInstead()
    {
        var box = new TilePos(2, 2);
        var snapshot = new PlayerInputSnapshot(false,
        [
            new PlayerInputTarget(PlayerInputTargetKind.Special, 9, box, TypeId: SpecialTargeting.KillCreatures),
            new PlayerInputTarget(PlayerInputTargetKind.Creature, 40, box, Own: true),
        ]);
        Assert.IsType<PickUpCreatureCommand>(Assert.Single(_translator.Translate(
            new PlayerIntent(new PlayerId(Keeper), PlayerToolMode.Hand, box, PointerButtonTransition.Pressed), snapshot).All));
        Assert.Null(_translator.Targeting);
    }

    [Fact]
    public void AnUntargetedSpecialActivatesAtOnce()
    {
        var box = new TilePos(2, 2);
        var snapshot = new PlayerInputSnapshot(false, [new PlayerInputTarget(PlayerInputTargetKind.Special, 9, box, TypeId: 117)]);
        Assert.IsType<ActivateSpecialCommand>(Assert.Single(_translator.Translate(
            new PlayerIntent(new PlayerId(Keeper), PlayerToolMode.Hand, box, PointerButtonTransition.Pressed), snapshot).All));
        Assert.Null(_translator.Targeting);
    }

    /// <summary>SpellPanel_ActivateSpecial (0x0040A280): a stored special posts action 88 with no target,
    /// while Kill Creatures and Transfer Creature enter the hand's targeting mode and wait for a creature.</summary>
    [Fact]
    public void AStoredSpecialFromThePanelActivatesOrWaitsForItsCreature()
    {
        var player = new PlayerId(Keeper);
        ActivateSpecialCommand direct = Assert.IsType<ActivateSpecialCommand>(_translator.ActivateStoredSpecial(player, 7, 124));
        Assert.Equal((7, 0), (direct.ObjectId, direct.TargetId));
        Assert.Null(_translator.Targeting);

        Assert.Null(_translator.ActivateStoredSpecial(player, 8, SpecialTargeting.KillCreatures));
        Assert.Equal(new SpecialTargeting(8, SpecialTargeting.KillCreatures), _translator.Targeting);
        var theirs = new TilePos(5, 5);
        var snapshot = new PlayerInputSnapshot(false, [new PlayerInputTarget(PlayerInputTargetKind.Creature, 41, theirs, Own: false)]);
        ActivateSpecialCommand aimed = Assert.IsType<ActivateSpecialCommand>(Assert.Single(_translator.Translate(
            new PlayerIntent(player, PlayerToolMode.Hand, theirs, PointerButtonTransition.Pressed), snapshot).All));
        Assert.Equal((8, 41), (aimed.ObjectId, aimed.TargetId));
    }
}
