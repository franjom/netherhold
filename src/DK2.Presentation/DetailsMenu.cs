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

    /// <summary>Review Objective is open, which hides the box, a message's or a query's, until it closes
    /// (<c>0x004288C0</c>).</summary>
    public bool ObjectiveOpen { get; set; }

    /// <summary>The text of a queried creature that is gone, which the box still holds: only a new scroll position draws the
    /// message again (<c>0x00424364</c>), and that is a click on a tab (<c>0x00423F50</c>). Null when the message's text shows.</summary>
    public string? LeftText { get; private set; }

    /// <summary>The box shows and is the message's, with its buttons.</summary>
    public bool ShowsMessage
    {
        get
        {
            return _shown && !_query && !ObjectiveOpen;
        }
    }

    public bool ShowsQuery
    {
        get
        {
            return _shown && _query && !ObjectiveOpen;
        }
    }

    /// <summary>A left click on a tab (<c>0x00424056</c>): the box shows, but a running query keeps it.</summary>
    public void ShowMessage()
    {
        _shown = true;
        if (!_query)
        {
            LeftText = null;
        }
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
        LeftText = null;
    }

    /// <summary>Query is cancelled (<c>0x0040958C</c>): the box hides whatever it shows.</summary>
    public void CancelQuery()
    {
        _shown = _query = false;
    }

    /// <summary>The queried creature is gone (<c>0x004245B7</c>): only the mode ends, so the box gets the
    /// message's buttons and keeps <paramref name="text"/>, the last the query drew (null: it drew none).</summary>
    public void QueriedCreatureGone(string? text)
    {
        _query = false;
        LeftText = text;
    }
}
