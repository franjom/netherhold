// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Where creatures come from: the four gates a portal passes before
/// producing one — in the pool (<c>CreaturePool</c>, per level and per player, so only
/// because a level's VARIABLES are merged in, ADR-0040), attracted
/// (<see cref="CreatureAttraction"/>), within <see cref="AttractionBudget"/> (ADR-0147)
/// and under <see cref="CreatureCapacity"/>. The creature's <c>Availability</c> row
/// (kind 2) is not one of them: the pick <c>0x004DBF90</c> never reads it, and Level 3's
/// recording produces three creatures its script made UNAVAILABLE (ADR-0316).
/// <see cref="IsUnlocked"/> remains for the table's other readers. Gates and numbers
/// STRONGLY INFERRED (shipped v1.70 data; 1999 manual "Portal" p.22); how they compose STRONGLY
/// INFERRED (portals.md, Q86).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/portals.md")]
public static class PortalRules
{
    // Availability kinds and values, decoded from the shipped table and corroborated
    // by OpenKeeper: UNAVAILABLE 1, RESEARCHABLE 2, AVAILABLE 3 (kwd-variables.md).
    private const int Researchable = 2;
    private const int Available = 3;

    /// <summary>Whether this keeper's portals let an ordinary arrival out: DK2's
    /// <c>PortalsOpen</c>, which the creator <c>0x004DC9A0</c> tests first (ADR-0314).</summary>
    public static bool PortalsOpen(WorldState world, PlayerId playerId)
    {
        return !world.Player(playerId).PortalsClosed;
    }

    /// <summary>Action 28: use the first owned keeper Portal, bypass attraction, pool,
    /// availability, keeper capacity and closed portals (<c>0x004DC8F0</c> sets
    /// <c>PortalsOpen</c> for its own call and restores it), then promote. Null with no Portal or a refused
    /// creation, which fails the action (Q945).
    /// Arrival representation and room ordering limits: portal-creature-action.md, Q473.</summary>
    public static CreatureState? CreateScriptedArrival(
        in StateHookContext hooks, PlayerId playerId, byte creatureTypeId, byte level)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        // UNKNOWN: DK2 walks the player's linked room list; our derived room order is
        // ascending tile index. Do not silently try a later portal (0x004DC8F0).
        RoomInstance? portal = RoomIndex.Build(world, database).FirstOrDefault(r =>
            r.OwnerPlayerId == playerId && IsKeeperPortal(r.Definition));
        if (portal is null)
        {
            return null;
        }

        CreatureState? creature = CreateArrival(hooks, portal, creatureTypeId);
        if (creature is null)
        {
            return null;
        }

