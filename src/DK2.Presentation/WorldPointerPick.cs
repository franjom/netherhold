// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The drawn things a host offers <see cref="WorldPointerPick"/>: after <see cref="WorldHoverPicker.Begin"/>, every
/// drawn creature, object that is a hover target, door and trap with its measures; the rendered result, else the sweep.</summary>
public interface IHoverPickScene
{
    /// <summary>The pick over this frame's drawn things along the pointer ray.</summary>
    WorldHoverHit PickHoverEntity(WorldHoverPicker picker, Vector3 origin, Vector3 direction);
}

/// <summary>One pointer pick: the pointer's tile, its ray, whether the objects-only key counts and is held, the view the
/// pick culls by, whether the tool keeps the hovered creature (<see cref="HandHoverMemory.ToolRemembers"/>) and the clock.</summary>
public readonly record struct WorldPointerPickInput(TilePos Tile, HoverPickRay Ray, bool ObjectsOnly, ViewFrustum? Frustum,
    bool RemembersCreature, long Milliseconds);

/// <summary>What the Hand points at on the pointer's tile (Hand_ResolveScreenTarget <c>0x005992B0</c>), the steps a host
/// shares: an unexplored tile is the bare tile; so is a navigation-solid tile or another keeper's secret door
/// (<see cref="LeavesBareTile"/>); else the ray's hit on the tile's top plane bounds the pick, which the host's drawn things
/// are offered to under <see cref="HoverPickRules"/>. Last, <see cref="Memory"/> may put back a creature hovered in the last
/// 300 ms. The host keeps the camera and the meshes (<see cref="IHoverPickScene"/>).</summary>
public sealed class WorldPointerPick
{
    private readonly WorldView _view;
    private readonly WorldHoverPicker _picker = new WorldHoverPicker();
    private readonly Func<WorldHoverKind, int, bool> _rendered, _fallback;
    private readonly Func<WorldHoverHit, bool> _resolves;
    private WorldState? _world;
    private GameDatabase? _database;
    private PlayerId _viewer;
    private bool _objectsOnly;

    public WorldPointerPick(WorldView view)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
        // Made once: a pick runs every frame and allocates nothing.
        _rendered = (kind, id) => HoverPickRules.Rendered(_world!, _database!, kind, id, _objectsOnly);
        _fallback = (kind, id) => HoverPickRules.Fallback(_world!, _database!, kind, id, _objectsOnly);
        _resolves = candidate => HoverPickRules.Resolves(_world!, candidate, _viewer);
    }

    /// <summary>The hovered creature the pick keeps for 300 ms (<c>0x0040C600</c>).</summary>
    public HandHoverMemory Memory { get; } = new HandHoverMemory();

    /// <summary>The two exits <c>0x005992B0</c> takes after its first projection, before any rendered pick or sweep
    /// (<c>0x005994F3</c>, <c>0x005994FF</c>): the bare tile when the world's navigation-solid test (slot <c>+0x208</c>,
    /// <c>0x00509200</c>, solid terrain) holds, or when the tile carries the secret-door mark (tile byte <c>+0xB</c> bit 0)
    /// and its owner is not the viewer. Ours tests the pointer's tile, where DK2 tests the tile its first projection lands on
    /// (a plane at height 2) and takes the exits only when its tile query <c>+0x120</c> also answers.</summary>
    public static bool LeavesBareTile(WorldState world, GameDatabase database, TilePos tile, PlayerId viewer)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        ref TileState cell = ref world.Tile(tile);
        return database.TerrainById(cell.TerrainId).IsSolid || (cell.SecretDoor && cell.OwnerPlayerId != viewer.Value);
    }

    /// <summary>The pick on <paramref name="input"/>'s tile, on that tile (<see cref="WorldHoverPicker.OnPointerTile"/>).</summary>
    public WorldHoverHit Resolve(WorldState world, GameDatabase database, PlayerId viewer, in WorldPointerPickInput input,
        IHoverPickScene scene)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        if (scene is null)
        {
            throw new ArgumentNullException(nameof(scene));
        }

        WorldHoverHit hit = Pick(world, database, viewer, input, scene, out bool nothingHit);
        return Memory.Apply(world, database, viewer, hit, nothingHit, input.RemembersCreature, input.Milliseconds);
    }

    /// <param name="nothingHit">The ray missed the tile's top plane: ours' stand-in for DK2's pick kind 0, left when neither
    /// projection's tile query answers.</param>
    private WorldHoverHit Pick(WorldState world, GameDatabase database, PlayerId viewer, in WorldPointerPickInput input,
        IHoverPickScene scene, out bool nothingHit)
    {
        nothingHit = false;
        TilePos tile = input.Tile;
        var bare = new WorldHoverHit(WorldHoverKind.Tile, tile);
        if (HoverCursorResolver.FogHit(world, viewer, tile) is WorldHoverHit fogged)
        {
            return fogged;
        }

        if (LeavesBareTile(world, database, tile, viewer))
        {
            return bare;
        }

        HoverPickRay ray = input.Ray;
        if (!WorldHoverPicker.TryCastTerrain(ray.Origin, ray.Direction, _view.TileAt(world, tile.X, tile.Y).Solid,
                out float terrainDistance, out Vector3 ground))
        {
            nothingHit = true;
            return bare;
        }

        _world = world;
        _database = database;
        _viewer = viewer;
        _objectsOnly = input.ObjectsOnly;
        _picker.Begin(ray, terrainDistance, tile, ground, _rendered, _fallback, _resolves, input.ObjectsOnly, input.Frustum);
        return WorldHoverPicker.OnPointerTile(scene.PickHoverEntity(_picker, ray.Origin, ray.Direction), tile);
    }
}

