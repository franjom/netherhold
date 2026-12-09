// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.ObjectModel;
using DK2.Data.Model;
using DK2.Simulation.Players;

namespace DK2.AI.Players;

/// <summary>
/// The campaign player's strategy parameters (campaign player plan, task 5). Every value is test
/// policy for this controller, not a claim about DK2's own keepers. <see cref="WorkerTypes"/> is
/// public definition data (which creature types dig), supplied by the host from the database.
/// Call <see cref="Validate"/> after setting init values; <see cref="CampaignPlayer"/> does.
/// </summary>
public sealed record CampaignPlayerOptions
{
    private readonly HashSet<CreatureTypeId> _workers;
    private HashSet<ObjectTypeId>? _specials;

    public CampaignPlayerOptions(PlayerRunId runId, PlayerId player, IEnumerable<CreatureTypeId> workerTypes)
    {
        if (!runId.IsValid)
        {
            throw new ArgumentException("The player needs a run id.", nameof(runId));
        }

        RunId = runId;
        Player = player;
#pragma warning disable IDE0306 // Preserve HashSet construction for caller-supplied collections.
        _workers = new HashSet<CreatureTypeId>(workerTypes ?? throw new ArgumentNullException(nameof(workerTypes)));
#pragma warning restore IDE0306
        WorkerTypes = new ReadOnlyCollection<CreatureTypeId>([.. _workers]);
    }

    public PlayerRunId RunId { get; }
    public PlayerId Player { get; }

    /// <summary>Creature types that dig and claim; never picked up to fight.</summary>
    public IReadOnlyList<CreatureTypeId> WorkerTypes { get; }

    public bool IsWorker(CreatureTypeId type)
    {
        return _workers.Contains(type);
    }

    /// <summary>Each creature type's fighting style (<c>CreatureDef.FightStyle</c>), heroes' included: public data a
    /// player reads in the creature's description, supplied by the host (campaign bot defence plan, D1). A type not
    /// listed is a <see cref="FightStyle.NonFighter"/>; with none supplied at all every type is a
    /// <see cref="FightStyle.Blocker"/>, so a host without the data still defends.</summary>
    public IReadOnlyDictionary<CreatureTypeId, FightStyle> FightStyles { get; init; } = new Dictionary<CreatureTypeId, FightStyle>();

    /// <summary>Each creature type's name, as the creature panel shows it, for the player's thoughts; a type not listed
    /// is written as its id.</summary>
    public IReadOnlyDictionary<CreatureTypeId, string> CreatureNames { get; init; } = new Dictionary<CreatureTypeId, string>();

    /// <summary>The name of <paramref name="type"/> for a thought: its <see cref="CreatureNames"/> entry, else its id.</summary>
    public string NameOf(CreatureTypeId? type)
    {
        return type is not CreatureTypeId known ? "creature" : CreatureNames.TryGetValue(known, out string? name) ? name : $"type {known.Value}";
    }

    /// <summary>Creature types that feel no fear (<c>CreatureFlags.IsFearless</c>): public data a player reads in the
    /// creature's description, supplied by the host; they go first at a Fear trap (R15).</summary>
    public IReadOnlyCollection<CreatureTypeId> Fearless { get; init; } = [];

    /// <summary>Public creature definitions for the types that sleep, with the visible object type of each bed.</summary>
    public IReadOnlyDictionary<CreatureTypeId, ObjectTypeId> LairBeds { get; init; } = new Dictionary<CreatureTypeId, ObjectTypeId>();

    /// <summary>Public creature definitions for the types that get hungry.</summary>
    public IReadOnlyCollection<CreatureTypeId> HungryTypes { get; init; } = [];

    /// <summary>The object types that are gold on the floor (definition data: the gold type flag); the Hand picks them up.</summary>
    public IReadOnlyCollection<ObjectTypeId> GoldObjects { get; init; } = [];

    /// <summary>The level's research count at its start (spells, doors and traps), as R2 reads it; 0 when unknown.</summary>
    public int ResearchItems { get; init; }

