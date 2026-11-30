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

    public static CreatureTypeId CreatureKindForCompletedCount(int count)
    {
        return count switch { 2 => new CreatureTypeId(14), 3 => new CreatureTypeId(30), 4 => new CreatureTypeId(13),
            5 => new CreatureTypeId(29), 6 => new CreatureTypeId(31), 7 => new CreatureTypeId(21), _ => CreatureTypeId.None };
    }

    public static FrontEndPreviewActionId SelectAction(bool worker, int draw)
    {
        if ((uint)draw >= 100)
        {
            throw new ArgumentOutOfRangeException(nameof(draw));
        }

        return (FrontEndPreviewActionId)(worker
            ? draw switch { < 30 => 71, < 60 => 72, < 90 => 73, _ => 76 }
            : draw switch { < 20 => 71, < 40 => 72, < 55 => 73, < 65 => 74, < 75 => 75,
                < 85 => 77, < 95 => 78, _ => 76 });
    }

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
            Action = FrontEndPreviewRules.SelectAction((_definition.Flags & CreatureFlags.IsWorker) != 0, _random.NextInt(100));
            ActionAnimationClock.BeginCounted(_creature, _definition, FrontEndPreviewRules.ArtSlot(Action),
                ActionAnimationClock.SinglePlay, _random);
        }

        PreviousFlags = Flags;
        ActionAnimationClock.Advance(_creature, _definition);
    }
}
