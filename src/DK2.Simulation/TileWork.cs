// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>
/// One kind of work a worker can apply to a tile. Each names one of the tile-work
/// health-delta variables in DK2's balance table (ids 4–16 of <see cref="VariableTypeId"/>,
/// mapped by <see cref="TileWorkRules.Variable"/>); what DK2 has no variable for is
/// not here. Members' values are not variable ids, and 6 and 9 are vacant because
/// <c>RepairTile</c> and <c>FillIn</c> have no reader in the binary (Q219).
/// </summary>
public enum TileWorkKind
{
    /// <summary>Dig out solid, diggable, unowned rock. <c>DigRockHealth</c>.</summary>
    Dig = 0,

    /// <summary>Mine a gold seam or gem face. <c>MineGoldHealth</c>.</summary>
    MineGold = 1,

    /// <summary>Dig through a reinforced wall belonging to the digger. <c>DigOwnWallHealth</c>.</summary>
    DigOwnWall = 2,

    /// <summary>Dig through another player's reinforced wall. <c>DigEnemyWallHealth</c>.</summary>
    DigEnemyWall = 3,

    /// <summary>Claim unowned floor. <c>ClaimTileHealth</c>.</summary>
    Claim = 4,

    /// <summary>Damage another player's claimed floor. <c>AttackTileHealth</c>.</summary>
    AttackTile = 5,

    /// <summary>Turn rock into a reinforced wall. <c>ReinforceWallHealth</c>.</summary>
    Reinforce = 7,

    /// <summary>Restore a damaged reinforced wall. <c>RepairWallHealth</c>.</summary>
    RepairWall = 8,

    /// <summary>
    /// Take a room that belongs to somebody else — a rival's or a neutral one: action 10
    /// (<c>0x00497BF0</c>). <c>ConvertRoomHealth</c> (−4000), or <c>ConvertNeutralRoomHealth</c>
    /// (−20000) on a neutral tile, against the <b>room's</b> health, never the tile's.
    /// <para>Room-scoped: one tile is worked and the whole room changes hands when its health
    /// falls below 1 — CONFIRMED (owner, 2026-09-04) "rooms are instantly claimed by imps, not tile
    /// by tile", and in the captures. <see cref="Systems.TileWorkSystem"/> applies it through
    /// <see cref="RoomHealthRules"/>, not <see cref="TileWorkRules.Apply"/> (Q92, ADR-0336).</para>
    /// </summary>
    ConvertRoom = 10,

    /// <summary>
    /// Knock down a tile of somebody's room: action 11 (<c>0x00497DF0</c>), <c>AttackRoomHealth</c>
    /// (−1500) against the <b>tile's</b> health, which a hero applies ten times over with no rate.
    /// The tile falls to its destroyed terrain as if sold with no refund; the room goes tile by tile
    /// (room-health.md §4, ADR-0342). Started by heroes, never by an imp.
    /// </summary>
    AttackRoom = 11,

    /// <summary>
    /// Restore one's own room: action 12 (<c>0x00498120</c>), <c>RepairRoomHealth</c> (+20000) into
    /// the room's health while it is below MaxHealth × Size. Nothing in v1.70 starts action 12, so
    /// nothing here queues it (room-health.md §6, ADR-0342).
    /// </summary>
    RepairRoom = 12,
}

/// <summary>What one application of work did to a tile.</summary>
public enum TileWorkOutcome
{
    /// <summary>The work does not apply to this tile; nothing changed.</summary>
    Rejected = 0,

    /// <summary>Health changed; the tile is still the same terrain type.</summary>
    Progressed = 1,

    /// <summary>Health reached zero; the tile became its destroyed type.</summary>
    Destroyed = 2,

    /// <summary>Health reached maximum under upward work; the tile became its max-health type.</summary>
    Transformed = 3,

    /// <summary>The work applies but changed nothing (already at the bound it was heading for).</summary>
    NoChange = 4,
}

/// <summary>The result of one work application.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="HealthDelta">Health actually applied, after clamping.</param>
/// <param name="GoldReleased">Gold freed from the rock, credited to nobody here —
/// <see cref="Systems.TileWorkSystem"/> hands it to the order's creature or reports it uncollected (Q31).</param>
/// <param name="GoldSpilled">Gold the tile can no longer keep, also credited to nobody:
/// a destroyed DK2 treasury leaves it on the floor as piles (<see cref="FloorGold"/>).</param>
/// <param name="NewTerrainId">The tile's terrain type after the application.</param>
public readonly record struct TileWorkResult(
    TileWorkOutcome Outcome,
    int HealthDelta,
    int GoldReleased,
    int GoldSpilled,
    byte NewTerrainId)
{
}

public readonly record struct TileHealthDamage(int Amount);

/// <summary>
/// A queued unit of work: "player P applies one application of kind K to tile I",
/// consumed by <see cref="Systems.TileWorkSystem"/> in queue order.
/// </summary>
/// <param name="WorkerCreatureId">The creature that swung, or -1 when nothing
/// did: in DK2 the imp that freed the gold is the imp that carries it away
/// (Q31). Work with no worker has its gold reported and dropped.</param>
/// <param name="Multiplier">What the floored delta is multiplied by: a possessed worker's
/// <c>Combat_MeleeRechargeTicks</c> (<c>0x00494EF0</c>) in actions 1, 2 and 4, else 1.</param>
public readonly record struct TileWorkOrder(
    int TileIndex, TileWorkKind Kind, PlayerId PlayerId, int WorkerCreatureId = -1,
    int Multiplier = 1, TileWorkStrike Strike = TileWorkStrike.None)
{
    public void HashInto(ref Hash64 hash)
    {
        hash.Add(TileIndex);
        hash.Add((int)Kind);
        hash.Add(PlayerId.Value);
        hash.Add(WorkerCreatureId);
        hash.Add(Multiplier);
        hash.Add((int)Strike);
    }
}

