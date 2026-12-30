// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Combat;

namespace DK2.Presentation;

public readonly record struct BattleViewSlot(int Value)
{
    public static BattleViewSlot None
    {
        get
        {
            return new BattleViewSlot(-1);
        }
    }
}
/// <param name="At">The members' mean fight centre (record <c>+0x06</c>).</param>
/// <param name="AgeTurns">Turns since the empty record took its first member (<c>+0x22</c>).</param>
public readonly record struct BattleViewSnapshot(BattleViewSlot Slot, TilePos Centre, PlayerMask Owners, int MemberCount,
    FpPosition2 At = default, int AgeTurns = 0);

/// <summary>View-owned battle membership and music raises captured from each settled turn; never writes the world.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/music.md#8-pseudocode-ours")]
public sealed class MusicWorldObserver
{
    private readonly PlayerId _viewer;
    private readonly MusicDirector _music;

    public MusicWorldObserver(PlayerId viewer, MusicDirector music)
    {
        _viewer = viewer;
        _music = music;
    }

    private sealed class Battle
    {
        public readonly Dictionary<int, long> Members = new Dictionary<int, long>();
        public readonly List<int> Scratch = new List<int>();
        public int X, Y;
        /// <summary>The turn it last went from empty to live; its age counts from here (0x005054F5).</summary>
        public long Since;
    }
    private readonly Battle[] _battles = [.. Enumerable.Range(0, 8).Select(_ => new Battle())];
    private readonly Dictionary<int, (int State, int Resume)> _previous = new Dictionary<int, (int State, int Resume)>();
    private long _lastTick = -1;
    private readonly BattleViewSnapshot[] _snapshots = new BattleViewSnapshot[8];
    private IReadOnlyList<BattleViewSnapshot>? _snapshotView;
    public IReadOnlyList<BattleViewSnapshot> Battles
    {
        get
        {
            return _snapshotView ??= Array.AsReadOnly(_snapshots);
        }
    }

    /// <summary>How many times one of the viewer's creatures has joined a battle that held none of the
    /// viewer's: each is a call of the fly-in (<c>0x00504FB0</c> → interface slot <c>+0x4C</c>,
    /// battle-tab.md §5). The view compares it with the count it last saw.</summary>
    public int ViewerBattleEntries { get; private set; }

    public void Capture(WorldState world, GameDatabase database, GameTick tick)
    {
        if (_lastTick == tick.Value)
        {
            return;
        }

        _lastTick = tick.Value;
        foreach (CreatureState creature in world.Creatures)
        {
            if (!CreatureStateMachine.HasState(creature))
            {
                continue;
            }

            int state = creature.Dk2StateId;
            bool moving = CreatureStateTable.Get(state).Category == CreatureStateCategory.Movement;
            int resume = moving ? creature.UtilityNewState : state;
            (int state, int resume) current = (state, resume);
            if (!_previous.TryGetValue(creature.Id, out (int State, int Resume) previous) || previous != current)
            {
                bool initialWallApproach = resume == WallAttackRules.ArrivingAtWallState
                    && previous.State != WallAttackRules.RetargetingState;
                if (moving && (resume is 164 or 180 || initialWallApproach) || state == 186
                    || previous.State == RoomAttackRules.SelectingRoomState && state == RoomAttackRules.ArrivingAtRoomState)
                {
                    _music.Raise(MusicLevel.Raid);
                }
            }

            _previous[creature.Id] = current;
            if (database.Creatures.TryGetValue(creature.CreatureTypeId, out CreatureDef? definition)
                && (definition.Flags & CreatureFlags.IsHorny) != 0)
            {
                if ((world.Player(creature.OwnerPlayerId).Finale.Flags & FinaleRules.SequenceStarted) != 0)
                {
                    _music.Set(MusicLevel.Silent);
                }
                else
                {
                    _music.Raise(MusicLevel.Reaper);
                }
            }
        }
        if (tick.Value + 1 == HeartIntroRules.StartTurn(database) + HeartIntroRules.SequenceSeconds * SimulationTiming.TicksPerSecond)
        {
            _music.Set(MusicLevel.Silent);
        }

        foreach (Battle battle in _battles)
        {
            int threat = 0;
            // The members are visited from a copy, in the dictionary's order, because the loop removes from it; the
            // copy is the battle's own list, kept between ticks.
            List<int> ids = battle.Scratch;
            ids.Clear();
            foreach (int member in battle.Members.Keys)
            {
                ids.Add(member);
            }

            for (int i = 0; i < ids.Count; i++)
            {
                int id = ids[i];
                CreatureState? creature = world.CreatureById(id);
                bool fighting = creature is not null && Fighting(creature);
                if (creature is null || !CreatureStateMachine.HasState(creature) || creature.Health <= 0
                    || !fighting && tick.Value >= battle.Members[id])
                { battle.Members.Remove(id); continue; }
                if (fighting && creature.OwnerPlayerId != _viewer
                    && database.Creatures.TryGetValue(creature.CreatureTypeId, out CreatureDef? definition))
                {
                    threat += FearRules.ThreatAtLevel(database, definition, creature.Level);
                }
            }
            Recenter(battle, world, database);
            if (threat >= database[VariableTypeId.MusicLevelFourThreatThreshold])
            {
                _music.Raise(MusicLevel.Reaper);
            }
            else if (threat >= database[VariableTypeId.MusicLevelThreeThreatThreshold])
            {
                _music.Raise(MusicLevel.LargeBattle);
            }
            else if (threat >= database[VariableTypeId.MusicLevelTwoThreatThreshold])
            {
                _music.Raise(MusicLevel.Battle);
            }
        }
        for (byte owner = 0; owner < 8; owner++)
        {
            var player = new PlayerId(owner);
            if (!world.HasPlayer(player))
            {
                continue;
            }

            foreach (CreatureState creature in world.OwnedCreatures(player))
            {
                if (!Fighting(creature) || InABattle(creature.Id)
                    || creature.FightTargetKind != FightTargetKind.Creature || world.CreatureById(creature.FightTargetId) is null)
                {
                    continue;
                }

                (int centreX, int centreY) = FightCentre(world, database, creature);
                Battle? nearest = null;
                long distance = long.MaxValue;
                foreach (Battle battle in _battles)
                {
                    if (battle.Members.Count != 0)
                    {
                        long dx = Math.Abs((long)battle.X - centreX) / 4;
                        long dy = Math.Abs((long)battle.Y - centreY) / 4;
                        long squared = (dx * dx >> 12) + (dy * dy >> 12);
                        if (squared < distance) { distance = squared; nearest = battle; }
                    }
                }

                Battle chosen = nearest is not null && distance <= 0x1900 ? nearest
                    : FirstEmptyBattle() ?? nearest!;
                if (creature.OwnerPlayerId == _viewer && !HoldsCreatureOf(chosen, world, _viewer))
                {
                    ViewerBattleEntries++;
                }

                if (chosen.Members.Count == 0)
                {
                    chosen.Since = tick.Value;
                }

                chosen.Members.Add(creature.Id, tick.Value + 4 * SimulationTiming.TicksPerSecond);
                Recenter(chosen, world, database);
            }
        }
        for (int i = 0; i < _battles.Length; i++)
        {
            Battle battle = _battles[i];
            PlayerMask owners = PlayerMask.None;
            foreach (int id in battle.Members.Keys)
            {
                owners = owners.With(world.CreatureById(id)!.OwnerPlayerId);
            }

            _snapshots[i] = new BattleViewSnapshot(new BattleViewSlot(i),
                new TilePos(battle.X / Fp32.One, battle.Y / Fp32.One), owners, battle.Members.Count,
                new FpPosition2(new Fp32(battle.X), new Fp32(battle.Y)), battle.Members.Count == 0 ? 0 : (int)(tick.Value - battle.Since));
        }
    }

