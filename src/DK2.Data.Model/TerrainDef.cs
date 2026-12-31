// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Data.Model;

/// <summary>
/// Terrain type flags (TERRAIN record, offset 0x190).
/// STRONGLY INFERRED: ufdada/dk2-tools terrains_struct.bt bit order.
/// </summary>
[Flags]
public enum TerrainFlags : uint
{
    Solid = 1u << 0,
    Impenetrable = 1u << 1,
    Ownable = 1u << 2,
    Taggable = 1u << 3,
    Room = 1u << 4,
    Attackable = 1u << 5,
    Torch = 1u << 6,
    Water = 1u << 7,
    Lava = 1u << 8,
    AlwaysExplored = 1u << 9,
    PlayerColouredPath = 1u << 10,
    PlayerColouredWall = 1u << 11,
    ConstructionTypeWater = 1u << 12,
    ConstructionTypeQuad = 1u << 13,
    UnexploreIfDugByAnotherPlayer = 1u << 14,
    FillInable = 1u << 15,
    AllowRoomWalls = 1u << 16,
    Decay = 1u << 17,
    RandomTexture = 1u << 18,
    TerrainColorRed = 1u << 19,
    TerrainColorGreen = 1u << 20,
    TerrainColorBlue = 1u << 21,
    DwarfCanDigThrough = 1u << 23,
    RevealThroughFogOfWar = 1u << 24,
    AmbientColorRed = 1u << 25,
    AmbientColorGreen = 1u << 26,
    AmbientColorBlue = 1u << 27,
    TerrainLight = 1u << 28,
    AmbientLight = 1u << 29,
}

/// <summary>
/// One terrain type from the TERRAIN(110) record (552 bytes each).
/// Gameplay fields only; art resources are omitted (see DK2.Assets).
/// Layout STRONGLY INFERRED — see docs/research/kwd-terrain-rooms.md.
/// </summary>
public sealed record TerrainDef
{
    public required string Name { get; init; }
    public required byte TerrainId { get; init; }
    public required TerrainFlags Flags { get; init; }

    /// <summary>Health a tile of this type starts with. Digging subtracts from it.</summary>
    public required ushort StartingHealth { get; init; }
    public required ushort MaxHealth { get; init; }

    /// <summary>TERRAIN file byte 0x1DE (runtime <c>+0x1C3</c>): how many textures the terrain's
    /// RandomTexture or Decay variant chooses among; 0 or 1 means one (floor-and-terrain-pieces.md).</summary>
    public byte TextureVariants { get; init; }

    /// <summary>Effect on reaching max health, TERRAIN file ushort at 0x1A4.</summary>
    public ushort MaxHealthEffectId { get; init; }

    /// <summary>Effect on destruction into a different terrain, TERRAIN file ushort at 0x1A6.</summary>
    public ushort DestroyedEffectId { get; init; }

    /// <summary>TERRAIN file bytes 0x1DF-0x1FE (<c>TERRAIN_ROCK</c>, <c>ROOM_TREASURE</c>, ...): the name the
    /// loader (<c>0x004F66E0</c>) resolves to definition <c>+0x195</c>, the category of every sound a tile of
    /// this terrain requests; a room's tiles carry their room terrain's. Empty for the six terrains without
    /// one (docs/research/sound-effects.md section 7).</summary>
    public string SoundCategory { get; init; } = string.Empty;

    /// <summary>File <c>0x204</c>, 32 bytes: the category its ambience plays in while the camera is a possessed creature's
    /// (definition <c>+0x19D</c>). Only Water and Lava ship one; empty means <see cref="SoundCategory"/>.</summary>
    public string FirstPersonSoundCategory { get; init; } = string.Empty;

    /// <summary>Gold yielded when mined out (gold seams / gems).</summary>
    public required ushort GoldValue { get; init; }
    public required ushort ManaGain { get; init; }
    public required ushort MaxManaGain { get; init; }

    /// <summary>
    /// Health change per second for creatures on this tile. Negative values heal:
    /// Hero Lair stores -67 (STRONGLY INFERRED — reads as 65469 if treated as unsigned),
    /// which is why this field is signed.
    /// </summary>
    public required short Damage { get; init; }

    /// <summary>Terrain this becomes at full health (e.g. reinforced wall).</summary>
    public required byte MaxHealthTypeTerrainId { get; init; }
    /// <summary>Terrain this becomes when destroyed (e.g. wall to path).</summary>
    public required byte DestroyedTypeTerrainId { get; init; }

    public required Fp32 Depth { get; init; }
    public required ushort NameStringId { get; init; }
    public required ushort TooltipStringId { get; init; }

    /// <summary>The terrain lattice's bytes (terrain-lattice.md §4); null for a definition not read
    /// from a file, which the writer then leaves as its template has them.</summary>
    public TerrainWibble? Wibble { get; init; }

    /// <summary>Null leaves a writer template's authored light colours unchanged.</summary>
    public TerrainLighting? Lighting { get; init; }

    /// <summary>Authored point-light height; null preserves a writer template's value.</summary>
    public Fp32? TerrainLightHeight { get; init; }

    public bool IsSolid
    {
        get
        {
            return ((Flags & TerrainFlags.Solid) == TerrainFlags.Solid);
        }
    }

    public bool IsImpenetrable
    {
        get
        {
            return ((Flags & TerrainFlags.Impenetrable) == TerrainFlags.Impenetrable);
        }
    }

    public bool IsOwnable
    {
        get
        {
            return ((Flags & TerrainFlags.Ownable) == TerrainFlags.Ownable);
        }
    }

    public bool IsTaggable
    {
        get
        {
            return ((Flags & TerrainFlags.Taggable) == TerrainFlags.Taggable);
        }
    }

    public bool IsRoom
    {
        get
        {
            return ((Flags & TerrainFlags.Room) == TerrainFlags.Room);
        }
    }

    public bool IsAttackable
    {
        get
        {
            return ((Flags & TerrainFlags.Attackable) == TerrainFlags.Attackable);
        }
    }

    public bool IsWater
    {
        get
        {
            return ((Flags & TerrainFlags.Water) == TerrainFlags.Water);
        }
    }

    public bool IsLava
    {
        get
        {
            return ((Flags & TerrainFlags.Lava) == TerrainFlags.Lava);
        }
    }

    /// <summary>
    /// Whether the real terrain remains visible through an undiscovered tile.
    /// DKII.EXE tests terrain flag bit 24 in the same branch as its persisted
    /// per-tile fog bit. The six shipped users are impenetrable rock, water,
    /// lava, gold, gems and the map edge.
    /// </summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/fog-of-war.md")]
    public bool IsRevealedThroughFog
    {
        get
        {
            return ((Flags & TerrainFlags.RevealThroughFogOfWar) == TerrainFlags.RevealThroughFogOfWar);
        }
    }
}
