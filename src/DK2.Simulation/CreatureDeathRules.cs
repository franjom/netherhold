// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Dying: in DK2 a process with two timers, not an event.</summary>
/// <remarks>
/// <para>Rule: a creature out of health collapses and lies there rescuable for
/// <c>CreatureDyingStateDurationSeconds</c> (60), in which an imp may carry it to its own bed or,
/// if an enemy, to a prison; then it dies and lies as a corpse for <c>DeadBodyDiesAfterSeconds</c>
/// (also 60), in which an imp may carry it to a graveyard; then it disappears. CONFIRMED (owner,
/// Q99; ADR-0051, ADR-0063).</para>
/// <para>A corpse is no OBJECTS record; DK2 makes a <c>CDeadBody</c> thing, and ours keeps the creature in
/// <see cref="CreatureActivity.Dead"/> with no state id (ADR-0206). Burial feeds the per-room tally in
/// <see cref="GraveyardRules"/> (Q165).</para></remarks>
[Dk2Behavior(Confidence.Confirmed, "docs/research/creature-death.md")]
public static class CreatureDeathRules
{
    /// <summary>State 216, the fall, which the rule admits from any state; its handler moves to
    /// <see cref="DyingState"/> once the fall's action ends (ADR-0206).</summary>
    public const int FallingState = 216;

    /// <summary>State 217, lying while the countdown runs; healed above zero, it leaves for 1.</summary>
    public const int DyingState = 217;

    /// <summary>Whether this creature has run out of health — not the same as dead.</summary>
    public static bool HasCollapsed(CreatureState creature)
    {
        return creature.Health <= 0;
    }

    /// <summary>Whether running out of health puts this creature on the floor at all, or simply
    /// ends it. <b>Four gates, in DK2's own order</b>, read from <c>ModifyHealth</c>
    /// (<c>0x004B2CE0</c>) between <c>0x004B2F2E</c> and <c>0x004B2F96</c> — Q303,
    /// docs/research/creature-death.md §2.</summary>
    /// <remarks>
    /// <para>The last two are the quirk: a creature <b>attached to a room</b>
    /// (<see cref="AttachedRoom"/>) is judged by the room alone and <see cref="DiesInstantly"/>
    /// is never asked. Standing in a room is not being attached to it.</para>
    /// <para><see cref="LeavesBody"/> alone was the whole rule until Q303, and it is the first
    /// gate rather than a wrong one — <c>0x004B2F2E</c> tests the same
    /// <c>GenerateDeadBody</c> bit, definition flags bit 15.</para>
    /// </remarks>
    public static bool HasDyingState(
        WorldState world, GameDatabase database, CreatureDef creature, CreatureState state)
    {
        if (!LeavesBody(creature))
        {
            return false;
        }

        if (IsPossessed(world, state))
        {
            return false;
        }

        RoomInstance? room = AttachedRoom(world, database, state);

        return room is not null
            ? !RoomRefusesTheDyingWindow(room.Definition)
            : !DiesInstantly(creature, state);
    }

    /// <summary>The room this creature is attached to, DK2's <c>RoomId</c> at <c>+0x3B9</c>, which
    /// the gates read (<c>0x004B2F61</c>) — not the room under its feet. A room's add-creature
    /// routine (<c>0x004E5A70</c>) writes it for a creature that joins the room as a user: its
    /// prisoners and torture victims, and a creature using it for its job. Pit fighters hold a
    /// zero-capacity place; the keeper binding and the current position are independent.</summary>
    public static RoomInstance? AttachedRoom(WorldState world, GameDatabase database, CreatureState state)
    {
        return state.HeldPlace.IsHeld ? RoomIndex.RoomAt(world, database, state.HeldPlace.TileIndex) : null;
    }

    /// <summary>The two rooms that kill outright: a creature dying on their tiles gets no
    /// collapsed window. <c>ModifyHealth</c> reads the room's <c>TypeId</c> at <c>+0x18</c>
    /// and refuses kinds 11 and 12 (<c>0x004B2F81</c>), which are the Prison and the Torture
    /// Chamber. Both have their own way to end a creature — the Prison's is built
    /// (ADR-0064, a Skeleton for the jailer) and the Torture Chamber's is not.</summary>
    public static bool RoomRefusesTheDyingWindow(RoomDef room)
    {
        return room.RoomId is (byte)RoomTypeId.Prison or (byte)RoomTypeId.TortureChamber;
    }

