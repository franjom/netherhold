// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System;
using System.Collections.Generic;
using DK2.Core;

namespace DK2.Presentation;

/// <summary>Prepared light cells and draw tables for one renderer view; an entry lives while
/// frames keep preparing it (<c>0x00576010</c>).</summary>
public sealed class ClassicWorldLightCache : IClassicLightCache
{
    private readonly int _width, _height;
    private readonly ClassicPointLight?[] _terrain, _torches;
    private readonly ClassicPointLight[]?[] _sourceBuffers, _dynamicBuffers;
    private readonly List<ObjectSource>?[] _objectsByTile;
    private readonly Dictionary<long, ObjectSource> _objects = new Dictionary<long, ObjectSource>();
    /// <summary>The sources of each kind (objects, effects, the Hand, entrances, creatures), so a kind's update scans only its own.</summary>
    private readonly List<ObjectSource>[] _entries = [new List<ObjectSource>(), new List<ObjectSource>(), new List<ObjectSource>(), new List<ObjectSource>(), new List<ObjectSource>()];

    /// <summary>A dynamic source: an object's light or an effect instance's. Both are engine lights
    /// in one list (<c>+0x33A</c>), so they share each tile's insertion order.</summary>
    private sealed class ObjectSource
    {
        public ObjectSource(long key, int tile, ClassicPointLight light)
        {
            Key = key;
            Tile = tile;
            Light = light;
        }

        public readonly long Key;
        public int Tile;
        public ClassicPointLight Light;
        public bool Seen;
    }

    private const int ObjectKind = 0, EffectKind = 1, HandKind = 2, PortalKind = 3, CreatureKind = 4;
    private readonly ClassicLightCacheCell[] _cells;
    private readonly bool[] _dirty, _prepared;
    /// <summary>Native entry flag 2: the cell's current build was made while its tile was listed (visible).</summary>
    private readonly bool[] _builtListed;
    /// <summary>The build stamps of the prepared cells outside the map, this frame's and the last one's. DK2's
    /// cache has no map bound (<c>0x005725D0</c>), so such an entry is made, stamped and freed like any other,
    /// and its stamp refreshes the tables beside the map's edge; it holds no source.</summary>
    private Dictionary<TilePos, ClassicLightFrame> _outside = new Dictionary<TilePos, ClassicLightFrame>(),
        _previousOutside = new Dictionary<TilePos, ClassicLightFrame>();
    private List<int> _preparedIndices = new List<int>(), _previousIndices = new List<int>();
    private readonly HashSet<TilePos> _visible = new HashSet<TilePos>();
    private readonly Dictionary<TilePos, ClassicLightTable> _tables = new Dictionary<TilePos, ClassicLightTable>();
    /// <summary>Freed tables, taken again for tiles coming into view, so a scrolling view allocates none.</summary>
    private readonly Stack<ClassicLightTable> _freeTables = new Stack<ClassicLightTable>();
    private readonly ClassicLightWindow _window = new ClassicLightWindow();
    private ClassicLightTable[] _visibleTables = [],
        _previousTables = [];
    private int _visibleCount, _previousCount;
    private bool _evictionPending;
    private ulong _sourceRevision, _gatheredRevision;
    private bool _canReuse;
    private ulong[] _tableRevisions = [];

