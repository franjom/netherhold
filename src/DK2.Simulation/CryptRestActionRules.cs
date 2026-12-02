// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>Action 80's independent callback (0x00499CA0). Its room caller remains disabled.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/crypt.md")]
public static class CryptRestActionRules
{
    public const byte ArtSlot = 5;
    private const int GoldRandomRange = 10;
    private const int UniqueRogueGoldBonus = 10;
    private const int HeadingRandomRange = 2047;

    /// <summary>Direct uncounted begin (0x00483870, 0x00496700), including replacement and the phase-gated sound.</summary>
    public static void Begin(SimulationContext context, CreatureState creature)
    {
        CreatureStateMachine.EndActionKeepingArt(creature);
        ActionAnimationClock.Begin(creature, context.Database.CreatureById(creature.CreatureTypeId), ArtSlot, context.Rng);
        creature.IdleAction = IdleActionId.CryptRest;
        creature.CryptRestActionTick = context.Tick;
        creature.ActionUntilTick = 0;
        creature.ActionHandlerDone = false;
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, nameof(CryptRestActionRules), creature, (int)IdleActionId.CryptRest);
        }
        context.IdleActionsPolledThisTick.Add(creature);
    }

    internal static void Poll(SimulationContext context, CreatureState creature)
    {
        var species = (Species)creature.CreatureTypeId;
        uint thresholdTicks = species switch
        {
            Species.Warlock or Species.UniqueWarlock or Species.Prince or Species.PrinceTwo or Species.PrinceThree => 4,
            Species.Thief or Species.Rogue or Species.UniqueRogue or Species.King => 8,
            Species.BileDemon or Species.Giant or Species.UniqueBileDemon or Species.ElvenArcher or Species.Guard or Species.RoyalGuard => 12,
            Species.Knight or Species.UniqueSkeleton or Species.Lord => 6,
            Species.Mistress or Species.DarkElf or Species.Goblin or Species.Skeleton or Species.Troll or Species.Salamander
                or Species.Firefly or Species.BlackKnight or Species.RatProducer32 or Species.RatProducer33 or Species.RatProducer35
                or Species.RatProducer36 or Species.RatProducer38 or Species.RatProducer39 or Species.RatProducer43 => 2,
            _ => 0,
        };
        if (thresholdTicks == 0 || !EffectIsDue(context.Tick, creature.CryptRestActionTick, thresholdTicks))
        {
            return;
        }
        creature.CryptRestActionTick = context.Tick;
        switch (species)
        {
            case Species.Warlock:
            case Species.UniqueWarlock:
                HealOwner(context, creature, species == Species.Warlock ? 5 : 8);
                break;
            case Species.Thief:
            case Species.Rogue:
            case Species.UniqueRogue:
                DepositGold(context, creature, species == Species.UniqueRogue);
                break;
            case Species.BileDemon:
            case Species.Giant:
            case Species.UniqueBileDemon:
                bool unique = species == Species.UniqueBileDemon;
                FpPosition3 point = EffectPoint(creature);
                ushort durationTicks = unchecked((ushort)((unique ? 5 : 3) * CombatPitRules.NativeTicksPerGameSecond(context.Database)));
                TremorRules.StartAt(context, point.X, point.Y, durationTicks, new Fp32(unique ? 3 * Fp32.One : Fp32.One));
                break;
            case Species.ElvenArcher:
            case Species.Guard:
            case Species.RoyalGuard:
                CreateAnimal(context, creature, new ObjectTypeId(HatcheryRules.ChickenObjectId));
                break;
            case Species.Knight:
            case Species.UniqueSkeleton:
            case Species.King:
            case Species.Prince:
            case Species.PrinceTwo:
            case Species.PrinceThree:
            case Species.Lord:
                int divisor = species is Species.Knight or Species.UniqueSkeleton ? 5 : species == Species.King ? 2 : 4;
                CalmOwner(context, creature, divisor);
                break;
            default:
                CreateAnimal(context, creature, new ObjectTypeId(RatRules.RatObjectId));
                break;
        }
    }

    /// <summary>Unsigned absolute deadlines wrap in DK2. DK2-058 deliberately permits an early effect near turn 2^32.</summary>
    private static bool EffectIsDue(GameTick now, GameTick stamp, uint thresholdTicks)
    {
        return unchecked((uint)now.Value) > unchecked((uint)stamp.Value + thresholdTicks);
    }

    private static FpPosition3 EffectPoint(CreatureState creature)
    {
        return CostNumberRules.TileCentre(new TilePos(creature.Tile.X - 1, creature.Tile.Y), 0);
    }

    private static void HealOwner(SimulationContext context, CreatureState actor, int health)
    {
        foreach (CreatureState target in context.World.OwnedCreatures(actor.OwnerPlayerId))
        {
            CreatureHealthRules.Apply(context.Database, context.Database.CreatureById(target.CreatureTypeId), target,
                health, actor.OwnerPlayerId);
        }
    }

    private static void CalmOwner(SimulationContext context, CreatureState actor, int divisor)
    {
        int amount = (short)context.Database[VariableTypeId.ModifyCreatureAngerWhilePrayingPerSecond] / divisor;
        foreach (CreatureState target in context.World.OwnedCreatures(actor.OwnerPlayerId))
        {
            CreatureDef definition = context.Database.CreatureById(target.CreatureTypeId);
            for (int bucket = 0; bucket < CreatureAngerRules.PrayingComplaints.Count; bucket++)
            {
                CreatureAngerRules.Apply(context.World, definition, target, (AngerBucket)bucket, amount,
                    CreatureAngerRules.PrayingComplaints[bucket]);
            }
        }
    }

    private static void DepositGold(SimulationContext context, CreatureState actor, bool unique)
    {
        int amount = context.Rng.NextInt(GoldRandomRange) + (unique ? UniqueRogueGoldBonus : 0);
        (ushort x, ushort y) = ManaRemovalLifecycle.HeartTile(context.World, context.Database, actor.OwnerPlayerId);
        GoldStore.DepositRoomTransaction(context, actor.OwnerPlayerId, new TilePos(x, y), amount);
        CostNumberRules.Show(context, nameof(CryptRestActionRules), actor.OwnerPlayerId, EffectPoint(actor), amount);
    }

    private static void CreateAnimal(SimulationContext context, CreatureState actor, ObjectTypeId kind)
    {
        var tile = new TilePos(actor.Tile.X - 1, actor.Tile.Y);
        if ((uint)tile.X >= context.World.Width || (uint)tile.Y >= context.World.Height
            || context.Database.ObjectById(kind.Value) is null)
        {
            return;
        }
        ObjectState made = context.World.SpawnObject(context.Database, kind.Value, actor.OwnerPlayerId,
            tile.Y * context.World.Width + tile.X);
        made.PosZ = 0;
        made.Heading = context.Rng.NextInt(HeadingRandomRange);
        if (kind.Value == HatcheryRules.ChickenObjectId)
        {
            ObjectMovementRules.SetProcess(made, new ObjectProcessId((byte)ChickenProcess.Loose));
        }
    }

    private enum Species : byte
    {
        Prince = 2, BileDemon = 3, Mistress = 4, Warlock = 5, DarkElf = 6, Goblin = 7,
        Skeleton = 9, Troll = 10, Salamander = 11, Firefly = 12, Knight = 13, Giant = 15,
        ElvenArcher = 17, Thief = 18, King = 21, BlackKnight = 22, Rogue = 24, Guard = 25,
        PrinceTwo = 26, Lord = 29, RoyalGuard = 30, PrinceThree = 31, RatProducer32 = 32,
        RatProducer33 = 33, UniqueWarlock = 34, RatProducer35 = 35, RatProducer36 = 36,
        UniqueSkeleton = 37, RatProducer38 = 38, RatProducer39 = 39, UniqueRogue = 40,
        UniqueBileDemon = 41, RatProducer43 = 43,
    }
}
