// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>The slap's state moves and its reaction (<c>slap-states.md</c>, ADR-0401). The slap
/// <c>0x0048B8A0</c> moves a creature holding a place in its slapper's Workshop to 67 and in its
/// slapper's Prison to 120, each ending a running action first, and anyone else to 77; refused, the
/// slap does nothing more. 67, 77 and 120 share the reaction <c>0x0046F1F0</c>: action 19, then
/// back to its room's state (63, 115, 130), a worker to 10, anyone else idle.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/slap-states.md")]
public static class SlapRules
{
    [Dk2Behavior(Confidence.StronglyInferred, "docs/research/casino-winner-slap.md")]
    public static int SlapCasinoWinner(SimulationContext context, CreatureState winner)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        int quarter = (ushort)winner.JackpotWinnings / 4;
        PurseRules.Spend(winner, Math.Min(quarter, winner.GoldHeld));
        int anger = CreatureAngerRules.Apply(world, database.CreatureById(winner.CreatureTypeId), winner,
            AngerBucket.Treatment, winner.Anger[AngerBucket.Treatment] * 25 / 100, AngerComplaint.Slapped);
        if (winner.CasinoBigWinnerSlappedCount != 0)
        {
            world.Messages.Post(world, winner.OwnerPlayerId, PlayerMessageKind.JackpotWinnerSlapped, 0, 0);
            foreach (CreatureState other in world.OwnedCreatures(winner.OwnerPlayerId))
            {
                if (other != winner)
                {
                    CreatureAngerRules.Apply(world, database.CreatureById(other.CreatureTypeId), other,
                        AngerBucket.Treatment, 5000, AngerComplaint.Slapped);
                }
            }
        }
        // The second cap is against the already debited purse; see the binary's ordered effects.
        int amount = Math.Min(quarter, winner.GoldHeld);
        int count = FloorGold.PileCount(amount);
        if (count > 0)
        {
            var tile = new TilePos(winner.PosX >> 12, winner.PosY >> 12);
            for (int i = 0; i < count; i++)
            {
                int x = (winner.PosX & ~4095) | context.Rng.NextInt(4096);
                int y = (winner.PosY & ~4095) | context.Rng.NextInt(4096);
                if (FloorGold.Drop(world, database, world.TileIndex(tile), amount / count) is ObjectState pile)
                {
                    pile.PosX = x;
                    pile.PosY = y;
                    pile.PosZ = 0x3000;
                    pile.Cell = (byte)(Math.Min((y & 4095) / 0x555, 2) * 3 + Math.Min((x & 4095) / 0x555, 2));
                }
            }
        }
        winner.CasinoBigWinnerSlappedCount = unchecked((byte)(winner.CasinoBigWinnerSlappedCount + 1));
        return anger;
    }

    /// <summary>67: slapped in its keeper's Workshop (<c>0x0048B9DB</c>).</summary>
    public const int WorkshopState = 67;

    /// <summary>77: slapped anywhere else (<c>0x0048B9FE</c>).</summary>
    public const int ReactionState = 77;

    /// <summary>120: slapped in its keeper's Prison.</summary>
    public const int PrisonState = 120;

    /// <summary>The reaction's action, <c>0x13</c>, and the art slot its record plays (byte
    /// <c>+0x14</c> at <c>0x006E43D3</c>, written by the filler at <c>0x004956A0</c>).</summary>
    public const int ReactionAction = 19, ReactionArtSlot = 4;

    public static bool IsReaction(int state)
    {
        return state is WorkshopState or ReactionState or PrisonState;
    }

    /// <summary>The slap's speed-up, after its damage: <c>0x0048CAD0</c>'s body inlined with 150 percent
    /// and 100 game seconds (<c>+0x459 = var19 × 100</c>, 400 ticks), refused while a speed effect
    /// runs (hand-of-evil.md §5). The keeper's slap step waits for it to run out (<c>0x00502F00</c>).</summary>
    public const int SpeedPercent = 150, SpeedSeconds = 100;

    /// <summary>The slap's knock-back (<c>0x0048BB00</c>-<c>0x0048BB55</c>): the persistent vector becomes
    /// <see cref="VariableTypeId.ForceAppliedToSlappedCreature"/> shifted left 4 along <paramref name="angle"/>,
    /// unless the creature is a Combat Pit fighter (<c>+0x3E6</c> bit 15) or was slapped within
    /// <see cref="HandRules.KnockBackWindowSeconds"/> (variable 19 turns, unsigned). Called before the slap stamps
    /// <see cref="CreatureState.LastSlapTick"/>; the reaction zeroes the vector when its action ends.</summary>
    internal static void KnockBack(SimulationContext context, CreatureState creature, Dk2Angle angle)
    {
        // DK2 compares its turn counter, ours' tick plus one, with +0x4BB, which is zero until the first slap.
        uint now = unchecked((uint)(context.Tick.Value + 1));
        uint last = creature.LastSlapTick == 0 ? 0u : unchecked((uint)(creature.LastSlapTick + 1));
        uint open = unchecked(last + (uint)SimulationTiming.TicksFromSeconds(HandRules.KnockBackWindowSeconds));
        if (creature.CombatPitFighter || now < open)
        {
            return;
        }

        // The global is zero until a VARIABLES record sets it (0x0051D017); shipped data carries 1024.
        context.Database.Variables.TryGet(VariableTypeId.ForceAppliedToSlappedCreature, out int word);
        int force = unchecked((short)word) << 4;
        creature.PhysicalVelocityX = (int)(((long)force * TrapRules.Sine(angle.Value)) >> TrapRules.SineFractionBits);
        creature.PhysicalVelocityY = -(int)(((long)force * TrapRules.Cosine(angle.Value)) >> TrapRules.SineFractionBits);
        creature.CreationVelocityZ = 0;
    }

    /// <summary>The reaction's door loop (<c>0x0046F2E8</c>-<c>0x0046F350</c>), on every call while its action runs:
    /// a door on the creature's tile that is not its owner's, or is locked, zeroes the knock-back.</summary>
    private static void StopAtADoor(WorldState world, CreatureState creature)
    {
        if (world.Contains(creature.Tile) && world.DoorAt(creature.Tile.X, creature.Tile.Y) is DoorState door
            && (door.PlayerId != creature.OwnerPlayerId || door.LockMode != 0))
        {
            creature.PhysicalVelocityX = creature.PhysicalVelocityY = creature.CreationVelocityZ = 0;
        }
    }

    /// <summary>The slap's effect (<c>0x0048BC51</c>, <c>0x0048BD21</c>): the definition's
    /// <see cref="CreatureDef.SlapEffectId"/>, when it has one, at the creature's position with its heading and owner.</summary>
    internal static void RequestEffect(SimulationContext context, string system, CreatureState creature, CreatureDef definition)
    {
        if (definition.SlapEffectId == 0)
        {
            return;
        }

        context.RequestEffect(system, new ViewEffectRequest(new EffectId(definition.SlapEffectId),
            new PlayerId(creature.OwnerPlayerId),
            new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(FloorHeightRules.Ordinary + creature.PosZ)),
            new Dk2Angle((ushort)creature.Heading)));
    }

    /// <summary>The slap's move: 67 for a place in a Workshop, 120 in a Prison (each ending a running
    /// action, <c>0x00496D20</c>), else 77. <paramref name="room"/> is the room it holds a place in,
    /// already known to be the slapper's. Returns whether the move was taken.</summary>
    internal static bool Move(SimulationContext context, CreatureState creature, RoomInstance? room)
    {
        int target = room?.Definition.TypeId switch
        {
            RoomTypeId.Workshop => WorkshopState,
            RoomTypeId.Prison => PrisonState,
            _ => ReactionState,
        };
        // A re-slap re-enters the state, but the starter keeps a matching mid-play clip (0x004967BA):
        // no restart or second cry (0x004968AC). Once the poll sees its wrap (0x00496BDF), a re-slap takes
        // a fresh entry. Ours probes the same flags and keeps the reaction's entry turn. For 67/120,
        // the move ends the running action, so retain the previous remake's finite marker for interruption
        // compatibility; the retained clip decides completion.
        long now = context.Tick.Value, entered = creature.StateEnteredTick, until = creature.ActionUntilTick;
        bool begun = now - entered >= 2;
        bool recoiling = creature.Dk2StateId == target && (!begun || !ActionAnimationClock.CountedActionEnded(creature));
        // 0x0048B9BC and 0x0048B9D4 end the running action before the move; 77's reaction does at age 1 (0x0046F20D).
        if (target != ReactionState)
        {
            CreatureStateMachine.EndAction(creature);
        }

        if (!CreatureStateMachine.TrySetState(context.Hooks, creature, target, now))
        {
            return false;
        }

        if (recoiling)
        {
            creature.StateEnteredTick = entered;
            if (begun)
            {
                creature.ActionUntilTick = until;
            }
        }
        // DK2 moves only a walking state and the reaction zeroes the velocity, so the walk ends here;
        // ours' mover would carry on along a loaded route (CasinoJackpotRules.Kick does the same).
        creature.StopMoving();
        return true;
    }

    /// <summary><c>0x0046F1F0</c>, a turn of 67, 77 or 120. At <c>Age</c> 1 a running action ends and action 19
    /// begins with its clip (<c>0x0046F21D</c>, keep-or-install). The clip decides the end: the first turn its poll
    /// (<c>0x00496AA0</c>) sees the wrap the advance (<c>0x004B3C10</c>) set, the action ends, one turn after the
    /// wrap. The <c>ActionUntilTick</c> field keeps the pre-change remake's finite marker, which no Begin, poll
    /// or advance reads (the native reaction has no finite deadline); an off-state that leaves the creature
    /// with no ending action (a possessor's leave to idle) retains that marker until it expires, as the
    /// previous implementation did. Ours asks the action's sound at <c>Age</c> 0, the cry
    /// <c>0xC5</c> (ADR-0831). Then: a Horny to 238 (not reached: a slapped Horny departs before the move, ADR-0776);
    /// a place in a Workshop to 63, a Prison to 115, a Torture Chamber to 130; otherwise a worker to 10; otherwise,
    /// or refused, idle. While it runs a foreign or locked door on the creature's tile stops the knock-back; its
    /// end zeroes the vector and the marker.</summary>
    public static void React(SimulationContext context, string system, CreatureState creature, CreatureDef definition)
    {
        long now = context.Tick.Value;
        long age = now - creature.StateEnteredTick;
        if (age == 0)
        {
            CreatureActionSounds.Begin(context, system, creature, ReactionAction);   // 0x0046F217, the table sound (ADR-0831)
            StopAtADoor(context.World, creature);
            return;
        }

        if (age == 1)
        {
            CreatureStateMachine.EndAction(creature);   // 0x0046F20D
            ActionAnimationClock.Begin(creature, definition, ReactionArtSlot, context.Rng);   // 0x0046F21D
            creature.ActionUntilTick = now + AnimationTimingRules.CountedHoldTicks(definition, ReactionArtSlot, 0);
            context.Emit(system, "slap_reaction", $"creature={creature.Id} state={creature.Dk2StateId}");
            StopAtADoor(context.World, creature);
            ActionAnimationClock.Advance(creature, definition);   // 0x004B3AD0, after the handler, on the start turn too
            return;
        }

        WorldState world = context.World;
        // 0x00489A68, the poll before the handler: the clip's flags decide the end (0x00496AA0).
        if (!ActionAnimationClock.CountedActionEnded(creature))
        {
            StopAtADoor(world, creature);
            ActionAnimationClock.Advance(creature, definition);   // 0x004B3AD0, after the handler
            return;
        }

        creature.ActionUntilTick = 0;   // 0x00496BDF: the poll's end clears the active block
        creature.PhysicalVelocityX = creature.PhysicalVelocityY = creature.CreationVelocityZ = 0;   // 0x0046F230
        RoomInstance? room = creature.HeldPlace.IsHeld ? RoomIndex.RoomAt(world, context.Database, creature.HeldPlace.TileIndex) : null;
        int? back = room?.Definition.TypeId switch
        {
            RoomTypeId.Workshop => WorkshopStep.ChoosingState,
            RoomTypeId.Prison => PrisonRules.DecidingState,
            RoomTypeId.TortureChamber => TortureRules.StrappingState,
            _ => null,
        };
        if (back is int state)
        {
            if (!StateShadow.TryMove(context, system, creature, state))
            {
                StateShadow.ToIdle(context, system, creature);
            }
        }
        else if (!((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker)
            || !CreatureStateMachine.TrySetState(context.Hooks, creature, ImpStates.TaskSelection, now))
        {
            StateShadow.ToIdle(context, system, creature);
        }

        ActionAnimationClock.Advance(creature, definition);   // 0x004B3AD0, after the handler, on the end turn too
    }
}
