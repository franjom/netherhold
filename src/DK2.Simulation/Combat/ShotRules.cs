// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Navigation;

namespace DK2.Simulation.Combat;

/// <summary>What a shot does — docs/research/shots.md: it is placed and launched at its
/// definition's speed (§3), finds the first thing of its collide class within its radius but
/// never its caster (§4a), deals its data word flat on contact (§7), hurts a linear area each tick
/// when its damage type says so (§7), and chains hit and death shots that inherit its words (§4).
/// The status process types run on the first tick or the creature struck (§8, <see cref="Process"/>).
/// The creature overlap includes height (<see cref="HeightsOverlap"/>); Q398 tracks the remaining flight
/// and collision-height gaps. A door or heart aimed at is struck within a quarter tile of its tile (Q363).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/shots.md")]
public static partial class ShotRules
{
    private const string SystemName = "shots";

    /// <summary>The definition's <c>Flags</c> bits the flight reads (§5).</summary>
    public const uint DiesOnSolid = 1u;
    public const uint DiesOnThing = 2u;
    public const uint CountsDown = 4u;
    public const uint Bounces = 8u;
    /// <summary>Bit 8: a creature the shot strikes has its heading set from the shot's and the hit asks <c>0xDB</c> (<c>0x004AC070</c>, <c>0x004AC099</c>; shot-probe-and-hit-heading.md).</summary>
    public const uint TurnsCreature = 0x100u;

    /// <summary><c>CollideType</c>: whose things the shot can hit (§4a).</summary>
    public const byte CollideNone = 0;
    public const byte CollideFriends = 1;
    public const byte CollideEnemies = 2;
    public const byte CollideBoth = 3;
    public const byte CollideBodies = 4;
    private const byte TrainingTargetObjectId = 29;

    /// <summary><c>DamageType</c>: 7 on contact, 2 an area each tick (§7). The others do nothing here.</summary>
    public const byte ContactDamageType = 7;
    public const byte AreaDamageType = 2;

    /// <summary><c>ShotProcessFlags</c> events (§4): the handler runs when its bit is set.</summary>
    public const uint FirstTickEvent = 0x40u;
    public const uint PreMoveEvent = 0x2u;
    public const uint HitThingEvent = 0x4u;
    public const uint HitSolidEvent = 0x8u;
    public const uint DeathEvent = 0x80u;

    /// <summary><c>ProcessType</c>s with a creature side built (§8, creature-status-effects.md).</summary>
    public const byte ModifyHealthProcess = 3;
    /// <summary>Type 2, <c>0x004ADE10</c>: the shot's death puts an object of its first data word
    /// down where it died; the Call to Arms flag (10) is refused while the keeper's standing flag
    /// is in the hand. Its Heart-edge nudge (<c>0x00455000</c>) is unread and absent.</summary>
    public const byte CreateObjectProcess = 2;
    public const byte InstantProcess = 34;
    public const byte SpeedProcess = 4;
    public const byte ArmourProcess = 5;
    /// <summary>Type 8, <c>0x004AE7C0</c>: <see cref="HungerProcessHelpings"/> helpings of hunger on the
    /// target creature. Returns 0. No shipped shot has it.</summary>
    public const byte HungerProcess = 8;
    private const int HungerProcessHelpings = 5;
    public const byte LightningProcess = 9;
    public const byte InvulnerableProcess = 10;
    public const byte FreezeProcess = 11;
    public const byte InvisibleProcess = 20;
    public const byte ReaperStunProcess = 29;
    /// <summary>Type 15, <c>0x004AE2A0</c>: the keeper's Chicken on the creature struck (<see cref="ChickenRules"/>).</summary>
    public const byte ChickenProcess = 15;
    /// <summary>Type 30, <c>0x004AF660</c>: the keeper's Inferno before each move (<see cref="InfernoRules"/>).</summary>
    public const byte InfernoProcess = 30;
    public const byte TremorProcess = 27;
    public const byte DrainProcess = 35;
    public const byte PoisonProcess = 38;

    /// <summary>Process 12 (<c>0x004AE120</c>), the Alarm trap's: message 47 to the shot's owner with
    /// its tile, and a UI call for the local player. Returns 0.</summary>
    public const byte AlarmProcess = 12;

    /// <summary>Process 21 (<c>0x00484940</c>), the Fear trap's: a stub returning 0. The Fear trap acts
    /// through its threat (traps.md §8).</summary>
    public const byte FearProcess = 21;

    /// <summary>Process 31 (<c>0x004AF8E0</c>), the gas clouds': <c>0x004B32A0</c> at radius 2, which
    /// counts nobody (<c>radius·(radius &gt;&gt; 12)</c> is 0), then, only for damage type 0, a kick of
    /// workers to state 210 on two draws of a second stream. Every shipped process-31 shot has damage
    /// type 2, so ours does nothing and the damage-type-0 kick is not built.</summary>
    public const byte GasProcess = 31;

    /// <summary>Process 22 (<c>0x004AEBD0</c>), the Boulder trap's, on the first tick: a rolling boulder
    /// (object 74) at the shot, the trap on its tile destroyed (<see cref="BoulderRules.Launch"/>).</summary>
    public const byte BoulderProcess = 22;

    /// <summary>Process 39 (<c>0x004B02E0</c>), the Jack In The Box's, on the first tick: the victim named
    /// by the second data word is struck and a Jack set walking (<see cref="JackInTheBoxRules.Spring"/>).</summary>
    public const byte JackInTheBoxProcess = 39;

    /// <summary>Damage type 1 (<c>0x004AC5A0</c>), the Spike's.</summary>
    public const byte SquareDamageType = 1;

    /// <summary>The Disruption shot: its type-3 handler sets the target to five percent or kills it (§8).</summary>
    public const byte DisruptionShotId = 43;

    /// <summary>A new shot from a definition, its data words the caller's (a spell's two words, or the
    /// parent's for a chained shot), its lifetime the definition's health, not yet moving.</summary>
    public static ShotState Spawn(
        WorldState world, ShotDef definition, PlayerId owner, int x, int y, int data1, int data2, int casterId,
        FightTargetKind targetKind, int targetId, PlayerId targetPlayerId, int targetTileIndex, int targetX, int targetY)
    {
        ShotState shot = world.SpawnShot(definition.ShotId, owner, x, y);
        shot.Health = definition.Health;
        shot.Data1 = data1;
        shot.Data2 = data2;
        shot.CasterId = casterId;
        shot.TargetKind = targetKind;
        shot.TargetId = targetId;
        shot.TargetPlayerId = targetPlayerId.Value;
        shot.TargetTileIndex = targetTileIndex;
        shot.TargetX = targetX;
        shot.TargetY = targetY;
        return shot;
    }