    /// <summary>Whether this creature skips the collapsed window when it dies out of doors.
    /// <c>0x0048E110</c> answers true for creature types 21, 28 and 29 — King Reginald,
    /// Stone Knight and Lord Of The Land — <b>before</b> it looks at the flag at all, so
    /// those three carry it whatever a script asked for.</summary>
    public static bool DiesInstantly(CreatureDef creature, CreatureState state)
    {
        return creature.CreatureId is 21 or 28 or 29 || state.DieInstantly;
    }

    /// <summary>Whether any keeper is possessing this creature. Its own gate in DK2
    /// (<c>0x004B2F37</c>): a possessed creature dies outright. PossessionRules
    /// maintains the keeper pointer together with the creature's flag.</summary>
    public static bool IsPossessed(WorldState world, CreatureState state)
    {
        for (int i = 0; i < world.PlayerCount; i++)
        {
            if (world.PlayerAtIndex(i).PossessedCreatureId == state.Id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether this creature comes back — <see cref="CreatureFlags.CanBeResurrected"/>, on
    /// exactly the two Vampires. CONFIRMED (owner, Q113): a vampire reincarnates at the Graveyard
    /// and sleeps to recover at the cost of one level; killed at level 1, or by a monk, it is
    /// permanently dead. The data agrees — the Graveyard's <c>CreatedCreatureId</c> is 8, the
    /// Vampire, and its object ids 31-34 are not the Vampire's <c>LairObjectId</c> of 26, so
    /// reincarnation is a Graveyard tile and not <see cref="Rescue"/> (<see cref="TryReincarnate"/>).</summary>
    public static bool CanBeResurrected(CreatureDef creature)
    {
        return ((creature.Flags & CreatureFlags.CanBeResurrected) == CreatureFlags.CanBeResurrected);
    }

    /// <summary>The reincarnation <c>0x0048FFC0</c> (creature-death.md §2.3, Q329), tried for a
    /// <see cref="CanBeResurrected"/> creature whose health has run out. Its guards, in order: not on
    /// an interior Temple cell; the owner's Graveyard gate passes
    /// (<see cref="GraveyardRules.HasRoomForAnother"/>); a Graveyard drawn at random among the
    /// owner's (<c>0x004C6460</c>, one draw when there is any); a level above 1. Then the creature
    /// stands at that Graveyard's centre field, is given its current level's full health, goes one
    /// level down (<c>Creature_LevelDown</c> <c>0x0048AFA0</c>, whose rescale indexes the old level
    /// both times, so the health stays above the new maximum, and which zeroes the experience), loses
    /// its Combat Pit mark, and enters state 1. False leaves it to die.
    /// <para>Not built: the Monk's mark (<c>+0x3EA</c> bit 2), which ours never sets; the draw's skip
    /// of a room with <c>+0x9A</c> bit 0 (unread). The centre field is STRONGLY INFERRED (Q515), and
    /// ours tries this once a second where DK2 tries it on every health write that kills.</para></summary>
    public static bool TryReincarnate(SimulationContext context, CreatureDef definition, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        TilePos at = creature.Tile;
        if (world.Contains(at)
            && RoomIndex.RoomAt(world, database, (at.Y * world.Width) + at.X) is { Definition.TypeId: RoomTypeId.Temple } temple
            && AutoFurnitureRules.IsFloorSlot(world, temple, (at.Y * world.Width) + at.X))
        {
            return false;
        }

        if (!GraveyardRules.HasRoomForAnother(context, creature.OwnerPlayerId))
        {
            return false;
        }

        var graveyards = new List<RoomInstance>();
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            if (room.OwnerPlayerId == creature.OwnerPlayerId && room.Definition.TypeId == RoomTypeId.Graveyard)
            {
                graveyards.Add(room);
            }
        }

        if (graveyards.Count == 0)
        {
            return false;
        }

        RoomInstance graveyard = graveyards[context.Rng.NextInt(graveyards.Count)];
        if (creature.Level <= 1)
        {
            return false;
        }

        creature.StopMoving();
        creature.PosX = CreatureState.CentreOf(graveyard.CentreFieldX);
        creature.PosY = CreatureState.CentreOf(graveyard.CentreFieldY);
        creature.Health = CreatureHealthRules.MaxHealth(database, definition, creature);
        creature.Level--;
        creature.ExperiencePoints = 0;
        creature.CombatPitFighter = false;
        CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle);
        return true;
    }

    /// <summary>Whether this creature is in the collapsed, rescuable window.</summary>
    public static bool IsDying(CreatureState creature)
    {
        return creature.Activity == CreatureActivity.Dying;
    }

    /// <summary>DK2's dying bit (<c>+0x3E6</c> bit 21): the dying state, or a collapse DK2's damage call
    /// would already have made and ours has booked (<see cref="HasDyingState"/>).</summary>
    public static bool HasDyingBit(WorldState world, GameDatabase database, CreatureDef creature, CreatureState state)
    {
        return IsDying(state) || (HasCollapsed(state) && HasDyingState(world, database, creature, state));
    }

    /// <summary>Whether this creature is dead and lying as a corpse — the second window, and the one an imp carries to a graveyard.</summary>
    public static bool IsCorpse(CreatureState creature)
    {
        return creature.Activity == CreatureActivity.Dead;
    }

    /// <summary>Whether this creature is off its feet: out of health, or already dying. Every system
    /// guards on this, not <see cref="IsDying"/>: the damage books the collapse and
    /// <see cref="Systems.CollapseSystem"/> runs it after the creature sweep (ADR-0765), so a creature can have no health and still be idle until then;
    /// guarding on <c>IsDying</c> alone let a creature at zero health walk to its bed under
    /// <c>CreatureSleepsWhenBelowPercentHealth</c> and heal, and let an Imp regenerate 67 a second on its own land back to 500.</summary>
    public static bool IsDown(CreatureState creature)
    {
        return HasCollapsed(creature) || IsDying(creature);
    }

    /// <summary>How long a collapsed creature lies there before it dies —
    /// <c>CreatureDyingStateDurationSeconds</c>, 60. From the database: levels are free to differ.</summary>
    public static int DyingWindowTicks(GameDatabase database)
    {
        return SimulationTiming.TicksFromSeconds(
            database[VariableTypeId.CreatureDyingStateDurationSeconds]);
    }

    /// <summary>How long a corpse lies there before it rots away — <c>DeadBodyDiesAfterSeconds</c>,
    /// also 60. The window an imp has to carry it to a graveyard (ADR-0063, <see cref="CarryRules"/>).</summary>
    public static int BodyWindowTicks(GameDatabase database)
    {
        return SimulationTiming.TicksFromSeconds(
            database[VariableTypeId.DeadBodyDiesAfterSeconds]);
    }

    /// <summary>Whether the dying window has run out and this creature is now dead.</summary>
    public static bool DyingWindowElapsed(GameDatabase database, CreatureState creature)
    {
        return creature.DyingTicks >= DyingWindowTicks(database);
    }

    /// <summary>The creature <c>Flags</c> bit (<c>+0x46F</c>) that makes a scripted or placed creature
    /// arrive lying down (<c>0x00518C62</c>, <c>0x00520403</c>, <c>0x00520860</c>, <c>0x00520B5F</c>).</summary>
    public const byte ArrivesCollapsedFlag = 0x80;

    /// <summary>The most health a creature that arrives collapsed keeps: a sixth of its level-scaled
    /// maximum, <c>max * 100 / 600</c> rounded down (<c>0x0048F1D0</c>).</summary>
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/functions/0048F1D0.md")]
    public static int ArrivalHealthLimit(GameDatabase database, CreatureDef definition, CreatureState creature)
    {
        const uint percent = 100, share = 6;
        uint max = (uint)CreatureHealthRules.MaxHealth(database, definition, creature);
        return (int)(max * percent / share / percent);
    }

    /// <summary>Gives a creature that has just collapsed <paramref name="turns"/> turns to live, however
    /// the level's own window compares: the count starts that far short of the window's end.</summary>
    internal static void StartWindowAt(GameDatabase database, CreatureState creature, int turns)
    {
        creature.DyingTicks = DyingWindowTicks(database) - turns;
    }

    /// <summary>What is left of a dying creature's window: the number DK2 keeps in its health field.</summary>
    public static int DyingCountdown(GameDatabase database, CreatureState creature)
    {
        return Math.Max(0, DyingWindowTicks(database) - creature.DyingTicks);
    }

    /// <summary>DK2's health field (<c>+0x40</c>) for a creature. The collapse writes the dying window into
    /// it (<c>0x004B2FA0</c>) and state 217 counts it down, where ours holds zero and counts
    /// <see cref="CreatureState.DyingTicks"/>. The collapse is inside the damage call, so a creature whose
    /// <see cref="CreatureState.CollapseDue"/> is still set already holds the whole window there, or zero for one
    /// that dies instantly (<c>0x0048B770</c>).</summary>
    /// <remarks>STRONGLY INFERRED. Not the same after a rescue, where DK2 keeps what was left as ordinary health
    /// (<see cref="KeepWhatIsLeft"/>), nor for a struck Vampire before its reincarnation runs.</remarks>
    internal static int HealthField(WorldState? world, GameDatabase database, CreatureDef definition, CreatureState creature)
    {
        if (IsDying(creature))
        {
            return DyingCountdown(database, creature);
        }

        if (!creature.CollapseDue || world is null || !HasCollapsed(creature) || CanBeResurrected(definition)
            || !HasDyingState(world, database, definition, creature))
        {
            return creature.Health;
        }

        return DiesInstantly(definition, creature) ? 0 : DyingWindowTicks(database);
    }

    /// <summary>Whether a corpse has lain there long enough to disappear.</summary>
    public static bool BodyWindowElapsed(GameDatabase database, CreatureState creature)
    {
        return creature.DyingTicks >= BodyWindowTicks(database);
    }

    /// <summary>Turns a collapsed creature into a corpse: the second state of the owner's pipeline.
    /// Only for creatures that leave a body (<see cref="LeavesBody"/>) — an Imp and a Vampire skip
    /// it and are removed outright. The bed is released here rather than on collapse, which is what
    /// gives a rescue somewhere to carry the creature to.</summary>
    public static void BecomeCorpse(
        WorldState world, GameDatabase database, CreatureState creature)
    {
        if (creature.BodyNativeTag.IsNone)
        {
            creature.BodyNativeTag = world.ThingSlots.Take();
        }
        world.ReleaseCreatureSlot(creature);
        LairRules.ReleaseBed(world, database, creature);

        CreatureStateMachine.Release(creature);
        creature.Health = Math.Max(creature.Health, 0);

        // A fresh sixty seconds: the corpse and rescue windows share one field.
        creature.DyingTicks = 0;
        // The dead body is the neutral player's (0x004B0F20), and lies in no room.
        creature.BodyOwnerPlayerId = PlayerIds.Neutral;
        creature.GraveyardSlot = -1;
        // 0x004B0FD4 starts the body's +0x134 at 0.
        creature.BodySinkState = 0;
        creature.BodyLifetimeTurnsSkipped = 0;
        creature.CorpseSequence = NextCorpseSequence(world);

        creature.TargetTileIndex = -1;
        creature.TargetWork = default;
        creature.TimerTicks = 0;
        creature.Tunnel.Digging = false;   // the creature is destroyed, and its action with it
        creature.StopMoving();
    }

    /// <summary>One above the highest sequence among the world's bodies: a body made now is newer than every body there is.</summary>
    private static int NextCorpseSequence(WorldState world)
    {
        int highest = 0;
        foreach (CreatureState other in world.Creatures)
        {
            if (IsCorpse(other) && other.CorpseSequence > highest)
            {
                highest = other.CorpseSequence;
            }
        }

        return highest + 1;
    }

    /// <summary>Whether this creature leaves a corpse behind —
    /// <see cref="CreatureFlags.GenerateDeadBody"/>. Eight of the 46 leave nothing: Imp, Vampire,
    /// Skeleton, Horny, Stone Knight, Unique Skeleton, Unique Vampire and Jack — nearly, not
    /// exactly, the set that never gets hungry, which holds the Unique Firefly and not Jack. There
    /// is no undead flag; <c>CreatureNeedsOnRealDataTests</c> asserts all three sets by name. Trap:
    /// this flag governs and <c>DecomposeValue</c> does not — Horny and Jack carry a decompose value of 200 while generating no body, so a graveyard counting it would be fed by corpses that never exist.</summary>
    public static bool LeavesBody(CreatureDef creature)
    {
        return ((creature.Flags & CreatureFlags.GenerateDeadBody) == CreatureFlags.GenerateDeadBody);
    }

    /// <summary>The death bookkeeping's body gate (<c>0x00487C70</c>, <c>0x00487F0B</c>-<c>0x00487F30</c>): the definition flag, its runtime
    /// copy, which mana-removal selection clears (<see cref="CreatureState.CorpseSuppressed"/>), and the removal counting (+0x3E6 bit 0x40,
    /// <see cref="CreatureState.DeathUncounted"/>, which skips the body as it skips the effects). <see cref="HasDyingState"/> reads the
    /// definition alone, as <c>ModifyHealth</c> does.</summary>
    public static bool LeavesBody(CreatureDef creature, CreatureState state)
    {
        return LeavesBody(creature) && !state.CorpseSuppressed && !state.DeathUncounted;
    }

    /// <summary>Drops a creature to the ground at zero health, starting the rescue window. Returns
    /// false if it was already dying. It keeps its bed on purpose: the rescue path is an imp
    /// carrying the creature to that bed, so a lair tile freed on collapse would be claimed by
    /// somebody else while its owner lay on the floor; the bed is released at death, by
    /// <see cref="Systems.CreatureHealthSystem"/> or <see cref="BecomeCorpse"/>. Its gold is dropped by the caller (<see cref="Systems.CreatureHealthSystem"/>), not here, so a capture resync that collapses a creature does not add piles to the floor gold it has just replaced.</summary>
    public static bool Collapse(in StateHookContext hooks, CreatureState creature)
    {
        if (IsDying(creature))
        {
            return false;
        }

        // DK2 replaces the health with the dying countdown (0x004B2FA0); ours keeps the countdown in
        // DyingTicks and the health at zero, whatever overkill the blow left (CreatureHealthRules.Apply).
        creature.Health = 0;
        if (!CreatureStateMachine.TrySetState(hooks, creature, FallingState))
        {
            return false;
        }
        creature.TurncoatTicks = 0;
        creature.TurncoatPlayerId = 0;
        creature.DyingTicks = 0;
        creature.SleepTicks = 0;
        creature.PitTransportPhase = PitTransportPhase.None;
        creature.StoreStateWord(0);   // 0x00459623, 0x00459793
        creature.PitTransportAfter = default;
        creature.PitTransportFloorHeight = default;
        creature.TargetTileIndex = -1;
        creature.TargetWork = default;
        creature.TimerTicks = 0;
        // The entries put the creature through the position setter (DeathFallRules.Enter moves it off a blocked
        // edge first; a resync, which calls only this, leaves it where it stands) and clear the persistent
        // and temporary vectors (0x00459635-0x00459658): a push or a fall in progress stops dead.
        creature.PhysicalVelocityX = creature.PhysicalVelocityY = creature.CreationVelocityZ = 0;
        if (CreaturePhysicsRules.OwnsHeight(creature))
        {
            CreaturePhysicsRules.SetHeight(hooks.World, hooks.Database, creature, creature.PosZ);
        }
        // No stop: neither entry (0x00459560, 0x004596D0) nor the damage call 0x0048B770 reaches 0x0048ECE0, so
        // the body keeps its last step's 16.16 point and velocity until a physical commit (a fall to a lower
        // floor) puts it back on the entity; a neighbour is pushed off where it is (Q795).
        return true;
    }

    /// <summary>State 45's delivery (<c>0x00468420</c>) of a creature into a Lair room that does not
    /// hold its bed: <c>KickToState(1)</c>, then 79 (<c>0x0046F4F0</c>). On its keeper's Lair tile, a
    /// creature with a lair object takes a free tile (<see cref="LairRules.TryFindFreeTile"/>,
    /// <c>0x004E0140</c>), destroys a bed it holds in another room (<c>0x0049CC20</c>, which also
    /// kicks it to 1 again), draws <c>random(0x800)</c> for the walk and makes its home there in 80;
    /// with no free tile 79 posts 42 for a Lair. DK2 tests the lair object (<c>+0x5D6</c>) where ours
    /// asks <see cref="LairRules.NeedsBed"/>, which differs only for two heroes.
    /// Ours places the bed at once and lies it down, as <see cref="Rescue"/> does for an existing bed:
    /// the walk to the tile (80) and to the bed (81, 82) are not made. With no free tile ours leaves it dying where it was put down; DK2's 79 sets 1.</summary>
    public static bool RescueIntoLair(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (!IsDying(creature))
        {
            return false;
        }

        TilePos at = creature.Tile;
        int here = (at.Y * world.Width) + at.X;
        if (!LairRules.IsLairTileOf(world, database, here, creature.OwnerPlayerId))
        {
            return false;
        }

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        if (!LairRules.NeedsBed(definition) || RoomIndex.RoomAt(world, database, here) is not { } room)
        {
            return false;
        }

        if (!LairRules.TryFindFreeTile(world, database, room, at, creature.OwnerPlayerId, context.Rng, out int tile, out _))
        {
            RoomNeedRules.Post(context, creature.OwnerPlayerId, PlayerMessageKind.RoomFull, RoomTypeId.Lair);
            return false;
        }

        context.Rng.NextInt(0x800);
        LairRules.ReleaseBed(context.Hooks, creature);
        LairRules.PlaceBed(context, creature, new TilePos(tile % world.Width, tile / world.Width));
        CreatureAngerRules.Forget(world, definition, creature, AngerBucket.Lair);
        creature.PosX = CreatureState.CentreOf(tile % world.Width);
        creature.PosY = CreatureState.CentreOf(tile / world.Width);
        creature.Body.Vel = Steering.Fixed16Vector.Zero;
        KeepWhatIsLeft(database, creature);
        creature.SleepTicks = 0;
        CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle);
        CreatureStateMachine.TrySetState(context.Hooks, creature, LairRules.SleepingState);
        return true;
    }

