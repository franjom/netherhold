// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation.Systems;

/// <summary>What is left of a prison's hold at the end of a turn: a changed Prison kicks its captives, and once a
/// game second any whose cell is gone goes free and the slain are let go. Their states and the drain run in their own
/// update (<see cref="PrisonerSystem"/>); the jail break is rolled at the claim (<see cref="RoomCapacityRules"/>).</summary>
/// <remarks>That order is the behaviour, and each step's rule and numbers are on its
/// own method. Dying in a prison is not the ordinary death: no collapse, no rescue
/// window, no corpse — the creature is replaced where it stands, which is what the
/// room is for, and a keeper who wants a prisoner alive drops a chicken on it
/// (ADR-0074, ADR-0075). Registered after <see cref="CreatureHealthSystem"/>, on the
/// same cadence and phase, so exactly one system settles a prisoner's second; the
/// health system skips prisoners for that reason.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/prison.md")]
public sealed class PrisonSystem : ISimulationSystem
{
    private const string SystemName = "Prison";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        KickFromChangedPrisons(context);
        if ((context.Tick.Value + 1) % SimulationTiming.TicksPerSecond != 0)
        {
            return;
        }

        FreeThoseWhoseCellIsGone(context);
        SlayTheFallen(context);
    }

    /// <summary>A prisoner standing anywhere but on a tile of a prison belonging to
    /// the keeper who imprisoned it is not a prisoner any more.</summary>
    /// <remarks>The manual's "losing a prison frees every enemy in it", and the same
    /// test covers selling part of a prison out from under somebody, digging it away,
    /// or a rival claiming the tile. Testing where the prisoner stands, rather than
    /// hooking every path that can destroy a room, is <see cref="RoomInstance"/>'s own
    /// choice: derived state cannot drift.</remarks>
    private static void FreeThoseWhoseCellIsGone(SimulationContext context)
    {
        WorldState world = context.World;

        foreach (CreatureState creature in world.Creatures)
        {
            if (!PrisonRules.HasKeeperBinding(creature) || !PrisonRules.IsPrisonInmate(creature))
            {
                continue;
            }

            // A prisoner in the keeper's hand is between cells, not out of one.
            // Where it lands is the drop's business (HandSystem).
            if (HandRules.IsHeld(creature))
            {
                continue;
            }
            // Pickup preparation leaves the wheel before insertion into the hand (ADR-0731).
            if (creature.Dk2StateId == HandRules.PreparationState)
            {
                continue;
            }

            if (TortureRules.IsBeingTortured(creature))
            {
                continue;   // TortureSystem's
            }
            // Dropped outside a cell and lying stunned: 255's end clears the word (0x004811E5, ADR-0616).
            if (creature.Dk2StateId is Combat.CombatStates.Stunned or 256)
            {
                continue;
            }

            // Walking out in 121, which frees it off the floor: a Prison taken from its jailer
            // releases the new owner's creatures that way (0x004E2C30, Q971).
            if (JailBreakRules.IsEscaping(creature))
            {
                continue;
            }

            if (StandsInItsOwnPrison(context, creature))
            {
                continue;
            }

            context.Emit(SystemName, "prisoner_freed",
                $"creature={creature.Id} owner={creature.OwnerPlayerId} " +
                $"was_held_by={creature.PrisonOwnerPlayerId} " +
                $"at=({creature.Tile.X},{creature.Tile.Y}) reason=cell_gone");

            PrisonRules.Release(context.Hooks, creature);
        }
    }

    /// <summary>A Prison rebuilt since the claim sends its captives to 126, which waits a turn and goes back in
    /// (<c>0x004E2B30</c>, ADR-0400).</summary>
    private static void KickFromChangedPrisons(SimulationContext context)
    {
        foreach (CreatureState creature in context.World.Creatures)
        {
            if (PrisonRules.HasKeeperBinding(creature) && PrisonRules.IsPrisonInmate(creature) && !creature.Possessed
                && !JailBreakRules.IsEscaping(creature) && !TortureRules.IsBeingTortured(creature)
                && !CreatureEligibility.IsExcluded(creature, CreatureGuards.Held))
            {
                RoomEvictRules.Evict(context, SystemName, creature, RoomTypeId.Prison);
            }
        }
    }

    private static bool StandsInItsOwnPrison(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        int here = (creature.Tile.Y * world.Width) + creature.Tile.X;

        foreach (RoomInstance room in RoomIndex.Build(world, context.Database))
        {
            if (!PrisonRules.IsPrisonOf(room, (byte)creature.PrisonOwnerPlayerId))
            {
                continue;
            }

            if (room.TileIndices.Contains(here))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes the second's health off every prisoner, and raises the
    /// skeletons.</summary>
    /// <remarks><c>PrisonModifyCreatureHealthPerSecond</c> = -3. A prisoner that runs
    /// out rises as a Skeleton for the keeper whose prison it was standing in: the
    /// manual's "any creatures that perish in Prison will rise as Skeletons under your
    /// control".
    /// <para><b>Only the ones the drain finishes.</b> A prisoner already out of health
    /// when the drain comes round was killed by something else, and that one leaves a body
    /// on the prison's rim instead of rising (owner, 2026-09-11, ADR-0140). No cap on the
    /// Skeletons yet, though DK2 shows one and it is this prison's capacity (Q307).</para>
    /// </remarks>
    internal static void Wither(SimulationContext context, CreatureState creature)
    {
        if (creature.Possessed || !PrisonRules.HasKeeperBinding(creature) || !PrisonRules.IsPrisonInmate(creature)
            || HandRules.IsHeld(creature))
        {
            return;
        }

        if (creature.Health <= 0)
        {
            return;   // SlayTheFallen's, on the second
        }

        // Read here rather than once above, so that a level with no prison
        // does not demand a variable that only a prison needs. The synthetic
        // databases the harness runs on carry only what a registered system
        // actually reads, and a system that reads on an empty loop makes
        // every one of them carry the whole table.
        CreatureDef definition =
            context.Database.CreatureById(creature.CreatureTypeId);

        if (!PrisonRules.Withers(creature))
        {
            return;   // neutral in a neutral cell
        }

        // The drain is the Prison category's update hook 0x0047B7C0 (ADR-0191): a captive
        // whose state is not in category 14, or a walk between two of them, takes none.
        if (CreatureStateMachine.UpdatingCategory(creature) != CreatureStateCategory.Prison)
        {
            return;
        }

        // The countdown runs whatever the creature is, so a Skeleton's phase is the
        // same as anyone's; only what lands when it fires depends on the record.
        if (!CreatureStateMachine.HookFires(creature, PrisonRules.WitherReload))
        {
            return;
        }

        int wither = PrisonRules.WitherPerApplication(context.Database, definition);
        if (wither == 0)
        {
            return;   // never eats, never withers - Q173
        }

        if (!creature.HeldPlace.IsHeld)
        {
            return;   // 0x0047B83B: no place in a room, nothing lands
        }

        // Health and anger in the same breath, and the anger is not scaled by the
        // interval (ADR-0171).
        CreatureAngerRules.Apply(
            context.World, definition, creature, AngerBucket.Company,
            PrisonRules.CellAngerPerApplication(context.Database), AngerComplaint.General);

        creature.HealthSourcePlayerId = creature.OwnerPlayerId; // 0x0047B886: the prisoner's own owner
        creature.Health += wither;
        if (creature.Health > 0)
        {
            return;
        }

        Raise(context, creature);
    }

    /// <summary>Out of health before the drain reached it, so the drain is not what killed it:
    /// a slain captive leaves a body, not a Skeleton (ADR-0140). Once a game second.</summary>
    private static void SlayTheFallen(SimulationContext context)
    {
        WorldState world = context.World;
        for (int i = world.Creatures.Count - 1; i >= 0; i--)
        {
            CreatureState creature = world.Creatures[i];
            if ((!PrisonRules.HasKeeperBinding(creature) || !PrisonRules.IsPrisonInmate(creature)) || HandRules.IsHeld(creature))
            {
                continue;
            }

            if (TortureRules.IsBeingTortured(creature))
            {
                continue;
            }

            if (creature.Health <= 0)
            {
                Slain(context, creature);
            }
        }
    }

    /// <summary>Lets go of a prisoner something else killed, putting its body outside the
    /// bars first.</summary>
    /// <remarks>
    /// <para>Observed 2026-09-11: a Monk slapped to death in a prison left a corpse lying
    /// on the <b>rim</b>, outside the fence, while the live captives stayed inside it. The
    /// body is moved to the first free rim tile of the prison it died in — which is
    /// what puts it where an imp can reach it without passing the gate.</para>
    /// <para>The death is booked here, at once: DK2 judges the window against the room a
    /// creature is attached to, a prisoner's prison refuses it, and once released the
    /// captive is attached to nothing (ADR-0281).</para></remarks>
    private static void Slain(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        byte keeper = (byte)creature.PrisonOwnerPlayerId;
        TilePos died = creature.Tile;

        foreach (RoomInstance room in RoomIndex.Build(world, context.Database))
        {
            if (!PrisonRules.IsPrisonOf(room, keeper))
            {
                continue;
            }

            if (!room.TileIndices.Contains((died.Y * world.Width) + died.X))
            {
                continue;
            }

            foreach (int tileIndex in room.TileIndices)
            {
                if (room.IsInterior(tileIndex))
                {
                    continue;
                }

                if (Occupied(world, tileIndex, creature.Id))
                {
                    continue;
                }

                creature.PosX = CreatureState.CentreOf(tileIndex % world.Width);
                creature.PosY = CreatureState.CentreOf(tileIndex / world.Width);
                break;
            }

            break;
        }

        PrisonRules.Release(context.Hooks, creature);

        context.Emit(SystemName, "prisoner_slain",
            $"creature={creature.Id} player={keeper} " +
            $"died_at=({died.X},{died.Y}) body_at=({creature.Tile.X},{creature.Tile.Y})");

        CreatureHealthSystem.Die(
            context, SystemName, context.Database.CreatureById(creature.CreatureTypeId), creature);
    }

    /// <summary>Whether anything but <paramref name="exceptId"/> stands on this tile.
    /// <b>Free</b>, in the owner's "first free outermost tile", means free of creatures:
    /// a tile already carrying a body or a live one is passed over.</summary>
    private static bool Occupied(WorldState world, int tileIndex, int exceptId)
    {
        foreach (CreatureState other in world.Creatures)
        {
            if (other.Id == exceptId)
            {
                continue;
            }

            if ((other.Tile.Y * world.Width) + other.Tile.X == tileIndex)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Replaces a prisoner that has withered away with whatever its prison
    /// makes — the Prison's <c>CreatedCreatureId</c>, which is the Skeleton.
    ///
    /// <para>A prison whose record names no creature simply loses the prisoner,
    /// which is the honest reading of a zero in that column rather than a
    /// special case.</para>
    /// </summary>
    private static void Raise(SimulationContext context, CreatureState prisoner)
    {
        WorldState world = context.World;
        byte keeper = (byte)prisoner.PrisonOwnerPlayerId;
        TilePos at = prisoner.Tile;

        byte raises = 0;
        foreach (RoomInstance room in RoomIndex.Build(world, context.Database))
        {
            if (!PrisonRules.IsPrisonOf(room, keeper))
            {
                continue;
            }

            if (!room.TileIndices.Contains((at.Y * world.Width) + at.X))
            {
                continue;
            }

            raises = room.Definition.CreatedCreatureId;
            break;
        }

        // At the ceiling the room refuses, and DK2 sets DeadBodyOnDestroy instead
        // (0x004B3240 ORs runtime bit 0x20 into +0x3E6): the prisoner leaves a corpse, the
        // same end a slain one gets, even one mana-removal selection had suppressed (ADR-0277).
        if (raises != 0
            && PrisonRules.SkeletonCount(world, keeper, raises)
               >= PrisonRules.SkeletonCap(world, context.Database, keeper))
        {
            prisoner.CorpseSuppressed = false;
            Slain(context, prisoner);
            return;
        }

        CreatureDef definition = context.Database.CreatureById(prisoner.CreatureTypeId);
        CreatureHealthSystem.EndWithoutBody(context, SystemName, prisoner); // 0x004B31F8, a counted death

        if (raises == 0)
        {
            context.Emit(SystemName, "prisoner_perished",
                $"creature={prisoner.Id} type={definition.Name} player={keeper} " +
                $"at=({at.X},{at.Y}) raised=none");
            return;
        }

        CreatureState? skeleton = world.TrySpawnCreature(context.Database, raises, keeper, at);
        if (skeleton is null)
        {
            return;
        }

        // 0x004E3186..0x004E3205: the creature is made at the prisoner's own position, the raise
        // effect plays there for the Prison's keeper, the creature starts its walk out (1, then 123)
        // and the keeper is told (type 65, no payload).
        skeleton.PosX = skeleton.LastPosX = prisoner.PosX;
        skeleton.PosY = skeleton.LastPosY = prisoner.PosY;
        skeleton.PosZ = skeleton.LastPosZ = prisoner.PosZ;
        context.RequestEffect(SystemName, new ViewEffectRequest(RaiseDeadRules.RaisedEffect, new PlayerId(keeper),
            new FpPosition3(new Fp32(skeleton.PosX), new Fp32(skeleton.PosY), new Fp32(skeleton.PosZ)), new Dk2Angle((ushort)(skeleton.Heading & 0x7FF))));
        PrisonRiseRules.Begin(context, SystemName, skeleton);
        world.Messages.Post(world, keeper, PlayerMessageKind.PrisonerRoseAsSkeleton, 0, 0);

        context.Emit(SystemName, "prisoner_perished",
            $"creature={prisoner.Id} type={definition.Name} owner={prisoner.OwnerPlayerId} " +
            $"player={keeper} at=({at.X},{at.Y}) " +
            $"raised={context.Database.CreatureById(raises).Name} as={skeleton.Id}");
    }

    private static string Describe(WorldState world, int tileIndex)
    {
        return tileIndex < 0 ? "(none)" : $"({tileIndex % world.Width},{tileIndex / world.Width})";
    }
}