    /// <summary>The lobbed launch's flag (definition flags bit 4, vtable slot <c>+0x68</c>).</summary>
    public const uint Lobbed = 0x10u;

    /// <summary>The launch (§3): the definition's speed along the line to the aim, position units a
    /// tick; a shot already at its aim does not move. With an aim height, a massless shot also takes
    /// the pitched vertical velocity; a shot with mass keeps its height (gravity is unbuilt, Q398).</summary>
    public static void Launch(ShotState shot, ShotDef definition, int aimX, int aimY, int? aimZ = null)
    {
        shot.ViewHeading = new Dk2Angle((ushort)Steering.Bearing.Of(aimX - shot.PosX, aimY - shot.PosY));
        shot.Heading = shot.ViewHeading.Raw;
        shot.HasLaunchHeading = true;
        if (aimZ is { } height && definition.Mass == 0)
        {
            shot.VelZ = VerticalVelocity(shot, definition, aimX, aimY, height);
        }

        long dx = aimX - shot.PosX, dy = aimY - shot.PosY;
        long dist = Isqrt((dx * dx) + (dy * dy));
        if (dist == 0)
        {
            return;
        }

        shot.VelX = (int)(definition.Speed * dx / dist);
        shot.VelY = (int)(definition.Speed * dy / dist);
    }

    /// <summary><c>0x004AB8A0</c>'s third velocity word: speed shifted 4, times the cosine of the bearing
    /// of (horizontal distance, shot height less aim height), shifted 16; a lobbed shot adds 0x400.</summary>
    internal static int VerticalVelocity(ShotState shot, ShotDef definition, int aimX, int aimY, int aimZ)
    {
        long dx = Math.Abs((long)aimX - shot.PosX), dy = Math.Abs((long)aimY - shot.PosY);
        uint squares = unchecked((uint)((dx * dx) >> 12) + (uint)((dy * dy) >> 12));
        int horizontal = IntegerMath.SquareRoot(squares) << 6;
        int pitch = Steering.Bearing.Of(horizontal, shot.PosZ - aimZ);
        int vertical = (int)(((long)(definition.Speed << 4) * TrapRules.Cosine(pitch)) >> 16);
        return (definition.Flags & Lobbed) != 0 ? vertical + 0x400 : vertical;
    }

    /// <summary>A hit or death shot (§4): made where the parent is, aimed at the parent's target
    /// position, inheriting its data words, caster and target, and not launched — the shipped
    /// explosions and clouds stand where they are made.</summary>
    public static ShotState? Chain(SimulationContext context, ShotState parent, byte childType, bool onThing = false)
    {
        if (childType == 0 || !context.Database.Shots.TryGetValue(childType, out ShotDef? definition))
        {
            return null;
        }

        ShotState child = Spawn(context.World, definition, parent.OwnerPlayerId, parent.PosX, parent.PosY, parent.Data1, parent.Data2,
            parent.CasterId, parent.TargetKind, parent.TargetId, parent.TargetPlayerId, parent.TargetTileIndex, parent.TargetX, parent.TargetY);
        child.PosZ = parent.PosZ;
        child.CastByPossessed = parent.CastByPossessed;
        RequestTrail(context, child, parent.ViewHeading, parent.ViewHeight);
        // The hit-thing child is made with a zeroed heading word (0x004ABF1A); the hit-solid child takes
        // the parent's (0x004AB394). The death shot's argument is unread and keeps the parent's here.
        if (onThing)
        {
            child.Heading = 0;
        }

        context.Emit(SystemName, "shot_chained", $"shot={parent.Id} child={child.Id} type={definition.ShotId} data1={child.Data1} data2={child.Data2}");
        return child;
    }

    /// <summary>The collision's answer (§4a): a forced collision hits the target word's creature if
    /// its tag is live, whatever the overlap, and spends the word; otherwise the overlap finder's
    /// (<c>0x00451570</c>): the first standing creature, in the <see cref="SearchWindow"/>, the collide
    /// class admits — an enemy by alliance, a friend by owner — that <see cref="Overlaps"/> the shot.
    /// Traps are <see cref="FindTrapHit"/>; doors and objects are not looked for here; collide type 4
    /// looks only for bodies (<see cref="WalkBodies"/>); a shot aimed at a door is <see cref="HitsDoor"/>.</summary>
    public static CreatureState? FindHit(WorldState world, GameDatabase database, ShotState shot, ShotDef definition)
    {
        return FindHit(world, database, shot, definition, out _);
    }

    /// <summary>The object a forced shot strikes (<c>0x004ABD60</c>, <c>0x004ABD8C</c>-<c>0x004ABDBD</c>): any thing
    /// takes a forced hit but one off the map, in a hand or carried. The caller's search clears the word.</summary>
    internal static ObjectState? ForcedObject(WorldState world, ShotState shot)
    {
        return shot.ForcedCollision && shot.TargetKind == FightTargetKind.Object
            && world.ObjectById(shot.TargetId) is { InHand: false, CarriedByCreatureId: < 0 } thing ? thing : null;
    }

    /// <summary><see cref="FindHit(WorldState, GameDatabase, ShotState, ShotDef)"/>, with the found
    /// creature's place in the walk (a forced hit's is <see cref="long.MinValue"/>).</summary>
    public static CreatureState? FindHit(WorldState world, GameDatabase database, ShotState shot, ShotDef definition, out long bestOrder)
    {
        bestOrder = long.MaxValue;
        if (shot.ForcedCollision)
        {
            // 0x004ABD60: the word is cleared either way, and a dead target, or one off the map
            // (layer +0x16 = 2: in a hand or carried), is a miss with no search.
            shot.ForcedCollision = false;
            CreatureState? forced = shot.TargetKind == FightTargetKind.Creature ? world.CreatureById(shot.TargetId) : null;
            bestOrder = long.MinValue;
            return forced is null || forced.Activity == CreatureActivity.Dead || !CombatPitRules.IsOnTheMap(forced) ? null : forced;
        }
        byte mode = definition.CollideType;
        if (mode == CollideBodies)
        {
            return WalkBodies(world, database, shot, definition, out bestOrder);
        }

        if (mode == CollideNone)
        {
            return null;
        }

        if (mode != CollideBoth)
        {
            return Walk(world, database, shot, definition, enemies: mode == CollideEnemies, out bestOrder);
        }
        // Both (0x004AC330): a whole enemies walk, then, only if it found nothing (a trap included),
        // a whole friends walk.
        CreatureState? enemy = Walk(world, database, shot, definition, enemies: true, out bestOrder);
        if (enemy != null || FindTrapHit(world, shot, definition, out _) != null)
        {
            return enemy;
        }

        return Walk(world, database, shot, definition, enemies: false, out bestOrder);
    }

