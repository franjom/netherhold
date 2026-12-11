// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.PlayerRuns;

/// <summary>What a watched controller's command did with the Keeper's hand.</summary>
public enum PlayerHandMarkKind : byte
{
    /// <summary>A creature, object or gold picked up.</summary>
    Lift,
    Drop,
    Slap,
    /// <summary>A Keeper spell cast at a place or on a creature.</summary>
    Cast,
}

/// <summary>Where a watched controller's hand acted: the kind and the tile, for the watcher's marks.</summary>
public readonly record struct PlayerHandMark(PlayerHandMarkKind Kind, TilePos Tile, GameTick Tick);

/// <summary>
/// The hand's work in a watched controller's commands, for a host that cannot move a hand cursor through them: the tile
/// of each pickup, drop, slap and cast. A pickup's or slap's tile is where its creature or object stands in the world the
/// command is about to enter, which the watcher sees and the controller does not; nothing here reaches the controller.
/// </summary>
public static class PlayerHandMarks
{
    /// <summary>Adds the marks of <paramref name="commands"/>, about to enter the tick after <paramref name="world"/>'s
    /// current one, to <paramref name="marks"/>; a command whose target is gone adds none.</summary>
    public static void Describe(IReadOnlyList<PlayerCommand> commands, WorldState world, List<PlayerHandMark> marks)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(marks);
        GameTick tick = world.CurrentTick;
        foreach (PlayerCommand command in commands)
        {
            (PlayerHandMarkKind Kind, TilePos? Tile) mark = command switch
            {
                PickUpCreatureCommand lift => (PlayerHandMarkKind.Lift, world.CreatureById(lift.CreatureId)?.Tile),
                PickUpObjectCommand lift => (PlayerHandMarkKind.Lift, ObjectTile(world, lift.ObjectId)),
                PickUpStoreGoldCommand lift => (PlayerHandMarkKind.Lift, lift.Tile),
                DropCommand drop => (PlayerHandMarkKind.Drop, drop.Tile),
                SlapCreatureCommand slap => (PlayerHandMarkKind.Slap, world.CreatureById(slap.CreatureId)?.Tile),
                CastSpellAtPlaceCommand cast => (PlayerHandMarkKind.Cast, CreatureState.TileOf(cast.X, cast.Y)),
                CastSpellOnObjectCommand cast => (PlayerHandMarkKind.Cast, world.ObjectById(cast.ObjectId.Value) is { } thing
                    ? world.TilePosition(thing.TileIndex) : null),
                CastSpellOnCreatureCommand cast => (PlayerHandMarkKind.Cast, world.CreatureById(cast.CreatureId)?.Tile),
                _ => (PlayerHandMarkKind.Lift, null),
            };
            if (mark.Tile is TilePos tile)
            {
                marks.Add(new PlayerHandMark(mark.Kind, tile, tick));
            }
        }
    }

    private static TilePos? ObjectTile(WorldState world, int id)
    {
        return world.ObjectById(id) is ObjectState thing ? CreatureState.TileOf(thing.PosX, thing.PosY) : null;
    }
}
