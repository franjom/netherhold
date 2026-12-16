// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>The Prison: capture, withering, skeletons and the jail break — the other
/// branch of DK2's imp task <b>kind 13</b>, where an imp carries its keeper's own
/// unconscious creature to a Lair and somebody else's to a Prison (room 11, both ids
/// from the original's task handler; imp-task-priority.md §4, ADR-0063).
/// <para>Only an imp captures: CONFIRMED (owner, 2026-09-05) — the keeper's hand moves
/// a prisoner already taken, never takes one, which is what
/// <see cref="HandRules.CanPickUp"/> says. DK2's creature dump names <c>PrisonOwner</c>
/// at <c>0x3cb</c> — the room keeper binding shared with Torture and Combat Pit —
/// reproduced as <see cref="CreatureState.PrisonOwnerPlayerId"/>; see <see cref="IsPrisonInmate"/> for Prison state (ADR-0046,
/// docs/research/prison.md).</para></summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/prison.md")]
public static class PrisonRules
{
    /// <summary>Nobody's prisoner — the value <see cref="CreatureState.PrisonOwnerPlayerId"/> starts at.</summary>
    public const int NoPrison = -1;

    /// <summary>The captive's states, category 14 Prison (ADR-0191, <c>state-category-hooks.md</c>
    /// §3.2). An imp's admission (state 44) puts the captive in 114, which moves to 115 on an
    /// interior slab; a hand drop's landing (76) puts it there too, through 1: the room record's
    /// enemy state <c>+0x1D</c> (ADR-0226).</summary>
    public const int AdmittedState = 114;

    /// <summary>115 decides: hungry, to 117; otherwise a walk in 6 to a slab nearby,
    /// resuming in <see cref="InTheCellState"/>.</summary>
    public const int DecidingState = 115;

    /// <summary>116: standing in the cell.</summary>
    public const int InTheCellState = 116;

    /// <summary>126 (<c>0x00473920</c>): back in after the Prison changed (<see cref="RoomEvictRules"/>,
    /// refused-states.md §5). Still a captive: <c>0x00473990</c> counts 126 with category 14.</summary>
    public const int ReturningState = 126;

    /// <summary>126: a turn's wait; then on any Prison tile, 114 (ours goes on to 115 as the admission
    /// does); anywhere else 0, idle and let out. Not built: a neutral captive taking the Prison's
    /// owner first (vtable <c>+0x24</c>).</summary>
    internal static void Return(SimulationContext context, string system, CreatureState creature)
    {
        if (context.Tick.Value - creature.StateEnteredTick <= 1)
        {
            return;
        }

        WorldState world = context.World;
        bool onPrison = world.Contains(creature.Tile)
            && RoomIndex.RoomAt(world, context.Database, (creature.Tile.Y * world.Width) + creature.Tile.X) is { } room
            && room.Definition.TypeId == RoomTypeId.Prison;
        if (onPrison && CreatureStateMachine.TrySetState(context.Hooks, creature, AdmittedState, context.Tick.Value))
        {
            CreatureStateMachine.TrySetState(context.Hooks, creature, DecidingState, context.Tick.Value);
            context.Emit(system, "prisoner_returned", $"creature={creature.Id}");
            return;
        }

        Release(context.Hooks, creature);
        Systems.StateShadow.ToIdle(context, system, creature);
    }

    /// <summary>117: finds the nearest chicken in the prison and walks to it in 6, resuming
    /// in <see cref="EatingState"/>; with none, the hunger anger and back to 116.</summary>
    public const int SeekingFoodState = 117;

    /// <summary>Food in the cage (<c>0x004E3230</c>): everyone holding a place in the room drops what it is doing
    /// for <see cref="SeekingFoodState"/>, hungry or not, the newest captive first.</summary>
    internal static void CallToFood(SimulationContext context, RoomInstance prison)
    {
        foreach (CreatureState captive in context.World.Creatures.Where(c => c.HeldPlace.In(prison))
            .OrderByDescending(c => c.HeldPlaceSerial).ToArray())
        {
            if (CreatureStateMachine.TrySetState(context.Hooks, captive, SeekingFoodState, context.Tick.Value))
            {
                captive.TargetObjectId = EatingRules.NoChicken;
                captive.StopMoving();
            }
        }
    }