    /// <summary>One <c>0x00451570</c> walk with the enemies (<c>0x004B5800</c>) or friends
    /// (<c>0x004B58E0</c>) predicate: the first overlapping creature it admits, in
    /// <see cref="SearchWindow"/> order. When caster and target are one only that creature is
    /// looked at (<c>0x00451669</c>), else never the caster.</summary>
    private static CreatureState? Walk(WorldState world, GameDatabase database, ShotState shot, ShotDef definition, bool enemies, out long bestOrder)
    {
        bestOrder = long.MaxValue;
        var window = new SearchWindow(world, shot, definition);
        bool selfTarget = shot.TargetKind == FightTargetKind.Creature && shot.TargetId == shot.CasterId;
        CreatureState? best = null;
        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState candidate = creatures[i];
            // 0x004B580C, 0x004B58E9: one off the map (layer +0x16 = 2) is never hit. The hand takes a creature off it; an Imp's
            // drag of a casualty does not (0x0048B4A0, Q924).
            if ((candidate.Id == shot.CasterId) != selfTarget || CreatureDeathRules.IsCorpse(candidate) || candidate.InHand)
            {
                continue;
            }

            bool standing = !CreatureDeathRules.IsDown(candidate);
            bool admitted = enemies
                ? (standing && CombatRules.IsHostile(world, shot.OwnerPlayerId, candidate.OwnerPlayerId)) || TurncoatRules.IsActive(candidate)
                : standing && candidate.OwnerPlayerId == shot.OwnerPlayerId;
            if (!admitted)
            {
                continue;
            }

            long order = window.Order(candidate.Tile, ChainRank(candidate));
            if (order >= bestOrder)
            {
                continue;
            }

            // 0x004B5590 tests the height axis with the plane; the creature's height is level-scaled (0x004B5D80).
            CreatureDef creatureDef = database.CreatureById(candidate.CreatureTypeId);
            if (!Overlaps(shot, definition, candidate, creatureDef) || !HeightsOverlap(shot, definition, candidate, creatureDef, database))
            {
                continue;
            }

            best = candidate;
            bestOrder = order;
        }
        return best;
    }

    /// <summary>Collide type 4 (shots.md §8, Raise Dead): the same walk over bodies, the first one the
    /// overlap box admits in <see cref="SearchWindow"/> order, not the nearest; no owner or hostility test.
    /// A body off the map (<c>+0x16 == 2</c>: carried or held) is rejected, as the predicate <c>0x004B59B0</c> does.
    /// Ours, stated: the corpse's creature footprint stands for the body's, as <see cref="Overlaps"/> reads it.</summary>
    private static CreatureState? WalkBodies(WorldState world, GameDatabase database, ShotState shot, ShotDef definition, out long bestOrder)
    {
        bestOrder = long.MaxValue;
        var window = new SearchWindow(world, shot, definition);
        CreatureState? best = null;
        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState candidate = creatures[i];
            if (!CreatureDeathRules.IsCorpse(candidate) || !CombatPitRules.IsOnTheMap(candidate))
            {
                continue;
            }

            long order = window.Order(candidate.Tile, ChainRank(candidate));
            if (order >= bestOrder)
            {
                continue;
            }

            if (!Overlaps(shot, definition, candidate, database.CreatureById(candidate.CreatureTypeId)))
            {
                continue;
            }

            best = candidate;
            bestOrder = order;
        }
        return best;
    }

    /// <summary>The tiles <c>0x00451570</c> walks: from (position − reach) to (position + reach) on
    /// each axis, clamped to the map, row by row, each tile's chain from its head, the reach being
    /// half the shot's <c>+0x3C</c> (<c>0x00451585</c>), its <c>Radius</c>. A thing overlapping the
    /// shot from a tile outside it is not found.</summary>
    internal readonly struct SearchWindow
    {
        public SearchWindow(WorldState world, ShotState shot, ShotDef definition)
            : this(world, shot.PosX, shot.PosY, definition.Radius)
        {
        }

        public SearchWindow(WorldState world, int x, int y, int reach)
        {
            _width = world.Width;
            _x0 = Math.Max(0, (x - reach) >> 12);
            _x1 = Math.Min(world.Width - 1, (x + reach) >> 12);
            _y0 = Math.Max(0, (y - reach) >> 12);
            _y1 = Math.Min(world.Height - 1, (y + reach) >> 12);
        }

        private readonly int _width;
        private readonly int _x0;
        private readonly int _x1;
        private readonly int _y0;
        private readonly int _y1;

        /// <summary>Where a thing on <paramref name="tile"/> comes, lower first, or
        /// <see cref="long.MaxValue"/> outside; <paramref name="rankInTile"/> (0 up, under 2^33)
        /// orders one tile's chain from its head.</summary>
        public long Order(TilePos tile, long rankInTile)
        {
            return tile.X < _x0 || tile.X > _x1 || tile.Y < _y0 || tile.Y > _y1
                ? long.MaxValue
                : ((long)(tile.Y * _width + tile.X) << 33) + rankInTile;
        }
    }

    /// <summary>A creature's rank in its tile's chain: linked later (a higher
    /// <see cref="CreatureState.ChainOrder"/>) is nearer the head. A creature that changed tiles
    /// this turn keeps its rank until the relink (<c>TrapRules.RelinkCreatures</c>).</summary>
    private static long ChainRank(CreatureState creature)
    {
        return (long)int.MaxValue - creature.ChainOrder;
    }

    /// <summary>A trap's rank, after its tile's creatures. ASSUMED: DK2 links a trap into the
    /// same chain when made, so a creature already standing there when it was built sits behind it.</summary>
    private const long TrapRank = 1L << 32;

    /// <summary>The overlap test's plane axes (<c>0x004B5590</c>, §4a): a box, not a circle — on each
    /// horizontal axis the distance is under half the sum of the two radii, the shot's being twice its
    /// <c>Radius</c> (1638 for every creature shot) and the creature's its footprint. Plane only: a
    /// creature contact is a hit only with <see cref="HeightsOverlap"/> as well, which carries the test's
    /// height axis. Sampled once a tick, so a fast shot can pass a standing creature between two
    /// positions, as DK2's does.</summary>
    public static bool Overlaps(ShotState shot, ShotDef definition, CreatureState creature, CreatureDef creatureDef)
    {
        int half = ((definition.Radius << 1) + creatureDef.FootprintRadius.Raw) >> 1;
        return Math.Abs(shot.PosX - creature.PosX) < half && Math.Abs(shot.PosY - creature.PosY) < half;
    }

    /// <summary>The overlap test's height axis (<c>0x004B5590</c>, §4a): the vertical distance under the
    /// full sum of the two heights — the shot's, twice its <c>Radius</c> (its <c>0x004B7E10</c> vtable
    /// word), and the creature's, level-scaled as <c>0x004B5D80</c> reads it — and the test is strict, so
    /// at exactly the sum the shot passes. A creature contact is a hit only with <see cref="Overlaps"/> as
    /// well; other target classes retain their existing collision approximations (Q398).</summary>
    internal static bool HeightsOverlap(ShotState shot, ShotDef definition, CreatureState creature, CreatureDef creatureDef, GameDatabase database)
    {
        int shotHeight = 2 * definition.Radius;
        int creatureHeight = CreatureLevelRules.Scale((ushort)creatureDef.Height.Raw, CreatureLevelRules.Percent(database, CreatureStatId.HeightTiles, creature.Level));
        int heightLimit = shotHeight + creatureHeight;
        return Math.Abs(shot.PosZ - creature.PosZ) < heightLimit;
    }
    /// <summary><c>0x00451570</c> with predicate <c>0x004B5980</c>: the first on-map Training
    /// Target in tile/chain order that overlaps, excluding the caster as the ordinary shot walk does.
    /// The common flight boundary still omits height (Q398). Health is not a predicate condition.</summary>
    public static ObjectState? FindTrainingTarget(WorldState world, ShotState shot, ShotDef definition)
    {
        if (shot.TargetKind == FightTargetKind.Creature && shot.TargetId == shot.CasterId)
        {
            return null;
        }
        var window = new SearchWindow(world, shot, definition);
        ObjectState? best = null;
        long bestOrder = long.MaxValue;
        foreach (ObjectState candidate in world.Objects)
        {
            if (candidate.ObjectTypeId != TrainingTargetObjectId || !candidate.TileLink.IsLinked)
            {
                continue;
            }
            TilePos tile = world.TilePosition(candidate.TileLink.TileIndex);
            long order = window.Order(tile, (long)int.MaxValue - candidate.TileLink.Order);
            if (order >= bestOrder)
            {
                continue;
            }
            // The object vtable's radius is zero, unlike the physical definition's Width.
            int reach = definition.Radius;
            if (Math.Abs(shot.PosX - candidate.PosX) >= reach || Math.Abs(shot.PosY - candidate.PosY) >= reach)
            {
                continue;
            }
            best = candidate;
            bestOrder = order;
        }
        return best;
    }

    /// <summary>The trap the enemies and both predicates admit (<c>0x004B5800</c>): any completed trap,
    /// of any owner, that <c>0x004B5590</c> overlaps — counted <c>0x800</c> wide when its owner is the
    /// shot owner's enemy, else 0 wide (vtable <c>+0x3C</c>, <c>0x00402AD0</c>). The first in the
    /// <see cref="SearchWindow"/>, as <see cref="FindHit"/> takes its creature (<see cref="TrapRank"/>);
    /// heights dropped (Q398).</summary>
    public static TrapState? FindTrapHit(WorldState world, ShotState shot, ShotDef definition, out long order)
    {
        order = long.MaxValue;
        if (definition.CollideType is not (CollideEnemies or CollideBoth))
        {
            return null;
        }

        var window = new SearchWindow(world, shot, definition);
        TrapState? best = null;
        foreach (TrapState trap in world.Traps)
        {
            if (trap.UnderConstruction)
            {
                continue;
            }

            long at = window.Order(new TilePos(trap.X, trap.Y), TrapRank);
            if (at >= order)
            {
                continue;
            }

            int width = CombatRules.IsHostile(world, shot.OwnerPlayerId, trap.PlayerId) ? EnemyTrapWidth : 0;
            int half = ((definition.Radius << 1) + width) / 2;
            if (Math.Abs(shot.PosX - trap.PosX) >= half || Math.Abs(shot.PosY - trap.PosY) >= half)
            {
                continue;
            }

            best = trap;
            order = at;
        }
        return best;
    }

    /// <summary>The width <c>0x004B5590</c> gives a trap of an enemy of the shot's owner.</summary>
    public const int EnemyTrapWidth = 0x800;

    /// <summary><c>0x004AC420</c>'s amount: the data word, doubled for a sniper's shot (<c>+0x165</c>).</summary>
    public static int ContactAmount(ShotState shot)
    {
        return shot.Sniper ? unchecked(shot.Data1 * 2) : shot.Data1;
    }

    /// <summary>Contact damage on a trap (<c>0x004AC420</c>): the data word flat, with no owner test,
    /// whoever owns the trap.</summary>
    public static void ContactDamageTrap(SimulationContext context, ShotState shot, ShotDef definition, TrapState trap)
    {
        if (definition.DamageType != ContactDamageType || shot.Data1 <= 0)
        {
            return;
        }

        TrapRules.Damage(trap, -ContactAmount(shot));
        context.Emit(SystemName, "shot_trap_hit", $"shot={shot.Id} caster={shot.CasterId} trap={trap.Id} damage={ContactAmount(shot)} health={trap.Health}");
    }

    /// <summary>The quarter tile the two stand-ins below add to a shot's radius. DK2 hits a door or a
    /// pillar by the overlap box (§4a), which is not built for them (Q363, Q398).</summary>
    private const int StandInReach = 0x400;

    /// <summary>A shot aimed at a Heart reaches its pillar within its radius and the stand-in
    /// quarter tile. The original object's overlap box remains unbuilt (Q363).</summary>
    public static bool HitsHeart(WorldState world, GameDatabase database, ShotState shot, ShotDef definition)
    {
        if (shot.TargetKind != FightTargetKind.Heart || shot.TargetTileIndex < 0)
        {
            return false;
        }

        if (!HeartPillarRules.TryResolve(world, database, shot.TargetPlayerId, new HeartPillarId(shot.TargetId), out HeartPillarTarget pillar)
            || shot.TargetTileIndex != pillar.Tile.Y * world.Width + pillar.Tile.X)
        {
            return false;
        }

        int reach = CombatRules.ReachSquared(definition.Radius + StandInReach);
        return CombatRules.DistanceSquared(shot.PosX, shot.PosY, pillar.X.Raw, pillar.Y.Raw) < reach;
    }

    /// <summary>A shot aimed at a door reaches it as one at a heart does: within its radius and a
    /// quarter tile of the door's tile. Ours: the overlap with a door thing is unread (Q398,
    /// door-blocking.md §5).</summary>
    public static bool HitsDoor(WorldState world, ShotState shot, ShotDef definition, out DoorState? door)
    {
        door = shot.TargetKind == FightTargetKind.Door ? world.DoorById(shot.TargetId) : null;
        // Built and shut is all the predicates ask (0x004B586B, 0x004B5875; 0x004B55AE, 0x004B55BC): no health test, so a door killed or
        // sold this turn is still struck. They refuse a barricade too, which ours does not yet (Q1006).
        if (door is null || door.UnderConstruction || door.Open)
        {
            return false;
        }

        int reach = CombatRules.ReachSquared(definition.Radius + StandInReach);
        return CombatRules.DistanceSquared(shot.PosX, shot.PosY, CreatureState.CentreOf(door.X), CreatureState.CentreOf(door.Y)) < reach;
    }

    /// <summary>Contact damage on a door: the data word flat, as the health routine applies a door's
    /// delta (<c>0x004B2CE0</c>). The shooter's own door takes nothing (<c>0x004AC420</c>).</summary>
    public static void ContactDamageDoor(SimulationContext context, ShotState shot, ShotDef definition, DoorState door)
    {
        if (definition.DamageType != ContactDamageType || shot.Data1 <= 0 || door.PlayerId == shot.OwnerPlayerId)
        {
            return;
        }

        DoorRules.Damage(context, door, -ContactAmount(shot), shot.OwnerPlayerId);
        context.Emit(SystemName, "shot_door_hit", $"shot={shot.Id} caster={shot.CasterId} door={door.Id} damage={ContactAmount(shot)} health={door.Health}");
    }

    /// <summary>Contact damage (§7, <c>0x004AC420</c>): the data word flat, refused while the target's
    /// invulnerable word runs, through the melee blow's health routine and its multipliers. The fire a
    /// fire-category hit lights also consumes simulation draws (shot-effects.md §5).</summary>
    public static void ContactDamage(SimulationContext context, ShotState shot, ShotDef definition, CreatureState target)
    {
        if (definition.DamageType != ContactDamageType || shot.Data1 <= 0 || CreatureDeathRules.IsCorpse(target))
        {
            return;
        }

        if (StatusEffectRules.IsInvulnerable(target))
        {
            return;
        }

        GameDatabase database = context.Database;
        // 0x004AC589: both callers (0x004ABFD2, 0x004B25B6) pass the shot's owner (+0x28).
        StatusEffectRules.IgniteWeakTarget(context, definition, target, 10, shot.OwnerPlayerId);
        if (CreatureDeathRules.IsDown(target))
        {
            return;
        }

        int landed = StatusEffectRules.Hurt(context.World, database, database.CreatureById(target.CreatureTypeId), target, ContactAmount(shot), shot.OwnerPlayerId);
        context.Emit(SystemName, "shot_hit", $"shot={shot.Id} type={definition.ShotId} caster={shot.CasterId} target={target.Id} damage={ContactAmount(shot)} landed={landed} health={target.Health}");
    }

    /// <summary>Contact damage on a heart: the data word flat, with the shooter's owner as the
    /// source — in DK2 the shot strikes an Arch Pillar and the health routine hands the delta to
    /// the owner's heart (<c>0x004DA200</c>, Q363).</summary>
    public static void ContactDamageHeart(SimulationContext context, ShotState shot, ShotDef definition)
    {
        if (definition.DamageType != ContactDamageType || shot.Data1 <= 0)
        {
            return;
        }

        WorldState world = context.World;
        if (world.Player(shot.TargetPlayerId).HeartHealth <= 0)
        {
            return;
        }

        bool killed = HeartSoundRules.Damage(context, SystemName, shot.TargetPlayerId, ContactAmount(shot), shot.OwnerPlayerId);
        CombatMessageRules.HeartDamaged(context, shot.TargetPlayerId);
        context.Emit(SystemName, "shot_heart_hit",
            $"shot={shot.Id} caster={shot.CasterId} heart={shot.TargetPlayerId} damage={ContactAmount(shot)} health={world.Player(shot.TargetPlayerId).HeartHealth}{(killed ? " destroyed" : "")}");
    }

    /// <summary>Area damage each tick (§7, <c>0x004AC6D0</c>): over the tiles within <c>data2</c> of the
    /// shot, clamped to the map, row by row, each tile's things in chain order. A creature not of the
    /// shot's owner whose invulnerable word is clear, and a trap or door not of the owner unless the
    /// shot's category is 7 (gas), within <c>data2</c> tiles takes <c>d × (R − dist) / R</c>, where
    /// <c>d</c> starts as <c>data1</c> and <b>becomes each hit's result</b>, so later things take less.
    /// A zero radius hurts nobody — the Firebomb's explosion inherits its spell's zero (§7).</summary>
    /// <remarks>Not built: objects of another owner, which DK2 also hits (and which then shrink
    /// <c>d</c>). Ours orders a tile's things as creatures newest-linked first, then its trap, then its
    /// door, the static things having been linked when made. The arithmetic is DK2's 32-bit
    /// (<c>0x004AC773</c>–<c>0x004AC8B7</c>), so from 12 tiles the squared radius wraps as it does there.</remarks>
    public static void AreaDamage(SimulationContext context, ShotState shot, ShotDef definition)
    {
        if (definition.DamageType != AreaDamageType || shot.Data1 <= 0 || shot.Data2 <= 0)
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        int tiles = shot.Data2;
        int radius = unchecked(tiles << 12);
        uint radiusSquared = unchecked((uint)((radius * radius) >> 12));
        int centreX = shot.PosX >> 12, centreY = shot.PosY >> 12;
        int x0 = Math.Max(0, centreX - tiles), x1 = Math.Min(world.Width - 1, centreX + tiles);
        int y0 = Math.Max(0, centreY - tiles), y1 = Math.Min(world.Height - 1, centreY + tiles);
        bool sparesStatics = definition.AttackCategory == GasCategory;

        List<(int Tile, int Rank, object Thing)> things = [];
        foreach (CreatureState c in world.Creatures)
        {
            if (c.OwnerPlayerId == shot.OwnerPlayerId || CreatureDeathRules.IsCorpse(c) || !CombatPitRules.IsOnTheMap(c))
            {
                continue;
            }

            if (c.Tile.X < x0 || c.Tile.X > x1 || c.Tile.Y < y0 || c.Tile.Y > y1)
            {
                continue;
            }

            things.Add(((c.Tile.Y * world.Width) + c.Tile.X, -c.ChainOrder, c));
        }
        if (!sparesStatics)
        {
            foreach (TrapState t in world.Traps)
            {
                if (t.PlayerId != shot.OwnerPlayerId && t.X >= x0 && t.X <= x1 && t.Y >= y0 && t.Y <= y1)
                {
                    things.Add(((t.Y * world.Width) + t.X, 1, t));
                }
            }

            foreach (DoorState d in world.Doors)
            {
                if (d.PlayerId != shot.OwnerPlayerId && d.X >= x0 && d.X <= x1 && d.Y >= y0 && d.Y <= y1)
                {
                    things.Add(((d.Y * world.Width) + d.X, 2, d));
                }
            }
        }
        things.Sort((a, b) => a.Tile != b.Tile ? a.Tile.CompareTo(b.Tile) : a.Rank.CompareTo(b.Rank));

        int damage = shot.Data1;
        foreach ((_, _, object thing) in things)
        {
            (int px, int py) = thing switch
            {
                CreatureState c => (c.PosX, c.PosY),
                TrapState t => (t.PosX, t.PosY),
                DoorState d => (CreatureState.CentreOf(d.X), CreatureState.CentreOf(d.Y)),
                _ => (0, 0),
            };
            if (thing is CreatureState invulnerable && StatusEffectRules.IsInvulnerable(invulnerable))
            {
                continue;
            }

            if (damage == 0)
            {
                continue;
            }

            uint distanceSquared = TrapRules.DistanceSquared(shot.PosX, shot.PosY, px, py);
            if (distanceSquared >= radiusSquared)
            {
                continue;
            }

            int root = (int)Isqrt(unchecked((uint)(distanceSquared << 12)));
            damage = unchecked((radius - root) * damage) / radius;
            if (damage <= 0)
            {
                continue; // the health routine returns at once on a zero delta; a wrapped negative is not modelled
            }

            switch (thing)
            {
                case CreatureState target when !CreatureDeathRules.IsDown(target):
                    int landed = StatusEffectRules.Hurt(world, database, database.CreatureById(target.CreatureTypeId), target, damage, shot.OwnerPlayerId); // 0x004AC8CD
                    context.Emit(SystemName, "shot_area_hit", $"shot={shot.Id} type={definition.ShotId} target={target.Id} damage={damage} landed={landed} health={target.Health}");
                    break;
                case TrapState trap:
                    TrapRules.Damage(trap, -damage);
                    context.Emit(SystemName, "shot_area_trap_hit", $"shot={shot.Id} type={definition.ShotId} trap={trap.Id} damage={damage} health={trap.Health}");
                    break;
                case DoorState door:
                    DoorRules.Damage(context, door, -damage, shot.OwnerPlayerId);
                    context.Emit(SystemName, "shot_area_door_hit", $"shot={shot.Id} type={definition.ShotId} door={door.Id} damage={damage} health={door.Health}");
                    break;
            }
        }
    }

    /// <summary>Damage type 1 each tick (<c>0x004AC5A0</c>): over the tiles from the shot's tile less
    /// <c>data2</c> to <b>below</b> it plus <c>data2</c> on each axis — half-open, so <c>data2</c> 1 is
    /// the 2x2 square north-west of the shot's tile — in the map, a creature not of the shot's owner
    /// with its invulnerable word clear takes <c>data1</c> flat. No falloff and no trap or door; the
    /// object-74 arm (half) is not built, as objects are not hit here. Ours walks the creature list,
    /// where DK2 walks the tiles and their chains: flat damage, so only the order of events differs; a
    /// body, a held creature and a dying one are left out as the health routine refuses them.</summary>
    public static void SquareDamage(SimulationContext context, ShotState shot, ShotDef definition)
    {
        if (definition.DamageType != SquareDamageType || shot.Data1 <= 0)
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        int tileX = shot.PosX >> 12, tileY = shot.PosY >> 12;
        EntityList<CreatureState> creatures = world.Creatures;
        for (int i = 0; i < creatures.Count; i++)
        {
            CreatureState target = creatures[i];
            if (target.OwnerPlayerId == shot.OwnerPlayerId || CreatureDeathRules.IsCorpse(target) || !CombatPitRules.IsOnTheMap(target))
            {
                continue;
            }

            TilePos at = target.Tile;
            if (at.X < tileX - shot.Data2 || at.X >= tileX + shot.Data2 || at.Y < tileY - shot.Data2 || at.Y >= tileY + shot.Data2)
            {
                continue;
            }

            if (!world.Contains(at) || StatusEffectRules.IsInvulnerable(target) || CreatureDeathRules.IsDown(target))
            {
                continue;
            }

            int landed = StatusEffectRules.Hurt(world, database, database.CreatureById(target.CreatureTypeId), target, shot.Data1, shot.OwnerPlayerId); // 0x004AC661/0x004AC688
            context.Emit(SystemName, "shot_square_hit", $"shot={shot.Id} type={definition.ShotId} target={target.Id} damage={ContactAmount(shot)} landed={landed} health={target.Health}");
        }
    }

    /// <summary>The attack category (shot <c>+0x51</c>) whose area damage spares traps and doors (gas).</summary>
    public const byte GasCategory = 7;

    /// <summary>The process handler (§8) for one event, when the definition's flags wire it: on the
    /// creature struck, else the shot's target creature (<c>+0x147</c>, which a hit overwrites). The
    /// data words are the spell's; seconds become ticks at the original rate. Types without a
    /// creature side built (28 guided, 34 instant, and the unread ones) do nothing (Q394, Q395).</summary>
    /// <returns>False when DK2's handler returns 0 and ours honours it, which is
    /// <see cref="HungerProcess"/> alone: the pre-move, hit-solid and death callers then end the shot's
    /// update (<c>0x004AB314</c>, <c>0x004AB4AA</c>, <c>0x004AB667</c>). The other handlers' results are not mirrored.</returns>
    public static bool Process(SimulationContext context, ShotState shot, ShotDef definition, uint eventBit, CreatureState? struck)
    {
        if ((definition.ShotProcessFlags & eventBit) == 0)
        {
            return true;
        }

        WorldState world = context.World;
        if (definition.ProcessType == 25)
        {
            if (eventBit == FirstTickEvent && shot.Data1 != 0)
            {
                var request = new SightRegionRequest(shot.OwnerPlayerId,
                    new TilePos(shot.PosX >> 12, shot.PosY >> 12),
                    unchecked((ushort)shot.Health), unchecked((ushort)shot.Data1));
                context.Events.Emit(new SimEvent(context.Tick, SystemName, "sight_region_requested", $"shot={shot.Id}")
                {
                    SightRegion = request,
                });
            }
            // 0x004AF1BF, every call after the first (the pre-move event): with twenty updates left, for the owner's screen alone.
            else if (eventBit != FirstTickEvent && shot.Health == 20)
            {
                RequestShotSound(context, shot, definition, ThingSoundEvent.SightOfEvilEnding,
                    viewerOnlyFor: new PlayerId(shot.OwnerPlayerId));
            }

            return true;
        }
        if (definition.ProcessType == ReaperRules.ProcessType)
        {
            ReaperRules.Create(context, shot);
            return true;
        }
        if (definition.ProcessType == TremorProcess)
        {
            TremorRules.Start(context, shot);
            return true;
        }
        if (definition.ProcessType == CreateObjectProcess)
        {
            CreateObject(context, shot);
            return true;
        }
        if (definition.ProcessType == InfernoProcess)
        {
            InfernoRules.Burn(context, shot);
            return true;
        }
        if (definition.ProcessType == AlarmProcess)
        {
            world.Messages.Post(world, shot.OwnerPlayerId, PlayerMessageKind.AlarmRaised, shot.PosX >> 12, shot.PosY >> 12);
            context.Emit(SystemName, "alarm_raised_by_trap", $"shot={shot.Id} player={shot.OwnerPlayerId} at={shot.PosX >> 12},{shot.PosY >> 12}");
            return true;
        }
        if (definition.ProcessType is FearProcess or GasProcess)
        {
            return true;
        }

        if (definition.ProcessType == BoulderProcess)
        {
            BoulderRules.Launch(context, shot);
            return true;
        }
        if (definition.ProcessType == JackInTheBoxProcess)
        {
            JackInTheBoxRules.Spring(context, shot);
            return true;
        }
        if (definition.ProcessType == WindRules.ProcessType)
        {
            WindRules.Blow(context, shot);
            return true;
        }
        if (definition.ProcessType == RaiseDeadRules.ProcessType)
        {
            RaiseDeadRules.Raise(context, shot);
            return true;
        }
        if (definition.ProcessType is ImpCreationRules.CreateCreatureProcess or ImpCreationRules.CreateSingleCreatureProcess)
        {
            ImpCreationRules.FromShot(context, shot);
            return true;
        }
        if (definition.ProcessType == PossessionRules.ProcessType && struck is null && shot.TargetKind == FightTargetKind.Object)
        {
            if (world.ObjectById(shot.TargetId) is { } thing)
            {
                PossessionRules.StrikeObject(context, thing);
            }

            return true;
        }
        CreatureState? target = struck ?? (shot.TargetKind == FightTargetKind.Creature ? world.CreatureById(shot.TargetId) : null);
        if (definition.ProcessType == HungerProcess)
        {
            if (target is not null && !CreatureDeathRules.IsCorpse(target))
            {
                EatingRules.AddHelpings(context.Database, target, HungerProcessHelpings);
                context.Emit(SystemName, "shot_hunger_added", $"shot={shot.Id} target={target.Id} hunger={target.HungerNeed}");
            }

            return false;
        }
        if (target is null)
        {
            if (definition.ProcessType == InstantProcess)
            {
                shot.Health = 0;
            }

            return true;
        }
        CreatureDef definitionOfTarget = context.Database.CreatureById(target.CreatureTypeId);
        int perSecond = SimulationTiming.OriginalTicksPerGameSecond;
        switch (definition.ProcessType)
        {
            case InstantProcess:
                // The shot is moved onto its target and the collision forced (§8, type 34): here it stands on
                // the target and the finder takes it this tick; no live target and the shot dies.
                if (struck is null && !CreatureDeathRules.IsDown(target))
                {
                    shot.PosX = target.PosX;
                    shot.PosY = target.PosY;
                    shot.ForcedCollision = true;
                }
                else if (struck is null)
                {
                    shot.Health = 0;
                }

                break;
            case ModifyHealthProcess: ModifyHealth(context, shot, definition, target, definitionOfTarget); break;
            case SpeedProcess: StatusEffectRules.ModifySpeed(context, target, shot.Data1, shot.Data2); break;
            case ArmourProcess: target.ArmourTicks = shot.Data1; break;
            case LightningProcess: StatusEffectRules.Lightning(context, target, definitionOfTarget, shot.Data1, shot.CasterId, shot.OwnerPlayerId); break;
            case InvulnerableProcess: target.InvulnerableTicks = shot.Data1 * perSecond; break;
            case FreezeProcess: StatusEffectRules.Freeze(context, target, definitionOfTarget, shot.Data1 * perSecond); break;
            case InvisibleProcess: StatusEffectRules.MakeInvisible(context, target, shot.Data1 * perSecond); break;
            case ReaperStunProcess: StatusEffectRules.Stun(context, target, definitionOfTarget); break;
            case DrainProcess: StatusEffectRules.Drain(context, target, definitionOfTarget, world.CreatureById(shot.CasterId), shot.Data1, shot.OwnerPlayerId); break;
            // 0x004B02B3-0x004B02C4: +0x13D (Data1) is pushed first, so 0x0048CC50 stores it as the
            // countdown +0x45D; +0x141 (Data2) becomes the per-tick damage +0x45F.
            case PoisonProcess: StatusEffectRules.Poison(context, target, shot.Data1, shot.Data2, shot.OwnerPlayerId); break;
            case ChickenProcess: ChickenRules.Strike(context, shot, target, definitionOfTarget); break;
            case TurncoatRules.ProcessType: TurncoatRules.Strike(context, shot, target, definitionOfTarget); break;
            case PossessionRules.ProcessType: PossessionRules.Strike(context, target); break;
        }

        return true;
    }

    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-create-gold.md")]
    private static void CreateObject(SimulationContext context, ShotState shot)
    {
        WorldState world = context.World;
        var tile = new TilePos(shot.PosX >> 12, shot.PosY >> 12);
        if (!world.Contains(tile) || context.Database.ObjectById((byte)shot.Data1) is not { } definition)
        {
            return;
        }

        if (shot.Data1 == CallToArmsRules.ObjectTypeId && world.HasPlayer(shot.OwnerPlayerId))
        {
            // 0x004ADEB7-0x004ADF0A: with no flag standing (none, or one in the hand) the interface flies its tablet. The
            // flag is made either way; beside one in the hand its own activation removes it (0x004BDDD9).
            if (!CallToArmsRules.IsLive(world, world.Player(shot.OwnerPlayerId)))
            {
                context.RequestView(SystemName, new ScriptedViewRequest(ScriptedViewKind.CallToArmsRaised, shot.OwnerPlayerId,
                    shot.PosX, tile, false, Value2: shot.PosY));
            }
        }

        ObjectState made = world.SpawnObject(context.Database, (byte)shot.Data1, shot.OwnerPlayerId, tile.Y * world.Width + tile.X);
        made.ProcessState = definition.StartState;
        made.PosX = shot.PosX;
        made.PosY = shot.PosY;
        if (made.ObjectTypeId == FloorGold.FloorGoldObjectId)
        {
            made.GoldHeld = Math.Max(0, shot.Data2);
            made.OwnerPlayerId = PlayerIds.Neutral;
            made.PosZ = Math.Max(shot.PosZ + FloorHeightRules.Ordinary,
                FloorHeightRules.At(world, context.Database, made.PosX, made.PosY));
            made.ProcessState = ObjectLandingRules.FallingState; // 0x004ADFAF
        }
        context.Emit(SystemName, "shot_object_created", $"shot={shot.Id} object={made.Id} type={shot.Data1} tile={tile.X},{tile.Y}");
    }

    /// <summary>Type 3, <c>0x004ADB30</c> (§8): nothing for <c>IsHorny</c>; fire ignition precedes the
    /// health-change refusal (shot-effects.md §5). Disruption sets five percent of the level-scaled maximum, or
    /// kills under it; every other carrier heals the lesser of its data word and the missing
    /// health — through the health routine, which refuses <c>OnlyAttackableByHorny</c> and lets a
    /// target over its maximum lose the excess — after <c>SetState(1)</c>, which interrupts what the
    /// target was doing, its walk included, unless it is frozen, keeper-bound, a Combat Pit fighter or
    /// attacking abnormal targets (rebellion.md §7.2).</summary>
    public static void ModifyHealth(SimulationContext context, ShotState shot, ShotDef definition, CreatureState target, CreatureDef targetDef)
    {
        if (((targetDef.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny) || CreatureDeathRules.IsCorpse(target))
        {
            return;
        }

        WorldState world = context.World;
        GameDatabase database = context.Database;
        StatusEffectRules.IgniteWeakTarget(context, definition, target, 5, shot.OwnerPlayerId);
        if (CreatureDeathRules.IsDown(target))
        {
            return;
        }

        int max = CreatureHealthRules.MaxHealth(database, targetDef, target);
        if (definition.ShotId == DisruptionShotId)
        {
            int floor = max * 5 / 100;
            int landed = floor == 0 || target.Health < floor
                ? CreatureHealthRules.Apply(database, targetDef, target, -target.Health, shot.OwnerPlayerId)
                : StatusEffectRules.Hurt(world, database, targetDef, target, target.Health - floor, shot.OwnerPlayerId);
            context.Emit(SystemName, "disrupted", $"shot={shot.Id} target={target.Id} landed={landed} health={target.Health}");
            return;
        }
        int amount = Math.Min(shot.Data1, max - target.Health);
        // Keep SetState's hand refusal local until its general InHand guard is built (Q503).
        if (amount > 0 && target.FrozenTicks == 0 && !target.InHand && !PrisonRules.HasKeeperBinding(target)
            && !target.CombatPitFighter && !target.AttackAbnormalTargets
            && CreatureStateMachine.TrySetState(context.Hooks, target, CreatureStateMachine.Idle, context.Tick.Value))
        {
            target.StopMoving(); // DK2 moves only a walking state (0x0048A23B), so the route goes with the state
        }
        // 0x004B2CE0 refuses a creature whose kind is OnlyAttackableByHorny for a positive delta too.
        // Both arms pass the shot's owner (+0x28) as the source (0x004ADCE0, 0x004ADDF8).
        int healed = amount >= 0
            ? ((targetDef.Flags & CreatureFlags.OnlyAttackableByHorny) == CreatureFlags.OnlyAttackableByHorny) ? Refused(target, shot.OwnerPlayerId) : CreatureHealthRules.Apply(database, targetDef, target, amount, shot.OwnerPlayerId)
            : StatusEffectRules.Hurt(world, database, targetDef, target, -amount, shot.OwnerPlayerId);
        context.Emit(SystemName, "healed", $"shot={shot.Id} type={definition.ShotId} caster={shot.CasterId} target={target.Id} amount={amount} landed={healed} health={target.Health}");
    }

    /// <summary>0x004B2CE0 stamps the source (+0x36) before any refusal.</summary>
    private static int Refused(CreatureState target, byte source)
    {
        target.HealthSourcePlayerId = source;
        return 0;
    }

    /// <summary>A position the shot may occupy: on the map and not a solid tile.</summary>
    public static bool Passable(WorldState world, WorldSteering navigation, int x, int y)
    {
        int tx = x / Fp32.One, ty = y / Fp32.One;
        return x >= 0 && y >= 0 && world.Contains(tx, ty) && !NavBytes.IsSolid(navigation.NavByte(tx, ty));
    }

    public static long Isqrt(long value)
    {
        if (value <= 0)
        {
            return 0;
        }

        long root = (long)Math.Sqrt(value);
        while (root * root > value)
        {
            root--;
        }

        while ((root + 1) * (root + 1) <= value)
        {
            root++;
        }

        return root;
    }
}
