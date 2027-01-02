// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation;

/// <summary>The Saturday-night dance, state 158: for the last two minutes of Saturday's first hour by the PC's clock every
/// creature that can be moved drops what it does and dances (Q571, ADR-0860). The clock comes in as
/// <see cref="HostClockCommand"/>.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/room-return-states.md")]
public static class SaturdayDanceRules
{
    private const string SystemName = "SaturdayDance";

    /// <summary>158 (<c>0x004576E0</c>).</summary>
    public const int DancingState = 158;

    /// <summary>The state group (<c>0x006DA8C6</c>) the kick leaves alone: captives, pit fighters, the unconscious and others.</summary>
    private const byte SparedGroup = 1;

    /// <summary>The terrain the Heart names for the sound category, whatever it stands on (<c>0x004D9FED</c>, <c>0x004DA0BB</c>).</summary>
    private const byte CasinoTerrainId = 0x18;

    private const byte Saturday = 6, DanceHour = 0, FirstMinute = 58;

    /// <summary>The art slots of action 57, the dance, and of action 35, the cheer DK2 falls back to.</summary>
    private const byte DanceArtSlot = 28, CheerArtSlot = 8;

    /// <summary>The world's <c>+0x723A</c> bit 0 for a clock time: a Saturday from 00:58:00 to 00:59:59 (<c>0x0050A88B</c>-<c>0x0050A8D7</c>).</summary>
    public static bool IsDanceTime(byte weekday, byte hour, byte minute)
    {
        return weekday == Saturday && hour == DanceHour && minute >= FirstMinute;
    }

    /// <summary>Whether a turn at this time posts message 98: each one of 00:58:00 itself (<c>0x0050A8A7</c>, <c>0x0050A8AD</c>).</summary>
    public static bool Announces(byte weekday, byte hour, byte minute, byte second)
    {
        return IsDanceTime(weekday, hour, minute) && minute == FirstMinute && second == 0;
    }

    /// <summary><c>0x0050A850</c> with the time the host read. Game mode 3, multiplayer, returns before the flag is touched.</summary>
    internal static void ReadClock(SimulationContext context, HostClockCommand clock)
    {
        WorldState world = context.World;
        if (world.GameMode == GameMode.Multiplayer)
        {
            return;
        }

        world.SaturdayDance = IsDanceTime(clock.Weekday, clock.Hour, clock.Minute);
        if (Announces(clock.Weekday, clock.Hour, clock.Minute, clock.Second) && world.HasPlayer(world.LocalPlayerId))
        {
            world.Messages.Post(world, world.LocalPlayerId.Value, PlayerMessageKind.SaturdayDance, 0, 0);
        }
    }

