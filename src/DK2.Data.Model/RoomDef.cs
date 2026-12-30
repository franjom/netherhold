// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Data.Model;

/// <summary>
/// Room placement flags (ROOMS record, offset 0x370).
/// STRONGLY INFERRED: ufdada/dk2-tools rooms_struct.bt bit order.
/// </summary>
[Flags]
public enum RoomFlags : uint
{
    PlaceableOnWater = 1u << 0,
    PlaceableOnLava = 1u << 1,
    PlaceableOnLand = 1u << 2,
    HasWalls = 1u << 3,
    Centre = 1u << 4,
    SpecialTiles = 1u << 5,
    NormalTiles = 1u << 6,
    Buildable = 1u << 7,
    SpecialWalls = 1u << 8,

    /// <summary>Bits 9 to 11 add 255 to the torch light's red, green and blue (the room loader,
    /// <c>0x004EBCD5..0x004EBD2A</c>; wall-torches.md §4). ufdada names bit 9 Attackable.</summary>
    TorchRedHigh = 1u << 9,
    TorchGreenHigh = 1u << 10,
    TorchBlueHigh = 1u << 11,
    HasFlame = 1u << 12,
    IsGood = 1u << 13,
}

/// <summary>
/// How a room's tiles are laid out/meshed as it grows.
/// STRONGLY INFERRED: rooms_struct.bt.
/// </summary>
public enum TileConstruction : byte
{
    None = 0,
    Complete = 1,
    QuadConstruction = 2,
    ThreeByThree = 3,
    ThreeByThreeRotated = 4,
    Normal = 5,
    CenterPool = 6,
    DoubleQuad = 7,
    FiveByFiveRotated = 8,
    HeroGate = 9,
    HeroGateTile = 10,
    HeroGate2By2 = 11,
    HeroGateFrontEndTile = 12,
    HeroGate3By1 = 13,
}

/// <summary>
/// One room type from the ROOMS(120) record (1055 bytes each).
/// Layout STRONGLY INFERRED — see docs/research/kwd-terrain-rooms.md.
/// </summary>
public sealed record RoomDef
{
    public required string Name { get; init; }
    public required byte RoomId { get; init; }
    public required RoomFlags Flags { get; init; }

    /// <summary>Gold cost per tile to build.</summary>
    public required ushort Cost { get; init; }
    /// <summary>Percentage of Cost refunded when sold.</summary>
    public required byte ReturnPercentage { get; init; }

    /// <summary>Terrain type laid down when this room is built.</summary>
    public required byte TerrainId { get; init; }
    public required TileConstruction Construction { get; init; }

    /// <summary>Creature this room spawns, if any (e.g. Crypt → Vampire).</summary>
    public required byte CreatedCreatureId { get; init; }

    /// <summary>Effect after room object creation, ROOMS file ushort at 0x384.</summary>
    public ushort CreatedObjectEffectId { get; init; }
    /// <summary>ROOMS file ushort at 0x382, runtime +0x421: the first Combat Pit ambient effect.</summary>
    public ushort RoomEffect421Id { get; init; }

    /// <summary>ROOMS file ushort at 0x386, runtime <c>+0x425</c>: the room's own effect, read by several
    /// handlers. The Portal's pre-arrival buildup (94); the effect a gold deposit asks for on each store
    /// pile it creates (<c>0x004F3C60</c>, <c>0x004F4090</c>: Treasury 60, Heart 0); the Workshop's steam
    /// (50), the Torture Chamber's and the Temple's.</summary>
    public ushort RoomEffect425Id { get; init; }

    /// <summary>ROOMS file ushort at 0x388, runtime <c>+0x427</c> (the loader copies eight words from
    /// file 0x382 to <c>+0x421</c>, <c>0x004EAE2A</c>). The Workshop's smoke (effect 51), played at a
    /// wall slot by its second timer (<c>0x004F4B20</c>); the Temple's 132.</summary>
    public ushort RoomEffect427Id { get; init; }

    /// <summary>ROOMS file ushort at 0x38A, runtime <c>+0x429</c>. The Workshop's lava bubbling
    /// (effect 93), played at a Steel Bucket by its last timer; the Temple's 98.</summary>
    public ushort RoomEffect429Id { get; init; }

