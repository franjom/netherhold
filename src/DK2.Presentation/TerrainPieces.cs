// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Collections.Generic;
using DK2.Assets;

namespace DK2.Presentation;

/// <summary>What fills a tile's four quarters: nothing, a player-coloured floor, a
/// player-coloured wall top, or the Hero Lair's floor (terrain 0x23, one set for every owner).</summary>
public enum QuarterKind : byte
{
    None,
    Floor,
    Top,
    HeroLair,
}

/// <summary>
/// The pieces a plain terrain tile draws, as DK2's builder picks them (<c>0x0043E860</c>,
/// floor-and-terrain-pieces.md §5, Q71): a face (art 1) on each open side, then a top (art 2), a
/// whole floor (art 0), or four player quarters chosen by the neighbour mask. A tag does not change
/// the pieces: it tints every piece the tile draws (<see cref="TileView.Tagged"/>, tag-highlight.md).
/// Sides are N, E, S, W (0..3) and a face's rotation is its side; quadrants are NW, NE, SE, SW
/// (0..3). Rooms, water and lava draw nothing here.
/// </summary>
public readonly struct TerrainPieces : IEquatable<TerrainPieces>
{
    // Bits 0-3 the faces, 4 a top, 5 a claimed Mana Vault's floor, 6 a whole floor, 7-8 the quarter kind,
    // 9-20 four 3-bit quarter pieces, 21-23 the player set.
    private const int TopBit = 1 << 4, ClaimedFloorBit = 1 << 5, FloorBit = 1 << 6;
    private const int KindShift = 7, PieceShift = 9, SetShift = 21;

    // The rotation each quadrant's piece takes, NW, NE, SE, SW (0x004400E9's four arms).
    private static readonly int[] QuadrantRotations = [2, 3, 0, 1];

    private readonly uint _bits;

    private TerrainPieces(uint bits)
    {
        _bits = bits;
    }

    public bool IsEmpty
    {
        get
        {
            return _bits == 0;
        }
    }

    public bool HasFace(int side)
    {
        return side is >= 0 and <= 3 ? (_bits & (1u << side)) != 0 : throw new ArgumentOutOfRangeException(nameof(side));
    }

    public bool HasTop
    {
        get
        {
            return (_bits & TopBit) != 0;
        }
    }

    public bool HasFloor
    {
        get
        {
            return (_bits & FloorBit) != 0;
        }
    }

    /// <summary>The Mana Vault's floor once a player owns it (<see cref="TerrainPieceKeys.ClaimedFloor"/>).</summary>
    public bool HasClaimedFloor
    {
        get
        {
            return (_bits & ClaimedFloorBit) != 0;
        }
    }

    public QuarterKind Quarters
    {
        get
        {
            return (QuarterKind)((_bits >> KindShift) & 3);
        }
    }

    /// <summary>The player set the quarters come from: the owner's id − 1; 0 for
    /// <see cref="QuarterKind.HeroLair"/>, which has one set.</summary>
    public int QuarterSet
    {
        get
        {
            return (int)((_bits >> SetShift) & 7);
        }
    }

    /// <summary>Quadrant <paramref name="quadrant"/>'s piece, 0..4.</summary>
    public int QuarterPiece(int quadrant)
    {
        return quadrant is >= 0 and <= 3
        ? (int)((_bits >> (PieceShift + (3 * quadrant))) & 7)
        : throw new ArgumentOutOfRangeException(nameof(quadrant));
    }

    /// <summary>The rotation a quadrant's piece is drawn at (fixed per quadrant).</summary>
    public static int QuarterRotation(int quadrant)
    {
        return QuadrantRotations[quadrant];
    }

    internal TerrainPieces WithFace(int side)
    {
        return new TerrainPieces(_bits | (1u << side));
    }

    internal TerrainPieces WithTop()
    {
        return new TerrainPieces(_bits | TopBit);
    }

    internal TerrainPieces WithFloor()
    {
        return new TerrainPieces(_bits | FloorBit);
    }

    internal TerrainPieces WithClaimedFloor()
    {
        return new TerrainPieces(_bits | ClaimedFloorBit);
    }

    internal TerrainPieces WithQuarters(QuarterKind kind, int set, int pieces)
    {
        return new TerrainPieces(_bits | ((uint)kind << KindShift) | ((uint)pieces << PieceShift) | ((uint)set << SetShift));
    }

    public bool Equals(TerrainPieces other)
    {
        return _bits == other._bits;
    }

    public override bool Equals(object? obj)
    {
        return obj is TerrainPieces other && Equals(other);
    }

    public override int GetHashCode()
    {
        return (int)_bits;
    }

    public static bool operator ==(TerrainPieces left, TerrainPieces right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(TerrainPieces left, TerrainPieces right)
    {
        return !left.Equals(right);
    }
}

/// <summary>A terrain's piece keys (<see cref="AssetCatalogue.ForTerrainPieces"/>), one shared
/// instance per terrain so a tile carries a reference, not twelve keys.</summary>
public sealed class TerrainPieceKeys
{
    private readonly AssetRef[] _quarters;
    private readonly AssetRef[] _beds = new AssetRef[AssetCatalogue.BedPieces];
    private readonly AssetRef[] _heroFaces = new AssetRef[AssetCatalogue.HeroWallPieces];
    private readonly AssetRef[] _heroLair;

    /// <param name="terrainName">The terrain's name.</param>
    /// <param name="heroLair">Whether the terrain is the Hero Lair (0x23), whose floor quarters
    /// are <see cref="AssetCatalogue.HeroLairPiece"/>.</param>
    /// <param name="manaVault">Whether the terrain is the Mana Vault (0x1F), which has a claimed floor.</param>
    internal TerrainPieceKeys(string terrainName, bool heroLair = false, bool manaVault = false)
    {
        ClaimedFloor = manaVault ? AssetCatalogue.TerrainPiece(terrainName, AssetCatalogue.TerrainClaimedFloor) : default;
        for (int k = 0; k < _beds.Length; k++)
        {
            _beds[k] = AssetCatalogue.TerrainBed(terrainName, k);
        }

        Side = AssetCatalogue.TerrainPiece(terrainName, AssetCatalogue.TerrainSide);
        Top = AssetCatalogue.TerrainPiece(terrainName, AssetCatalogue.TerrainTop);
        // Art 3, "TOP TAGGED": keyed because the install has it, drawn by nothing (its consumer is
        // unread; the tag look is a tint, tag-highlight.md).
        TopTagged = AssetCatalogue.TerrainPiece(terrainName, AssetCatalogue.TerrainTopTagged);
        Floor = AssetCatalogue.TerrainPiece(terrainName, AssetCatalogue.TerrainFloor);
        for (int k = 0; k < _heroFaces.Length; k++)
        {
            _heroFaces[k] = AssetCatalogue.HeroWallPiece(terrainName, AssetCatalogue.FirstHeroWallPiece + k);
        }

        _heroLair = new AssetRef[heroLair ? AssetCatalogue.HeroLairPieces : 0];
        for (int k = 0; k < _heroLair.Length; k++)
        {
            _heroLair[k] = AssetCatalogue.HeroLairPiece(terrainName, k);
        }

        _quarters = new AssetRef[AssetCatalogue.ClaimedSets * AssetCatalogue.ClaimedPieces];
        for (int set = 0; set < AssetCatalogue.ClaimedSets; set++)
        {
            for (int piece = 0; piece < AssetCatalogue.ClaimedPieces; piece++)
            {
                _quarters[(set * AssetCatalogue.ClaimedPieces) + piece] =
                    AssetCatalogue.TerrainQuarter(terrainName, set, piece);
            }
        }
    }

    public AssetRef Side { get; }
    public AssetRef Top { get; }
    public AssetRef TopTagged { get; }
    public AssetRef Floor { get; }
    public AssetRef ClaimedFloor { get; }

    public AssetRef Quarter(int set, int piece)
    {
        return _quarters[(set * AssetCatalogue.ClaimedPieces) + piece];
    }

    /// <summary>The Hero Lair's floor quarter <paramref name="piece"/> (0..4); empty for any other terrain.</summary>
    public AssetRef HeroLairQuarter(int piece)
    {
        return piece >= 0 && piece < _heroLair.Length ? _heroLair[piece] : default;
    }

    /// <summary>A hero-owned wall's face piece 4..8 (<see cref="TileView.Walls"/>); empty otherwise.</summary>
    public AssetRef HeroFace(int piece)
    {
        return piece >= AssetCatalogue.FirstHeroWallPiece && piece < AssetCatalogue.FirstHeroWallPiece + _heroFaces.Length
            ? _heroFaces[piece - AssetCatalogue.FirstHeroWallPiece] : default;
    }

    /// <summary>A water or lava terrain's bed piece 0..7.</summary>
    public AssetRef Bed(int k)
    {
        return _beds[k];
    }

    /// <summary>Every key the set can draw, for decoding ahead; not <see cref="TopTagged"/>, which
    /// nothing draws. Keys the install lacks are among them.</summary>
    public IEnumerable<AssetRef> All()
    {
        yield return Side;
        yield return Top;
        yield return Floor;
        if (!ClaimedFloor.IsEmpty)
        {
            yield return ClaimedFloor;
        }

        foreach (AssetRef quarter in _quarters)
        {
            yield return quarter;
        }

        foreach (AssetRef bed in _beds)
        {
            yield return bed;
        }

        foreach (AssetRef face in _heroFaces)
        {
            yield return face;
        }

        foreach (AssetRef quarter in _heroLair)
        {
            yield return quarter;
        }
    }
}