    /// <summary><c>0x004C5780</c>, in the frame of <paramref name="player"/> while the flag is set: each of its creatures in a
    /// state outside the spared group is set to 1 and then to 158, fighters and workers too. Neither call's answer is read,
    /// so one the state rule refuses stays where it was. A creature in the hand refuses both (<c>0x00476D5A</c>).
    /// <para>DK2's own defect DK2-283, built as it is (ADR-0783): the dying are kicked too. They never dance
    /// (<see cref="FallAgain"/>).</para></summary>
    internal static void Kick(SimulationContext context, PlayerId player)
    {
        EntityList<CreatureState> creatures = context.World.Creatures;
        for (int i = creatures.Count - 1; i >= 0; i--)
        {
            CreatureState creature = creatures[i];
            if (creature.OwnerPlayerId != player || creature.InHand || !CreatureStateMachine.HasState(creature)
                || CreatureStateTable.Get(creature.Dk2StateId).Group == SparedGroup)
            {
                continue;
            }

            if (CreatureDeathRules.IsDying(creature))
            {
                creature.KickedWhileDying = true;
                continue;
            }

            CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureStateMachine.Idle, context.Tick.Value);
            if (!CreatureStateMachine.TrySetState(context.Hooks, creature, DancingState, context.Tick.Value))
            {
                continue;
            }

            // Only a walk state moves a creature in DK2, and its errand is the state it left.
            creature.ClearJob();
            creature.CurrentJob = JobType.None;
            creature.JobTileIndex = -1;
            context.Emit(SystemName, "saturday_dance", $"creature={creature.Id} player={player}");
        }
    }

    /// <summary>The head of the creature update (<c>0x00488A4D</c>-<c>0x00488A5E</c>): a creature with the dying bit that is in
    /// neither 216 nor 217 enters 216 (<c>0x00459560</c>). Only the kick leaves one so. Each turn of the dance it takes two new
    /// headings, and 216's handler, its action over, steps it back and gives 217; the kick comes before 217's handler, so its
    /// countdown stands until the dance is over. Nothing collapses again: no second event 16 and no action 62.</summary>
    internal static void FallAgain(SimulationContext context, CreatureState creature)
    {
        if (!creature.KickedWhileDying)
        {
            return;
        }

        creature.KickedWhileDying = false;
        if (!CreatureDeathRules.IsDying(creature)
            || !CreatureStateMachine.TrySetState(context.Hooks, creature, CreatureDeathRules.FallingState, context.Tick.Value))
        {
            return;
        }

        CreatureDeathRules.ClearForFall(context.Hooks, creature);
        DeathFallRules.Enter(context, creature);
    }

    /// <summary>The Heart's part (<c>0x004D9F87</c>-<c>0x004DA114</c>), the end of its room's frame: while the flag is set it asks
    /// for the Casino's party music each turn, in the category of the Casino's floor, at the music setting whatever the distance,
    /// and room <c>+0x3D</c> is set; once the flag is clear the room's handle is stopped and the party's end is asked at the
    /// room's tile, read as its first (STRONGLY INFERRED), once. Not built, as for the Casino's party: the level music's duck
    /// (slot <c>+0x54</c>).</summary>
    internal static void HeartFrame(SimulationContext context, string system, RoomInstance room)
    {
        int tile = room.TileIndices[0];
        ref TileState first = ref context.World.TileAtIndex(tile);
        var source = new SoundSourceId(SoundSourceKind.Room, tile);
        if (context.World.SaturdayDance)
        {
            first.CasinoParty |= CasinoJackpotRules.MusicBit;
            ThingSoundRules.Request(context, system, source, CasinoFloor(context), ThingSoundEvent.PartyMusic, default,
                listenerRelative: true, nonpositional: true);
            return;
        }

        if ((first.CasinoParty & CasinoJackpotRules.MusicBit) == 0)
        {
            return;
        }

        first.CasinoParty &= unchecked((byte)~CasinoJackpotRules.MusicBit);
        ThingSoundRules.Stop(context, system, source);
        ThingSoundRules.RequestTile(context, system, CasinoTerrainId, tile, ThingSoundEvent.PartyEnded,
            kind: SoundSourceKind.Room, source: source, voiced: true);
    }

    private static string CasinoFloor(SimulationContext context)
    {
        return context.Database.TerrainById(CasinoTerrainId).SoundCategory;
    }

    /// <summary>158's handler. False, idle, once the flag is clear or when the creature has neither clip.</summary>
    internal static bool Dance(SimulationContext context, CreatureState creature)
    {
        if (!context.World.SaturdayDance)
        {
            return false;
        }

        if (context.Tick.Value - creature.StateEnteredTick == 1 && CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            CreatureStateMachine.EndActionKeepingArt(creature);
        }

        if (CreatureCurrentAction.IsRunning(creature, context.Tick))
        {
            return true;
        }

        CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
        if (AnimationTimingRules.ResolvesPresent(definition, DanceArtSlot))
        {
            Begin(context, creature, definition, IdleActionId.Dance, DanceArtSlot);
            return true;
        }

        // Slot 28 itself falls back to 8 (0x00494880), so this arm, which asks for 8, can never start. Built as read.
        if (AnimationTimingRules.ResolvesPresent(definition, CheerArtSlot))
        {
            Begin(context, creature, definition, IdleActionId.Cheer, CheerArtSlot);
            return true;
        }

        return false;
    }

    private static void Begin(SimulationContext context, CreatureState creature, CreatureDef definition, IdleActionId action, byte slot)
    {
        creature.ActionUntilTick = 0;
        ActionAnimationClock.Begin(creature, definition, slot, context.Rng);
        if (ActionAnimationClock.BeginSoundDue(creature))
        {
            CreatureActionSounds.Begin(context, SystemName, creature, (int)action);
        }

        ActionAnimationClock.StoreCount(creature, ActionAnimationClock.SinglePlay);
        creature.IdleAction = action;
        creature.ActionHandlerDone = false;
        context.IdleActionsPolledThisTick.Add(creature);
    }
}