    /// <summary>Enemy types worth converting in the Torture Chamber rather than leaving to starve into Skeletons (owner
    /// R10: the melee heroes, Guard and Knight; R72 adds Fairy, R44 Giant, Royal Guard and Monk). Empty: the bot tortures no one.</summary>
    public IReadOnlyCollection<CreatureTypeId> Converts { get; init; } = [];

    /// <summary>Enemy types tortured for map information while the Prison has room (owner R72: Wizards, Thieves, Elven
    /// Archers); the rest (Dwarves) are left to starve into Skeletons unless the Prison is full.</summary>
    public IReadOnlyCollection<CreatureTypeId> Informants { get; init; } = [];

    /// <summary>The hero side's types (<c>CreatureFlags.IsGood</c>, public data): an own creature of one is a converted
    /// hero, counted against the cap of 75% of the evil creatures (owner R73). Empty: every own creature counts as
    /// evil.</summary>
    public IReadOnlyCollection<CreatureTypeId> Heroes { get; init; } = [];

    public FightStyle StyleOf(CreatureTypeId type)
    {
        return FightStyles.Count == 0 ? FightStyle.Blocker : FightStyles.TryGetValue(type, out FightStyle style) ? style : FightStyle.NonFighter;
    }

    /// <summary>Special box types to activate; null activates any offered special.</summary>
    public IReadOnlyList<ObjectTypeId>? SpecialTypes
    {
        get
        {
            return _specials is null ? null : new ReadOnlyCollection<ObjectTypeId>([.. _specials]);
        }
#pragma warning disable IDE0306 // Preserve HashSet construction for caller-supplied collections.
        init
        {
            _specials = value is null ? null : new HashSet<ObjectTypeId>(value);
        }
#pragma warning restore IDE0306
    }

    public bool AllowsSpecial(ObjectTypeId type)
    {
        return _specials is null || _specials.Contains(type);
    }

    /// <summary>Gold one Treasury tile holds (definition data, the host's <c>MaxGoldPerTreasuryTile</c>);
    /// null when unknown, and then no Treasury grows for want of room.</summary>
    public int? GoldPerTreasuryTile { get; init; }

    /// <summary>Gold an own Dungeon Heart holds (definition data from the host); null counts none.</summary>
    public int? HeartGold { get; init; }

    /// <summary>The level a Combat Pit fighter stops gaining at (<c>CombatPitMaxExperienceLevel</c>, variable 192,
    /// 8 as shipped; combat-pit.md section 7): definition data the host reads off the level's variables.</summary>
    public int CombatPitMaxLevel { get; init; } = 8;

    /// <summary>The level the Training Room stops at (<c>TrainingRoomMaxExperienceLevel</c>, variable 126, 4 as shipped;
    /// owner: "creatures can only level up to level 4 in the training room"): definition data from the host.</summary>
    public int TrainingMaxLevel { get; init; } = 4;

    /// <summary>Below this many Imps the game makes one free every few seconds (<c>MinimumImpThreshold</c>, 4 as shipped;
    /// imps-and-mana.md): definition data the host reads off the level's variables. Rule R8 buys none below it (owner,
    /// 2026-11-15: "wait"). 0, unknown, never waits.</summary>
    public int FreeImps { get; init; }

    /// <summary>The room facts (stage 3 plan, Task 3a): definition data generated from the game's rules,
    /// loaded by the host before tick 0. <see cref="KeeperKnowledge.None"/> sizes every room by
    /// <see cref="RoomSide"/> alone, as before Task 3a.</summary>
    public KeeperKnowledge Knowledge { get; init; } = KeeperKnowledge.None;

    /// <summary>The strategy's <see cref="PlayerStrategy.AttractionTargets"/> at the start.</summary>
    public IReadOnlyDictionary<RoomTypeId, int> AttractionTargets { get; init; } = new Dictionary<RoomTypeId, int>();

    /// <summary>The strategy's <see cref="PlayerStrategy.SlotTargets"/> at the start.</summary>
    public IReadOnlyDictionary<RoomTypeId, int> SlotTargets { get; init; } = new Dictionary<RoomTypeId, int>();

    /// <summary>The strategy's <see cref="PlayerStrategy.TileTargets"/> at the start.</summary>
    public IReadOnlyDictionary<RoomTypeId, int> TileTargets { get; init; } = new Dictionary<RoomTypeId, int>();

