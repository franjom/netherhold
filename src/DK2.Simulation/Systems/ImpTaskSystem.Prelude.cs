// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;

namespace DK2.Simulation.Systems;

public sealed partial class ImpTaskSystem
{
    private ICreatureUpdateStep? _prelude;

    private readonly LooseThings _loose = new LooseThings();

    /// <summary>A worker's block at the head of the creature update (<c>0x0048904E</c>), in any state: the claim on the
    /// way, then the gold underfoot. Before the hand's landing, the timed effects and the action.</summary>
    public ICreatureUpdateStep Prelude
    {
        get
        {
            return _prelude ??= new WorkerPrelude(this);
        }
    }

    internal sealed class WorkerPrelude : ICreatureUpdateStep
    {
        private readonly ImpTaskSystem _owner;

        public WorkerPrelude(ImpTaskSystem owner)
        {
            _owner = owner;
        }

        public string Name
        {
            get
            {
                return "WorkerPrelude";
            }
        }

        public void Execute(SimulationContext context)
        {
            CreatureUpdateSystem.RunAlone(context, this);
        }

        public void BeginTurn(SimulationContext context)
        {
            _owner._loose.Begin(context.World);
        }

        public void Update(SimulationContext context, CreatureState creature)
        {
            CreatureDef definition = context.Database.CreatureById(creature.CreatureTypeId);
            if (WalkOverGoldSystem.IsWorkerArm(context.World, definition, creature)
                && !CreatureDeathRules.IsCorpse(creature) && context.World.Contains(creature.Tile))
            {
                _owner.RunWorkerPrelude(context, creature, definition);
            }
        }
    }

    private void RunWorkerPrelude(SimulationContext context, CreatureState creature, CreatureDef definition)
    {
        if (CreatureStateMachine.HasState(creature)
            && NeedRules.ResolvedCategory(creature) == CreatureStateCategory.WorkerJob
            && creature.CarriedObjectId < 0 && creature.CarriedCreatureId < 0)
        {
            using (context.Profiler.Scope(SimulationMarkers.ImpClaimOnTheWay))
            {
                if (TryClaimOnTheWay(context, creature, definition))
                {
                    context.WorkerPreludeClaimedThisTick.Add(creature);
                }
            }
        }

        PickUpGoldInPassing(context, creature, definition);
    }
}