    /// <summary>118: eats the chicken underfoot, then <see cref="AfterEatingState"/> once
    /// filled; still owing, or with no bird there, straight back to 117 (0x00473750).</summary>
    public const int EatingState = 118;

    /// <summary>119: waits out the eating, then 115.</summary>
    public const int AfterEatingState = 119;

    /// <summary>The chance, <b>per tick</b>, that a prisoner standing still takes
    /// another step — <b>20 in 100</b>. Read from DK2's state 116 (<c>0x74</c>), which
    /// rolls <c>random(100)</c> and enters the decision state 115 under 20. It rolls
    /// only while the prisoner is not already walking, so it is the pause between
    /// steps, about five ticks. For a creature with <see cref="HasAngryFlourish"/> rolls
    /// 0..9 play the flourish instead, so only 10..19 step (Q188).</summary>
    public const int WanderPercentPerTick = 20;

    /// <summary>Rolls below this play the Angry flourish for a creature that has it (state 116,
    /// <c>0x004734E4</c>).</summary>
    public const int FlourishPercent = 10;

    /// <summary>The action state 116 starts for the flourish (<c>0x0047351c</c>): Angry, clip 9, sound <c>0xD0</c>.</summary>
    public const int FlourishAction = 41;

    /// <summary>Whether state 116's <c>CreatureDef_HasArt(9)</c> holds. <c>0x00494A00</c> tests runtime
    /// bit 0, which <c>0x00504D80</c> sets for an Angry type of 1..8 (39 shipped creatures, Q188). We have
    /// no resource loader, so every shipped Angry resource is assumed to load; the file's bit 0 is not read.</summary>
    public static bool HasAngryFlourish(CreatureDef definition)
    {
        return definition.AngryArtType is >= 1 and <= 8;
    }

    /// <summary>How long action 41 holds a prisoner: state 116 passes <c>rand(3) + 2</c>, the wrapper
    /// <c>0x00496A30</c> stores one more as the cycle count (<c>+0x3AE</c>), and the runner
    /// <c>0x00496AA0</c> lets the animation loop until the count runs down, so the Angry animation
    /// plays <paramref name="variant"/> + 1 times at its frames and rate, rounded up as for action 49.
    /// HYPOTHESIS: the count and the end come from the renderer's flags, which are not read.</summary>
    public static int FlourishTicks(CreatureDef definition, int variant)
    {
        return definition.AngryFrames <= 0 || definition.AngryFramesPerSecond <= 0
            ? 0
            : (((variant + 1) * definition.AngryFrames * SimulationTiming.OriginalTicksPerGameSecond)
               + definition.AngryFramesPerSecond - 1) / definition.AngryFramesPerSecond;
    }

    /// <summary>The four orthogonal steps <b>in DK2's own table order</b> — north,
    /// east, south, west — as stored at <c>0x006BC350</c>. The order is behaviour, not
    /// cosmetics: the original draws a random starting index and walks the table
    /// forwards, so it decides which way a prisoner goes when blocked.</summary>
    private static readonly (int Dx, int Dy)[] Orthogonal =
        [(0, -1), (1, 0), (0, 1), (-1, 0)];

    /// <summary>How many directions a prisoner considers. DK2 passes 4.</summary>
    public const int WanderDirections = 4;

