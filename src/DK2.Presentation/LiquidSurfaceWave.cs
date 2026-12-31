// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;

namespace DK2.Presentation;

/// <summary>One liquid's surface in the classic look (room-floors-and-liquids.md section 6): each tile of that liquid a
/// 3x3 vertex grid in the renderers' frame, waved as DK2's sine mode waves it. The buffers are the surface's own and
/// are refilled in place, so a wave allocates nothing; <see cref="VertexCount"/> and <see cref="IndexCount"/> of them
/// are in use.</summary>
/// <remarks>Water rests at 0.9, lava at 0.85 (<c>0x005A2570</c>, <c>0x005A2BE0</c>), moved by a sine along the row plus
/// one along the column: water rises by it, lava sinks. Chosen or not built: Sine Wave on, one texture repeat a tile, DK2's frame counter at 30 a second, normals
/// from the faces (DK2's are analytic), no lattice bend, and no fog gate of its own (<c>0x0043D187</c>).</remarks>
public sealed class LiquidSurfaceWave
{
    public const float WaterRest = 0.9f, WaterAmplitude = 0.03f;
    public const float LavaRest = 0.85f, LavaAmplitude = 0.04f;
    public const float FramesPerSecond = 30f;
    public const int VerticesPerTile = 9, IndicesPerTile = 24;
    public const string LavaTexture = "Lava0SOLID";
    public const int WaterTextureFrames = 32;

    /// <summary>The translucent water's alpha: 0.7 packed as <c>0x0058A970</c> does, floor(255 x 0.7) = 178.</summary>
    public const float TranslucentWaterAlpha = 178f / 255f;

    private readonly int _width;
    private int[] _tiles = new int[16];
    private Vector3[] _positions = new Vector3[16 * VerticesPerTile], _normals = new Vector3[16 * VerticesPerTile];
    private Vector2[] _uvs = new Vector2[16 * VerticesPerTile], _lightAnchors = new Vector2[16 * VerticesPerTile];
    private LiquidGridPoint[] _points = new LiquidGridPoint[16 * VerticesPerTile];
    private int[] _triangles = new int[16 * IndicesPerTile];

    public LiquidSurfaceWave(LiquidSurface kind, int width)
    {
        if (kind == LiquidSurface.None)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        Kind = kind;
        _width = width;
    }

    public LiquidSurface Kind { get; }

    /// <summary>The engine texture a surface draws with (<c>0x0043D23E</c>-<c>0x0043D277</c>): water's art 2 while
    /// Translucent Water is on, else its opaque SOLID copy; lava's SOLID copy always.</summary>
    public static string TextureName(LiquidSurface kind, bool translucentWater, int frame)
    {
        return kind != LiquidSurface.Water ? LavaTexture
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{(translucentWater ? "Water" : "WaterSOLID")}{frame}");
    }

    /// <summary>The water's texture frame, all 32 every 4 seconds of real time: the phase (ms / 4 mod 1000) / 1000
    /// (<c>0x005988B6</c>-<c>0x005988DB</c>) through the material's frame pick (<c>0x00587E86</c>).</summary>
    public static int WaterTextureFrame(long milliseconds)
    {
        return DungeonHeartVisual.TextureIndex((float)(milliseconds / 4 % 1000 * 0.001), WaterTextureFrames);
    }

    public int TileCount { get; private set; }
    public int VertexCount
    {
        get
        {
            return TileCount * VerticesPerTile;
        }
    }

    public int IndexCount
    {
        get
        {
            return TileCount * IndicesPerTile;
        }
    }

    /// <summary>Bumped by every <see cref="SetTiles"/>: the tiles, the UVs, the light anchors and the triangles are
    /// new, where a <see cref="Wave"/> rewrites only positions and normals.</summary>
    public int Version { get; private set; }

    public Vector3[] Positions
    {
        get
        {
            return _positions;
        }
    }

    public Vector3[] Normals
    {
        get
        {
            return _normals;
        }
    }

    /// <summary>Half a texture a vertex step; V falls to the south, as the terrain pieces' V.</summary>
    public Vector2[] Uvs
    {
        get
        {
            return _uvs;
        }
    }

    /// <summary>The light table each vertex reads: its tile's index and 1, the terrain kind.</summary>
    public Vector2[] LightAnchors
    {
        get
        {
            return _lightAnchors;
        }
    }

