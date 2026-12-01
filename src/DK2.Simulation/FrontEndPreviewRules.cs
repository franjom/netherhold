// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

public enum FrontEndPreviewActionId : byte
{
    None = 0, First = 71, Second = 72, Third = 73, Fourth = 74, Fifth = 75,
    Sixth = 76, Seventh = 77, Eighth = 78,
}

/// <summary>The isolated front-end display handler at 0x00481D50, never a gameplay-world system.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/creature-action-table.md")]
public static class FrontEndPreviewRules
{
    public const int PreviewState = 272;

    /// <summary>The handler's draw, <c>Random_Next(100)</c>: a percentage over the weighted tables.</summary>
    public const int DrawRange = 100;

    /// <summary>0x004DFD10's creation point, the front end's table: (0x2400, 0x9800), tile (2, 9), at z 0.</summary>
    public const int TableX = 0x2400;
    public const int TableY = 0x9800;

    /// <summary>The scalar 0x004DFD10 stores through 0x0048FD70: three quarters of normal size.</summary>
    public const int DisplayScalar = 0xC00;

    /// <summary>The facing word 0x004DFD10 writes at <c>+0xF4</c>.</summary>
    public const int Facing = 0x200;

    // The table creature 0x004DFD10 makes for each completed My Pet Dungeon count.
    private const byte Dwarf = 14;
    private const byte RoyalGuard = 30;
    private const byte Knight = 13;
    private const byte LordOfTheLand = 29;
    private const byte PrinceBalder = 31;
    private const byte KingReginald = 21;

    public static CreatureTypeId CreatureKindForCompletedCount(int count)
    {
        return count switch { 2 => Dwarf, 3 => RoyalGuard, 4 => Knight, 5 => LordOfTheLand, 6 => PrinceBalder,
            7 => KingReginald, _ => CreatureTypeId.None };
    }

    /// <summary>The weighted tables at 0x00699EB8 (a worker, definition bit 0) and 0x00699F30, inclusive upper bounds.</summary>
    public static FrontEndPreviewActionId SelectAction(bool worker, int draw)
    {
        if ((uint)draw >= DrawRange)
        {
            throw new ArgumentOutOfRangeException(nameof(draw));
        }

        return worker
            ? draw switch { < 30 => FrontEndPreviewActionId.First, < 60 => FrontEndPreviewActionId.Second,
                < 90 => FrontEndPreviewActionId.Third, _ => FrontEndPreviewActionId.Sixth }
            : draw switch { < 20 => FrontEndPreviewActionId.First, < 40 => FrontEndPreviewActionId.Second,
                < 55 => FrontEndPreviewActionId.Third, < 65 => FrontEndPreviewActionId.Fourth, < 75 => FrontEndPreviewActionId.Fifth,
                < 85 => FrontEndPreviewActionId.Seventh, < 95 => FrontEndPreviewActionId.Eighth, _ => FrontEndPreviewActionId.Sixth };
    }

    /// <summary>Each preview action's art slot, as the action table records 71–78 hold it (0x004950C0).</summary>
    public static byte ArtSlot(FrontEndPreviewActionId action)
    {
        return action switch { FrontEndPreviewActionId.First => 20, FrontEndPreviewActionId.Second => 31,
            FrontEndPreviewActionId.Third => 5, FrontEndPreviewActionId.Fourth => 9, FrontEndPreviewActionId.Fifth => 8,
            FrontEndPreviewActionId.Sixth => 28, FrontEndPreviewActionId.Seventh => 37, FrontEndPreviewActionId.Eighth => 19,
            _ => throw new ArgumentOutOfRangeException(nameof(action)) };
    }
}

/// <summary>One front-end creature's mode-3 counted action and animation clock, isolated from the gameplay world.</summary>
public sealed class FrontEndPreviewClock
{
    private readonly CreatureDef _definition;
    private readonly SimRandom _random;
    private readonly CreatureState _creature = new CreatureState();

    public FrontEndPreviewClock(CreatureDef definition, SimRandom random)
    {
        _definition = definition ?? throw new ArgumentNullException(nameof(definition));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _creature.CreatureTypeId = definition.CreatureId;
    }

    public FrontEndPreviewActionId Action { get; private set; }
    public byte Count { get { return _creature.ActionCount; } }
    public int Phase { get { return _creature.ActionAnimationPhase; } }
    public int PreviousPhase { get { return _creature.ActionAnimationPreviousPhase; } }
    public int Rate { get { return _creature.ActionAnimationRate; } }
    public ActionAnimationFlags Flags { get { return _creature.ActionAnimationFlags; } }
    public ActionAnimationFlags PreviousFlags { get; private set; }
    public byte RequestedSlot { get { return _creature.ActionArtSlot; } }

    /// <summary>Poll the previous action, run state272, then advance art, in the creature sweep's order.</summary>
    public void Advance()
    {
        if (Action != FrontEndPreviewActionId.None && ActionAnimationClock.CountedActionEnded(_creature))
        {
            Action = FrontEndPreviewActionId.None;
        }

        if (Action == FrontEndPreviewActionId.None)
        {
            Action = FrontEndPreviewRules.SelectAction((_definition.Flags & CreatureFlags.IsWorker) != 0, _random.NextInt(FrontEndPreviewRules.DrawRange));
            ActionAnimationClock.BeginCounted(_creature, _definition, FrontEndPreviewRules.ArtSlot(Action),
                ActionAnimationClock.SinglePlay, _random);
        }

        PreviousFlags = Flags;
        ActionAnimationClock.Advance(_creature, _definition);
    }
}