    /// <summary>Where a prisoner shuffles to next: <b>one tile, orthogonally, and never
    /// out of its own cell</b>. STRONGLY INFERRED from the original's instructions
    /// (<c>Room.cpp:1717</c>, which the decompiler garbles): it draws
    /// <c>random(count)</c> as a starting index, scans <c>(start + i) % count</c>
    /// forwards through the offset table, and <b>the first candidate that passes
    /// wins</b> — non-zero room id, same room instance, one terrain flag clear. The
    /// room-instance test is what keeps a prisoner in its cell, so no separate "do not
    /// leave" rule is needed, and <b>two prisoners may stand on one tile</b> as in the
    /// original, capacity never having been one per tile
    /// (<see cref="Capacity"/>).</summary>
    /// <param name="startDirection">The drawn starting index, <c>0</c>..<c>3</c>.</param>
    public static bool TryWanderStep(
        WorldState world,
        GameDatabase database,
        CreatureState creature,
        int startDirection,
        out TilePos step)
    {
        step = default;

        TilePos here = creature.Tile;
        RoomInstance? cell =
            RoomIndex.RoomAt(world, database, (here.Y * world.Width) + here.X);

        // A prisoner whose cell has stopped being a cell has bigger problems,
        // and PrisonSystem frees it on the same second.
        if (cell is null)
        {
            return false;
        }

        for (int i = 0; i < Orthogonal.Length; i++)
        {
            (int dx, int dy) = Orthogonal[
                ((startDirection % Orthogonal.Length) + Orthogonal.Length + i) % Orthogonal.Length];

            int x = here.X + dx;
            int y = here.Y + dy;
            if (x < 0 || y < 0 || x >= world.Width || y >= world.Height)
            {
                continue;
            }

            // Inside the bars, not merely inside the room (ADR-0139).
            if (!cell.IsInterior((y * world.Width) + x))
            {
                continue;
            }

            step = new TilePos(x, y);
            return true;
        }

        return false;
    }

    /// <summary>How much anger a prisoner takes each time it searches its cell for
    /// food and finds none: <b><c>AngerNoFood</c> divided by four</b>, floored at 1
    /// for any non-zero file value (the Imp, the Dwarf and Horny carry 1 and keep it).
    /// <para>The divide is the loader's, not the mechanic's: DK2 stores each
    /// <c>angerNo*</c> field as file value over
    /// <see cref="SimulationTiming.OriginalTicksPerGameSecond"/>, so the engine holds anger per DK2 tick and a per-tick adder delivers the tabled figure a second.
    /// This one is not per tick — state 117 adds one unit per failed search, gated to
    /// one a game second — so a hungry prisoner angers at a <b>quarter</b> of a
    /// bedless creature's rate. Shared arithmetic:
    /// <see cref="SimulationTiming.LoaderRatePerTick"/> (ADR-0083). The gate is
    /// <see cref="CreatureAngerRules.CanBeAngered"/> on
    /// <see cref="CreatureFlags2.NeverAngered"/>, where DK2 reads an unmapped flag bit: same intent, both excluding the Skeleton and Jack (Q210).</para></summary>
    public static int AngerPerFailedFoodSearch(CreatureDef creature)
    {
        if (!CreatureAngerRules.CanBeAngered(creature))
        {
            return 0;
        }

        return SimulationTiming.LoaderRatePerTick(creature.AngerNoFood);
    }

    /// <summary>How many prisoners a prison holds: <b>the tiles the rim does not
    /// take, plus one</b> — so DK2's smallest working prison, a 3x3, holds <b>two</b>,
    /// and below 3x3 the count is zero, the "+1" never fires, and the room is not a
    /// prison. CONFIRMED off the game's status bar (owner, 2026-09-06): "Captives
    /// held: 0 / 2 … Maximum Skeletons: 2" on a 3x3 (Q166; this used to hold one per tile).
    /// <para>Read, not fitted: DK2's per-room-type capacity routine counts the tiles a
    /// "nothing is standing here" predicate accepts and adds one if the count is
    /// non-zero, into the field its dump calls <c>SafeCreatureCapacity</c>; the
    /// furniture takes the rim. Not a per-tile rule, so <see cref="FreeTileIn"/> giving
    /// each arrival its own tile is about where a body is dropped, not what limits the
    /// room. The rim is counted rather than derived from the bounding box
    /// (<see cref="RoomInstance.InteriorTileCount"/>) so an L-shape answers sensibly; whether DK2 furnishes one the same way is UNKNOWN.</para></summary>
    public static int Capacity(RoomInstance prison)
    {
        return prison.InteriorTileCount == 0 ? 0 : prison.InteriorTileCount + 1;
    }

    /// <summary>Whether this prisoner's health drains at all: a neutral creature in an
    /// unclaimed prison waits there for ever (Q308, ADR-0142).</summary>
    public static bool Withers(CreatureState creature)
    {
        return creature.OwnerPlayerId != PlayerIds.Neutral
        || creature.PrisonOwnerPlayerId != PlayerIds.Neutral;
    }

