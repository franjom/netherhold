// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

public enum SacrificeRewardKind : byte
{
    None = 0,
    Creature = 1,
    Object = 2,
    Unsupported = 255,
}

public readonly record struct SacrificeResult(
    bool Matched, byte SpeechId, SacrificeRewardKind RewardKind, int SpawnedThingId);

/// <summary>Temple offering intake, ordered recipe matching, and shipped rewards.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/sacrifice.md")]
public static class TempleSacrificeRules
{
    /// <summary>Action 135 (0x005133A0): any room accepts the packet, without payment or ownership checks.</summary>
    public static void OfferSpell(SimulationContext context, Commands.OfferSpellToTempleCommand command)
    {
        TilePos tile = command.Position.Tile;
        WorldState world = context.World;
        if (!world.Contains(tile))
        {
            return;
        }
        int index = world.TileIndex(tile);
        RoomInstance? room = RoomIndex.RoomAt(world, context.Database, index);
        if (room is null)
        {
            return;
        }
        SacrificeResult result = OfferKeeperSpell(world, context.Database, room, command.SpellId, index);
        if (result.RewardKind == SacrificeRewardKind.Creature && world.CreatureById(result.SpawnedThingId) is { } summoned)
        {
            TempleStep.Summon(context, "TempleSacrifice", summoned);
        }
        if (result.SpeechId != 0)
        {
            world.Messages.Post(world, room.OwnerPlayerId, PlayerMessageKind.TempleOffering, result.SpeechId, 0);
        }
    }

    /// <summary>The mode-8 Temple shortcut checks bounds and pool geometry, without ownership.</summary>
    public static bool IsOfferingPoint(WorldState world, GameDatabase database, TilePos tile)
    {
        if (!world.Contains(tile))
        {
            return false;
        }
        int index = world.TileIndex(tile);
        RoomInstance? room = RoomIndex.RoomAt(world, database, index);
        return room is not null && TempleStep.InThePool(world, room, index);
    }
    public const byte CreatureIngredient = 1;
    public const byte ObjectIngredient = 2;
    public const byte KeeperSpellIngredient = 3;
    public const byte FailedSpeechId = 1;
    public const byte GoldSpeechId = 7;

    public static bool IsTemple(RoomInstance? room, PlayerId playerId)
    {
        return room is not null
        && room.Definition.TypeId == RoomTypeId.Temple
        && room.OwnerPlayerId == playerId;
    }

    /// <summary>Removes histories whose lowest tile is no longer the lowest tile
    /// of a room owned by the same player. The identity policy is ADR-0149.</summary>
    public static void Reconcile(WorldState world, GameDatabase database)
    {
        var current = new HashSet<(int Anchor, byte Owner)>();
        foreach (RoomInstance room in RoomIndex.Build(world, database))
        {
            current.Add((room.TileIndices[0], room.OwnerPlayerId));
        }

        world.RawTempleSacrifices.RemoveAll(
            state => !current.Contains((state.AnchorTileIndex, state.OwnerPlayerId)));
    }

    public static SacrificeResult OfferCreature(
        WorldState world, GameDatabase database, RoomInstance temple,
        CreatureState creature, int offeringTileIndex)
    {
        var ingredient = new SacrificeIngredient(
            CreatureIngredient, creature.CreatureTypeId, CreatureLevelRules.Clamp(creature.Level));
        SacrificeResult result = Offer(world, database, temple, ingredient, offeringTileIndex);
        // The death bookkeeping's two freed-creature cleanups, in native order (0x00488150-0x0048818B):
        // the originating Portal's tally, then the bed, before the creature leaves the world.
        PortalRules.ArrivalDied(world, creature);
        LairRules.ReleaseBed(world, database, creature);
        world.RemoveCreature(creature.Id);
        return result;
    }

    public static SacrificeResult OfferObject(
        WorldState world, GameDatabase database, RoomInstance temple,
        ObjectState thing, int offeringTileIndex)
    {
        // Not null-forgiving: a level may name an object the OBJECTS table does not
        // have, which ImpTaskSystem already handles rather than crashing on.
        if (database.ObjectById(thing.ObjectTypeId)?.IsGold == true)
        {
            world.RemoveObject(thing.Id);
            return new SacrificeResult(false, GoldSpeechId, SacrificeRewardKind.None, -1);
        }

        SacrificeResult result = Offer(
            world, database, temple,
            new SacrificeIngredient(ObjectIngredient, thing.ObjectTypeId, 0),
            offeringTileIndex);
        world.RemoveObject(thing.Id);
        return result;
    }

