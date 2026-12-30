// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;

namespace DK2.Simulation;

public enum KeeperSpellRefusal
{
    None, UnsupportedSpell, UnsupportedFlags, MissingDefinition, MissingPlayer,
    NoSpellEntry, Cooldown, Mana, MissingCreature, UnsupportedLocationSelector,
    Location, UnsupportedTargetSelector, Target, MissingShot, UnsupportedShotProcess, TargetAtMaxHealth, ExistingReaper,
    OneShotReaperUsed, MissingLevelDefinition, MissingObject
}

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-thunderbolt.md")]
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-create-gold.md")]
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-tremor.md")]
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-turncoat.md")]
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/keeper-spell-sight.md")]
public static partial class KeeperSpellRules
{
    public const byte Thunderbolt = 6;

    /// <summary>Shot 0x15, the one 0x004BC160 lifts by 0x2000 at the cast.</summary>
    private const byte ThunderboltShot = 0x15;

    public const byte CreateGold = 13;

    /// <summary>Sight of Evil (1): cast at a place through location 5 and target 4. Its shot's only
    /// effect is the local player's presentation region (keeper-spell-sight.md §2); the cast pays,
    /// stamps its clocks and creates the authored shot that registers the region.</summary>
    public const byte SightOfEvil = 1;

    /// <summary>Heal (10): shot 4, the Modify Health process, at a creature target selector 1 admits
    /// on a tile location selector 4 admits (keeper-spell-casting.md §4).</summary>
    public const byte Heal = 10;

    /// <summary>Inferno (9): shot 15, process 30, cast at a place location selector 1 admits, target
    /// selector 5 admitting anything (keeper-spell-inferno-chicken.md §2, §4).</summary>
    public const byte Inferno = 9;

    /// <summary>Chicken (11): shot 10, process 15, at a live non-neutral creature (target selector 3)
    /// on a tile location selector 1 admits (keeper-spell-inferno-chicken.md §2, §3).</summary>
    public const byte Chicken = 11;

    // Zero is the original helper's result even when creation and payment succeeded.
    // The separate refusal describes our command outcome, never the original return.
    public static int CastOnCreature(SimulationContext context, CastSpellOnCreatureCommand cast,
        out KeeperSpellRefusal refusal)
    {
        refusal = CanCast(context, cast);
        if (refusal != KeeperSpellRefusal.None)
        {
            return 0;
        }

        WorldState world = context.World;
        KeeperSpellDef spell = context.Database.KeeperSpellById(cast.SpellId)!;
        CreatureState target = world.CreatureById(cast.CreatureId)!;
        ref PlayerState player = ref world.Player(cast.PlayerId);
        int row = FindSpellEntry(player, cast.SpellId);
        AvailabilityState availability = player.Availabilities[row];
        (byte ShotTypeId, int Data1, int Data2) effect = spell.Shot(availability.Upgraded);
        ShotState shot = ShotRules.Spawn(world, context.Database.Shots[effect.ShotTypeId], cast.PlayerId,
            target.PosX, target.PosY, effect.Data1, effect.Data2, 0,
            FightTargetKind.Creature, target.Id, target.OwnerPlayerId, -1, target.PosX, target.PosY);
        // 0x004BC1CF: a thing-targeting selector forces the shot's first collision onto the target.
        shot.ForcedCollision = TargetsAThing(spell.TargetSelector);
        // 0x004BC160 keys the lift on the shot type, not the spell.
        ShotRules.RequestTrail(context, shot, default,
            new Fp32(Fp32.One + target.PosZ + (effect.ShotTypeId == ThunderboltShot ? 0x2000 : 0)));
        // 0x004BC26F, after payment and both clocks: always in the spell's category, at the target's own position (+0x1A, not the lifted point).
        RequestCastSound(context, spell, cast.PlayerId, new FpPosition3(new Fp32(target.PosX), new Fp32(target.PosY), new Fp32(target.PosZ)));
        player.Mana -= spell.ManaCost;
        player.OneShotManaSpent += spell.ManaCost;
        player.Availabilities[row] = StampCast(availability, context.Tick);
        return 0;
    }