/// <summary>How a work action's strike differs from an imp's (possession-arms-and-inputs.md §3).</summary>
[Flags]
public enum TileWorkStrike : byte
{
    None = 0,

    /// <summary>Action 1 by a creature that is not an Imp (<c>0x00496E00</c>): six times
    /// <c>DigOwnWallHealth</c> at the work rate whoever owns the wall, never multiplied.</summary>
    NonImpDig = 1 << 0,

    /// <summary>Action 6 (<c>0x004977F0</c>) pays no experience.</summary>
    NoExperience = 1 << 1,

    /// <summary>Action 6: when the saved floor fails its guard, refresh support and zero trap/door
    /// health on the actor's current tile, including initially invalid targets.</summary>
    ClearsWorkerTile = 1 << 2,

    /// <summary>Action 1 started by the possessed arm: its own guard (<see cref="TileWorkRules.IsDiggableWall"/>)
    /// and its rate by the wall's owner, not the dig task's tests.</summary>
    DiggableWallGuard = 1 << 3,
    /// <summary>Action 9 (0x00498BB0): raw DigEnemyWallHealth over the tick rate, without efficiency.</summary>
    WallAttack = 1 << 4,
    /// <summary>Action 8 (0x00497AC0): its owner/health guard, independent of the repair job.</summary>
    RepairAction = 1 << 5,
}

/// <summary>
/// The tile-work rules: how much health an application moves, and what a tile
/// becomes when its health reaches a bound, including wall-release bookkeeping.
/// No RNG or time; definitions read from <see cref="GameDatabase"/>, never written.
/// Evidence and confidence per rule: docs/research/tile-work.md.
/// </summary>
public static class TileWorkRules
{
    internal static bool NeedsRepair(GameDatabase database, in TileState tile, PlayerId player)
    {
        return tile.OwnerPlayerId == player && tile.Health < database.TerrainById(tile.TerrainId).MaxHealth;
    }
    internal static bool CompleteWall(WorldState world, GameDatabase database, ref TileState tile, PlayerId owner)
    {
        TileState before = tile;
        bool changed = CompleteWall(database, ref tile, owner);
        ManaRules.RecordTileChange(world, database, before, tile);
        return changed;
    }

    /// <summary>Applies work and updates the world's running mana words.</summary>
    public static TileWorkResult Apply(WorldState world, GameDatabase database, ref TileState tile,
        TileWorkKind kind, PlayerId playerId, int efficiency = EfficiencyRules.BaseModifier,
        int multiplier = 1, TileWorkStrike strike = TileWorkStrike.None)
    {
        TileState before = tile;
        TileWorkResult result = Apply(database, ref tile, kind, playerId, efficiency, multiplier, strike);
        GoldStore.FreeEmptiedPile(world, ref tile);
        ManaRules.RecordTileChange(world, database, before, tile);
        return result;
    }

    /// <summary>Applies a signed health delta and updates the world's running mana words.</summary>
    public static TileWorkResult ApplyDelta(WorldState world, GameDatabase database, ref TileState tile, int delta, PlayerId playerId)
    {
        TileState before = tile;
        TileWorkResult result = ApplyDelta(database, ref tile, delta, playerId);
        GoldStore.FreeEmptiedPile(world, ref tile);
        ManaRules.RecordTileChange(world, database, before, tile);
        return result;
    }

    /// <summary>Applies terrain damage and updates the world's running mana words.</summary>
    public static TileWorkResult ApplyDamage(WorldState world, GameDatabase database, ref TileState tile, TileHealthDamage damage)
    {
        TileState before = tile;
        TileWorkResult result = ApplyDamage(database, ref tile, damage);
        GoldStore.FreeEmptiedPile(world, ref tile);
        ManaRules.RecordTileChange(world, database, before, tile);
        return result;
    }
    internal static bool CompleteWall(GameDatabase database, ref TileState tile, PlayerId owner)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        tile.Health = Math.Min(tile.Health + terrain.MaxHealth, MaxTileHealth);
        if (tile.Health < terrain.MaxHealth)
        {
            return false;
        }

