// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation;

/// <summary>Menu 40, the one text box that shows either an opened message or the queried creature: whether it shows
/// (its <c>+0x48</c>) and whether it is in Query mode (interface <c>+0x4B1D</c>). The message it last took a copy of is
/// <see cref="MessageTabsView"/>'s, the creature <see cref="CreatureQueryView"/>'s.</summary>
public sealed class DetailsMenu
{
    private bool _shown, _query;

    /// <summary>The box shows and is the message's. With no message ever opened it is empty (<c>0x004C53B0</c>).</summary>
    public bool ShowsMessage
    {
        get
        {
            return _shown && !_query;
        }
    }

    public bool ShowsQuery
    {
        get
        {
            return _shown && _query;
        }
    }

    /// <summary>A left click on a tab (<c>0x00424056</c>): the box shows, but a running query keeps it.</summary>
    public void ShowMessage()
    {
        _shown = true;
    }

    /// <summary>The message's exit or tick, or a right click on its tab (<c>0x004242D4</c>), which hides a query too.</summary>
    public void Hide()
    {
        _shown = false;
    }

    /// <summary>A creature is queried (<c>0x00408CFD</c>, <c>0x00426EF0</c>): the box is the query's.</summary>
    public void ShowQuery()
    {
        _shown = _query = true;
    }

    /// <summary>Query is cancelled (<c>0x0040958C</c>): the box hides whatever it shows.</summary>
    public void CancelQuery()
    {
        _shown = _query = false;
    }

    /// <summary>The queried creature is gone (<c>0x004245B7</c>): only the mode ends, so the box shows the last opened
    /// message again, even one that was closed.</summary>
    public void QueriedCreatureGone()
    {
        _query = false;
    }
}
