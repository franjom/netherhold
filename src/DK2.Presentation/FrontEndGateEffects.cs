// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The effects the front end's Hero Gate starts in its first eight turns (<c>0x004DF6E0</c>, the room's age
/// <c>+0x60</c>): on turn 1 the gem holder's sparkles (350) and light beams (349), and on one of turns 0 to 7, fixed by
/// the slab's place, the arch mist of seven slabs (348) and of the My Pet Dungeon table's (360). They renew themselves,
/// so nothing starts later. Presentation only.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004DF6E0.md")]
public sealed class FrontEndGateEffects
{
    private const int Turns = 8;
    private readonly List<(long Age, ViewEffectRequest Request)> _starts = new List<(long Age, ViewEffectRequest Request)>();
    private long _firstTurn = -1;
    private long _collected;

    public FrontEndGateEffects(WorldState world, GameDatabase database)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.Definition.TypeId != RoomTypeId.HeroGateFrontEnd)
            {
                continue;
            }

            var owner = new PlayerId(room.OwnerPlayerId);
            int[] slabs = SlabChain.Order(world, room);
            for (int index = 0; index < slabs.Length; index++)
            {
                int x = slabs[index] % world.Width, y = slabs[index] / world.Width;
                if (index == 0)
                {
                    Add(1, 350, x * Fp32.One + 0x1800, y * Fp32.One + 0x1000, owner);
                    Add(1, 349, x * Fp32.One + 0x1800, y * Fp32.One + 0x800, owner);
                }

                // The jump table 0x004DFA6C.
                int effect = index switch { 0 or 2 or 3 or 5 or 8 or 9 or 11 => 348, 6 => 360, _ => 0 };
                if (effect != 0)
                {
                    Add(MistAge(x, y), effect, x * Fp32.One + 0x800, y * Fp32.One + 0x800, owner);
                }
            }
        }
    }

    /// <summary>The turn a slab's mist starts on: the one that makes a draw seeded with the slab's y, xor one seeded with
    /// its x, plus the age a multiple of 8 (<c>0x004DF8FC</c>-<c>0x004DF947</c>).</summary>
    public static int MistAge(int x, int y)
    {
        int draw = new Dk2Lcg((uint)y).NextInt(0x2286) ^ new Dk2Lcg((uint)x).NextInt(0x16F2);
        return -draw & (Turns - 1);
    }

    /// <summary>Adds to <paramref name="into"/> the effects of the turns after the last call up to <paramref name="tick"/>;
    /// the first call's turn is the room's turn 0.</summary>
    public void Collect(GameTick tick, List<ViewEffectRequest> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (_firstTurn < 0)
        {
            _firstTurn = tick.Value;
        }

        for (long age = tick.Value - _firstTurn; _collected <= age && _collected < Turns; _collected++)
        {
            for (int i = 0; i < _starts.Count; i++)
            {
                if (_starts[i].Age == _collected)
                {
                    into.Add(_starts[i].Request);
                }
            }
        }
    }

    // DK2 passes height 0; the effect's start settles it on the floor (0x00446C70).
    private void Add(int age, int effect, int x, int y, PlayerId owner)
    {
        _starts.Add((age, new ViewEffectRequest(new EffectId((ushort)effect), owner,
            new FpPosition3(new Fp32(x), new Fp32(y), default))));
    }
}
