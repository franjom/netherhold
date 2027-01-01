// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Hunger and the chicken that answers it.</summary>
/// <remarks><para>Read from the original's own <c>HungerState.cpp</c>, every number with
/// it (docs/research/eating.md). Hunger is an accumulator DK2's dump calls
/// <c>HungerNeed</c>: the clock <b>adds</b> <c>HungerFill</c> every
/// <c>HungerRate</c> seconds and caps nothing, hungry means
/// <c>HungerNeed &gt;= HungerFill</c>, and one chicken pays off one in a hatchery
/// (<see cref="Eat"/>) against all of it in a prison (<see cref="EatInPrison"/>).</para>
/// <para>Trap: the hatchery search matches the object <i>id</i> 9 where the
/// prison search matches the <see cref="ObjectFlags.TypeFood"/> <i>flag</i>, and
/// two records carry it — the Chicken and the Torture Pendulum.</para></remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/eating.md")]
public static class EatingRules
{
    /// <summary>No chicken chosen — <see cref="CreatureState.TargetObjectId"/>'s idle value.</summary>
    public const int NoChicken = -1;

    /// <summary>DK2 state 91 (<c>0x5B</c>): find a hatchery and walk there in state 7,
    /// resuming in <see cref="InHatcheryState"/> (<c>eating.md</c> §2, <c>travel-states.md</c>
    /// §8). Group 7, category Eating, like the rest of the chain.</summary>
    public const int FindHatcheryState = 91;

    /// <summary>DK2 state 92 (<c>0x5C</c>): standing in the hatchery, choosing the nearest
    /// chicken and walking to it in state 6, resuming in <see cref="EatState"/>.</summary>
    public const int InHatcheryState = 92;

    /// <summary>DK2 state 93 (<c>0x5D</c>): eating the chosen chicken.</summary>
    public const int EatState = 93;

    /// <summary>DK2 state 94 (<c>0x5E</c>): after the meal — back to
    /// <see cref="InHatcheryState"/> while a helping is owed, else idle.</summary>
    public const int AfterMealState = 94;

    /// <summary>How near a prisoner must be to eat: one tile, squared, in whole tiles.
    /// <para>The hatchery's state 93 does not use it: it tests
    /// <c>(|dx|² &gt;&gt; 12) + (|dy|² &gt;&gt; 12) &lt;= 0x1000</c> on the fixed-point
    /// positions (<c>CreatureEatSystem.Fetching</c>, ADR-0786). The prison's own test
    /// (<c>0x00473750</c>) is unread.</para></summary>
    public const int ReachTilesSquared = 1;

    /// <summary>How long between attempts to go and eat: <b>one game second</b>.
    /// <para>The original refuses another attempt until four game ticks have
    /// passed, which is one game second on every shipped level (Q1/Q132) — and
    /// the prison's copy of the test reads
    /// <c>TimeBetweenReattemptingHungerSeconds</c>, also 4, so the two paths
    /// retry at the same rate whichever way the unit is read.</para></summary>
    public static int RetryTicks
    {
        get
        {
            return SimulationTiming.TicksPerSecond;
        }
    }

    /// <summary>How much hunger one period adds, and the level of it a creature will not
    /// tolerate: the record's <c>HungerFill</c> scaled by creature stat row 9.
    /// <para>Row 9 is 100% at every level in the shipped table, so this is
    /// <c>HungerFill</c> exactly and the scaling is invisible. Applied anyway
    /// because the original applies it, and a mod that edits row 9 would show
    /// the difference.</para></summary>
    public static int HungerFill(GameDatabase database, CreatureDef creature, int level)
    {
        return CreatureLevelRules.Scale(
            creature.HungerFill,
            CreatureLevelRules.Percent(database, CreatureStatId.HungerFill, level));
    }

    /// <summary>Adds this many level-scaled helpings to a creature's hunger at once, as creature
    /// trigger action 29 (<c>0x0049AE90</c>, one) and shot process 8 (<c>0x004AE7C0</c>, five) do
    /// through <c>0x00477B10</c>: a plain 32-bit add, no cap and no event. The helping is scaled and
    /// truncated before it is multiplied.</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/00477B10.md")]
    public static void AddHelpings(GameDatabase database, CreatureState creature, int helpings)
    {
        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        int fill = HungerFill(database, definition, creature.Level);
        creature.HungerNeed = unchecked(creature.HungerNeed + (fill * helpings));
    }

