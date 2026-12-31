// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Steering;

namespace DK2.Simulation.Systems;

/// <summary>The Casino room's tick handler (<c>0x004D6270</c>): the jackpot party, and the gold it
/// settles at the lever every four game seconds (ADR-0188). The owner's lever command is
/// <see cref="CasinoLeverSystem"/>, which runs with the commands (ADR-0479).</summary>
/// <remarks>The settlement is the room's own update, the body around <c>0x004D6783</c>. For each
/// creature in the room it calls <c>0x004D7180</c> with four seconds of that creature's purse
/// change, negated. Stingy, that is +32: added to a gold pile on the lever's tile, or a new pile
/// made there. Generous, it is −4: taken from that pile first and from the keeper's treasury for
/// the rest, as far as the keeper has it. So a generous Casino costs its keeper a coin a second
/// a gambler, and a stingy one leaves its takings beneath the lever for an imp to fetch.</remarks>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/state-category-hooks.md")]
public sealed class CasinoSystem : IRoomTickStep
{
    private const string SystemName = "Casino";
    private const int LeverHeading = Bearing.HalfTurn;
    private enum PayoutSetting : byte
    {
        Generous = CasinoRules.Generous,
        Stingy = CasinoRules.Stingy,
    }

    private readonly List<ObjectState> _piles = [];

    public string Name
    {
        get
        {
            return SystemName;
        }
    }

    private bool _settles, _runs;

    public void Execute(SimulationContext context)
    {
        RoomTickSystem.RunAlone(context, this);
    }

    public void BeginTurn(SimulationContext context)
    {
        // The room update 0x004D6270: the jackpot party's part every turn, then, with no party on at
        // the turn's start, the settlement.
        long period = (long)CasinoRules.SettlementSeconds * SimulationTiming.TicksPerSecond;
        _settles = (context.Tick.Value + 1) % period == 0;
        _runs = _settles || AnyParty(context.World);   // most turns need no room at all
    }

    public bool Applies(SimulationContext context, RoomInstance room)
    {
        return _runs && room.Definition.TypeId == RoomTypeId.Casino && room.TileIndices.Count != 0;
    }

    public void Tick(SimulationContext context, RoomInstance room)
    {
        if (CasinoJackpotRules.RoomUpdate(context, SystemName, room))
        {
            return;
        }

        if (!_settles || CasinoRules.Lever(context.World, room) is not { } lever)
        {
            return;
        }

        Settle(context, room, lever);
    }

