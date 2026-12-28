// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Runtime.CompilerServices;

namespace DK2.Simulation;

/// <summary>Builds the <c>$"..."</c> text of a <see cref="SimEvent.Detail"/> only when the context's sink
/// reads it (<see cref="ISimulationEventSink.ReadsDetail"/>); otherwise the text is empty and nothing is formatted.</summary>
/// <remarks>The compiler creates this for an interpolated string passed to
/// <see cref="SimulationContext.Emit(string, string, ref EventDetailHandler)"/>. The expressions in the braces do
/// not run when the text is skipped, so they must not change state.</remarks>
[InterpolatedStringHandler]
public ref struct EventDetailHandler
{
    private DefaultInterpolatedStringHandler _text;
    private readonly bool _isRead;

    public EventDetailHandler(int literalLength, int formattedCount, SimulationContext context, out bool isRead)
    {
        isRead = context.Events.ReadsDetail;
        _isRead = isRead;
        _text = isRead ? new DefaultInterpolatedStringHandler(literalLength, formattedCount) : default;
    }

    public void AppendLiteral(string value)
    {
        _text.AppendLiteral(value);
    }

    public void AppendFormatted<T>(T value)
    {
        _text.AppendFormatted(value);
    }

    public void AppendFormatted<T>(T value, string? format)
    {
        _text.AppendFormatted(value, format);
    }

    public void AppendFormatted(string? value)
    {
        _text.AppendFormatted(value);
    }

    /// <summary>The finished text, once: it returns the buffer to the pool.</summary>
    internal string ToStringAndClear()
    {
        return _isRead ? _text.ToStringAndClear() : string.Empty;
    }
}