    /// <summary>Action 0x87 recipe intake; records and resolves the offering without payment.</summary>
    public static SacrificeResult OfferKeeperSpell(
        WorldState world, GameDatabase database, RoomInstance temple,
        byte keeperSpellId, int offeringTileIndex)
    {
        return Offer(world, database, temple,
            new SacrificeIngredient(KeeperSpellIngredient, keeperSpellId, 0),
            offeringTileIndex);
    }

    private static SacrificeResult Offer(
        WorldState world, GameDatabase database, RoomInstance temple,
        SacrificeIngredient ingredient, int offeringTileIndex)
    {
        TempleSacrificeState history = world.TempleSacrificeAt(
            temple.TileIndices[0], temple.OwnerPlayerId);
        history.Append(ingredient);

        SacrificeEntry? match = null;
        int ingredientCount = 0;
        Span<(byte Type, byte Id)> ingredients = stackalloc (byte, byte)[3];
        foreach (SacrificeEntry recipe in database.Variables.Sacrifices)
        {
            int count = PackIngredients(recipe, ingredients);
            if (count > history.Count || !Matches(history, ingredients[..count]))
            {
                continue;
            }

            match = recipe;
            ingredientCount = count;
            break;
        }

        if (match is null)
        {
            return new SacrificeResult(false, FailedSpeechId, SacrificeRewardKind.None, -1);
        }

        Span<SacrificeIngredient> matched = stackalloc SacrificeIngredient[ingredientCount];
        for (int i = 0; i < ingredientCount; i++)
        {
            matched[ingredientCount - 1 - i] = history.Newest(i);
        }

        // DK2 empties the room's ring before dispatching its reward.
        history.Clear();

        byte rewardId = unchecked((byte)match.RewardValue);
        var at = new TilePos(offeringTileIndex % world.Width, offeringTileIndex / world.Width);
        switch (match.RewardType)
        {
            case 1:
            {
                CreatureState? reward = world.TrySpawnCreature(
                    database, rewardId, temple.OwnerPlayerId, at);
                if (reward is null)
                    {
                        return new SacrificeResult(true, 0, SacrificeRewardKind.None, -1);
                    }

                    int levelTotal = 0;
                int creatureCount = 0;
                foreach (SacrificeIngredient offered in matched)
                {
                    if (offered.Type != CreatureIngredient)
                        {
                            continue;
                        }

                        levelTotal += offered.CreatureLevel;
                    creatureCount++;
                }

                reward.Level = creatureCount == 0
                    ? CreatureLevelRules.FirstLevel
                    : CreatureLevelRules.Clamp(levelTotal / creatureCount);
                reward.Health = CreatureLevelRules.MaxHealth(
                    database, database.CreatureById(rewardId), reward.Level);
                return new SacrificeResult(
                    true, match.SpeechId, SacrificeRewardKind.Creature, reward.Id);
            }
            case 2:
            {
                ObjectState reward = world.SpawnObject(
                    database, rewardId, PlayerIds.Neutral, offeringTileIndex);
                return new SacrificeResult(
                    true, match.SpeechId, SacrificeRewardKind.Object, reward.Id);
            }
            default:
                return new SacrificeResult(
                    true, match.SpeechId, SacrificeRewardKind.Unsupported, -1);
        }
    }

    private static bool Matches(TempleSacrificeState history, ReadOnlySpan<(byte Type, byte Id)> ingredients)
    {
        for (int newestOffset = 0; newestOffset < ingredients.Length; newestOffset++)
        {
            (byte type, byte id) = ingredients[ingredients.Length - 1 - newestOffset];
            SacrificeIngredient offered = history.Newest(newestOffset);
            if (offered.Type != type || offered.Id != id)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The recipe's ingredients as the level loader packs them (<c>0x0051DB30</c>): the slots with a
    /// type, in order and without gaps, counted at recipe <c>+0x12</c>. One with none is kept and matches every
    /// offering that reaches it (<c>0x004F1694</c>); no shipped recipe has an empty slot before a filled one.</summary>
    private static int PackIngredients(SacrificeEntry recipe, Span<(byte Type, byte Id)> packed)
    {
        int count = 0;
        if (recipe.Type1 != 0)
        {
            packed[count++] = (recipe.Type1, recipe.Id1);
        }

        if (recipe.Type2 != 0)
        {
            packed[count++] = (recipe.Type2, recipe.Id2);
        }

        if (recipe.Type3 != 0)
        {
            packed[count++] = (recipe.Type3, recipe.Id3);
        }

        return count;
    }
}
