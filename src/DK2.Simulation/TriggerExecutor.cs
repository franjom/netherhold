// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>One record an executor could not fully honour, and <b>the walker that
/// reached it</b>. The context is not decoration: a type is dispatched by the context's
/// own table first and only then delegated, so the same type number is a different arm —
/// and a different rule — depending on which tree it sits in. Ranking work by type alone
/// hides that.</summary>
public readonly record struct BlockedTrigger(
    int Tag, byte Type, ushort TriggerId, TriggerContext Context);

/// <summary>How many records of one tag, type and context an executor reported.</summary>
public readonly record struct TriggerCensusRow(
    int Tag, byte Type, TriggerContext Context, int Count);

public sealed class TriggerRunResult
{
    internal TriggerRunResult(
        IEnumerable<BlockedTrigger> blocked,
        IEnumerable<BlockedTrigger> partial,
        IEnumerable<BlockedTrigger> assumed,
        IEnumerable<BlockedTrigger> unhandled,
        HashSet<ushort>? reached = null,
        HashSet<ushort>? unsatisfied = null,
        IEnumerable<BlockedTrigger>? creatureActions = null)
    {
        CreatureActions = Order(creatureActions ?? []);
        Blocked = Order(blocked);
        Partial = Order(partial);
        Assumed = Order(assumed);
        Unhandled = Order(unhandled);
        Reached = reached;
        Unsatisfied = unsatisfied;
    }

    /// <summary>Creature-owned actions this run carried out in a creature's tree (type 15), so a
    /// performed dispatch stays as observable as a partial one.</summary>
    public IReadOnlyList<BlockedTrigger> CreatureActions { get; }

    /// <summary>Every record the walk resolved, when the executor was asked to track it.
    /// What a decline <b>cost</b> is the subtree behind it that this set does not already
    /// contain — see <see cref="TriggerReach"/>.</summary>
    public HashSet<ushort>? Reached { get; }

    /// <summary>Conditions reached that answered false, when reach was tracked.</summary>
    public HashSet<ushort>? Unsatisfied { get; }

    /// <summary>Records the executor declined outright: it ran nothing and did not
    /// descend, where the retail engine would have done both. Conditions only — an action
    /// is answered from its dispatcher's return value, so it is never declined.</summary>
    public IReadOnlyList<BlockedTrigger> Blocked { get; }

    /// <summary>Records the executor ran <b>in part</b>: the walk continues past them
    /// exactly as the original's would, but their effect on the world is missing or
    /// incomplete. Every action type this executor does not perform is here, because DK2's
    /// dispatcher succeeds at it and descending is the faithful answer — see
    /// <see cref="TriggerExecutor"/>. Types 1 and 14 are the incomplete cases rather than
    /// the missing ones: 14 raises its party (<see cref="CreateParty"/>) and lands here only
    /// without a world or its THINGS, when it arms the subtrees and raises no one; 1 creates
    /// a creature without the flag byte the same arm writes onto it.</summary>
    public IReadOnlyList<BlockedTrigger> Partial { get; }

    /// <summary>Records <b>DK2's own dispatchers refuse</b> in the context they were
    /// reached in, printing <c>Unhandled Trigger When</c> and returning zero. Not a gap in
    /// this executor. Actions only, and 25 of the 51 world action types are in the set —
    /// but ten of those belong to the creature dispatcher and are refused only when reached
    /// inside a creature tree (<see cref="TriggerExecutor.CreatureOwnsAction"/>), which this executor does
    /// walk, so this is a statement about a context and not about a type.</summary>
    public IReadOnlyList<BlockedTrigger> Unhandled { get; }

    /// <summary>Records answered from a <b>modelling assumption</b> rather than from
    /// state we hold. Distinct from both of the above: the walk proceeded exactly as the
    /// original's would, but only because a value was supplied that this simulation cannot
    /// derive. Player-context condition type 72 is the only member — see
    /// <see cref="TriggerExecutor"/>.</summary>
    public IReadOnlyList<BlockedTrigger> Assumed { get; }

    public IEnumerable<TriggerCensusRow> Summary
    {
        get
        {
            return Census(Blocked);
        }
    }

    public IEnumerable<TriggerCensusRow> PartialSummary
    {
        get
        {
            return Census(Partial);
        }
    }

    public IEnumerable<TriggerCensusRow> AssumedSummary
    {
        get
        {
            return Census(Assumed);
        }
    }

    public IEnumerable<TriggerCensusRow> UnhandledSummary
    {
        get
        {
            return Census(Unhandled);
        }
    }

    private static BlockedTrigger[] Order(IEnumerable<BlockedTrigger> records)
    {
        return [.. records
        .OrderBy(b => b.Tag).ThenBy(b => b.Type).ThenBy(b => b.Context)
        .ThenBy(b => b.TriggerId)];
    }

    private static IEnumerable<TriggerCensusRow> Census(
        IReadOnlyList<BlockedTrigger> records)
    {
        return records
        .GroupBy(b => (b.Tag, b.Type, b.Context))
        .Select(g => new TriggerCensusRow(g.Key.Tag, g.Key.Type, g.Key.Context, g.Count()));
    }
}

/// <summary>One member slot of a party: the subtree it arms, and whether a creature
/// occupies the slot at all.</summary>
/// <remarks>
/// <para>Both, because DK2 reads them at different times: the load sweep disables every
/// non-zero id ungated (<c>0x0050C29F</c>), the runtime arm skips a slot whose creature id
/// byte is zero (<c>0x0051A1CF</c>). So an empty slot is disabled and never re-enabled.
/// <b>No shipped record distinguishes the two</b> — every member with a trigger id has a
/// creature id (<c>dk2tools kwd parties</c>) — so the gate is here because the executable
/// has it, not because the corpus forces it. trigger-tree.md, "The 24 slots".</para>
/// </remarks>
public readonly record struct TriggerPartyMember(ushort TriggerId, bool HasCreature);

/// <summary>One of the world's twenty-four party slots at <c>+0x4030</c>: the party's own
/// subtree and its sixteen members'. See <see cref="TriggerTree.Parties"/>.</summary>
public sealed record TriggerPartySlot(
    ushort TriggerId, IReadOnlyList<TriggerPartyMember> Members)
{
    /// <summary>A slot no shipped party occupies. Its ids are zero, which every walk in
    /// this file treats as the end of a chain, so an empty slot costs nothing.</summary>
    public static TriggerPartySlot Empty { get; } = new TriggerPartySlot(0, []);
}

/// <summary>One player's tree root, <b>with the player it belongs to</b>. DK2's frame
/// walks a player's root with that player as the condition dispatcher's <c>this</c>
/// (<c>0x004B9F10</c>), so a root without its owner cannot answer a single one of the 30
/// player-owned condition types.</summary>
public readonly record struct TriggerPlayerRoot(PlayerId PlayerId, ushort TriggerId);

/// <summary>Immutable records and the root arguments used by the world walker.</summary>
/// <remarks>
/// <para>Rule: trigger ids are signed 16-bit. A positive id selects a tag 213
/// condition, a negative id a tag 214 action, zero ends a chain. A non-zero id
/// with no record falls back to the first record of that tag. No other tag loads.</para>
/// <para>Source: DKII.EXE 0x00518150 — STRONGLY INFERRED
/// (docs/research/trigger-tree.md "The walk"). The fallback is unreachable in
/// shipped data: all 9,161 records across the 66 shipped trigger files resolve
/// inside their own file.</para>
/// </remarks>
public sealed class TriggerTree
{
    private readonly Dictionary<ushort, TriggerRecord> _conditions = [];
    private readonly Dictionary<ushort, TriggerRecord> _actions = [];

    /// <summary>Slots in the world's party array at <c>+0x4030</c>: twenty-four, counted
    /// off the level initialiser's own loop bound (<c>0x0050C28F</c>, <c>0x18</c>) at a
    /// stride of <c>0x208</c>.</summary>
    public const int PartySlotCount = 24;

    public TriggerTree(
        IEnumerable<TriggerRecord> records,
        ushort rootTriggerId,
        IEnumerable<HeroPartyThing>? parties = null,
        IEnumerable<TriggerPlayerRoot>? playerRoots = null)
    {
        Records = records?.ToArray() ?? throw new ArgumentNullException(nameof(records));
        RootTriggerId = rootTriggerId;
        Parties = BuildParties(parties);
        PlayerRoots = (playerRoots ?? []).Where(r => r.TriggerId != 0).ToArray();

        foreach (TriggerRecord record in Records)
        {
            Dictionary<ushort, TriggerRecord> index = record.Tag switch
            {
                213 => _conditions,
                214 => _actions,
                _ => throw new ArgumentException($"Unsupported trigger tag {record.Tag}.", nameof(records)),
            };
            if (!index.TryAdd(record.TriggerId, record))
            {
                throw new ArgumentException(
                    $"Duplicate tag {record.Tag} trigger id {record.TriggerId}.", nameof(records));
            }
        }

        FirstCondition = Records.FirstOrDefault(r => r.Tag == 213);
        FirstAction = Records.FirstOrDefault(r => r.Tag == 214);
        // The level initialiser copies the resolved root record's own RepeatCount
        // byte into world +0x731A — STRONGLY INFERRED (docs/research/trigger-state.md,
        // "+0x731A is the root trigger's repeat count"). Resolve keeps the binary's
        // first-record fallback here, which
        // TriggerExecutorTests.RootRepeatComesFromResolvedRootIncludingFirstRecordFallback pins.
        RootRepeat = Resolve(unchecked((short)rootTriggerId))?.RepeatCount ?? 0;
    }

    public IReadOnlyList<TriggerRecord> Records { get; }
    public ushort RootTriggerId { get; }
    public byte RootRepeat { get; }

    /// <summary>The level's party table, always <see cref="PartySlotCount"/> long and
    /// padded with <see cref="TriggerPartySlot.Empty"/>. <b>Twenty-four of the world's
    /// twenty-five trigger roots live here</b>, which is why a tree carries it: the world
    /// frame walks each occupied slot's id every turn, so a table left empty silently
    /// drops most of a level's script.</summary>
    /// <remarks>Slots are filled by <see cref="HeroPartyThing.PartyId"/>, because that is
    /// what selects one (<c>0x0051A16C</c>). <b>Filling them in file order would be
    /// indistinguishable</b> — campaign-wide, no party's id differs from its position and
    /// none repeats — so this follows the consumer's arithmetic, not the data's
    /// permission. trigger-tree.md, "The 24 slots".</remarks>
    public IReadOnlyList<TriggerPartySlot> Parties { get; }

    /// <summary>Each player's trigger root, zeros dropped. Walked last in the turn, one
    /// per player, by the <b>player</b> walker.</summary>
    /// <remarks>
    /// <para><b>UNKNOWN — the order.</b> DK2 walks the world's runtime player list
    /// (world <c>+0x7A</c>, link <c>+0x3A</c>), not the PLAYERS file, and nothing
    /// establishes that the two agree. This keeps file order. It is unobservable on
    /// campaign level 1, which has one root, and observable in principle on the <b>36 of
    /// 66</b> levels that have more than one (<c>dk2tools kwd roots</c>). It only matters
    /// where two player trees write the same flag on the same turn.</para>
    /// </remarks>
    public IReadOnlyList<TriggerPlayerRoot> PlayerRoots { get; }

    internal TriggerRecord? FirstCondition { get; }
    internal TriggerRecord? FirstAction { get; }

