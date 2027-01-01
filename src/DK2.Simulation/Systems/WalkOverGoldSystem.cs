// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>The creature arm of DK2's walk-over pick-up (<c>0x00489246</c>–<c>0x0048954B</c>), near the head of the
/// creature update <c>0x00488930</c>, before the timed effects, the action and the state handler: every creature the
/// worker arm does not take (<see cref="ImpTaskSystem.Prelude"/>) walks the chain of the tile it stands on, newest link
/// first. Each neutral gold pile goes into its purse up to its level-scaled <c>MaxGoldHeld</c>, and each
/// neutral Chicken is killed and starts the eating action 26 (<c>0x004892C5</c>..<c>0x0048932E</c>): no hunger, health
/// or purse change. Neither height nor process state is asked, so one still falling is taken too.
/// <para>Deviates: the room is the tile's terrain's, the same as DK2's room object while every room tile carries its
/// room's terrain; and of action 26 only its begin sound is mirrored, not the art-13 cycle that replaces the current
/// action (gold-on-the-floor.md §12, ADR-0300, ADR-0775).</para></summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/gold-on-the-floor.md")]
public sealed class WalkOverGoldSystem : ICreatureUpdateStep
{
    private readonly LooseThings _loose = new LooseThings();

    public string Name
    {
        get
        {
            return "walk-over gold";
        }
    }

    public void Execute(SimulationContext context)
    {
        CreatureUpdateSystem.RunAlone(context, this);
    }

    public void BeginTurn(SimulationContext context)
    {
        _loose.Begin(context.World);
    }

    public void Update(SimulationContext context, CreatureState creature)
    {
        // A corpse is DK2's separate dead-body thing, which has no creature update; ours keeps
        // it in the list (ADR-0206), on the piles its own death dropped.
        // No hand test: one in a hand keeps its point (0x004BC500), so it takes what comes onto the tile it was lifted from.
        if (CreatureDeathRules.IsCorpse(creature) || !context.World.Contains(creature.Tile))
        {
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (!IsWorkerArm(context.World, definition, creature))
        {
            TakeFromTile(context, creature, definition);
        }
    }

    /// <summary>The worker arm's three tests (<c>0x0048904E</c>): not possessed, a worker
    /// definition, owned by a keeper. Everyone else is this arm's.</summary>
    public static bool IsWorkerArm(WorldState world, CreatureDef definition, CreatureState creature)
    {
        return ((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker)
        && PlayerIds.IsKeeper(creature.OwnerPlayerId)
        && !CreatureDeathRules.IsPossessed(world, creature);
    }

    private void TakeFromTile(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        // A Casino tile and +0x3F2 skip the whole walk (0x00489248..0x0048926A), chickens included.
        if (creature.CasinoBigWinnerTicks != 0)
        {
            return;
        }

        int tileIndex = (creature.Tile.Y * world.Width) + creature.Tile.X;
        RoomDef? room = database.RoomByTerrain(world.TileAtIndex(tileIndex).TerrainId);
        if (room is { RoomId: (byte)RoomTypeId.Casino })
        {
            return;
        }

        if (creature.Dk2StateId == DropLandingRules.LandingState)
        {
            return;
        }

        // Whatever the creature's hunger or the bird's health, the bird's health goes to zero with no death effect
        // (0x004892EF-0x00489318) and action 26 begins at the creature's own position, the begin's result ignored. The
        // bird's own update, after every creature's, removes it, so another creature here eats it too this turn.
        // The sound, as at the other CreatureActionSounds callers, assumes a begin not refused (0x00496743 refuses over
        // some current actions; ours has no action layer to refuse it).
        bool chickens = room is not { RoomId: (byte)RoomTypeId.Portal or (byte)RoomTypeId.Hatchery };
        bool gold = room is not { RoomId: (byte)RoomTypeId.Treasury };
        // A Skeleton's maximum is 0, so with an empty purse it lacks nothing and takes nothing.
        int max = CreatureLevelRules.MaxGoldHeld(database, definition, creature.Level);
        foreach (ObjectState thing in _loose.On(world, tileIndex))
        {
            if (thing.OwnerPlayerId != PlayerIds.Neutral)
            {
                continue;
            }

            if (!FloorGoldLandingRules.Handles(thing))
            {
                if (chickens)
                {
                    thing.Health = 0;
                    thing.DeathEffectCleared = true;
                    CreatureActionSounds.Begin(context, Name, creature, CreatureActionTable.Eat);
                    context.Emit(Name, "chicken_walked_over",
                        $"creature={creature.Id} chicken={thing.Id} at=({tileIndex % world.Width},{tileIndex / world.Width}) " +
                        $"need={creature.HungerNeed}");
                }

                continue;
            }

            if (!gold || thing.GoldHeld <= 0)
            {
                continue;
            }

            // Compared unsigned (0x004893B1): a purse already over its maximum takes the whole
            // pile, and the clamp after the add (0x0048AB60) loses the excess.
            uint lacks = unchecked((uint)(max - creature.GoldHeld));
            int taken = FloorGold.Take(world, database, thing, (int)Math.Min(lacks, (uint)thing.GoldHeld));
            if (taken == 0)
            {
                continue;
            }

            creature.GoldHeld = (int)Math.Min(unchecked((uint)(creature.GoldHeld + taken)), (uint)max);
            context.Emit(Name, "gold_taken",
                $"creature={creature.Id} at=({tileIndex % world.Width},{tileIndex / world.Width}) " +
                $"gold={taken} holding={creature.GoldHeld}");
        }
    }
}