    /// <summary>Action 54 through <c>0x004BBD30</c>: permission, the shot at the place, the
    /// payment and both clocks, for the supported place spells. The shot is not launched, so an
    /// Inferno stands where it is made. Returns the original helper's success flag.</summary>
    public static int CastAtPlace(SimulationContext context, CastSpellAtPlaceCommand cast, out KeeperSpellRefusal refusal)
    {
        refusal = CanCastAtPlace(context, cast);
        if (refusal != KeeperSpellRefusal.None)
        {
            return 0;
        }

        WorldState world = context.World;
        KeeperSpellDef spell = context.Database.KeeperSpellById(cast.SpellId)!;
        ref PlayerState player = ref world.Player(cast.PlayerId);
        int row = FindSpellEntry(player, cast.SpellId);
        AvailabilityState availability = player.Availabilities[row];
        (byte ShotTypeId, int Data1, int Data2) effect = spell.Shot(availability.Upgraded);
        ShotState shot = ShotRules.Spawn(world, context.Database.Shots[effect.ShotTypeId], cast.PlayerId,
            cast.X, cast.Y, effect.Data1, effect.Data2, 0, FightTargetKind.None, -1, cast.PlayerId, -1, cast.X, cast.Y);
        ShotRules.RequestTrail(context, shot, default, new Fp32(Fp32.One));
        RequestPlaceCastSound(context, spell, context.Database.Shots[effect.ShotTypeId], cast.PlayerId,
            new FpPosition3(new Fp32(cast.X), new Fp32(cast.Y), shot.ViewHeight));
        player.Mana -= spell.ManaCost;
        player.OneShotManaSpent += spell.ManaCost;
        player.Availabilities[row] = StampCast(availability, context.Tick);
        if (cast.SpellId == ReaperRules.OneShotSpellId)
        {
            player.OneShotReaperUsed = true;
        }

        return 1;
    }

    /// <summary>The place cast's <c>0xEF</c> (<c>0x004BBEBD</c>) in the spell's own category (definition <c>+0x6D</c>,
    /// <see cref="KeeperSpellDef.SoundCategory"/>), with handle 0, at <paramref name="at"/>: asked only when the shot's own category is empty,
    /// as its construction asks <c>0xEF</c> in its own otherwise (docs/research/sound-effects-combat.md section 1). The commands carry no
    /// height, so a caller passes the shot's view height for the position's.</summary>
    internal static void RequestPlaceCastSound(SimulationContext context, KeeperSpellDef spell, ShotDef shot, PlayerId caster, FpPosition3 at)
    {
        if (shot.SoundCategory.Length == 0)
        {
            RequestCastSound(context, spell, caster, at);
        }
    }

    /// <summary>The cast's <c>0xEF</c> in the spell's own category (definition <c>+0x6D</c>, <see cref="KeeperSpellDef.SoundCategory"/>),
    /// with handle 0, at <paramref name="at"/> (docs/research/sound-effects-combat.md section 1).</summary>
    private static void RequestCastSound(SimulationContext context, KeeperSpellDef spell, PlayerId caster, FpPosition3 at)
    {
        if (ReferenceEquals(context.Events, NullEventSink.Instance) || spell.SoundCategory.Length == 0)
        {
            return;
        }

        ThingSoundRules.Request(context, "keeper_spells", new SoundSourceId(SoundSourceKind.Player, caster.Value),
            spell.SoundCategory, ThingSoundEvent.SpellCast, at, voiced: false);
    }

    /// <summary>The position permission helper <c>0x004BB8A0</c> for the spells read: cost,
    /// cooldown, then the location and target validators the record selects.</summary>
    public static KeeperSpellRefusal CanCastAtPlace(SimulationContext context, CastSpellAtPlaceCommand cast)
    {
        return CanCastAtPlace(context.World, context.Database, context.Navigation, context.Navigation, context.Tick, cast);
    }