    /// <summary>Ticks between ordinary decisions.</summary>
    public int AdvanceTicks { get; init; } = 4;

    /// <summary>Rooms to keep, in the order they are built.</summary>
    public IReadOnlyList<RoomTypeId> Rooms { get; init; } = [RoomTypeId.Treasury, RoomTypeId.Lair, RoomTypeId.Hatchery];

    /// <summary>A room is built as a square of at least this side; <see cref="Knowledge"/> and the targets raise it (Task 3a).</summary>
    public int RoomSide { get; init; } = 3;

    /// <summary>A build the observation still does not show after this long is given up for another square.</summary>
    public int PendingRoomTicks { get; init; } = 400;

    /// <summary>The ordinary dig queue limit; room sites, guard excavation and mining use their separate budgets.</summary>
    public int MaxOutstandingTags { get; init; } = 8;

    /// <summary>After a drop, no fighter is lifted again for this long.</summary>
    public int DropCooldownTicks { get; init; } = 40;

    /// <summary>A fighter already this close (tiles) to the enemy is left to fight.</summary>
    public int EngagedTiles { get; init; } = 4;

    /// <summary>With no gain for this long while work is pending, try another way.</summary>
    public int StallWindowTicks { get; init; } = 1200;

    /// <summary>Tries after a stall, without a gain between them, before the controller reports a limitation.</summary>
    public int RecoveryAttempts { get; init; } = 3;

    /// <summary>At most this many actions per decision (the host's per-decision bound).</summary>
    public int MaxActionsPerDecision { get; init; } = 4;

    /// <summary>The strategy a new <see cref="CampaignPlayer"/> starts with: these options' rooms, room
    /// side, mark bound and advance, gold-first digging, engaging fighters and specials on, then the
    /// <see cref="Playbook"/>'s rooms and values.</summary>
    public PlayerStrategy Strategy
    {
        get
        {
            var strategy = new PlayerStrategy
            {
                Rooms = Rooms,
                RoomSide = RoomSide,
                MaxOutstandingTags = MaxOutstandingTags,
                AdvanceTicks = AdvanceTicks,
                AttractionTargets = AttractionTargets,
                SlotTargets = SlotTargets,
                TileTargets = TileTargets,
                Layout = DefaultLayout,
            };
            return Playbook?.Apply(strategy) ?? strategy;
        }
    }

    /// <summary>The layout a level plays without a playbook's <c>layout:</c> line. <see cref="PlayerLayout.Base"/> here;
    /// the campaign runs set <see cref="PlayerLayout.Closed"/> (owner, 2026-12-08: the closed layout is every level's
    /// default), and a playbook may still say <c>layout: base</c>.</summary>
    public PlayerLayout DefaultLayout { get; init; }

    /// <summary>The level's playbook (stage 3 plan, Task 3b), applied over these options' strategy; null for none.
    /// Definition data, loaded and reviewed by the host before tick 0.</summary>
    public Playbook? Playbook { get; init; }

    public void Validate()
    {
        Positive(AdvanceTicks, nameof(AdvanceTicks));
        Positive(RoomSide, nameof(RoomSide));
        Positive(PendingRoomTicks, nameof(PendingRoomTicks));
        Positive(MaxOutstandingTags, nameof(MaxOutstandingTags));
        Positive(StallWindowTicks, nameof(StallWindowTicks));
        Positive(MaxActionsPerDecision, nameof(MaxActionsPerDecision));
        if (DropCooldownTicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(DropCooldownTicks));
        }

        if (EngagedTiles < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(EngagedTiles));
        }

        if (RecoveryAttempts < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RecoveryAttempts));
        }

        if (Rooms is null)
        {
            throw new ArgumentNullException(nameof(Rooms));
        }

        if (GoldPerTreasuryTile is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(GoldPerTreasuryTile));
        }

        if (HeartGold is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(HeartGold));
        }

        if (Knowledge is null)
        {
            throw new ArgumentNullException(nameof(Knowledge));
        }

        static void Positive(int value, string name)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be positive.");
            }
        }
    }
}
