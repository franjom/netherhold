// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation;

/// <summary>What a defeat does — DK2's general consequence arm <c>0x004DAA10</c> (win-and-defeat.md
/// §7), run by the verdict tail every turn a killer is stamped. On the death turn the heart's gold
/// becomes neutral floor piles where it lay, every room but the heart, the hero gates and the hero
/// bridge goes to the neutral player, and claimed ground with no room falls to its destroyed terrain.
/// Retained rooms lose auto objects and stored memberships after the transfers.
/// From the fifth turn on, each turn, a non-worker of the loser is sent leaving and a worker is
/// killed. Not built: the "Dungeon Heart Obstacle" object DK2 adds to each kept room (role unread),
/// the prisoner arm (a virtual call, unread), and the local player's own collapse sequence
/// <c>0x004DAE40</c>, which spawns Destructors instead (research only, §7).</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/win-and-defeat.md")]
public static class DefeatRules
{
    private const string SystemName = "defeat";

    /// <summary><c>died + 4 &lt; now</c>: the creatures go from the fifth turn after the death.</summary>
    public const int CreatureDelayTurns = 5;

    /// <summary>The rooms a fallen keeper keeps: the heart — its ruin, ADR-0162 — and room ids 18 to
    /// 23, the hero gates and the hero stone bridge. Everything else, portals included, goes neutral.</summary>
    public static bool IsKept(RoomDef room)
    {
        return room.RoomId == (byte)RoomTypeId.DungeonHeart
        || (room.RoomId >= (byte)RoomTypeId.HeroGateFinal && room.RoomId <= (byte)RoomTypeId.HeroGate3By1);
    }

    /// <summary>Whether the fallen keeper's consequences run this tick for a heart that died on
    /// <paramref name="died"/>: the death turn itself, and every turn from the fifth after it.</summary>
    public static bool IsDeathTurn(GameTick now, GameTick died)
    {
        return now.Value == died.Value;
    }

    public static bool CreaturesGo(GameTick now, GameTick died)
    {
        return now.Value > died.Value + CreatureDelayTurns - 1;
    }

    /// <summary>The death turn's arm, guarded as DK2 guards it: only while the heart tile still
    /// carries a heart room. Gold first (<c>0x004F38C0</c>: one neutral pile per pile, the keeper
    /// debited), then the rooms to neutral (<c>0x004E5650</c>), then every owned tile without a room
    /// to its destroyed terrain owned by neutral (<c>0x0044FC40</c>; an unownable result carries no
    /// owner, ADR-0045). Reinforced walls therefore fall to rock and claimed paths to dirt.</summary>
    public static void OnDeathTurn(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        if (ImpSupplyRules.HeartTileOf(world, database, playerId) < 0)
        {
            return;
        }

        byte heartTerrain = ManaRules.DungeonHeartTerrainId(database)!.Value;

        int gold = 0, piles = 0;
        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            if (tile.OwnerPlayerId != playerId || tile.TerrainId != heartTerrain || tile.GoldHeld <= 0)
            {
                continue;
            }

            int amount = tile.GoldHeld;
            tile.GoldHeld = 0;
            FloorGold.Drop(world, database, i, amount, PlayerIds.Neutral);
            GoldStore.FreeEmptiedPile(world, ref tile);
            gold += amount;
            piles++;
        }

        int rooms = 0;
        foreach (RoomInstance room in RoomLists.Of(world, database, playerId))
        {
            if (room.OwnerPlayerId != playerId || IsKept(room.Definition))
            {
                continue;
            }

            RoomHealthRules.PostTransfer(world, room, playerId, PlayerIds.Neutral);
            LevelStatisticsRules.CreditRoomTakeover(world, room.Definition, room.TileCount, PlayerIds.Neutral);
            RoomLists.Set(world, room.TileIndices, RoomLists.Next(world));
            foreach (int index in room.TileIndices)
            {
                ref TileState tile = ref world.TileAtIndex(index);
                ManaRules.SetOwner(world, database, ref tile, PlayerIds.Neutral);
                tile.KeptManaGain = 0;
                if (PortalRules.IsPortalTerrain(database, tile.TerrainId))
                {
                    PortalRules.OnOwnerChanged(ref tile);
                }
            }
            RoomHealthRules.ReownAutoPlacedObjects(world, room, PlayerIds.Neutral);   // its auto-placed objects (ADR-0672)
            SlabChain.Kick(world, room);   // Room_TransferOwnership's slot +0x0D (ADR-0406)
            JailBreakRules.OnOwnerChanged(context, "Defeat", room, PlayerIds.Neutral);   // a Prison's (0x004E2C30)
            if (room.Definition.TypeId == RoomTypeId.CombatPit)
            {
                Systems.CombatPitSystem.ReleaseAttached(context, place => place.In(room));   // 0x004D8000
            }

            if (room.Definition.TypeId == RoomTypeId.Library
                && RoomIndex.RoomAt(world, database, room.TileIndices[0]) is { } library)
            {
                ResearchTreeRules.ChangeHands(context.Hooks, library, playerId);   // 0x004E1830
            }

            ChickenMovementRules.ChangeHands(world, database, room);   // a Hatchery's
            GoldStore.Recapture(world, database, room, context.Rng, context);   // a Treasury's (ADR-0668)
            rooms++;
        }