    /// <summary><see cref="CanCastAtPlace(SimulationContext, CastSpellAtPlaceCommand)"/> for a reader
    /// between turns, such as the placement cursor: the same verdict for a cast executed at
    /// <paramref name="tick"/>, against <paramref name="navigation"/> as last refreshed. It never
    /// refreshes the grid, because the mesh behind it is hashed state.</summary>
    public static KeeperSpellRefusal CanCastAtPlace(WorldState world, GameDatabase database, INavByteGrid navigation,
        GameTick tick, CastSpellAtPlaceCommand cast)
    {
        return CanCastAtPlace(world, database, navigation, null, tick, cast);
    }

    // The context path refreshes the grid at the same point as before the split, so a refusal
    // ahead of it still leaves the mesh untouched.
    private static KeeperSpellRefusal CanCastAtPlace(WorldState world, GameDatabase database, INavByteGrid navigation,
        Navigation.WorldSteering? refresh, GameTick tick, CastSpellAtPlaceCommand cast)
    {
        if (!ExecutesAtPlace(cast.SpellId))
        {
            return KeeperSpellRefusal.UnsupportedSpell;
        }

        if (cast.Flags != 0)
        {
            return KeeperSpellRefusal.UnsupportedFlags;
        }

        KeeperSpellDef? spell = database.KeeperSpellById(cast.SpellId);
        if (spell is null)
        {
            return KeeperSpellRefusal.MissingDefinition;
        }

        if (!world.HasPlayer(cast.PlayerId))
        {
            return KeeperSpellRefusal.MissingPlayer;
        }

        ref PlayerState player = ref world.Player(cast.PlayerId);
        int row = FindSpellEntry(player, cast.SpellId);
        if (row < 0)
        {
            return KeeperSpellRefusal.NoSpellEntry;
        }

        AvailabilityState availability = player.Availabilities[row];
        int manaCost = ManaCost(world, database, cast.PlayerId, spell);
        if (manaCost != 0 && manaCost > player.Mana)
        {
            return KeeperSpellRefusal.Mana;
        }

        if (CooldownRemaining(availability, spell, tick) != 0)
        {
            return KeeperSpellRefusal.Cooldown;
        }

        if (cast.SpellId == ReaperRules.SpellId && ReaperRules.OwnedReaper(world, database, player) is not null)
        {
            return KeeperSpellRefusal.ExistingReaper;
        }

        if (cast.SpellId == ReaperRules.OneShotSpellId && player.OneShotReaperUsed)
        {
            return KeeperSpellRefusal.OneShotReaperUsed;
        }

        var at = new TilePos(cast.X >> 12, cast.Y >> 12);
        refresh?.Refresh();
        switch (spell.LocationSelector)
        {
            case 1: if (!LocationOne(world, database, navigation, cast.PlayerId, at, default)) { return KeeperSpellRefusal.Location; } break;
            case 4: if (!LocationFour(world, navigation, at)) { return KeeperSpellRefusal.Location; } break;
            case 5: break;
            default: return KeeperSpellRefusal.UnsupportedLocationSelector;
        }
        if (spell.TargetSelector is not (4 or 5))
        {
            return KeeperSpellRefusal.UnsupportedTargetSelector;
        }

        if (!PlaceTargetAllowed(world, database, cast.PlayerId, spell, at, default))
        {
            return KeeperSpellRefusal.Target;
        }

        (byte ShotTypeId, int Data1, int Data2) effect = spell.Shot(availability.Upgraded);
        if (!database.Shots.TryGetValue(effect.ShotTypeId, out ShotDef? shot))
        {
            return KeeperSpellRefusal.MissingShot;
        }

        if (cast.SpellId == SightOfEvil)
        {
            return KeeperSpellRefusal.None;
        }

        if (shot.ProcessType is not (ShotRules.CreateObjectProcess or ShotRules.InfernoProcess or ShotRules.TremorProcess or ReaperRules.ProcessType))
        {
            return KeeperSpellRefusal.UnsupportedShotProcess;
        }

        if (shot.ProcessType == ReaperRules.ProcessType && effect.Data1 != 0 && database.Level?.OneShotReaperLevel is null)
        {
            return KeeperSpellRefusal.MissingLevelDefinition;
        }

        return KeeperSpellRefusal.None;
    }

