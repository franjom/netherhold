// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;

namespace DK2.Simulation;

[Dk2Behavior(Confidence.StronglyInferred, "docs/research/computer-keeper-messages.md")]
public static class CombatMessageRules
{
    public static void UpdateBattle(WorldState world, CreatureState creature, long tick)
    {
        if (creature.Dk2StateId != CombatStates.Engaging || creature.StateEnteredTick != tick)
        {
            return;
        }

        if (creature.AttackType == CombatRules.AttackMode.SpellAtAlly)
        {
            return;
        }

        world.Messages.Post(world, creature.OwnerPlayerId, PlayerMessageKind.CombatStarted,
            creature.Tile.X, creature.Tile.Y);
    }

    /// <summary>The head of the Heart room's update (<c>0x004D9A84</c>-<c>0x004D9AFD</c>): its keeper hears when the
    /// Heart stands at exactly half or a tenth of its health. Asked every turn and of the whole per cent, so healing
    /// past either tells them too; only the message still standing keeps it from repeating.</summary>
    public static void HeartHealthStands(WorldState world, GameDatabase database, in PlayerState keeper)
    {
        PlayerMessageKind? kind = (keeper.HeartHealth * 100 / database[VariableTypeId.DungeonHeartObjectHealth]) switch
        {
            50 => PlayerMessageKind.HeartAtHalf,
            10 => PlayerMessageKind.HeartAtATenth,
            _ => null,
        };
        if (kind is PlayerMessageKind stands)
        {
            world.Messages.Post(world, keeper.PlayerId.Value, stands, 0, 0);
        }
    }

    /// <summary>The destroyer's half of <c>Heart_OnDestroyed</c> (<c>0x004DA71A</c>): any player but the Heart's own
    /// hears that it fell, with the Heart's tile.</summary>
    public static void HeartFellTo(WorldState world, GameDatabase database, PlayerId victim, PlayerId destroyer)
    {
        if (destroyer == victim || !world.HasPlayer(destroyer))
        {
            return;
        }

        (ushort x, ushort y) = ManaRemovalLifecycle.HeartTile(world, database, victim);
        world.Messages.Post(world, destroyer.Value, PlayerMessageKind.EnemyHeartDestroyed, x, y);
    }

    /// <summary>A blow on a Heart tells its keeper (<c>0x004DA323</c>), unless the Heart is invulnerable: DK2 then skips
    /// the damage and the message together (<c>0x004DA2E5</c>).</summary>
    public static void HeartDamaged(SimulationContext context, PlayerId player)
    {
        if (context.World.Player(player).HeartInvulnerable)
        {
            return;
        }

        if (context.World.Messages.Unexpired(player.Value, PlayerMessageKind.HeartAttacked) is not null)
        {
            return;
        }

        int index = ImpSupplyRules.HeartTileOf(context.World, context.Database, player);
        if (index < 0)
        {
            return;
        }

        var tile = new TilePos(index % context.World.Width, index / context.World.Width);
        context.World.Messages.Post(context.World, player.Value, PlayerMessageKind.HeartAttacked, tile.X, tile.Y);
    }
}