        int fallen = 0;
        for (int i = 0; i < world.TileCount; i++)
        {
            ref TileState tile = ref world.TileAtIndex(i);
            if (tile.OwnerPlayerId != playerId)
            {
                continue;
            }

            TerrainDef terrain = database.TerrainById(tile.TerrainId);
            if (terrain.IsRoom)
            {
                continue;
            }

            TerrainDef next = database.TerrainById(terrain.DestroyedTypeTerrainId);
            ManaRules.SetTerrain(world, database, ref tile, terrain.DestroyedTypeTerrainId);
            tile.Health = next.StartingHealth;
            tile.BurnStage = 0;
            if (!next.IsTaggable)
            {
                tile.TaggedBy = PlayerMask.None;
            }

            ManaRules.SetOwner(world, database, ref tile, PlayerIds.Neutral);
            tile.KeptManaGain = 0;
            SlabChain.KickNeighbours(world, database, i);   // Tile_SetTerrain's 0x004E44E0 (ADR-0406)
            TileOwnerMessages.Post(world, database, i, playerId);
            fallen++;
        }

        HeartSoundRules.RequestCollapse(context, SystemName, playerId);   // 0x004DAC38, after the walks
        foreach (RoomInstance room in RoomLists.Of(world, database, playerId))
        {
            for (int i = world.Objects.Count - 1; i >= 0; i--)
            {
                ObjectState thing = world.Objects[i];
                if (thing.AutoPlaced && room.Contains(thing.TileIndex))
                {
                    world.RemoveObject(thing.Id);
                }
            }
            RoomStoredObjects.UnlinkAll(world, room);
        }
        context.Emit(SystemName, "dungeon_fell",
            $"player={playerId} gold_scattered={gold} piles={piles} rooms_to_neutral={rooms} tiles_fallen={fallen}");
    }

    /// <summary>Whether last turn's sweep zeroed this creature's health: below 1 with no collapse behind it, which the
    /// removal walk frees at once (<c>0x004B7891</c>), even if its own update let go of the device meanwhile.</summary>
    internal static bool EndedByTheFall(WorldState world, CreatureState creature, GameTick now)
    {
        return creature.Health <= 0 && !creature.CollapseDue && !CreatureDeathRules.IsDying(creature)
            && !CreatureDeathRules.IsCorpse(creature)
            && world.HasPlayer(creature.OwnerPlayerId)
            && (!PrisonRules.HasKeeperBinding(creature) || creature.PrisonOwnerPlayerId == creature.OwnerPlayerId)
            && world.Player(creature.OwnerPlayerId).HeartHealth == 0
            && CreaturesGo(new GameTick(now.Value - 1), world.Player(creature.OwnerPlayerId).HeartDiedTick);
    }

    /// <summary>The creature arm, each turn from the fifth: one lying unconscious dies, held or in a
    /// prison it is left alone; a worker is killed outright with the killer as source; anyone else not
    /// already leaving drops its fight, job and bed and sets off for the nearest entrance of
    /// anyone (<see cref="LeavingRules"/>), the loser's own having gone neutral on the death turn.</summary>
    public static void ScatterCreatures(SimulationContext context, PlayerId playerId)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;

        for (int i = world.Creatures.Count - 1; i >= 0; i--)
        {
            CreatureState state = world.Creatures[i];
            if (state.OwnerPlayerId != playerId)
            {
                continue;
            }

            // One lying unconscious has its health, the count of its last turns, zeroed wherever it lies, a prison too
            // (0x004DACFE-0x004DAD06, 0x004B2AD0), and dies in its next update.
            if (CreatureDeathRules.IsDying(state) && !CreatureDeathRules.IsCorpse(state))
            {
                CreatureDeathRules.StartWindowAt(database, state, 0);
                continue;
            }

            if (CreatureDeathRules.IsDown(state) || HandRules.IsHeld(state))
            {
                continue;
            }

            // Bound to another keeper it is spared. Bound to the fallen one, on his device or in his pit, its health
            // is zeroed with no fall (0x004DAD09-0x004DAD2F), and the next removal walk frees it.
            if (PrisonRules.HasKeeperBinding(state))
            {
                if (state.PrisonOwnerPlayerId == playerId.Value)
                {
                    state.Health = 0;
                    context.Emit(SystemName, "bound_creature_ended", $"creature={state.Id} player={playerId}");
                }

                continue;
            }

            CreatureDef creature = database.CreatureById(state.CreatureTypeId);

            if (((creature.Flags & CreatureFlags.IsWorker) == CreatureFlags.IsWorker))
            {
                // 0x004DB67A passes the defeated player's KilledByPlayerId (+0x132) as the source.
                CreatureHealthRules.Apply(database, creature, state, -state.Health, world.Player(playerId).KilledByPlayerId);
                context.Emit(SystemName, "worker_killed", $"creature={state.Id} type={creature.Name} player={playerId}");
                continue;
            }

            // One already on its way out, or wandering with nowhere to go, is let be, as is one still joining
            // (0x004DAD6A-0x004DADC2, 0x004DAE01); the walk itself is 194's (LeavingRules.Turn).
            if (state.LeavingDungeon
                ? state.Dk2StateId is (>= LeavingRules.ChoosingState and <= LeavingRules.SackedState) or Systems.StateShadow.TravelToPoint
                    or Systems.StateShadow.TravelToRoom or ImpStates.Wandering
                    || (state.Dk2StateId == PortalRules.JoiningState && FightRules.ActionIsRunning(state, creature, context.Tick))   // 0x004DADA1
                : state.Dk2StateId == PortalRules.JoiningState)
            {
                continue;
            }

            // Only one already marked, stopped on its way, has its action ended first (0x004DADC6; not at 0x004DAE0D).
            if (state.LeavingDungeon)
            {
                CreatureStateMachine.EndAction(state);
            }

            CombatRules.Disengage(context.Hooks, state);
            if (LeavingRules.Start(context, state, SystemName))
            {
                state.ClearJob();
            }
        }
    }
}
