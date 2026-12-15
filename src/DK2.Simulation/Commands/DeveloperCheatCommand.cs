// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Commands;

/// <summary>The seven cheat actions DK2 registers but never sends (cheats.md §8). The value is DK2's
/// action id, and the input journal stores it.</summary>
public enum DeveloperCheat : byte
{
    None = 0,
    GrantEverything = 0x42,
    CompleteTraps = 0x49,
    CompleteDoors = 0x4A,
    HeartInvulnerable = 0x4C,
    KillHeroes = 0x4F,
    KillOthersCreatures = 0x52,
    DestroyOtherHearts = 0x53,
}

/// <summary>A developer console cheat (<see cref="DeveloperCheatRules"/>). It marks its player with
/// <see cref="CheatFlags.ConsoleCommand"/> for good (ADR-0589).</summary>
public sealed record DeveloperCheatCommand(PlayerId PlayerId, DeveloperCheat Cheat) : PlayerCommand(PlayerId)
{
    public override void HashInto(ref Hash64 hash)
    {
        base.HashInto(ref hash);
        hash.Add((byte)Cheat);
    }
}
