// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Presentation;

public enum FrontEndReturnEvent : byte { None, FinishedLevel, ReturnToMenu, Failure }

/// <summary>A real session return, distinct from opening or navigating a front-end page.</summary>
public readonly struct FrontEndReturnContext
{
    public FrontEndReturnContext(GameSessionMode mode, FrontEndPage page, FrontEndReturnEvent @event)
    {
        Mode = mode;
        Page = page;
        Event = @event;
    }

    public GameSessionMode Mode { get; }
    public FrontEndPage Page { get; }
    public FrontEndReturnEvent Event { get; }
}