    /// <summary>Clockwise from above, two triangles a quad: north-west, north-east, south-east; then south-west.</summary>
    public int[] Triangles
    {
        get
        {
            return _triangles;
        }
    }

    /// <summary>The tile index of each surface tile, in index order.</summary>
    public ReadOnlySpan<int> Tiles
    {
        get
        {
            return new ReadOnlySpan<int>(_tiles, 0, TileCount);
        }
    }

    /// <summary>DK2's frame counter at <paramref name="seconds"/>.</summary>
    public static int Frame(float seconds)
    {
        return (int)(seconds * FramesPerSecond);
    }

    /// <summary>The longest sine table (lava's): the size a shader's copy of <see cref="Sines"/> needs.</summary>
    public const int MaximumSines = 128;

    private static readonly float[] WaterSines = BuildSines(LiquidSurface.Water);
    private static readonly float[] LavaSines = BuildSines(LiquidSurface.Lava);

    /// <summary>Each axis phase as a whole step of its liquid's sine table, the table's index being
    /// (tile*<see cref="PhaseTileStep"/> + vertex*<see cref="PhaseVertexStep"/> + frame) &amp; <see cref="PhaseMask"/>:
    /// water's ((tile*0x10000 + vertex*0x8000 + 4096*frame) &amp; 0x1FFFF) is 4096 times its index, as every term is a
    /// multiple of 4096 (and the wrap of an overflowing product keeps its low 17 bits); lava's is DK2's own mask.</summary>
    public static int PhaseTileStep(LiquidSurface kind)
    {
        return kind == LiquidSurface.Water ? 16 : -64;
    }

    /// <inheritdoc cref="PhaseTileStep"/>
    public static int PhaseVertexStep(LiquidSurface kind)
    {
        return kind == LiquidSurface.Water ? 8 : 32;
    }

    /// <inheritdoc cref="PhaseTileStep"/>
    public static int PhaseMask(LiquidSurface kind)
    {
        return kind == LiquidSurface.Water ? 31 : 127;
    }

    /// <summary>The index into <see cref="Sines"/> of one axis at vertex step <paramref name="vertex"/> (0 to 2) of tile
    /// coordinate <paramref name="tile"/> at <paramref name="frame"/>: integer steps only, as a shader evaluates them.</summary>
    public static int PhaseIndex(LiquidSurface kind, int tile, int vertex, int frame)
    {
        return ((tile * PhaseTileStep(kind)) + (vertex * PhaseVertexStep(kind)) + frame) & PhaseMask(kind);
    }

    /// <summary>The liquid's sine table: entry n is the sine DK2's masked phase n (times 4096 for water) gives,
    /// evaluated once as <see cref="Phase"/> always did, so a shader reading it gets the same floats.</summary>
    public static ReadOnlySpan<float> Sines(LiquidSurface kind)
    {
        return kind == LiquidSurface.Water ? WaterSines : LavaSines;
    }

    private static float[] BuildSines(LiquidSurface kind)
    {
        float[] sines = new float[PhaseMask(kind) + 1];
        for (int n = 0; n < sines.Length; n++)
        {
            sines[n] = kind == LiquidSurface.Water
                ? (float)Math.Sin((n * 4096) * (float)Math.PI / 65536f)
                : (float)Math.Sin(n * (float)Math.PI / 64f);
        }

        return sines;
    }

    /// <summary>The sine of one axis at vertex step <paramref name="vertex"/> (0 to 2) of tile coordinate
    /// <paramref name="tile"/>: water's ((tile*0x10000 + vertex*0x8000 + 4096*frame) &amp; 0x1FFFF)*pi/65536, lava's
    /// ((vertex*32 - tile*64 + frame) &amp; 127)*pi/64; two tiles a period.</summary>
    public static float Phase(LiquidSurface kind, int tile, int vertex, int frame)
    {
        return Sines(kind)[PhaseIndex(kind, tile, vertex, frame)];
    }

    /// <summary>The surface's height above the floor at a vertex whose row and column phases are given: DK2's z (up is
    /// -z) is -0.9 - 0.03*s for water and -0.85 + 0.04*s for lava.</summary>
    public static float Height(LiquidSurface kind, float row, float column)
    {
        return kind == LiquidSurface.Water
            ? WaterRest + (WaterAmplitude * (row + column))
            : LavaRest - (LavaAmplitude * (row + column));
    }

