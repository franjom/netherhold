// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Concurrent;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>Each drawn creature's head (KMF point 5000) and held gem (point 8000) in native units, null while its clip
/// has none. The scene writes them after each draw; the effects read them on the runner's worker thread (ADR-0458), so
/// it is concurrent. A tracked creature's points are rewritten in its own slot, so a draw allocates nothing.</summary>
public sealed class CreatureHeadTable
{
    private readonly ConcurrentDictionary<CreatureId, Slot> _heads = new ConcurrentDictionary<CreatureId, Slot>();

    /// <summary>A creature the scene now draws, with no head yet; one already tracked keeps its head.</summary>
    public void Add(CreatureId creature)
    {
        _heads.GetOrAdd(creature, static _ => new Slot(null));
    }

    public void Set(CreatureId creature, FpPosition3? head, FpPosition3? heldGem = null)
    {
        if (_heads.TryGetValue(creature, out Slot? slot))
        {
            slot.Write(head, heldGem);
        }
        else
        {
            _heads[creature] = new Slot(head, heldGem);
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

    /// <summary>An effect's tie to a creature (0x00434E80): gone with its object, else its head or held gem as last
    /// drawn, or not found for a clip without that point or another point.</summary>
    public EffectAttachment Attachment(CreatureId creature, uint point)
    {
        if (!_heads.TryGetValue(creature, out Slot? slot))
        {
            return EffectAttachment.Gone;
        }

        (FpPosition3? head, FpPosition3? heldGem) = slot.Read();
        FpPosition3? found = point switch
        {
            KmfControlPoint.Head => head,
            KmfControlPoint.HeldGem => heldGem,
            _ => null,
        };
        return found.HasValue ? EffectAttachment.At(found.Value) : EffectAttachment.NotFound;
    }

    /// <summary>One creature's head, read and written whole under a lock on the slot (private, so no one else takes it).</summary>
    private sealed class Slot
    {
        public Slot(FpPosition3? head, FpPosition3? heldGem = null)
        {
            _head = head;
            _heldGem = heldGem;
        }

        private FpPosition3? _head;
        private FpPosition3? _heldGem;

        public (FpPosition3? Head, FpPosition3? HeldGem) Read()
        {
            lock (this)
            {
                return (_head, _heldGem);
            }
        }

        public void Write(FpPosition3? head, FpPosition3? heldGem)
        {
            lock (this)
            {
                _head = head;
                _heldGem = heldGem;
            }
        }
    }
}
