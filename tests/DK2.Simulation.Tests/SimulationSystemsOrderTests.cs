// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The one declared order of the systems (ADR-0013), pinned: grouping them into phases, or
/// moving one, must be a decision this test is changed for, never a side effect.</summary>
public class SimulationSystemsOrderTests
{
    [Fact]
    public void TheDefaultSystemsRunInTheirDeclaredOrder()
    {
        string[] expected =
        [
            "HandSystem",
            "RescuePrioritySystem",
            "SpecialSystem",
            "TileTagSystem",
            "RoomSellSystem",
            "ThingSaleSystem",
            "RoomBuildSystem",
            "BlueprintSystem",
            "LevelPlacedCreatureSystem",
            "TempleSacrificeSystem",
            "GraveyardSystem",
            "CasinoLeverSystem",
            "PrisonSwitchSystem",
            "AllianceSystem",
            "DoorSystem",
            "KeeperSpellSystem",
            "CreateImpCastSystem",
            "PossessionSystem",
            "HostClockSystem",
            "FootprintSystem",
            "CreatureUpdateSystem",
            "CreatureUpdateSystem/WorkerPrelude", // 0x0048904E: the gold underfoot before all else (Q1962)
            "CreatureUpdateSystem/WalkOverGoldSystem",
            "CreatureUpdateSystem/CreatureStatusSystem",
            "CreatureUpdateSystem/CombatSystem",
            "CreatureUpdateSystem/PreviousPositionStep",
            "CreatureUpdateSystem/CreatureExperienceSystem",
            "CreatureUpdateSystem/TravelArrivalSystem",
            "CreatureUpdateSystem/NeutralAdoptionSystem",
            "CreatureUpdateSystem/CreatureNeedsSystem",
            "CreatureUpdateSystem/LavaEscapeStep",
            "CreatureUpdateSystem/GraveyardRiseStep",
            "CreatureUpdateSystem/StunStarterStep",
            "CreatureUpdateSystem/SaturdayDanceStep",
            "CreatureUpdateSystem/SlapReactionStep",
            "CreatureUpdateSystem/CreatureEatSystem",
            "CreatureUpdateSystem/CreatureSleepSystem",
            "CreatureUpdateSystem/PaydaySystem",
            "CreatureUpdateSystem/CreatureAngerSystem",
            "CreatureUpdateSystem/StateHandlers",
            "CreatureUpdateSystem/RecoveryStep", // the stun states 255-257, after the fight scan.
            "CreatureUpdateSystem/TremorCreatureSystem",
            "CreatureUpdateSystem/ReaperSystem",
            "CreatureUpdateSystem/FinaleSystem",
            "CreatureUpdateSystem/CombatPitSystem",
            "CreatureUpdateSystem/JackInTheBoxSystem",
            "CreatureUpdateSystem/CasinoJackpotSystem",
            "CreatureUpdateSystem/PrisonerSystem",
            "CreatureUpdateSystem/TortureSystem",
            "CreatureUpdateSystem/HeroSystem",
            "CreatureUpdateSystem/CreatureJobSystem",
            "CreatureUpdateSystem/PossessionCarryStep",
            "CreatureUpdateSystem/MovementDustSystem",
            "CreatureUpdateSystem/SeenOnExploredGroundStep",
            "CreatureUpdateSystem/CreatureMovementSystem",
            "CreatureUpdateSystem/ImpTaskSystem",
            "CreatureUpdateSystem/CarriedThingAttachSystem",
            "CreatureUpdateSystem/CarriedThingSoundSystem",
            "CreatureUpdateSystem/TerrainHealthStep",
            "CreatureUpdateSystem/FogOfWarSystem", // Q1702: sight follows terrain, before the last countdown.
            "CreatureUpdateSystem/MakeUnhappySystem",
            "CollapseSystem",
            "ShotSystem",
            "CollapseSystem",
            "BoulderSystem",
            "ObjectMovementSystem",
            "HatcherySystem",
            "TrapSystem",
            "CollapseSystem",
            "DoorHealthSystem",
            "ActionPointTriggerSystem",
            "DeadBodySystem",
            "EffectGeneratorSystem",
            "CreatureRemovalSystem",
            "HeartDestructionSystem",
            "LibraryBookRemovalSystem",
            "TrapRemovalSystem",
            "DoorRemovalSystem",
            "ReaperRemovalSystem",
            "DeadBodyRemovalSystem",
            "CallToArmsSystem",
            "ChickenSystem",
            "TileWorkSystem",
            "RoomTickSystem",
            "RoomTickSystem/StoreSweepSystem",
            "RoomTickSystem/HeartDefenceSystem",
            "RoomTickSystem/HeartFrameStep",
            "RoomTickSystem/CasinoSystem",
            "RoomTickSystem/PortalSystem",
            "RoomTickSystem/HatcheryLayStep",
            "RoomTickSystem/HatedCompanySystem",
            "RoomTickSystem/WorkshopTimerSystem",
            "RoomTickSystem/CombatPitRoomStep",
            "RoomTickSystem/PrisonDoorStep",
            "RoomTickSystem/RoomBorderFlameSystem",
            "RoomTickSystem/RoomHealthSystem",
            "RoomTickSystem/BridgeBurnStep",
            "PlayerTriggerSystem",
            "SaturdayDanceKickSystem",
            "PlayerNotificationSystem",
            "ManaRemovalSystem",
            "RatSpawnSystem",
            "ManaSystem",
            "ImpSupplySystem",
            "SpellRechargeSystem",
            "HandActionSystem",
            "RoomBuildWaveSystem",
            "RoomSellWaveSystem",
            "ResearchSystem",
            "ManufactureDecaySystem",
            "ObjectReactionSystem",
            "CreatureHealthSystem",
            "PrisonSystem",
            "RescueSystem",
            "DungeonHeartSystem",
            "NeutralAmbientEffectSystem",
            "TremorSystem",
        ];

        Assert.Equal(expected, SimulationSystems.Default().SelectMany(Names).ToArray());

        // A composite's steps follow it, in the order each creature takes them.
        static IEnumerable<string> Names(ISimulationSystem system)
        {
            string name = system.GetType().Name;
            yield return name;
            if (system is CreatureUpdateSystem update)
            {
                foreach (ICreatureUpdateStep step in update.Steps)
                {
                    yield return $"{name}/{step.GetType().Name}";
                }
            }

            if (system is RoomTickSystem rooms)
            {
                foreach (IRoomTickStep step in rooms.Steps)
                {
                    yield return $"{name}/{step.GetType().Name}";
                }
            }
        }
    }
}