    public ClassicWorldLightCache(int width, int height)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height));
        }

        _width = width; _height = height;
        int count = checked(width * height);
        _terrain = new ClassicPointLight?[count];
        _torches = new ClassicPointLight?[count];
        _sourceBuffers = new ClassicPointLight[count][];
        _dynamicBuffers = new ClassicPointLight[count][];
        _objectsByTile = new List<ObjectSource>[count];
        _cells = new ClassicLightCacheCell[count];
        _dirty = new bool[count];
        _prepared = new bool[count];
        _builtListed = new bool[count];
        Flicker = new ClassicTorchFlicker(width, height);
        Array.Fill(_dirty, true);
    }

    /// <summary>The factors on the torches' intensities; the tables hold the steady ones.</summary>
    public ClassicTorchFlicker Flicker { get; }

    /// <summary>One update of the torches in the last frame's cells, when due (<c>0x005723D0</c>). Run before
    /// <see cref="PrepareFrame"/>, whose rebuilt cells start again at full strength.</summary>
    public void AdvanceFlicker(EffectTime now)
    {
        if (!Flicker.Due(now))
        {
            return;
        }

        foreach (int index in _preparedIndices)
        {
            if (_torches[index] is ClassicPointLight torch && ClassicTorchFlicker.Flickers(torch))
            {
                Flicker.Step(index);
            }
        }
    }

    public ClassicLightFrame Frame { get; private set; }
    /// <summary>Whether the last preparation reused the same ordered visible light tables.</summary>
    public bool TablesUnchanged { get; private set; }
    public ReadOnlySpan<ClassicLightTable> VisibleTables
    {
        get
        {
            return _visibleTables.AsSpan(0, _visibleCount);
        }
    }

    public void SetTerrain(TilePos tile, ClassicPointLight? light)
    {
        SetSource(_terrain, tile, light);
    }

    public void SetTorch(TilePos tile, ClassicPointLight? light)
    {
        SetSource(_torches, tile, light);
    }

    public void UpdatePortalLights(IReadOnlyList<PortalLightView> lights)
    {
        List<ObjectSource> entries = _entries[PortalKind];
        foreach (ObjectSource source in entries)
        {
            source.Seen = false;
        }
        // Indexed: a foreach over the interface boxes its enumerator every frame.
        for (int i = 0; i < lights.Count; i++)
        {
            Place(PortalKind, lights[i].Id.Value, lights[i].Light, lights[i].Light);
        }

        RemoveUnseen(entries);
    }

    public void UpdateObjects(IReadOnlyList<ObjectView> objects, float fraction, bool cheapLighting = false)
    {
        List<ObjectSource> entries = _entries[ObjectKind];
        foreach (ObjectSource source in entries)
        {
            source.Seen = false;
        }

        for (int i = 0; i < objects.Count; i++)
        {
            ObjectView thing = objects[i];
            // The tile follows the current position; the drawn light, the interpolated one.
            if (ClassicPointLight.FromObject(thing, cheapLighting) is not ClassicPointLight current)
            {
                continue;
            }

            Place(ObjectKind, thing.Id, current, ClassicPointLight.FromObject(thing, cheapLighting, fraction)!.Value);
        }
        RemoveUnseen(entries);
    }

    /// <summary>The lights creatures carry this turn (<see cref="WorldView.CreatureLights"/>), at the drawn fraction.</summary>
    public void UpdateCreatures(IReadOnlyList<CreatureLightView> creatures, float fraction, bool cheapLighting = false)
    {
        List<ObjectSource> entries = _entries[CreatureKind];
        foreach (ObjectSource source in entries)
        {
            source.Seen = false;
        }

        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureLightView creature = creatures[i];
            if (ClassicPointLight.FromCreature(creature, cheapLighting) is not ClassicPointLight current)
            {
                continue;
            }

            Place(CreatureKind, creature.Id, current, ClassicPointLight.FromCreature(creature, cheapLighting, fraction)!.Value);
        }
        RemoveUnseen(entries);
    }

    /// <summary>The lights of the view's effect instances this update (<c>0x004347E0</c>).</summary>
    public void UpdateEffects(IReadOnlyList<EffectLightView> effects, bool cheapLighting = false)
    {
        List<ObjectSource> entries = _entries[EffectKind];
        foreach (ObjectSource source in entries)
        {
            source.Seen = false;
        }

        for (int i = 0; i < effects.Count; i++)
        {
            if (ClassicPointLight.FromEffect(effects[i], cheapLighting) is not ClassicPointLight light)
            {
                continue;
            }

            Place(EffectKind, effects[i].Id, light, light);
        }
        RemoveUnseen(entries);
    }

    /// <summary>The Hand's light this update (<see cref="ClassicPointLight.FromHand"/>); null takes it
    /// away. DK2 made it at startup, first in its light list; ours is placed after the objects.</summary>
    public void UpdateHand(ClassicPointLight? light)
    {
        List<ObjectSource> entries = _entries[HandKind];
        foreach (ObjectSource source in entries)
        {
            source.Seen = false;
        }

        if (light is ClassicPointLight hand)
        {
            Place(HandKind, 0, hand, hand);
        }

        RemoveUnseen(entries);
    }

    private void Place(int kind, int id, ClassicPointLight current, ClassicPointLight drawn)
    {
        var tile = new TilePos((int)Math.Floor(current.Position.X), (int)Math.Floor(-current.Position.Z));
        if (!Contains(tile))
        {
            return;
        }

        int index = tile.Y * _width + tile.X;
        // An object and an effect may share an id; the kind keeps their sources apart.
        long key = ((long)kind << 32) | (uint)id;
        if (!_objects.TryGetValue(key, out ObjectSource? source))
        {
            source = new ObjectSource(key, index, drawn);
            _objects.Add(key, source);
            _entries[kind].Add(source);
            (_objectsByTile[index] ??= new List<ObjectSource>()).Add(source);
            _sourceRevision++;
        }
        else if (source.Tile != index)
        {
            _objectsByTile[source.Tile]!.Remove(source);
            (_objectsByTile[index] ??= new List<ObjectSource>()).Add(source);
            source.Tile = index;
            _sourceRevision++;
        }
        if (!source.Light.Equals(drawn))
        {
            _sourceRevision++;
        }

        source.Light = drawn;
        source.Seen = true;
    }

    private void RemoveUnseen(List<ObjectSource> entries)
    {
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            ObjectSource source = entries[i];
            if (source.Seen)
            {
                continue;
            }

            _objectsByTile[source.Tile]!.Remove(source);
            _objects.Remove(source.Key);
            entries.RemoveAt(i);
            _sourceRevision++;
        }
    }

    public void PrepareFrame(ReadOnlySpan<TilePos> visible)
    {
        TablesUnchanged = false;
        if (_evictionPending)
        {
            EvictUntouched();
        }

        bool reuse = _canReuse && _sourceRevision == _gatheredRevision && visible.Length == _visibleCount;
        _canReuse = false;
        _visible.Clear();
        for (int i = 0; i < visible.Length; i++)
        {
            TilePos tile = visible[i];
            if (!_visible.Add(tile))
            {
                throw new ArgumentException("Visible enumeration contains a duplicate tile.", nameof(visible));
            }

            if (reuse && tile != _visibleTables[i].Tile)
            {
                reuse = false;
            }

            if (reuse && _visibleTables[i].Revision != _tableRevisions[i])
            {
                reuse = false;
            }
        }
        _window.Reset();
        Frame = new ClassicLightFrame(unchecked(Frame.Value + 1));
        (_preparedIndices, _previousIndices) = (_previousIndices, _preparedIndices);
        foreach (int index in _previousIndices)
        {
            _prepared[index] = false;
        }

        _preparedIndices.Clear();
        if (reuse)
        {
            // The exact same footprint was prepared; retain its cells and build stamps.
            foreach (int index in _previousIndices)
            {
                _prepared[index] = true;
                _preparedIndices.Add(index);
            }
            _previousCount = 0;
            _canReuse = TablesUnchanged = _evictionPending = true;
            return;
        }
        (_outside, _previousOutside) = (_previousOutside, _outside);
        _outside.Clear();
        foreach (TilePos tile in visible)
        {
            PrepareCell(tile);
            int left = _visible.Contains(new TilePos(tile.X - 1, tile.Y)) ? tile.X : tile.X - 3;
            int right = _visible.Contains(new TilePos(tile.X + 1, tile.Y)) ? tile.X : tile.X + 3;
            int top = _visible.Contains(new TilePos(tile.X, tile.Y - 1)) ? tile.Y : tile.Y - 3;
            int bottom = _visible.Contains(new TilePos(tile.X, tile.Y + 1)) ? tile.Y : tile.Y + 3;
            for (int y = top; y <= bottom; y++)
            {
                for (int x = left; x <= right; x++)
                {
                    PrepareCell(new TilePos(x, y));
                }
            }
        }
        (_visibleTables, _previousTables) = (_previousTables, _visibleTables);
        _previousCount = _visibleCount;
        if (_visibleTables.Length < visible.Length)
        {
            Array.Resize(ref _visibleTables, Math.Max(visible.Length, _visibleTables.Length * 2 + 16));
        }

        if (_tableRevisions.Length < visible.Length)
        {
            Array.Resize(ref _tableRevisions, _visibleTables.Length);
        }

        _visibleCount = visible.Length;
        bool rebuiltStatic = false;
        for (int index = 0; index < visible.Length; index++)
        {
            TilePos tile = visible[index];
            if (!_tables.TryGetValue(tile, out ClassicLightTable? table))
            {
                if (_freeTables.Count > 0)
                {
                    (table = _freeTables.Pop()).Reuse(tile);
                }
                else
                {
                    table = new ClassicLightTable(tile);
                }

                _tables.Add(tile, table);
            }
            _window.Gather(table, this, Frame);
            if (table.StaticFrame == Frame)
            {
                rebuiltStatic = true;
            }

            _visibleTables[index] = table;
            _tableRevisions[index] = table.Revision;
        }
        // A static rebuild can alter the rolling window's next-frame winners even with
        // identical inputs. Only a gather without any static rebuilds establishes reuse.
        _canReuse = !rebuiltStatic;
        _gatheredRevision = _sourceRevision;
        _evictionPending = true;
    }

    /// <summary>The end of the last prepared frame (<c>0x00576010</c>), run once its tables have been
    /// drawn: every cache entry that frame did not touch is freed, its cell and its table with it,
    /// so a tile that comes back into view is rebuilt and stamped afresh. Freeing a cell that held
    /// static sources first empties the static part of each surviving table within three tiles
    /// (count <c>+0xC4</c> zeroed, stamp kept).</summary>
    private void EvictUntouched()
    {
        _evictionPending = false;
        // An off-map target has a table but no cell; only its visibility keeps it.
        for (int i = 0; i < _previousCount; i++)
        {
            TilePos tile = _previousTables[i].Tile;
            _previousTables[i] = null!;
            if (!Contains(tile) && !_visible.Contains(tile))
            {
                Free(tile);
                _canReuse = false;
            }
        }
        foreach (int index in _previousIndices)
        {
            if (_prepared[index])
            {
                continue;
            }

            _canReuse = false;
            int x = index % _width, y = index / _width;
            if (!_cells[index].StaticSources.IsEmpty)
            {
                for (int ny = y - 3; ny <= y + 3; ny++)
                {
                    for (int nx = x - 3; nx <= x + 3; nx++)
                    {
                        if (_tables.TryGetValue(new TilePos(nx, ny), out ClassicLightTable? near))
                        {
                            near.DropStatic();
                        }
                    }
                }
            }

            Free(new TilePos(x, y));
            _cells[index] = default;
            _dirty[index] = true;
            _builtListed[index] = false;
        }
    }

    private void Free(TilePos tile)
    {
        if (_tables.Remove(tile, out ClassicLightTable? table))
        {
            _freeTables.Push(table);
        }
    }

    public ClassicLightCacheCell GetCell(TilePos tile)
    {
        return Contains(tile) ? _cells[tile.Y * _width + tile.X]
            : _outside.TryGetValue(tile, out ClassicLightFrame built) ? new ClassicLightCacheCell(default, default, built) : default;
    }

    public bool IsVisible(TilePos tile)
    {
        return _visible.Contains(tile);
    }

    /// <summary>The light table a visible tile was given by the last <see cref="PrepareFrame"/>; false
    /// for a tile not drawn this frame, whose table may be stale.</summary>
    public bool TryGetVisibleTable(TilePos tile, out ClassicLightTable table)
    {
        if (_visible.Contains(tile) && _tables.TryGetValue(tile, out ClassicLightTable? found))
        {
            table = found;
            return true;
        }
        table = null!;
        return false;
    }

    private void SetSource(ClassicPointLight?[] inputs, TilePos tile, ClassicPointLight? light)
    {
        if (!Contains(tile))
        {
            throw new ArgumentOutOfRangeException(nameof(tile));
        }

        int index = tile.Y * _width + tile.X;
        if (Nullable.Equals(inputs[index], light))
        {
            return;
        }

        inputs[index] = light;
        _sourceRevision++;
        InvalidateAround(tile);
    }

    /// <summary>Command 3 of the render sink (<c>0x00598800</c>, posted by the terrain setter and by the scanned
    /// bit's setter <c>0x00454C90</c>): the nine cells around a changed tile are dirty, so each is rebuilt and
    /// stamped at its next preparation. DK2 posts it for every tile change; here a changed light stands for one.
    /// The rectangle is not clipped to the map (<c>0x00571E60</c>), so a cell outside it loses its stamp too.</summary>
    private void InvalidateAround(TilePos tile)
    {
        for (int y = tile.Y - 1; y <= tile.Y + 1; y++)
        {
            for (int x = tile.X - 1; x <= tile.X + 1; x++)
            {
                var cell = new TilePos(x, y);
                if (Contains(cell))
                {
                    _dirty[y * _width + x] = true;
                }
                else
                {
                    _outside.Remove(cell);
                }
            }
        }
    }

    private bool Contains(TilePos tile)
    {
        return (uint)tile.X < (uint)_width && (uint)tile.Y < (uint)_height;
    }

    /// <summary>One cell's preparation. A dirty cell is rebuilt and stamped (its build no longer a listed one),
    /// and so is a cell of a listed (visible) tile whose build was made beside the view: <c>0x005722A0</c>
    /// builds a listed entry lacking flag 2 again, where <c>0x005723D0</c> builds an adjoining one only without flag
    /// 4. That stamp is what refreshes a kept table whose tile comes back into view.</summary>
    private void PrepareCell(TilePos tile)
    {
        if (!Contains(tile))
        {
            if (!_outside.ContainsKey(tile))
            {
                _outside.Add(tile, _previousOutside.TryGetValue(tile, out ClassicLightFrame built) ? built : Frame);
            }

            return;
        }

        int index = tile.Y * _width + tile.X;
        if (_prepared[index])
        {
            return;
        }

        _prepared[index] = true;
        _preparedIndices.Add(index);
        ClassicLightCacheCell cell = _cells[index];
        bool listed = _visible.Contains(tile);
        if (_dirty[index] || (listed && !_builtListed[index]))
        {
            int count = (_terrain[index].HasValue ? 1 : 0) + (_torches[index].HasValue ? 1 : 0);
            ClassicPointLight[]? buffer = _sourceBuffers[index];
            if (count > 0)
            {
                buffer ??= _sourceBuffers[index] = new ClassicPointLight[2];
                int slot = 0;
                if (_terrain[index] is ClassicPointLight terrain)
                {
                    buffer[slot++] = terrain;
                }

                if (_torches[index] is ClassicPointLight torch)
                {
                    buffer[slot] = torch;
                }
            }
            cell = new ClassicLightCacheCell(buffer is null ? default : buffer.AsMemory(0, count), default, Frame);
            _dirty[index] = false;
            _builtListed[index] = listed;
            Flicker.Restart(index);
        }
        int dynamicCount = _objectsByTile[index]?.Count ?? 0;
        ClassicPointLight[]? dynamicBuffer = _dynamicBuffers[index];
        if (dynamicCount > 0)
        {
            if (dynamicBuffer is null || dynamicBuffer.Length < dynamicCount)
            {
                dynamicBuffer = _dynamicBuffers[index] = new ClassicPointLight[dynamicCount];
            }

            for (int i = 0; i < dynamicCount; i++)
            {
                dynamicBuffer[i] = _objectsByTile[index]![i].Light;
            }
        }
        _cells[index] = cell with { DynamicSources = dynamicBuffer is null ? default : dynamicBuffer.AsMemory(0, dynamicCount) };
    }

    public void Clear()
    {
        _window.Reset();
        _objects.Clear();
        foreach (List<ObjectSource> entries in _entries)
        {
            entries.Clear();
        }

        foreach (List<ObjectSource>? sources in _objectsByTile)
        {
            sources?.Clear();
        }

        Array.Clear(_terrain, 0, _terrain.Length);
        Array.Clear(_torches, 0, _torches.Length);
        Array.Clear(_cells, 0, _cells.Length);
        Array.Clear(_prepared, 0, _prepared.Length);
        Array.Clear(_builtListed, 0, _builtListed.Length);
        Array.Clear(_visibleTables, 0, _visibleTables.Length);
        Array.Clear(_previousTables, 0, _previousTables.Length);
        Array.Fill(_dirty, true);
        Flicker.Reset();
        foreach (ClassicLightTable table in _tables.Values)
        {
            _freeTables.Push(table);
        }

        _preparedIndices.Clear(); _previousIndices.Clear(); _visible.Clear(); _tables.Clear();
        _outside.Clear(); _previousOutside.Clear();
        _visibleCount = _previousCount = 0;
        _evictionPending = false;
        _canReuse = TablesUnchanged = false;
        _sourceRevision = _gatheredRevision = 0;
        Frame = default;
    }
}