        CreatureDef definition = database.CreatureById(creatureTypeId);
        while (creature.Level < level && CreatureLevelRules.LevelUp(hooks, definition, creature)) { }
        return creature;
    }

    /// <summary>The creature type <c>0x004DCC94</c> counts.</summary>
    private const byte DarkMistressTypeId = 4;

    /// <summary>Shared placement and tally for ordinary and scripted portal arrivals.
    /// The caller owns the ordinary clock reset; action 28 leaves that clock alone.</summary>
    internal static CreatureState? CreateArrival(
        in StateHookContext hooks, RoomInstance portal, byte creatureTypeId)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        int entrance = EntranceTileIndex(world, portal);
        CreatureState? creature = world.TrySpawnCreature(database, creatureTypeId, portal.OwnerPlayerId,
            new TilePos(entrance % world.Width, entrance / world.Width));
        if (creature is null)
        {
            return null;
        }
        // 0x004DC9D6-0x004DC9E1 zeroes the point, so the creature is made at height 0 and its position set raises
        // it to the floor only where that is higher: a portal centre's floor is 0 (Q800; capture: 437 at z 0).
        creature.PosZ = Math.Max(-FloorHeightRules.Ordinary,
            FloorHeightRules.RelativeAt(world, database, creature.PosX, creature.PosY));
        creature.LastPosZ = creature.PosZ;   // 0x004872A0 copies the set position into +0xF6 after the setter
        creature.Heading = 0x400;
        creature.CameThroughPortal = true;   // 0x004DCA7B, after the draw at 0x004DCA6D
        DrawFromPool(world, database, new PlayerId(portal.OwnerPlayerId), creatureTypeId);
        world.TileAtIndex(entrance).EntranceCreaturesGenerated++;
        creature.PortalEntranceTile = entrance;
        NotifyArrival(hooks, creature);
        if (EntranceEffect(database, portal, creature) is { } entranceEffect)
        {
            hooks.RequestEffect("Portal", entranceEffect);
        }
        // 0x004DCBF3 tests for the Hero Portal (room type 25); every other entrance joins through 193.
        if (!IsHeroPortal(portal.Definition))
        {
            CreatureStateMachine.TrySetState(hooks, creature, JoiningState, world.CurrentTick.Value);
            // 0x004DCC99-0x004DCCC8, whatever type arrived.
            if (CreatureCountOfType(world, new PlayerId(portal.OwnerPlayerId), DarkMistressTypeId) == 10)
            {
                world.Messages.Post(world, portal.OwnerPlayerId, PlayerMessageKind.MentorRemark, PlayerMessageQueue.TenMistressesVariant, 0);
            }

            return creature;
        }
        CreatureStateMachine.TrySetState(hooks, creature, HeroPortalRisingState, world.CurrentTick.Value);
        // 0x004DCC03-0x004DCC22: after 278 the Hero Portal arm puts the creature at height 0 through the raw
        // setter, which neither raises it to the floor nor refreshes +0xF6. A Hero Portal's floor is the
        // ordinary one, so the arrival starts a whole tile below it and 278 lifts it for eight turns.
        // The same arm's draw-offset, draw-bit and variant-selector writes are presentation only.
        creature.PosZ = HeroPortalSunkenHeight;

        return creature;
    }

    /// <summary><c>0x004C04A0</c>: marks a creature type introduced for a player (player <c>+0xB58</c> + 18 x
    /// type). False when it already was.</summary>
    internal static bool MarkIntroduced(WorldState world, PlayerId player, byte creatureTypeId)
    {
        List<byte> introduced = world.Player(player).IntroducedCreatureTypes;
        int index = introduced.BinarySearch(creatureTypeId);
        if (index >= 0)
        {
            return false;
        }

        introduced.Insert(~index, creatureTypeId);
        return true;
    }

    /// <summary>0x004DC9A0's first-arrival branch; the override match's unread [[0x0075B468]+0x60] call is not mirrored.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004DC9A0.md")]
    private static void NotifyArrival(in StateHookContext hooks, CreatureState creature)
    {
        var playerId = new PlayerId(creature.OwnerPlayerId);
        if (!MarkIntroduced(hooks.World, playerId, creature.CreatureTypeId))
        {
            return;
        }

        LevelDef? level = hooks.Database.Level;
        int speechId = 0;
        bool hasOverride = false;
        if (level is not null)
        {
            for (int i = 0; i < level.IntroductionOverrideObjects.Length; i++)
            {
                if (level.IntroductionOverrideObjects.Span[i] == creature.CreatureTypeId)
                {
                    hasOverride = true;
                    speechId = level.IntroductionOverrideTextIds[i];
                    break;
                }
            }
        }

        PlayerMessageKind kind = hasOverride ? PlayerMessageKind.CreatureIntroduction : PlayerMessageKind.CreatureArrived;
        PlayerMessage? message = hooks.World.Messages.Post(hooks.World, playerId.Value, kind, creature.Id, speechId);
        if (message is not null && kind == PlayerMessageKind.CreatureIntroduction)
        {
            hooks.Triggers?.ViewRequested?.Invoke(new ScriptedViewRequest(ScriptedViewKind.Speech, playerId, speechId, default, true));
        }
    }

    /// <summary>The effect <c>Portal_CreateArrival</c> asks for right after creating the creature
    /// and before its Entrance action (<c>0x004DCB8F</c>): the definition's Portal Entrance effect
    /// (<c>+0x776</c>) at the spawn point, the room owner's tag, heading 0, when the effects detail
    /// setting is above 2 (ours: always). Null for a creature whose definition names none.</summary>
    public static ViewEffectRequest? EntranceEffect(GameDatabase database, RoomInstance portal, CreatureState creature)
    {
        ushort effectId = database.CreatureById(creature.CreatureTypeId)?.EntranceEffectId ?? 0;
        if (effectId == 0)
        {
            return null;
        }
        // The spawn point is the portal's centre on its floor, which Tile_FloorHeight gives as 0.
        return new ViewEffectRequest(new EffectId(effectId), portal.OwnerPlayerId,
            new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(0)));
    }

    /// <summary>A creature's death gives its portal's slot back: <c>Creature_DeathBookkeeping</c>
    /// (<c>0x00487C70</c>, <c>0x00488150</c>–<c>0x00488170</c>) decrements the tally of the portal
    /// that stamped it, never below zero, with no test that the room is still a portal (Q508).</summary>
    public static void ArrivalDied(WorldState world, CreatureState creature)
    {
        if (creature.PortalEntranceTile < 0)
        {
            return;
        }

        ref TileState tile = ref world.TileAtIndex(creature.PortalEntranceTile);
        if (tile.EntranceCreaturesGenerated > 0)
        {
            tile.EntranceCreaturesGenerated--;
        }
    }

    /// <summary>State 193, joining your Dungeon (<c>0x00459C20</c>).</summary>
    public const int JoiningState = 193;

    public const int HeroPortalRisingState = 278;
    public const int HeroPortalExitingState = 279;
    public const int HeroPortalLairState = 280;
    public const int HeroPortalStep = Fp32.One / 8;

    /// <summary>A Hero Portal arrival's starting height: absolute 0, one ordinary floor below the
    /// portal's floor in the relative frame (0x004DCC1E).</summary>
    public const int HeroPortalSunkenHeight = -FloorHeightRules.Ordinary;

    /// <summary>The raw-position arrival states, whose thing setters retain the steering body.</summary>
    internal static bool IsHeroPortalArrival(CreatureState creature)
    {
        return creature.Dk2StateId is HeroPortalRisingState or HeroPortalExitingState or HeroPortalLairState;
    }

    /// <summary>How long the Entrance animation runs, in ticks: its frames at its rate,
    /// rounded up. Zero for a creature with none.</summary>
    public static int JoiningTicks(CreatureDef definition)
    {
        return definition.EntranceFrames <= 0 || definition.EntranceFramesPerSecond <= 0
            ? 0
            : ((definition.EntranceFrames * SimulationTiming.OriginalTicksPerGameSecond)
               + definition.EntranceFramesPerSecond - 1) / definition.EntranceFramesPerSecond;
    }

    /// <summary>One tick of state 193: whether the creature is still coming out. When done,
    /// it steps by its definition's entrance offset, off the portal's hole, and the caller
    /// moves it to state 1.</summary>
    /// <remarks>STRONGLY INFERRED (portal-creature-action.md): 193 waits while action 49 runs,
    /// which plays Entrance, then adds the vector and sets 1. DK2 releases the creature the
    /// tick after the animation ends: 21 ticks for a Warlock, 28 for a Goblin, in Level 2.</remarks>
    public static bool StillJoining(WorldState world, CreatureState creature, CreatureDef definition)
    {
        if (world.CurrentTick.Value - creature.StateEnteredTick <= JoiningTicks(definition))
        {
            return true;
        }

        creature.PosX = Math.Clamp(creature.PosX + definition.EntranceOffsetX, 0, (world.Width * Fp32.One) - 1);
        creature.PosY = Math.Clamp(creature.PosY + definition.EntranceOffsetY, 0, (world.Height * Fp32.One) - 1);
        // 00459D13-00459D27 replaces the +F6 reference after the displacement.
        // ProcessFight must compare against that point on the following turn.
        creature.LastFightScanTileIndex = creature.Tile.Y * world.Width + creature.Tile.X;
        return false;
    }

    /// <summary>Whether this room is one creatures walk out of. Exactly two are —
    /// Portal (3) and Hero Portal (25), the only shipped rooms with
    /// <see cref="TileConstruction.ThreeByThree"/> construction (<c>PortalTests</c>).
    /// Both count as entrances and both pay into <see cref="CreatureCapacity"/>: DK2
    /// runs one implementation for the pair and separates them by room type inside it
    /// (<see cref="CanComeFromPortal"/>).</summary>
    public static bool IsEntrance(RoomDef room)
    {
        return room.RoomId is (byte)RoomTypeId.Portal or (byte)RoomTypeId.HeroPortal;
    }

    /// <summary>Whether this room is a Hero Portal (room type 25), the arrival test 0x004DCBF3 makes.</summary>
    public static bool IsHeroPortal(RoomDef room)
    {
        return room.RoomId == (byte)RoomTypeId.HeroPortal;
    }

    /// <summary>Whether this room is a keeper's portal, as opposed to a hero one.</summary>
    public static bool IsKeeperPortal(RoomDef room)
    {
        return room.RoomId == (byte)RoomTypeId.Portal;
    }

    /// <summary>Portal terrain owned by <paramref name="playerId"/>: the hole test builds on it.
    /// No longer the deserter's exit — DK2 leaves by the nearest entrance of anyone, hero
    /// portals included (<see cref="LeavingRules"/>, creature-leaving.md, 2026-09-24). A tile
    /// test so a path search can use it as a goal predicate without a <see cref="RoomIndex"/>;
    /// no <see cref="CanProduce"/>.</summary>
    public static bool IsExitTile(
        WorldState world, GameDatabase database, TilePos at, PlayerId playerId)
    {
        if (!world.Contains(at))
        {
            return false;
        }

        ref TileState tile = ref world.Tile(at.X, at.Y);
        if (tile.OwnerPlayerId != playerId)
        {
            return false;
        }

        return tile.TerrainId == database.Room(RoomTypeId.Portal).TerrainId;
    }

    /// <summary>Whether this tile is the <b>hole</b> — the centre of a portal this
    /// player owns, a much narrower thing than <see cref="IsExitTile"/>. Dropping a
    /// creature in is how a keeper gets rid of one: CONFIRMED (owner, 2026-09-07;
    /// Q88). Requires a 3x3 middle, the guard
    /// <see cref="RoomInstance.IsCentrePlatform"/> also makes; no
    /// <see cref="CanProduce"/>, as for <see cref="IsExitTile"/>.</summary>
    public static bool IsHoleTile(
        WorldState world, GameDatabase database, TilePos at, PlayerId playerId)
    {
        if (!IsExitTile(world, database, at, playerId))
        {
            return false;
        }

        int index = (at.Y * world.Width) + at.X;
        RoomInstance? portal = RoomIndex.RoomAt(world, database, index);

        return portal is not null
            && portal.Definition.TypeId == RoomTypeId.Portal
            && portal.Width >= 3 && portal.Height >= 3
            && EntranceTileIndex(world, portal) == index;
    }

    /// <summary>Whether this terrain id is a portal's, either kind — 12 for Portal and
    /// 40 for Hero Portal in the shipped data. Read from whichever portal ROOMS records
    /// the database has rather than hardcoded, so a renumbered terrain cannot silently
    /// stop matching and a fixture with no Hero Portal does not throw.</summary>
    public static bool IsPortalTerrain(GameDatabase database, byte terrainId)
    {
        foreach (RoomDef room in database.Rooms.Values)
        {
            if (IsEntrance(room) && room.TerrainId == terrainId)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A portal changing hands restarts it: the new owner gets the base
    /// interval however worn out the old left it, and the clock is zeroed with the
    /// tally so a rival cannot inherit a nearly-due portal. A portal built fresh
    /// starts at zero too. CONFIRMED both ways (owner and binary, 2026-09-07; closes
    /// Q86). Applied to the centre tile, which holds both
    /// (<see cref="TileState.EntranceCreaturesGenerated"/>).
    /// <para>DK2 stamps the claim's turn (<c>0x004DBBCE</c>) and the test wants a whole interval after it
    /// (<c>0x004DBC2F</c>). The claim's own turn still walks the rooms, so the clock starts one below zero;
    /// a claim made after that walk starts it at zero.</para></summary>
    public static void OnOwnerChanged(ref TileState tile, bool afterRoomWalk = false)
    {
        tile.EntranceCreaturesGenerated = 0;
        tile.EntranceIdleTicks = afterRoomWalk ? 0 : -1;
    }

    /// <summary>The tile a creature appears on: the centre of the portal's bounding
    /// box, the hole in the 3x3, reserved for the arriving animation — CONFIRMED
    /// (owner, 2026-09-07; Q88). The centre is <b>not walkable</b>
    /// (<see cref="StructureBlocks"/>, <see cref="WorldPathGrid"/>) and arriving still
    /// works, because <see cref="Pathfinding.GridPathfinder"/> never tests the start
    /// tile and <c>CreatureMovementSystem.KeepOffTheCorner</c> nudges it clear.</summary>
    public static int EntranceTileIndex(WorldState world, RoomInstance portal)
    {
        int x = (portal.MinX + portal.MaxX) / 2;
        int y = (portal.MinY + portal.MaxY) / 2;
        return (y * world.Width) + x;
    }

    /// <summary>Whether this portal can produce anything: big enough to be a portal,
    /// and holding its own centre tile. A <see cref="RoomInstance"/> is tiles of one
    /// terrain with one owner, so a portal half taken from a rival is two rooms and
    /// the half without the hole produces nothing — which is also what makes the
    /// spawn clock safe on the centre tile.</summary>
    public static bool CanProduce(WorldState world, RoomInstance portal)
    {
        return portal.IsFunctional
        && portal.TileIndices.Contains(EntranceTileIndex(world, portal));
    }

    /// <summary>Ticks until this portal's next creature:
    /// <c>(n² + EntranceGenerationSpeedSeconds)</c> game seconds, <c>n</c> being how
    /// many creatures <b>this portal</b> has generated — an addition of n², not a
    /// multiple, in integer seconds, so exact. The tally only ever rises and is reset
    /// only by <see cref="OnOwnerChanged"/>. CONFIRMED at <c>0x004DBBE0</c> and by two
    /// stopwatch runs (mean absolute error 1.0 s and 1.4 s; a newly claimed portal ran
    /// its own series at 2.3 s against 38.3 s for a keeper-wide tally). Base is 25 on
    /// 61 of 66 levels, overridden per level (<c>LevelVariablesOnRealDataTests</c>, Q86, docs/research/portals.md).</summary>
    public static int SpawnIntervalTicks(GameDatabase database, int creaturesGenerated)
    {
        int n = Math.Max(0, creaturesGenerated);

        // n * n in seconds before converting, as the original does: it forms
        // (n * n + base) then multiplies by the ticks in a game second. Squaring
        // the tick count instead would be wrong by a factor of variable19.
        return SimulationTiming.TicksFromSeconds(
            (n * n) + database[VariableTypeId.EntranceGenerationSpeedSeconds]);
    }

    /// <summary>How many creatures this keeper's portals support:
    /// <c>CreaturesSupportedByFirstPortal</c> (15) plus
    /// <c>CreaturesSupportedPerAdditionalPortal</c> (5) per portal after the first, 0
    /// with none, counting both portal types. STRONGLY INFERRED (binary; the two variable
    /// names; 1999 manual — docs/research/binary-entrance.md §2). Strictly less than,
    /// so at capacity nothing arrives and nothing is culled: a keeper who loses a
    /// portal keeps every creature (CONFIRMED, owner). A portal counts however broken,
    /// DK2's counter testing only <c>room[0x18] == type</c> — a dead Hero Portal raises the limit, a split portal counts twice (fidelity 4).</summary>
    public static int CreatureCapacity(GameDatabase database, int keeperPortalCount)
    {
        return keeperPortalCount <= 0
            ? 0
            : database[VariableTypeId.CreaturesSupportedByFirstPortal]
              + ((keeperPortalCount - 1) * database[VariableTypeId.CreaturesSupportedPerAdditionalPortal]);
    }

    /// <summary>How many creatures this keeper holds against the cap, <c>0x004DBF90</c>: those
    /// that came through a portal (<see cref="CreatureState.CameThroughPortal"/>). Placed, converted,
    /// captured and created creatures are not counted, and neither is any Imp, which no portal makes.</summary>
    public static int CreatureCount(WorldState world, PlayerId playerId)
    {
        int count = 0;
        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            // DK2's corpse is a CDeadBody off the player's list; ours stays in Creatures (ADR-0206).
            if (creature.OwnerPlayerId == playerId && creature.CameThroughPortal
                && !CreatureDeathRules.IsCorpse(creature))
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>The keeper's free lair space, <c>0x004C6DD0</c>: every Lair's capacity less its
    /// used slots (room <c>+0x67</c> less <c>+0x6B</c>), less, for each of the keeper's creatures
    /// with no bed (<c>+0x3B7</c> zero) whose type names a lair object (<c>+0x771</c>), that
    /// object's room capacity (object definition <c>+0x114</c>). The portal's noticing pass
    /// (<c>0x004DBD90</c>) and its pick (<c>0x004DBF90</c>) do nothing while this is negative, so
    /// a keeper with no Lair and one homeless creature gets no arrivals (Q709).</summary>
    /// <remarks>The test is the lair object alone, not <see cref="LairRules.NeedsBed"/>: the
    /// binary does not read <c>TimeSleep</c> here.</remarks>
    public static int FreeLairSpace(
        WorldState world, GameDatabase database, PlayerId playerId, IReadOnlyList<RoomInstance> keeperRooms)
    {
        int space = 0;
        foreach (RoomInstance room in keeperRooms)
        {
            if (LairRules.IsLairRoom(database, room))
            {
                space += (ushort)(LairRules.Capacity(room) - LairRules.Occupied(world, database, room));
            }
        }

        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            // DK2's corpse is a CDeadBody off the player's list; ours stays in Creatures (ADR-0206).
            if (creature.OwnerPlayerId != playerId || CreatureDeathRules.IsCorpse(creature))
            {
                continue;
            }

            byte lairObject = database.CreatureById(creature.CreatureTypeId).LairObjectId;
            if (lairObject == 0 || LairRules.HasBed(world, database, creature))
            {
                continue;
            }

            space -= database.ObjectById(lairObject)?.RoomCapacity ?? 0;
        }
        return space;
    }

    /// <summary>How many of one creature type this keeper holds: <c>CPlayer::GetNumberOfCreaturesOfType</c>
    /// (<c>0x004BA7D0</c>), kept by <c>0x004B4C30</c> and <c>0x004B4D40</c>, and the portal's walk of the creature
    /// list (<c>0x004DC1F5</c>), which agrees. A Unique is its base type (<see cref="CreatureState.BaseTypeId"/>)
    /// and a corpse has left the list.</summary>
    public static int CreatureCountOfType(WorldState world, PlayerId playerId, byte creatureTypeId)
    {
        int count = 0;
        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState creature = creatures[i];
            if (creature.OwnerPlayerId == playerId && creature.BaseTypeId == creatureTypeId
                && !CreatureDeathRules.IsCorpse(creature))
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>Whether a portal may produce this creature type at all, before any
    /// question of levels, pools or rooms: reject <see cref="CreatureFlags.IsUnique"/>,
    /// then require <see cref="CreatureFlags.AvailableViaPortal"/> for a Portal or
    /// <see cref="CreatureFlags2.AvailableViaHeroPortal"/> for a Hero Portal — flags
    /// <b>exclusive by room type, not by owner</b>, so neither portal emits the
    /// other's creatures. STRONGLY INFERRED (binary, ADR-0046, binary-entrance.md §1; owner).
    /// Not redundant: nine hero creatures are AVAILABLE and pooled for keepers 3–6 on
    /// the three Frosty levels without the flag. The IsUnique half never fires for a Unique definition itself: <c>PortalSystem.Candidates</c>
    /// passes the base definition its type maps to (ADR-0801).</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/portals.md")]
    public static bool CanComeFromPortal(CreatureDef creature, RoomDef portal)
    {
        if (((creature.Flags & CreatureFlags.IsUnique) == CreatureFlags.IsUnique))
        {
            return false;
        }

        return portal.RoomId == (byte)RoomTypeId.HeroPortal
            ? ((creature.Flags2 & CreatureFlags2.AvailableViaHeroPortal) == CreatureFlags2.AvailableViaHeroPortal)
            : ((creature.Flags & CreatureFlags.AvailableViaPortal) == CreatureFlags.AvailableViaPortal);
    }

    /// <summary>Whether this keeper has this creature unlocked — <c>Availability</c>
    /// kind 2, state AVAILABLE (3) or RESEARCHABLE (2); a creature the level never
    /// mentions is unavailable. <c>PortalOnRealDataTests</c> and
    /// <c>docs/research/portals.md</c> hold why both states count.</summary>
    public static bool IsUnlocked(WorldState world, PlayerId playerId, byte creatureTypeId)
    {
        return world.Availability(playerId, AvailabilityKind.Creature, creatureTypeId)
            is Available or Researchable;
    }

    /// <summary>Reads the immutable level definition before a world exists.</summary>
    public static bool IsUnlocked(GameDatabase database, PlayerId playerId, byte creatureTypeId)
    {
        return database.Variables.AvailabilitiesOf(playerId.Value).Any(a =>
            (AvailabilityKind)a.Kind == AvailabilityKind.Creature && a.TypeId == creatureTypeId && a.Value is Available or Researchable);
    }

    /// <summary>The level's pool count of this creature type for the keeper, or 0 if the pool
    /// does not mention it. The table starts zeroed (<c>0x00506150</c>) and the CreaturePool handler
    /// <c>0x0051C9C0</c> adds each entry's count (<c>0x00506460</c>) for a player whose <c>+0x10FC</c> is 3
    /// or more, a keeper; an entry for player 0 adds to every such player of the active list, which ours
    /// takes to be every keeper. HYPOTHESIS for those two arms: no shipped entry names player 0 or a
    /// non-keeper, and each names one keeper once. The skirmish block <c>0x0050CA35</c> does not run in
    /// the campaign. The pool then drains and refills (<see cref="PoolRemaining"/>).</summary>
    [Dk2Behavior(Confidence.Hypothesis, "docs/research/functions/0051C9C0.md")]
    public static int PoolLimit(GameDatabase database, PlayerId playerId, byte creatureTypeId)
    {
        int limit = 0;
        foreach (CreaturePoolEntry entry in database.Variables.CreaturePool)
        {
            if (entry.CreatureId == creatureTypeId && PlayerIds.IsKeeper(playerId.Value)
                && (entry.PlayerId == playerId.Value || entry.PlayerId == 0))
            {
                limit += entry.Value;
            }
        }
        return limit;
    }

    /// <summary>What is left of this type in the keeper's pool, <c>player+0x1109</c>: the level's
    /// count less what Portal arrivals drew, plus what came back. The pick's gate
    /// (<c>0x00506400</c>) admits the type while this is not 0 (OpenKeeper #1537,
    /// openkeeper-pr-audit-1481-1544.md).</summary>
    [Dk2Behavior(Confidence.Hypothesis, "docs/research/functions/00506400.md")]
    public static int PoolRemaining(WorldState world, GameDatabase database, PlayerId playerId, byte creatureTypeId)
    {
        List<CreaturePoolDraw> drawn = world.Player(playerId).CreaturePoolDrawn;
        int row = FindDraw(drawn, creatureTypeId);
        return PoolLimit(database, playerId, creatureTypeId) - (row >= 0 ? drawn[row].Drawn : 0);
    }

    /// <summary>The creator's draw, <c>0x004DC9A0</c> at <c>0x004DCA6D</c>: <c>0x005064B0(type, 1)</c>
    /// compares the count unsigned with 1 (<c>0x005064F8</c> CMP, <c>0x005064FA</c> JNC), so any non-zero
    /// count — an authored negative included — decrements in 32 bits, and only an exactly zero count
    /// changes nothing. Every Portal arrival draws, the action-28 one included, though that one
    /// passed no pool gate.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/004DC9A0.md")]
    internal static void DrawFromPool(WorldState world, GameDatabase database, PlayerId playerId, byte creatureTypeId)
    {
        if (PoolRemaining(world, database, playerId, creatureTypeId) != 0)
        {
            AddDrawn(world.Player(playerId).CreaturePoolDrawn, creatureTypeId, 1);
        }
    }

    /// <summary>The death bookkeeping's refill, <c>0x0048836A</c>-<c>0x0048838F</c>: a creature that
    /// came through a Portal (<c>+0x3E6</c> bit 1) adds one to its type in the pool of the player who
    /// owns it now (<c>0x00506460</c>, no upper bound), so a converted one refills its new keeper's.
    /// The <c>+0x110D</c> test is the table being there, and its row exists for every type. That DK2
    /// runs this for every freed creature (leaving, sacrificed, thrown in) is inferred from its one
    /// entry point; the caller passes a creature once, before it is a corpse.</summary>
    [Dk2Behavior(Confidence.Hypothesis, "docs/research/functions/00487C70.md")]
    public static void ReturnToPool(WorldState world, CreatureState creature)
    {
        if (!creature.CameThroughPortal || !world.HasPlayer(creature.OwnerPlayerId))
        {
            return;
        }

        AddDrawn(world.Player(creature.OwnerPlayerId).CreaturePoolDrawn, creature.CreatureTypeId, -1);
    }

    /// <summary>Sets a type's pool to <paramref name="count"/>, as the skirmish start does for every row of its
    /// list: <c>0x00506520</c> clears the count, then <c>0x00506460</c> adds. Ours keeps what was drawn from the
    /// level's count, so both are entries there: all that is left is drawn, then the count comes back.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/skirmish-startup.md#3-the-five-lists-block-8")]
    internal static void ResetPool(WorldState world, GameDatabase database, PlayerId playerId, byte creatureTypeId, int count)
    {
        List<CreaturePoolDraw> drawn = world.Player(playerId).CreaturePoolDrawn;
        AddDrawn(drawn, creatureTypeId, PoolRemaining(world, database, playerId, creatureTypeId));
        AddDrawn(drawn, creatureTypeId, -count);
    }

    private static int FindDraw(List<CreaturePoolDraw> drawn, byte creatureTypeId)
    {
        for (int i = 0; i < drawn.Count; i++)
        {
            if (drawn[i].CreatureTypeId == creatureTypeId)
            {
                return i;
            }
        }
        return -1;
    }

    private static void AddDrawn(List<CreaturePoolDraw> drawn, byte creatureTypeId, int delta)
    {
        if (delta == 0)
        {
            return;
        }

        int row = FindDraw(drawn, creatureTypeId);
        if (row < 0)
        {
            int at = 0;
            while (at < drawn.Count && drawn[at].CreatureTypeId < creatureTypeId)
            {
                at++;
            }
            drawn.Insert(at, new CreaturePoolDraw(creatureTypeId, delta));
            return;
        }

        int next = drawn[row].Drawn + delta;
        if (next == 0)
        {
            drawn.RemoveAt(row);
        }
        else
        {
            drawn[row] = drawn[row] with { Drawn = next };
        }
    }

    /// <summary>Whether this keeper's dungeon holds what this creature wants, <c>0x004DC810</c>:
    /// every entry must pass, by its kind (the file's <c>Present</c>). Kind 1, the only one shipped,
    /// is the keeper's <b>total</b> slabs of the room (<c>0x004C6EB0</c> sums <c>room+0xA7</c>),
    /// failing only below the size, so five 5-tile hatcheries make the Bile Demon's 25 and a size
    /// of 0 admits a keeper with none of the room (Level 4's Goblin, portals.md §3). Kinds 2 and 3
    /// compare keeper gold (<c>+0x7E</c>, unsigned) and mana (<c>+0x82</c>, signed) with the word
    /// the loader packs, room byte low and size byte high. Kind 4 calls <c>0x004BA7D0</c> and
    /// compares with a zero-extended word shifted right 16, so it always passes; kind 0 tests
    /// nothing. Not gated on IsFunctional (Q45). This overload is for a keeper with no gold and no
    /// mana, so a kind 2 or 3 entry above zero refuses.</summary>
    public static bool IsAttracted(CreatureDef creature, IReadOnlyList<RoomInstance> keeperRooms)
    {
        return IsAttracted(creature, keeperRooms, new GoldAmount(0), new ManaAmount(0));
    }

    /// <inheritdoc cref="IsAttracted(CreatureDef, IReadOnlyList{RoomInstance})"/>
    public static bool IsAttracted(
        CreatureDef creature, IReadOnlyList<RoomInstance> keeperRooms, GoldAmount money, ManaAmount mana)
    {
        foreach (CreatureAttraction attraction in creature.Attractions)
        {
            int packed = (attraction.RoomId & 0xFF) | ((attraction.RoomSize & 0xFF) << 8);
            switch (attraction.Present)
            {
                case 1:
                    // Present is 0 exactly where RoomId is 0 on all 46 shipped creatures.
                    if (attraction.RoomId == 0)
                    {
                        continue;
                    }

                    int slabs = 0;
                    for (int i = 0; i < keeperRooms.Count; i++)
                    {
                        RoomInstance room = keeperRooms[i];
                        if (room.Definition.RoomId == attraction.RoomId)
                        {
                            slabs += room.TileCount;
                        }
                    }
                    if (slabs < attraction.RoomSize)
                    {
                        return false;
                    }

                    break;
                case 2:
                    if ((uint)money.Value < (uint)packed)
                    {
                        return false;
                    }

                    break;
                case 3:
                    if (mana.Value < packed)
                    {
                        return false;
                    }

                    break;
            }
        }
        return true;
    }
}
