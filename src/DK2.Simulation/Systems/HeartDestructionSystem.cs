// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>Heart object removal: its two messages, hand cleanup, destruction credit, and the mode-specific dungeon
/// handover (0x0049B5E0, 0x004DA560), after creatures and before rooms and the keeper verdict.
/// The killing blow already stamped the turn.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/heart-destruction.md")]
public sealed class HeartDestructionSystem : ISimulationSystem
{
    /// <summary>EnginePath150: the camera's path over the local player's fallen Heart.</summary>
    private const int FallenHeartPath = 150;

    public string Name
    {
        get
        {
            return "heart destruction";
        }
    }

    public void Execute(SimulationContext context)
    {
        IReadOnlyList<PlayerId> order = context.World.ActivePlayerOrder;
        for (int i = 0; i < order.Count; i++)
        {
            PlayerId id = order[i];
            ref PlayerState player = ref context.World.Player(id);
            if (PlayerIds.IsKeeper(id.Value) && !player.HeartRuined && player.HeartHealth == 0
                && player.HeartDiedTick == context.Tick)
            {
                var destroyer = new PlayerId(player.KilledByPlayerId);
                (ushort heartX, ushort heartY) = ManaRemovalLifecycle.HeartTile(context.World, context.Database, id);
                context.World.Messages.Post(context.World, id.Value, PlayerMessageKind.HeartDestroyed, 0, 0);
                TellTheOthers(context, id);
                HandSystem.DropAllOnHeartLoss(context, id);
                var mana = new ManaAmount(player.Mana);
                CombatMessageRules.HeartFellTo(context.World, context.Database, id, destroyer);
                ManaRules.TransferHeartMana(context.Database, context.World, id, destroyer, mana);
                LevelStatisticsRules.CreditHeartDestroyed(context.World, id, destroyer);
                HeartDungeonTransferRules.Apply(context, id, destroyer);
                HeartPortalGemRules.OnHeartDestroyed(context, id);
                ShowFall(context, ref player, new TilePos(heartX, heartY));
            }
        }
    }

    /// <summary>0x004DA5D5-0x004DA65E: in a skirmish or multiplayer game one of four lines, drawn from the
    /// simulation stream, goes to every other active player.</summary>
    private static void TellTheOthers(SimulationContext context, PlayerId fallen)
    {
        WorldState world = context.World;
        if (world.GameMode is not (GameMode.Skirmish or GameMode.Multiplayer))
        {
            return;
        }

        int line = context.Rng.NextInt(4) + 1;
        IReadOnlyList<PlayerId> order = world.ActivePlayerOrder;
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] != fallen)
            {
                world.Messages.Post(world, order[i].Value, PlayerMessageKind.RivalHeartFell, line, fallen.Value);
            }
        }
    }

    /// <summary>0x0049B7D3-0x0049B8A7: outside a multiplayer game the local player's fallen Heart asks for the letterbox
    /// (action 0x74), camera path 150 at its tile (0x73) and an empty view after it (0x84), in that order. The path start
    /// is refused while a path plays or the keeper possesses (0x0044A370); the other two are not.</summary>
    private void ShowFall(SimulationContext context, ref PlayerState player, TilePos heart)
    {
        if (context.World.GameMode == GameMode.Multiplayer || player.PlayerId != context.World.LocalPlayerId)
        {
            return;
        }

        context.RequestView(Name, new ScriptedViewRequest(ScriptedViewKind.Letterbox, player.PlayerId, 0, default, Flag: true));
        if (CameraPathRules.TryStart(context.Database, ref player, player.PossessedCreatureId != 0, FallenHeartPath, context.Tick))
        {
            context.RequestView(Name, new ScriptedViewRequest(
                ScriptedViewKind.CameraPath, player.PlayerId, FallenHeartPath, heart, Flag: false, context.Tick.Value));
        }

        context.RequestView(Name, new ScriptedViewRequest(ScriptedViewKind.ViewFlag84, player.PlayerId, 0, default, Flag: false));
    }

    internal static bool KilledInHand(WorldState world, CreatureState creature)
    {
        var dropper = new PlayerId(creature.LandingDropperPlayerId);
        return creature.Health <= 0 && creature.CorpseSuppressed && PlayerIds.IsKeeper(dropper.Value)
            && world.HasPlayer(dropper)
            && world.Player(dropper).HeartHealth == 0
            && world.Player(dropper).HeartDiedTick.Value == creature.DroppedTick;
    }
}