    /// <summary>Resolves an id in the <b>condition</b> array whatever its sign — DK2's
    /// <c>FUN_00518090</c>. The player frame uses it on the root id before checking that
    /// the id is positive, so an action id as a player root would take the first
    /// condition's repeat byte. No shipped level does that.</summary>
    internal TriggerRecord? ResolveCondition(ushort id)
    {
        return id == 0 ? null : _conditions.GetValueOrDefault(id) ?? FirstCondition;
    }

    private static TriggerPartySlot[] BuildParties(IEnumerable<HeroPartyThing>? parties)
    {
        var slots = new TriggerPartySlot[PartySlotCount];
        bool[] taken = new bool[PartySlotCount];
        Array.Fill(slots, TriggerPartySlot.Empty);

        foreach (HeroPartyThing party in parties ?? [])
        {
            // DK2 masks the action's party byte to eight bits and indexes with no bound
            // check at all (0x0051A16C), so ids 24..255 would run off the array into the
            // world's next fields. Shipped ids reach 19. Refuse rather than model where
            // an overrun would land.
            if (party.PartyId >= PartySlotCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(parties), party.PartyId,
                    $"Party id {party.PartyId} is past the {PartySlotCount} world slots. In "
                    + "DK2 action type 14 would index past the array; no shipped level does it.");
            }

            if (taken[party.PartyId])
            {
                throw new ArgumentException(
                    $"Two parties claim slot {party.PartyId}; no shipped level does.",
                    nameof(parties));
            }

            taken[party.PartyId] = true;
            slots[party.PartyId] = new TriggerPartySlot(
                party.TriggerId,
                party.Members
                    .Select(m => new TriggerPartyMember(m.TriggerId, m.CreatureId != 0))
                    .ToArray());
        }

        return slots;
    }

    internal TriggerRecord? Resolve(short id)
    {
        if (id == 0)
        {
            return null;
        }

        ushort raw = unchecked((ushort)id);
        if (id > 0)
        {
            return _conditions.GetValueOrDefault(raw) ?? FirstCondition;
        }

        return _actions.GetValueOrDefault(raw) ?? FirstAction;
    }
}

/// <summary>Which walker reached a record, and therefore which dispatcher decides it.
/// </summary>
public enum TriggerContext
{
    /// <summary>The world tree and the party roots.</summary>
    World,

    /// <summary>One player's tree. Types the player dispatcher does not own are decided
    /// by the world dispatcher anyway — see <see cref="TriggerExecutor"/>.</summary>
    Player,

    /// <summary>One action point's tree. Its dispatcher owns seven condition types and
    /// <b>no action types at all</b> — <see cref="TriggerAreaConditions"/>.</summary>
    Area,

    /// <summary>One creature's tree. Conditions and actions delegate through the
    /// creature's owning player and then the world.</summary>
    Creature,
}

/// <summary>One action point's trigger root, with the repeat argument its frame passes.
/// </summary>
/// <remarks>DK2 caches the repeat on the point at <c>+0x36</c> when the root is attached,
/// copying the resolved record's own byte then (<c>0x004B0C90</c>), and the per-turn frame
/// only reads it (<c>0x004B05E9</c>). So it is a load-time snapshot: re-arming the root
/// later does not change what the frame passes. Resolved once here for the same reason.
/// </remarks>
internal readonly record struct TriggerAreaRoot(ActionPointState Point, byte Repeat);

/// <summary>One turn's accumulating result, so the walk carries one argument instead of
/// four.</summary>
internal sealed class TriggerRun
{
    public TriggerRun(int currentTick)
    {
        CurrentTick = currentTick;
        Blocked = [];
        Partial = [];
        Assumed = [];
        Unhandled = [];
        CreatureActions = [];
    }

    public int CurrentTick { get; }

    /// <summary>The action point whose tree is being walked, or null outside one. Every
    /// area-owned condition measures over this point's rectangle.</summary>
    public ActionPointState? Area { get; set; }

    /// <summary>The player whose tree is being walked, or null outside one. It is the
    /// player condition dispatcher's <c>this</c>, so every player-owned type needs it.
    /// </summary>
    public PlayerId? Player { get; set; }

    /// <summary>The creature whose tree is being walked, or null outside one.</summary>
    public CreatureState? Creature { get; set; }

    /// <summary>The map's derived rooms, built only if a reached condition asks for them.
    /// Cleared between scheduled walks and after a trigger action changes terrain, so
    /// later roots observe the current world rather than an earlier phase.</summary>
    public IReadOnlyList<RoomInstance>? Rooms { get; set; }

    /// <summary>Every record the walk resolved this turn, or null when reach tracking is
    /// off. Off by default: the simulation runs this every turn and does not need it, and
    /// the set costs an allocation and a hash per record. `dk2tools` turns it on.</summary>
    public HashSet<ushort>? Reached { get; set; }

    /// <summary>Conditions the walk reached and that answered <b>false</b>, tracked
    /// alongside <see cref="Reached"/>. Their subtrees are the largest reason a shipped
    /// record never runs, and no dispatcher arm opens them — only a world in which
    /// something happens does.</summary>
    public HashSet<ushort>? Unsatisfied { get; set; }

    public List<BlockedTrigger> Blocked { get; }
    public List<BlockedTrigger> Partial { get; }
    public List<BlockedTrigger> Assumed { get; }
    public List<BlockedTrigger> Unhandled { get; }
    public List<BlockedTrigger> CreatureActions { get; }

    public TriggerRunResult Result()
    {
        return new TriggerRunResult(Blocked, Partial, Assumed, Unhandled, Reached, Unsatisfied, CreatureActions);
    }
}

/// <summary>Walks every level trigger root once a game turn — world, 24 parties, action
/// points, creatures and players — performing supported actions and accounting for the rest.</summary>
/// <remarks>
/// <para>Rule: a record runs only while its active bit is set; a child chain is entered
/// only on success; the next sibling is visited either way; a condition passes its own
/// repeat to its children, an action the inherited one, and inherited 1 retires a
/// successful action. The player walker is the same shape — trigger-walkers.md.</para>
/// <para>Gaps are counted, not hidden, and which list one lands in follows DK2's own
/// answer: <see cref="TriggerRunResult.Partial"/>, <see cref="TriggerRunResult.Blocked"/>,
/// <see cref="TriggerRunResult.Unhandled"/>, <see cref="TriggerRunResult.Assumed"/>
/// (ADR-0107).</para>
/// </remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/trigger-walkers.md")]
public sealed class TriggerExecutor
{
    private readonly TriggerTree? _tree;
    private readonly TriggerState _state;
    private readonly WorldState? _world;
    private readonly GameDatabase? _database;
    private readonly SimRandom? _rng;
    private readonly TriggerAreaRoot[] _areaRoots = [];
    private TriggerRun? _turnRun;
    private bool _roomsWalked;   // the player roots come after the turn's room walk

    /// <summary>Builds an executor over <paramref name="tree"/>.</summary>
    /// <param name="world">The world whose action points carry the area roots, and whose
    /// tiles the area conditions measure. Without it no action-point tree is walked —
    /// which is what every caller that has no map wants.</param>
    /// <param name="database">Terrain definitions, for the two area conditions that read
    /// a terrain flag.</param>
    /// <summary>Records every record each turn's walk resolved, for
    /// <see cref="TriggerReach"/>. Off by default — see <see cref="TriggerRun.Reached"/>.
    /// </summary>
    public bool TrackReach { get; set; }

    /// <summary>Where actions 24, 31 and 38 send what they ask of the player's view. Observation
    /// only, like an event sink: nothing here reads a request back.</summary>
    internal Action<ScriptedViewRequest>? ViewRequested { get; set; }
    internal Action<string, ViewEffectRequest>? EffectRequested { get; set; }
    /// <summary>The running game's context, for an action that runs a game routine needing one
    /// (action 49's room handover requests its effects and re-banks a Treasury through it).
    /// Null outside a <see cref="GameSimulation"/>: those effects are then not requested.</summary>
    internal SimulationContext? Context { get; set; }
    internal Action<string, ThingSoundRequest>? SoundRequested { get; set; }

    public TriggerExecutor(
        TriggerTree tree,
        TriggerState state,
        WorldState? world = null,
        GameDatabase? database = null,
        SimRandom? rng = null,
        bool levelStart = true)
    {
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _world = world;
        _database = database;
        _rng = rng;
        _state.InitializeRecords(tree.Records);
        // The party sweep, the creature roots' repeat snapshots and event 3 are the level
        // initialiser's; a restored world already holds their results and whatever the level did
        // since (an armed party, a repeat taken mid-play, a flag written after). DK2's restore
        // holds world +0x7239 bit 0x40 across 0x0050B5B0, which skips the sweep (0x0050C280) and
        // event 3 (0x0050BCC4).
        if (levelStart)
        {
            DisablePartySubtrees();
        }

        if (world is not null && database is not null)
        {
            _areaRoots = BuildAreaRoots(world);
            if (levelStart)
            {
                AttachCreatureRoots(world);
            }
            // The level initialiser 0x0050B5B0 fires event 3 for every creature it places.
            if (levelStart)
            {
                foreach (CreatureState creature in world.Creatures.ToArray())
                {
                    FireCreatureEvent(creature, CreatureTriggerEvent.Created, currentTick: 0);
                }
            }
        }
    }

    /// <summary>DK2's creature event filter <c>0x0049AA30(creature, type, 0, 0)</c>: from the
    /// creature's root, along the top-level sibling chain only, every <b>active</b> record of the
    /// event's type has its children walked with the record's own repeat byte — the condition itself
    /// is never evaluated, its occurrence being the event. A negative (action) id ends the scan. The
    /// child walker <c>0x0049A980</c> returns 0 on every path, so the filter's repeat decrement
    /// (<c>0x00508640</c>) is never reached; nothing is decremented here either.</summary>
    public void FireCreatureEvent(CreatureState creature, CreatureTriggerEvent type, int currentTick)
    {
        if (_tree is null || creature.TriggerId == 0)
        {
            return;
        }

        var run = new TriggerRun(currentTick) { Creature = creature, Player = creature.OwnerPlayerId };
        FireEvent(unchecked((short)creature.TriggerId), (byte)type, TriggerContext.Creature, run, null);
    }

    /// <summary>DK2's player event filter <c>0x004C7A50(player, type, targetType, targetId)</c>, the
    /// same scan from the player's root. Type 53 alone reads the pair: its record's first two body
    /// bytes must equal <paramref name="targetType"/> and <paramref name="targetId"/>.</summary>
    public void FirePlayerEvent(
        PlayerId playerId, PlayerTriggerEvent type, int currentTick, byte targetType = 0, byte targetId = 0)
    {
        if (_tree is null)
        {
            return;
        }

        foreach (TriggerPlayerRoot root in _tree.PlayerRoots)
        {
            if (root.PlayerId != playerId || root.TriggerId == 0)
            {
                continue;
            }

            var run = new TriggerRun(currentTick) { Player = playerId };
            (byte, byte)? pair = type == PlayerTriggerEvent.GuiButtonPressed ? (targetType, targetId) : null;
            FireEvent(unchecked((short)root.TriggerId), (byte)type, TriggerContext.Player, run, pair);
            return;
        }
    }

    private void FireEvent(short id, byte type, TriggerContext context, TriggerRun run, (byte Type, byte Id)? pair)
    {
        while (id > 0)
        {
            TriggerRecord record = _tree!.Resolve(id)
                ?? throw new InvalidDataException("No tag 213 trigger records exist.");
            if (record.Type == type && _state.IsRecordActive(record) && PairMatches(record, pair))
            {
                Walk(unchecked((short)record.ChildTriggerId), _state.RecordRepeat(record), context, run);
            }

            id = unchecked((short)record.NextTriggerId);
        }
    }

