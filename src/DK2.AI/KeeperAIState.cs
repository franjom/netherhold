// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;

namespace DK2.AI;

/// <summary>
/// The runtime half of a computer keeper: what the original keeps in its
/// 1,273-byte struct besides the tuning parameters (docs/KEEPER_AI.md §2.3). Field
/// names follow the original's debug-dump labels so the two can be read side by
/// side. Lives outside the simulation's state hash by design (§12.1); the
/// keeper's decisions reach the simulation only as hashed commands.
///
/// <para>Only the fields the built steps use are here: the proactive foundation, the
/// reactive half, the battle and the attack planner's flags and breaches.</para>
/// </summary>
public sealed partial class KeeperAIState
{
    public KeeperTask Task;
    public KeeperTask NextTask;

    /// <summary>Ticks since the current task began; 1,680 abandons it.</summary>
    public int TaskTimeCounter;

    /// <summary>When it reaches zero, the newest of the keeper's gold tags comes off.</summary>
    public int UntagGoldCounter;

    // --- the reactive half (§5.3, §5.4) ---

    /// <summary>Bit 3 of the flag word: set by every combat message the walk reaches, even one
    /// a full queue refuses; the battle step clears it and sets it again for every own creature
    /// fighting through a walk, and the tick's imp creation gives way to that step while it is
    /// on (ADR-0278, ADR-0283).</summary>
    public bool FightGoingOn;

    /// <summary>Bit 7 and the countdowns of §5.1 step 4 (<c>+0x4EF</c>, <c>+0x4F3</c>): a cast Call
    /// to Arms the keeper still counts as its own, the turns before the removal test takes it
    /// down on time, and the turns before it may call or attack again.</summary>
    public bool CallToArmsInUse;
    public int CallToArmsCounter;
    public int CannotAttackCounter;

    /// <summary>The stored call position (<c>+0x4E</c>, <c>+0x52</c>), written by the battle step
    /// before its later cast checks; the removal test counts enemies around it.</summary>
    public int CallToArmsX;
    public int CallToArmsY;

    /// <summary>Ours: the turn of the last cast; the removal test waits for the simulation to show
    /// the call, and a call never shown by then counts as a refused cast (ADR-0283).</summary>
    public long CallToArmsCastTurn = -1;

    /// <summary>Ours: battle spell choices the simulation cannot cast yet (Inferno, Chicken),
    /// counted and not issued.</summary>
    public int UnbuiltSpellChoices;

    /// <summary>Bit 6: an enemy's strength was found at an attacked position.</summary>
    public bool HaveBeenAttacked;

    /// <summary>The last enemy whose strength was found near an attack, for the attack planner.</summary>
    public byte AttackingPlayerId;

    // --- the attack planner (§5.5, ADR-0298) ---

    /// <summary><c>PlayersAttackedFlags</c> (<c>+0x9B</c>) and <c>FirstAttackFlag</c> (<c>+0x9D</c>): a bit
    /// per player id, set by the planner when it starts an attack; the front clears an attacked
    /// bit whose player is gone.</summary>
    public ushort PlayersAttackedFlags;
    public ushort FirstAttackFlag;

    /// <summary>The low nibble of <c>BlibBlubBlob</c> (<c>+0x4BA</c>): the player a tunnel is being
    /// dug toward, 0 for none; task 7 stores the tunnel where it meets enemy land and clears it.</summary>
    public byte AttackTarget;

    /// <summary><c>EnemyBreaches[16]</c> (<c>+0x9F</c>), by player id: the tunnels left to dig and
    /// the eight stored ones, empty when their start's X is zero.</summary>
    public readonly KeeperBreachState[] Breaches = [.. Enumerable.Range(0, 16).Select(_ => new KeeperBreachState())];

    /// <summary>The loaders copy <c>BreachAtXPoints</c>, kept to four bits, into every enemy's count.</summary>
    public void InitialiseBreaches(byte breachAtXPoints)
    {
        foreach (KeeperBreachState breach in Breaches)
        {
            breach.TunnelsLeft = (byte)(breachAtXPoints & 0xF);
        }
    }

    /// <summary>The three-slot respond-to-attack ring and its residuals.</summary>
    public KeeperResponseQueue Responses { get; } = new KeeperResponseQueue();

