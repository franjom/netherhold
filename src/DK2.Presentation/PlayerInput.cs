// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>The tool selected by a local player. These are interface choices, not DK2 behaviour.</summary>
public enum PlayerToolMode : byte
{
    TagTiles,
    UntagTiles,
    BuildRoom,
    SellRoom,
    Hand,
    Slap,
    CreateImp,
}

/// <summary>Edges observed for the primary pointer button during one rendered frame.</summary>
[Flags]
public enum PointerButtonTransition : byte
{
    None = 0,
    Pressed = 1,
    Released = 2,
}

/// <summary>
/// One renderer-independent sample of local input. A host converts its pointer
/// coordinates to a tile and optional fixed-point point, and records button edges;
/// no camera or engine type crosses here.
/// </summary>
public readonly record struct PlayerIntent(
    PlayerId PlayerId,
    PlayerToolMode Tool,
    TilePos? PointerTile,
    PointerButtonTransition PrimaryButton,
    RoomTypeId RoomId = 0,
    PointerButtonTransition SecondaryButton = PointerButtonTransition.None,
    bool PointerOverHud = false,
    FpPosition2? PointerPosition = null);

public readonly record struct ExcavationTarget(TilePos Tile, bool IsTagged);

/// <summary>The viewer's own door, or else trap, on the pointed tile, which a press in sell mode sells whatever stands on it
/// (<c>0x004082D9</c>, <c>0x00408346</c>).</summary>
public readonly record struct SaleTarget(TilePos Tile, bool IsDoor);

public enum PlayerInputTargetKind : byte
{
    Creature,
    Object,
    /// <summary>A special's box, which the hand activates and never lifts (specials.md §3).</summary>
    Special,
    /// <summary>A Treasury or Heart tile's store pile, a view decoration over the tile's gold
    /// (<see cref="WorldView.IsStorePile"/>); the hand lifts it by tile.</summary>
    StoreGold,
    /// <summary>A door under the pointer (hover kind 5), which the hand's press locks or unlocks
    /// (<c>Hand_Click</c> <c>0x004075E0</c>, game action 93).</summary>
    Door,
    /// <summary>A Prison's Door Bar (object 116), a view decoration on the Prison's door, which the
    /// hand's click locks or unlocks (<c>Hand_Click</c> <c>0x00407C92</c>, game action <c>0x7C</c>).</summary>
    PrisonSwitch,
    Trap,
    /// <summary>A Casino's lever (object 95), which the hand's click pulls (<c>Hand_Click</c> <c>0x00407BE4</c>, game
    /// action <c>0x71</c>).</summary>
    CasinoLever,
}

/// <summary>An entity the player's current view permits the pointer to target. <paramref name="Origin"/>
/// is the tile the entity itself is on, for a store pile, which the hand lifts by tile. <paramref name="TypeId"/>
/// is a special's object type; <paramref name="Own"/> marks a creature of the viewing keeper. <paramref name="DropInto"/>
/// is the cell tile a captive in the hand goes to when dropped on a Prison's Door Bar.</summary>
public readonly record struct PlayerInputTarget(
    PlayerInputTargetKind Kind,
    int Id,
    TilePos Tile,
    TilePos Origin = default,
    byte TypeId = 0,
    bool Own = false,
    bool CanSlap = true,
    TilePos? DropInto = null);

/// <summary>Tool mode 5 (<c>+0x13DB</c>): a special that needs a creature, waiting for the click that
/// names it (specials.md §3). <paramref name="TypeId"/> is DK2's subtype <c>+0x13EA</c>, the object
/// <c>+0x13E8</c>.</summary>
public readonly record struct SpecialTargeting(int ObjectId, byte TypeId)
{
    public const byte KillCreatures = 127, TransferCreature = 140;

    public static bool Needs(byte typeId)
    {
        return typeId is KillCreatures or TransferCreature;
    }

    /// <summary><c>0x00408D07</c>: Transfer Creature takes an own creature (hover kind 2), Kill
    /// Creatures any other (kind 3).</summary>
    public bool Accepts(in PlayerInputTarget creature)
    {
        return creature.Kind == PlayerInputTargetKind.Creature && creature.Own == (TypeId == TransferCreature);
    }
}

/// <summary>The small, immutable part of the presented world needed to interpret a click.</summary>
public sealed class PlayerInputSnapshot
{
    private static readonly PlayerInputTarget[] NoTargets = [];

