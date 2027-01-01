// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;

namespace DK2.Simulation.Systems;

public sealed partial class CreatureJobSystem
{
    public const int IdleChooserState = 89;
    public const int NeutralIdleState = 5;
    public const int HornyIdleState = 238;

    /// <summary>State 1 under the dispatcher (<c>0x00476FC0</c>, <c>0x004773D0</c>):
    /// the Fleeing clear, the fight return, then the role's next state, whose handler runs on a later
    /// turn (ADR-0574).</summary>
    private void DispatchIdle(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        creature.Fleeing = false;
        if (Combat.FightReturnRules.TryReturn(context, creature))
        {
            return;
        }

        int destination;
        if (creature.OwnerPlayerId == PlayerIds.Neutral)
        {
            creature.StateDeadlineTick = context.Tick.Value + NothingToDoTicks;
            destination = NeutralIdleState;
        }
        else
        {
            destination = ((definition.Flags & CreatureFlags.IsHorny) == CreatureFlags.IsHorny) ? HornyIdleState : IdleChooserState;
        }
        // One handler per turn; the selected controller runs on a later turn.
        CreatureStateMachine.TrySetState(context.Hooks, creature, destination, context.Tick.Value);
    }

    /// <summary>The dispatcher's choosers (<c>0x00477163</c> to <c>0x0047725B</c>), asked from every state on every turn
    /// that no need was served: the angry one, and when it fails or the creature is only unhappy, the unhappy one.</summary>
    /// <remarks>Ours asks neither for a creature in the hand. DK2's angry chooser refuses it (<c>0x004784D0</c>); its
    /// unhappy one goes on to moves that <c>SetState</c> refuses (Q2617).</remarks>
    internal bool TryChooseByMood(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        CreatureMood mood = CreatureAngerRules.MoodOf(definition, creature);
        if (mood == CreatureMood.Content || NeedRules.InNeedGroup(creature) || HandRules.IsHeld(creature)
            || !NeedRules.MindsItsNeeds(context.World, definition, creature))
        {
            return false;
        }

        return (mood == CreatureMood.Angry && TryChooseDispatchedMood(context, creature, definition, CreatureMood.Angry))
            || TryChooseDispatchedMood(context, creature, definition, CreatureMood.Unhappy);
    }

    private bool TryChooseDispatchedMood(
        SimulationContext context, CreatureState creature, CreatureDef definition, CreatureMood mood)
    {
        long now = context.Tick.Value;
        long stamp = Math.Max(1, now); // 0 is "never"; DK2's first turn is 1
        long last = mood == CreatureMood.Angry ? creature.LastAngryChoiceTick : creature.LastUnhappyChoiceTick;
        if (last != 0 && now - last < JobRules.ReselectionGateTicks)
        {
            return false;
        }

        if (LairSeeker.TryGoForALair(context, SystemName, creature, definition))
        {
            // The unhappy lair arm also writes the angry timestamp in the original.
            creature.LastAngryChoiceTick = stamp;
            return true;
        }

        CreatureAngerRules.CumulativeRanges(JobRules.TableFor(definition, mood), _ranges);
        int roll = CreatureAngerRules.RollPercent(context.Rng);
        for (int i = 0; i < _ranges.Count; i++)
        {
            (JobType job, int low, int high) = _ranges[i];
            if (job != JobType.None && low <= roll && roll <= high && TryStart(job))
            {
                return Accepted(_ranges[i].Job);
            }
        }
        for (int i = 0; i < _ranges.Count; i++)
        {
            if (_ranges[i].Job != JobType.None && TryStart(_ranges[i].Job))
            {
                return Accepted(_ranges[i].Job);
            }
        }

        return false;

        bool TryStart(JobType job)
        {
            return job is JobType.Leave or JobType.Rebel
            ? _moodJobs.TryStartMoodJob(context, definition, creature, job)
            : TryTake(context, creature, definition, job, roll, "mood_dispatch", report: false);
        }

        bool Accepted(JobType job)
        {
            creature.TortureTargetTile = -1; // a torturer called away leaves its victim's tile

            if (mood == CreatureMood.Angry)
            {
                creature.LastAngryChoiceTick = stamp;
                context.Emit(SystemName, "creature_angry",
                    $"creature={creature.Id} type={definition.Name} player={creature.OwnerPlayerId} roll={roll} chose={job} result=started " +
                    $"from=[{string.Join(",", definition.AngryJobs.Select(j => $"{j.Job}:{j.ChancePercent}%"))}]");
            }
            else
            {
                creature.LastUnhappyChoiceTick = stamp;
            }

            return true;
        }
    }
}