    private static bool PairMatches(TriggerRecord record, (byte Type, byte Id)? pair)
    {
        return pair is null
        || (record.Parameters.TryGetValue("TargetType", out long t) && t == pair.Value.Type
            && record.Parameters.TryGetValue("TargetId", out long i) && i == pair.Value.Id);
    }

    internal TriggerExecutor(TriggerState state)
    {
        _state = state;
    }

    public TriggerTree? Tree
    {
        get
        {
            return _tree;
        }
    }

    /// <summary>Runs one game turn: the world tree's twenty-five roots, then entity roots,
    /// then every player's — the frame's own order (<c>0x0050A75B</c> onward).
    /// </summary>
    /// <remarks>
    /// <para>Rule: the id at <c>+0x7310</c> is walked with the repeat byte at
    /// <c>+0x731A</c>, then each of the twenty-four party slots' non-zero ids <b>with
    /// repeat argument 1</b> (<c>0x0050A760</c>, stride <c>0x208</c>) — the value that
    /// retires a successful action, so a party root's own actions are one-shot.</para>
    /// <para>The party roots are not an optional extra: without them a level arms its
    /// party subtrees through action type 14 and never traverses them. STRONGLY INFERRED
    /// — trigger-tree.md "The walk"; the other three walkers, trigger-walkers.md.</para>
    /// </remarks>
    public TriggerRunResult Run(int currentTick)
    {
        BeginTurn(new GameTick(currentTick));
        CreatureState[] creatures = _world?.Creatures.ToArray() ?? [];
        for (int i = creatures.Length - 1; i >= 0; i--)
        {
            RunCreature(creatures[i]);
        }

        RunAreas();
        RunPlayers();
        return EndTurn();
    }

    internal void BeginTurn(GameTick gameTurn)
    {
        var run = new TriggerRun(unchecked((int)gameTurn.Value))
        {
            Reached = TrackReach ? [] : null,
            Unsatisfied = TrackReach ? [] : null,
        };
        _turnRun = run;
        if (_tree is null)
        {
            return;
        }

        Walk(unchecked((short)_tree.RootTriggerId), _tree.RootRepeat, TriggerContext.World, run);
        foreach (TriggerPartySlot slot in _tree.Parties)
        {
            if (slot.TriggerId != 0)
            {
                Walk(unchecked((short)slot.TriggerId), 1, TriggerContext.World, run);
            }
        }
    }

    internal void RunCreature(CreatureState creature)
    {
        if (_tree is null || _turnRun is not { } run
            || creature.TriggerId == 0 || creature.Dk2StateId == CreatureStateMachine.NoState)
        {
            return;
        }

        run.Rooms = null;
        run.Creature = creature;
        run.Player = creature.OwnerPlayerId;
        Walk(unchecked((short)creature.TriggerId), creature.TriggerRepeat, TriggerContext.Creature, run);
        run.Creature = null;
        run.Player = null;
    }

    internal void RunAreas()
    {
        if (_tree is null || _turnRun is not { } run)
        {
            return;
        }

        run.Rooms = null;
        for (int i = _areaRoots.Length - 1; i >= 0; i--)
        {
            TriggerAreaRoot root = _areaRoots[i];
            run.Area = root.Point;
            Walk(unchecked((short)root.Point.TriggerId), root.Repeat, TriggerContext.Area, run);
        }
        run.Area = null;
    }

    internal void RunPlayers()
    {
        if (_tree is null || _turnRun is not { } run)
        {
            return;
        }

        run.Rooms = null;
        _roomsWalked = true;
        foreach (TriggerPlayerRoot root in _tree.PlayerRoots)
        {
            TriggerRecord? record = _tree.ResolveCondition(root.TriggerId);
            byte repeat = record is null ? (byte)0 : _state.RecordRepeat(record);
            run.Player = root.PlayerId;
            Walk(unchecked((short)root.TriggerId), repeat, TriggerContext.Player, run);
        }
        run.Player = null;
    }

    internal TriggerRunResult EndTurn()
    {
        TriggerRunResult result = (_turnRun ?? throw new InvalidOperationException("No trigger turn is open.")).Result();
        _turnRun = null;
        _roomsWalked = false;   // a HUD button's event comes before the next turn's walk too
        return result;
    }

    /// <summary>Sets or clears the active bit of <paramref name="triggerId"/> <b>and of
    /// every record its chain reaches</b> — DK2's <c>FUN_00519A20</c>, which is the only
    /// caller either active-bit setter has.</summary>
    /// <remarks>
    /// <para>Rule: recurse into <c>ChildTriggerId</c> <b>only for a condition</b>, into
    /// <c>NextTriggerId</c> either way, then apply the flag. Enabling a condition writes
    /// <b>1</b> to its repeat byte and disabling writes 0 (<c>0x00508660</c>); an action's
    /// repeat byte is untouched in both directions (<c>0x00508840</c>).</para>
    /// <para><b>An action's children are not reached</b>, so a subtree under an action
    /// keeps whatever state it had — the quirk that decides how much of a party subtree
    /// comes alive. No visited set, as DK2 has none. trigger-tree.md, "Re-arming".</para>
    /// </remarks>
    public void SetActive(short triggerId, bool active)
    {
        if (triggerId == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(triggerId), triggerId, "Trigger id zero has no record.");
        }

