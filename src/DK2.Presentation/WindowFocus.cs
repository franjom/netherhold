// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>Whether the game runs while its window has no focus. DK2's session loop returns before any turn, sound sweep
/// or drawing (<c>0x00526654</c>-<c>0x00526666</c>) unless the turn driver is the network one, and a window callback pauses
/// every sound whatever the mode (<c>0x005108F0</c>). A window that never had the focus counts as focused.</summary>
public sealed class WindowFocus
{
    private readonly bool _unattended;
    private bool _lost;

    /// <param name="unattended">A check, a capture or a watched run, which another window must not stop: a remake choice.</param>
    public WindowFocus(bool unattended)
    {
        _unattended = unattended;
    }

    public bool PausesSound
    {
        get
        {
            return _lost && !_unattended;
        }
    }

    public void Changed(bool focused)
    {
        _lost = !focused;
    }

    public bool StopsGame(GameMode mode)
    {
        return PausesSound && mode != GameMode.Multiplayer;
    }
}
