// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;

namespace DK2.Simulation;

/// <summary>Possession action 28 (<c>0x00516EC0</c>) and the states it puts a worker in: a possessed Giant or Bile Demon
/// takes up one of its keeper's workers, carries it unseen (247, <c>0x004831D0</c>) and throws it (248, <c>0x004833C0</c>),
/// which leaves it on the floor (249, <c>0x00483760</c>) if it lives.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/possession-carry-and-throw.md")]
public static class PossessionCarryRules
{
    public const int CarriedState = 247;
    public const int ThrownState = 248;
    public const int LandedState = 249;

    private const string SystemName = "possession";
    private const byte BookCaseObjectId = 64;

    /// <summary>A worker is taken from under one tile away: a squared distance, shifted 12, below this (<c>0x00517099</c>).</summary>
    private const int ReachSquared = 0x1000;

    /// <summary>The worker rides half a tile ahead (<c>0x004832EF</c>).</summary>
    private const int RideAhead = 0x800;

    // The throw (0x0048323D-0x0048327D) and the book's flight (0x00516FA6-0x00516FFA), in sixteenths of a position unit.
    private const int ThrowSpeed = 0x20000;
    private const int ThrowRise = 0x4000;
    private const int BookSpeed = 0x4000;
    private const int BookRise = 0x2000;

    /// <summary>What every landing costs (<c>0x00483574</c>), before what the flight added.</summary>
    private const int LandingDamage = 50;

    /// <summary>A new spin is a draw below 2000 less 1000 (<c>0x004834C6</c>, <c>0x004836D7</c>).</summary>
    private const int SpinRange = 2000;

    private static readonly EffectId ThrownBook = new EffectId(222);
    private static readonly EffectId Landing = new EffectId(117);

    public static bool IsHeldState(int state)
    {
        return state is CarriedState or ThrownState or LandedState;
    }

    /// <summary>One press: let go what is held; else throw the book; else take a book from a Book Case the melee pick finds,
    /// looking level; else take the nearest worker in the aim cone. Only a press that did something stamps the melee turn.</summary>
    public static void Act(SimulationContext context, ref PlayerState player, CreatureState me, PossessionAim aim)
    {
        WorldState world = context.World;
        if (player.PossessionCarriedId != 0)
        {
            if (world.CreatureById(player.PossessionCarriedId) is { } held)
            {
                Release(held, aim.Yaw);
            }

            player.PossessionCarriedId = 0;
            Stamp(context, me);
            return;
        }

        if (player.PossessionHoldsBook)
        {
            context.RequestEffect(SystemName, new ViewEffectRequest(ThrownBook, player.PlayerId, aim.Origin, aim.Yaw)
            {
                LaunchVelocity = new FpPosition3(new Fp32(Along(TrapRules.Sine(aim.Yaw.Value), BookSpeed)),
                    new Fp32(-Along(TrapRules.Cosine(aim.Yaw.Value), BookSpeed)), new Fp32(BookRise)),
            });
            player.PossessionHoldsBook = false;
            Stamp(context, me);
            return;
        }

        CreatureDef mine = context.Database.CreatureById(me.CreatureTypeId);
        var level = new PossessionAim(aim.Origin, aim.Yaw, new Dk2Angle(0x200));
        if (PossessionRules.PickMeleeTarget(world, context.Database, me, mine, level)?.Thing is ObjectState { ObjectTypeId: BookCaseObjectId })
        {
            player.PossessionHoldsBook = true;
            Stamp(context, me);
            return;
        }

        if (NearestWorker(world, context.Database, player.PlayerId, aim) is not { } worker
            || !CreatureStateMachine.TrySetState(context.Hooks, worker, CarriedState, context.Tick.Value))
        {
            return;
        }

        worker.StopMoving();
        worker.PossessionThrown = false;
        player.PossessionCarriedId = worker.Id;
        Stamp(context, me);
        context.Emit(SystemName, "worker_taken", $"creature={me.Id} worker={worker.Id}");
    }

