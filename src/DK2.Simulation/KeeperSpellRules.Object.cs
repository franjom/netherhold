// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;

namespace DK2.Simulation;

public static partial class KeeperSpellRules
{
    private const byte CreateImpSpellId = 4;

    private static int FindSpellEntry(PlayerState player, byte spellId)
    {
        for (int i = 0; i < player.Availabilities.Count; i++)
        {
            AvailabilityState entry = player.Availabilities[i];
            if (entry.Kind == AvailabilityKind.Spell && entry.TypeId == spellId)
            {
                return i;
            }
        }
        return -1;
    }
    private static long CooldownTicks(KeeperSpellDef spell)
    {
        return (uint)unchecked(spell.CooldownRaw * SimulationTiming.OriginalTicksPerGameSecond) >> 12;
    }
    private static int ManaCost(WorldState world, GameDatabase database, PlayerId player, KeeperSpellDef spell)
    {
        if (spell.KeeperSpellId != CreateImpSpellId || spell.ShotTypeId == 0
            || !database.Shots.TryGetValue(spell.ShotTypeId, out ShotDef? shot) || shot.ProcessType != 1)
        {
            return spell.ManaCost;
        }
        // Spell data carries the type in its low byte; the owner table counts that type, not workers.
        byte creatureTypeId = unchecked((byte)spell.ShotData1);
        int ownedCreatureCount = PortalRules.CreatureCountOfType(world, player, creatureTypeId);
        return ImpSupplyRules.ScaledCreateImpCost(database, spell, ownedCreatureCount);
    }
    /// <summary>0x004BBBC0: definition, mana, cooldown, live object, then location and target.
    /// The shipped thing selectors admit objects only for Possession's owned chicken arm.</summary>
    public static KeeperSpellRefusal CanCastOnObject(SimulationContext context, CastSpellOnObjectCommand cast)
    {
        return CanCastOnObject(context.World, context.Database, context.Navigation, context.Tick, cast);
    }
    public static KeeperSpellRefusal CanCastOnObject(WorldState world, GameDatabase database, INavByteGrid navigation,
        GameTick tick, CastSpellOnObjectCommand cast)
    {
        KeeperSpellDef? spell = database.KeeperSpellById(cast.SpellId);
        if (spell is null) { return KeeperSpellRefusal.MissingDefinition; }
        if (!world.HasPlayer(cast.PlayerId)) { return KeeperSpellRefusal.MissingPlayer; }
        ref PlayerState player = ref world.Player(cast.PlayerId);
        int cost = ManaCost(world, database, cast.PlayerId, spell);
        if (cost != 0 && cost > player.Mana) { return KeeperSpellRefusal.Mana; }
        int row = FindSpellEntry(player, cast.SpellId);
        if (row < 0) { return KeeperSpellRefusal.NoSpellEntry; }
        AvailabilityState entry = player.Availabilities[row];
        if (entry.LastCastTick != 0 && tick.Value - entry.LastCastTick < CooldownTicks(spell))
        {
            return KeeperSpellRefusal.Cooldown;
        }
        ObjectState? target = world.ObjectById(cast.ObjectId.Value);
        if (target is null) { return KeeperSpellRefusal.MissingObject; }
        // Only location 5 is needed by a shipped object-targeting click; other requests stay closed.
        if (spell.LocationSelector != 5) { return KeeperSpellRefusal.UnsupportedLocationSelector; }
        if (spell.TargetSelector is 1 or 2 or 3) { return KeeperSpellRefusal.Target; }
        if (spell.TargetSelector != 6) { return KeeperSpellRefusal.UnsupportedTargetSelector; }
        return target.ObjectTypeId == HatcheryRules.ChickenObjectId && target.OwnerPlayerId == cast.PlayerId
            ? KeeperSpellRefusal.None : KeeperSpellRefusal.Target;
    }
    /// <summary>What the spell system and the cursor ask for an object cast: the <c>0x004BBBC0</c> mirror,
    /// then <see cref="KeeperSpellRefusal.UnsupportedShotProcess"/> while the hit the cast needs is unbuilt.</summary>
    /// <remarks>Deviates. DK2's forced branch (<c>0x004ABD60</c>, <c>0x004ABD81</c>-<c>0x004ABDBD</c>) takes the
    /// tagged thing as the hit whatever its class, and process 26's chicken arm (<c>0x004AF000</c>,
    /// <c>0x0049D080</c>) follows. Ours resolves a forced shot only onto a creature
    /// (<see cref="ShotRules.FindHit"/>), so a cast let through here would pay 500 mana and miss. The creature
    /// path refuses an unbuilt process the same way. Remove this gate when the object hit is built.</remarks>
    public static KeeperSpellRefusal ObjectCastRefusal(WorldState world, GameDatabase database, INavByteGrid navigation,
        GameTick tick, CastSpellOnObjectCommand cast)
    {
        KeeperSpellRefusal refusal = CanCastOnObject(world, database, navigation, tick, cast);
        return refusal == KeeperSpellRefusal.None ? KeeperSpellRefusal.UnsupportedShotProcess : refusal;
    }

    /// <summary>0x004BC290: action 56 creates the selected shot at the object, pays and stamps both clocks.
    /// Not called by the spell system while <see cref="ObjectCastRefusal"/> refuses every object cast.
    /// Object possession's downstream process and control remain unbuilt.</summary>
    public static int CastOnObject(SimulationContext context, CastSpellOnObjectCommand cast,
        out KeeperSpellRefusal refusal)
    {
        refusal = CanCastOnObject(context, cast);
        if (refusal != KeeperSpellRefusal.None) { return 0; }
        WorldState world = context.World;
        KeeperSpellDef? spell = context.Database.KeeperSpellById(cast.SpellId)!;
        ObjectState? target = world.ObjectById(cast.ObjectId.Value)!;
        ref PlayerState player = ref world.Player(cast.PlayerId);
        int row = FindSpellEntry(player, cast.SpellId);
        AvailabilityState entry = player.Availabilities[row];
        (byte ShotTypeId, int Data1, int Data2) effect = spell.Shot(entry.Upgraded);
        if (effect.ShotTypeId == 0 || !context.Database.Shots.TryGetValue(spell.ShotTypeId, out ShotDef? definition))
        {
            refusal = KeeperSpellRefusal.MissingShot;
            return 0;
        }
        // DK2 selects bonus data but constructs the base shot (004BC401); see its record.
        ShotState shot = ShotRules.Spawn(world, definition, cast.PlayerId, target.PosX, target.PosY,
            effect.Data1, effect.Data2, 0, FightTargetKind.Object, target.Id, target.OwnerPlayerId,
            -1, target.PosX, target.PosY);
        shot.ForcedCollision = TargetsAThing(spell.TargetSelector);
        shot.PosZ = target.PosZ;
        ShotRules.RequestTrail(context, shot, default, new Fp32(target.PosZ));
        int cost = ManaCost(world, context.Database, cast.PlayerId, spell);
        player.Mana -= cost;
        player.OneShotManaSpent += cost;
        player.Availabilities[row] = entry with { LastCastTick = context.Tick.Value, LastCheckedTick = context.Tick.Value };
        RequestCastSound(context, spell, cast.PlayerId,
            new FpPosition3(new Fp32(target.PosX), new Fp32(target.PosY), new Fp32(target.PosZ)));
        return 0;
    }
}
