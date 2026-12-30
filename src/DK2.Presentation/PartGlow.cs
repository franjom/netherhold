// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation;

/// <summary>The fading light of a front-end bar's three parts (<c>0x00551BA0</c> and <c>0x00550D90</c>): the part under the pointer restarts
/// its counter at 8, and every counter falls by one a drawn frame.</summary>
internal sealed class PartGlow
{
    private const sbyte Start = 8;
    private readonly sbyte[] _counters = [-1, -1, -1];

    /// <summary>One drawn frame with <paramref name="lit"/> under the pointer, or -1.</summary>
    public void Advance(int lit)
    {
        if (lit >= 0)
        {
            _counters[lit] = Start;
        }

        for (int i = 0; i < _counters.Length; i++)
        {
            _counters[i] = (sbyte)Math.Max(-1, _counters[i] - 1);
        }
    }

    /// <summary>The glow frame drawn under a part: none (-1), or 0-3 for a quarter to full; a counter of 5 or more draws the full glow.</summary>
    public int Frame(int part)
    {
        sbyte counter = _counters[part];
        return counter <= 0 ? -1 : counter < 5 ? counter - 1 : 3;
    }
}