    public PlayerInputSnapshot(bool isHolding, IReadOnlyList<PlayerInputTarget>? targets = null,
        ExcavationTarget? excavation = null, SaleTarget? sale = null)
    {
        Sale = sale;
        IsHolding = isHolding;
        Targets = targets ?? NoTargets;
        Excavation = excavation;
    }

    /// <summary>A held item or a local pickup awaiting execution, so a drop may be queued.</summary>
    public bool IsHolding { get; }
    public IReadOnlyList<PlayerInputTarget> Targets { get; }
    public ExcavationTarget? Excavation { get; }
    public SaleTarget? Sale { get; }

    public PlayerInputSnapshot ForHover(WorldHoverHit hit)
    {
        // Doors are not captured targets: the pick names the door, and the press acts on it.
        if (hit.Kind == WorldHoverKind.Door)
        {
            return new PlayerInputSnapshot(IsHolding, [new PlayerInputTarget(PlayerInputTargetKind.Door, hit.EntityId, hit.Tile)], Excavation, Sale);
        }

        PlayerInputTargetKind? kind = hit.Kind switch
        {
            WorldHoverKind.Creature => PlayerInputTargetKind.Creature,
            WorldHoverKind.Object => PlayerInputTargetKind.Object,
            WorldHoverKind.Trap => PlayerInputTargetKind.Trap,
            _ => null,
        };
        foreach (PlayerInputTarget target in Targets)
        {
            if ((target.Kind == kind || kind == PlayerInputTargetKind.Object
                    && target.Kind is PlayerInputTargetKind.Special or PlayerInputTargetKind.StoreGold
                        or PlayerInputTargetKind.PrisonSwitch or PlayerInputTargetKind.CasinoLever)
                && target.Id == hit.EntityId)
            {
                return new PlayerInputSnapshot(IsHolding, [target with { Tile = hit.Tile }], Excavation, Sale);
            }
        }

        return new PlayerInputSnapshot(IsHolding, NoTargets, Excavation, Sale);
    }

    private static bool HoldsCaptive(WorldState world, PlayerId player, IReadOnlyList<PlayerCommand>? pending)
    {
        int top = world.Player(player).Hand is { Count: > 0 } hand && !hand[^1].IsObject ? hand[^1].Id : -1;
        foreach (PlayerCommand command in pending ?? [])
        {
            if (command is PickUpCreatureCommand pickUp && pickUp.PlayerId == player) { top = pickUp.CreatureId; }
        }
        return world.CreatureById(top) is { } held && held.OwnerPlayerId != player && PrisonRules.HasKeeperBinding(held);
    }