    /// <summary>The rest height of <see cref="Height"/>.</summary>
    public static float Rest(LiquidSurface kind)
    {
        return kind == LiquidSurface.Water ? WaterRest : LavaRest;
    }

    /// <summary>The amplitude of <see cref="Height"/> with its sign: rest + amplitude*(row + column) is
    /// <see cref="Height"/> to the bit, as a negated product is exact.</summary>
    public static float SignedAmplitude(LiquidSurface kind)
    {
        return kind == LiquidSurface.Water ? WaterAmplitude : -LavaAmplitude;
    }

    /// <summary>One vertex of the wave on its own, as a vertex shader computes it from its grid point and the frame alone:
    /// its tile's nine heights, then the unit normals of the triangles of <see cref="Triangles"/> that share it, summed in
    /// that order and normalised. Equal to the vertex's <see cref="Positions"/> and <see cref="Normals"/> after
    /// <see cref="Wave"/>, to the bit.</summary>
    public static (Vector3 Position, Vector3 Normal) Vertex(LiquidSurface kind, LiquidGridPoint point, int frame)
    {
        Span<Vector3> grid = stackalloc Vector3[VerticesPerTile];
        int x = point.Tile.X, y = point.Tile.Y;
        for (int j = 0; j < 3; j++)
        {
            float row = Phase(kind, y, j, frame);
            for (int i = 0; i < 3; i++)
            {
                grid[(j * 3) + i] = RenderWorld.Ground(x + (i * 0.5f), y + (j * 0.5f), Height(kind, row, Phase(kind, x, i, frame)));
            }
        }
        int v = (point.Row * 3) + point.Column;
        Vector3 sum = Vector3.Zero;
        for (int qj = 0; qj < 2; qj++)
        {
            for (int qi = 0; qi < 2; qi++)
            {
                int a = (qj * 3) + qi, b = a + 1, c = a + 3, d = a + 4;
                if (v == a || v == b || v == d)
                {
                    sum += Vector3.Normalize(Vector3.Cross(grid[b] - grid[a], grid[d] - grid[a]));
                }

                if (v == a || v == d || v == c)
                {
                    sum += Vector3.Normalize(Vector3.Cross(grid[d] - grid[a], grid[c] - grid[a]));
                }
            }
        }

        return (grid[v], Vector3.Normalize(sum));
    }

    /// <summary>Each vertex's grid point (its tile and its half-tile steps east and south), in vertex order: what a
    /// shader needs to wave it (<see cref="Vertex"/>).</summary>
    public LiquidGridPoint[] Points
    {
        get
        {
            return _points;
        }
    }

    /// <summary>Takes every tile of <paramref name="kinds"/> (a surface kind per tile index) that is this liquid, lays
    /// their grids out and waves them at frame 0.</summary>
    public void SetTiles(ReadOnlySpan<LiquidSurface> kinds)
    {
        int count = 0;
        for (int i = 0; i < kinds.Length; i++)
        {
            if (kinds[i] == Kind)
            {
                count++;
            }
        }

        if (_tiles.Length < count)
        {
            int size = Math.Max(count, _tiles.Length * 2);
            _tiles = new int[size];
            _positions = new Vector3[size * VerticesPerTile];
            _normals = new Vector3[size * VerticesPerTile];
            _uvs = new Vector2[size * VerticesPerTile];
            _lightAnchors = new Vector2[size * VerticesPerTile];
            _points = new LiquidGridPoint[size * VerticesPerTile];
            _triangles = new int[size * IndicesPerTile];
        }
        TileCount = 0;
        for (int i = 0; i < kinds.Length; i++)
        {
            if (kinds[i] == Kind)
            {
                _tiles[TileCount++] = i;
            }
        }

        for (int k = 0; k < TileCount; k++)
        {
            var tile = new TilePos(_tiles[k] % _width, _tiles[k] / _width);
            for (int j = 0; j < 3; j++)
            {
                for (int i = 0; i < 3; i++)
                {
                    int vertex = (k * VerticesPerTile) + (j * 3) + i;
                    _uvs[vertex] = new Vector2(i * 0.5f, 1f - (j * 0.5f));
                    _lightAnchors[vertex] = new Vector2(_tiles[k], 1);
                    _points[vertex] = new LiquidGridPoint(tile, i, j);
                }
            }

            int n = k * IndicesPerTile;
            for (int j = 0; j < 2; j++)
            {
                for (int i = 0; i < 2; i++)
                {
                    int a = (k * VerticesPerTile) + (j * 3) + i, b = a + 1, c = a + 3, d = a + 4;
                    _triangles[n++] = a; _triangles[n++] = b; _triangles[n++] = d;
                    _triangles[n++] = a; _triangles[n++] = d; _triangles[n++] = c;
                }
            }
        }
        Version++;
        Wave(0);
    }

