// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

namespace DK2.Simulation.Systems;

/// <summary>The systems the game runs, in the order it runs them: the one declaration
/// of that order (ADR-0013). Order is behaviour, so each entry says why it sits where
/// it does. DK2's frame runs things, then every room's tick, then the players
/// (docs/research/binary-census.md section 2); <see cref="RoomTicks"/> keeps that slot (ADR-0479).</summary>
/// <remarks>The phases only name stretches of the one sequence; <see cref="Default"/> runs them
/// back to back, and a system that moves between phases moves in the order too.</remarks>
public static class SimulationSystems
{
    /// <param name="storedPickups">Execute recorded pick-ups as DK2's stored-command path does, without the
    /// cursor's permission (<see cref="HandSystem.StoredCommandPickups"/>, ADR-0616). Off for play.</param>
    public static ISimulationSystem[] Default(bool storedPickups = false)
    {
        return [
        .. Commands(storedPickups),
        .. RoomLifecycle(),
        .. KeeperActions(),
        .. ThingPass(),
        .. Work(),
        .. RoomTicks(),
        .. PlayerFrame(),
        .. Needs(),
        .. Verdict(),
    ];
    }

    /// <summary>The player's own hand and marks, before anything moves.</summary>
    private static ISimulationSystem[] Commands(bool storedPickups)
    {
        return [
        // Hand first: one being lifted this tick takes no step, and one dropped onto
        // marked work starts on it at once (ADR-0062).
        new HandSystem { StoredCommandPickups = storedPickups, LandsInCreatureUpdate = true, CompletesInPlayerFrame = true },
        new RescuePrioritySystem(), // command-driven casualty marks before worker selection (ADR-0261)
        // A picked Special changes levels before this tick's movement and combat.
        new SpecialSystem(),
    ];
    }

    /// <summary>Tiles marked, rooms sold and built, and everything that follows a room's shape.</summary>
    private static ISimulationSystem[] RoomLifecycle()
    {
        return [
        // A tile marked on tick N is marked for all of N; sell before build, so one
        // room can pay for another on one tick; build after tag, so both land as room.
        new TileTagSystem(),
        new RoomSellSystem(),
        new ThingSaleSystem(), // the hand's press on a door or trap in sell mode
        new RoomBuildSystem(),
        new BlueprintSystem(),
        new LevelPlacedCreatureSystem(), // the first tick's landings, once the rooms stand furnished
        // Persistent Temple histories follow the derived room's anchor after all
        // room mutations for this tick have settled (ADR-0149).
        new TempleSacrificeSystem(),
        // Graveyard decomposition tallies use the same persistent room identity.
        new GraveyardSystem(),
        new CasinoLeverSystem(), // the owner's lever command, with the frame's actions (0x00513E50)
        new PrisonSwitchSystem(), // the owner's Prison switch, with the frame's actions (0x00514280)
    ];
    }

    /// <summary>Pacts, doors, spells and possession: what a keeper does to the world this tick.</summary>
    private static ISimulationSystem[] KeeperActions()
    {
        return [
        // Alliances before doors: a door opens for an ally, so a pact made this tick is
        // honoured on the tick it was made.
        new AllianceSystem(),
        // Doors open and close before anyone routes across them this tick.
        new DoorSystem(),
        new KeeperSpellSystem(),
        new CreateImpCastSystem(), // before the thing pass: its shot makes the imp this turn (ADR-0635)
        new PossessionSystem(),
        new HostClockSystem(), // 0x0050A788: the Saturday-night flag, between the actions and the creatures
    ];
    }

    /// <summary>DK2's thing pass: creatures, shots, objects, traps, doors and action points, then
    /// the second walk that removes whatever died.</summary>
    private static ISimulationSystem[] ThingPass()
    {
        return [
        new FootprintSystem(),
        CreatureUpdate(),
        new CollapseSystem(), // a creature the sweep's blows felled (0x004B2FB5 collapses in the damage call)
        // Shots are list 1, after the creatures (0).
        new ShotSystem(),
        new CollapseSystem(), // and one a shot felled, before the objects draw
        new BoulderSystem(), // objects (list 2) after shots (1), before traps (3)
        new ObjectMovementSystem(),
        // ObjectMovement steps Eggs and Coops with the birds; this retains only synthetic-data hatching.
        // The room walk lays afterwards (ADR-0634). A struck object's state 18 runs in ObjectMovement's pass (Q803).
        new HatcherySystem(lays: false, stepObjects: false),
        new TrapSystem(), // after the shots, as DK2's class lists run shots (1) before traps (3)
        new CollapseSystem(), // boulders and traps
        new DoorHealthSystem(), // doors (4), including deaths caused by this turn's shots and traps
        new ActionPointTriggerSystem(), // list 5, after creature work and before the player frame
        new DeadBodySystem(), // list 6, the bodies: sinking and the lifetime, between the action points and the generators
        new EffectGeneratorSystem(), // list 7, the last of the thing pass's update walk (ADR-0648)
        // The thing pass's second walk: whatever is dead now is removed this turn (0x004B7830).
        new CreatureRemovalSystem(),
        new HeartDestructionSystem(), // object class 2's cleanup, after creature class 0's removal
        new LibraryBookRemovalSystem(),
        new TrapRemovalSystem(),
        new DoorRemovalSystem(),
        new ReaperRemovalSystem(),
        new DeadBodyRemovalSystem(), // list 6, after the classes before it: the bodies whose time is out
        // The Call to Arms flag is an object the shot puts down; its recall, release and the
        // heeding states run in the thing update, before the payment that keeps it (ADR-0279).
        // Ours after the whole creature list, not in each creature's update: Call to Arms' heeding
        // states and state 96.
        new CallToArmsSystem(),
        new ChickenSystem(), // state 96: the walk to the Hatchery or the wander (keeper-spell-inferno-chicken.md §3)
    ];
    }

