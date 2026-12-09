// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The pace of per-draw mesh-point effects. Render_MeshEffectPoints (0x005A3AA0) runs after each draw of a thing's
/// mesh and asks its effects on every draw. Per-draw work is paced by the 50 ms presentation quantum, as the wall flames
/// are (ADR-0494): at most one per draw and one per quantum of the wall clock, since retail DK2's frame rate is open
/// (Q604). One pace per drawn thing, keyed by <typeparamref name="TKey"/>.</summary>
public class EffectQuantumGate<TKey> where TKey : notnull
{
    public const int QuantumMilliseconds = 50;

    private readonly Dictionary<TKey, long> _quanta = new Dictionary<TKey, long>();

    /// <summary>Whether this draw of <paramref name="thing"/> gives off its effects: true the first time and in each later
    /// quantum.</summary>
    public bool TryPass(TKey thing, EffectTime now)
    {
        long quantum = now.Milliseconds / QuantumMilliseconds;
        if (_quanta.TryGetValue(thing, out long last) && quantum <= last)
        {
            return false;
        }

        _quanta[thing] = quantum;
        return true;
    }

    public void Forget(TKey thing)
    {
        _quanta.Remove(thing);
    }

    /// <summary>Every thing's pace dropped.</summary>
    public void Clear()
    {
        _quanta.Clear();
    }
}

/// <summary>The gem carrier's sparkle pace: a gem carrier gives off effect 257 at its point 10001 every draw
/// (<see cref="CreatureView.GemDustSparkle"/>), paced per creature by <see cref="EffectQuantumGate{TKey}"/>.</summary>
public sealed class GemSparkleGate : EffectQuantumGate<CreatureId>
{
}