    // Loops in place of LINQ and its closures: these run for every fighting creature on every tick.
    private bool InABattle(int creatureId)
    {
        for (int i = 0; i < _battles.Length; i++)
        {
            if (_battles[i].Members.ContainsKey(creatureId))
            {
                return true;
            }
        }

        return false;
    }

    private Battle? FirstEmptyBattle()
    {
        for (int i = 0; i < _battles.Length; i++)
        {
            if (_battles[i].Members.Count == 0)
            {
                return _battles[i];
            }
        }

        return null;
    }

    private static bool HoldsCreatureOf(Battle battle, WorldState world, PlayerId owner)
    {
        foreach (int id in battle.Members.Keys)
        {
            if (world.CreatureById(id)!.OwnerPlayerId == owner)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Fighting(CreatureState creature)
    {
        return CreatureStateMachine.UpdatingCategory(creature) == CreatureStateCategory.Combat
        && creature.Dk2StateId != 202 && creature.UtilityNewState != 202 && !creature.CombatPitFighter;
    }

    /// <summary><c>0x0048FCF0</c>: halfway between the creature and what it fights, or its own position when that
    /// is gone. What only a possessed creature fights (a shot, body or object) counts as gone.</summary>
    private static (int X, int Y) FightCentre(WorldState world, GameDatabase database, CreatureState creature)
    {
        (int X, int Y)? other = creature.FightTargetKind switch
        {
            FightTargetKind.Creature when world.CreatureById(creature.FightTargetId) is { } target
                && CreatureStateMachine.HasState(target) => (target.PosX, target.PosY),
            FightTargetKind.Door when world.DoorById(creature.FightTargetId) is { } door
                => (CreatureState.CentreOf(door.X), CreatureState.CentreOf(door.Y)),
            FightTargetKind.Trap when world.TrapById(creature.FightTargetId) is { } trap => (trap.PosX, trap.PosY),
            FightTargetKind.Heart when HeartPillarRules.TryResolve(world, database, creature.FightTargetPlayerId,
                new HeartPillarId(creature.FightTargetId), out HeartPillarTarget pillar) => (pillar.X.Raw, pillar.Y.Raw),
            _ => null,
        };
        return other is { } at ? ((creature.PosX + at.X) / 2, (creature.PosY + at.Y) / 2) : (creature.PosX, creature.PosY);
    }

    private static void Recenter(Battle battle, WorldState world, GameDatabase database)
    {
        if (battle.Members.Count == 0) { battle.X = battle.Y = 0; return; }
        long x = 0, y = 0;
        foreach (int id in battle.Members.Keys)
        {
            (int centreX, int centreY) = FightCentre(world, database, world.CreatureById(id)!);
            x += centreX; y += centreY;
        }
        battle.X = (int)(x / battle.Members.Count); battle.Y = (int)(y / battle.Members.Count);
    }
}