    /// <summary>Seconds between one helping of hunger and the next — the record's
    /// <c>HungerRate</c>, which is 180 for a Goblin and 220 for a Bile Demon.
    /// <para>The original converts it to ticks as it loads the record
    /// (<c>value × ticks-per-second &gt;&gt; 12</c>, the shift undoing the
    /// field's fixed point), the same arithmetic
    /// <see cref="SimulationTiming.TicksFromSeconds"/> does — and incidental
    /// corroboration that variable 19 is ticks per game second, since
    /// <c>TimeAwake</c> and <c>TimeSleep</c> get the same multiply without the
    /// shift.</para></summary>
    public static int HungerRateSeconds(CreatureDef creature)
    {
        return creature.HungerRate.Raw / Fp32.One;
    }

    /// <summary>Whether this creature will <b>set out</b> to eat:
    /// <c>HungerNeed &gt;= HungerFill</c>, which is the original's own entry
    /// test in the routine that drives needs.
    /// <para>Not the same question as <see cref="StillOwesFood"/>: the pair is a
    /// hysteresis. Going to eat costs a walk, so it takes a full helping to
    /// start one, and once a creature is standing over the birds it eats until it
    /// owes nothing — which is how <c>HungerFill</c> means "chickens needed to be
    /// full" while each bird pays off one.</para></summary>
    public static bool IsHungry(
        GameDatabase database, CreatureDef creature, CreatureState state)
    {
        int fill = HungerFill(database, creature, state.Level);
        return fill > 0 && state.HungerNeed >= fill;
    }

    /// <summary>Whether this creature has anything left to pay off at all:
    /// <c>HungerNeed &gt; 0</c>.
    /// <para>The original stores <c>HungerNeed != 0</c> in a byte the moment a
    /// chicken goes down, and its eating states branch on that byte to go round
    /// again — so a Bile Demon eats five birds in a row rather than one and a
    /// long wait. UNKNOWN which state re-enters which (Q174); that the loop is
    /// keyed on this number is not.</para></summary>
    public static bool StillOwesFood(CreatureState state)
    {
        return state.HungerNeed > 0;
    }

    /// <summary>Whether this object is food by the <b>flag</b> — the test the original's
    /// <i>prison</i> search uses, and the one that lets a Torture Pendulum
    /// count. Not used by the hatchery path; see the type summary.</summary>
    public static bool IsFood(GameDatabase database, ObjectState thing)
    {
        return database.ObjectById(thing.ObjectTypeId)?.IsFood == true;
    }

    /// <summary>Whether this object is a chicken a creature could walk up to and eat: the
    /// hatchery search's own test (object id 9) plus "not in somebody's hands",
    /// which the original applies at the moment of eating rather than of
    /// choosing.</summary>
    public static bool IsEdibleChicken(ObjectState thing)
    {
        return thing.ObjectTypeId == HatcheryRules.ChickenObjectId
        && thing.CarriedByCreatureId < 0
        && !thing.InHand;
    }

    /// <summary>The hatchery this creature is standing in, or null. The original's test
    /// is the tile underfoot: its room must be type 4 <b>and</b> owned by the
    /// creature's own keeper — an allied hatchery does not feed you, because the
    /// "allow allied" argument is passed as false.</summary>
    public static RoomInstance? HatcheryUnder(
        WorldState world, GameDatabase database, CreatureState creature)
    {
        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;
        RoomInstance? room = RoomIndex.RoomAt(world, database, here);
        return IsHatcheryOf(room, creature.OwnerPlayerId) ? room : null;
    }