    /// <summary>Whether a target selector casts at a thing (<c>0x005177B0</c>: entries 1, 2, 3 and 6
    /// of the runtime table at <c>0x006FCE40</c>) rather than at a place (4 and 5).</summary>
    public static bool TargetsAThing(byte targetSelector)
    {
        return targetSelector is 1 or 2 or 3 or 6;
    }

    /// <summary>The spells whose casts this simulation executes: Sight of Evil, Call to Arms, Inferno, Create Gold, Tremor and both Reaper spells at a place,
    /// Thunderbolt, Heal, Chicken and Turncoat at a creature. Create Imp keeps its own command.</summary>
    public static bool ExecutesAtPlace(byte spellId)
    {
        return spellId is SightOfEvil or CallToArmsRules.SpellId or Inferno or CreateGold or TremorRules.SpellId or ReaperRules.OneShotSpellId or ReaperRules.SpellId;
    }

    public static bool ExecutesOnCreature(byte spellId)
    {
        return spellId is Thunderbolt or Heal or Chicken or TurncoatRules.SpellId or PossessionRules.SpellId;
    }

    /// <summary>The place validators of <c>0x004BB8A0</c> for one spell at one tile: its location
    /// selector (1, 4 or 5 read) and target selector 4 or 5. The caller's grid must be current.</summary>
    public static bool PlaceAllowed(WorldState world, GameDatabase database, INavByteGrid navigation,
        PlayerId playerId, KeeperSpellDef spell, TilePos at)
    {
        return LocationAllowed(world, database, navigation, playerId, spell, at, default)
        && PlaceTargetAllowed(world, database, playerId, spell, at, default);
    }

    /// <summary><see cref="PlaceAllowed"/> at a tile of <paramref name="room"/>, for a caller sweeping
    /// a room's own tiles: <paramref name="room"/> must be the room <see cref="RoomIndex.RoomAt"/>
    /// finds at <paramref name="at"/>, which then is not flood-filled again for every tile.</summary>
    public static bool PlaceAllowedInRoom(WorldState world, GameDatabase database, INavByteGrid navigation,
        PlayerId playerId, KeeperSpellDef spell, TilePos at, RoomInstance room)
    {
        System.Diagnostics.Debug.Assert(room.Contains(at.Y * world.Width + at.X), "the tile is not in the room");
        return LocationAllowed(world, database, navigation, playerId, spell, at, new KnownRoom(room))
            && PlaceTargetAllowed(world, database, playerId, spell, at, new KnownRoom(room));
    }

    /// <summary>The room a validator would look up at its tile, when the caller already has it.</summary>
    private readonly struct KnownRoom
    {
        public KnownRoom(RoomInstance room)
        {
            _room = room;
        }

        private readonly RoomInstance? _room;

        public RoomInstance? At(WorldState world, GameDatabase database, int index)
        {
            return _room ?? RoomIndex.RoomAt(world, database, index);
        }
    }

    /// <summary>The place arm of the target validator: 4 (<c>0x005179D0</c>) applies the caster's own
    /// room exclusions; 5 (<c>0x00517F60</c>) admits anything; any other fails closed.</summary>
    private static bool PlaceTargetAllowed(WorldState world, GameDatabase database, PlayerId playerId, KeeperSpellDef spell,
        TilePos at, KnownRoom known)
    {
        return spell.TargetSelector switch
        {
            4 => TargetFour(world, database, playerId, at, known),
            5 => world.Contains(at),
            _ => false,
        };
    }

    /// <summary>The creature validators of <c>0x004BBA40</c>: the record's location selector at the
    /// target's tile, then its target selector on the creature.</summary>
    public static bool CreatureTargetAllowed(WorldState world, GameDatabase database, INavByteGrid navigation,
        PlayerId playerId, KeeperSpellDef spell, CreatureState target)
    {
        return LocationAllowed(world, database, navigation, playerId, spell, target.Tile)
        && TargetAllowed(world, database, playerId, spell, target);
    }

