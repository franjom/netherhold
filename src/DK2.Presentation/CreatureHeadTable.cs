// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Concurrent;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>Each drawn creature's head (KMF point 5000), held gem (point 8000) and melee strike point (point 0) in native
/// units, null while its clip has none. The scene writes them after each draw and the effects read them as a request is made or an update runs. The Godot adapter ticks
/// and draws on the main thread (InGameHud); the table is concurrent for a host that ticks on a worker (ADR-0458). A tracked creature's points are rewritten in its own slot, so a draw allocates nothing.</summary>
public sealed class CreatureHeadTable
{
    private readonly ConcurrentDictionary<CreatureId, Slot> _heads = new ConcurrentDictionary<CreatureId, Slot>();

    /// <summary>A creature the scene now draws, with no head yet; one already tracked keeps its head.</summary>
    public void Add(CreatureId creature)
    {
        _heads.GetOrAdd(creature, static _ => new Slot(null));
    }

    public void Set(CreatureId creature, FpPosition3? head, FpPosition3? heldGem = null, FpPosition3? strike = null)
    {
        if (_heads.TryGetValue(creature, out Slot? slot))
        {
            slot.Write(head, heldGem, strike);
        }
        else
        {
            _heads[creature] = new Slot(head, heldGem, strike);
        }
    }

    public void Remove(CreatureId creature)
    {
        _heads.TryRemove(creature, out _);
    }

    public void Clear()
    {
        _heads.Clear();
    }

    /// <summary>An effect's tie to a creature (0x00434E80) or a one-shot placement (<see cref="EffectPlacement"/>): gone with its
    /// object, else its head, held gem or strike point as last drawn, or not found for a clip without that point or another point.</summary>
    public EffectAttachment Attachment(CreatureId creature, uint point)
    {
        if (!_heads.TryGetValue(creature, out Slot? slot))
        {
            return EffectAttachment.Gone;
        }

        (FpPosition3? head, FpPosition3? heldGem, FpPosition3? strike) = slot.Read();
        FpPosition3? found = point switch
        {
            KmfControlPoint.Head => head,
            KmfControlPoint.HeldGem => heldGem,
            KmfControlPoint.Strike => strike,
            _ => null,
        };
        return found.HasValue ? EffectAttachment.At(found.Value) : EffectAttachment.NotFound;
    }

    /// <summary>One creature's points, read and written whole under a lock on the slot (private, so no one else takes it).</summary>
    private sealed class Slot
    {
        public Slot(FpPosition3? head, FpPosition3? heldGem = null, FpPosition3? strike = null)
        {
            _head = head;
            _heldGem = heldGem;
            _strike = strike;
        }

        private FpPosition3? _head;
        private FpPosition3? _heldGem;
        private FpPosition3? _strike;

        public (FpPosition3? Head, FpPosition3? HeldGem, FpPosition3? Strike) Read()
        {
            lock (this)
            {
                return (_head, _heldGem, _strike);
            }
        }

        public void Write(FpPosition3? head, FpPosition3? heldGem, FpPosition3? strike)
        {
            lock (this)
            {
                _head = head;
                _heldGem = heldGem;
                _strike = strike;
            }
        }
    }
}
