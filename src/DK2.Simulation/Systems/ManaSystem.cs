// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation.Systems;

/// <summary>
/// Pays every keeper the mana their land generated, a whole second's worth at a time.
/// <para>A keeper is due <see cref="SimulationTiming.TicksPerSecond"/> turns after its last
/// stamped payment (<c>0x004C110F</c>-<c>0x004C1121</c>), so each has its own beat: a payment that
/// ends a possession, a Call to Arms or the Reaper leaves no stamp and moves it.</para>
/// <para>The first payment lands at the end of the first second rather than on
/// tick zero, so a level does not begin by handing out a second that has not
/// elapsed.</para>
/// </summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/mana.md")]
public sealed class ManaSystem : ISimulationSystem
{
    private const string SystemName = "Mana";

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    public void Execute(SimulationContext context)
    {
        WorldState world = context.World;
        uint turn = ManaRemovalLifecycle.Turn(context.Tick);
        bool due = false;
        for (int i = 0; i < world.PlayerCount && !due; i++)
        {
            due = IsDue(world.PlayerAtIndex(i), turn);
        }

        if (!due)
        {
            return;
        }

        int[] gain = ManaRules.GainPerSecondByPlayerIndex(world, context.Database);
        int[] upkeep = ManaRules.UpkeepPerSecondByPlayerIndex(world, context.Database);
        int[] impAndTrapUpkeep = ManaRules.ImpAndTrapUpkeepPerSecondByPlayerIndex(world, context.Database);

        for (int i = 0; i < world.PlayerCount; i++)
        {
            ref PlayerState player = ref world.PlayerAtIndex(i);
            if (!IsDue(player, turn))
            {
                continue;
            }
            if (PlayerIds.IsKeeper(player.PlayerId.Value))
            {
                player.OneShotManaGained = 0; // 0x004C1131: recompute never pays the one-shot gain again
                player.OneShotManaSpent = 0; // 0x004C1137, ahead of the payment, which never counts it
            }

            int changed = ManaRules.ApplyOneSecond(context.Database, ref player, gain[i], upkeep[i],
                upkeepInsideCap: upkeep[i] - impAndTrapUpkeep[i]);

            // Both halves are reported, not just the net, because that is what
            // the original puts on screen: a green figure and a red one.
            if (changed != 0)
            {
                context.Emit(SystemName, changed > 0 ? "mana_gained" : "mana_drained",
                    $"player={player.PlayerId} amount={Math.Abs(changed)} " +
                    $"rate={gain[i]}/s upkeep={upkeep[i]}/s total={player.Mana}");
            }

            // The warning block and the removal scan follow the payment in 0x004C10E0, which
            // runs for keepers alone: the hero and neutral tags return before it (0x004B9EC0).
            // A Call to Arms the mana left cannot keep releases its flag (state 15), and DK2's update returns
            // there, before the warning block (0x004C10E0).
            // Possession is checked first, against the mana the imps and traps leave (0x004C10E0).
            if (PlayerIds.IsKeeper(player.PlayerId.Value) && PossessionRules.AfterPayment(context, SystemName, ref player, impAndTrapUpkeep[i]))
            {
                continue;
            }
            if (PlayerIds.IsKeeper(player.PlayerId.Value) && CallToArmsRules.AfterPayment(context, SystemName, ref player))
            {
                continue;
            }
            if (PlayerIds.IsKeeper(player.PlayerId.Value) && ReaperRules.AfterPayment(context, player))
            {
                continue;
            }

            if (PlayerIds.IsKeeper(player.PlayerId.Value))
            {
                Pressure(context, ref player, gain[i] - upkeep[i]);
            }

            // Last, so a payment that ends a possession, a Call to Arms or the Reaper is not stamped and the keeper is paid
            // again the next turn, and every fourth from there (0x004C13F5, 0x004C1735 and 0x004C1550 return before 0x004C16B1).
            player.LastManaPayment = turn;
        }
    }

    /// <summary>Four turns after the last stamped payment (<c>0x004C110F</c>-<c>0x004C1121</c>), for a keeper whose services
    /// still run.</summary>
    private static bool IsDue(in PlayerState player, uint turn)
    {
        return turn >= player.LastManaPayment + SimulationTiming.TicksPerSecond
            && (!player.PlayerId.IsKeeper || KeeperServiceRules.CanRun(player));
    }

    /// <summary>The net rate is the unclamped one: a keeper floored at zero still reads a
    /// negative income, which is what keeps its warnings moving.</summary>
    private static void Pressure(SimulationContext context, ref PlayerState player, int netRate)
    {
        GameDatabase database = context.Database;
        PlayerId playerId = player.PlayerId;
        uint now = ManaRemovalLifecycle.Turn(context.Tick);
        uint minimum = (uint)database[VariableTypeId.MinimumImpThreshold];
        ManaPressureResult result = ManaPressureRules.Advance(
            player.ManaPressure, now, player.Mana, netRate,
            ManaRemovalLifecycle.EvilWorkers(context.World, database, playerId), minimum,
            (ushort)database[VariableTypeId.LowManaWarningThreshold],
            (byte)database[VariableTypeId.InsufficientManaImpEvaluationPeriodSeconds],
            (uint)SimulationTiming.TicksPerSecond);
        player.ManaPressure = result.State;

        if (result.Warning != 0)
        {
            context.World.Messages.Post(context.World, playerId.Value, PlayerMessageKind.LowManaWarning, result.Warning, 0);
            context.Emit(SystemName, "mana_warning",
                $"player={playerId} stage={result.Warning} mana={player.Mana} net={netRate}/s turn={now}");
        }

        if (!result.ScanForRemoval)
        {
            return;
        }

        CreatureState? chosen = ManaRemovalLifecycle.Select(context, playerId, now, minimum);
        context.Emit(SystemName, "mana_removal_scan",
            $"player={playerId} chosen={(chosen is null ? -1 : chosen.Id)} " +
            $"type={(chosen is null ? 0 : chosen.CreatureTypeId)} mana={player.Mana} turn={now}");
    }
}