    /// <summary>The state handlers, in the creature's own update. False when the creature is in none of the three.</summary>
    internal static bool Update(SimulationContext context, HeartSites hearts, CreatureState creature)
    {
        switch (creature.Dk2StateId)
        {
            case CarriedState:
                Carry(context, creature);
                return true;
            case ThrownState:
                Fly(context, hearts, creature);
                return true;
            case LandedState:
                // 0x00483760: it lies while it slides along both axes. A handler's 0 makes the creature idle (0x004772AC).
                if (creature.PhysicalVelocityX == 0 || creature.PhysicalVelocityY == 0)
                {
                    CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle, context.Tick.Value);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary><c>0x0048ED00</c>: marked thrown along a heading; the flight's damage and spin start at zero.</summary>
    private static void Release(CreatureState worker, Dk2Angle heading)
    {
        worker.PossessionThrown = true;
        worker.ThrowHeading = heading.Raw;
        worker.ThrowDamage = 0;
        worker.ThrowSpin = 0;
    }

    private static void Stamp(SimulationContext context, CreatureState me)
    {
        me.TimeLastUsedMelee = context.Tick.Value;
        me.MeleeStampDelay = 0;
    }

    /// <summary>The keeper's workers (definition flag bit 0), the strictly nearest on the ground winning
    /// (<c>0x005170AD</c>-<c>0x00517133</c>). One in the hand is off the map.</summary>
    private static CreatureState? NearestWorker(WorldState world, GameDatabase database, PlayerId keeper, PossessionAim aim)
    {
        (int x, int y, int z) = aim.PacketOrigin;
        var pose = new PossessionRules.Vec3(x, y, z);
        CreatureState? best = null;
        int nearest = ReachSquared;
        for (int i = world.Creatures.Count - 1; i >= 0; i--)
        {
            CreatureState worker = world.Creatures[i];
            if (worker.OwnerPlayerId != keeper || worker.InHand || CreatureDeathRules.IsCorpse(worker)
                || (database.CreatureById(worker.CreatureTypeId).Flags & CreatureFlags.IsWorker) == 0)
            {
                continue;
            }

            long dx = Math.Abs(x - worker.PosX), dy = Math.Abs(y - worker.PosY);
            uint distance = unchecked((uint)((dx * dx) >> 12) + (uint)((dy * dy) >> 12));
            if (distance >= (uint)nearest || !PossessionRules.InAimCone(aim.Yaw.Value, pose, new PossessionRules.Vec3(worker.PosX, worker.PosY, z)))
            {
                continue;
            }

            best = worker;
            nearest = (int)distance;
        }

        return best;
    }

    /// <summary>State 247: held half a tile ahead of its bearer at eye height. Let go, it flies; with nobody left to
    /// bear it, it only falls.</summary>
    private static void Carry(SimulationContext context, CreatureState worker)
    {
        ref PlayerState player = ref context.World.Player(worker.OwnerPlayerId);
        if (worker.PossessionThrown)
        {
            if (CreatureStateMachine.TrySetState(context.Hooks, worker, ThrownState, context.Tick.Value))
            {
                worker.PhysicalVelocityX += Along(TrapRules.Sine(worker.ThrowHeading), ThrowSpeed);
                worker.PhysicalVelocityY -= Along(TrapRules.Cosine(worker.ThrowHeading), ThrowSpeed);
                worker.CreationVelocityZ += ThrowRise;
            }

            return;
        }

        if (context.World.CreatureById(player.PossessedCreatureId) is not { } bearer)
        {
            player.PossessionCarriedId = 0;
            CreatureStateMachine.TrySetState(context.Hooks, worker, ThrownState, context.Tick.Value);
            return;
        }

        worker.PosX = bearer.PosX + Along(TrapRules.Sine(bearer.Heading), RideAhead);
        worker.PosY = bearer.PosY - Along(TrapRules.Cosine(bearer.Heading), RideAhead);
        CreaturePhysicsRules.SetHeight(context.World, context.Database, worker,
            bearer.PosZ + (ushort)context.Database.CreatureById(bearer.CreatureTypeId).EyeHeight.Raw);
        WorldSteering.SyncBody(worker);
    }

    /// <summary>State 248. The body spins; whenever its horizontal velocity changes sign on an axis, the first turn's
    /// from rest included, it draws a new spin and the landing will cost its health once more. On the floor it takes that
    /// damage; in the air it strikes whatever it overlaps but its bearer.</summary>
    private static void Fly(SimulationContext context, HeartSites hearts, CreatureState body)
    {
        body.Heading = (body.Heading + body.ThrowSpin) & Bearing.Mask;
        int vx = body.PhysicalVelocityX, vy = body.PhysicalVelocityY, vz = body.CreationVelocityZ;
        if (Math.Sign(vx) != Math.Sign(body.ThrowLastVelocityX) || Math.Sign(vy) != Math.Sign(body.ThrowLastVelocityY))
        {
            body.ThrowSpin = context.Rng.NextInt(SpinRange) - (SpinRange / 2);
            body.ThrowDamage = unchecked(body.ThrowDamage + body.Health);
        }

        body.ThrowLastVelocityX = vx;
        body.ThrowLastVelocityY = vy;
        CreatureDef definition = context.Database.CreatureById(body.CreatureTypeId);
        if (body.PosZ == FloorHeightRules.RelativeAt(context.World, context.Database, body.PosX, body.PosY))
        {
            context.RequestEffect(SystemName, new ViewEffectRequest(Landing, body.OwnerPlayerId,
                new FpPosition3(new Fp32(body.PosX), new Fp32(body.PosY), new Fp32(body.PosZ + FloorHeightRules.Ordinary)),
                new Dk2Angle((ushort)body.Heading)));
            StatusEffectRules.Hurt(context.World, context.Database, definition, body, unchecked(LandingDamage + body.ThrowDamage), body.OwnerPlayerId);
            if (body.Health > 0)
            {
                CreatureStateMachine.TrySetState(context.Hooks, body, LandedState, context.Tick.Value);
            }

            return;
        }

        hearts.Refresh(context.World, context.Database);
        if (ThrownBodyContact.Find(context.World, context.Database, hearts, body, definition) is not { } struck
            || (struck.Thing is CreatureState bearer && bearer.Id == context.World.Player(body.OwnerPlayerId).PossessedCreatureId))
        {
            return;
        }

        Strike(context, body, struck, vx, vy, vz);
    }

    /// <summary><c>0x00483614</c>-<c>0x00483737</c>: the thing struck loses a sixty-fourth of the body's speed as health and
    /// takes on the body's velocity (a door, a trap and a pillar are not moved by theirs); the body is pushed off it by its own speed, and spins anew.</summary>
    private static void Strike(SimulationContext context, CreatureState body, PossessionRules.ChainThing struck, int vx, int vy, int vz)
    {
        int speed = body.Body.MaxSpeed >> 4;
        var target = struck.Thing as CreatureState;
        switch (struck.Thing)
        {
            case CreatureState creature:
                StatusEffectRules.Hurt(context.World, context.Database, context.Database.CreatureById(creature.CreatureTypeId), creature, speed >> 6, body.OwnerPlayerId);
                break;
            case TrapState trap:
                TrapRules.Damage(trap, -(speed >> 6));
                break;
            case DoorState door:
                DoorRules.Damage(context, door, -(speed >> 6), body.OwnerPlayerId);
                break;
            case PossessionRules.PillarThing pillar:
                // 0x004B2D3B: an Arch Pillar hands its blow to the Heart.
                HeartSoundRules.Damage(context, SystemName, pillar.Owner, speed >> 6, body.OwnerPlayerId);
                break;
            case ObjectState boulder:
                boulder.Health -= speed >> 6; // 0x004B324A: flat, and its own update breaks it
                boulder.PhysicalVelocityX += vx;
                boulder.PhysicalVelocityY += vy; // not upwards: ours builds no gravity for it (Q2610)
                break;
        }

        body.ThrowDamage = unchecked(body.ThrowDamage + body.Health);
        int away = Bearing.Of(body.PosX - struck.At.X, body.PosY - struck.At.Y) & Bearing.Mask;
        body.PhysicalVelocityX += Along(TrapRules.Sine(away), speed);
        body.PhysicalVelocityY -= Along(TrapRules.Cosine(away), speed);
        body.ThrowSpin = context.Rng.NextInt(SpinRange) - (SpinRange / 2);
        if (target is not null)
        {
            target.PhysicalVelocityX += vx;
            target.PhysicalVelocityY += vy;
            target.CreationVelocityZ += vz;
        }
    }

    private static int Along(int trig, int length)
    {
        return (int)(((long)trig * length) >> 16);
    }
}