    /// <summary>
    /// Captures only entities visible through <paramref name="view"/>. Held and
    /// worker-carried things are outside the dungeon and cannot be targeted, and with a
    /// <paramref name="database"/> neither is gold off the keeper's own land
    /// (<see cref="HandRules.MayReachObject"/>).
    /// </summary>
    public static PlayerInputSnapshot Capture(
        WorldView view, WorldState world, PlayerId playerId, GameDatabase? database = null,
        TilePos? pointerTile = null, IReadOnlyList<PlayerCommand>? pendingCommands = null)
    {
        if (view is null)
        {
            throw new ArgumentNullException(nameof(view));
        }

        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        bool isHolding = view.LocalPickups.HasVisibleItems(world, playerId);
        if (!isHolding && pendingCommands is not null)
        {
            foreach (PlayerCommand pending in pendingCommands)
            {
                if (pending is PickUpCreatureCommand pickup && view.LocalPickups.Contains(new CreatureId(pickup.CreatureId)))
                {
                    continue;
                }

                if (pending.PlayerId == playerId && pending is PickUpCreatureCommand or PickUpObjectCommand
                    or PickUpStoreGoldCommand or WithdrawCounterGoldCommand)
                {
                    isHolding = true;
                    break;
                }
            }
        }

        var targets = new List<PlayerInputTarget>();

        foreach (CreatureView creature in view.Creatures(world))
        {
            if (world.CreatureById(creature.Id)?.InHand != false)
            {
                continue;
            }

            CreatureState state = world.CreatureById(creature.Id)!;
            // Hand_HandleSecondary does nothing when the slap predicate 0x004918B0 refuses (0x004092B2): no slap, no swing.
            targets.Add(new PlayerInputTarget(PlayerInputTargetKind.Creature, creature.Id, creature.Tile,
                Own: state.OwnerPlayerId == playerId, CanSlap: database is null || HandRules.CanSlap(database, state, playerId)));
        }

        foreach (ObjectView instance in view.Objects(world))
        {
            ObjectState? thing = world.ObjectById(instance.Id);
            if (thing is null || thing.InHand || thing.CarriedByCreatureId >= 0)
            {
                continue;
            }

            // Hand_Click's object arm: a Casino lever the hand may use (0x0049C160) is pulled, never lifted (0x00407BE4).
            if (thing.ObjectTypeId == AutoFurnitureRules.CasinoLeverObjectId && database?.ObjectById(thing.ObjectTypeId) is { } lever)
            {
                if (SpecialHover.MayUseObject(world, lever, thing, playerId))
                {
                    targets.Add(new PlayerInputTarget(PlayerInputTargetKind.CasinoLever, instance.Id, instance.Tile, instance.Tile));
                }

                continue;
            }

            if (database is not null && !HandRules.MayReachObject(world, database, thing, playerId))
            {
                continue;
            }

            if (database?.ObjectById(thing.ObjectTypeId)?.IsSpecial == true)
            {
                // Hand_Click's object arm (0x00407AD5): a special is activated, only from a tile its
                // keeper owns; its +0x74 predicate (object +0x146 bit 1) is not mirrored.
                if (world.TileAtIndex(thing.TileIndex).OwnerPlayerId == playerId)
                {
                    targets.Add(new PlayerInputTarget(PlayerInputTargetKind.Special, instance.Id, instance.Tile, TypeId: thing.ObjectTypeId));
                }

                continue;
            }
            targets.Add(new PlayerInputTarget(
                PlayerInputTargetKind.Object, instance.Id, instance.Tile,
                CanSlap: ((database?.ObjectById(thing.ObjectTypeId)?.Flags ?? ObjectFlags.None) & ObjectFlags.CanBeSlapped) != 0));
        }
        // Secondary-click's trap arm (0x00408EE0) accepts a built trap whose crate is object 36.
        if (pointerTile is TilePos trapTile && view.CanShowTile(world, trapTile) && database is not null)
        {
            foreach (TrapState trap in world.Traps)
            {
                if (trap.X == trapTile.X && trap.Y == trapTile.Y && !trap.UnderConstruction
                    && database.Traps.TryGetValue(trap.TrapId, out TrapDef? definition)
                    && definition.CrateObjectId == 36)
                {
                    targets.Add(new PlayerInputTarget(PlayerInputTargetKind.Trap, trap.Id, trapTile));
                }
            }
        }

        // The store piles, drawn from the tiles' gold: liftable from the keeper's own stores only.
        if (database is not null && world.HasPlayer(playerId))
        {
            foreach (ObjectView pile in view.Decorations(world))
            {
                if (WorldView.IsStorePile(pile.Id) && HandRules.MayReachStoreGold(world, pile.Tile, playerId)
                    && HandRules.CanPickUpStoreGold(world, database, pile.Tile, playerId))
                {
                    targets.Add(new PlayerInputTarget(PlayerInputTargetKind.StoreGold, pile.Id, pile.Tile, pile.Tile));
                }

                // 0x0049C160 passes an object its keeper owns on that keeper's own tile; the bar is the room owner's.
                if (pile.ObjectTypeId == WorldView.PrisonDoorBarObjectId && pile.OwnerPlayerId == playerId
                    && world.Contains(pile.Tile) && world.Tile(pile.Tile).OwnerPlayerId == playerId)
                {
                    targets.Add(new PlayerInputTarget(PlayerInputTargetKind.PrisonSwitch, pile.Id, pile.Tile, pile.Tile, TypeId: pile.ObjectTypeId,
                        DropInto: HoldsCaptive(world, playerId, pendingCommands) ? new TilePos(pile.Tile.X, pile.Tile.Y + 1) : null));
                }
            }
        }

        ExcavationTarget? excavation = null;
        if (pointerTile is TilePos at && world.Contains(at) && database is not null)
        {
            ref TileState tile = ref world.Tile(at);
            bool tagged = tile.IsTaggedBy(playerId);
            if (tagged || (world.FogOfWarEnabled && !tile.IsDiscoveredBy(playerId))
                || database.TerrainById(tile.TerrainId).IsTaggable)
            {
                excavation = new ExcavationTarget(at, tagged);
            }
        }

        SaleTarget? sale = null;
        if (pointerTile is TilePos sold)
        {
            bool door = ThingSaleRules.DoorOf(world, sold, playerId) is not null;
            sale = door || ThingSaleRules.TrapOf(world, sold, playerId) is not null ? new SaleTarget(sold, door) : null;
        }

        return new PlayerInputSnapshot(isHolding, targets, excavation, sale);
    }
}