        SetSubtreeActive(triggerId, active);
    }

    /// <summary>Each action point that carries a root, with the repeat byte its frame
    /// would have cached — see <see cref="TriggerAreaRoot"/>.</summary>
    private TriggerAreaRoot[] BuildAreaRoots(WorldState world)
    {
        return [.. world.ActionPoints
        .Where(point => point.TriggerId != 0)
        .Select(point => new TriggerAreaRoot(
            point, _tree!.ResolveCondition(point.TriggerId)?.RepeatCount ?? 0))];
    }

    /// <summary>Models the creature root setter at <c>0x0049A950</c>: attach the id,
    /// resolve it in the condition array regardless of sign, and snapshot byte
    /// <c>+0x0F</c> beside the creature for later frame calls.</summary>
    private void AttachCreatureRoots(WorldState world)
    {
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.TriggerId == 0)
            {
                continue;
            }

            creature.TriggerRepeat = _tree!.ResolveCondition(creature.TriggerId)?.RepeatCount ?? 0;
        }
    }

    /// <summary><c>0x0049A950</c> during play: store the root and, when non-zero, snapshot the
    /// resolved record's current repeat byte; a zero root leaves the old snapshot.</summary>
    internal void AttachCreatureRoot(CreatureState creature, ushort triggerId)
    {
        creature.TriggerId = triggerId;
        if (triggerId != 0 && _tree?.ResolveCondition(triggerId) is { } record)
        {
            creature.TriggerRepeat = _state.RecordRepeat(record);
        }
    }

    private void SetSubtreeActive(ushort triggerId, bool active)
    {
        SetSubtreeActive(unchecked((short)triggerId), active);
    }

    private void SetSubtreeActive(short id, bool active)
    {
        if (id == 0)
        {
            return;
        }

        TriggerRecord record = _tree!.Resolve(id)
            ?? throw new InvalidDataException($"No tag {(id > 0 ? 213 : 214)} trigger records exist.");

        if (record.Tag == 213)
        {
            SetSubtreeActive(unchecked((short)record.ChildTriggerId), active);
        }

        SetSubtreeActive(unchecked((short)record.NextTriggerId), active);

        _state.SetRecordActive(
            record, active, record.Tag == 213 ? (active ? (byte)1 : (byte)0) : null);
    }

    /// <summary>The level initialiser's opening move: every party subtree starts
    /// <b>disabled</b>.</summary>
    /// <remarks>
    /// <para>Rule: per slot, disable the sixteen member subtrees and then the party's own
    /// (<c>0x0050C289</c>–<c>0x0050C2D9</c>), <b>gating on nothing but a non-zero id</b>.
    /// Without it a party root would run from turn 1 and every level would open by
    /// executing script only action type 14 is supposed to reach.</para>
    /// <para>The sweep is skipped when bit <c>0x40</c> of <c>+0x7239</c> is set
    /// (<c>0x0050C280</c>): a save-game restore holds it across the initialiser (Q241). Ours runs
    /// it for a new level and skips it on a <see cref="WorldSnapshot"/> restore (ADR-0550).</para>
    /// </remarks>
    private void DisablePartySubtrees()
    {
        foreach (TriggerPartySlot slot in _tree!.Parties)
        {
            foreach (TriggerPartyMember member in slot.Members)
            {
                SetSubtreeActive(member.TriggerId, active: false);
            }

            SetSubtreeActive(slot.TriggerId, active: false);
        }
    }

    private void Walk(short id, byte inheritedRepeat, TriggerContext context, TriggerRun run)
    {
        while (id != 0)
        {
            TriggerRecord record = _tree!.Resolve(id)
                ?? throw new InvalidDataException($"No tag {(id > 0 ? 213 : 214)} trigger records exist.");
            run.Reached?.Add(record.TriggerId);
            bool descend = false;
            byte childRepeat = inheritedRepeat;

            if (_state.IsRecordActive(record))
            {
                if (record.Tag == 213)
                {
                    TriggerConditionResult result = EvaluateCondition(record, context, run);
                    if (result == TriggerConditionResult.NotEvaluated)
                    {
                        run.Blocked.Add(
                            new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
                    }
                    else if (result == TriggerConditionResult.Satisfied)
                    {
                        descend = true;
                        childRepeat = _state.RecordRepeat(record);
                    }
                    else
                    {
                        run.Unsatisfied?.Add(record.TriggerId);
                    }
                }
                else if (RunAction(record, context, run))
                {
                    descend = true;
                    if (inheritedRepeat == 1)
                    {
                        _state.SetRecordActive(record, active: false, repeat: null);
                    }
                }
            }

            if (descend)
            {
                Walk(unchecked((short)record.ChildTriggerId), childRepeat, context, run);
            }

            id = unchecked((short)record.NextTriggerId);
        }
    }

    /// <summary>Evaluates one condition in the context whose walker reached it.</summary>
    /// <remarks>
    /// <para>The creature dispatcher answers its own status types, then delegates to the
    /// owning player's dispatcher; the player's default delegates to the world. Thus types
    /// 1, 2 and 34 still reach the level-global banks. `trigger-walkers.md`.</para>
    /// <para>The area dispatcher (<c>0x004B0D70</c>) delegates the same way, and owns
    /// seven types of its own — <see cref="TriggerAreaConditions"/>.</para>
    /// </remarks>
    private TriggerConditionResult EvaluateCondition(
        TriggerRecord record, TriggerContext context, TriggerRun run)
    {
        if (context == TriggerContext.Area && TriggerAreaConditions.Owns(record.Type))
        {
            return TriggerAreaConditions.Evaluate(record, run.Area!, _world!, _database!);
        }

        if (context == TriggerContext.Creature && CreatureOwnsCondition(record.Type))
        {
            return EvaluateCreatureCondition(record, run.Creature!, _world, _database!);
        }

        if (record.Type is 44 or 45 or 64 && _world is not null)
        {
            return EvaluatePartyCondition(_world, record);
        }

        bool reachesPlayer = context is TriggerContext.Player or TriggerContext.Creature;
        if (!reachesPlayer || !PlayerOwnsCondition(record.Type))
        {
            return TriggerConditionEvaluator.Evaluate(record, _state, run.CurrentTick);
        }

        if (PlayerConditionIsConstantFalse(record.Type))
        {
            return TriggerConditionResult.Unsatisfied;
        }

        // Answered whole, not measured: types 29 and 47 read no Comparison and no Value, so
        // neither can go through the shared compare path below.
        if (record.Type == 47 && _world is not null)
        {
            return Result(KilledBy(record.Parameters, _world, run.Player!.Value));
        }

        if (record.Type == 29 && _world is not null)
        {
            return Result(SpellAvailable(record.Parameters, _world, run.Player!.Value));
        }

        if (record.Type == 73 && _world is not null)
        {
            return Possessing(_world, run.Player!.Value)
                ? TriggerConditionResult.NotEvaluated
                : TriggerConditionResult.Unsatisfied;
        }

        if (_world is not null && _database is not null
            && PlayerCounter(
                record.Type, record.Parameters, _world, _database, run.Player!.Value, run) is int measured)
        {
            return Result(TriggerState.Compare(
                Byte(record.Parameters, "Comparison"),
                measured,
                unchecked((int)record.Parameters["Value"])));
        }

        if (record.Type != 72)
        {
            return TriggerConditionResult.NotEvaluated;
        }

        // 0x004C84B8: false while the camera is on a path (mode 0x12) or in one of its timed
        // moves. The path is modelled (ADR-0496); the moves are not, so a still answer stays
        // an assumption.
        if (_world is not null && _world.HasPlayer(run.Player!.Value)
            && CameraPathRules.Playing(_world.Player(run.Player.Value), _world.CurrentTick))
        {
            return TriggerConditionResult.Unsatisfied;
        }

        run.Assumed.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
        return TriggerConditionResult.Satisfied;
    }

    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/trigger-walkers.md")]
    private static TriggerConditionResult EvaluateCreatureCondition(
        TriggerRecord record, CreatureState creature, WorldState? world, GameDatabase database)
    {
        if (CreatureConditionIsConstantFalse(record.Type))
        {
            return TriggerConditionResult.Unsatisfied;
        }

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        int measured = record.Type switch
        {
            36 => Percent(CreatureDeathRules.HealthField(world, database, definition, creature),
                CreatureLevelRules.MaxHealth(database, definition, creature.Level)),
            37 => Percent(creature.GoldHeld, CreatureLevelRules.MaxGoldHeld(database, definition, creature.Level)),
            49 => creature.Level,
            _ => throw new ArgumentOutOfRangeException(nameof(record), record.Type, null),
        };
        return Result(TriggerState.Compare(
            Byte(record.Parameters, "Comparison"), measured,
            unchecked((int)record.Parameters["Value"])));

        // An unsigned DIV (0x0049AB44, 0x0049ABD2) under a signed compare: a negative health reads as a huge percent.
        static int Percent(int value, int max)
        {
            return unchecked((int)((uint)(value * 100) / (uint)max));
        }
    }

    /// <summary>Creature condition types whose jump-table entries return zero without
    /// reading their bodies. Their event-filter path is separate and out of scope.</summary>
    private static bool CreatureConditionIsConstantFalse(byte type)
    {
        return type is >= 3 and <= 16 or 50 or 54 or 55 or 63 or 65;
    }

    /// <summary>The player quantity a condition type compares, or null for a type whose
    /// arm we cannot answer. Types 19, 24, 25, 27, 28 and 52 walk owned things; type 24 assumes
    /// the room dumper's <c>Size</c> is slab count and uses
    /// <see cref="RoomInstance.TileCount"/>. Type 25's byte overflow is unreachable in
    /// shipped levels and is not modelled; its <c>Comparison == 0</c> availability mode
    /// at <c>0x004C7ECF</c> is declined.
    /// Types 30–32 and 71 read named player dwords, and type 52 walks owned creatures.
    /// See trigger-semantics.md and room-conditions.md.</summary>
    private static int? PlayerCounter(
        byte type,
        IReadOnlyDictionary<string, long> parameters,
        WorldState world,
        GameDatabase database,
        PlayerId playerId,
        TriggerRun run)
    {
        return type switch
        {
            19 => CreatureCount(parameters, world, database, playerId),
            20 => MoodCount(parameters, world, database, playerId, CreatureMood.Content),
            21 => MoodCount(parameters, world, database, playerId, CreatureMood.Angry),
            22 => CreaturesKilledBy(world, playerId, Byte(parameters, "PlayerId")),
            23 => KillsOf(world, playerId, Byte(parameters, "PlayerSlot")),
            24 => Rooms(parameters, world, database, playerId, run).Sum(room => room.TileCount),
            25 when Byte(parameters, "Comparison") != 0 =>
                Rooms(parameters, world, database, playerId, run).Count(),
            27 when Byte(parameters, "Comparison") != 0 => DoorCount(parameters, world, playerId),
            28 when Byte(parameters, "Comparison") != 0 => TrapCount(parameters, world, database, playerId),
            68 => TotalCapacity(parameters, world, database, playerId, run),
            30 => GoldStore.Total(world, playerId),        // +0x7E "Money"
            31 => world.Player(playerId).GoldMined,        // +0x15A "GoldMined"
            32 => world.Player(playerId).Mana,             // +0x82 "CurrentMana"
            52 => LeveledCreatureCount(parameters, world, database, playerId),
            71 => world.Player(playerId).SlapCount,        // +0xEE6 "NumberOfSlaps"
            _ => null,
        };
    }

    /// <summary>Type 22, PLAYER_CREATURES_KILLED (<c>0x004C7D0F</c>): selector 0 is my own dead
    /// (<c>+0x173</c>); player <paramref name="by"/> otherwise, how many of mine it is credited with
    /// (its <c>+0x19E</c> word at my number). A selector naming no player reads 0.</summary>
    private static int CreaturesKilledBy(WorldState world, PlayerId playerId, byte by)
    {
        if (by == 0)
        {
            return world.Player(playerId).Statistics.OwnCreaturesKilled;
        }

        if (!world.HasPlayer(by) || playerId.Value >= KillTally.Length)
        {
            return 0;
        }

        return world.Player(by).Statistics.KillsByVictimOwner[playerId.Value];
    }

    /// <summary>Type 23, PLAYER_KILLS_CREATURES (<c>0x004C7DF0</c>): selector 0 is my non-hero kills of
    /// other owners (<c>+0x146</c>); otherwise my <c>+0x19E</c> word at that player number, which counts
    /// every credited death of its creatures, heroes included.</summary>
    private static int KillsOf(WorldState world, PlayerId playerId, byte of)
    {
        ref PlayerLevelStatistics stats = ref world.Player(playerId).Statistics;
        if (of == 0)
        {
            return stats.EnemyCreaturesKilled;
        }

        return of < KillTally.Length ? stats.KillsByVictimOwner[of] : 0;
    }

    /// <summary>Type 68 (room-conditions.md): the summed <c>TotalCapacity</c> of the keeper's rooms of
    /// <c>RoomId</c> (every owned room when zero), each from <see cref="AutoFurnitureRules.TryTotalCapacity"/>
    /// (<c>0x004E3ED0</c>; the arm <c>0x004C8073</c>). Null, so the condition is not evaluated, when a matching room's
    /// capacity arm is not yet built here (the Portal, Prison and Graveyard, which DK2 stores as 0, 0xFFFF and the
    /// floor-slot count). Level 3's Sentry tutorial starts here: a Workshop's
    /// capacity of at least 1.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-conditions.md")]
    private static int? TotalCapacity(
        IReadOnlyDictionary<string, long> parameters,
        WorldState world,
        GameDatabase database,
        PlayerId playerId,
        TriggerRun run)
    {
        int total = 0;
        foreach (RoomInstance room in Rooms(parameters, world, database, playerId, run))
        {
            if (!AutoFurnitureRules.TryTotalCapacity(world, room, out int capacity))
            {
                return null;
            }

            total += capacity;
        }

        return total;
    }

    private static int DoorCount(
        IReadOnlyDictionary<string, long> parameters, WorldState world, PlayerId playerId)
    {
        byte flags = Byte(parameters, "Flag");
        IEnumerable<DoorState> owned = world.Doors.Where(door => door.PlayerId == playerId);
        if ((flags & 0x08) != 0)
        {
            return owned.Count(door => door.UnderConstruction);
        }

        if ((flags & 0x10) != 0)
        {
            return owned.Count(door => !door.UnderConstruction);
        }

        byte wanted = Byte(parameters, "TargetId");
        return owned.Count(door => wanted == 0 || door.DoorId == wanted);
    }

    /// <summary>The Boulder projectile's shot type, and the Boulder object that rolls
    /// once one is fired. Condition 28 counts a keeper's Boulder traps <b>and</b> the
    /// boulders already in flight, which is the one place a trap count reaches past the
    /// traps themselves (`doors-and-traps.md`). Both ids are the shipped definitions'
    /// own: object 74 is <c>Boulder</c> in <c>objects.md</c>.</summary>
    private const byte BoulderShotTypeId = 26;
    private const byte BoulderObjectId = 74;

    private static int TrapCount(
        IReadOnlyDictionary<string, long> parameters,
        WorldState world,
        GameDatabase database,
        PlayerId playerId)
    {
        byte flags = Byte(parameters, "Flag");
        IEnumerable<TrapState> owned = world.Traps.Where(trap => trap.PlayerId == playerId);
        if ((flags & 0x08) != 0)
        {
            return owned.Count(trap => trap.UnderConstruction);
        }

        if ((flags & 0x10) != 0)
        {
            return owned.Count(trap => !trap.UnderConstruction);
        }

        byte wanted = Byte(parameters, "TargetId");
        int count = owned.Count(trap => wanted == 0 || trap.TrapId == wanted);
        if (wanted != 0
            && database.Traps.TryGetValue(wanted, out TrapDef? trapDefinition)
            && trapDefinition.ShotTypeId == BoulderShotTypeId)
        {
            count += world.Objects.Count(
                item => item.OwnerPlayerId == playerId
                    && item.ObjectTypeId == BoulderObjectId);
        }
        return count;
    }

    /// <summary>The three conditions subtract members from one roster across all spawns.
    /// Lost (44, 0x005185EB) counts every owner's members, dying ones too.
    /// Captured (45, 0x00518690) counts Good's members even while dying.
    /// Missing (64, 0x005187AD) counts non-dying members of every owner.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00518270.md")]
    private static TriggerConditionResult EvaluatePartyCondition(WorldState world, TriggerRecord record)
    {
        byte comparison = Byte(record.Parameters, "Comparison");
        if (comparison is < 1 or > 6)
        {
            return TriggerConditionResult.Unsatisfied;
        }

        byte partyId = Byte(record.Parameters, "PartyId");
        int templates = 0;
        foreach (HeroPartyState party in world.HeroParties)
        {
            if (party.PartyId != partyId)
            {
                continue;
            }

            foreach (HeroPartyMemberState member in party.Members)
            {
                if (member.CreatureId != 0)
                {
                    templates++;
                }
            }

            break;
        }

        int present = 0;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.PartyId != partyId || CreatureDeathRules.IsCorpse(creature))
            {
                continue;
            }

            if (record.Type switch
                {
                    44 => true,
                    45 => creature.OwnerPlayerId == PlayerIds.Good,
                    _ => !CreatureDeathRules.IsDying(creature),
                })
            {
                present++;
            }
        }

        // Repeated spawns can overflow the byte counter. The subtraction itself is signed.
        int difference = templates - unchecked((byte)present);
        return Result(TriggerState.Compare(comparison, difference, unchecked((int)record.Parameters["Value"])));
    }

    /// <summary>Condition type 47 — <b>has this keeper been killed, and by whom</b>
    /// (<c>0x004C7B4B</c>). Not a comparison: the arm returns 0 outright when
    /// <c>KilledByPlayerId</c> is zero, 1 when the record names no player, and otherwise
    /// tests equality itself. So it is answered here and never reaches
    /// <see cref="TriggerState.Compare"/>, whose <c>Comparison</c> byte this type does not
    /// even read.</summary>
    private static bool KilledBy(
        IReadOnlyDictionary<string, long> parameters, WorldState world, PlayerId playerId)
    {
        byte killer = world.Player(playerId).KilledByPlayerId;
        if (killer == 0)
        {
            return false;
        }

        byte wanted = Byte(parameters, "PlayerId");
        return wanted == 0 || killer == wanted;
    }

    /// <summary>Condition type 29 — <b>is this keeper's spell available</b>
    /// (<c>0x004C83C8</c>). Also not a comparison: the arm reads one byte, <c>TargetId</c>,
    /// and returns a bare true or false. Zero asks whether <i>any</i> spell is available,
    /// walking the keeper's spell table at <c>player+0x6E</c>/<c>+0x72</c>; a named id
    /// looks that one up. Both test the state <b>strictly against AVAILABLE (3)</b>, so —
    /// unlike creatures, where <see cref="PortalRules.IsUnlocked"/> also accepts
    /// RESEARCHABLE (2) — a researchable spell does not answer this true. The corpus makes
    /// that distinction load-bearing: 271 shipped kind-5 entries hold 1, and one holds 4.
    /// </summary>
    private static bool SpellAvailable(
        IReadOnlyDictionary<string, long> parameters, WorldState world, PlayerId playerId)
    {
        const int available = 3;
        byte wanted = Byte(parameters, "TargetId");
        return wanted == 0
            ? world.HasAvailability(playerId, AvailabilityKind.Spell, available)
            : world.Availability(playerId, AvailabilityKind.Spell, wanted) == available;
    }

    /// <summary>Condition type 52 — <b>how many of this keeper's creatures have reached
    /// a level</b> (<c>0x004C7E4E</c>). Walks the owned-creature list and counts every
    /// creature whose level is <b>at least</b> the record's, comparing that count against
    /// <c>Value</c>. Workers are excluded, by the same <c>+0x686</c> bit 0 that type 19's
    /// total excludes them by — so an imp never counts however high it is trained.
    /// </summary>
    /// <remarks>The three shipped records all ask "at least": one creature at level 4,
    /// one at 8, and twenty at 2. The threshold is byte 03, which the previous reader
    /// called a player id; the arm compares it against the creature's own level
    /// (<c>+0x403</c>), not against an owner.</remarks>
    private static int LeveledCreatureCount(
        IReadOnlyDictionary<string, long> parameters,
        WorldState world,
        GameDatabase database,
        PlayerId playerId)
    {
        byte level = Byte(parameters, "Level");
        int count = 0;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.OwnerPlayerId != playerId || CreatureDeathRules.IsCorpse(creature))
            {
                continue;
            }

            if (IsWorker(database, creature.CreatureTypeId))
            {
                continue;
            }

            if (creature.Level < level)
            {
                continue;
            }

            count++;
        }

        return count;
    }

    /// <summary>Whether this keeper is possessing a creature — DK2's
    /// <c>player+0x134</c>, which condition type 73 reads before anything else.</summary>
    /// <remarks>The arm's shape is why type 73 is answered here and not through
    /// <see cref="PlayerCounter"/>: on zero it returns false <b>without</b> reading its
    /// comparison or value, and only a keeper who <i>is</i> possessing reaches the compare
    /// — against the possessed creature's <c>+0x488</c>, which is unread (Q279). Nothing
    /// sets the field, so today this is always false and the decline below is unreachable;
    /// it exists so that adding possession turns type 73 into an honest gap rather than a
    /// silent wrong answer.</remarks>
    private static bool Possessing(WorldState world, PlayerId playerId)
    {
        return world.Player(playerId).Possesses;
    }

    /// <summary>Condition type 19 — how many creatures this keeper owns
    /// (<c>0x004C7B9D</c>). <b>The two paths are not the same count</b>: a named type
    /// reads the per-type total, id 0 reads the owned total <i>minus every
    /// worker</i>. So workers are excluded from the total and counted when asked for by
    /// name, which is DK2's asymmetry and not ours. trigger-semantics.md, ADR-0113.
    /// </summary>
    /// <remarks>A creature in the hand stays owned and counts (Q268); a corpse has left the list.</remarks>
    private static int CreatureCount(
        IReadOnlyDictionary<string, long> parameters,
        WorldState world,
        GameDatabase database,
        PlayerId playerId)
    {
        byte wanted = Byte(parameters, "CreatureId");
        if (wanted != 0)
        {
            return PortalRules.CreatureCountOfType(world, playerId, wanted);
        }

        int count = 0;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.OwnerPlayerId != playerId || CreatureDeathRules.IsCorpse(creature)
                || IsWorker(database, creature.CreatureTypeId))
            {
                continue;
            }

            count++;
        }

        return count;
    }

    /// <summary>Condition types 20 and 21 (<c>0x004C7B20</c>, arms 0x14 and 0x15): the player's
    /// creatures, of <c>CreatureId</c> when it is non-zero, that are not workers and whose mood band
    /// (<c>+0x28A</c>, written by <c>Anger_Add</c>) is 0, happy, or 2, angry (Q269, ADR-0372). The
    /// worker test holds even with a type named, unlike type 19.</summary>
    private static int MoodCount(
        IReadOnlyDictionary<string, long> parameters, WorldState world, GameDatabase database,
        PlayerId playerId, CreatureMood mood)
    {
        byte wanted = Byte(parameters, "CreatureId");
        int count = 0;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.OwnerPlayerId != playerId || creature.Dk2StateId == CreatureStateMachine.NoState)
            {
                continue;
            }

            if (wanted != 0 && creature.BaseTypeId != wanted)
            {
                continue;
            }

            CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
            if (((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
            {
                continue;
            }

            if (CreatureAngerRules.MoodOf(definition, creature) == mood)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>Bit 0 of the creature definition's runtime <c>+0x686</c> flag dword,
    /// which is file offset <c>0xEFC</c> — <see cref="CreatureFlags.IsWorker"/>. Imp and
    /// Dwarf are the only two shipped creatures that set it, which is the roster a worker
    /// flag should select.</summary>
    private static bool IsWorker(GameDatabase database, byte creatureTypeId)
    {
        return (database.CreatureById(creatureTypeId).Flags & CreatureFlags.IsWorker) != 0;
    }

    private static IEnumerable<RoomInstance> Rooms(
        IReadOnlyDictionary<string, long> parameters,
        WorldState world,
        GameDatabase database,
        PlayerId playerId,
        TriggerRun run)
    {
        byte roomId = Byte(parameters, "RoomId");
        run.Rooms ??= RoomIndex.Build(world, database);
        return run.Rooms.Where(room =>
            room.OwnerPlayerId == playerId
            && (roomId == 0 || room.Definition.RoomId == roomId));
    }

    private static TriggerConditionResult Result(bool held)
    {
        return held
        ? TriggerConditionResult.Satisfied
        : TriggerConditionResult.Unsatisfied;
    }

    private static byte Byte(IReadOnlyDictionary<string, long> p, string name)
    {
        return checked((byte)p[name]);
    }

    /// <summary>The eight player condition types whose jump-table entry <b>is</b> the
    /// dispatcher's zero-return epilogue (<c>0x004C850C</c>): they read nothing and answer
    /// false. Not the same as declining — this is DK2's answer, so 163 shipped records
    /// leave the blocked census instead of sitting in it as unfinished work.</summary>
    /// <remarks>Type 73 shares the epilogue but not the entry: its arm starts six
    /// instructions earlier at <c>0x004C8500</c> and falls into the zero return only when
    /// the player's <c>+0x134</c> is clear. These eight skip that test.</remarks>
    private static bool PlayerConditionIsConstantFalse(byte type)
    {
        return type is 48 or 53 or (>= 56 and <= 61);
    }

    /// <summary>Runs one action, or answers for one this executor does not perform.</summary>
    /// <remarks>
    /// <para>Rule: whether an action succeeds is decided by the jump table, not by what
    /// its arm does. The world dispatcher has one success exit (<c>0x0051988C</c>) and one
    /// failure exit that prints <c>Unhandled Trigger When</c> (<c>0x00519893</c>); the
    /// player dispatcher's own arms set <c>EAX</c> to 1, but for arm 28, which returns the
    /// creature it made or 0, and the rest delegate to the world one. trigger-semantics.md, "What an arm returns".</para>
    /// <para>So a type nobody has implemented can still return what DK2 returns, and does.
    /// What that buys is the one-shot retire below and an honest census — <b>not</b> reach:
    /// all 5,408 shipped action records are leaves, so no shipped walk has ever descended
    /// past an action (ADR-0107).</para>
    /// </remarks>
    private bool RunAction(TriggerRecord record, TriggerContext context, TriggerRun run)
    {
        // Player-owned implemented arms delegate from a creature with its owner as
        // context. The world dispatcher refuses these types (ADR-0162, ADR-0265).
        if (record.Type is 10 or 11 or 24 or 26 or 28 or 31 or 37 or 38 or 50)
        {
            if (context is TriggerContext.Player or TriggerContext.Creature)
            {
                return ExecuteAction(record, context, run);
            }

            run.Unhandled.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            return false;
        }

        if (context == TriggerContext.Creature && record.Type == 15 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            // The objective is a state move, whose hooks need the world: an executor built without
            // one (a trigger-only test) cannot perform it, as with actions 6 and 28.
            if (_world is null || _database is null)
            {
                return Unperformed(record, context, run.Partial);
            }

            return SetHeroObjective(new StateHookContext(_world, _database, this, EffectRequested, SoundRequested) { Rng = _rng }, record.Parameters, run.Creature);
        }
        if (context == TriggerContext.Creature && record.Type == 20 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            if (_world is null || _database is null)
            {
                return Unperformed(record, context, run.Partial);
            }

            GivePortalGem(_world, _database, run.Creature);
            return true;
        }
        // Action 21 (0x0049ADCF): the creature's owner possesses it. Secret2 and Secret3 start so.
        if (context == TriggerContext.Creature && record.Type == 21 && run.Creature is not null && _world is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            PossessionRules.EnterByTrigger(_world, run.Creature);
            return true;
        }
        // Action 29 (0x0049AE90): one level-scaled HungerFill onto the hunger, no test, returns 1.
        // No shipped trigger carries it.
        if (context == TriggerContext.Creature && record.Type == 29 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            if (_database is null)
            {
                return Unperformed(record, context, run.Partial);
            }

            EatingRules.AddHelpings(_database, run.Creature, helpings: 1);
            return true;
        }
        // Action 30 (0x0049AF08): turn + turns-per-second x Value, modulo 32 bits. That our tick equals
        // the native turn is STRONGLY INFERRED (0048E830.md).
        if (context == TriggerContext.Creature && record.Type == 30 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            run.Creature.StatusFlowerUntilTurn = unchecked((uint)run.CurrentTick
                + (uint)record.Parameters["Value"] * SimulationTiming.OriginalTicksPerGameSecond);
            return true;
        }
        // Action 33 (0x0049AF3D): 0x004887D0(creature, byte 0 != 0, 0), walk on 0 and run on anything
        // else, no other test (0049AC80.md). The call also marks the turn (+0x3BF), but the creature's
        // own tree is walked at the tail of its update (0x0048A49D), after the speed restore, and the
        // next update clears the mark (0x00489619) before its modifiers: the mark shields no move, so
        // only the mode is kept, not SpeedSetTick (speed-set-turn.md). A tree reached by an event fired
        // inside some handler would mark before the restore; that case is unread (one Level9 record).
        if (context == TriggerContext.Creature && record.Type == 33 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            run.Creature.Running = Byte(record.Parameters, "Available") != 0;
            return true;
        }
        // Action 35 (0x0049AC80 case 0x23), byte 0: 0 clears the corpse bit (+0x3E6 0x20), sets
        // 0x40 (counts nothing) and writes health 0 through slot +0x20; the pass after the turn's
        // updates removes it through the death bookkeeping (trigger-action-arms.md, "Action 35's
        // byte 00"). 1 is an ordinary death fall (0x00459560), not built here; anything else does
        // nothing. The arm returns 1 in every case.
        if (context == TriggerContext.Creature && record.Type == 35 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            byte kind = Byte(record.Parameters, "DeathKind");
            if (kind == 1)
            {
                return Unperformed(record, context, run.Partial);
            }

            if (kind == 0)
            {
                run.Creature.CorpseSuppressed = true;
                run.Creature.DeathUncounted = true;
                run.Creature.Health = 0;
            }
            return true;
        }
        if (context == TriggerContext.Creature && record.Type == 42 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            if (_world is null)
            {
                return Unperformed(record, context, run.Partial);
            }

            HeroSlotRules.Mark(_world, run.Creature, unchecked((byte)record.Parameters["TargetId"]));
            return true;
        }
        if (context == TriggerContext.Player && record.Type == 42 && _world is not null && run.Player is PlayerId marked)
        {
            HeroSlotRules.MarkKeeper(_world, marked);
            return true;
        }
        // Creature action 43 (0x0049B0DE): game action 4 to the creature's tile, handed straight to
        // World_DispatchAction, whose view observer runs the camera glide (0x00442650) with no
        // owner or local-player test, so any creature's tree moves the viewer's camera (ADR-0768).
        if (context == TriggerContext.Creature && record.Type == 43 && run.Creature is not null)
        {
            run.CreatureActions.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
            var tile = new TilePos((run.Creature.PosX >> 12) & 0xFFFF, (run.Creature.PosY >> 12) & 0xFFFF);
            ViewRequested?.Invoke(new ScriptedViewRequest(ScriptedViewKind.CameraMove, PlayerIds.Unowned, 0, tile, false));
            return true;
        }
        if (context == TriggerContext.Creature && CreatureOwnsAction(record.Type))
        {
            return Unperformed(record, context, run.Partial);
        }

        if (context == TriggerContext.Creature && PlayerOwnsAction(record.Type))
        {
            return Unperformed(record, context, run.Partial);
        }

        if (context == TriggerContext.Player && PlayerOwnsAction(record.Type))
        {
            return Unperformed(record, context, run.Partial);
        }

        if (Performs(record.Type))
        {
            return ExecuteAction(record, context, run);
        }

        if (WorldActionSucceeds(record.Type))
        {
            return Unperformed(record, context, run.Partial);
        }

        run.Unhandled.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
        return false;
    }

    /// <summary>Creature action 15 (<c>0x0049ACC1</c>): a Good creature's standing job. Anyone
    /// else, a keeper-bound creature (Prison, Torture or Combat Pit, word <c>+0x3CB</c>)
    /// or a dying creature (body bit 21) is left alone, and the action succeeds anyway.
    /// Otherwise <c>0x0048BE20</c> stores the triple: the objective, the named player (objectives
    /// 22 and 23 keep the creature's own), the action point; then state 1 (<c>0x0048AD30</c>).</summary>
    private static bool SetHeroObjective(in StateHookContext hooks, IReadOnlyDictionary<string, long> p, CreatureState creature)
    {
        if (creature.OwnerPlayerId != PlayerIds.Good || PrisonRules.HasKeeperBinding(creature)
            || CreatureDeathRules.IsDying(creature))
        {
            return true;
        }

        byte objective = Byte(p, "ObjectiveType");
        if (objective is not (22 or 23))
        {
            creature.GoodJobPlayerId = Byte(p, "PlayerId");
        }

        creature.GoodJob = (JobType)objective;
        creature.GoodJobActionPointId = unchecked((int)p["ActionPointId"]);
        CreatureStateMachine.TrySetState(hooks, creature, CreatureStateMachine.Idle);
        return true;
    }

    /// <summary>Actions 24, 26, 31 and 38, whose effect is on the keeper's own view. DK2 runs 26
    /// (<c>0x004C86CF</c>), 31 (<c>0x004C886E</c>) and 38 (<c>0x004C8955</c>) only for its local
    /// player; here every
    /// keeper's request is sent and the view keeps its own (camera-paths.md section 6).
    /// Action 24 also retains a message unless SpeakOnly is set. Every arm returns 1.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/camera-paths.md")]
    private bool RequestView(TriggerRecord record, TriggerContext context, TriggerRun run)
    {
        IReadOnlyDictionary<string, long> p = record.Parameters;
        if (_world is null || _database is null || run.Player is not PlayerId player || !_world.HasPlayer(player))
        {
            return Unperformed(record, context, run.Partial);
        }

        ref PlayerState keeper = ref _world.Player(player);
        switch (record.Type)
        {
            case 31:
            {
                ActionPointState? point = _world.ActionPoints.FirstOrDefault(a => a.Id == Byte(p, "ActionPointId"));
                if (point is null)
                    {
                        return true;
                    }

                    int pathId = Byte(p, "PathId");
                if (!CameraPathRules.TryStart(_database, ref keeper, Possessing(_world, player), pathId, _world.CurrentTick))
                    {
                        return true;
                    }

                    var centre = new TilePos((point.StartX + point.EndX) / 2, (point.StartY + point.EndY) / 2);
                ViewRequested?.Invoke(new ScriptedViewRequest(
                    ScriptedViewKind.CameraPath, player, pathId, centre, Byte(p, "Available") != 0,
                    _world.CurrentTick.Value));
                return true;
            }
            case 26:
            {
                // Game action 4 to the point's centre: a glide of at most 500 ms, which condition
                // 72 also waits for and which is not modelled here (camera-paths.md section 8).
                ActionPointState? point = _world.ActionPoints.FirstOrDefault(a => a.Id == Byte(p, "ActionPointId"));
                if (point is not null)
                    {
                        ViewRequested?.Invoke(new ScriptedViewRequest(ScriptedViewKind.CameraMove, player, 0,
                        new TilePos((point.StartX + point.EndX) / 2, (point.StartY + point.EndY) / 2), false));
                    }

                    return true;
            }
            case 38:
                ViewRequested?.Invoke(new ScriptedViewRequest(
                    ScriptedViewKind.Letterbox, player, 0, default, Byte(p, "Available") == 1));
                return true;
            default:
                // Message_Post returns before the speech when the recipient's +0x19A, our
                // Status, is set (trigger-action-arms.md, Q227).
                if (keeper.Status == 0)
                {
                    if (Byte(p, "SpeakOnly") == 0)
                    {
                        _world.Messages.Post(_world, player.Value, PlayerMessageKind.ScriptedSpeech,
                            unchecked((int)p["SpeechId"]), 0);
                    }

                    ViewRequested?.Invoke(new ScriptedViewRequest(
                        ScriptedViewKind.Speech, player, unchecked((int)p["SpeechId"]), default, false));
                }
                return true;
        }
    }

    /// <summary>The Portal Gem's object id, the type creature action 20 always makes.</summary>
    public const byte PortalGemObjectId = 28;

    /// <summary>Creature action 20 (<c>0x0049AC80</c> arm <c>0x14</c>): a Portal Gem is made at the
    /// creature's point (<c>+0x1A</c> to <c>Object_Create</c>, <c>0x0049AD7D</c>), owned by its keeper,
    /// and handed to it (<c>0x0048B350</c>, which never moves it); then <c>+0x92</c> bit 2 is set. The
    /// object type is fixed and the action's byte is not read. The hand-over refuses a creature already
    /// carrying something, which leaves the gem on the floor, but the bit is set either way. Level 1
    /// gives its Lord of the Land the gem this way (trigger 85); his death drops it on his tile's
    /// centre (<see cref="ObjectCarryRules.Drop"/>), where the finale finds it.</summary>
    public static void GivePortalGem(WorldState world, GameDatabase database, CreatureState creature)
    {
        ObjectState gem = world.SpawnObject(database, PortalGemObjectId,
            new PlayerId(creature.OwnerPlayerId), (creature.Tile.Y * world.Width) + creature.Tile.X);
        gem.PosX = creature.PosX;
        gem.PosY = creature.PosY;
        gem.PosZ = creature.PosZ;
        if (creature.CarriedObjectId < 0)
        {
            ObjectCarryRules.PickUp(creature, gem);
        }

        creature.GemCarrier = true;
    }

    private static bool Unperformed(
        TriggerRecord record, TriggerContext context, List<BlockedTrigger> partial)
    {
        partial.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
        return true;
    }

    /// <summary>Whether the world action dispatcher (<c>0x00518AD0</c>) reaches its
    /// success exit for a type. Read off its own tables: a byte table at
    /// <c>0x00519930</c> indexed by <c>type - 1</c>, a jump table at <c>0x005198C4</c>,
    /// and a range check that sends type 0 and anything past 51 to the failure exit with
    /// the other 25.</summary>
    private static bool WorldActionSucceeds(byte type)
    {
        return type switch
        {
            < 1 or > 51 => false,
            3 or 15 or 24 => false,
            >= 10 and <= 13 => false,
            >= 19 and <= 21 => false,
            >= 26 and <= 31 => false,
            >= 33 and <= 38 => false,
            42 or 43 or 50 => false,
            _ => true,
        };
    }

    /// <summary>The 30 condition types the player dispatcher computes itself
    /// (<c>0x004C7B20</c>, base 19, range <c>0x37</c>). Everything else it delegates.
    /// </summary>
    private static bool PlayerOwnsCondition(byte type)
    {
        return type switch
        {
            >= 19 and <= 33 => true,
            47 or 48 or 52 or 53 => true,
            >= 56 and <= 61 => true,
            68 or 71 or 72 or 73 or 74 => true,
            _ => false,
        };
    }

    /// <summary>The 13 action types the player dispatcher computes itself
    /// (<c>0x004C8620</c>, base 10, range <c>0x28</c>). Note 7, 8 and 14 are <b>not</b>
    /// among them — they fall below the base and reach the world dispatcher.</summary>
    private static bool PlayerOwnsAction(byte type)
    {
        return type switch
        {
            10 or 11 or 31 or 34 or 37 or 38 or 42 or 50 => true,
            >= 24 and <= 28 => true,
            _ => false,
        };
    }

    /// <summary>The creature condition dispatcher computes three per-instance counters
    /// and gives its constant-false event types an answer of its own.</summary>
    private static bool CreatureOwnsCondition(byte type)
    {
        return CreatureConditionIsConstantFalse(type) || type is 36 or 37 or 49;
    }

    /// <summary>The ten action types owned by the creature dispatcher
    /// (<c>0x0049AC80</c>, base 15, range <c>0x1C</c>). Every other type delegates
    /// to the owning player's dispatcher, whose default delegates to the world.</summary>
    private static bool CreatureOwnsAction(byte type)
    {
        return type switch
        {
            15 or 20 or 21 or 29 or 30 or 33 or 35 or 36 or 42 or 43 => true,
            _ => false,
        };
    }

    /// <summary>Whether this executor carries out an action type. Of these only action 22,
    /// the terrain change, and action 49, the room handover, invalidate
    /// <see cref="TriggerRun.Rooms"/>; each scheduled walk also clears that cache as it starts,
    /// after intervening simulation work.</summary>
    public static bool Performs(byte type)
    {
        return type is 1 or 2 or 6 or 7 or 8 or 9 or 10 or 11 or 14 or 16 or 17 or 18 or 22 or 23 or 28 or 32 or 37 or 44 or 45 or 46 or 47 or 49 or 50 or 51;
    }

    private bool ExecuteAction(TriggerRecord record, TriggerContext context, TriggerRun run)
    {
        IReadOnlyDictionary<string, long> p = record.Parameters;
        List<BlockedTrigger> partial = run.Partial;
        if (record.Type == 9)
        {
            var target = new HudFlashTarget((ushort)(Byte(p, "TargetCategory") | Byte(p, "TargetId") << 8));
            var flash = new HudFlashRequest(target, unchecked((uint)p["DurationSeconds"]), Byte(p, "Available") != 0);
            ViewRequested?.Invoke(new ScriptedViewRequest(ScriptedViewKind.FlashButton,
                PlayerIds.Unowned, 0, default, false, FlashButton: flash));
            return true;
        }
        if (record.Type == 16)
        {
            if (_world is null)
            {
                return Unperformed(record, context, partial);
            }

            // Seconds in the file, scaled by the loader as type 23's is.
            short authored = unchecked((short)SimulationTiming.TicksFromSeconds((int)p["Value"]));
            short durationTicks = Byte(p, "Available") == 0 ? (short)0 : authored == 0 ? (short)-1 : authored;
            _world.TileHighlights.Set(_world, new ActionPointId(Byte(p, "ActionPointId")), durationTicks);
            return true;
        }
        if (record.Type == 17)
        {
            if (_world is null || _database is null)
            {
                return Unperformed(record, context, partial);
            }

            ActionPointState? point = _world.ActionPoints.FirstOrDefault(a => a.Id == Byte(p, "ActionPointId"));
            if (point is not null)
            {
                DiscoveryRules.Rectangle(_world, _database, point, explored: Byte(p, "Available") == 0);
            }

            return true;
        }
        if (record.Type == 28)
        {
            if (_world is null || _database is null || run.Player is not PlayerId player)
            {
                return Unperformed(record, context, partial);
            }

            // 0x004C8851 returns what 0x004DC8F0 returns: the creature, or 0 with no Portal or a refused creation,
            // and the walker leaves a failed action armed to run again (Q945).
            return PortalRules.CreateScriptedArrival(new StateHookContext(_world, _database, this, EffectRequested, SoundRequested) { Rng = _rng }, player,
                Byte(p, "CreatureId"), Byte(p, "Level")) is not null;
        }
        if (record.Type is 24 or 26 or 31 or 38)
        {
            return RequestView(record, context, run);
        }

        if (record.Type == 37)
        {
            // 0x004C892D: body byte 0 zero clears PortalsOpen (player +0x76 bit 10), anything
            // else sets it. Level 2 closes its portals for the scripted Warlock (ADR-0314).
            if (_world is null || run.Player is not PlayerId player)
            {
                return Unperformed(record, context, partial);
            }

            _world.Player(player).PortalsClosed = Byte(p, "Available") == 0;
            return true;
        }
        if (record.Type == 6)
        {
            if (_world is null)
            {
                return Unperformed(record, context, partial);
            }

            byte kind = Byte(p, "AvailabilityKind");
            if (kind is >= 1 and <= 5)
            {
                _world.SetAvailability(
                    Byte(p, "PlayerId"), (AvailabilityKind)kind, Byte(p, "TypeId"),
                    Byte(p, "Available") == 0 ? 1 : 3);
            }

            return true;
        }
        if (record.Type == 8)
        {
            _state.StartTimer(checked((byte)p["TimerId"]), run.CurrentTick);
            return true;
        }
        if (record.Type is 10 or 11)
        {
            if (_world is null || run.Player is not PlayerId player)
            {
                return Unperformed(record, context, partial);
            }

            VerdictRules.End(_world, _database!, player, record.Type == 10 ? PlayerStatus.Won : PlayerStatus.Lost);
            return true;
        }
        if (record.Type == 23)
        {
            // 0x0051916F: the Value dword into world+0x72AA; the timer id byte is not read. The file holds seconds: the
            // loader scales the dword in place by variable 19 for action types 16 and 23 (0x0050C33D-0x0050C350).
            _state.LevelTimeLimit = SimulationTiming.TicksFromSeconds(unchecked((int)p["Value"]));
            return true;
        }
        if (record.Type == 47)
        {
            // 0x005197B1: world slot +0x378, which stores the byte at world+0x72BC.
            _state.SpecialInfoNextRoomTypeId = Byte(p, "TargetId");
            return true;
        }
        if (record.Type == 46)
        {
            // 0x00519755: byte 0 zero clears the Current Holder; otherwise the one-based tile at
            // (PosX, PosY) names it as its owner, and a tile off the map fails the action.
            if (Byte(p, "Available") == 0)
            {
                _state.SpecialInfoPlayerId = 0;
                return true;
            }
            if (_world is null)
            {
                return Unperformed(record, context, partial);
            }

            int x = unchecked((int)p["PosX"]) - 1, y = unchecked((int)p["PosY"]) - 1;
            if (!_world.Contains(x, y))
            {
                return false;
            }

            _state.SpecialInfoPlayerId = _world.Tile(x, y).OwnerPlayerId;
            return true;
        }
        if (record.Type == 50)
        {
            // 0x004C8A25: world slot +0x370 stores the second dword whole as MaximumSlaps.
            _state.MaximumSlaps = unchecked((int)p["Value"]);
            return true;
        }
        if (record.Type == 51)
        {
            // 0x0051986C: byte 0 equal to 1 sets world +0x72A1 bit 2, anything else clears it;
            // the timer speech (0x004B9740) reads it. On by default (ADR-0767).
            _state.SetTimerSpeechEnabled(Byte(p, "Available") == 1);
            return true;
        }
        if (record.Type == 44)
        {
            _state.SetCreatureAngerEnabled(Byte(p, "Available") == 1);
            return true;
        }
        if (record.Type == 45)
        {
            _state.SetNotificationsEnabled(Byte(p, "Available") == 1);
            return true;
        }
        if (record.Type == 18)
        {
            // 0x00519376: body byte 2 zero makes the two players allies, anything else breaks the
            // alliance; both players' bytes at +0x1AE are written and the action succeeds. Level
            // 11A allies Raksha with the other three keepers on its first turn. A player the level
            // lacks is written nowhere here; what DK2's arithmetic hits then is unread.
            if (_world is null)
            {
                return Unperformed(record, context, partial);
            }

            var one = new PlayerId(Byte(p, "PlayerOneId"));
            byte two = Byte(p, "PlayerTwoId");
            if (one.Value < 8 && two < 8 && _world.HasPlayer(one) && _world.HasPlayer(new PlayerId(two)))
            {
                _world.SetAllied(one, two, Byte(p, "Available") == 0);
            }

            return true;
        }
        if (record.Type == 1)
        {
            return CreateCreature(record, context, p, run);
        }

        if (record.Type == 2)
        {
            return CreateObject(record, context, p, partial);
        }

        if (record.Type == 49)
        {
            return ChangeRoomOwner(record, context, p, run);
        }

        if (record.Type == 14)
        {
            return CreateParty(record, context, p, run);
        }

        if (record.Type == 22)
        {
            return AlterTerrain(record, context, p, run);
        }

        if (record.Type == 32)
        {
            return CollapseGate(record, context, p, run);
        }

        if (record.Type != 7)
        {
            throw new ArgumentException($"Action type {record.Type} has no arm here.", nameof(record));
        }

        byte modeByte = checked((byte)p["Flag"]);
        int operand = unchecked((int)(uint)p["Value"]);
        if ((modeByte & 0x02) == 0)
        {
            operand = _state.Read(unchecked((byte)operand));
        }

        FlagWriteMode mode = (modeByte & 0x08) != 0
            ? FlagWriteMode.Assign
            : (modeByte & 0x10) != 0 ? FlagWriteMode.Add : FlagWriteMode.Subtract;
        _state.Write(checked((byte)p["FlagId"]), mode, operand);
        return true;
    }

    /// <summary>World action 49 (arm <c>0x005197F7</c>): the room at the one-based tile (PosX, PosY)
    /// passes to player byte 1 through <c>Room_TransferOwnership</c> (<c>0x004E5650</c>, called
    /// directly at <c>0x00519860</c>), not the health applier, so the room keeps its damage. A tile
    /// with no room, or a room the player already owns, is left alone; the action succeeds either
    /// way. DK2 does not test that the player exists; ours skips one the level lacks, and a tile off
    /// the map. Level 17 hands one room to three keepers in turn (ADR-0760).</summary>
    private bool ChangeRoomOwner(
        TriggerRecord record, TriggerContext context, IReadOnlyDictionary<string, long> p, TriggerRun run)
    {
        if (_world is null || _database is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        int x = unchecked((ushort)p["PosX"]) - 1, y = unchecked((ushort)p["PosY"]) - 1;
        var player = new PlayerId(Byte(p, "PlayerId"));
        if (!_world.Contains(x, y) || !_world.HasPlayer(player))
        {
            return true;
        }

        if (RoomIndex.RoomAt(_world, _database, (y * _world.Width) + x) is not { } room
            || room.OwnerPlayerId == player)
        {
            return true;
        }

        RoomHealthRules.TransferOwnership(_world, _database, room, player, Context, _roomsWalked);
        run.Rooms = null;
        return true;
    }

    /// <summary>World action 2 (arm <c>0x00518E92</c>): an object of type byte 0 for player byte 1 at
    /// the centre of the zero-based tile in the dword at +4, at its floor height (<c>0x004545C0</c>),
    /// through <c>Object_Create</c>, whose result is ignored, so an undefined type makes nothing. The
    /// shipped records make the Portal Gem of Levels 15A and 18-20 (ADR-0748). The player byte stands
    /// for its TagId (Q305). DK2 does not test the tile; ours skips one off the map.</summary>
    private bool CreateObject(
        TriggerRecord record, TriggerContext context, IReadOnlyDictionary<string, long> p, List<BlockedTrigger> partial)
    {
        if (_world is null || _database is null)
        {
            return Unperformed(record, context, partial);
        }

        int x = unchecked((ushort)p["PosX"]), y = unchecked((ushort)p["PosY"]);
        byte objectTypeId = Byte(p, "ObjectId");
        if (!_world.Contains(x, y) || _database.ObjectById(objectTypeId) is null)
        {
            return true;
        }

        ObjectState thing = _world.SpawnObject(_database, objectTypeId, new PlayerId(Byte(p, "PlayerId")), (y * _world.Width) + x);
        thing.PosX = CreatureState.CentreOf(x);
        thing.PosY = CreatureState.CentreOf(y);
        thing.PosZ = EggLaunchRules.FloorHeight(_world, _database, new Fp32(thing.PosX), new Fp32(thing.PosY));
        return true;
    }

    /// <summary>Action type 1 — put one creature on the map (ADR-0137).</summary>
    /// <remarks>
    /// <para>From the world arm <c>0x00518B12</c>. <b>The coordinates are zero-based</b>,
    /// where type 22's are one-based: nothing decrements them before <c>FUN_00519B20</c>
    /// makes each a tile centre. <c>Level</c> is one-based and applied by repetition — the
    /// arm calls the level-up routine <c>0x0048B120</c> <c>Level - 1</c> times, so 0 and 1 both leave a
    /// level-1 creature.</para>
    /// <para>The <c>Flag</c> byte follows (<c>0x00518BDB</c>-<c>0x00518C59</c>): bits 0 and 3 to 7 land on
    /// the creature's own <c>Flags</c>, bit 0 is also <c>DestroysRooms</c> and bit 2 <c>DieInstantly</c>;
    /// bit 1 is never read. Bit 7 then lays the creature down
    /// (<see cref="Systems.CreatureHealthSystem.ArriveCollapsed"/>).</para>
    /// </remarks>
    private bool CreateCreature(
        TriggerRecord record, TriggerContext context,
        IReadOnlyDictionary<string, long> p, TriggerRun run)
    {
        if (_world is null || _database is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        var at = new TilePos(checked((int)p["PosX"]), checked((int)p["PosY"]));
        if (!_world.Contains(at))
        {
            return Unperformed(record, context, run.Partial);
        }

        byte creatureTypeId = checked((byte)p["CreatureId"]);
        // DK2 takes the owner from the player record the byte picks: the same player (Q305).
        PlayerId playerId = checked((byte)p["PlayerId"]);
        // 0x00519B20's gate step-off, for a hero made on a gate (HeroPartyRules.StepOff).
        if (HeroPartyRules.StepOff(_world, _database, _rng, playerId, ref at, out _) == HeroPartyRules.StepOffResult.Refused)
        {
            return Unperformed(record, context, run.Partial);
        }

        CreatureState? creature = _world.TrySpawnCreature(_database, creatureTypeId, playerId, at);
        if (creature is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        var hooks = new StateHookContext(_world, _database, this, EffectRequested, SoundRequested) { Rng = _rng };
        CreatureDef definition = _database.CreatureById(creatureTypeId);
        int level = CreatureLevelRules.Clamp(checked((int)p["Level"]));
        bool rose = true;
        while (rose && creature.Level < level)
        {
            rose = CreatureLevelRules.LevelUp(hooks, definition, creature);
        }

        byte flag = checked((byte)p["Flag"]);
        creature.Flags = (byte)(flag & ScriptedCreatureFlagMask);
        creature.DestroysRooms = (flag & ScriptedDestroysRooms) != 0;
        creature.DieInstantly = (flag & ScriptedDiesInstantly) != 0;
        if ((flag & CreatureDeathRules.ArrivesCollapsedFlag) == 0)
        {
            return true;
        }

        if (Context is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        Systems.CreatureHealthSystem.ArriveCollapsed(Context, creature);
        return true;
    }

    /// <summary>The bits of action 1's <c>Flag</c> byte its six setters copy to the creature's
    /// <c>Flags</c>; the other two keep the constructor's zero.</summary>
    private const byte ScriptedCreatureFlagMask = RescueRules.OtherCreatureFlagMask;
    private const byte ScriptedDestroysRooms = 0x01;
    private const byte ScriptedDiesInstantly = 0x04;

    /// <summary>Action type 22 — write a terrain type onto one tile (ADR-0136, ADR-0363).</summary>
    /// <remarks>
    /// <para>From the world arm <c>0x00519425</c> (trigger-action-arms.md, Q301). <b>The
    /// coordinates are one-based.</b> Off the map, or a tile already carrying the terrain
    /// (<c>0x00519484</c>), succeeds without writing. A room on the tile is sold first through
    /// its owner with no refund (<c>0x004C5DB0(x, y, 0)</c>). A plain terrain is then written
    /// through <c>Tile_SetTerrain</c>, a non-ownable one to the neutral player. A room terrain
    /// lays water first for a room placeable on water, else lava for one placeable on lava,
    /// both neutral, then builds the room tile free and untested for the action's player.</para>
    /// <para>Both changed paths end by requesting effect <c>0x146</c> at the tile centre.</para>
    /// <para>Deviates: see ADR-0363 (a room placeable on neither, a Pit).</para>
    /// </remarks>
    private bool AlterTerrain(
        TriggerRecord record, TriggerContext context,
        IReadOnlyDictionary<string, long> p, TriggerRun run)
    {
        if (_world is null || _database is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        var at = new TilePos(
            checked((int)p["PosX"]) - 1, checked((int)p["PosY"]) - 1);
        if (!_world.Contains(at))
        {
            return true;
        }

        byte terrainId = checked((byte)p["TerrainId"]);
        ref TileState tile = ref _world.Tile(at);
        if (tile.TerrainId == terrainId)
        {
            return true;
        }

        TerrainDef next = _database.TerrainById(terrainId);
        RoomDef? room = next.IsRoom ? _database.RoomByTerrain(terrainId) : null;
        if (next.IsRoom && room is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        PlayerId player = checked((byte)p["PlayerId"]);
        int index = (at.Y * _world.Width) + at.X;

        if (_database.TerrainById(tile.TerrainId).IsRoom)
        {
            if (RoomIndex.RoomAt(_world, _database, index) is { Definition.TypeId: RoomTypeId.Graveyard } graveyard)
            {
                GraveyardRules.Forget(_world, graveyard);
            }

            byte soldTerrain = tile.TerrainId, soldOwner = tile.OwnerPlayerId;
            int displaced = RoomRules.Unmake(_world, _database, ref tile);
            SlabChain.Changed(_world, _database, index, soldTerrain, soldOwner, _rng);
            FloorGold.Drop(_world, _database, index, displaced);
            FloorSettleRules.SaleClosed(_world, _database, at, at);   // 0x005194FC, 0x00519637: before the new terrain
        }

        if (room is null)
        {
            SetTerrain(ref tile, next, next.IsOwnable ? player : PlayerIds.Neutral);
            SlabChain.KickNeighbours(_world, _database, index);   // Tile_SetTerrain's 0x004E44E0 (ADR-0406)
        }
        else
        {
            TerrainDef? under = room.PlaceableOnWater ? _database.WaterTerrain
                : room.PlaceableOnLava ? _database.LavaTerrain : null;
            if (under is not null)
            {
                SetTerrain(ref tile, under, PlayerIds.Neutral);
            }

            byte terrainBefore = tile.TerrainId, ownerBefore = tile.OwnerPlayerId;
            RoomRules.Place(_world, _database, ref tile, room, player);
            SlabChain.Changed(_world, _database, index, terrainBefore, ownerBefore, _rng);
            // Then the one-tile rectangle is closed (0x005195F0), whose last step is the walker reset.
            FloorSettleRules.BuildClosed(_world, _database, at, at);
            WalkerResetRules.Reset(new StateHookContext(_world, _database, this, EffectRequested, SoundRequested) { Rng = _rng },
                _world, _world.CurrentTick.Value, player);
        }

        // Both changed paths end at 0x0051965B, which asks world slot +0x38C for effect 0x146 at the
        // tile centre (height 0, heading 0) for the action's player; an unchanged tile returned above.
        EffectRequested?.Invoke(nameof(TriggerExecutor),
            ViewEffectRequest.AtTileCentre(new EffectId(AlterTerrainEffectId), player, at, new Fp32(0)));

        // The map this run has already derived is now wrong about this tile.
        run.Rooms = null;
        return true;
    }

    /// <summary>The effect Alter Terrain requests over the tile it changed (<c>0x005196A4</c>).</summary>
    private const ushort AlterTerrainEffectId = 0x146;

    private void SetTerrain(ref TileState tile, TerrainDef terrain, PlayerId owner)
    {
        ManaRules.SetTerrain(_world!, _database!, ref tile, terrain.TerrainId);
        tile.Health = terrain.StartingHealth;
        ManaRules.SetOwner(_world!, _database!, ref tile, owner);
        if (!terrain.IsTaggable)
        {
            tile.TaggedBy = PlayerMask.None;
        }
    }

    /// <summary>Action type 32, COLLAPSE_HERO_GATE (<c>0x005196BB</c>): the room on the one-based
    /// tile is ruined (<c>0x004E9130(room, 1)</c>). The ruin acts on the Dungeon Heart and the Hero
    /// Gate types 18, 20 and 23 only, sets the room's ruin bit and redraws its tiles; terrain and
    /// navigation are unchanged, and a ruined gate becomes convertible (ADR-0299). Off the map, on
    /// no room or on any other type it does nothing, and the arm succeeds either way.</summary>
    /// <remarks>A heart reached this way is declined: no shipped record names one, though DK2 would
    /// ruin it (Q743). The 2x2 arm's destruction of the room's objects has nothing to
    /// destroy here: no object is placed on a gate.</remarks>
    private bool CollapseGate(
        TriggerRecord record, TriggerContext context,
        IReadOnlyDictionary<string, long> p, TriggerRun run)
    {
        if (_world is null || _database is null)
        {
            return Unperformed(record, context, run.Partial);
        }

        var at = new TilePos(checked((int)p["PosX"]) - 1, checked((int)p["PosY"]) - 1);
        if (!_world.Contains(at))
        {
            return true;
        }

        RoomInstance? room = RoomIndex.RoomAt(_world, _database, (at.Y * _world.Width) + at.X);
        if (room is null)
        {
            return true;
        }

        switch ((RoomTypeId)room.Definition.RoomId)
        {
            case RoomTypeId.DungeonHeart:
                return Unperformed(record, context, run.Partial);
            case RoomTypeId.HeroGateFinal or RoomTypeId.HeroGate2By2 or RoomTypeId.HeroGate3By1:
                foreach (int tile in room.TileIndices)
                {
                    _world.TileAtIndex(tile).RoomRuined = true;
                }

                return true;
            default:
                return true;
        }
    }

    /// <summary>Action type 14, <c>FUN_00519F90</c>: raise hero party <c>PartyId</c> at action point
    /// <c>ActionPointId</c> (<see cref="HeroPartyRules.Spawn"/>). The party is the world's record;
    /// the tree keeps only the subtree ids it disabled at load (Q256). Without a world there is
    /// nothing to raise, so the subtrees are armed as before and the record is reported
    /// <see cref="TriggerRunResult.Partial"/>; so is a world built without its THINGS, whose tree
    /// still has the slot. A party id neither has is DK2's empty slot: nothing happens and the
    /// action succeeds.</summary>
    private bool CreateParty(
        TriggerRecord record, TriggerContext context,
        IReadOnlyDictionary<string, long> p, TriggerRun run)
    {
        List<BlockedTrigger> partial = run.Partial;
        int partyId = checked((byte)p["PartyId"]);
        if (partyId >= TriggerTree.PartySlotCount)
        {
            throw new InvalidDataException(
                $"Action {record.TriggerId} names party {partyId}, past the "
                + $"{TriggerTree.PartySlotCount} world slots. DK2 masks the byte and indexes "
                + "without a bound check; no shipped level does it.");
        }

        HeroPartyState? party = null;
        foreach (HeroPartyState candidate in _world?.HeroParties ?? [])
        {
            if (candidate.PartyId != partyId)
            {
                continue;
            }

            party = candidate;
            break;
        }

        if (party is not null && _world is not null && _database is not null)
        {
            return HeroPartyRules.Spawn(
                new StateHookContext(_world, _database, this, EffectRequested, SoundRequested) { Rng = _rng }, _rng, _tree!, party,
                Byte(p, "ActionPointId"), Byte(p, "PartyType"),
                id => SetSubtreeActive(id, active: true),
                created => FireCreatureEvent(created, CreatureTriggerEvent.Created, run.CurrentTick));
        }

        TriggerPartySlot slot = _tree!.Parties[partyId];
        if (ReferenceEquals(slot, TriggerPartySlot.Empty))
        {
            return true;
        }

        SetSubtreeActive(slot.TriggerId, active: true);
        foreach (TriggerPartyMember member in slot.Members)
        {
            if (!member.HasCreature)
            {
                continue;
            }

            SetSubtreeActive(member.TriggerId, active: true);
        }
        partial.Add(new BlockedTrigger(record.Tag, record.Type, record.TriggerId, context));
        return true;
    }
}
