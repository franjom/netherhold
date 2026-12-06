// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Players;

/// <summary>An ordinary player action, as a human issues it. The family is closed to this
/// assembly, so no raw slot or arbitrary command can be requested. The host turns an admitted
/// action into the same commands as the human input path.</summary>
public abstract record PlayerAction
{
    private protected PlayerAction() { }

    /// <summary>The action's family, in which capability offers are expressed.</summary>
    public PlayerActionKinds Kind
    {
        get
        {
            return Family;
        }
    }

    // Only this assembly can override it, so no type elsewhere can derive: a record keeps a
    // protected copy constructor and cannot close itself by constructor access alone.
    private protected abstract PlayerActionKinds Family { get; }

    /// <summary>Tags (or untags) the rectangle between two corners for digging.</summary>
    public sealed record TagArea(TilePos From, TilePos To, bool Untag = false) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.TagArea;
            }
        }
    }

    /// <summary>Builds a room over the rectangle between two corners, as a dragged build does.</summary>
    public sealed record BuildRoom(RoomTypeId Room, TilePos From, TilePos To) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.BuildRoom;
            }
        }
    }

    /// <summary>Presses a bottom-panel button; campaign scripts observe these presses.</summary>
    public sealed record SelectPanel(GuiButtonTarget Button) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.SelectPanel;
            }
        }
    }

    /// <summary>Picks a visible thing up into the hand.</summary>
    public sealed record PickUp(PlayerThingHandle Thing) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.PickUp;
            }
        }
    }

    /// <summary>Drops the hand's top item on a tile.</summary>
    public sealed record DropAt(TilePos Tile) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.DropAt;
            }
        }
    }

    /// <summary>Slaps a visible creature.</summary>
    public sealed record Slap(PlayerThingHandle Thing) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.Slap;
            }
        }
    }

    /// <summary>Activates a visible special's box with the hand.</summary>
    public sealed record ActivateSpecial(PlayerThingHandle Special) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.ActivateSpecial;
            }
        }
    }

    /// <summary>Casts Create Imp on a tile.</summary>
    public sealed record CreateImpAt(TilePos Tile) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.CreateImpAt;
            }
        }
    }

    /// <summary>Places an offered door's blueprint on a tile (Task 4), as a click with the door selected sends it.</summary>
    public sealed record PlaceDoor(byte Door, TilePos Tile) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.PlaceDoor;
            }
        }
    }

    /// <summary>Places an offered trap's blueprint on a tile (Task 4), as a click with the trap selected sends it.</summary>
    public sealed record PlaceTrap(byte Trap, TilePos Tile) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.PlaceTrap;
            }
        }
    }

    /// <summary>Locks or unlocks an own door (schema 12), as the Hand's click on it does (action 93, <c>0x00513800</c>).</summary>
    public sealed record ToggleLock(TilePos Tile) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.ToggleLock;
            }
        }
    }

    /// <summary>Casts an offered spell (Task 4): a creature spell on a visible creature
    /// (<paramref name="Target"/>), a place spell at a tile's centre (<paramref name="Tile"/>), as a click
    /// on the hovered creature or ground sends it (<c>PlacementCursor.Spell</c>). Exactly one of the two.</summary>
    public sealed record CastSpell(byte Spell, PlayerThingHandle? Target = null, TilePos? Tile = null) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.CastSpell;
            }
        }
    }

    /// <summary>Skips the level's intro camera path; offered only while it plays.</summary>
    public sealed record SkipIntro : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.SkipIntro;
            }
        }
    }

    /// <summary>While possessing (schema 13): the client holds Forward (and Run) and turns toward a tile's centre as
    /// mouse look would, every turn, until the view stands on the tile, another steer, stop or attack replaces it, or the
    /// possession ends. The poses come from the first-person movement step, so collision and speed are the client's.</summary>
    public sealed record PossessedSteer(TilePos Toward, bool Run = false) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.PossessedSteer;
            }
        }
    }

    /// <summary>While possessing (schema 13): releases the held keys.</summary>
    public sealed record PossessedStop : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.PossessedStop;
            }
        }
    }

    /// <summary>While possessing (schema 13): selects melee (<paramref name="Melee"/>) or spell slot
    /// <paramref name="Slot"/> (0-2), turns the view to face a tile's centre and presses Fire. It replaces a held steer
    /// (the creature stands still to strike). The simulation picks the target inside the aim cone (an enemy creature, a
    /// door, a trap, ...); the aim is the tile's centre, so a target well off it can be missed.</summary>
    public sealed record PossessedAttack(TilePos Target, bool Melee = true, int Slot = 0) : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.PossessedAttack;
            }
        }
    }

    /// <summary>Ends the possession (schema 13), as the owner's key does.</summary>
    public sealed record LeavePossession : PlayerAction
    {
        private protected override PlayerActionKinds Family
        {
            get
            {
                return PlayerActionKinds.LeavePossession;
            }
        }
    }
}