/// <summary>The Hand's memory of the creature it last hovered (interface <c>+0x108A</c> the creature, <c>+0x108C</c> the
/// time, <c>+0x1090</c> its pick kind). <c>Hand_UpdateHoverTarget</c> (<c>0x0040C290</c>) stores a creature pick the hand may
/// hover (<c>0x0048E670</c>; ours <see cref="HandRules.HasPickupPermission"/>) with the time. It returns 0 for a pick of
/// nothing (kind 0, or above 7) and for a tile whose terrain is not Solid; every entity kind returns 1. On a 0, with the time
/// at most 300 ms old, <c>0x0040BFF0</c> calls <c>0x0040C600</c>, which writes the remembered creature back into the pick
/// record the click reads, in tool modes 0, 5, 8 and 10 only (table <c>0x0040C114</c>). Not built: its gates on the local
/// player's <c>+0x19A</c>, the interface's <c>+0x132E</c> bit 0 and <c>+0xFD</c> (unmapped), and a pointer with no tile,
/// for which ours makes no pick at all.</summary>
public sealed class HandHoverMemory
{
    /// <summary>How long the hover is kept (<c>0x0040C08A</c>, 0x12C).</summary>
    public const int WindowMilliseconds = 300;

    private int? _creatureId;
    private long _hoveredAt;

    /// <summary>Whether the last <see cref="Apply"/> put the remembered creature back.</summary>
    public bool Restored { get; private set; }

    /// <summary>The tool modes the jump table at <c>0x0040C114</c> sends to the restore: 0, the hand with no panel choice;
    /// 5, a special waiting for its creature (under the hand); 8, a keeper spell chosen; 10, the query tool. A tag drag is
    /// mode 1, which the table leaves out.</summary>
    public static bool ToolRemembers(HudToolState tools, PlayerInputTranslator input)
    {
        if (tools is null)
        {
            throw new ArgumentNullException(nameof(tools));
        }

        if (input is null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (input.ExcavationPreviewTagged != null)
        {
            return false;
        }

        return tools.QueryTool || (tools.Tool == DungeonToolMode.Hand
            && (tools.PanelChoice is not BottomPanelChoiceKey choice || choice.Kind == BottomPanelChoiceKind.Spell));
    }

    /// <summary>A host that made no pick this time: nothing was put back.</summary>
    public void NoPick()
    {
        Restored = false;
    }

    /// <summary>Stores a creature pick, or puts the remembered creature back over an open tile or when
    /// <paramref name="nothingHit"/>; any other pick is kept. DK2 rewrites the record whether or not the creature may still be
    /// hovered (its tint then asks again); ours drops a creature that is gone.</summary>
    public WorldHoverHit Apply(WorldState world, GameDatabase database, PlayerId viewer, WorldHoverHit pick, bool nothingHit,
        bool toolRemembers, long milliseconds)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        Restored = false;
        if (pick.Kind == WorldHoverKind.Creature)
        {
            if (world.CreatureById(pick.EntityId) is { } creature && HandRules.HasPickupPermission(world, database, creature, viewer))
            {
                _creatureId = pick.EntityId;
                _hoveredAt = milliseconds;
            }

            return pick;
        }

        bool openTile = pick.Kind == WorldHoverKind.Tile && world.Contains(pick.Tile)
            && !database.TerrainById(world.Tile(pick.Tile).TerrainId).IsSolid;
        if (!(openTile || nothingHit) || !toolRemembers || _creatureId is not int remembered || milliseconds > _hoveredAt + WindowMilliseconds
            || world.CreatureById(remembered) is null)
        {
            return pick;
        }

        Restored = true;
        return new WorldHoverHit(WorldHoverKind.Creature, pick.Tile, remembered);
    }
}