    /// <summary>How many Skeletons this keeper's prisons may have standing at once: the
    /// <b>sum of every one of that keeper's prisons' capacities</b>. Per keeper and over
    /// their prisons, not per prison and not per map (Q307, ADR-0143).</summary>
    /// <remarks>DK2 walks the owner's own room list from <c>player+0x36</c>, keeps the
    /// rooms whose <c>TypeId</c> is 11, and adds each one's <c>SafeCreatureCapacity</c>
    /// (<c>0x004E3123</c>). Two prisons therefore raise more between them than either
    /// could alone, and selling one lowers the ceiling for the other.</remarks>
    public static int SkeletonCap(WorldState world, GameDatabase database, byte keeper)
    {
        int cap = 0;
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (IsPrisonOf(room, keeper))
            {
                cap += Capacity(room);
            }
        }

        return cap;
    }

    /// <summary>How many of that keeper's creatures are already of the Skeleton's type,
    /// <b>anywhere on the map</b> — DK2 counts the owner's whole creature list
    /// (<c>player+0x06</c>, <c>0x004E315C</c>), not the ones still in a cell. A Skeleton
    /// that walked out of the prison it rose in still occupies the ceiling.</summary>
    public static int SkeletonCount(WorldState world, byte keeper, byte skeletonTypeId)
    {
        int held = 0;
        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.OwnerPlayerId == keeper && creature.BaseTypeId == skeletonTypeId
                && !CreatureDeathRules.IsCorpse(creature))
            {
                held++;
            }
        }

        return held;
    }

    /// <summary>The native keeper binding at +0x3CB, shared by prisoners, torture victims and pit fighters.</summary>
    public static bool HasKeeperBinding(CreatureState creature)
    {
        return creature.PrisonOwnerPlayerId != NoPrison;
    }

    /// <summary>Compatibility name for <see cref="HasKeeperBinding"/>; this does not test Prison membership.</summary>
    public static bool IsImprisoned(CreatureState creature)
    {
        return HasKeeperBinding(creature);
    }

    /// <summary>Native 0x00473990: resolved Prison category or raw state 126, independently of the binding.</summary>
    public static bool IsPrisonInmate(CreatureState creature)
    {
        return CreatureStateMachine.HasState(creature)
        && (NeedRules.ResolvedCategory(creature) == CreatureStateCategory.Prison
            || creature.Dk2StateId == ReturningState);
    }

    /// <summary>Whether <paramref name="room"/> is a prison belonging to <paramref name="playerId"/>.</summary>
    public static bool IsPrisonOf(RoomInstance room, PlayerId playerId)
    {
        return room.OwnerPlayerId == playerId && room.Definition.TypeId == RoomTypeId.Prison;
    }

    /// <summary>Whether the Prison's <c>Activation</c> (<c>+0x59</c>) is on, which the routed room search
    /// <c>0x004C6610</c> requires of a Prison.</summary>
    public static bool IsActivated(WorldState world, RoomInstance prison)
    {
        return (JailBreakRules.DoorOf(world, prison) & JailBreakRules.Activated) != 0;
    }

    /// <summary>A free tile in <paramref name="playerId"/>'s nearest prison, or -1
    /// when every prison is full and -1 when there is no prison at all — the manual's
    /// "imps look for the next nearest prison with space in it". Prisons rank by
    /// straight-line distance from <paramref name="from"/> (Q25) and the lowest free
    /// tile index wins inside one — row-major, stable, the tie-break
    /// <see cref="LairRules"/> uses.
    /// <para>The carry's destination: with none, no imp sets off (ADR-0354: the owner, 2026-10-05,
    /// and the rescue selector <c>0x0046D810</c>'s no-place result).</para></summary>
    public static int FreeTileIn(
        WorldState world, GameDatabase database, PlayerId playerId, TilePos from)
    {
        return NearestWithSpace(world, database, playerId, from, out _);
    }

    /// <summary>Where an imp carrying an enemy sets off to: the <b>door tile</b> of
    /// <paramref name="playerId"/>'s nearest Prison with space (<see cref="FreeTileIn"/>'s choice), or -1
    /// when there is none. State 43 (<c>0x00467DD0</c>) walks to the room's entry point
    /// (<c>0x004E3290</c>, the centre of <see cref="JailBreakRules.DoorTile"/>) and only from there
    /// steps south into the cell; the cell's floor is navigation bit 2, which no other walk crosses. A
    /// Prison with no door (a cell on the map's top row) falls back to the free cell tile.</summary>
    public static int GateTileIn(
        WorldState world, GameDatabase database, PlayerId playerId, TilePos from)
    {
        int tile = NearestWithSpace(world, database, playerId, from, out RoomInstance? room);
        if (tile < 0 || room is null)
        {
            return -1;
        }

        int door = JailBreakRules.DoorTile(world, room);
        return door >= 0 ? door : tile;
    }

    private static int NearestWithSpace(
        WorldState world, GameDatabase database, PlayerId playerId, TilePos from, out RoomInstance? prison)
    {
        int best = -1;
        long bestDistance = long.MaxValue;
        prison = null;

        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (!IsPrisonOf(room, playerId))
            {
                continue;
            }

            if (PrisonerCount(world, room) >= Capacity(room))
            {
                continue;
            }

            if (!IsActivated(world, room))
            {
                continue;
            }

            foreach (int tileIndex in room.InteriorTileIndices)
            {
                if (PrisonerOn(world, tileIndex) is not null)
                {
                    continue;
                }

                long dx = (tileIndex % world.Width) - from.X;
                long dy = (tileIndex / world.Width) - from.Y;
                long distance = (dx * dx) + (dy * dy);
                if (distance >= bestDistance)
                {
                    continue;
                }

                bestDistance = distance;
                best = tileIndex;
                prison = room;
            }
        }

        return best;
    }

    /// <summary>Where a refused body is put down (state 47, <c>0x00468270</c>): the room point
    /// <c>0x004E8430</c>, a uniform draw from the world stream among the Prison's tiles in slab-chain
    /// order that are neither a floor slot (<c>0x00454110</c>) nor a wall slot (<c>0x00454230</c>),
    /// so a rim tile; null with none, where DK2 puts it down where the imp stands.</summary>
    public static int? RefusedBodyPoint(WorldState world, GameDatabase database, RoomInstance room, SimRandom rng)
    {
        return RoomWalkRules.RoomPoint(world, database, room, rng);
    }

    /// <summary>State 44's admission test on the tile the imp stands on (<c>0x00468010</c>): a Prison
    /// of any owner, an interior cell (<c>Room_IsFloorSlot</c> <c>0x00454110</c>), its door's
    /// <c>Activation</c> (<c>+0x59</c>) on, and its used capacity plus the body's units within
    /// <c>SafeCreatureCapacity</c> (<c>+0x6B</c> + <c>def+0x672</c> &lt;= <c>+0x4B</c>; every shipped
    /// creature takes one unit, so a head count against <see cref="Capacity"/>). Who stands on the
    /// tile is not asked. Asked at the door, so a prison that filled during the walk turns the body away.</summary>
    public static bool AdmitsAt(WorldState world, GameDatabase database, int tileIndex)
    {
        if (tileIndex < 0 || tileIndex >= world.Width * world.Height)
        {
            return false;
        }

        RoomInstance? room = RoomIndex.RoomAt(world, database, tileIndex);
        if (room is null || room.Definition.TypeId != RoomTypeId.Prison)
        {
            return false;
        }

        if (!room.IsInterior(tileIndex))
        {
            return false;
        }

        if (!IsActivated(world, room))
        {
            return false;
        }

        return PrisonerCount(world, room) < Capacity(room);
    }

    /// <summary>State 44's third exit (<c>0x00468010</c>): the imp stands on a Prison whose entry point
    /// (<c>0x004E3290</c>, the door tile's centre) lies at least a tile from both map edges' zero, so
    /// it walks the refused body there and on to 47.</summary>
    public static bool HasEntryPoint(WorldState world, RoomInstance prison)
    {
        int door = JailBreakRules.DoorTile(world, prison);
        return door >= 0 && door % world.Width >= 1 && door / world.Width >= 1;
    }

    /// <summary>How many prisoners stand in <paramref name="room"/>.</summary>
    public static int PrisonerCount(WorldState world, RoomInstance room)
    {
        int count = 0;
        foreach (CreatureState creature in world.Creatures)
        {
            if (!HasKeeperBinding(creature) || !IsPrisonInmate(creature))
            {
                continue;
            }

            if (creature.PrisonOwnerPlayerId != room.OwnerPlayerId)
            {
                continue;
            }

            int tileIndex = (creature.Tile.Y * world.Width) + creature.Tile.X;
            if (room.TileIndices.Contains(tileIndex))
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>The prisoner standing on one tile, or null.</summary>
    public static CreatureState? PrisonerOn(WorldState world, int tileIndex)
    {
        foreach (CreatureState creature in world.Creatures)
        {
            if (!HasKeeperBinding(creature) || !IsPrisonInmate(creature))
            {
                continue;
            }

            if (HandRules.IsHeld(creature))
            {
                continue;
            }

            if ((creature.Tile.Y * world.Width) + creature.Tile.X == tileIndex)
            {
                return creature;
            }
        }
        return null;
    }

    /// <summary>The health an imp's prisoner wakes at (Q726). The collapse writes the dying window
    /// into health (<c>0x004B2FA0</c>) and 217 spends it a tick at a time while not dragged; state 44
    /// clears the dying flag (<c>0x0048B860</c>), drops the body and admits it (<c>0x004E2C70</c>),
    /// which adds a tenth of the level-scaled maximum, capped there. Ours holds the window spent as
    /// <c>DyingTicks</c>, so the countdown left is the window less it.</summary>
    public static int AdmissionHealth(GameDatabase database, CreatureDef definition, CreatureState creature)
    {
        int max = CreatureHealthRules.MaxHealth(database, definition, creature);
        int before = CreatureDeathRules.IsDying(creature)
            ? CreatureDeathRules.DyingCountdown(database, creature)
            : creature.Health;
        return Math.Min(before + (max / 10), max);
    }

    /// <summary>Puts <paramref name="creature"/> in <paramref name="playerId"/>'s
    /// prison on <paramref name="tileIndex"/>, and says whether it took. A prisoner
    /// arrives unconscious — the only way it can, since only an unconscious creature
    /// is carried — and imprisonment ends the dying window rather than continuing it.
    /// <para>An imp's prisoner wakes at <see cref="AdmissionHealth"/>; one the hand drops back
    /// into a cell keeps its health, as admission (<c>0x004E2C70</c>) has the imp's state 44 as
    /// its only caller (Q726).</para></summary>
    public static bool Imprison(
        in StateHookContext hooks, CreatureState creature,
        PlayerId playerId, int tileIndex, bool dropped = false)
    {
        WorldState world = hooks.World;
        GameDatabase database = hooks.Database;
        if (tileIndex < 0 || tileIndex >= world.Width * world.Height)
        {
            return false;
        }

        LairRules.ReleaseBed(world, database, creature);

        creature.PrisonOwnerPlayerId = playerId.Value;
        creature.PosX = CreatureState.CentreOf(tileIndex % world.Width);
        creature.PosY = CreatureState.CentreOf(tileIndex / world.Width);
        creature.Body.Vel = Steering.Fixed16Vector.Zero;
        if (!dropped)
        {
            creature.Health = AdmissionHealth(database, database.CreatureById(creature.CreatureTypeId), creature);
            // DK2's admission calls the health routine with the room's owner (+0x1D) as the source (0x004E2D28).
            creature.HealthSourcePlayerId = playerId.Value;
        }
        creature.DyingTicks = 0;
        creature.SleepTicks = 0;

        // Into the captive's states: 114 from an imp; from the hand, 1 and then 114, the Prison's
        // enemy state (76, ADR-0226); then 115 (ADR-0191).
        if (dropped)
        {
            CreatureStateMachine.TrySetState(hooks, creature, CreatureStateMachine.Idle);
        }

        CreatureStateMachine.TrySetState(hooks, creature, AdmittedState);
        CreatureStateMachine.TrySetState(hooks, creature, DecidingState);

        creature.TargetTileIndex = -1;
        creature.TargetWork = default;
        creature.TimerTicks = 0;
        creature.StopMoving();
        return true;
    }

    /// <summary>Lets a prisoner out — used by the jail break, by losing the prison
    /// under it, and by the keeper dropping one somewhere that is not a prison. The
    /// creature keeps its keeper and everything else, becoming a hostile creature
    /// standing in somebody's dungeon again: the manual's "losing a prison frees every
    /// enemy in it".</summary>
    public static void Release(in StateHookContext hooks, CreatureState creature)
    {
        bool wasCaptive = creature.PrisonOwnerPlayerId != NoPrison;
        creature.PrisonOwnerPlayerId = NoPrison;

        // A captive holds only the captive states and the walks between them; freed, it is idle.
        if (wasCaptive)
        {
            CreatureStateMachine.TrySetState(hooks, creature, CreatureStateMachine.Idle);
        }

        if (creature.Activity is CreatureActivity.Imprisoned or CreatureActivity.BeingTortured)
        {
            creature.ClearJob();
        }
    }

    /// <summary>The health a prison takes off a prisoner each game second:
    /// <c>PrisonModifyCreatureHealthPerSecond</c>, which ships at <b>-3</b>. The
    /// manual says it in words — "whilst in Prison, creatures gradually lose health as
    /// they wither away".
    /// <para>It is hunger: STRONGLY INFERRED (binary, 2026-09-06, Q173) — the hook takes
    /// the health off only when <c>HungerFill</c> is non-zero, so a <b>Skeleton</b> in a
    /// cell is stable for ever, which matters because a Skeleton is what a prison makes.
    /// What stops it entirely is <see cref="Withers"/>, not this. Charged in a lump every
    /// four seconds (ADR-0171), so <see cref="WitherPerApplication"/> is what lands.</para>
    /// </summary>
    public static int WitherPerSecond(
        GameDatabase database, CreatureDef creature)
    {
        return CreatureHealthRules.CanGetHungry(creature)
            ? database[VariableTypeId.PrisonModifyCreatureHealthPerSecond]
            : 0;
    }

    /// <summary>Game seconds' worth in one bite: <b>four</b>, DK2's <c>variable19 &lt;&lt; 2</c>.</summary>
    public const int WitherIntervalSeconds = 4;

    /// <summary>The Prison hook's reload, <c>variable19 &lt;&lt; 2</c> = 16, so a bite every 17
    /// turns, the first on the fifth after entering the category (Q424, ADR-0192).</summary>
    public const int WitherReload = CreatureStateMachine.HookCountdownSeed * WitherIntervalSeconds;

    /// <summary>What one bite takes off — four seconds' worth in a lump, so -12.</summary>
    public static int WitherPerApplication(
        GameDatabase database, CreatureDef creature)
    {
        return WitherPerSecond(database, creature) * WitherIntervalSeconds;
    }

    /// <summary>The anger a cell adds in the same breath as the health:
    /// <c>ModifyAngerInCompanyOfHatedCreaturesPerSecond</c> (150) into bucket
    /// <see cref="AngerBucket.Company"/>, DK2's complaint selector 9.
    /// <para>Not scaled by the interval — the hook passes the variable through whole,
    /// once every four seconds, so a prisoner gains 150 an application and not 600
    /// (ADR-0171; <c>state-category-hooks.md</c> §3). The name is the variable's, and
    /// the prison is a second reader of it; the mixed-company rule is the other.</para>
    /// </summary>
    public static int CellAngerPerApplication(GameDatabase database)
    {
        return database[VariableTypeId.ModifyAngerInCompanyOfHatedCreaturesPerSecond];
    }

    /// <summary>The chance in percent that an overcrowded prison breaks out this game
    /// second: <c>OvercrowdingJailBreakPercentagePerExtraCreature</c>, which ships at
    /// <b>50</b>, once per prisoner over capacity. The cadence is ours — the variable
    /// says nothing about how often it is rolled, and this rolls it once a game second
    /// (ADR-0017). Q168. A prison only becomes overcrowded because a keeper made it so,
    /// imps refusing to deliver into a full one (the manual's "manual overcrowding"),
    /// or because part of a prison in use was sold under its prisoners.</summary>
    public static int JailBreakPercent(GameDatabase database, int over)
    {
        return over <= 0 ? 0 : over * database[VariableTypeId.OvercrowdingJailBreakPercentagePerExtraCreature];
    }
}