    /// <summary>One creature's whole update before the next one's, newest first (<c>0x004B7830</c>,
    /// ADR-0554): the fight scan, the dispatcher's needs routine and mood chooser, the state handler,
    /// then the steering step (<c>0x00488930</c>, <c>0x00476FC0</c>); an imp's walk step is in its handler.</summary>
    private static CreatureUpdateSystem CreatureUpdate()
    {
        var combat = new CombatSystem();
        var workers = new ImpTaskSystem();
        var status = new CreatureStatusSystem();
        var eat = new CreatureEatSystem();
        var sleep = new CreatureSleepSystem();
        var pay = new PaydaySystem();
        var anger = new CreatureAngerSystem();
        var jobs = new CreatureJobSystem();
        return new CreatureUpdateSystem(
            workers.Prelude, // 0x0048904E: a worker's claim on the way and the gold underfoot, before all else
            new WalkOverGoldSystem(), // 0x00489246: every other creature's gold and chickens underfoot
            status, // 0x0048957D: timed effects before this creature's action and fight
            combat, // the action runner, the fight scan and the fear radiation
            new PreviousPositionStep(), // 0x00489FE6: the position into +0xF6, before the dispatcher
            new CreatureExperienceSystem(), // 00476FC0 category update, before needs and the state handler
            new TravelArrivalSystem(), // the travel states' progress-1.0 stop, ahead of every handler (Q724)
            new NeutralAdoptionSystem(), // the neutral player's branch in place of the needs routine (0x004790A0)
            // Need anger, the needs routine (creature-needs-routine.md) and the mood choosers, of the systems below.
            new CreatureNeedsSystem(eat, sleep, pay, anger, jobs),
            new LavaEscapeStep(), // states 243 and 244: off the lava (Q1963)
            new GraveyardRiseStep(), // state 198: a raised Vampire (Q1085)
            new StunStarterStep(), // state 209: an Imp the Stun Imps special hit (Q1308)
            new SaturdayDanceStep(), // state 158 (Q571)
            new SlapReactionStep(), // states 67, 77 and 120: the slap's recoil (Q1801)
            // The state handlers. A creature holds one state, so their order among themselves is
            // only which system owns it. A creature the scan engaged runs its fight state now (ADR-0555).
            eat,
            sleep,
            pay, // its clock, before the first creature (0x0050A7BE): credited and set off this tick
            anger, // a leaver's states
            combat.States, // the combat states, then the trap reveal (0x0048A0B4)
            status.Recovery, // 255, 256 and 257, after the scan like every handler
            new TremorCreatureSystem(), // recovery handler; world Tremor runs after the entity pass
            new ReaperSystem(),
            new FinaleSystem(), // the finale Reaper's states 228-234; the fireworks after the last creature
            new CombatPitSystem(), // the pit's states (ADR-0213)
            new JackInTheBoxSystem(), // state 273 and the travel toll
            new CasinoJackpotSystem(), // the drunk timer, a winner's deadline and its states 152, 155-157 (ADR-0396)
            new PrisonerSystem(), // category 14's drain and the captive's states 114-126
            new TortureSystem(), // category 15 and device states, between the common action poll and final art advance
            new HeroSystem(), // a hero's standing job and its party walk, instead of the choosers (ADR-0216)
            jobs, // a non-worker's jobs and its happy chooser
            new PossessionCarryStep(), // 247-249: a worker in a possessed creature's arms, thrown, landed
            new MovementDustSystem(), // foot dust for last tick's crossing onto dirt, before the mover (ADR-0477)
            new SeenOnExploredGroundStep(), // 0x0048A17D: the same crossing, after the trap reveal
            new CreatureMovementSystem(),
            // A worker's handler after the mover: DK2 steps an imp inside its walk state's handler,
            // before that handler's arrival test (0x00470C80), and the steering step skips imps.
            // Each worker resolves its queued work before the next.
            workers,
            // The creature update's carrying steps (0x0048A4AE): after every state handler and the mover, the
            // carried thing takes the carrier's point in any state, then the carrying sound.
            new CarriedThingAttachSystem(),
            new CarriedThingSoundSystem(),
            new TerrainHealthStep(), // 0x0048A674: lava, water and the Hero Lair, on the tile the update began on
            new FogOfWarSystem(), // 0x0048A817: this creature's own sight, after its terrain step and before its last countdown (Q1702)
            new MakeUnhappySystem()); // 0x0048AAAF: the update's last countdown
    }

