// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Collections.Generic;
using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

public enum StructureKind { Door, Trap }

/// <summary>Door and trap registries allocate ids independently.</summary>
public readonly record struct StructureId(StructureKind Kind, int Value);

/// <summary>How an unbuilt door or trap is drawn: DK2 replaces every material of its model with the
/// additive <c>AA_BlueTexture</c> or <c>AA_RedTexture</c> (structure-drawing.md section 5).</summary>
public enum BlueprintTint : byte { None, Blue, Red }

/// <summary>A door or trap at its tile centre; settled door poses, trap heading and viewer visibility.
/// Evidence and remaining animation limits: structure-drawing.md.</summary>
public readonly record struct StructureView(StructureId Id, TilePos Tile, PlayerId Owner, AssetRef Mesh,
    int Heading, bool UnderConstruction, int Height)
{
    public int PosX
    {
        get
        {
            return Tile.X * Fp32.One + Fp32.One / 2;
        }
    }

    public int PosY
    {
        get
        {
            return Tile.Y * Fp32.One + Fp32.One / 2;
        }
    }

    public int MeshYaw
    {
        get
        {
            return (Heading + 0x400) & 0x7FF;
        }
    }

    public bool LastFrame
    {
        get
        {
            return Id.Kind == StructureKind.Door;
        }
    }

    public AssetRef LockMesh { get; init; }

    /// <summary>A trap's art plays when it is a clip, over and over (<c>0x004A8CCE</c>); a door stands at its clip's end.</summary>
    public bool PlaysAnimation
    {
        get
        {
            return Id.Kind == StructureKind.Trap;
        }
    }

    /// <summary>The turn the shown art was installed in (<see cref="TrapFiringClip"/>), if a shot has changed it.</summary>
    public GameTick? AnimationStartedAt { get; init; }

    /// <summary>The model's RenderInfo tint, one value for all three channels, added to every vertex's
    /// light before the point lights (<c>0x00583120</c> stores it x255 at draw <c>+0x40</c>;
    /// <c>0x005836A0</c> starts each vertex there). A built door carries <see cref="WorldView.BuiltDoorTint"/>
    /// and nothing else does; a blueprint's flat plan materials ignore it.</summary>
    public byte InstanceTint { get; init; }

    /// <summary>None for a built structure; otherwise this turn's plan colour (<see cref="WorldView.PlanTint"/>).</summary>
    public BlueprintTint Plan { get; init; }

    /// <summary>Both are blueprints and only the plan colour differs: a blink, not a new model.</summary>
    public bool IsBlinkOf(in StructureView other)
    {
        return Plan != BlueprintTint.None && other.Plan != BlueprintTint.None && this with { Plan = other.Plan } == other;
    }
}

public sealed partial class WorldView
{
    /// <summary>The tint a built door's RenderInfo holds (<c>0x004A6B70</c> stores 0x80 at thing
    /// <c>+0x8C..+0x8E</c>, RenderInfo <c>+0x48..+0x4A</c>, when construction is zero; a blueprint
    /// stores 0xFF and a built or hidden trap 0). It is half a channel of base light, so a door
    /// stays visible where no point light reaches it. STRONGLY INFERRED.</summary>
    public const byte BuiltDoorTint = 0x80;

    public IEnumerable<StructureView> Structures(WorldState world)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        foreach (DoorState door in world.Doors)
        {
            var tile = new TilePos(door.X, door.Y);
            if (!world.Contains(tile.X, tile.Y) || !IsVisible(world, tile)
                || (door.UnderConstruction && door.PlayerId != _viewingPlayerId)
                || IsHiddenSecretDoor(world, tile.X, tile.Y)
                || !_database.Doors.TryGetValue(door.DoorId, out DoorDef? definition))
            {
                continue;
            }

            yield return new StructureView(new StructureId(StructureKind.Door, door.Id), tile,
                new PlayerId(door.PlayerId), AssetRef.ForDoor(definition.Name, door.Open),
                door.Orientation == 0 ? 0x200 : 0, door.UnderConstruction, FloorHeight(world, tile.X, tile.Y))
            {
                LockMesh = !door.UnderConstruction && door.Health > 0 && !door.Open
                    && door.LockMode == 3 && door.LockPickTicks == 0
                    && (definition.Flags & (DoorFlags.Barricade | DoorFlags.Secret)) == 0
                    ? AssetRef.ForDoorLock(definition.Name) : default,
                Plan = door.UnderConstruction ? PlanTint(world, StructureKind.Door, new PlayerId(door.PlayerId)) : BlueprintTint.None,
                InstanceTint = door.UnderConstruction ? (byte)0 : BuiltDoorTint,
            };
        }
        foreach (TrapState trap in world.Traps)
        {
            var tile = new TilePos(trap.X, trap.Y);
            if (!world.Contains(tile.X, tile.Y) || !IsVisible(world, tile)
                || ((trap.Hidden || trap.UnderConstruction) && trap.PlayerId != _viewingPlayerId)
                || !_database.Traps.TryGetValue(trap.TrapId, out TrapDef? definition))
            {
                continue;
            }

            (bool firing, GameTick? installed) = _trapFiring.Shown(world, trap, definition);
            yield return new StructureView(new StructureId(StructureKind.Trap, trap.Id), tile,
                new PlayerId(trap.PlayerId), firing ? AssetRef.ForTrapFiring(definition.Name) : AssetRef.ForTrap(definition.Name),
                trap.Heading, trap.UnderConstruction, FloorHeight(world, tile.X, tile.Y))
            {
                AnimationStartedAt = installed,
                Plan = trap.UnderConstruction ? PlanTint(world, StructureKind.Trap, new PlayerId(trap.PlayerId)) : BlueprintTint.None,
            };
        }
    }

    private readonly TrapFiringClip _trapFiring = new TrapFiringClip();
    private WorldState? _planWorkshopWorld;
    private long _planWorkshopTick = -1;
    private PlayerId _planWorkshopPlayer;
    private bool _planWorkshopOwned;

    /// <summary>The plan colour of a blueprint this turn: blue while its keeper owns a Workshop
    /// (player <c>+0x1121</c>, refreshed each turn by <c>Player_Tick</c>), otherwise red and blue on
    /// alternate turns, a door blue on even turns and a trap red (<c>0x004A6B70</c>, <c>0x004A9F10</c>).</summary>
    public BlueprintTint PlanTint(WorldState world, StructureKind kind, PlayerId owner)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        long turn = world.CurrentTick.Value;
        if (!ReferenceEquals(world, _planWorkshopWorld) || turn != _planWorkshopTick || owner != _planWorkshopPlayer)
        {
            _planWorkshopWorld = world;
            // Once per turn and keeper, as DK2 refreshes the flag, not once per structure or frame.
            _planWorkshopTick = turn;
            _planWorkshopPlayer = owner;
            _planWorkshopOwned = OwnsWorkshopTile(world, owner);
        }
        if (_planWorkshopOwned)
        {
            return BlueprintTint.Blue;
        }

        bool even = (turn & 1) == 0;
        return even == (kind == StructureKind.Door) ? BlueprintTint.Blue : BlueprintTint.Red;
    }

    private bool OwnsWorkshopTile(WorldState world, PlayerId owner)
    {
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
        {
            ref TileState tile = ref world.Tile(new TilePos(x, y));
            if (tile.OwnerPlayerId == owner.Value && _database.RoomsByTerrain.TryGetValue(tile.TerrainId, out RoomDef? room)
                && room.RoomId == (byte)RoomTypeId.Workshop)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