    /// <summary>Whether a Casino has a party or its music still on: only then does the room update act
    /// between settlements.</summary>
    private static bool AnyParty(WorldState world)
    {
        for (int i = 0; i < world.TileCount; i++)
        {
            if (world.TileAtIndex(i).CasinoParty != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Action 113 (<c>0x00513E50</c>) resolves an owned room object, then toggles its room.
    /// The command's tile selects the object in place of DK2's thing id.</summary>
    internal static void PullLevers(SimulationContext context)
    {
        foreach (PullCasinoLeverCommand request in context.Commands<PullCasinoLeverCommand>())
        {
            WorldState world = context.World;
            if (!world.Contains(request.Tile))
            {
                continue;
            }

            int tile = world.TileIndex(request.Tile);
            for (int i = world.Objects.Count - 1; i >= 0; i--)
            {
                ObjectState thing = world.Objects[i];
                if (thing.TileIndex != tile || thing.OwnerPlayerId != request.PlayerId
                    || !thing.AutoPlaced || thing.InHand)
                {
                    continue;
                }

                if (RoomIndex.RoomAt(world, context.Database, tile) is { } room)
                {
                    ToggleRoom(context, room);
                }
                break;
            }
        }
    }

    /// <summary><c>0x004D69D0</c> checks each lever's current process state. The first idle lever
    /// invokes the room setter, making every lever busy before the outer walk continues.</summary>
    private static void ToggleRoom(SimulationContext context, RoomInstance room)
    {
        WorldState world = context.World;
        PayoutSetting setting = PayoutSetting.Generous;
        for (int i = world.Objects.Count - 1; i >= 0; i--)
        {
            ObjectState lever = world.Objects[i];
            if (!IsRoomLever(room, lever) || lever.ProcessState != 0)
            {
                continue;
            }

            setting = CasinoRules.SettingOf(world, room) switch
            {
                CasinoRules.Generous => PayoutSetting.Stingy,
                CasinoRules.Stingy => PayoutSetting.Generous,
                _ => setting,
            };
            SetRoomLevers(context, room, setting);
        }
    }

    private static bool IsRoomLever(RoomInstance room, ObjectState thing)
    {
        return thing.AutoPlaced && !thing.InHand
            && thing.ObjectTypeId == AutoFurnitureRules.CasinoLeverObjectId && room.Contains(thing.TileIndex);
    }

    /// <summary>The live arm of <c>0x004D6890</c>: store room +0x4A, face every lever along heading
    /// 1024, clear its animation phase and enter 48 (generous) or 49 (stingy), resetting its age.</summary>
    private static void SetRoomLevers(SimulationContext context, RoomInstance room, PayoutSetting setting)
    {
        WorldState world = context.World;
        world.TileAtIndex(room.TileIndices[0]).CasinoSetting = (byte)setting;
        for (int i = world.Objects.Count - 1; i >= 0; i--)
        {
            ObjectState lever = world.Objects[i];
            if (!IsRoomLever(room, lever))
            {
                continue;
            }

            lever.Setting = (byte)setting;
            lever.Heading = LeverHeading;
            lever.ProcessState = setting == PayoutSetting.Stingy ? (byte)49 : (byte)48;
            lever.ProcessAgeTicks = 0;
            // Playback proxy: phase restart, not native object +0x14E/+0x14A writes.
            lever.ProcessCount = 0;
            lever.ProcessDeadline = context.Tick.Value;
        }
    }
    private void Settle(SimulationContext context, RoomInstance room, ObjectState lever)
    {
        WorldState world = context.World;
        GameDatabase database = context.Database;
        int each = CasinoRules.SettlementPerGambler(database, CasinoRules.SettingOf(world, room));
        int gamblers = 0, dropped = 0, paid = 0;

        foreach (CreatureState creature in world.Creatures)
        {
            if (CreatureStateMachine.UpdatingCategory(creature) != CreatureStateCategory.Casino)
            {
                continue;
            }

            if (!world.Contains(creature.Tile))
            {
                continue;
            }

            if (!EatingRules.Contains(room, (creature.Tile.Y * world.Width) + creature.Tile.X))
            {
                continue;
            }

            gamblers++;
            if (each > 0)
            {
                dropped += Drop(world, database, lever, each);
            }
            else
            {
                paid += PayOut(world, database, room.OwnerPlayerId, lever, -each);
            }
        }

        if (gamblers == 0)
        {
            return;
        }
        // The generous lever's payout floats up from the lever's tile for the room's owner, at its nominal
        // rate per gambler, not what the keeper's gold allowed (0x004D685D; the stingy lever shows nothing).
        if (each < 0)
        {
            CostNumberRules.Show(context, SystemName, new PlayerId(room.OwnerPlayerId),
                CostNumberRules.TileCentre(new TilePos(lever.TileIndex % world.Width, lever.TileIndex / world.Width), 0),
                gamblers * -each);
        }

        context.Emit(SystemName, "settled",
            $"player={room.OwnerPlayerId} lever={lever.TileIndex} gamblers={gamblers} " +
            $"dropped={dropped} paid={paid} under_lever={FloorGold.OnTile(world, database, lever.TileIndex)}");
    }

    /// <summary>Stingy: onto the first pile on the lever's tile, or a new one there.</summary>
    private int Drop(WorldState world, GameDatabase database, ObjectState lever, int amount)
    {
        _piles.Clear();
        FloorGold.PilesOn(world, database, lever.TileIndex, _piles);
        if (_piles.Count > 0)
        {
            _piles[0].GoldHeld += amount;
        }
        else
        {
            FloorGold.Drop(world, database, lever.TileIndex, amount);
        }

        return amount;
    }

    /// <summary>Generous: off the pile beneath the lever first, then from the treasury, capped at
    /// what the keeper has (<c>0x004BA420</c> with <c>min(rest, player+0x7E)</c>).</summary>
    private int PayOut(
        WorldState world, GameDatabase database, byte keeper, ObjectState lever, int amount)
    {
        _piles.Clear();
        FloorGold.PilesOn(world, database, lever.TileIndex, _piles);
        int rest = amount;
        if (_piles.Count > 0)
        {
            rest -= FloorGold.Take(world, database, _piles[0], rest);
        }

        int fromTreasury = Math.Min(rest, GoldStore.Total(world, keeper));
        GoldStore.TryWithdraw(world, database, keeper, fromTreasury);
        return amount - rest + fromTreasury;
    }
}