    /// <summary>Object ids auto-placed on the room's tiles.</summary>
    public required IReadOnlyList<byte> ObjectIds { get; init; }

    public required ushort HealthGain { get; init; }
    public required Fp32 CeilingHeight { get; init; }
    public required byte RecommendedSizeX { get; init; }
    public required byte RecommendedSizeY { get; init; }
    public required byte OrderInEditor { get; init; }

    public required ushort NameStringId { get; init; }
    public required ushort TooltipStringId { get; init; }

    /// <summary>Text.str id of the build panel's description, record offset 0x37C, runtime <c>def+0x445</c> (<c>0x004EBDE5</c>).</summary>
    public ushort DescriptionStringId { get; init; }

    /// <summary>The torch a wall facing this room's floor carries (wall-torches.md §4). Absent
    /// from a hand-built definition, which gets the balance defaults' torch.</summary>
    public RoomTorch? Torch { get; init; }

    public bool IsBuildable
    {
        get
        {
            return ((Flags & RoomFlags.Buildable) == RoomFlags.Buildable);
        }
    }

    public bool PlaceableOnLand
    {
        get
        {
            return ((Flags & RoomFlags.PlaceableOnLand) == RoomFlags.PlaceableOnLand);
        }
    }

    public bool PlaceableOnWater
    {
        get
        {
            return ((Flags & RoomFlags.PlaceableOnWater) == RoomFlags.PlaceableOnWater);
        }
    }

    public bool PlaceableOnLava
    {
        get
        {
            return ((Flags & RoomFlags.PlaceableOnLava) == RoomFlags.PlaceableOnLava);
        }
    }

    public bool IsGood
    {
        get
        {
            return ((Flags & RoomFlags.IsGood) == RoomFlags.IsGood);
        }
    }

    public bool HasWalls
    {
        get
        {
            return ((Flags & RoomFlags.HasWalls) == RoomFlags.HasWalls);
        }
    }

    /// <summary>The strongly-typed room type, when it is one we have named.</summary>
    ///
    /// <remarks>
    /// A table of the named ids rather than <c>Enum.IsDefined</c>, which boxes its arguments: the
    /// per-tick rules ask this for every room, and in the whole run it was the simulation's third
    /// largest allocation (ADR-0696).
    /// </remarks>
    public RoomTypeId? TypeId
    {
        get
        {
            return NamedIdLookup[RoomId];
        }
    }

    private static readonly RoomTypeId?[] NamedIdLookup = NamedIds();

    private static RoomTypeId?[] NamedIds()
    {
        var ids = new RoomTypeId?[256];
        foreach (RoomTypeId id in Enum.GetValues(typeof(RoomTypeId)))
        {
            ids[(byte)id] = id;
        }

        return ids;
    }
}

/// <summary>
/// A room's wall torch, read from its ROOMS record (wall-torches.md §4, STRONGLY INFERRED against the
/// shipped file). Colours include the +255 of flags 9 to 11.
/// </summary>
/// <param name="Red">File byte <c>0x397</c>, plus 255 with <see cref="RoomFlags.TorchRedHigh"/>.</param>
/// <param name="Green">File byte <c>0x398</c>, plus 255 with <see cref="RoomFlags.TorchGreenHigh"/>.</param>
/// <param name="Blue">File byte <c>0x399</c>, plus 255 with <see cref="RoomFlags.TorchBlueHigh"/>.</param>
/// <param name="Intensity">File word <c>0x36E</c>, kept by DK2 as one byte.</param>
/// <param name="Height">File word <c>0x380</c>, in 1/4096 tile.</param>
/// <param name="Radius">File dword <c>0x3C3</c>, in 1/4096 tile, before the light setter's clamp.</param>
/// <param name="ArtName">The torch art resource at <c>0x3C7</c>.</param>
/// <param name="HasArt">The name is non-empty, the loader's test for the art flag (<c>0x004EBE58</c>); false is a light with no mesh.</param>
public sealed record RoomTorch(
    int Red, int Green, int Blue, byte Intensity, int Height, int Radius, string ArtName, bool HasArt);
