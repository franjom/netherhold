// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Players;

namespace DK2.Presentation;

/// <summary>An admitted action's commands, or the public-safe reason it was not admitted. A possession steer, stop or
/// attack carries an <see cref="Order"/> for the client driver instead of commands: the driver's frames make the commands.</summary>
public readonly record struct PlayerActionResolution
{
    private readonly IReadOnlyList<PlayerCommand>? _commands;

    private PlayerActionResolution(IReadOnlyList<PlayerCommand>? commands, PlayerRefusalReason refusal, PossessionOrder? order = null)
    {
        _commands = commands;
        Refusal = refusal;
        Order = order;
    }

    public IReadOnlyList<PlayerCommand> Commands
    {
        get
        {
            return _commands ?? [];
        }
    }

    public PossessionOrder? Order { get; }
    public PlayerRefusalReason Refusal { get; }
    public bool Admitted
    {
        get
        {
            return Refusal == PlayerRefusalReason.None;
        }
    }

    public static PlayerActionResolution Of(PlayerCommand command)
    {
        return new PlayerActionResolution([command], PlayerRefusalReason.None);
    }

    public static PlayerActionResolution Of(PossessionOrder order)
    {
        return new PlayerActionResolution(null, PlayerRefusalReason.None, order);
    }

    public static PlayerActionResolution Refused(PlayerRefusalReason reason)
    {
        return reason == PlayerRefusalReason.None ? throw new ArgumentException("A refusal needs a reason.", nameof(reason)) : new PlayerActionResolution(null, reason);
    }
}

/// <summary>
/// Turns an admitted <see cref="PlayerAction"/> into the commands the human input path builds for
/// the same gesture (<see cref="PlayerInputTranslator"/>): a tag drag's rectangle, a room drag clamped
/// to the rubber band, a hand click on a target, a drop naming the creature under it, a panel press.
/// It reads only the capture the action was based on, never a world, so every refusal is decided from
/// what the player could see. With no pointer, positions are tile centres (the translator's fallback),
/// so a Create Imp is not hash-identical to a mouse click. The engine stays authoritative.
/// </summary>
public sealed class PlayerActionAdapter
{
    private readonly PlayerId _player;
    private readonly int _rubberBand;

    public PlayerActionAdapter(GameDatabase database, PlayerId player)
    {
        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        _player = player;
        _rubberBand = PlacementCursor.RubberBandLimit(database);
        Possession = new PlayerPossessionDriver(database, player);
    }

    public PlayerId Player
    {
        get
        {
            return _player;
        }
    }

    /// <summary>The player's possessing client: it takes the orders this adapter resolves, and the host ticks it every turn.</summary>
    public PlayerPossessionDriver Possession { get; }

