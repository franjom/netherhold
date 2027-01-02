// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

/// <summary>A spell book's two object processes, one on a shelf (21, <c>0x004A15B0</c>) and one taken off it (53,
/// <c>0x004A3D90</c>), the same work: the book turns, and its idle effect is asked each time a countdown runs out.
/// The first pass draws where that countdown starts. Neither tests whether the book is held or carried.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/specials.md#library-storage-hashsave608")]
public static class LibraryBookRules
{
    public const byte ShelvedProcess = 21, ReleasedProcess = 53;
    private const int TurnPerTick = 0x80;
    private const string SystemName = "library book";

    public static void SetProcess(ObjectState book, byte process)
    {
        book.ProcessState = process;
        book.ProcessAgeTicks = 0;
    }

    public static bool Runs(ObjectState thing)
    {
        return thing.ProcessState is ShelvedProcess or ReleasedProcess;
    }

    public static void Tick(SimulationContext context, ObjectState book)
    {
        int interval = 2 * SimulationTiming.OriginalTicksPerGameSecond;
        book.Heading = (book.Heading + TurnPerTick) & Bearing.Mask;
        if (++book.ProcessAgeTicks == 1)
        {
            book.TimerTicks = context.Rng.NextInt(interval + 1);
        }

        if (book.TimerTicks != 0)
        {
            book.TimerTicks--;
            return;
        }

        book.TimerTicks = interval;
        if (context.Database.ObjectById(book.ObjectTypeId)?.IdleEffectId is ushort effect)
        {
            int height = Math.Max(book.PosZ, FloorHeightRules.At(context.World, context.Database, book.PosX, book.PosY));
            context.RequestEffect(SystemName, new ViewEffectRequest(new EffectId(effect), new PlayerId(book.OwnerPlayerId),
                new FpPosition3(new Fp32(book.PosX), new Fp32(book.PosY), new Fp32(height))));
        }
    }
}