    /// <summary>The end of dying for a rescued creature: DK2 clears the dying bit alone (<c>0x0048B860</c>), and
    /// the countdown in its health word is then its health. The sooner the rescue, the more it has.</summary>
    private static void KeepWhatIsLeft(GameDatabase database, CreatureState creature)
    {
        creature.Health = DyingCountdown(database, creature);
        creature.DyingTicks = 0;
    }

    /// <summary>Puts a rescued creature into its own bed, where it recovers: 79 sending one whose bed
    /// is in this room to 81 (<c>0x004DFE90</c>). Returns false if it was not dying or has no bed; one
    /// with none goes through <see cref="RescueIntoLair"/>. It wakes with the turns it had left as its health
    /// (<see cref="KeepWhatIsLeft"/>), and the Lair heals it from there.</summary>
    public static bool Rescue(in StateHookContext hooks, CreatureState creature)
    {
        WorldState world = hooks.World;
        if (!IsDying(creature))
        {
            return false;
        }

        int bed = LairRules.BedTileIndex(world, hooks.Database, creature);
        if (bed < 0)
        {
            return false;
        }

        if (bed >= world.Width * world.Height)
        {
            return false;
        }

        creature.PosX = CreatureState.CentreOf(bed % world.Width);
        creature.PosY = CreatureState.CentreOf(bed / world.Width);
        creature.Body.Vel = Steering.Fixed16Vector.Zero;
        KeepWhatIsLeft(hooks.Database, creature);
        creature.SleepTicks = 0;
        // 217's way out is SetState(1); ours then lies down in the bed, 83 (ADR-0206).
        CreatureStateMachine.TrySetState(hooks, creature, CreatureStateMachine.Idle);
        CreatureStateMachine.TrySetState(hooks, creature, LairRules.SleepingState);
        return true;
    }
}