    public PlayerActionResolution Resolve(PlayerObservationCapture capture, PlayerAction action)
    {
        if (capture is null)
        {
            throw new ArgumentNullException(nameof(capture));
        }

        if (action is null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        PlayerObservation observation = capture.Observation;
        if (observation.Stamp.Player != _player)
        {
            throw new ArgumentException("The capture is another player's.", nameof(capture));
        }

        if (observation.Phase == PlayerPhase.Ended)
        {
            return PlayerActionResolution.Refused(PlayerRefusalReason.Terminal);
        }

        bool intro = observation.Phase == PlayerPhase.Intro;
        if (intro != (action is PlayerAction.SkipIntro))
        {
            return PlayerActionResolution.Refused(PlayerRefusalReason.WrongPhase);
        }

        if ((observation.Offers.Actions & action.Kind) == 0)
        {
            return PlayerActionResolution.Refused(PlayerRefusalReason.NotOffered);
        }

        PlayerTileGrid tiles = observation.Tiles;
        switch (action)
        {
            case PlayerAction.SkipIntro:
                return PlayerActionResolution.Of(new SkipCameraPathCommand(_player));
            case PlayerAction.TagArea tag:
                if (!tiles.Contains(tag.From) || !tiles.Contains(tag.To))
                {
                    return OutOfBounds;
                }

                return PlayerActionResolution.Of(TagTilesCommand.Rect(_player, tag.From.X, tag.From.Y, tag.To.X, tag.To.Y, !tag.Untag));
            case PlayerAction.BuildRoom build:
                if (!tiles.Contains(build.From) || !tiles.Contains(build.To))
                {
                    return OutOfBounds;
                }

                if (!Offered(observation.Offers.Rooms, build.Room))
                {
                    return NotOffered;
                }
                // The release pulls the far corner toward the anchor, as the dragged build does.
                TilePos end = PlacementCursor.ClampDrag(build.From, build.To, _rubberBand);
                return PlayerActionResolution.Of(BuildRoomCommand.Rect(_player, build.Room, build.From.X, build.From.Y, end.X, end.Y));
            case PlayerAction.SelectPanel panel:
                return Contains(observation.Offers.Panels, panel.Button)
                    ? PlayerActionResolution.Of(new GuiButtonCommand(_player, panel.Button)) : NotOffered;
            case PlayerAction.DropAt drop:
                if (!tiles.Contains(drop.Tile))
                {
                    return OutOfBounds;
                }
                // A drop onto a creature feeds or pays it (HandSystem.DropObject reads the id).
                int onto = capture.TryFindCreatureAt(drop.Tile, out PlayerInputTarget under) ? under.Id : 0;
                return PlayerActionResolution.Of(new DropCommand(_player, drop.Tile, onto));
            case PlayerAction.CreateImpAt imp:
                if (!tiles.Contains(imp.Tile))
                {
                    return OutOfBounds;
                }
                // A pointer with no ground point casts at the tile centre (PlayerInputTranslator).
                return PlayerActionResolution.Of(new CreateImpCommand(_player, new FpPosition2(
                    new Fp32(CreatureState.CentreOf(imp.Tile.X)), new Fp32(CreatureState.CentreOf(imp.Tile.Y)))));
            case PlayerAction.CastSpell cast:
                return Cast(capture, cast);
            case PlayerAction.PlaceDoor door:
                return Place(observation, PlayerWorkshopKind.Door, door.Door, door.Tile, () => new PlaceDoorCommand(_player, door.Tile, door.Door));
            case PlayerAction.PlaceTrap trap:
                return Place(observation, PlayerWorkshopKind.Trap, trap.Trap, trap.Tile, () => new PlaceTrapCommand(_player, trap.Tile, trap.Trap));
            case PlayerAction.ToggleLock toggle:
                foreach (PlayerVisibleDoor door in observation.Doors)
                {
                    if (door.Tile == toggle.Tile && door.Owner == _player)
                    {
                        return PlayerActionResolution.Of(new LockDoorCommand(_player, toggle.Tile));
                    }
                }

                return NotOffered;
            case PlayerAction.PickUp pick:
                return OnThing(capture, pick.Thing, PlayerThingActions.PickUp, target => target.Kind switch
                {
                    PlayerInputTargetKind.Creature => new PickUpCreatureCommand(_player, target.Id),
                    PlayerInputTargetKind.Object => new PickUpObjectCommand(_player, target.Id),
                    PlayerInputTargetKind.StoreGold => new PickUpStoreGoldCommand(_player, target.Origin),
                    _ => null,
                });
            case PlayerAction.Slap slap:
                return OnThing(capture, slap.Thing, PlayerThingActions.Slap, target =>
                    target.Kind switch
                    {
                        PlayerInputTargetKind.Creature => new SlapCreatureCommand(_player, target.Id),
                        PlayerInputTargetKind.Object => new SlapObjectCommand(_player, new ObjectId(target.Id)),
                        PlayerInputTargetKind.Trap => new SlapTrapCommand(_player, new TrapInstanceId(target.Id)),
                        _ => null,
                    });
            case PlayerAction.ActivateSpecial special:
                return OnThing(capture, special.Special, PlayerThingActions.Activate, target =>
                    target.Kind == PlayerInputTargetKind.Special ? new ActivateSpecialCommand(_player, target.Id) : null);
            case PlayerAction.LeavePossession:
                return PlayerActionResolution.Of(new LeavePossessionCommand(_player));
            case PlayerAction.PossessedStop:
                return PlayerActionResolution.Of(new PossessionOrder(PossessionOrderKind.Stop));
            case PlayerAction.PossessedSteer steer:
                return tiles.Contains(steer.Toward)
                    ? PlayerActionResolution.Of(new PossessionOrder(PossessionOrderKind.Steer, steer.Toward, steer.Run)) : OutOfBounds;
            case PlayerAction.PossessedAttack attack:
                if (!tiles.Contains(attack.Target))
                {
                    return OutOfBounds;
                }
                // Fire sends the selected spell only for a slot the HUD shows unlocked (PossessionControls.SelectSpell).
                if (!attack.Melee && !HasSlot(observation.Possession, attack.Slot))
                {
                    return NotOffered;
                }

                return PlayerActionResolution.Of(new PossessionOrder(PossessionOrderKind.Attack, attack.Target, Melee: attack.Melee, Slot: attack.Slot));
            default:
                throw new InvalidOperationException($"No resolution for {action.GetType().Name}.");
        }
    }

    /// <summary>A cast as the click sends it: an offered spell other than Create Imp (which has its own
    /// action); a creature spell on a visible creature's handle, a place spell at a tile's centre. The
    /// simulation decides whether the cast lands (KeeperSpellRules), as for a click.</summary>
    private PlayerActionResolution Cast(PlayerObservationCapture capture, PlayerAction.CastSpell cast)
    {
        PlayerSpellOffer? offer = null;
        foreach (PlayerSpellOffer s in capture.Observation.Offers.Spells)
        {
            if (s.Spell == cast.Spell)
            {
                offer = s;
            }
        }

        if (offer is not PlayerSpellOffer spell || spell.Spell == BottomPanelView.CreateImpSpellId)
        {
            return NotOffered;
        }

        if ((cast.Target is null) == (cast.Tile is null) || spell.OnCreature != cast.Target is not null)
        {
            return NotOffered;
        }

        if (cast.Tile is TilePos tile)
        {
            if (!capture.Observation.Tiles.Contains(tile))
            {
                return OutOfBounds;
            }

            return PlayerActionResolution.Of(new CastSpellAtPlaceCommand(_player, cast.Spell, CreatureState.CentreOf(tile.X), CreatureState.CentreOf(tile.Y)));
        }
        if (!capture.TryResolve(cast.Target!.Value, out PlayerInputTarget target))
        {
            return PlayerActionResolution.Refused(PlayerRefusalReason.UnknownHandle);
        }

        return target.Kind switch
        {
            PlayerInputTargetKind.Creature => PlayerActionResolution.Of(new CastSpellOnCreatureCommand(_player, cast.Spell, target.Id)),
            PlayerInputTargetKind.Object => PlayerActionResolution.Of(new CastSpellOnObjectCommand(_player, cast.Spell, new ObjectId(target.Id))),
            _ => NotOffered,
        };
    }

    /// <summary>A door or trap click: an offered item whose slot is available for
    /// of a Workshop (that click places nothing), on a tile of the map. The simulation decides the placement.</summary>
    private static PlayerActionResolution Place(PlayerObservation observation, PlayerWorkshopKind kind, byte id, TilePos tile, Func<PlayerCommand> command)
    {
        bool offered = false;
        foreach (PlayerWorkshopOffer offer in observation.Offers.Workshop)
        {
            if (offer.Kind == kind && offer.Id == id && !offer.NeedsWorkshop)
            {
                offered = true;
            }
        }

        if (!offered)
        {
            return NotOffered;
        }

        return observation.Tiles.Contains(tile) ? PlayerActionResolution.Of(command()) : OutOfBounds;
    }

    private static readonly PlayerActionResolution OutOfBounds = PlayerActionResolution.Refused(PlayerRefusalReason.OutOfBounds),
        NotOffered = PlayerActionResolution.Refused(PlayerRefusalReason.NotOffered);

    private static PlayerActionResolution OnThing(PlayerObservationCapture capture, PlayerThingHandle handle,
        PlayerThingActions needed, Func<PlayerInputTarget, PlayerCommand?> command)
    {
        if (!capture.TryResolve(handle, out PlayerInputTarget target))
        {
            return PlayerActionResolution.Refused(PlayerRefusalReason.UnknownHandle);
        }

        if ((capture.Observation.Things[handle.Ordinal].Actions & needed) == 0)
        {
            return NotOffered;
        }

        return command(target) is PlayerCommand built ? PlayerActionResolution.Of(built) : NotOffered;
    }

    private static bool HasSlot(PlayerPossession? possession, int slot)
    {
        if (possession is null)
        {
            return false;
        }

        foreach (PlayerPossessionSlot s in possession.Slots)
        {
            if (s.Slot == slot)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Offered(IReadOnlyList<PlayerRoomOffer> rooms, RoomTypeId room)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].Room == room)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(IReadOnlyList<GuiButtonTarget> panels, GuiButtonTarget button)
    {
        for (int i = 0; i < panels.Count; i++)
        {
            if (panels[i] == button)
            {
                return true;
            }
        }

        return false;
    }
}