/// <summary>
/// Turns pointer gestures into the command vocabulary accepted by the simulation.
/// It retains only an unfinished drag; all world-facing choices are supplied in a snapshot.
/// </summary>
public sealed class PlayerInputTranslator
{
    private DragStart? _drag;
    public void CancelPointerGesture()
    {
        _drag = null;
    }

    /// <summary>The special waiting for its creature, or null (tool mode 5).</summary>
    public SpecialTargeting? Targeting { get; private set; }

    /// <summary>Hud_CancelSelectedTool (<c>0x004094C0</c>), which every tool selector calls first,
    /// Query and the panel's spells included: a pending special is dropped.</summary>
    public void CancelTool()
    {
        Targeting = null;
    }

    /// <summary>SpellPanel_ActivateSpecial (<c>0x0040A280</c>), a stored special clicked in the spells
    /// panel: action 88 with a zero word, or for 127 and 140 the same targeting mode as the hand, which
    /// replaces the tool without cancelling it first. Null when it entered targeting; the caller then
    /// returns the panel to the hand, since targeting lasts only while the hand is the tool.</summary>
    public PlayerCommand? ActivateStoredSpecial(PlayerId playerId, int objectId, byte typeId)
    {
        if (!SpecialTargeting.Needs(typeId))
        {
            return new ActivateSpecialCommand(playerId, objectId);
        }

        _drag = null;
        Targeting = new SpecialTargeting(objectId, typeId);
        return null;
    }

    /// <summary>A stored special's panel slot was clicked (<see cref="BottomPanelHud.SpecialChosen"/>). The model first drops
    /// its own pointer gesture (our step, not DK2's); then, as SpellPanel_ActivateSpecial (<c>0x0040A280</c>) does, action 88
    /// is returned to post at once, or targeting begins for Kill Creatures and Transfer Creature. Mode 5 overwrites the tool
    /// without Hud_CancelSelectedTool, and targeting
    /// lasts only under the hand, so on null <paramref name="panel"/> returns to the hand and the host resets its tool too.</summary>
    public PlayerCommand? ChooseStoredSpecial(PlayerId playerId, int objectId, byte typeId, BottomPanelView panel)
    {
        if (panel is null)
        {
            throw new ArgumentNullException(nameof(panel));
        }

        CancelPointerGesture();
        if (ActivateStoredSpecial(playerId, objectId, typeId) is PlayerCommand command)
        {
            return command;
        }

        panel.SelectTool(PlayerToolMode.Hand);
        return null;
    }

    /// <inheritdoc cref="ChooseStoredSpecial(PlayerId, int, byte, BottomPanelView)"/>
    public PlayerCommand? ChooseStoredSpecial(PlayerId playerId, BottomPanelChoice special, BottomPanelView panel)
    {
        return ChooseStoredSpecial(playerId, (special ?? throw new ArgumentNullException(nameof(special))).ObjectId, special.Key.Value, panel);
    }

    /// <summary>The release clamps' limit, the database's <c>RubberBandAreaLimit</c>: the room, tag and untag
    /// releases pull the end toward the anchor (<see cref="PlacementCursor.ClampDrag"/>), the sell release
    /// keeps the low corner (<see cref="PlacementCursor.DragRectangle"/>). Unbounded until set.</summary>
    public int RubberBandLimit { get; set; } = int.MaxValue;

    public void SelectTool(PlayerId playerId, PlayerToolMode tool)
    {
        // Choosing a tool cancels the pending one first (Hud_CancelSelectedTool 0x004094C0).
        if (tool != PlayerToolMode.Hand)
        {
            Targeting = null;
        }

        if (_drag is DragStart drag && (drag.PlayerId != playerId || drag.Armed != tool))
        {
            _drag = null;
        }
    }