    /// <summary><c>0x004DEC40</c>, state 92's room test: the creatures standing on the room's tiles whose
    /// resolved category is Eating (8) number no more than the room's capacity (<c>+0xA7</c>, the Hatchery's
    /// slab count). The asker counts itself.</summary>
    public static bool EatersWithinCapacity(WorldState world, RoomInstance room)
    {
        if (!AutoFurnitureRules.TryTotalCapacity(world, room, out int capacity))
        {
            return true;
        }

        int eaters = 0;
        foreach (CreatureState c in world.Creatures)
        {
            if (!c.InHand && CreatureStateMachine.HasState(c) && world.Contains(c.Tile)
                && NeedRules.ResolvedCategory(c) == CreatureStateCategory.Eating
                && Contains(room, world.TileIndex(c.Tile)))
            {
                eaters++;
            }
        }

        return eaters <= capacity;
    }

    /// <summary>A hatchery of this keeper's, and not of an ally's.</summary>
    public static bool IsHatcheryOf(RoomInstance? room, int playerId)
    {
        return room is not null
        && room.Definition.TypeId == RoomTypeId.Hatchery
        && room.OwnerPlayerId == playerId;
    }

    /// <summary>The nearest chicken in this room by <b>straight-line squared distance</b>, state 92's
    /// ranking (<c>0x00463587</c>-<c>0x00463663</c>), and deliberately not a path length.
    /// <para>Along the slab chain from the first slab, each tile's first chicken in its thing chain (<c>0x004537E0(9)</c>) is
    /// ranked from the creature's own point, each term squared and shifted right by 12 in 32 bits, and kept
    /// when strictly nearer (unsigned, from <c>0xFFFFFFFF</c>) and its tile holds no obstacle
    /// (<c>0x00453600</c>, asked only of a nearer bird). Ties keep the first met.</para></summary>
    public static ObjectState? NearestChickenIn(
        WorldState world, GameDatabase database, RoomInstance room, int fromX, int fromY)
    {
        ObjectState? best = null;
        uint bestDistance = uint.MaxValue;

        EntityList<ObjectState> objects = world.Objects;
        foreach (int tile in SlabChain.Order(world, room))
        {
            // The tile's first chicken from the chain's head (the latest to arrive, ThingTileLink).
            ObjectState? thing = null;
            for (int i = 0; i < objects.Count; i++)
            {
                ObjectState candidate = objects[i];
                if (candidate.TileLink.TileIndex != tile || !IsEdibleChicken(candidate))
                {
                    continue;
                }

                if (thing is null || candidate.TileLink.Order > thing.TileLink.Order)
                {
                    thing = candidate;
                }
            }
            if (thing is null)
            {
                continue;
            }

            long dx = Math.Abs((long)fromX - thing.PosX);
            long dy = Math.Abs((long)fromY - thing.PosY);
            uint distance = unchecked((uint)((dx * dx) >> 12) + (uint)((dy * dy) >> 12));
            if (distance >= bestDistance)
            {
                continue;
            }
            // 0x00453600 is asked of the tile under the bird's point; ours' Hatchery pillars are virtual.
            var under = new TilePos(thing.PosX >> 12, thing.PosY >> 12);
            if (CasinoStep.HasObstacle(world, database, (under.Y * world.Width) + under.X)
                || ChickenMovementRules.HasHatcheryPillar(world, database, under))
            {
                continue;
            }

            best = thing;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>As above, from the centre of <paramref name="from"/>.</summary>
    public static ObjectState? NearestChickenIn(
        WorldState world, GameDatabase database, RoomInstance room, TilePos from)
    {
        return NearestChickenIn(world, database, room, CreatureState.CentreOf(from.X), CreatureState.CentreOf(from.Y));
    }

    /// <summary>The nearest <b>food-flagged</b> object in this room — the <i>prison</i>
    /// search, and a different question from <see cref="NearestChickenIn"/>.
    /// <para>DK2's state 117 walks the prison's own tile chain and each tile's
    /// object list, keeping every object of kind <c>2</c> whose definition
    /// carries <see cref="ObjectFlags.TypeFood"/> — two of the 145 records, the
    /// Chicken and the Torture Pendulum — ranked by <b>straight-line squared
    /// distance</b> in 12-bit fixed point with a strict comparison. Ties keep the first object along
    /// the room's slab chain. A carried bird is not a candidate: ours in form, the
    /// original's in effect, since DK2 takes a carried object out of its tile's
    /// list where ours keeps its tile following the carrier.</para></summary>
    public static ObjectState? NearestFoodIn(WorldState world, GameDatabase database, RoomInstance room, int fromX, int fromY)
    {
        ObjectState? best = null;
        uint bestDistance = uint.MaxValue;
        foreach (int tile in SlabChain.Order(world, room))
        {
            EntityList<ObjectState> objects = world.Objects;
            for (int i = 0; i < objects.Count; i++)
            {
                ObjectState thing = objects[i];
                if (!LiesOn(database, thing, tile))
                {
                    continue;
                }

                long dx = (long)fromX - thing.PosX, dy = (long)fromY - thing.PosY;
                uint distance = unchecked((uint)((dx * dx) >> 12) + (uint)((dy * dy) >> 12));
                // A tile's list is newest first, so of two at one point on one tile the later arrival comes first.
                if (distance < bestDistance || (best is not null && distance == bestDistance
                    && best.TileIndex == tile && thing.TileLink.Order > best.TileLink.Order))
                {
                    (best, bestDistance) = (thing, distance);
                }
            }
        }

        return best;
    }

    /// <summary>The food state 118 eats (<c>0x00473781</c>): the first in its own tile's list, the latest to arrive.</summary>
    internal static ObjectState? FoodOn(WorldState world, GameDatabase database, TilePos at)
    {
        ObjectState? first = null;
        int tile = (at.Y * world.Width) + at.X;
        EntityList<ObjectState> objects = world.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            ObjectState thing = objects[i];
            if (LiesOn(database, thing, tile) && (first is null || thing.TileLink.Order > first.TileLink.Order))
            {
                first = thing;
            }
        }

        return first;
    }

    private static bool LiesOn(GameDatabase database, ObjectState thing, int tile)
    {
        return thing.TileIndex == tile && !thing.InHand && thing.CarriedByCreatureId < 0 && IsFood(database, thing);
    }

    /// <summary>Whether a chicken stands in this room: the finder's stocked test.
    /// <para><c>0x004DED00</c> keeps a hatchery whose <c>ObjectList</c> (<c>room+0x0C</c>)
    /// is non-empty. Coops are on the separate <c>AutoPlacedObjectList</c> (<c>+0x0E</c>,
    /// <c>0x004E6220</c>), and the list's two adders found take a Chicken (object 9) on the
    /// room's floor (<c>0x004DEB70</c>, <c>0x004A1F87</c>); none adds an egg. STRONGLY
    /// INFERRED: other adders are unclassified (Q522). Ours: a carried or held chicken does
    /// not count, and the adder's capacity refusal is not modelled.</para></summary>
    public static bool HoldsAChicken(WorldState world, RoomInstance room)
    {
        EntityList<ObjectState> objects = world.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            if (IsEdibleChicken(objects[i]) && Contains(room, objects[i].TileIndex))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The head of the room's object list as <see cref="HoldsAChicken"/> reads the list:
    /// <c>0x004E5FF0</c> pushes onto the head, so the chicken most recently added, which ours takes
    /// to be the newest by id; null with none. STRONGLY INFERRED: a chicken re-adopted after
    /// leaving the room would head DK2's list and not ours.</summary>
    public static ObjectState? NewestChicken(WorldState world, RoomInstance room)
    {
        ObjectState? newest = null;
        foreach (ObjectState thing in world.Objects)
        {
            if (IsEdibleChicken(thing) && Contains(room, thing.TileIndex) && (newest is null || thing.Id > newest.Id))
            {
                newest = thing;
            }
        }

        return newest;
    }

    /// <summary>Whether a tile index belongs to this room.</summary>
    public static bool Contains(RoomInstance room, int tileIndex)
    {
        IReadOnlyList<int> tiles = room.TileIndices;
        for (int i = 0; i < tiles.Count; i++)
        {
            if (tiles[i] == tileIndex)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Squared straight-line distance in whole tiles.</summary>
    public static long DistanceSquared(WorldState world, TilePos from, int tileIndex)
    {
        long dx = (tileIndex % world.Width) - from.X;
        long dy = (tileIndex / world.Width) - from.Y;
        return (dx * dx) + (dy * dy);
    }

    /// <summary>Eat one chicken in a hatchery: health up by
    /// <c>min(HpFromChicken, missing)</c>, <c>HungerNeed</c> down by <b>one</b>,
    /// and the hunger clock restarted. Returns the health actually gained, which
    /// is 0 for the Firefly — its <c>HpFromChicken</c> is zero and it still eats
    /// two, so a chicken is not a healing item.
    /// <para>The clock restart is the original's: eating stamps
    /// <c>LastAteTime</c> as the periodic increment does, so the next helping is
    /// a full <c>HungerRate</c> after the last bird rather than after the last
    /// <i>full</i> meal.</para></summary>
    public static int Eat(GameDatabase database, CreatureDef creature, CreatureState state, long now)
    {
        return Swallow(database, creature, state, 1, now);
    }

    /// <summary>Eat one chicken in a prison, which pays off <b>the whole of
    /// <c>HungerFill</c></b> rather than one.
    /// <para>Not a tidier version of <see cref="Eat"/>: the original's prison
    /// state passes the level-scaled <c>HungerFill</c> where its hatchery state
    /// passes a literal 1, so one bird dropped into a cell fills whatever is in
    /// there. Called by <see cref="Systems.PrisonerSystem"/>.</para></summary>
    public static int EatInPrison(
        GameDatabase database, CreatureDef creature, CreatureState state, long now)
    {
        return Swallow(database, creature, state, HungerFill(database, creature, state.Level), now);
    }

    /// <summary>The hunger clock: one helping every <c>HungerRate</c> seconds, added
    /// rather than assigned, with the clock restarted whether or not anything
    /// was eaten. Returns true when a helping landed. The stamp moves to now, not on by the rate
    /// (<c>0x00477D2D</c>), so a late check does not carry its lateness forward.</summary>
    public static bool Tick(GameDatabase database, CreatureDef creature, CreatureState state, long now)
    {
        int fill = HungerFill(database, creature, state.Level);
        if (fill <= 0)
        {
            return false;
        }

        int rate = HungerRateSeconds(creature);
        if (rate <= 0 || rate >= CreatureHealthRules.Never)
        {
            return false;
        }

        if (now - state.LastAteTick < SimulationTiming.TicksFromSeconds(rate))
        {
            return false;
        }

        state.LastAteTick = now;
        state.HungerNeed += fill;
        return true;
    }

    /// <summary>Eat a chicken dropped onto this creature (<c>0x00463A10</c>, from the drop's landing hook
    /// <c>0x0049F0ED</c>). Not <see cref="Eat"/>: only while food is owed (<c>+0x4C</c>) and the level-scaled
    /// <c>HungerFill</c> is nonzero (<c>0x00463A7C</c>) does it pay off one helping (<c>Hunger_PayOff(1)</c>) and,
    /// unless its health is at or below zero, heal by <c>HpFromChicken</c>; it never stamps <c>LastAteTime</c>, so the hunger clock runs on, and it keeps
    /// the creature's own target. Returns the health gained.</summary>
    public static int EatDropped(GameDatabase database, CreatureDef creature, CreatureState state)
    {
        if (!StillOwesFood(state) || HungerFill(database, creature, state.Level) == 0)
        {
            return 0;
        }

        state.HungerNeed = Math.Max(0, state.HungerNeed - 1);
        // Thing_IsDead (vtable +0x28, 0x004B5C30: health <= 0) skips the heal, after the payment (0x00463A92).
        return state.Health <= 0 ? 0
            : CreatureHealthRules.Apply(database, creature, state, creature.HpFromChicken, state.OwnerPlayerId);
    }

    private static int Swallow(
        GameDatabase database, CreatureDef creature, CreatureState state, int pays, long now)
    {
        state.HungerNeed = Math.Max(0, state.HungerNeed - pays);
        state.LastAteTick = now;
        state.TargetObjectId = NoChicken;

        // The eater's own owner is the source (0x0046394C; the prisoner's meal 0x00473857 likewise).
        return CreatureHealthRules.Apply(database, creature, state, creature.HpFromChicken, state.OwnerPlayerId);
    }
}