    /// <summary>The location validator the record selects (<c>0x005176B0</c>) at one tile: 1
    /// (<c>0x00517B80</c>) and 4 (<c>0x00517F10</c>) are read; any other fails closed.</summary>
    public static bool LocationAllowed(WorldState world, GameDatabase database, INavByteGrid navigation,
        PlayerId playerId, KeeperSpellDef spell, TilePos at)
    {
        return LocationAllowed(world, database, navigation, playerId, spell, at, default);
    }

    private static bool LocationAllowed(WorldState world, GameDatabase database, INavByteGrid navigation,
        PlayerId playerId, KeeperSpellDef spell, TilePos at, KnownRoom known)
    {
        return spell.LocationSelector switch
        {
            1 => LocationOne(world, database, navigation, playerId, at, known),
            4 => LocationFour(world, navigation, at),
            5 => true,
            _ => false,
        };
    }

    /// <summary>The target validator the record selects (<c>0x00517730</c>) on a creature: 1
    /// (<c>0x00517800</c>), 2 (<c>0x00517930</c>), 3 (<c>0x00517990</c>) and6 are read; any other fails
    /// closed.</summary>
    public static bool TargetAllowed(WorldState world, GameDatabase database, PlayerId playerId, KeeperSpellDef spell,
        CreatureState target)
    {
        return spell.TargetSelector switch
        {
            1 => TargetOne(world, database, playerId, target),
            2 => TargetTwo(playerId, target),
            3 => target.OwnerPlayerId != PlayerIds.Neutral,
            6 => TargetSix(database, playerId, target),
            _ => false,
        };
    }