    /// <summary>Tile work queued this tick and not yet resolved.</summary>
    private static ISimulationSystem[] Work()
    {
        return [
        // Each worker resolved its own work in its update; this drains any other orders.
        new TileWorkSystem(),
    ];
    }

    /// <summary>DK2's room ticks (<c>0x004EC450</c>): one walk over every room, newest first and all types
    /// together, each room's handler, border step and health step before the next room's
    /// (<see cref="RoomTickSystem"/>), after the creatures and before the players (ADR-0479, ADR-0634).
    /// The steps are in the order one room takes them; a room's type picks its handler. The Hatchery's
    /// laying is in the walk, its eggs' and coops' object steps are in the thing pass. The Dungeon
    /// Heart handler (<c>0x004D9A60</c>) is in the walk whole; the player frame's tail it shares a system with
    /// stays at the tick's end.</summary>
    private static ISimulationSystem[] RoomTicks()
    {
        return [
        new RoomTickSystem(
            new StoreSweepSystem(), // the Treasury's handler and the Heart's: loose gold goes in every 16th turn
            new HeartDefenceSystem(), // the heart update's tail: its owner's creatures run to an intruder (0x004D9690)
            new HeartFrameStep(), // the rest of the Heart's handler (0x004D9A60): the opening, regeneration and ruin
            new CasinoSystem(), // the Casino's handler: the party, and the gold settled at the lever every four seconds (ADR-0188)
            new PortalSystem(), // the Portal's handler
            new HatcheryLayStep(), // the Hatchery's handler, its egg (0x004DE0A0), and the coops ours places in its stead
            new HatedCompanySystem(), // the Library, Training Room, Guard Room and Workshop handlers' shared step
            new WorkshopTimerSystem(), // the Workshop handler's four effect timers, which draw the world stream (workshop-timers.md)
            new CombatPitRoomStep(),
            new PrisonDoorStep(), // the Prison's handler: the door's auto-close (0x004E2AC0)
            new RoomBorderFlameSystem(), // the room tick's border flames (0x004E7CD0), before its health step
            new RoomHealthSystem(), // the room tick's health step (0x004E4B00)
            // The Wooden Bridge's handler (0x004D5FA0): last, as its sale ends the room the two steps above would tick.
            new BridgeBurnStep()),
    ];
    }

    /// <summary>DK2's player frame: mana, imps and research, after every change of ownership this
    /// tick and after the room ticks.</summary>
    private static ISimulationSystem[] PlayerFrame()
    {
        return [
        // The removal countdown reads the stamp and the mana of the last payment before this
        // tick's payment, as DK2's thing update precedes its player update (ADR-0277).
        new PlayerTriggerSystem(), // player root before the player's counters and mana
        new SaturdayDanceKickSystem(), // 0x004B9B36, before the frame's messages
        new PlayerNotificationSystem(), // 0x004B9F19, before the frame's mana (0x004BB586)
        new ManaRemovalSystem(),
        new RatSpawnSystem(),
        // Mana after all ownership changes, so a tile claimed on N pays on N; a lair built
        // on N attracts on N. The free imp next, in the same player update.
        new ManaSystem(),
        new ImpSupplySystem(),
        new SpellRechargeSystem(), // the keeper frame's spell walk, right before its hand (0x004BB592)
        new HandActionSystem(), // timed hand insertion after creatures, before construction (0x004BB60D)
        new RoomBuildWaveSystem(), // keeper frame after mana, before its research chooser (0x004BB614)
        new RoomSellWaveSystem(), // the sell wave 0x004C7160, right after the build wave in the keeper frame
        new ResearchSystem(), // the same player frame chooses a research target when it has none
        new ManufactureDecaySystem(), // the player update's manufacture loss (0x004C3340, ADR-0203)
    ];
    }

    /// <summary>The hatchery's laying, health, and a prisoner's lot. The needs routine itself runs
    /// in each creature's update (<see cref="ThingPass"/>).</summary>
    private static ISimulationSystem[] Needs()
    {
        return [
        new ObjectReactionSystem(), // the casino lever's 48/49 only, still outside the object pass (residual, Q803)

        // Health, prison: one asleep this tick heals this second; health settles damage before
        // death is checked; the health system skips prisoners, so exactly one system settles a
        // prisoner's second (ADR-0064).
        new CreatureHealthSystem(),

        new PrisonSystem(),
        new RescueSystem(), // an ally freed from an enemy's device: 134 (ADR-0201)
    ];
    }

    /// <summary>The level's verdict, then the world's own records.</summary>
    private static ISimulationSystem[] Verdict()
    {
        return [
        new DungeonHeartSystem(frames: false), // verdict is the last thing DK2's player frame does
        new NeutralAmbientEffectSystem(), // the neutral player's frame, after the keepers' in the active list (ADR-0646)
        new TremorSystem(), // world records after the entity and player passes
    ];
    }
}