    /// <summary>Moves every vertex to its height at DK2 frame <paramref name="frame"/> and sets each normal to the
    /// normalised sum of the unit normals of the triangles that share it.</summary>
    public void Wave(int frame)
    {
        for (int k = 0; k < TileCount; k++)
        {
            int x = _tiles[k] % _width, y = _tiles[k] / _width, first = k * VerticesPerTile;
            for (int j = 0; j < 3; j++)
            {
                float row = Phase(Kind, y, j, frame);
                for (int i = 0; i < 3; i++)
                {
                    _positions[first + (j * 3) + i] = RenderWorld.Ground(x + (i * 0.5f), y + (j * 0.5f),
                        Height(Kind, row, Phase(Kind, x, i, frame)));
                }
            }
            for (int v = 0; v < VerticesPerTile; v++)
            {
                _normals[first + v] = Vector3.Zero;
            }

            for (int t = k * IndicesPerTile; t < (k + 1) * IndicesPerTile; t += 3)
            {
                int a = _triangles[t], b = _triangles[t + 1], c = _triangles[t + 2];
                var face = Vector3.Normalize(Vector3.Cross(_positions[b] - _positions[a], _positions[c] - _positions[a]));
                _normals[a] += face;
                _normals[b] += face;
                _normals[c] += face;
            }
            for (int v = 0; v < VerticesPerTile; v++)
            {
                _normals[first + v] = Vector3.Normalize(_normals[first + v]);
            }
        }
    }
}

/// <summary>The water and lava surfaces of a map, from the pushed tiles' <see cref="TileView.Surface"/>: a layer whose
/// tiles changed is laid out again at the next <see cref="Animate"/>, and both are waved.</summary>
public sealed class LiquidSurfaceField
{
    private readonly LiquidSurface[] _kinds;
    private bool _dirty;

    public LiquidSurfaceField(int width, int height)
    {
        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        Water = new LiquidSurfaceWave(LiquidSurface.Water, width);
        Lava = new LiquidSurfaceWave(LiquidSurface.Lava, width);
        _kinds = new LiquidSurface[width * height];
    }

    public LiquidSurfaceWave Water { get; }
    public LiquidSurfaceWave Lava { get; }

    public void Set(int tileIndex, in TileView tile)
    {
        if (_kinds[tileIndex] == tile.Surface)
        {
            return;
        }

        _kinds[tileIndex] = tile.Surface;
        _dirty = true;
    }

    /// <summary>Lays both layers out again if a tile changed, then waves them at DK2's frame for
    /// <paramref name="seconds"/>.</summary>
    public void Animate(float seconds)
    {
        Refresh();
        int frame = LiquidSurfaceWave.Frame(seconds);
        Water.Wave(frame);
        Lava.Wave(frame);
    }

    /// <summary>Lays both layers out again if a tile changed, without waving them: for an adapter that waves the
    /// surface in a shader from <see cref="LiquidSurfaceWave.Points"/>.</summary>
    public void Refresh()
    {
        if (!_dirty)
        {
            return;
        }

        Water.SetTiles(_kinds);
        Lava.SetTiles(_kinds);
        _dirty = false;
    }

    public void Clear()
    {
        Array.Clear(_kinds, 0, _kinds.Length);
        Water.SetTiles(_kinds);
        Lava.SetTiles(_kinds);
        _dirty = false;
    }
}

/// <summary>A liquid vertex's place in its tile's 3x3 grid: <see cref="Column"/> half-tile steps east and
/// <see cref="Row"/> south of the tile's corner (0 to 2 each).</summary>
public readonly record struct LiquidGridPoint(TilePos Tile, int Column, int Row);
