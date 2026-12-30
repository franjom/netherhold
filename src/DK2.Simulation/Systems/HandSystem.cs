// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;

namespace DK2.Simulation.Systems;

/// <summary>The Hand of Evil: this tick's pick-ups, drops and slaps, plus the
/// two clocks that holding and slapping start.</summary>
/// <remarks>
/// <para>Runs before anything a creature does of its own accord, so a creature
/// being lifted this tick (state 75, in the hand a turn later, ADR-0731) takes no step and
/// one dropped onto marked work can start on it at once. Packet commands precede the creature sweep;
/// timed insertion follows in the keeper phase (ADR-0731). The complete native system order remains
/// partly unread; see <see cref="ISimulationSystem"/>.</para>
/// <para>Evidence, addresses and open questions: docs/research/hand-of-evil.md.
/// Decisions: ADR-0062.</para>
/// </remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-of-evil.md")]
public sealed class HandSystem : ISimulationSystem
{
    private const string SystemName = "Hand";
    public const byte FallingObjectProcess = 1;
    private const int PickupPreparationTicks = 1;

    /// <summary>Effect 32, Gold From Hand: the glint of gold leaving the hand (<c>0x004BC9CA</c>).</summary>
    public static readonly EffectId GoldFromHandEffect = new EffectId(32);

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    private readonly List<CreatureState> _landing = [];

    /// <summary>Pick-ups run DK2's stored-command path: action 57 (<c>0x00513480</c>), the hand state's
    /// callback <c>0x004C0BE0</c> and <c>Hand_PickUp</c> <c>0x004BC500</c>. None of them calls the
    /// permission <c>0x0048E6A0</c>, which only the cursor asks before the command is sent, so a recorded
    /// pick-up lifts whatever its slot holds, an enemy too (<see cref="HandRules.StoredPickupAccepts"/>).
    /// For packet playback only (ADR-0616); play keeps the permission here, our authoritative place.</summary>
    public bool StoredCommandPickups { get; init; }

    /// <summary>Whether the creature sweep (<see cref="CreatureUpdateSystem"/>) lands last turn's drops
    /// (<see cref="LandDue"/>); a host without it leaves this off and they land here.</summary>
    public bool LandsInCreatureUpdate { get; init; }
    /// <summary>The full pipeline completes timed pickups in <see cref="HandActionSystem"/>.
    /// Isolated command-only hosts retain their start-of-tick fallback.</summary>
    public bool CompletesInPlayerFrame { get; init; }

    /// <summary>A drop due this turn lands at the start of the creature's own update.</summary>
    internal static void LandDue(SimulationContext context, CreatureState creature)
    {
        if (context.LandingDueThisTick.Remove(creature) && creature.LandingPending)
        {
            Land(context, creature);
        }
    }

    public void Execute(SimulationContext context)
    {
        // The clocks first, then the keeper. A slap sets WorkFasterTicks to its
        // full length and must not be shortened by the same tick's decrement -
        // the original decrements in its creature update and slaps from the
        // input path, so its two never meet on one tick either.
        Tend(context);

        // Last turn's drops land in their own update, as 76's handler (0x0046EAB0) runs in the
        // creature's slot; a host without the creature sweep lands them here, in creature order.
        _landing.Clear();
        foreach (CreatureState creature in context.World.Creatures)
        {
            if (creature.LandingPending)
            {
                _landing.Add(creature);
            }
        }

        foreach (CreatureState creature in _landing)
        {
            if (LandsInCreatureUpdate)
            {
                context.LandingDueThisTick.Add(creature);
            }
            else
            {
                Land(context, creature);
            }
        }

        // Isolated hosts without the late player phase retain their existing command-phase fallback.
        if (!CompletesInPlayerFrame)
        {
            long now = context.Tick.Value;
            for (int i = 0; i < context.World.PlayerCount; i++)
            {
                ref PlayerState keeper = ref context.World.PlayerAtIndex(i);
                if (keeper.PendingLiftCreatureId != 0 && now - keeper.PendingLiftTick >= PickupPreparationTicks + 1)
                {
                    CompleteLift(context, keeper.PlayerId, new GameTick(now - 1));
                }
            }
        }

        foreach (PlayerCommand command in context.Input.All)
        {
            switch (command)
            {
                case PickUpCreatureCommand pick: PickUp(context, pick.PlayerId, pick.CreatureId, StoredCommandPickups, direct: false); break;
                case TakeCreatureCommand take: PickUp(context, take.PlayerId, take.CreatureId, StoredCommandPickups, direct: true); break;
                case PickUpObjectCommand lift: PickUpObject(context, lift); break;
                case PickUpStoreGoldCommand store: PickUpStoreGold(context, store); break;
                case DropCommand drop: Drop(context, drop); break;
                case SlapCreatureCommand slap: Slap(context, slap); break;
                case SlapObjectCommand slap: SlapObject(context, slap); break;
                case SlapTrapCommand slap:
                    if (context.World.TrapById(slap.TrapId.Value) is TrapState trap)
                    {
                        TrapRules.Slap(context, trap, slap.Heading);
                    }
                    break;
                case MintWageCommand mint: MintWage(context, mint); break;
                case WithdrawCounterGoldCommand withdraw: WithdrawCounterGold(context, withdraw); break;
            }
        }
    }

    private static void WithdrawCounterGold(SimulationContext context, WithdrawCounterGoldCommand command)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (!world.HasPlayer(command.PlayerId) || command.Amount.Value <= 0)
        {
            return;
        }

        List<HandItem> hand = world.Player(command.PlayerId).Hand;
        if (hand.Count >= HandRules.Capacity(database))
        {
            return;
        }

        if (!database.Objects.ContainsKey(FloorGold.TreasuryPileObjectId))
        {
            return;
        }

        int taken = GoldStore.Spend(world, database, command.PlayerId, command.Amount.Value);
        if (taken <= 0)
        {
            return;
        }