    public InputFrame Translate(in PlayerIntent intent, PlayerInputSnapshot snapshot)
    {
        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        SelectTool(intent.PlayerId, intent.Tool);
        if (intent.PointerOverHud)
        {
            _drag = null;
            return InputFrame.Empty;
        }

        PlayerCommand? command = null;

        if ((intent.SecondaryButton & PointerButtonTransition.Pressed) != 0 && Targeting is not null)
        {
            // Hand_HandleSecondary 0x00408EE0: with a tool mode set, the right button only cancels it.
            Targeting = null;
            return InputFrame.Empty;
        }

        if ((intent.PrimaryButton & PointerButtonTransition.Pressed) != 0 && Targeting is SpecialTargeting pending)
        {
            // 0x00408D07: a creature of the right kind takes the special (action 88 with its tag) and the
            // hand returns; any other click leaves the mode as it is.
            if (intent.PointerTile is not TilePos at
                || TargetAt(snapshot.Targets, at, PlayerInputTargetKind.Creature) is not PlayerInputTarget creature
                || !pending.Accepts(creature))
            {
                return InputFrame.Empty;
            }

            Targeting = null;
            return InputFrame.Of(new ActivateSpecialCommand(intent.PlayerId, pending.ObjectId, creature.Id));
        }

        if ((intent.SecondaryButton & PointerButtonTransition.Pressed) != 0)
        {
            if (_drag is not null)
            {
                // A running drag is a tool mode too (1 for the hand's tag drag): the button only cancels it (0x004090A3-0x004090C3).
                _drag = null;
                return InputFrame.Empty;
            }

            command = SecondaryClick(intent, snapshot);
            return command is null ? InputFrame.Empty : InputFrame.Of(command);
        }

        if ((intent.PrimaryButton & PointerButtonTransition.Pressed) != 0)
        {
            if (intent.Tool == PlayerToolMode.BuildRoom && snapshot.Excavation is ExcavationTarget rock
                && intent.PointerTile == rock.Tile)
            {
                // With a room chosen the hand still tags what can be dug (0x00408031-0x00408135), and the room stays chosen
                // after the release (0x00407F53-0x00407F72).
                _drag = new DragStart(intent.PlayerId, PlayerToolMode.Hand, rock.Tile, intent.RoomId, !rock.IsTagged, intent.Tool);
            }
            else if (intent.Tool == PlayerToolMode.SellRoom && snapshot.Sale is SaleTarget sale && intent.PointerTile == sale.Tile)
            {
                // 0x004082D9-0x00408390: the press sells the door, else the trap; no room drag starts.
                _drag = null;
                command = sale.IsDoor ? new SellDoorCommand(intent.PlayerId, sale.Tile) : new SellTrapCommand(intent.PlayerId, sale.Tile);
            }
            else if (IsDragTool(intent.Tool) && intent.PointerTile is TilePos start)
            {
                _drag = new DragStart(intent.PlayerId, intent.Tool, start, intent.RoomId,
                    intent.Tool != PlayerToolMode.UntagTiles, intent.Tool);
            }
            else
            {
                _drag = null;
                if (intent.Tool == PlayerToolMode.Hand && intent.PointerTile is TilePos clicked
                    && TargetAt(snapshot.Targets, clicked, PlayerInputTargetKind.Special) is PlayerInputTarget box
                    && TargetAt(snapshot.Targets, clicked, PlayerInputTargetKind.Creature) is null
                    && SpecialTargeting.Needs(box.TypeId))
                {
                    // Hand_Click 0x00407BAE: 127 and 140 enter targeting instead of posting action 88.
                    Targeting = new SpecialTargeting(box.Id, box.TypeId);
                    return InputFrame.Empty;
                }
                command = Click(intent, snapshot);
                if (command is null && intent.Tool == PlayerToolMode.Hand
                    && snapshot.Excavation is ExcavationTarget excavation
                    && intent.PointerTile == excavation.Tile)
                {
                    _drag = new DragStart(intent.PlayerId, intent.Tool, excavation.Tile,
                        intent.RoomId, !excavation.IsTagged, intent.Tool);
                }
            }
        }

        if ((intent.PrimaryButton & PointerButtonTransition.Released) != 0)
        {
            if (_drag is DragStart drag &&
                drag.PlayerId == intent.PlayerId &&
                drag.Armed == intent.Tool &&
                intent.PointerTile is TilePos end)
            {
                command = drag.Tool switch
                {
                    PlayerToolMode.BuildRoom => Drag(drag, PlacementCursor.ClampDrag(drag.Tile, end, RubberBandLimit)),
                    PlayerToolMode.SellRoom => SellArea(drag, PlacementCursor.DragRectangle(drag.Tile, end, RubberBandLimit)),
                    // The tag and untag release clamps the end the same way (0x00407E41-0x00407E96).
                    _ => Drag(drag, PlacementCursor.ClampDrag(drag.Tile, end, RubberBandLimit)),
                };
            }

            _drag = null;
        }

        return command is null ? InputFrame.Empty : InputFrame.Of(command);
    }