    private static bool TargetSix(GameDatabase database, PlayerId playerId, CreatureState target)
    {
        return !StatusEffectRules.IsStunned(target) && !target.InHand
        && target.Dk2StateId is not (193 or 278 or 279 or 280)
        && !target.CombatPitFighter && !ChickenRules.IsChicken(target)
        && !((database.CreatureById(target.CreatureTypeId).Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny)
        && !target.RebelActive && target.OwnerPlayerId == playerId;
    }

    /// <summary>Target 1, flags zero: a creature holding a room id is admitted when that room is the
    /// caster's; a Combat Pit fighter when the room under it is; otherwise the caster's own creature,
    /// unless its kind is <c>IsHorny</c>. This simulation keeps no room id on a creature, so an
    /// attached creature's room owner is read from the floor it stands on.</summary>
    private static bool TargetOne(WorldState world, GameDatabase database, PlayerId playerId, CreatureState target)
    {
        if (RoomMembershipRules.IsAttached(target))
        {
            return world.Contains(target.Tile) && world.Tile(target.Tile).OwnerPlayerId == playerId;
        }

        if (target.CombatPitFighter && world.Contains(target.Tile))
        {
            int index = target.Tile.Y * world.Width + target.Tile.X;
            if (RoomIndex.RoomAt(world, database, index) is not null && world.TileAtIndex(index).OwnerPlayerId == playerId)
            {
                return true;
            }
        }
        return !((database.CreatureById(target.CreatureTypeId).Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny) && target.OwnerPlayerId == playerId;
    }

    /// <summary>Target 2, flags zero: a creature owned by neither the caster nor neutral; allies and
    /// dying creatures included.</summary>
    private static bool TargetTwo(PlayerId playerId, CreatureState target)
    {
        return target.OwnerPlayerId != playerId && target.OwnerPlayerId != PlayerIds.Neutral;
    }

    /// <summary>What the pointer's cast flag 2 adds at location 4 (<c>0x00517F33</c>-<c>0x00517F3E</c>): the tile must be
    /// explored. The cursor and the click ask it (<c>0x0040B849</c>, <c>0x00408B97</c>), the cast itself does not.</summary>
    public static bool ExploredForPointer(WorldState world, PlayerId playerId, KeeperSpellDef spell, TilePos at)
    {
        return spell.LocationSelector != 4 || !world.FogOfWarEnabled
            || (world.Contains(at) && world.Tile(at).IsExploredBy(playerId));
    }

    /// <summary>Location 4 (<c>0x00517F10</c>): no ownership; the navigation grid's solid bit
    /// refuses, and cast flag bit 1 would also want tile flag <c>0x2000</c>.</summary>
    private static bool LocationFour(WorldState world, INavByteGrid navigation, TilePos at)
    {
        if (!world.Contains(at))
        {
            return false;
        }

        return (navigation.NavByte(at.X, at.Y) & 8) == 0;
    }

    /// <summary>Target 4 at a place (<c>0x005179D0</c>): a room of the caster's own applies the
    /// Portal, Heart, Prison, Temple and Combat Pit interior exclusions; anything else passes.</summary>
    private static bool TargetFour(WorldState world, GameDatabase database, PlayerId playerId, TilePos at, KnownRoom known)
    {
        if (!world.Contains(at))
        {
            return false;
        }

        int index = at.Y * world.Width + at.X;
        RoomInstance? room = known.At(world, database, index);
        if (room is null || world.TileAtIndex(index).OwnerPlayerId != playerId)
        {
            return true;
        }

        return !RoomExcludes(world, room, at, index);
    }

    /// <summary>The creature permission helper <c>0x004BBA40</c> for the spells read, then the
    /// cast helper's own maximum-health test: what the command would refuse before paying.</summary>
    public static KeeperSpellRefusal CanCast(SimulationContext context, CastSpellOnCreatureCommand cast)
    {
        return CanCast(context.World, context.Database, context.Navigation, context.Navigation, context.Tick, cast);
    }

    /// <summary><see cref="CanCast(SimulationContext, CastSpellOnCreatureCommand)"/> for a reader between
    /// turns, such as the placement cursor: the same verdict for a cast executed at <paramref name="tick"/>,
    /// against <paramref name="navigation"/> as last refreshed, which it never refreshes.</summary>
    public static KeeperSpellRefusal CanCast(WorldState world, GameDatabase database, INavByteGrid navigation,
        GameTick tick, CastSpellOnCreatureCommand cast)
    {
        return CanCast(world, database, navigation, null, tick, cast);
    }

    private static KeeperSpellRefusal CanCast(WorldState world, GameDatabase database, INavByteGrid navigation,
        Navigation.WorldSteering? refresh, GameTick tick, CastSpellOnCreatureCommand cast)
    {
        // The researched creature casts share this boundary; Create Imp retains its own command.
        if (!ExecutesOnCreature(cast.SpellId))
        {
            return KeeperSpellRefusal.UnsupportedSpell;
        }
        // The ordinary packet path is read; bypass/inverted targeting is a separate boundary.
        if (cast.Flags != 0)
        {
            return KeeperSpellRefusal.UnsupportedFlags;
        }

        KeeperSpellDef? spell = database.KeeperSpellById(cast.SpellId);
        if (spell is null)
        {
            return KeeperSpellRefusal.MissingDefinition;
        }

        if (!world.HasPlayer(cast.PlayerId))
        {
            return KeeperSpellRefusal.MissingPlayer;
        }

        ref PlayerState player = ref world.Player(cast.PlayerId);
        int row = FindSpellEntry(player, cast.SpellId);
        // Availability is not tested: neither action 55 nor 0x004BBF90 reads it, and the
        // interface or the computer keeper gates it, as for Create Imp (ADR-0247, ADR-0260
        // amended). The entry is still needed: it holds the clocks and the Upgraded flag.
        if (row < 0)
        {
            return KeeperSpellRefusal.NoSpellEntry;
        }

        AvailabilityState availability = player.Availabilities[row];
        if (CooldownRemaining(availability, spell, tick) != 0)
        {
            return KeeperSpellRefusal.Cooldown;
        }

        int manaCost = ManaCost(world, database, cast.PlayerId, spell);
        if (manaCost != 0 && manaCost > player.Mana)
        {
            return KeeperSpellRefusal.Mana;
        }

        CreatureState? target = world.CreatureById(cast.CreatureId);
        if (target is null || !CreatureStateMachine.HasState(target))
        {
            return KeeperSpellRefusal.MissingCreature;
        }

        if (spell.LocationSelector is not (1 or 4 or 5))
        {
            return KeeperSpellRefusal.UnsupportedLocationSelector;
        }

        refresh?.Refresh();
        if (!LocationAllowed(world, database, navigation, cast.PlayerId, spell, target.Tile))
        {
            return KeeperSpellRefusal.Location;
        }

        if (spell.TargetSelector is not (1 or 2 or 3 or 6))
        {
            return KeeperSpellRefusal.UnsupportedTargetSelector;
        }

        if (!TargetAllowed(world, database, cast.PlayerId, spell, target))
        {
            return KeeperSpellRefusal.Target;
        }

        (byte ShotTypeId, int Data1, int Data2) effect = spell.Shot(availability.Upgraded);
        if (!database.Shots.TryGetValue(effect.ShotTypeId, out ShotDef? shot))
        {
            return KeeperSpellRefusal.MissingShot;
        }

        if (shot.ProcessType is not (ShotRules.LightningProcess or ShotRules.ModifyHealthProcess or ShotRules.ChickenProcess or TurncoatRules.ProcessType or PossessionRules.ProcessType))
        {
            return KeeperSpellRefusal.UnsupportedShotProcess;
        }
        // 0x004BC13C, after the permission and before the shot and the payment: a positive Modify
        // Health carrier wants its target strictly below the level-scaled maximum.
        if (shot.ProcessType == ShotRules.ModifyHealthProcess && effect.Data1 > 0
            && target.Health >= CreatureHealthRules.MaxHealth(database, database.CreatureById(target.CreatureTypeId), target))
        {
            return KeeperSpellRefusal.TargetAtMaxHealth;
        }

        return KeeperSpellRefusal.None;
    }

    private static bool LocationOne(WorldState world, GameDatabase database, INavByteGrid navigation, PlayerId playerId,
        TilePos at, KnownRoom known)
    {
        if (!world.Contains(at))
        {
            return false;
        }

        int index = at.Y * world.Width + at.X;
        PlayerId owner = world.TileAtIndex(index).OwnerPlayerId;
        if (owner == PlayerIds.Neutral || !world.AreAllied(playerId, owner.Value))
        {
            return false;
        }

        if ((navigation.NavByte(at.X, at.Y) & 8) != 0)
        {
            return false;
        }

        RoomInstance? room = known.At(world, database, index);
        return room is null || !RoomExcludes(world, room, at, index);
    }

    /// <summary>The room-position exclusions the validators share: a Portal's interior, the
    /// Heart's three-by-three middle, and a Prison, Temple or Combat Pit slab with all eight
    /// neighbours in the room.</summary>
    private static bool RoomExcludes(WorldState world, RoomInstance room, TilePos at, int index)
    {
        switch (room.Definition.TypeId)
        {
            case RoomTypeId.Portal:
                // Code 4 of the 3x3 writer (0x004EF730): same room on all four orthogonal sides.
                return OrthogonallySurrounded(world, room, at);
            case RoomTypeId.DungeonHeart:
                int first = SlabChain.FirstSlab(world, room);
                int dx = at.X - first % world.Width, dy = at.Y - first / world.Width;
                return dx > 0 && dx < 4 && dy > 0 && dy < 4;
            case RoomTypeId.Prison:
            case RoomTypeId.Temple:
            case RoomTypeId.CombatPit:
                for (int dy8 = -1; dy8 <= 1; dy8++)
                {
                    for (int dx8 = -1; dx8 <= 1; dx8++)
                    {
                        int x = at.X + dx8, y = at.Y + dy8;
                        if (!world.Contains(x, y) || !room.TileIndices.Contains(y * world.Width + x))
                        {
                            return false;
                        }
                    }
                }

                return true;
            default:
                return false;
        }
    }

    private static bool OrthogonallySurrounded(WorldState world, RoomInstance room, TilePos at)
    {
        ReadOnlySpan<(int Dx, int Dy)> sides = [(0, -1), (1, 0), (0, 1), (-1, 0)];
        foreach ((int dx, int dy) in sides)
        {
            int x = at.X + dx, y = at.Y + dy;
            if (!world.Contains(x, y) || !room.TileIndices.Contains((y * world.Width) + x))
            {
                return false;
            }
        }

        return true;
    }
}