        ObjectState pile = world.SpawnObject(database, FloorGold.TreasuryPileObjectId, PlayerIds.Neutral, 0);
        pile.GoldHeld = taken;
        LeaveHandState(context, command.PlayerId);   // 0x00513D85, once the pile exists
        pile.InHand = true;
        hand.Add(HandItem.Of(pile));
        context.Emit(SystemName, "counter_gold_withdrawn",
            $"player={command.PlayerId} requested={command.Amount.Value} taken={taken} object={pile.Id}");
    }

    /// <summary>The pay remedy's gold (<see cref="MintWageCommand"/>): the wage spent from the
    /// stores, a pile of object 1 for the neutral player holding what was taken (<c>0x004B7A90</c>),
    /// then the hand. Not modelled: the pile's <c>+0x146</c> bit 4, whose reader is unread.</summary>
    private static void MintWage(SimulationContext context, MintWageCommand command)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        CreatureState? creature = world.CreatureById(command.CreatureId);
        if (creature is null || creature.OwnerPlayerId != command.PlayerId
            || !RoomIndex.Build(world, database).Any(r => r.OwnerPlayerId == command.PlayerId
                && r.Definition.TypeId == RoomTypeId.Treasury))
        {
            context.Emit(SystemName, "wage_refused", $"player={command.PlayerId} creature={command.CreatureId}");
            return;
        }

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);
        int wage = PaydayRules.Wage(database, definition, creature.Level);
        int taken = GoldStore.Spend(world, database, command.PlayerId, wage);
        if (FloorGold.Drop(world, database, 0, taken) is not ObjectState pile)
        {
            context.Emit(SystemName, "wage_refused", $"player={command.PlayerId} creature={creature.Id} reason=no_gold");
            return;
        }

        List<HandItem> hand = world.Player(command.PlayerId).Hand;
        bool held = hand.Count < HandRules.Capacity(database);
        if (held)
        {
            pile.InHand = true;
            hand.Add(HandItem.Of(pile));
        }
        context.Emit(SystemName, "wage_minted",
            $"player={command.PlayerId} creature={creature.Id} wage={wage} gold={taken} object={pile.Id} held={held}");
    }

    // ---------------------------------------------------------------- pick up

    /// <summary>The pick-up's first step. The cursor's action enters hand state 1 for any live creature
    /// (<c>0x00513480</c>), which leaves a state still pending first; the computer keeper's routines go
    /// straight on to the insert (<paramref name="direct"/>).</summary>
    private static void PickUp(SimulationContext context, PlayerId playerId, int creatureId, bool stored, bool direct)
    {
        WorldState world = context.World;
        CreatureState? creature = world.CreatureById(creatureId);
        if (creature is null || !world.HasPlayer(playerId))
        {
            return;
        }
        // Command 57's clear precedes hand admission (0x00513480).
        // Direct keeper preparation/insertion does not execute that wrapper.
        if (stored && !direct && CreatureStateMachine.HasState(creature))
        {
            creature.ReturnToJob = JobType.None;
            creature.ReturnRoom = RoomReference.None;
        }
        LeaveHandState(context, playerId);
        var command = new PickUpCreatureCommand(playerId, creatureId);

        if (stored ? !HandRules.StoredPickupAccepts(creature)
            : !HandRules.HasPickupPermission(world, context.Database, creature, command.PlayerId))
        {
            context.Emit(SystemName, "pickup_refused",
                $"player={command.PlayerId} creature={command.CreatureId} " +
                $"held={world.Player(command.PlayerId).Hand.Count} reason=permission");
            return;
        }

        if (!stored && !direct)
        {
            creature.ReturnToJob = JobType.None;
            creature.ReturnRoom = RoomReference.None;
        }

        // 0x004BFBD0 runs before 0x004BC500 tests the hand: state 75, through idle when the
        // current category is outside its mask, so a full hand still takes a fighter out of
        // its fight and leaves it there (HandRules.PreparationState). Its skip for a creature
        // already prepared compares the activity code with state id 0x4B (0x004BFBF8), which no
        // code equals: the skip never fires, so a creature already in 75 runs the whole block
        // again. Built as DK2 does it (DK2-101, ADR-0783).
        bool prepared = CreatureStateMachine.TrySetState(context.Hooks, creature, HandRules.PreparationState, context.Tick.Value);
        if (!prepared)
        {
            CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle, context.Tick.Value);
            prepared = CreatureStateMachine.TrySetState(context.Hooks, creature, HandRules.PreparationState, context.Tick.Value);
        }
        // 0x004BFBD0 ends a running action once 75 is taken (0x004BFC44), a melee hold included.
        if (prepared)
        {
            CreatureStateMachine.EndAction(creature);
        }

        var liftedAt = new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(creature.PosZ));
        // Leaving its state lets go of the job and the load, and the creature stops where it stands
        // (0x004C0BE0); 75 replaces a landing still pending.
        DropLoad(context, creature);
        TortureRules.Unstrap(context.Hooks, creature);
        CombatPitRules.Unmark(world, creature);   // 0x004BFBD0 clears the fight and Pit marks
        creature.ClearJob();
        TrainingStep.CancelAction(creature);
        if (creature.LandingPending)
        {
            creature.LandingPending = false;
            creature.PosZ = creature.LastPosZ = 0;
        }
        // 0x004BFBD0, once it has taken 75, ends its block with the +0x2CC stamp, player event 58 to the
        // lifting keeper (0x004BFCB0), creature event 65 (0x004BFCBD) and the lift sound, a creature
        // already in 75 included (DK2-101). All before the capacity test; only a refusal of 75 itself
        // leaves it silent (ADR-0770). Handle 0: the creature's own voice is not used.
        if (prepared)
        {
            creature.StateDeadlineTick = context.Tick.Value;
            context.FirePlayerEvent(command.PlayerId, PlayerTriggerEvent.CreaturePickedUp);
            context.FireCreatureEvent(creature, CreatureTriggerEvent.PickedUp);
            ThingSoundRules.RequestUnvoiced(context, SystemName, creature, ThingSoundEvent.PickedUp, liftedAt);
        }
        // 0x004C0BE0 requests the human callback's dust after preparation, before stopping the body.
        if (prepared && !direct)
        {
            context.RequestEffect(SystemName, new ViewEffectRequest(new EffectId(MovementDustSystem.FootDustEffectId), playerId,
                new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(0x1000)),
                new Dk2Angle(unchecked((ushort)creature.Heading))) { SourceCreatureId = new CreatureId(creature.Id) });
        }
        // The hand callback (0x004C0BE0) stops the creature after the prepare step (0x004C0C82).
        creature.Body.Vel = Steering.Fixed16Vector.Zero;
        // Hand state 1 is entered; its exit callback (0x004C0EA0) is the insert.
        ref PlayerState keeper = ref world.Player(command.PlayerId);
        keeper.PendingLiftCreatureId = creature.Id;
        keeper.PendingLiftTick = context.Tick.Value;
        context.Emit(SystemName, "lift_prepared", $"player={command.PlayerId} creature={creature.Id}");
        if (direct)
        {
            CompleteLift(context, playerId, context.Tick);
        }
    }

    /// <summary>Entering a hand state leaves the current one first (<c>0x004C09F0</c>, <c>0x004C0B50</c>):
    /// a lift still pending is taken. Each action enters a state only once its own test has passed, so
    /// the callers run this after that test.</summary>
    private static void LeaveHandState(SimulationContext context, PlayerId playerId)
    {
        CompleteLift(context, playerId, context.Tick);
    }

    /// <summary>Hand state 1's exit (<c>0x004C0EA0</c>, <c>Hand_PickUp</c> <c>0x004BC500</c>): the prepared
    /// creature enters state 78 before the hand flag is set. Its own refusals are tested here,
    /// not at the command. A creature that left state 75 meanwhile may still be taken.</summary>
    private static void CompleteLift(SimulationContext context, PlayerId playerId, GameTick pickupTick)
    {
        WorldState world = context.World;
        ref PlayerState keeper = ref world.Player(playerId);
        int id = keeper.PendingLiftCreatureId;
        if (id == 0)
        {
            return;
        }

        keeper.PendingLiftCreatureId = 0;
        keeper.PendingLiftTick = 0;
        CreatureState? creature = world.CreatureById(id);
        if (creature is null)
        {
            return;
        }

        var command = new PickUpCreatureCommand(playerId, id);
        // Hand_PickUp's order: already held, the capacity, dead (0x004BC562), then the disguise
        // (0x004BC5EF) before the dying bit and states 51 and 52 (0x004BC62E), so a disguised creature
        // that is dying or teleporting is still unmasked.
        if (!HandRules.InsertionFindsCreature(creature))
        {
            context.Emit(SystemName, "pickup_refused",
                $"player={playerId} creature={id} held={keeper.Hand.Count} reason=state");
            return;
        }
        if (world.Player(command.PlayerId).Hand.Count >= HandRules.Capacity(context.Database))
        {
            context.Emit(SystemName, "pickup_refused",
                $"player={command.PlayerId} creature={command.CreatureId} " +
                $"held={world.Player(command.PlayerId).Hand.Count} reason=hand_full");
            return;
        }
        // Hand_PickUp (0x004BC5EF): another keeper's hand unmasks a disguised creature and lets go.
        if (creature.SneakingAs != 0 && creature.OwnerPlayerId != command.PlayerId.Value)
        {
            creature.SneakingAs = 0;
            context.Emit(SystemName, "pickup_refused",
                $"player={command.PlayerId} creature={command.CreatureId} " +
                $"held={world.Player(command.PlayerId).Hand.Count} reason=disguise");
            return;
        }
        if (HandRules.InsertionRefusesState(creature))
        {
            context.Emit(SystemName, "pickup_refused",
                $"player={playerId} creature={id} held={keeper.Hand.Count} reason=state");
            return;
        }

        // Native insertion enters state 78 before changing the load, job or hand
        // membership (0x004BC656). Refused state entry leaves those untouched.
        if (!CreatureStateMachine.TrySetState(context.Hooks, creature, HandRules.HeldState, context.Tick.Value))
        {
            context.Emit(SystemName, "pickup_refused",
                $"player={command.PlayerId} creature={command.CreatureId} " +
                $"held={world.Player(command.PlayerId).Hand.Count} reason=held_state");
            return;
        }
        DropLoad(context, creature);
        TortureRules.Unstrap(context.Hooks, creature);
        CombatPitRules.Unmark(world, creature);   // 0x004BC500 clears the fighter and its forced target
        creature.ClearJob();
        TrainingStep.CancelAction(creature);

        creature.InHand = true;
        creature.PickupTick = pickupTick.Value;
        world.Player(command.PlayerId).Hand.Add(HandItem.Of(creature));

        context.Emit(SystemName, "picked_up",
            $"player={command.PlayerId} creature={creature.Id} " +
            $"held={world.Player(command.PlayerId).Hand.Count}");
    }

    internal static void AdvanceTimedPickup(SimulationContext context, PlayerId playerId)
    {
        ref PlayerState keeper = ref context.World.Player(playerId);
        if (keeper.PendingLiftCreatureId != 0
            && context.Tick.Value - keeper.PendingLiftTick >= PickupPreparationTicks)
        {
            CompleteLift(context, playerId, context.Tick);
        }
    }

    /// <summary>Lifts a loose object into the hand — a chicken out of a
    /// hatchery, a pile of gold off the floor, a special. CONFIRMED by the owner
    /// (2026-09-06); the hand holds objects as well as creatures per
    /// ADR-0075, which is what makes ADR-0074's prison eating reachable.</summary>
    private static void PickUpObject(SimulationContext context, PickUpObjectCommand command)
    {
        WorldState world = context.World;
        ObjectState? thing = world.ObjectById(command.ObjectId);
        if (thing is null || !world.HasPlayer(command.PlayerId))
        {
            return;
        }

        LeaveHandState(context, command.PlayerId);

        if (!HandRules.CanPickUpObject(world, context.Database, thing, command.PlayerId))
        {
            context.Emit(SystemName, "object_pickup_refused",
                $"player={command.PlayerId} object={command.ObjectId} " +
                $"held={world.Player(command.PlayerId).Hand.Count}");
            return;
        }

        if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
        {
            ChickenMovementRules.UnlinkHatchery(thing);
        }
        // A gold object floats its whole amount where it lay (0x004C0DDA): definition +0xF4 bit 0x40, the
        // object not already in the hand (0x004BCAE0), before it joins it. DK2 passes the object's stored height;
        // ours the floor's (ThingSoundRules.PointOf).
        if (((context.Database.ObjectById(thing.ObjectTypeId)?.Flags & ObjectFlags.TypeGold) == ObjectFlags.TypeGold) == true)
        {
            CostNumberRules.Show(context, SystemName, command.PlayerId, ThingSoundRules.PointOf(context, thing), thing.GoldHeld);
        }

        thing.InHand = true;
        world.Player(command.PlayerId).Hand.Add(HandItem.Of(thing));
        ThingSoundRules.Request(context, SystemName, thing, ThingSoundEvent.PickedUp);   // 0x004C0E01

        context.Emit(SystemName, "object_picked_up",
            $"player={command.PlayerId} object={thing.Id} " +
            $"type={thing.ObjectTypeId} " +
            $"from=({thing.TileIndex % world.Width},{thing.TileIndex / world.Width}) " +
            $"held={world.Player(command.PlayerId).Hand.Count}");
    }

    /// <summary>Lifts a store tile's pile whole (<c>0x004C0CB0</c>): all its gold leaves the room's
    /// tally and the keeper's total, and the tile is left with no pile. Ours makes the Gold Pile 1
    /// object here, from the tile's gold (ADR-0015).</summary>
    /// <remarks>Deviates: the pile is the neutral player's from the lift, as the counter's is
    /// (<see cref="WithdrawCounterGold"/>); DK2's keeps its keeper until its landing hands it to the
    /// neutral player (<c>0x0049EF90</c>). The floating amount (<c>0x0050FB70</c>) is shown. Not modelled:
    /// <c>+0x146</c> bit 4. The lift sound (<c>0xC3</c>) is requested in the pile object's category, which
    /// object 3 does not have, so it is silent.</remarks>
    private static void PickUpStoreGold(SimulationContext context, PickUpStoreGoldCommand command)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (world.HasPlayer(command.PlayerId) && world.Contains(command.Tile) && world.Tile(command.Tile.X, command.Tile.Y).GoldHeld > 0)
        {
            LeaveHandState(context, command.PlayerId);
        }

        if (!HandRules.CanPickUpStoreGold(world, database, command.Tile, command.PlayerId))
        {
            context.Emit(SystemName, "store_gold_pickup_refused",
                $"player={command.PlayerId} tile={command.Tile.X},{command.Tile.Y}");
            return;
        }

        int tileIndex = world.TileIndex(command.Tile);
        ref TileState tile = ref world.TileAtIndex(tileIndex);
        int gold = tile.GoldHeld;
        tile.GoldHeld = 0;
        tile.StoreGoldLinkOrder = 0;
        ObjectState pile = world.SpawnObject(database, FloorGold.TreasuryPileObjectId, PlayerIds.Neutral, tileIndex);
        pile.GoldHeld = gold;
        // The pile's whole amount floats up where it lay (0x004C0DDA; the store pile is a gold object).
        CostNumberRules.Show(context, SystemName, command.PlayerId, ThingSoundRules.PointOf(context, pile), gold);
        pile.InHand = true;
        List<HandItem> hand = world.Player(command.PlayerId).Hand;
        hand.Add(HandItem.Of(pile));
        ThingSoundRules.Request(context, SystemName, pile, ThingSoundEvent.PickedUp);
        context.Emit(SystemName, "store_gold_picked_up",
            $"player={command.PlayerId} tile={command.Tile.X},{command.Tile.Y} gold={gold} object={pile.Id} held={hand.Count}");
    }

    /// <summary>
    /// Makes a worker let go of the object and the body it was carrying, where
    /// it stands.
    /// </summary>
    private static void DropLoad(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;

        if (ObjectCarryRules.DropWhatever(world, creature))
        {
            context.Emit(SystemName, "object_dropped",
                $"creature={creature.Id} at=({creature.Tile.X},{creature.Tile.Y}) reason=carrier_picked_up");
        }

        if (creature.CarriedCreatureId < 0)
        {
            return;
        }

        CreatureState? body = world.CreatureById(creature.CarriedCreatureId);
        if (body is null)
        {
            creature.CarriedCreatureId = -1;
            return;
        }

        CarryRules.PutDown(creature, body);
        context.Emit(SystemName, "body_dropped",
            $"creature={creature.Id} body={body.Id} " +
            $"at=({body.Tile.X},{body.Tile.Y}) reason=carrier_picked_up");
    }

    // ------------------------------------------------------------------- drop

    /// <summary>Heart removal's <c>0x004BCA40</c>: release the stack top at its retained position,
    /// suppress a creature's corpse, then call slot +0x20 (zero health). No command gate or
    /// creature update runs here: this is already the thing pass's removal walk.</summary>
    internal static void DropAllOnHeartLoss(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        List<HandItem> hand = world.Player(playerId).Hand;
        while (hand.Count != 0)
        {
            HandItem held = hand[^1];
            if (held.IsObject && world.ObjectById(held.Id) is { } thing)
            {
                FpPosition3 point = ThingSoundRules.PointOf(context, thing);
                point = ObjectDropPosition(context, thing, point);
                ReleaseObject(context, playerId, thing, point);
                if (FloorGoldLandingRules.Handles(thing))
                {
                    context.RequestEffect(SystemName, new ViewEffectRequest(GoldFromHandEffect, playerId, point));
                    thing.OwnerPlayerId = PlayerIds.Neutral;
                }
                ThingSoundRules.Request(context, SystemName, thing, ThingSoundEvent.Dropped, point);
                thing.Heading = 0;
                thing.Health = 0;
                context.Emit(SystemName, "object_dropped",
                    $"player={playerId} object={thing.Id} type={thing.ObjectTypeId} tile={thing.TileIndex} held={hand.Count}");
            }
            else if (!held.IsObject && world.CreatureById(held.Id) is { } creature)
            {
                var point = new FpPosition3(new Fp32(creature.PosX), new Fp32(creature.PosY), new Fp32(creature.PosZ));
                CreaturePhysicsRules.SetHeight(world, context.Database, creature, point.Z.Raw);
                point = new FpPosition3(point.X, point.Y, new Fp32(creature.PosZ));
                ReleaseCreature(context, playerId, creature, point, new Dk2Angle(0), advanceUpdate: false);
                creature.CorpseSuppressed = true;
                creature.Health = 0;
            }
            else
            {
                hand.RemoveAt(hand.Count - 1);
            }
        }
    }

    private static void AcceptedDrop(SimulationContext context, PlayerId player, bool gold)
    {
        context.Events.Emit(new SimEvent(context.Tick, SystemName, "hand_drop_accepted", $"player={player} gold={gold}")
        {
            HandDrop = new HandDropFeedback(player, gold),
        });
    }

    private static void Drop(SimulationContext context, DropCommand command)
    {
        WorldState world = context.World;
        List<HandItem> hand = world.Player(command.PlayerId).Hand;
        // The drop action tests the hand's count before it enters its state (0x00513661): with only a
        // lift pending it does nothing, and the keeper's frame takes the creature.
        if (hand.Count == 0)
        {
            return;
        }

        LeaveHandState(context, command.PlayerId);

        if (command.Position is FpPosition2 position && position.Tile != command.Tile)
        {
            context.Emit(SystemName, "drop_refused", $"player={command.PlayerId} position_outside_tile");
            return;
        }

        if (!world.Contains(command.Tile))
        {
            context.Emit(SystemName, "drop_refused",
                $"player={command.PlayerId} tile={command.Tile.X},{command.Tile.Y} off_map");
            return;
        }

        // Last in, first out - CONFIRMED by the owner, and the original reads
        // back the slot it is about to free. A keeper holding three things and
        // dropping twice puts down the third and then the second.
        HandItem held = hand[^1];
        if (held.IsObject)
        {
            DropObject(context, command, held);
            return;
        }

        int creatureId = held.Id;
        CreatureState? creature = world.CreatureById(creatureId);
        if (creature is null)
        {
            // The thing in the hand stopped existing. Nothing in this project
            // can do that yet; the hand is emptied rather than wedged.
            hand.RemoveAt(hand.Count - 1);
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);

        // DK2's drop gate (0x0040D8F0, ADR-0526), which DK2 asks before a drop exists; ours here. A computer
        // keeper's drop meets neither test but on a live Heart's platform (HandRules.ComputerMayDrop).
        if (!MayDrop(world, context.Database, command, held))
        {
            context.Emit(SystemName, "drop_refused",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} not_allowed");
            return;
        }

        // Ours past the gate: a disposal tile (DisposalRules, ADR-0148; never a prisoner), a Heart
        // platform tile the gate let it onto (ADR-0526), or one the creature can stand on.
        if (!command.ByComputer && !HandRules.CreatureLands(world, context.Database, command.PlayerId, creature, command.Tile, out _))
        {
            context.Emit(SystemName, "drop_refused",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} not_walkable");
            return;
        }

        AcceptedDrop(context, command.PlayerId, gold: false);
        // Hand_Drop 0x004BC81D ends every creature drop on C4, at the supplied position and with handle 0.
        ThingSoundRules.RequestUnvoiced(context, SystemName, creature, ThingSoundEvent.Dropped, DropPoint(world, command));

        // A captive IS an offering, and the Temple is ADR-0064's one exception (Q314, CONFIRMED owner 2026-09-16).
        // No creature is offered here: it lands, and on a Temple floor slot 76 hands it to 101, which offers it
        // (an own creature through the room drop, any other through 76's enemy arm; ADR-0847).
        var point = new FpPosition3(
            new Fp32(command.Position?.X.Raw ?? CreatureState.CentreOf(command.Tile.X)),
            new Fp32(command.Position?.Y.Raw ?? CreatureState.CentreOf(command.Tile.Y)),
            new Fp32(DropLandingRules.DropHeight - FloorHeightRules.Ordinary));
        ReleaseCreature(context, command.PlayerId, creature, point, command.Heading, advanceUpdate: true);
    }

    /// <summary>The gate of whoever sent the drop: the human's, or the computer keeper's.</summary>
    private static bool MayDrop(WorldState world, GameDatabase database, DropCommand command, HandItem held)
    {
        return command.ByComputer
            ? HandRules.ComputerMayDrop(world, database, command.PlayerId, held, command.Tile)
            : HandRules.CanDrop(world, database, command.PlayerId, held, command.Tile);
    }

    private static void ReleaseCreature(SimulationContext context, PlayerId playerId, CreatureState creature,
        FpPosition3 position, Dk2Angle? angle, bool advanceUpdate)
    {
        WorldState world = context.World;
        List<HandItem> hand = world.Player(playerId).Hand;
        TilePos tile = new FpPosition2(position.X, position.Y).Tile;
        hand.RemoveAt(hand.Count - 1);
        creature.PosX = position.X.Raw;
        creature.PosY = position.Y.Raw;
        if (world.Contains(tile))
        {
            var owner = new PlayerId(world.Tile(tile).OwnerPlayerId);
            if (owner.Value != creature.OwnerPlayerId && owner != playerId
                && context.Database.RoomByTerrain(world.Tile(tile).TerrainId)?.TypeId == RoomTypeId.Lair)
            {
                world.ChangeCreatureOwner(context.Database, creature, owner);
            }
        }
        creature.InHand = false;
        creature.PickupTick = context.Tick.Value;
        creature.DroppedTick = context.Tick.Value;
        // 0x004BC7D7 ignores the state kick's result; 78 to 76 retains the running action.
        CreatureStateMachine.TrySetState(context.Hooks, creature, DropLandingRules.LandingState, context.Tick.Value);

        // 76 records whether it landed on a room; the needs leave it be for five seconds (ADR-0202).
        creature.DroppedOnARoom = world.Contains(tile)
            && RoomIndex.RoomAt(world, context.Database, world.TileIndex(tile)) is not null;
        // Hand_Drop 0x004BC710 puts the creature at the supplied point; the tile's centre stands in for a
        // drop with no pointer position (the keeper AI's).
        if (!advanceUpdate)
        {
            creature.LastPosX = creature.PosX;
            creature.LastPosY = creature.PosY;
            creature.LastPosZ = position.Z.Raw;
            var soundPoint = new FpPosition3(position.X, position.Y, new Fp32(position.Z.Raw + FloorHeightRules.Ordinary));
            ThingSoundRules.RequestUnvoiced(context, SystemName, creature, ThingSoundEvent.Dropped, soundPoint);
        }
        // The drop stops the body at the new position itself (0x004BC7FB), in any state.
        Navigation.WorldSteering.SyncBody(creature);
        creature.Body.Vel = Steering.Fixed16Vector.Zero;
        creature.ClearJob();
        // The drop writes the command's angle to the heading (0x004BCA08) after stopping the body at its
        // own point. That turn's Follow Path then turns once toward the stop's bearing, 0; the update's
        // steering gate (0x0048A225) leaves an Imp out, so an Imp keeps the angle (drop-heading.md).
        creature.PreviousHeading = angle?.Value ?? creature.Heading;
        if (angle is Dk2Angle dropAngle)
        {
            int heading = dropAngle.Value;
            if (advanceUpdate && creature.CreatureTypeId != Combat.CombatRules.ImpCreatureTypeId)
            {
                Steering.Bearing.TurnToward(ref heading, 0,
                    SimulationTiming.TurnRatePerTick(context.Database.CreatureById(creature.CreatureTypeId)));
            }

            creature.Heading = heading;
        }

        // State 76 falls for the rest of this turn and lands on the next (hand-drop-landing.md section 2).
        // Hand_Drop copies its point, height 0x2000 included, into the previous position (0x004BC7DC); the
        // creature's update then falls a turn of gravity. The view draws the fall between the two.
        creature.PosZ = advanceUpdate ? DropLandingRules.FallingHeight : position.Z.Raw;
        creature.LastPosZ = position.Z.Raw;
        creature.LandingPending = true;
        context.LandingDueThisTick.Remove(creature);   // a re-drop this turn lands on the next
        creature.LandingDropperPlayerId = playerId.Value;
        context.Emit(SystemName, "dropped_falling",
            $"player={playerId} creature={creature.Id} tile={tile.X},{tile.Y} held={hand.Count}");
    }

    /// <summary>The landing, a turn after the drop: state 76's handler once the fall reaches the floor
    /// (<c>0x0046EAB0</c>).</summary>
    private static void Land(SimulationContext context, CreatureState creature)
    {
        WorldState world = context.World;
        var player = new PlayerId(creature.LandingDropperPlayerId);
        creature.LandingPending = false;
        creature.PreviousHeading = creature.Heading;
        // Lifted again before it landed, or dying: 76 sends a dying creature to its death fall instead.
        if (creature.InHand)
        {
            return;
        }

        // The push off a Heart's platform comes first. DK2 gives it on 76's first update, the drop's (Q1769).
        DropLandingRules.PushOffTheHeart(context, SystemName, creature);

        // 0x0046EE5F: the contact thud 0xF6 (0x0046EEA9), voiced in the creature's category, unless its cell
        // is a Temple floor slot (0x00453A20(0xD), 0x00454110). It precedes the dying test, so a dying one thuds.
        int cell = world.Contains(creature.Tile) ? world.TileIndex(creature.Tile) : -1;
        if (cell < 0 || RoomIndex.RoomAt(world, context.Database, cell) is not { Definition.TypeId: RoomTypeId.Temple } temple
            || !AutoFurnitureRules.IsFloorSlot(world, temple, cell))
        {
            ThingSoundRules.Request(context, SystemName, creature, ThingSoundEvent.DropLanded);
        }

        // The landing turn's previous height is the fall's (the update's copy precedes 76's handler, 0x00489FE6).
        creature.PosZ = 0;
        creature.LastPosZ = DropLandingRules.FallingHeight;
        context.LandedThisTick.Add(creature);
        // State 76 attempts idle, then ends the retained action before every landing branch.
        CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle, context.Tick.Value);
        CreatureStateMachine.EndAction(creature);
        if (CreatureDeathRules.IsDown(creature) || creature.Health < 1)
        {
            return;
        }

        if (!world.Contains(creature.Tile) || !world.HasPlayer(player))
        {
            return;
        }

        var command = new DropCommand(player, creature.Tile);
        List<HandItem> hand = world.Player(player).Hand;
        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        int landingTileIndex = (command.Tile.Y * world.Width) + command.Tile.X;
        HandRules.CreatureLands(world, context.Database, player, creature, command.Tile, out bool disposed);

        // Portal disposal enters 197; its handler shares the leaving side effects.
        // Neither Portal nor Heart disposal spills gold (creature-leaving.md section 2, Q137).
        if (disposed)
        {
            if ((definition.Flags & CreatureFlags.IsWorker) != 0 && PlayerIds.IsKeeper(creature.OwnerPlayerId))
            {
                StateShadow.ToIdle(context, SystemName, creature);
                if (context.DropCombat.TryAcquire(context, creature, definition))
                {
                    return;
                }
            }
            if (LeavingRules.IsDropCentre(world, context.Database, command.Tile, creature.OwnerPlayerId))
            {
                if (!((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
                {
                    // The hand disposes only at a Portal (0x0040AE80), whose drop is immediate.
                    DropLandingRules.AfterGettingUp(context, SystemName, creature, definition);
                    return;
                }
                StateShadow.MoveOrViaIdle(context, SystemName, creature, LeavingRules.PortalDropState);
                return;
            }
            // A worker through its Heart's centre is 71's give-back (76 sets 71 on cell byte 0x40):
            // Create Imp's mana to the tile owner first, then its gold is lost and it is destroyed.
            if (((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
            {
                PlayerId owner = world.TileAtIndex(landingTileIndex).OwnerPlayerId;
                int refund = DropLandingRules.CreditWorkerGivenBack(world, context.Database, owner);
                context.Emit(SystemName, "worker_given_back",
                    $"creature={creature.Id} player={owner} mana={refund} gold_lost={creature.GoldHeld} " +
                    $"at=({command.Tile.X},{command.Tile.Y})");
            }

            context.Emit(SystemName, "creature_left",
                $"creature={creature.Id} type={definition.Name} " +
                $"player={creature.OwnerPlayerId} " +
                $"at=({command.Tile.X},{command.Tile.Y}) " +
                $"gold_lost={creature.GoldHeld} via=thrown_in " +
                $"by={command.PlayerId} held={hand.Count}");

            creature.GoldHeld = 0; // spent, not spilled (0x004592FF)
            CreatureHealthSystem.EndWithoutBody(context, SystemName, creature); // 0x004592EC, 0x00459309
            return;
        }

        // Native76 takes an enemy room's drop state before it distinguishes workers.
        RoomInstance? pit = CombatPitRules.PitAt(world, context.Database, landingTileIndex);
        PlayerId tileOwner = world.Tile(command.Tile.X, command.Tile.Y).OwnerPlayerId;
        bool enemyPit = tileOwner != creature.OwnerPlayerId && tileOwner != PlayerIds.Neutral;
        if (pit is not null && enemyPit && CombatPitRules.IsFloor(pit, landingTileIndex)
            && CombatPitSystem.Move(context, creature, CombatPitRules.ArrivingState))
        {
            creature.PrisonOwnerPlayerId = pit.OwnerPlayerId;
            context.Emit(SystemName, "dropped_in_pit",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} held={hand.Count}");
            return;
        }

        // A creature lifted out of a cell stays that keeper's prisoner while in
        // the hand, and where it lands decides whether it stays one: back onto
        // a tile of one of the keeper's prisons and it is imprisoned again,
        // anywhere else and it is loose (ADR-0064). The third destination the owner
        // named is a torture device in the keeper's own Torture Chamber (ADR-0193).
        bool freed = false;
        if (PrisonRules.HasKeeperBinding(creature) && creature.OwnerPlayerId != command.PlayerId)
        {
            if (TortureRules.TryStrap(context.Hooks, creature, command.PlayerId, landingTileIndex))
            {
                context.Emit(SystemName, "captive_strapped",
                    $"player={command.PlayerId} creature={creature.Id} " +
                    $"owner={creature.OwnerPlayerId} tile={command.Tile.X},{command.Tile.Y} " +
                    $"held={hand.Count}");
                return;
            }

            if (DropIntoACell(context, command, creature))
            {
                return;
            }

            context.Emit(SystemName, "prisoner_freed",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"owner={creature.OwnerPlayerId} " +
                $"tile={command.Tile.X},{command.Tile.Y} reason=dropped_outside " +
                $"held={hand.Count}");

            // Released below: 76 stuns it with PrisonOwner (+0x3CB) still set and 255's end clears it
            // (0x004811E5), so while it lies stunned its jailer may lift it again and once up may not
            // (owner, 2026-11-01). One 76 does not stun is released at once (ours; DK2 clears the word
            // in idle, 0x00477482).
            freed = true;
            if (creature.Activity is CreatureActivity.Imprisoned or CreatureActivity.BeingTortured)
            {
                creature.ClearJob();
            }
            // Out of the captive states as the hand's 78 and 76 take it in DK2; the word stays.
            CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle);
        }
        if ((definition.Flags & CreatureFlags.IsWorker) != 0 && PlayerIds.IsKeeper(creature.OwnerPlayerId))
        {
            StateShadow.ToIdle(context, SystemName, creature);
            if (context.DropCombat.TryAcquire(context, creature, definition))
            {
                return;
            }

            // 76's worker switch, on a tile of the worker's keeper: a Temple floor slot sets the Temple's drop state,
            // 101, with no job (0x0046F101-0x0046F12E); 101 offers it on the pool the turn after.
            if (tileOwner == creature.OwnerPlayerId
                && RoomIndex.RoomAt(world, context.Database, landingTileIndex) is { Definition.TypeId: RoomTypeId.Temple } workerTemple
                && AutoFurnitureRules.IsFloorSlot(world, workerTemple, landingTileIndex)
                && CreatureStateMachine.TrySetState(context.Hooks, creature, TempleStep.EnteringState, context.Tick.Value))
            {
                context.Emit(SystemName, "dropped_in_temple",
                    $"player={command.PlayerId} creature={creature.Id} tile={command.Tile.X},{command.Tile.Y} job=none held={hand.Count}");
                return;
            }
        }
        if (creature.OwnerPlayerId == command.PlayerId
            && TortureRules.TryStrapOwn(context.Hooks, creature, landingTileIndex))
        {
            // A Torture Chamber's drop state is 130 for any creature but a Horned Reaper (ADR-0200).
            context.Emit(SystemName, "own_strapped",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} held={hand.Count}");
            return;
        }

        // 76's enemy arm (0x0046EF29-0x0046EF99) on a Temple floor slot: a creature whose owner is neither the tile's
        // nor neutral, the room drop's query taking it over (0x004E8ECE), is set to 1, then the room's second state
        // (the Temple's row 0x006A20B4: 101), and the room's owner goes in its jailer word (+0x3CB). 101 offers it.
        if (enemyPit
            && RoomIndex.RoomAt(world, context.Database, landingTileIndex) is { Definition.TypeId: RoomTypeId.Temple } enemyTemple
            && AutoFurnitureRules.IsFloorSlot(world, enemyTemple, landingTileIndex)
            && CreatureStateMachine.TrySetState(context.Hooks, creature, TempleStep.EnteringState, context.Tick.Value))
        {
            creature.PrisonOwnerPlayerId = enemyTemple.OwnerPlayerId;
            context.Emit(SystemName, "dropped_in_enemy_temple",
                $"player={command.PlayerId} creature={creature.Id} owner={creature.OwnerPlayerId} " +
                $"tile={command.Tile.X},{command.Tile.Y} held={hand.Count}");
            return;
        }

        // The ordinary room branch includes low-Number workers. A keeper worker's switch has no pit arm.
        bool ordinaryRoomDrop = (definition.Flags & CreatureFlags.IsWorker) == 0
            || creature.OwnerPlayerId < PlayerIds.FirstKeeper;
        if (ordinaryRoomDrop && creature.CasinoBigWinnerTicks == 0
            && pit is not null && CombatPitRules.IsFloor(pit, landingTileIndex)
            && CombatPitSystem.Move(context, creature, CombatPitRules.ArrivingState))
        {
            creature.DroppedToDoJob = JobType.None;
            context.Emit(SystemName, "dropped_in_pit",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} held={hand.Count}");
            return;
        }

        // The Temple's query arm (0x004E8ECE) takes over a creature landing on one of its floor slots
        // (0x00454110), and 76 calls the room drop (0x004E8DA0(0), 0x0046F18A) with no stun: 1, then 101
        // and the remembered Praying job, or idle when that is refused. The tile's owner is the creature's
        // or neutral here; on another player's Temple 76's enemy arm took it above (Q951).
        if (ordinaryRoomDrop && (tileOwner == creature.OwnerPlayerId || tileOwner == PlayerIds.Neutral)
            && RoomIndex.RoomAt(world, context.Database, landingTileIndex) is { Definition.TypeId: RoomTypeId.Temple } landingTemple
            && AutoFurnitureRules.IsFloorSlot(world, landingTemple, landingTileIndex))
        {
            if (freed)
            {
                PrisonRules.Release(context.Hooks, creature);
            }

            JobType? prayer = creature.CasinoBigWinnerTicks == 0
                ? JobRules.TryDropOnARoom(context.Hooks, creature, definition, landingTileIndex)
                : null;
            context.Emit(SystemName, "dropped_in_temple",
                $"player={command.PlayerId} creature={creature.Id} tile={command.Tile.X},{command.Tile.Y} " +
                $"job={prayer?.ToString() ?? "none"} held={hand.Count}");
            return;
        }

        // A non-worker no room takes over lands in 76 and is stunned there (0x00491830(255),
        // Q201): it gets up in 257, which asks the room underfoot for its job, or stands in 250
        // (DropLandingRules, ADR-0226). 76 never compares the creature's owner with the hand's: a
        // non-worker (0x0046EFA7), or a worker of a player numbered below 3, a hero's or a neutral's
        // (0x0046EFB7), goes to the stun at 0x0046F173. Only a stored pick-up puts another keeper's or
        // a hero's creature in the hand (ADR-0616). A freed prisoner is stunned too (owner, 2026-11-01).
        bool stuns = !((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker)
            || creature.OwnerPlayerId < PlayerIds.FirstKeeper;
        if (stuns && Combat.StatusEffectRules.StunOnLanding(context, creature, definition))
        {
            context.Emit(SystemName, "dropped_stunned",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} ticks={creature.StunTicks} held={hand.Count}");
            return;
        }
        if (freed)
        {
            PrisonRules.Release(context.Hooks, creature);
        }

        // A one-shot ticket: the next look spends it around the landing tile, and the
        // 12.5% bonus turns on only if that look finds something (ADR-0069). The timer
        // goes to zero because a dropped worker skips the chooser's cap. The kind just
        // done is zeroed, the aimed kind kept: state 11 writes +0x98 only (0x00463DD2).
        bool worker = ((definition.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker);
        creature.JustDropped = worker;
        creature.LastTaskKind = ImpTaskKind.None;
        if (worker)
        {
            creature.TimerTicks = 0;
            creature.WorkerIdle = false;
        }

        context.Emit(SystemName, "dropped",
            $"player={command.PlayerId} creature={creature.Id} " +
            $"tile={command.Tile.X},{command.Tile.Y} " +
            $"worker={(worker ? "yes" : "no")} held={hand.Count}");
    }

    /// <summary>Puts a prisoner back in a cell if it was dropped on a tile of
    /// one of the dropper's own prisons; returns whether it took.</summary>
    /// <remarks>The tile need not be free: dropping into a full prison is the
    /// manual's "manual overcrowding", which <see cref="PrisonSystem"/> rolls a
    /// jail break on. Only a keeper can do it; an imp will not.</remarks>
    private static bool DropIntoACell(
        SimulationContext context, DropCommand command, CreatureState creature)
    {
        WorldState world = context.World;
        int here = (command.Tile.Y * world.Width) + command.Tile.X;

        foreach (RoomInstance room in RoomIndex.Build(world, context.Database))
        {
            if (!PrisonRules.IsPrisonOf(room, command.PlayerId))
            {
                continue;
            }
            // Only a floor slot takes it back: 0x004E8DA0's Prison arm 0x004E8E82 asks
            // Room_IsFloorSlot 0x00454110, an interior tile for a Prison. On the rim it is stunned
            // and loose, its jailer word kept until 255 ends, as off the Prison (ADR-0775).
            if (!room.TileIndices.Contains(here) || !room.IsInterior(here))
            {
                continue;
            }

            PrisonRules.Imprison(context.Hooks, creature, command.PlayerId, here, dropped: true);

            int held = PrisonRules.PrisonerCount(world, room);
            context.Emit(SystemName, "prisoner_returned",
                $"player={command.PlayerId} creature={creature.Id} " +
                $"owner={creature.OwnerPlayerId} " +
                $"tile={command.Tile.X},{command.Tile.Y} " +
                $"held={held} capacity={PrisonRules.Capacity(room)}");
            return true;
        }

        return false;
    }


    /// <summary>Puts an object down where DK2's drop gate lets it (<see cref="HandRules.CanDrop"/>,
    /// ADR-0526): allied ground, or any open tile for Call To Arms; a computer keeper's anywhere but on a
    /// live Heart's platform (Q541).</summary>
    /// <remarks>A chicken or gold dropped onto a creature feeds or pays it at once
    /// (<see cref="DropDeliveryRules"/>, ADR-0217). Not implemented: the handler's
    /// branch giving a chicken to the keeper of the Hatchery it lands in, which the
    /// hand reaches only on an ally's Hatchery.</remarks>
    /// <summary>The position the human drop hands Hand_Drop (<c>0x004C0EE0</c>): height 0x2000, written at
    /// <c>0x004C0F68</c> on both arms; X and Y from the thing under the hand when that creature is live,
    /// else the pointer's. Deviates for the keeper AI, which drops with its own position, and where ours
    /// has no pointer position (the tile's centre stands in).</summary>
    private static FpPosition3 DropPoint(WorldState world, DropCommand command)
    {
        if (world.CreatureById(command.TargetCreatureId) is { } under)
        {
            return new FpPosition3(new Fp32(under.PosX), new Fp32(under.PosY), new Fp32(DropLandingRules.DropHeight));
        }

        FpPosition2 at = command.Position ?? new FpPosition2(
            new Fp32(CreatureState.CentreOf(command.Tile.X)), new Fp32(CreatureState.CentreOf(command.Tile.Y)));
        return new FpPosition3(at.X, at.Y, new Fp32(DropLandingRules.DropHeight));
    }

    private static void DropObject(
        SimulationContext context, DropCommand command, HandItem held)
    {
        WorldState world = context.World;
        List<HandItem> hand = world.Player(command.PlayerId).Hand;

        ObjectState? thing = world.ObjectById(held.Id);
        if (thing is null)
        {
            // The thing in the hand stopped existing. The slot is freed rather
            // than wedged, exactly as for a creature.
            hand.RemoveAt(hand.Count - 1);
            return;
        }

        if (!MayDrop(world, context.Database, command, held))
        {
            context.Emit(SystemName, "drop_refused",
                $"player={command.PlayerId} object={thing.Id} " +
                $"tile={command.Tile.X},{command.Tile.Y} not_allowed");
            return;
        }

        AcceptedDrop(context, command.PlayerId, context.Database.ObjectById(thing.ObjectTypeId)!.IsGold);
        // 0x004BC9AB: gold (types 1-3) dropped with no thing under the hand asks for effect 32, Gold
        // From Hand, at the drop point for the keeper. Ours puts it on the floor (the fall is collapsed).
        if (FloorGoldLandingRules.Handles(thing) && world.CreatureById(command.TargetCreatureId) is null)
        {
            FpPosition2 at = command.Position ?? new FpPosition2(
                new Fp32(CreatureState.CentreOf(command.Tile.X)), new Fp32(CreatureState.CentreOf(command.Tile.Y)));
            context.RequestEffect(SystemName, new ViewEffectRequest(GoldFromHandEffect, command.PlayerId,
                new FpPosition3(at.X, at.Y, new Fp32(EggLaunchRules.FloorHeight(world, context.Database, at.X, at.Y)))));
        }
        // 0x004BCA02: every object drop ends on C4 in the object's category, with its handle.
        ThingSoundRules.Request(context, SystemName, thing, ThingSoundEvent.Dropped, DropPoint(world, command));

        int landingTileIndex = (command.Tile.Y * world.Width) + command.Tile.X;
        TempleSacrificeRules.Reconcile(world, context.Database);
        RoomInstance? temple = RoomIndex.RoomAt(world, context.Database, landingTileIndex);
        // Object state 4 offers only on a tile the Temple surrounds (0x0049F632), the pool.
        if (TempleSacrificeRules.IsTemple(temple, command.PlayerId) && TempleStep.InThePool(world, temple!, landingTileIndex))
        {
            hand.RemoveAt(hand.Count - 1);
            thing.InHand = false;
            SacrificeResult result = TempleSacrificeRules.OfferObject(
                world, context.Database, temple!, thing, landingTileIndex);
            EmitSacrifice(context, command.PlayerId, "object", thing.ObjectTypeId,
                command.Tile, hand.Count, result);
            return;
        }

        var releasePoint = new FpPosition3(
            new Fp32(command.Position?.X.Raw ?? CreatureState.CentreOf(command.Tile.X)),
            new Fp32(command.Position?.Y.Raw ?? CreatureState.CentreOf(command.Tile.Y)), new Fp32(thing.PosZ));
        ReleaseObject(context, command.PlayerId, thing, releasePoint);
        if (FloorGoldLandingRules.Handles(thing)
            || thing.ObjectTypeId is HatcheryRules.ChickenObjectId or HatcheryRules.EggObjectId
            || ObjectCarryRules.HomeRoomFor(context.Database, thing.ObjectTypeId) is not null)
        {
            FpPosition2? point = FloorGoldLandingRules.Handles(thing) ? command.Position : null;
            thing.PosX = point?.X.Raw ?? CreatureState.CentreOf(command.Tile.X);
            thing.PosY = point?.Y.Raw ?? CreatureState.CentreOf(command.Tile.Y);
        }

        context.Emit(SystemName, "object_dropped",
            $"player={command.PlayerId} object={thing.Id} " +
            $"type={thing.ObjectTypeId} " +
            $"tile={command.Tile.X},{command.Tile.Y} held={hand.Count}");

        if (DropDeliveryRules.RecipientOf(world, context.Database, thing, command.TargetCreatureId)
            is not { } recipient)
        {
            if (FloorGoldLandingRules.Handles(thing))
            {
                FloorGoldLandingRules.Land(context, thing);
            }

            if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId)
            {
                ChickenMovementRules.Land(context, thing);
            }

            return;
        }

        DropDelivery given = DropDeliveryRules.Deliver(context, SystemName, thing, recipient);
        context.Emit(SystemName, "object_delivered",
            $"player={command.PlayerId} object={thing.Id} creature={recipient.Id} " +
            $"{(given.Gold
                ? $"gold pocketed={given.Pocketed} wage_cleared={given.WageCleared}"
                : $"chicken healed={given.Healed} hunger={recipient.HungerNeed}")}");
    }

    private static void ReleaseObject(SimulationContext context, PlayerId playerId, ObjectState thing, FpPosition3 point)
    {
        WorldState world = context.World;
        List<HandItem> hand = world.Player(playerId).Hand;
        hand.RemoveAt(hand.Count - 1);
        thing.InHand = false;
        thing.PosX = point.X.Raw;
        thing.PosY = point.Y.Raw;
        thing.PosZ = point.Z.Raw;
        TilePos tile = new FpPosition2(point.X, point.Y).Tile;
        thing.TileIndex = tile.Y * world.Width + tile.X;
        if (thing.ObjectTypeId == HatcheryRules.ChickenObjectId && world.Contains(tile)
            && context.Database.RoomByTerrain(world.Tile(tile).TerrainId)?.TypeId == RoomTypeId.Hatchery)
        {
            thing.OwnerPlayerId = world.Tile(tile).OwnerPlayerId;
        }
        thing.ProcessState = FallingObjectProcess;
        thing.ProcessAgeTicks = 0;
    }

    private static FpPosition3 ObjectDropPosition(SimulationContext context, ObjectState thing, FpPosition3 point)
    {
        const int ceiling = 3 * Fp32.One;
        const int aboveCeilingHeight = 2 * Fp32.One;
        int floor = FloorHeightRules.At(context.World, context.Database, point.X.Raw, point.Y.Raw);
        int height = thing.PosZ;
        if (height < floor)
        {
            height = floor;
            thing.PhysicalVelocityZ = 0;
        }
        else if (height > ceiling)
        {
            height = aboveCeilingHeight;
        }
        return new FpPosition3(point.X, point.Y, new Fp32(height));
    }

    internal static void EmitSacrifice(
        SimulationContext context, PlayerId playerId, string offeredKind, byte offeredTypeId,
        TilePos tile, int held, SacrificeResult result)
    {
        // 0x004F1780 kicks the creature it made to 106 (temple-states.md §6, ADR-0403).
        if (result.RewardKind == SacrificeRewardKind.Creature && context.World.CreatureById(result.SpawnedThingId) is { } summoned)
        {
            TempleStep.Summon(context, SystemName, summoned);
        }

        string kind = result.SpeechId == TempleSacrificeRules.GoldSpeechId
            ? "sacrifice_gold"
            : result.Matched ? "sacrifice_reward" : "sacrifice_failed";
        context.Emit(SystemName, kind,
            $"player={playerId} offered={offeredKind}:{offeredTypeId} " +
            $"tile={tile.X},{tile.Y} matched={(result.Matched ? "yes" : "no")} " +
            $"speech={result.SpeechId} reward={result.RewardKind}:{result.SpawnedThingId} " +
            $"held={held}");
    }

    // ------------------------------------------------------------------- slap

    /// <summary>State 6 reacts in its enter callback (0x004C0FE0), at command time.
    /// The packet accepts any live object; the callback then requires the issuer to own it.</summary>
    private static void SlapObject(SimulationContext context, SlapObjectCommand command)
    {
        ObjectState? thing = context.World.ObjectById(command.ObjectId.Value);
        if (thing is null || !context.World.HasPlayer(command.PlayerId))
        {
            return;
        }
        LeaveHandState(context, command.PlayerId);
        if (thing.OwnerPlayerId == command.PlayerId)
        {
            ObjectSlapRules.React(context, thing, command.Angle ?? default);
        }
    }

    private static void Slap(SimulationContext context, SlapCreatureCommand command)
    {
        WorldState world = context.World;
        CreatureState? creature = world.CreatureById(command.CreatureId);
        if (creature is null)
        {
            return;
        }

        if (world.HasPlayer(command.PlayerId))
        {
            LeaveHandState(context, command.PlayerId);
        }

        if (!HandRules.CanSlap(context.Database, creature, command.PlayerId))
        {
            context.Emit(SystemName, "slap_refused",
                $"player={command.PlayerId} creature={command.CreatureId}");
            return;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        SlapOutcome outcome = OutcomeOf(world, context.Database, definition, creature, command.PlayerId.Value, out RoomInstance? room);
        if (outcome == SlapOutcome.Dismissed)
        {
            // 0x0048B8BC..0x0048B916: what the countdown's end does (0x004889AB), then return:
            // no slap tick, damage, anger, bonus, events or count.
            ReaperRules.Depart(context, creature);
            context.Emit(SystemName, "slap_dismissed", $"player={command.PlayerId} creature={creature.Id}");
            return;
        }
        // The main path's state move (0x0048BA00): refused, the slap does nothing more (ADR-0401).
        if (outcome == SlapOutcome.Full && !SlapRules.Move(context, creature, room))
        {
            outcome = SlapOutcome.Nothing;
        }

        if (outcome == SlapOutcome.Nothing)
        {
            context.Emit(SystemName, "slap_ignored",
                $"player={command.PlayerId} creature={creature.Id}");
            return;
        }

        int hurt, anger = 0;
        if (outcome == SlapOutcome.DamageOnly)
            // Every slap arm passes the slapping player's TagId (+0x04) as the source (0x0048B9A1, 0x0048BBBC, 0x0048BCFB).
        {
            hurt = CreatureHealthRules.Apply(context.Database, definition, creature, -definition.SlapDamage, command.PlayerId.Value);
            CollapseInTheDamageCall(context, creature, definition);
        }
        else
        {
            // The knock-back's gate reads the last slap before this one stamps it (0x0048BAE2, 0x0048BB6B).
            if (outcome == SlapOutcome.Full && command.Angle is Dk2Angle pushed)
            {
                SlapRules.KnockBack(context, creature, pushed);
            }

            creature.LastSlapTick = context.Tick.Value;
            if (outcome == SlapOutcome.Full)
            {
                // Rewritten, not added to: ten slaps are worth one, which the owner
                // established by trying (docs/research/tile-work.md).
                creature.WorkFasterTicks = EfficiencyRules.SlapBonusTicks;
                anger = creature.JackpotDeadlineTicks != 0
                    ? SlapRules.SlapCasinoWinner(context, creature)
                    : CreatureAngerRules.Slap(world, definition, creature);
                // 0x0048BBA2, outside the knock-back's gate: turned to face the camera, so it slides backwards.
                if (command.Angle is Dk2Angle from)
                {
                    creature.Heading = (from.Value - 0x400) & Steering.Bearing.Mask;
                }
            }
            hurt = CreatureHealthRules.Apply(context.Database, definition, creature, -definition.SlapDamage, command.PlayerId.Value);
            CollapseInTheDamageCall(context, creature, definition);
            if (outcome == SlapOutcome.Full)
            {
                StatusEffectRules.ModifySpeed(context, creature, SlapRules.SpeedPercent, SlapRules.SpeedSeconds);
                SlapRules.RequestEffect(context, SystemName, creature, definition);   // 0x0048BC51, before the count
            }
            // Creature event 5 on the slapped creature, then player event 60 to its owner: the main
            // path after its count (0x0048BCAA, 0x0048BCB2), the short path before it (0x0048BD08,
            // count 0x0048BD77). Both run the trees at once, so a tree sees the count accordingly.
            if (outcome == SlapOutcome.Short)
            {
                FireSlapped(context, creature);
                SlapRules.RequestEffect(context, SystemName, creature, definition);   // 0x0048BD21, after the events
                // The short arm's tail wakes a stunned creature (0x0048BD6F) before the count (0x0048BD77).
                GetUpActionRules.AfterSlap(context, creature);
            }

            if (world.HasPlayer(creature.OwnerPlayerId))
            {
                world.Player(creature.OwnerPlayerId).SlapCount++;
            }

            if (outcome == SlapOutcome.Full)
            {
                FireSlapped(context, creature);
            }
        }

        context.Emit(SystemName, "slapped",
            $"player={command.PlayerId} creature={creature.Id} " +
            $"health={creature.Health} damage={-hurt} anger={creature.Anger.Max} (+{anger}) " +
            $"efficiency={EfficiencyRules.Percent(creature, definition)}%");
    }

    /// <summary><c>Hand_SlapCreature</c>'s two events (ADR-0770); the damage-only and refused arms fire none.</summary>
    private static void FireSlapped(SimulationContext context, CreatureState creature)
    {
        context.FireCreatureEvent(creature, CreatureTriggerEvent.Slapped);
        context.FirePlayerEvent(new PlayerId(creature.OwnerPlayerId), PlayerTriggerEvent.CreatureSlapped);
    }

    /// <summary>The slap's damage call collapses a creature that will, inside the call and ahead of the speed
    /// change, the count and the rest (<c>0x0048BBBC</c> before <c>0x0048BC2B</c>; ADR-0765); one that does not (an
    /// Imp) is removed by the thing pass's walk, which <see cref="CreatureHealthRules.Apply"/> left booked.</summary>
    private static void CollapseInTheDamageCall(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (creature.CollapseDue && CreatureDeathRules.HasDyingState(context.World, context.Database, definition, creature))
        {
            CollapseSystem.Now(context, creature);
        }
    }

    /// <summary>What <c>Hand_SlapCreature</c> (<c>0x0048B8A0</c>) does with a slap.</summary>
    private enum SlapOutcome : byte
    {
        /// <summary>Returns before the slap's tick, damage, anger, bonus and count.</summary>
        Nothing,
        /// <summary>The Torture Chamber arm: damage, then return.</summary>
        DamageOnly,
        /// <summary>States 209 and 255: the slap's tick, damage, events and count, no anger or bonus.</summary>
        Short,
        /// <summary>The main path, after the state move (67, 77 or 120) is taken.</summary>
        Full,
        /// <summary>A Horny: it departs (<see cref="ReaperRules.Depart"/>, state 242) and nothing else
        /// happens (ADR-0776).</summary>
        Dismissed,
    }

    /// <summary>The arms of <c>Hand_SlapCreature</c> (<c>0x0048B8A0</c>, Q278, ADR-0373). States 76,
    /// 101 and 193 return at once; 209 and 255 take the short path. Then the room the creature
    /// holds (<c>+0x3B9</c>, <see cref="CreatureState.HeldPlace"/>), not the one under it, decides:
    /// one the slapper does not own returns; a Torture Chamber (type 12) takes damage only. With no
    /// room, states 67, 120, 132 and 197 return. Only the main path and the short path add to the
    /// owner's <c>NumberOfSlaps</c> (<c>+0xEE6</c>), which condition type 71 reads. A Horny is
    /// tested before all of it (<see cref="SlapOutcome.Dismissed"/>). The main path then makes the
    /// state move (<see cref="SlapRules.Move"/>) and stops if it is refused. After a taken move the
    /// state-83 arm (<c>0x0048BA1A</c>) cannot match: the state is the move's.</summary>
    private static SlapOutcome OutcomeOf(
        WorldState world, GameDatabase database, CreatureDef definition, CreatureState creature, byte slapper, out RoomInstance? room)
    {
        room = null;
        if (((definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny))
        {
            return SlapOutcome.Dismissed;
        }

        if (creature.LandingPending || creature.Dk2StateId is 76 or 101 or 193)
        {
            return SlapOutcome.Nothing;
        }

        if (creature.Dk2StateId is 209 or 255)
        {
            return SlapOutcome.Short;
        }

        room = creature.HeldPlace.IsHeld
            ? RoomIndex.RoomAt(world, database, creature.HeldPlace.TileIndex)
            : null;
        if (room is null)
        {
            return creature.Dk2StateId is 67 or 120 or 132 or 197 ? SlapOutcome.Nothing : SlapOutcome.Full;
        }

        if (room.OwnerPlayerId != slapper)
        {
            return SlapOutcome.Nothing;
        }

        if (room.Definition.TypeId == RoomTypeId.TortureChamber)
        {
            return SlapOutcome.DamageOnly;
        }

        return SlapOutcome.Full;
    }

    // ------------------------------------------------------------------ clocks

    /// <summary>
    /// The two clocks the hand starts: a slap's raised Efficiency running out,
    /// and a creature held too long minding it.
    /// </summary>
    private static void Tend(SimulationContext context)
    {
        WorldState world = context.World;

        foreach (CreatureState creature in world.Creatures)
        {
            if (creature.WorkFasterTicks > 0)
            {
                creature.WorkFasterTicks--;
            }

            if (!HandRules.AngerDueThisTick(creature, context.Tick))
            {
                continue;
            }

            CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
            if (!CreatureAngerRules.CanBeAngered(definition))
            {
                continue;
            }

            CreatureAngerRules.Held(world, definition, creature);
        }
    }
}