    /// <summary>Whether a drag begun while <paramref name="tool"/> was armed is running.</summary>
    public bool Dragging(PlayerToolMode tool)
    {
        return _drag is DragStart drag && drag.Armed == tool;
    }

    /// <summary>Where an unfinished drag that does the work of <paramref name="tool"/> began; null with none. The tag drag is
    /// the hand's, begun with a room chosen too.</summary>
    public TilePos? DragFrom(PlayerToolMode tool)
    {
        return _drag is DragStart drag && drag.Tool == tool ? drag.Tile : null;
    }

    public bool? ExcavationPreviewTagged
    {
        get
        {
            return _drag is DragStart drag
        && drag.Tool is PlayerToolMode.Hand or PlayerToolMode.TagTiles or PlayerToolMode.UntagTiles
            ? drag.Tagged : null;
        }
    }

    private static bool IsDragTool(PlayerToolMode tool)
    {
        return tool is PlayerToolMode.TagTiles or PlayerToolMode.UntagTiles or
            PlayerToolMode.BuildRoom or PlayerToolMode.SellRoom;
    }

    private static PlayerCommand? Drag(in DragStart drag, TilePos end)
    {
        return drag.Tool switch
        {
            PlayerToolMode.Hand =>
                TagTilesCommand.Rect(drag.PlayerId, drag.Tile.X, drag.Tile.Y, end.X, end.Y, drag.Tagged),
            PlayerToolMode.TagTiles =>
                TagTilesCommand.Rect(drag.PlayerId, drag.Tile.X, drag.Tile.Y, end.X, end.Y),
            PlayerToolMode.UntagTiles =>
                TagTilesCommand.Rect(drag.PlayerId, drag.Tile.X, drag.Tile.Y, end.X, end.Y, tagged: false),
            PlayerToolMode.BuildRoom =>
                BuildRoomCommand.Rect(drag.PlayerId, drag.RoomId, drag.Tile.X, drag.Tile.Y, end.X, end.Y),
            PlayerToolMode.SellRoom =>
                SellRoomCommand.Rect(drag.PlayerId, drag.Tile.X, drag.Tile.Y, end.X, end.Y),
            _ => null,
        };
    }

    private static PlayerCommand SellArea(in DragStart drag, TileRectangle area)
    {
        return SellRoomCommand.Rect(drag.PlayerId, area.X0, area.Y0, area.X1 - 1, area.Y1 - 1);
    }

    private static PlayerCommand? Click(in PlayerIntent intent, PlayerInputSnapshot snapshot)
    {
        if (intent.PointerTile is not TilePos tile)
        {
            return null;
        }

        // Action 54 carries the cast's 12.12 X/Y (imp-create-position.md); a pointer with no
        // ground point falls back to the tile centre.
        if (intent.Tool == PlayerToolMode.CreateImp)
        {
            return new CreateImpCommand(intent.PlayerId, intent.PointerPosition
                ?? new FpPosition2(new Fp32(CreatureState.CentreOf(tile.X)), new Fp32(CreatureState.CentreOf(tile.Y))));
        }

        if (intent.Tool == PlayerToolMode.Hand)
        {
            PlayerInputTarget? creature = TargetAt(
                snapshot.Targets, tile, PlayerInputTargetKind.Creature);
            if (creature is PlayerInputTarget c)
            {
                return new PickUpCreatureCommand(intent.PlayerId, c.Id);
            }

            if (TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.Special) is PlayerInputTarget special)
            {
                return new ActivateSpecialCommand(intent.PlayerId, special.Id);
            }

            // Hand_Click (0x004075E0), mode 0, hover kind 5: the press posts action 93 for the hovered door,
            // which the handler (0x00513800) toggles for its owner only.
            if (TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.Door) is PlayerInputTarget door)
            {
                return new LockDoorCommand(intent.PlayerId, door.Tile);
            }

