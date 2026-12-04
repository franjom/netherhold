// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.Simulation.Navigation;

/// <summary>The option word a creature state hands the route request (<c>0x004D0F60</c>;
/// docs/research/steering-behaviours.md §7.6). Bits 1, 2 and 7 are door rules for the cost
/// function, parked in <c>creature+0x3E6</c>; bits 3–6 become the body's <c>path_flags</c>:
/// bit 3 → tight arrival, bit 4 → no final approach, bit 5 or 6 → snap and separate until
/// arrival. Bit 0 is the state helpers' own (<see cref="MoveOptions.TunnelOnFailure"/>). The named
/// words are the ones the state handlers push; most push <see cref="Loose"/>.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/steering-behaviours.md")]
[Flags]
public enum MoveOptions
{
    /// <summary>Imps en route (states 8 and 9), attacking, patrol offsets: no door rule, no flags.</summary>
    Plain = 0x00,

    /// <summary>Bit 0, read by the travel helpers (<c>0x00471890</c>, <c>0x00471740</c>) and never by the route:
    /// a failed route falls back to tunnelling, by the creature itself or a worker follower it leads.</summary>
    TunnelOnFailure = 0x01,

    /// <summary>Bit 1, a door rule parked in <c>+0x3E6</c>: route through the owner's own locked doors.</summary>
    PassOwnLockedDoors = 0x02,

    /// <summary>Bit 3: arrive within a tenth of the radius (<c>path_flags</c> bit 0).</summary>
    TightArrival = 0x08,

    /// <summary>Bits 5 and 6: snap onto the end point and stop separating near arrival
    /// (<c>path_flags</c> 0x0C), with no door rule.</summary>
    SnapToSpot = 0x60,

    /// <summary>Approach a torture victim: snap to the endpoint and stop separating near arrival.</summary>
    TortureApproach = 0x20,

    /// <summary>The common word (45 of 134 read sites): respect every door, arrive loosely.
    /// Room jobs, prisoners held, wandering, the walk to a hatchery.</summary>
    Loose = 0x80,

    /// <summary>Respect doors and snap onto the spot without the tight-arrival bit.</summary>
    Spot = 0xE0,

    /// <summary>Seeking a lair (80), going to bed (81), the chicken (92), wages (187), gambling, celebrating:
    /// respect doors, snap onto the spot, arrive within a tenth of the radius.</summary>
    ExactSpot = 0xE8,

    /// <summary>Cross a walled room interior while retaining the other route rules.</summary>
    CrossRoomInterior = 0x04,

    /// <summary>State 43's step from the Prison's door into the cell (<c>0x00467DD0</c>): respect doors, snap
    /// to the spot and cross the cell's boundary (bit 2), which a cell tile's navigation bit 2 refuses
    /// every other walk.</summary>
    PrisonDelivery = 0xE4,

    /// <summary>State 44's walk out of the cell to the door, resuming 46, and 44's and 47's walks with a
    /// refused body (<c>0x00468010</c>, <c>0x00468270</c>): the exact spot, crossing the cell's boundary.</summary>
    PrisonLeaving = 0xEC,

    /// <summary>A captive's chicken, freeing comrades (121, <c>0x004739E0</c>) and a raised creature's
    /// step onto the Prison's door (state 124, <c>0x00473E80</c>): the exact spot, crossing the cell's
    /// boundary (bit 2), with no door rule.</summary>
    CaptiveSpot = 0x6C,

    /// <summary>Leaving the dungeon (195): the exact spot, own locked doors ignored too.</summary>
    Leaving = 0x6E,
}

public static class MoveOptionsExtensions
{
    /// <summary>Bits 1, 2 and 7, the door rules a route request parks in <c>creature+0x3E6</c>.</summary>
    public const MoveOptions DoorRules = MoveOptions.PassOwnLockedDoors | MoveOptions.CrossRoomInterior | MoveOptions.Loose;

    /// <summary>The creature's retained route word with only its door rules replaced by
    /// <paramref name="options"/>'s, as a route query that loads no path leaves it (<c>0x004D0E60</c>).</summary>
    public static MoveOptions WithDoorRulesOf(this MoveOptions retained, MoveOptions options)
    {
        return (retained & ~DoorRules) | (options & DoorRules);
    }

    /// <summary>What <c>0x004D0F60</c> stores in <c>path_flags</c> for an option word.</summary>
    public static byte PathFlags(this MoveOptions options)
    {
        int word = (int)options;
        int flags = 0;
        if ((word & 0x08) != 0)
        {
            flags |= 1;
        }

        if ((word & 0x10) != 0)
        {
            flags |= 2;
        }

        if ((word & 0x60) != 0)
        {
            flags |= 0xC;
        }

        return (byte)flags;
    }
}