        if (terrain.MaxHealthTypeTerrainId == tile.TerrainId)
        {
            tile.Health = terrain.MaxHealth;
            return false;
        }
        Convert(database, ref tile, terrain.MaxHealthTypeTerrainId, owner, takeOwnership: true);
        return true;
    }

    internal static void ReleaseWall(WorldState world, GameDatabase database, TilePos at)
    {
        ref TileState tile = ref world.Tile(at);
        TileState before = tile;
        byte terrainBefore = tile.TerrainId, ownerBefore = tile.OwnerPlayerId;
        Convert(database, ref tile, database.TerrainById(terrainBefore).DestroyedTypeTerrainId,
            PlayerIds.Neutral, takeOwnership: true);
        tile.OwnerPlayerId = PlayerIds.Neutral;
        tile.KeptManaGain = 0;
        ManaRules.RecordTileChange(world, database, before, tile);
        SlabChain.Changed(world, database, (at.Y * world.Width) + at.X, terrainBefore, ownerBefore);
    }

    /// <summary><c>Tile_ApplyWork</c> (<c>0x00452F60</c>) with a caller's signed amount, as the Make Safe
    /// and Destroy Walls specials call it, in its order: the delta added, floored at zero and clamped
    /// at 32000; then at zero health the tile becomes its destroyed type, unless that is its own type
    /// (<c>0x004530D7</c>, health left at zero); else at or above <c>MaxHealth</c> it converts to the
    /// max-health type in <paramref name="playerId"/>'s name, or only clamps when that type is its own
    /// (<c>0x004532D9</c>), whichever way the delta went. Not mirrored: the early return for terrain
    /// <c>+0x17B</c> bit 1 and the damage-stage notification (<c>0x00453058</c>), neither reachable from
    /// a diggable wall's arms, and the room-tile sale. The caller does the applier's follow-ups.</summary>
    public static TileWorkResult ApplyDelta(GameDatabase database, ref TileState tile, int delta, PlayerId playerId)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        int before = tile.Health;
        tile.Health = Math.Clamp(tile.Health + delta, 0, MaxTileHealth);
        int applied = tile.Health - before;
        if (tile.Health == 0)
        {
            byte destroyed = BridgeRules.RevertsTo(database, tile);
            if (destroyed == tile.TerrainId)
            {
                return new TileWorkResult(applied == 0 ? TileWorkOutcome.NoChange : TileWorkOutcome.Progressed, applied, 0, 0, tile.TerrainId);
            }

            int spilled = Convert(database, ref tile, destroyed, playerId, takeOwnership: false);
            return new TileWorkResult(TileWorkOutcome.Destroyed, applied, 0, spilled, tile.TerrainId);
        }
        if (tile.Health < terrain.MaxHealth)
        {
            return new TileWorkResult(applied == 0 ? TileWorkOutcome.NoChange : TileWorkOutcome.Progressed, applied, 0, 0, tile.TerrainId);
        }

        if (terrain.MaxHealthTypeTerrainId == tile.TerrainId)
        {
            tile.Health = terrain.MaxHealth;
            return new TileWorkResult(TileWorkOutcome.Progressed, applied, 0, 0, tile.TerrainId);
        }
        int converted = Convert(database, ref tile, terrain.MaxHealthTypeTerrainId, playerId, takeOwnership: true);
        return new TileWorkResult(TileWorkOutcome.Transformed, applied, 0, converted, tile.TerrainId);
    }

    /// <summary>Health damage without mining yield, using the shared terrain conversion; the caller checks eligibility.</summary>
    public static TileWorkResult ApplyDamage(GameDatabase database, ref TileState tile, TileHealthDamage damage)
    {
        int applied = -Math.Min(damage.Amount, tile.Health);
        tile.Health += applied;
        if (tile.Health > 0)
        {
            return new TileWorkResult(applied == 0 ? TileWorkOutcome.NoChange : TileWorkOutcome.Progressed,
                applied, 0, 0, tile.TerrainId);
        }

        int spilled = Convert(database, ref tile, BridgeRules.RevertsTo(database, tile),
            tile.OwnerPlayerId, takeOwnership: false);
        return new TileWorkResult(TileWorkOutcome.Destroyed, applied, 0, spilled, tile.TerrainId);
    }

    /// <summary>The global variable each kind draws its per-application health
    /// delta from. STRONGLY INFERRED — these are DK2's own variable names.</summary>
    public static VariableTypeId Variable(TileWorkKind kind)
    {
        return kind switch
        {
            TileWorkKind.Dig => VariableTypeId.DigRockHealth,
            TileWorkKind.MineGold => VariableTypeId.MineGoldHealth,
            TileWorkKind.DigOwnWall => VariableTypeId.DigOwnWallHealth,
            TileWorkKind.DigEnemyWall => VariableTypeId.DigEnemyWallHealth,
            TileWorkKind.Claim => VariableTypeId.ClaimTileHealth,
            TileWorkKind.AttackTile => VariableTypeId.AttackTileHealth,
            TileWorkKind.Reinforce => VariableTypeId.ReinforceWallHealth,
            TileWorkKind.RepairWall => VariableTypeId.RepairWallHealth,
            TileWorkKind.ConvertRoom => VariableTypeId.ConvertRoomHealth,
            TileWorkKind.AttackRoom => VariableTypeId.AttackRoomHealth,
            TileWorkKind.RepairRoom => VariableTypeId.RepairRoomHealth,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown tile work kind."),
        };
    }

    /// <summary>
    /// The ceiling DK2's tile applier clamps a tile's health to: <b>32000</b>.
    /// <para><c>FUN_00452f60</c>, <c>CMP EBX,0x7d00</c> — the engine's own guard,
    /// not a type limit (health is a 16-bit word). Nothing shipped reaches it:
    /// the largest terrain maximum is a room's 10000.</para>
    /// </summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/tile-work.md")]
    public const int MaxTileHealth = 32000;

    /// <summary>The health one application of <paramref name="kind"/> moves at
    /// <paramref name="efficiency"/> 4096ths of work rate: the tabled per-second
    /// delta over a game second's ticks, then scaled and floored (<see cref="SimulationTiming.WorkApplication"/>),
    /// carrying nothing (ADR-0133). Not the cadence, which is
    /// <see cref="SimulationTiming.WorkApplicationsPerSecond"/>.</summary>
    public static int PerApplication(
        GameDatabase database, TileWorkKind kind, int efficiency = EfficiencyRules.BaseModifier)
    {
        // Through ObservedCorrections: one variable in the table does not produce
        // the behaviour the original shows, and this is the single seam where
        // that correction enters the simulation (ADR-0023, Q20).
        int perSecond = ObservedCorrections.TileWorkPerSecond(database, Variable(kind));
        return SimulationTiming.WorkApplication(perSecond, efficiency);
    }

    /// <summary>Action 1's non-Imp arm (<c>0x00496E00</c>): the stored <c>DigOwnWallHealth</c> (the
    /// tabled value over variable 19, truncated) times six (<c>LEA ECX,[EDI+EDI*2]; SHL ECX,0xD</c>),
    /// times the work rate and floored, for any wall's owner and never multiplied. Nothing while the
    /// session's walls are impenetrable (<c>0x0075AE93</c>, tested at <c>0x00496E68</c>).</summary>
    public static int NonImpDigPerApplication(GameDatabase database, int efficiency)
    {
        if (database.Session.ImpenetrableWalls)
        {
            return 0;
        }

        int stored = PerSecond(database, TileWorkKind.DigOwnWall) / SimulationTiming.OriginalTicksPerGameSecond;
        return (int)(((long)stored * NonImpDigFactor * efficiency) >> 12);
    }

    public const int NonImpDigFactor = 6;

    /// <summary>The rate a digger strikes at (<c>0x00496E5B</c>): an Imp's goes by the wall's owner, any other
    /// creature's is <see cref="NonImpDigPerApplication"/>. It changes digging only.</summary>
    public static TileWorkStrike DigStrikeOf(CreatureState digger)
    {
        return digger.CreatureTypeId == Combat.CombatRules.ImpCreatureTypeId ? TileWorkStrike.None : TileWorkStrike.NonImpDig;
    }

    /// <summary>What a creature of the Good player applies in action 11's first arm: the cached
    /// <c>AttackRoomHealth</c> (the tabled value over variable 19, a truncating divide) times
    /// <see cref="HeroAttackRoomMultiplier"/>, with no rate: −1500 / 4 × 10 = −3750.</summary>
    public static int HeroAttackRoomPerApplication(GameDatabase database)
    {
        return database[VariableTypeId.AttackRoomHealth] / SimulationTiming.OriginalTicksPerGameSecond * HeroAttackRoomMultiplier;
    }

    /// <summary>The engine's own ×10 in action 11's hero arm (<c>0x00497EC1</c>: LEA ×5, SHL 1).</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-health.md")]
    public const int HeroAttackRoomMultiplier = 10;

    /// <summary>
    /// Which callers can raise health into a different
    /// <see cref="TerrainDef.MaxHealthTypeTerrainId"/>. DK2's applier has no such
    /// guard; its callers make the distinction, and no positive path heals floor
    /// (Q215, docs/research/tile-work.md).
    /// </summary>
    public static bool CompletesUpward(TileWorkKind kind)
    {
        return kind is TileWorkKind.Claim or TileWorkKind.Reinforce;
    }

    /// <summary>
    /// Whether the work ends by taking the room over rather than destroying the tile,
    /// despite running a health <i>down</i> to zero. Only
    /// <see cref="TileWorkKind.ConvertRoom"/> does; the mixed direction is the
    /// data's (<c>ClaimTileHealth</c> +825 up, <c>ConvertRoomHealth</c> −4000
    /// down). It runs the room's health down, not the tile's, so the terrain at
    /// completion is the terrain now.</summary>
    public static bool CompletesAsTakeover(TileWorkKind kind)
    {
        return kind is TileWorkKind.ConvertRoom;
    }

    /// <summary>Kinds applied to a room's one health (<see cref="RoomHealthRules"/>) rather than
    /// to a tile's: they need the world, so <see cref="Apply"/> refuses them.</summary>
    public static bool IsRoomScoped(TileWorkKind kind)
    {
        return kind is TileWorkKind.ConvertRoom or TileWorkKind.RepairRoom;
    }

    /// <summary>The per-second health delta the balance table gives this kind of work,
    /// after <see cref="ObservedCorrections"/> and unscaled by Efficiency. The sign is
    /// what callers outside the application loop want — negative work ends at the
    /// terrain's <see cref="TerrainDef.DestroyedTypeTerrainId"/>.</summary>
    public static int PerSecond(GameDatabase database, TileWorkKind kind)
    {
        return ObservedCorrections.TileWorkPerSecond(database, Variable(kind));
    }

    /// <summary>The terrain this tile will be once <paramref name="kind"/> has run
    /// to completion — for a repair job, the terrain it already is. Answers what a
    /// job leads to without simulating it, which <see cref="WorkStance"/> needs:
    /// standing on a worked tile depends on the tile at completion, not only the
    /// tile now (Q49, ADR-0028). Not whether the job applies — <see cref="Applies"/>.</summary>
    public static byte OutcomeTerrainId(GameDatabase database, in TileState tile, TileWorkKind kind)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);

        if (CompletesUpward(kind))
        {
            return UpwardDestination(terrain, kind);
        }

        // A takeover changes only who holds the tile, so the tile at completion
        // is the tile now — which is what puts an imp inside a rival's room to
        // claim it, where the original puts one.
        if (CompletesAsTakeover(kind))
        {
            return tile.TerrainId;
        }

        if (PerSecond(database, kind) < 0)
        {
            return terrain.DestroyedTypeTerrainId;
        }

        return tile.TerrainId;
    }

    /// <summary>The terrain an upward job converts a tile into: normally the
    /// terrain's own <see cref="TerrainDef.MaxHealthTypeTerrainId"/>, but on a claim
    /// of ground already of the claimable kind the terrain stays and only the owner
    /// changes — following the field there would turn a rival's Claimed Path into
    /// Rock, an inert transition nothing in DK2 triggers (Q18, Q219). Keyed on
    /// <c>Ownable</c>, so floor, bridge and room read alike.</summary>
    private static byte UpwardDestination(TerrainDef terrain, TileWorkKind kind)
    {
        return kind == TileWorkKind.Claim && terrain.IsOwnable
            ? terrain.TerrainId
            : terrain.MaxHealthTypeTerrainId;
    }

    /// <summary>
    /// Whether <paramref name="kind"/> can be applied to this tile at all.
    /// Structural on purpose: it asks the terrain's flags and the tile's owner,
    /// never a terrain id — a rule written against terrain id 2 would be a rule
    /// about the reference install, not about DK2.
    /// </summary>
    public static bool Applies(GameDatabase database, in TileState tile, TileWorkKind kind, PlayerId playerId)
    {
        return Applies(database, tile, kind, playerId, ruinedHeart: false);
    }

    /// <summary>The same, knowing whether the tile's room is a ruin (room <c>+0x9A</c> bit 0, kept on its
    /// tiles, ADR-0662): a ruined heart is claimable like any room (Q93, ADR-0162), a live one never is.</summary>
    public static bool Applies(
        WorldState world, GameDatabase database, in TileState tile, TileWorkKind kind, PlayerId playerId)
    {
        return Applies(database, tile, kind, playerId, tile.RoomRuined);
    }

    private static bool Applies(
        GameDatabase database, in TileState tile, TileWorkKind kind, PlayerId playerId, bool ruinedHeart)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);

        return kind switch
        {
            // Diggable rock: solid, taggable, not impenetrable, nobody's property,
            // and worth no gold (gold seams are mined, not dug).
            TileWorkKind.Dig =>
                terrain.IsSolid && terrain.IsTaggable && !terrain.IsImpenetrable
                && !terrain.IsOwnable && terrain.GoldValue == 0,

            TileWorkKind.MineGold =>
                terrain.IsSolid && terrain.IsTaggable && terrain.GoldValue > 0,

            TileWorkKind.DigOwnWall =>
                terrain.IsSolid && terrain.IsOwnable && tile.OwnerPlayerId == playerId,

            TileWorkKind.DigEnemyWall =>
                terrain.IsSolid && terrain.IsOwnable && tile.OwnerPlayerId != playerId,

            // Claiming takes non-solid ground not already yours. Hostile floor is
            // attacked down to Dirt Path first and claimed after (AttackTile,
            // Q68); a room changes hands in one step instead (ConvertRoom, Q92).
            // The last clause is the "nowhere to go" guard.
            TileWorkKind.Claim =>
                !terrain.IsSolid
                && !terrain.IsRoom
                && tile.OwnerPlayerId != playerId
                && !IsHostileFloor(terrain, tile, playerId)
                && (terrain.IsOwnable || terrain.MaxHealthTypeTerrainId != tile.TerrainId),

            // Somebody else's room, a rival's or a neutral one such as an unclaimed portal (ADR-0043).
            // A live heart is excluded by terrain identity, a ruined one is a room like any other
            // (Q93, ADR-0162). A room on non-Attackable terrain, a gate, converts only once ruined
            // (0x00454040), which trigger action 32 does (ADR-0299, ADR-0320).
            TileWorkKind.ConvertRoom =>
                !terrain.IsSolid
                && terrain.IsRoom
                && (terrain.IsAttackable || tile.RoomRuined)
                && tile.OwnerPlayerId != playerId
                && (ruinedHeart || terrain.TerrainId != ManaRules.DungeonHeartTerrainId(database)),

            TileWorkKind.AttackTile => IsHostileFloor(terrain, tile, playerId),

            // Action 11 asks only for a room whose definition is Buildable (def +0x43D bit 0x80),
            // whoever holds it; who may start it is the hero rule's (RoomAttackRules).
            TileWorkKind.AttackRoom => database.RoomByTerrain(tile.TerrainId) is { IsBuildable: true },

            // Action 12's tile part: a room of the worker's keeper; the room's health below its cap
            // is RoomHealthRules.NeedsRepair (0x004E6C00).
            TileWorkKind.RepairRoom => terrain.IsRoom && tile.OwnerPlayerId == playerId,

            // Action7's neutral-wall guard differs from kind6 selection (Q696, Q564).
            TileWorkKind.Reinforce =>
                terrain.IsSolid && !terrain.IsImpenetrable && terrain.GoldValue == 0
                && tile.OwnerPlayerId == PlayerIds.Neutral && tile.Health != terrain.MaxHealth,

            // 0x00453E30, the repair pass of the reinforce handler: the keeper's own solid,
            // penetrable, goldless tile whose health is not its maximum. Ownable is not tested
            // (INFERRED harmless: only Ownable terrain takes a player owner). The pass's touching-own-floor test is
            // the selection's (ADR-0387).
            TileWorkKind.RepairWall =>
                terrain.IsSolid && !terrain.IsImpenetrable && terrain.GoldValue == 0
                && tile.OwnerPlayerId == playerId && tile.Health != terrain.MaxHealth,

            _ => false,
        };
    }

    /// <summary>A tile of the neutral player, DK2's <c>[0x006F2548]</c>: ours carries 0 or 2 there, as
    /// <c>ImpTaskSystem</c>'s selection reads it.</summary>
    public static bool IsNeutralTile(in TileState tile)
    {
        return tile.OwnerPlayerId is PlayerIds.Unowned or PlayerIds.Neutral;
    }

    /// <summary>Terrain byte <c>+0x1CB</c> bit 0, set by the loader (<c>0x004F7759</c>) for a type that
    /// is not Ownable, starts below its maximum health and names another type for full health: the
    /// neutral paths that heal into an owned floor (imp-claim-path.md).</summary>
    public static bool HealsIntoAnother(TerrainDef terrain)
    {
        return !terrain.IsOwnable && terrain.StartingHealth < terrain.MaxHealth
        && terrain.TerrainId != terrain.MaxHealthTypeTerrainId;
    }

    /// <summary><c>Tile_IsClaimablePath</c> (<c>0x00453FC0</c>): the neutral player's tile, its terrain
    /// <see cref="HealsIntoAnother"/>, not Solid.</summary>
    public static bool IsClaimablePath(GameDatabase database, in TileState tile)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        return IsNeutralTile(tile) && HealsIntoAnother(terrain) && !terrain.IsSolid;
    }

    /// <summary><c>Tile_IsMinableGold</c> (<c>0x00453D80</c>): the neutral player's tile, Solid, with a
    /// <c>GoldValue</c>. A gem face passes: Impenetrable is not tested.</summary>
    public static bool IsMinableGold(GameDatabase database, in TileState tile)
    {
        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        return IsNeutralTile(tile) && terrain.IsSolid && terrain.GoldValue != 0;
    }

    /// <summary><c>Tile_IsDiggableWall</c> (<c>0x00453D10</c>): Solid and not Impenetrable, any owner.</summary>
    public static bool IsDiggableWall(TerrainDef terrain)
    {
        return terrain.IsSolid && !terrain.IsImpenetrable;
    }

    /// <summary>Ground an imp attacks rather than claims: owned by anyone but
    /// <paramref name="playerId"/>, the unowned player included, <c>Ownable</c> and
    /// <c>Attackable</c>, neither <c>Solid</c> nor <c>Room</c>. The original's own
    /// predicate (<c>0x00454000</c>), which both attack handlers re-test after every
    /// application. Claimed Path is the one shipped terrain it admits.</summary>
    private static bool IsHostileFloor(TerrainDef terrain, in TileState tile, PlayerId playerId)
    {
        return tile.OwnerPlayerId != playerId
        && terrain.IsOwnable && terrain.IsAttackable
        && !terrain.IsSolid && !terrain.IsRoom;
    }

    /// <summary>
    /// The kinds of work a dig marker can be asking for. The order is not a
    /// priority: on the shipped data the four are mutually exclusive — dig wants
    /// unowned rock worth no gold, mine wants gold, the wall jobs want ownable
    /// terrain — so at most one applies to a tile, asserted by
    /// <c>ImpsOnRealDataTests.NoTerrainInTheGame_AdmitsTwoKindsOfMarkedWork</c>
    /// so a data change cannot make it a silent priority rule.
    /// </summary>
    private static readonly TileWorkKind[] TaggedWorkKinds =
    [
        TileWorkKind.Dig,
        TileWorkKind.MineGold,
        TileWorkKind.DigOwnWall,
        TileWorkKind.DigEnemyWall,
    ];

    private static readonly TileWorkKind[] DigTaskWorkKinds =
    [
        TileWorkKind.Dig,
        TileWorkKind.DigOwnWall,
        TileWorkKind.DigEnemyWall,
    ];

    /// <summary>Every kind of work a dig marker can call for. Order carries no meaning.</summary>
    public static IReadOnlyList<TileWorkKind> TaggedWork
    {
        get
        {
            return TaggedWorkKinds;
        }
    }

    /// <summary>Re-resolves a continuing kind-1 dig task against the tile as it
    /// exists now. DK2 selects the rock, own-wall or enemy-wall rate before every
    /// application, so breaking a reinforced wall does not end its task at Rock
    /// (Q297).</summary>
    public static bool TryResolveDigTask(
        GameDatabase database,
        in TileState tile,
        TileWorkKind requested,
        PlayerId playerId,
        out TileWorkKind resolved)
    {
        if (requested is not (TileWorkKind.Dig or TileWorkKind.DigOwnWall or TileWorkKind.DigEnemyWall))
        {
            resolved = requested;
            return false;
        }

        foreach (TileWorkKind candidate in DigTaskWorkKinds)
        {
            if (!Applies(database, tile, candidate, playerId))
            {
                continue;
            }

            resolved = candidate;
            return true;
        }

        resolved = requested;
        return false;
    }

    /// <summary>What work a tile marked by <paramref name="playerId"/> is asking
    /// for — the whole mapping from "the keeper marked this" to "an imp does that":
    /// marked rock is dug, marked gold mined, a marked wall dug through at one rate
    /// if it is yours and another if it is not, all from flags and owner.</summary>
    public static bool TryTaggedWork(
        GameDatabase database, in TileState tile, PlayerId playerId, out TileWorkKind kind)
    {
        foreach (TileWorkKind candidate in TaggedWorkKinds)
        {
            if (!Applies(database, tile, candidate, playerId))
            {
                continue;
            }

            kind = candidate;
            return true;
        }

        kind = default;
        return false;
    }

    /// <summary>
    /// Applies one application of work to <paramref name="tile"/>: add the delta,
    /// and at or below zero the tile becomes its
    /// <see cref="TerrainDef.DestroyedTypeTerrainId"/>, at or above the terrain's
    /// maximum (upward work only) its <see cref="TerrainDef.MaxHealthTypeTerrainId"/>
    /// — both at that type's starting health, without dig tags (<see cref="Convert"/>).
    /// </summary>
    /// <param name="efficiency">Worker Efficiency in 4096ths, from
    /// <see cref="EfficiencyRules.Modifier"/>; a slap or a well-aimed drop adds one
    /// <see cref="EfficiencyRules.BonusModifier"/> (Q159).</param>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/tile-work.md")]
    public static TileWorkResult Apply(
        GameDatabase database,
        ref TileState tile,
        TileWorkKind kind,
        PlayerId playerId,
        int efficiency = EfficiencyRules.BaseModifier,
        int multiplier = 1,
        TileWorkStrike strike = TileWorkStrike.None)
    {
        if (IsRoomScoped(kind))
        {
            throw new ArgumentException($"{kind} works a room's health; apply it through RoomHealthRules.", nameof(kind));
        }

        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        bool resolvedDig;
        if ((strike & TileWorkStrike.RepairAction) != 0)
        {
            if (!NeedsRepair(database, tile, playerId) || terrain.IsImpenetrable)
            {
                return new TileWorkResult(TileWorkOutcome.Rejected, 0, 0, 0, tile.TerrainId);
            }
            return ApplyDelta(database, ref tile, PerApplication(database, TileWorkKind.RepairWall, efficiency), playerId);
        }
        else if ((strike & TileWorkStrike.DiggableWallGuard) != 0)
        {
            // Action 1's own guard and rate choice (0x00496E00): any diggable wall, the rate by the
            // tile's owner at this strike.
            if (!IsDiggableWall(terrain))
            {
                return new TileWorkResult(TileWorkOutcome.Rejected, 0, 0, 0, tile.TerrainId);
            }

            kind = IsNeutralTile(tile) ? TileWorkKind.Dig
                : tile.OwnerPlayerId == playerId ? TileWorkKind.DigOwnWall : TileWorkKind.DigEnemyWall;
            resolvedDig = true;
        }
        else
        {
            resolvedDig = TryResolveDigTask(database, tile, kind, playerId, out TileWorkKind currentKind);
            if (resolvedDig)
            {
                kind = currentKind;
            }

            if (!Applies(database, tile, kind, playerId))
            {
                return new TileWorkResult(TileWorkOutcome.Rejected, 0, 0, 0, tile.TerrainId);
            }
        }

        int delta = kind == TileWorkKind.AttackRoom && playerId == PlayerIds.Good
            ? HeroAttackRoomPerApplication(database)
            : resolvedDig && (strike & TileWorkStrike.NonImpDig) != 0
                ? NonImpDigPerApplication(database, efficiency)
                : unchecked(PerApplication(database, kind, efficiency) * multiplier);

        // 0x004971D0: a gem face (terrain +0x17B bit 1, Impenetrable) skips the strike, so it is never
        // damaged, and pays GoldMinedFromGems on every strike (Q587).
        if (kind == TileWorkKind.MineGold && terrain.IsImpenetrable)
        {
            return new TileWorkResult(TileWorkOutcome.Progressed, 0, GoldFor(database, terrain, kind, tile.Health, tile.Health), 0, tile.TerrainId);
        }

        if (delta < 0)
        {
            int applied = Math.Max(delta, -tile.Health);
            int gold = GoldFor(database, terrain, kind, tile.Health, tile.Health + applied);

            tile.Health += applied;
            if (tile.Health > 0)
            {
                return new TileWorkResult(
                    applied == 0 ? TileWorkOutcome.NoChange : TileWorkOutcome.Progressed,
                    applied, gold, 0, tile.TerrainId);
            }

            // Through BridgeRules, not straight to the destroyed-type field: a
            // bridge beaten down leaves the water or lava it spanned, though
            // every room terrain in the data claims to leave Claimed Path (Q64).
            // One place decides, so selling and destroying cannot disagree.
            int spilled = Convert(
                database, ref tile, BridgeRules.RevertsTo(database, tile), playerId,
                takeOwnership: false);
            return new TileWorkResult(TileWorkOutcome.Destroyed, applied, gold, spilled, tile.TerrainId);
        }

        // Upward work and repair are one path because in DK2 they are one store:
        // the tile applier (FUN_00452f60) adds the delta into the tile's own
        // health word, clamps at 32000, and converts the moment health reaches
        // the terrain record's MaxHealth. A conversion job therefore costs the
        // DEFICIT, not the whole maximum: reinforcing Rock is 660 - 165 = 495,
        // fifty applications and not sixty-six. Q62, ADR-0089.
        if (CompletesUpward(kind))
        {
            // DK2 adds the whole delta and clamps at 32000; it does not stop at
            // MaxHealth. The overshoot is invisible because Convert resets the
            // health from the destination terrain's record, but reproducing it
            // keeps the reported amount honest.
            tile.Health = Math.Min(tile.Health + delta, MaxTileHealth);
            if (tile.Health < terrain.MaxHealth)
            {
                return new TileWorkResult(
                    delta == 0 ? TileWorkOutcome.NoChange : TileWorkOutcome.Progressed,
                    delta, 0, 0, tile.TerrainId);
            }

            if (kind == TileWorkKind.Reinforce && terrain.MaxHealthTypeTerrainId == tile.TerrainId)
            {
                tile.Health = terrain.MaxHealth;
                return new TileWorkResult(TileWorkOutcome.Progressed, delta, 0, 0, tile.TerrainId);
            }

            int converted = Convert(
                database, ref tile, UpwardDestination(terrain, kind), playerId, takeOwnership: true);
            return new TileWorkResult(TileWorkOutcome.Transformed, delta, 0, converted, tile.TerrainId);
        }

        int room = terrain.MaxHealth - tile.Health;
        if (room <= 0)
        {
            return new TileWorkResult(TileWorkOutcome.NoChange, 0, 0, 0, tile.TerrainId);
        }

        int repaired = Math.Min(delta, room);
        tile.Health += repaired;
        return new TileWorkResult(
            repaired == 0 ? TileWorkOutcome.NoChange : TileWorkOutcome.Progressed,
            repaired, 0, 0, tile.TerrainId);
    }

    /// <summary>
    /// How much gold one more application of <paramref name="kind"/> would free
    /// from this tile, without applying it. Lets a worker decide whether its
    /// hands have room for another swing before taking one (Q31); an estimate
    /// would either overfill its hands or leave gold it could have carried, both
    /// visible. Mutates nothing.
    /// </summary>
    public static int GoldYield(GameDatabase database, in TileState tile, TileWorkKind kind, PlayerId playerId)
    {
        if (!Applies(database, tile, kind, playerId))
        {
            return 0;
        }

        TerrainDef terrain = database.TerrainById(tile.TerrainId);
        int delta = PerApplication(database, kind);
        if (delta >= 0)
        {
            return 0;
        }

        int applied = Math.Max(delta, -tile.Health);
        return GoldFor(database, terrain, kind, tile.Health, tile.Health + applied);
    }

    /// <summary>
    /// Gold freed by taking a tile from <paramref name="healthBefore"/> to
    /// <paramref name="healthAfter"/>. Two rules (Q21, docs/research/tile-work.md):
    /// <list type="bullet">
    /// <item>A seam is finite. CONFIRMED (owner, 2026-08-30): <c>goldValue</c> 3000
    /// over 660 health, mined 60 a time, 273 a swing. STRONGLY INFERRED (binary,
    /// 0x00497347-0x00497385): each swing pays floor(old x G/H) - floor(new x G/H),
    /// the two divides separate; a full seam sums to exactly <c>goldValue</c>.</item>
    /// <item>A gem face (impenetrable) is never damaged and yields
    /// <c>GoldMinedFromGems</c> (25) on every strike: the action <c>0x004971D0</c> skips
    /// the strike on it (Q587, CONFIRMED by the owner: the face never cracks).</item></list>
    /// </summary>
    private static int GoldFor(
        GameDatabase database,
        TerrainDef terrain,
        TileWorkKind kind,
        int healthBefore,
        int healthAfter)
    {
        if (kind != TileWorkKind.MineGold || terrain.GoldValue == 0)
        {
            return 0;
        }

        if (terrain.IsImpenetrable)
        {
            return database[VariableTypeId.GoldMinedFromGems];
        }

        if (terrain.MaxHealth <= 0)
        {
            return 0;
        }

        return GoldRemainingAtHealth(terrain, healthBefore) - GoldRemainingAtHealth(terrain, healthAfter);
    }

    /// <summary>
    /// The share of a seam's <c>goldValue</c> left in the rock at
    /// <paramref name="health"/>, floored once. The mine action
    /// (0x00497347-0x00497385) floors old and new this way separately and
    /// subtracts, so each swing pays the share its removed rock is worth rather
    /// than the change in a running total. On the shipped seam (3000 gold over
    /// 660 health, 60 a swing, Q47) that gives 273 on eight of eleven swings
    /// and 272 on three — the owner saw 273 — and a full seam sums to exactly
    /// <c>goldValue</c>.
    /// </summary>
    private static int GoldRemainingAtHealth(TerrainDef terrain, int health)
    {
        return (int)((long)health * terrain.GoldValue / terrain.MaxHealth);
    }

    /// <summary>
    /// Turns a tile into another terrain type at that type's starting health.
    /// <para>A dig mark survives only if the new terrain can carry one: rock that
    /// becomes floor loses it, a gem face (destroyed type itself) keeps it, which
    /// is why marking one sets imps mining indefinitely — STRONGLY INFERRED.
    /// A takeover of ownable terrain assigns the worker's player; conversion to
    /// unownable terrain assigns <c>PlayerIds.Neutral</c> (Q95, ADR-0045).
    /// Otherwise ownership stays. Gold the terrain cannot hold comes loose,
    /// so <see cref="GoldStore.Total"/> counts nothing unreachable.</para>
    /// </summary>
    /// <returns>Gold that was on the tile and could not stay.</returns>
    private static int Convert(
        GameDatabase database,
        ref TileState tile,
        byte newTerrainId,
        PlayerId playerId,
        bool takeOwnership)
    {
        TerrainDef next = database.TerrainById(newTerrainId);
        byte oldTerrain = tile.TerrainId;
        bool terrainChanged = tile.TerrainId != newTerrainId;

        tile.TerrainId = newTerrainId;
        tile.Health = next.StartingHealth;

        // Only when the tile actually became something else: a rival claiming a
        // burning wooden bridge takes it fire and all, because putting the fire
        // out by taking the tile would reward the claim (Q67, Q68).
        if (terrainChanged)
        {
            tile.BurnTicksRemaining = 0;
        }

        if (!next.IsTaggable)
        {
            tile.TaggedBy = PlayerMask.None;
        }

        PlayerId ownerBefore = tile.OwnerPlayerId;
        if (takeOwnership && next.IsOwnable)
        {
            tile.OwnerPlayerId = playerId.Value;
        }

        // Tile_SetOwner (0x004559D0) hands the new owner the current terrain's ManaGain alone, so
        // a room tile changing hands brings its new owner nothing of the floor it was built on.
        if (tile.OwnerPlayerId != ownerBefore)
        {
            tile.KeptManaGain = 0;
        }

        // A portal changing hands restarts it: for both portal types DK2's
        // ownership-change handler stamps the clock and zeros the generation
        // tally, so a rival taking a worn-out portal gets the base interval
        // (evidence in PortalRules.OnOwnerChanged). Keyed on terrain rather than
        // a room lookup because this runs for every converted tile.
        if (tile.OwnerPlayerId != ownerBefore
            && PortalRules.IsPortalTerrain(database, tile.TerrainId))
        {
            PortalRules.OnOwnerChanged(ref tile);
        }

        // DK2's terrain conversion assigns the neutral player when the destination
        // cannot be owned (0x0044FC40); Level 1's tile triggers read that owner.
        // This also lets a keeper claim the ground dug out of their own wall.
        if (!next.IsOwnable)
        {
            tile.OwnerPlayerId = PlayerIds.Neutral;
        }

        DiscoveryRules.TerrainChanged(database, ref tile, oldTerrain);

        int spilled = Math.Max(0, tile.GoldHeld - GoldStore.Capacity(database, tile));
        tile.GoldHeld -= spilled;
        return spilled;
    }
}