    /// <summary>The direction the site search currently walks (0 N, 1 W, 2 S, 3 E).</summary>
    public int SearchDirection;

    /// <summary>Fixed at creation: from the map centre toward the heart. Rooms with id below 6 use it.</summary>
    public int DefendDirection;

    /// <summary>The opposite of <see cref="DefendDirection"/>; every other room uses it.</summary>
    public int OpenDirection;

    /// <summary>Where the site search starts from.</summary>
    public TilePos SearchOrigin;

    // --- the line walker's state (§5.2) ---
    public TilePos DigRoomAt;            // the target
    public TilePos DigRoomAtCurrent;     // where the walker is
    public TilePos WallHugStart;
    public TilePos WallHugEnd;
    public int WallHugDistance;
    public int WallHugHeading;
    public bool WallHug;
    public bool WallHugLeft;

    /// <summary>Ours: the tile task 7 last asked to bridge, whose result the next tick shows; DK2
    /// builds and steps the walker on one allowance (ADR-0304).</summary>
    public TilePos? BridgeRequestedAt;

    // --- the rectangle being dug and then built on (§5.2 tasks 2 and 3) ---
    public TilePos RectangleOrigin;      // top-left corner
    public int RectangleWidth;
    public int RectangleHeight;

    /// <summary>The corner tasks 2 and 3 walk the rectangle from, and their steps (<c>+0x72</c>,
    /// <c>+0x8F</c>/<c>+0x90</c>), x inner: the site search's unflipped corner, or the top-left
    /// with steps of 1 for an expansion.</summary>
    public TilePos RectangleStart;
    public int RectangleStepX;
    public int RectangleStepY;

    /// <summary>Where the site search's outward walk stopped (<c>+0x82</c>), the joining path's end.</summary>
    public TilePos JoinPathStart;

    /// <summary>The site search's origin (<c>+0x86</c>), the joining path's start.</summary>
    public TilePos JoinPathEnd;

    /// <summary>Set by an accepted site, which leaves DK2's cursor <c>+0x76</c> at zero: task 2's
    /// first pass digs the joining path (task 7, continuation 2) before it tags anything.</summary>
    public bool JoinPathPending;

    public byte CurrentRoomToBuild;
    public byte NextRoomToBuild;
    public bool NextRoomToBuildSet;
    public bool AllRoomsBuilt;

    /// <summary>The previous scan's four retained seams (not always the four nearest), rescanned at
    /// every gold step and room-cost test; tasks 5 and 6 work from <see cref="DigRoomAt"/> instead.</summary>
    public readonly List<GoldDeposit> GoldDeposits = new List<GoldDeposit>();

    /// <summary>DK2's <c>+0x9A</c>, which only creation and the two gold arms write, always as 0.</summary>
    public int CurrentGoldArea;

    public const int AxisX = 1;
    public const int AxisY = 2;

    /// <summary>The axis of the leg task 6 is on (<c>+0x91</c>), <see cref="AxisX"/> after a site
    /// search and 0 at creation. Task 6 keeps its steps and leg lengths in the rectangle's fields, as
    /// DK2 does (<c>+0x8F</c>, <c>+0x90</c>, <c>+0x92</c>, <c>+0x93</c>).</summary>
    public int WalkAxis;

    public void BeginTask(KeeperTask task, KeeperTask next = KeeperTask.Decide)
    {
        Task = task;
        NextTask = next;
        TaskTimeCounter = 0;
        BridgeRequestedAt = null; // a span's walk is owed only to the path that asked for it
    }
}

/// <summary>A seam's corrected centroid and sum of its terrain gold values.</summary>
public readonly record struct GoldDeposit(TilePos Centre, int GoldAmount);

/// <summary>One enemy's breach record (65 bytes in DK2): <c>TunnelsLeft</c> and eight stored
/// tunnels, each a start and an end tile; a start whose X is zero is an empty slot.</summary>
public sealed class KeeperBreachState
{
    public const int Slots = 8;
    public byte TunnelsLeft;
    public readonly TilePos[] Start = new TilePos[Slots];
    public readonly TilePos[] End = new TilePos[Slots];

    public bool HasStoredTunnel
    {
        get
        {
            foreach (TilePos start in Start)
            {
                if (start.X != 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