            // Hand_Click's object arm: object 116, the Prison Door Bar, posts action 0x7C (0x00407C92).
            if (TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.PrisonSwitch) is PlayerInputTarget bar)
            {
                return new TogglePrisonCommand(intent.PlayerId, bar.Origin);
            }

            // Object 95, a Casino lever, posts action 0x71 (0x00407BE4); ours names it by its tile.
            if (TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.CasinoLever) is PlayerInputTarget lever)
            {
                return new PullCasinoLeverCommand(intent.PlayerId, lever.Origin);
            }

            PlayerInputTarget? instance = TargetAt(
                snapshot.Targets, tile, PlayerInputTargetKind.Object);
            if (instance is PlayerInputTarget o)
            {
                return new PickUpObjectCommand(intent.PlayerId, o.Id);
            }

            return TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.StoreGold) is PlayerInputTarget g
                ? new PickUpStoreGoldCommand(intent.PlayerId, g.Origin)
                : null;
        }

        if (intent.Tool == PlayerToolMode.Slap)
        {
            return SlapAt(intent.PlayerId, snapshot, tile);
        }

        return null;
    }

    private static Fp32 Into(Fp32 at, int tile)
    {
        return new Fp32(Math.Clamp(at.Raw, tile * Fp32.One, (tile * Fp32.One) + Fp32.One - 1));
    }

    private static PlayerCommand? SecondaryClick(in PlayerIntent intent, PlayerInputSnapshot snapshot)
    {
        if (intent.Tool != PlayerToolMode.Hand || intent.PointerTile is not TilePos tile)
        {
            return null;
        }

        PlayerInputTarget? creature = TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.Creature);
        if (snapshot.IsHolding)
        {
            // A captive dropped with the Door Bar lit goes into the cell, at the point nearest the pointer. Ours, the owner's wish
            // (2026-12-16): DK2 drops at the pointer's ground point whatever is lit (0x0040DAB0, Q939), which the owner always
            // had in the cell, while the bar stands over the edge between its rim tile and the cell.
            if (TargetAt(snapshot.Targets, tile, PlayerInputTargetKind.PrisonSwitch) is { DropInto: TilePos cell } && tile != cell)
            {
                FpPosition2 at = intent.PointerPosition ?? new FpPosition2(new Fp32(CreatureState.CentreOf(tile.X)), new Fp32(CreatureState.CentreOf(tile.Y)));
                return new DropCommand(intent.PlayerId, cell, 0, new FpPosition2(Into(at.X, cell.X), Into(at.Y, cell.Y)));
            }

            return new DropCommand(intent.PlayerId, tile, creature?.Id ?? 0, intent.PointerPosition);
        }

        return SlapAt(intent.PlayerId, snapshot, tile);
    }
    private static PlayerCommand? SlapAt(PlayerId player, PlayerInputSnapshot snapshot, TilePos tile)
    {
        foreach (PlayerInputTarget target in snapshot.Targets)
        {
            if (target.Tile != tile || !target.CanSlap) { continue; }
            return target.Kind switch
            {
                PlayerInputTargetKind.Creature => new SlapCreatureCommand(player, target.Id),
                PlayerInputTargetKind.Object => new SlapObjectCommand(player, new ObjectId(target.Id)),
                PlayerInputTargetKind.Trap => new SlapTrapCommand(player, new TrapInstanceId(target.Id)),
                _ => null,
            };
        }
        return null;
    }

    private static PlayerInputTarget? TargetAt(
        IReadOnlyList<PlayerInputTarget> targets,
        TilePos tile,
        PlayerInputTargetKind kind)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            PlayerInputTarget target = targets[i];
            if (target.Kind == kind && target.Tile == tile)
            {
                return target;
            }
        }

        return null;
    }

    private readonly record struct DragStart(
        PlayerId PlayerId,
        PlayerToolMode Tool,
        TilePos Tile,
        RoomTypeId RoomId,
        bool Tagged,
        PlayerToolMode Armed);
}
