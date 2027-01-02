// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.Simulation;

/// <summary>What a creature is currently doing.</summary>
/// <remarks>Not DK2's own creature state machine, which is much larger; reconstructing it
/// is a later job (Q2, Q7, docs/research/creature-state-table.md). Several
/// members fold two or three of the original's states into one, which is said
/// where it happens.</remarks>
public enum CreatureActivity
{
    /// <summary>Standing still, waiting to re-evaluate what to do.</summary>
    Idle = 0,

    /// <summary>Walking towards a tile it intends to work on.</summary>
    MovingToJob = 1,

    /// <summary>Standing next to its target tile, applying work to it.</summary>
    Working = 2,

    /// <summary>Carrying gold to somewhere its keeper can keep it. A state rather than a
    /// <c>JobPriority</c> because it is the tail of a mining job, not a job an
    /// imp chooses (Q31, ADR-0018).</summary>
    DeliveringGold = 3,

    /// <summary>Walking to its own bed in a lair, to sleep in it.</summary>
    GoingToSleep = 4,

    /// <summary>Asleep in its own bed — the only state in which a lair heals a creature
    /// (ADR-0049, CONFIRMED by the owner).</summary>
    Sleeping = 5,

    /// <summary>Collapsed at zero health, lying on the ground, not yet dead: DK2's
    /// <c>CreatureDyingStateDurationSeconds</c> (60) window, which ends in
    /// rescue or death (ADR-0051, CONFIRMED by the owner).
    /// <para>Does nothing at all — no moving, working, sleeping, regenerating or
    /// growing hungry — but keeps its bed, because the way out is an imp
    /// carrying it back to that bed (docs/research/creature-death.md).</para></summary>
    Dying = 6,

    /// <summary>Walking out of the dungeon for good, having drawn <c>Leave</c> from its
    /// angry job table: to the nearest available portal, so a keeper whose
    /// portal is unreachable keeps a creature that wanted to go (Q116, CONFIRMED
    /// by the owner 2026-09-04; docs/research/portals.md).
    /// <para>A leaver has given up its bed, will not claim another, and is
    /// skipped by <see cref="Systems.CreatureSleepSystem"/> entirely.</para></summary>
    Leaving = 7,

    /// <summary>Walking to a pile of gold lying on the floor, to pick it up. Fetching
    /// floor gold outranks marked excavation, which had been the top of the
    /// priority order since ADR-0018 (Q141, CONFIRMED by the owner 2026-09-05;
    /// docs/research/gold-on-the-floor.md).
    /// <para>Only the walk and the pick-up; carrying it home is
    /// <see cref="DeliveringGold"/> whatever put the gold in the hands.</para></summary>
    FetchingGold = 8,

    /// <summary>Walking to a lair to put a bed down, and the state every non-worker
    /// enters first. Unlike <see cref="GoingToSleep"/> it walks to a
    /// <i>room</i>, chosen by distance, and picks the tile on arrival,
    /// reserving nothing — so two creatures may head for the same room and one
    /// may find it full (ADR-0060, docs/research/lair-acquisition.md §4, §5).
    /// <para>Ends with a bed placed — sleeping at once below
    /// <c>CreatureSleepsWhenBelowPercentHealth</c>, idle otherwise — or with
    /// nothing, and then retries at the next idle decision.</para></summary>
    SeekingLair = 9,

    /// <summary>Dead and lying on the floor as a corpse, for
    /// <c>DeadBodyDiesAfterSeconds</c> (60): an imp may carry it to a graveyard
    /// inside that window, and it disappears if nobody does (Q99, CONFIRMED by
    /// the owner 2026-09-04). Only records carrying
    /// <see cref="Data.Model.CreatureFlags.GenerateDeadBody"/> reach this state;
    /// an Imp dies at once, and so does a Vampire, which reincarnates.
    /// <para>None of the 145 OBJECTS records is a corpse (docs/research/objects.md §4).
    /// DK2 makes it a <c>CDeadBody</c> thing; ours keeps the creature, holding no state
    /// id (ADR-0206).</para></summary>
    Dead = 10,

    /// <summary>Walking to a body — collapsed or dead — in order to pick it up. DK2's
    /// imp task kinds 13 and 12.</summary>
    FetchingBody = 11,

    /// <summary>Carrying a body to where it has to go: a collapsed creature to its own
    /// bed, a corpse to a graveyard (<see cref="CarryRules"/>). Distinct from
    /// <see cref="DeliveringGold"/> because a body is a creature still running
    /// its own clock, and what happens on arrival depends on which clock it is.</summary>
    CarryingBody = 12,

    /// <summary>Standing in somebody else's prison, losing health — the far end of DK2's imp task
    /// kind 13, and put here only by an imp (CONFIRMED, owner 2026-09-05). The holding keeper's
    /// hand may lift it out, the one case where the Hand of Evil touches a creature its keeper does
    /// not own (<see cref="HandRules.CanPickUp"/>). Rules, rates and what is unbuilt:
    /// <see cref="PrisonRules"/>, docs/research/prison.md.</summary>
    Imprisoned = 13,

    /// <summary>Walking to a loose object in order to pick it up — DK2's imp task
    /// kind 8.</summary>
    FetchingObject = 14,

    /// <summary>Carrying a loose object to the room it belongs in
    /// (<see cref="ObjectCarryRules"/>). Distinct from
    /// <see cref="CarryingBody"/> because DK2 keeps two slots side by side in
    /// its creature record: <c>CarryingId</c> for a thing, <c>DraggingId</c> for
    /// a creature.</summary>
    CarryingObject = 15,

    /// <summary>Walking to a hatchery, because it is hungry — to a room, not to a bird.
    /// <para>The original picks the nearest reachable hatchery of the creature's
    /// own keeper and looks for a chicken only once standing in it, so an empty
    /// hatchery leaves the creature standing in it, hungry, asking again a
    /// second later (docs/research/eating.md; <see cref="EatingRules"/>).</para></summary>
    SeekingFood = 16,

    /// <summary>Walking to one particular chicken it has picked out, inside the hatchery
    /// it is standing in.
    /// <para>Nothing is reserved: the chosen bird's id lives on the creature and
    /// nowhere else, so two hungry creatures may pick the same one and the
    /// second to arrive finds it gone and looks again (Q172, CONFIRMED by the
    /// owner).</para></summary>
    FetchingChicken = 17,

    /// <summary>Walking to a treasury to collect wages, and taking them off the floor on
    /// arrival — the original's states 187 (choose a room and walk), 188 (notice
    /// arrival, re-check the room) and 189 (take the gold) folded into one
    /// (ADR-0078, docs/research/payday.md).
    /// <para>The wage is credited before the walk, so a creature that never
    /// reaches a treasury stays owed rather than losing it.</para></summary>
    SeekingWages = 18,

    /// <summary>Walking to the room a job is done in — the non-worker's equivalent of
    /// <see cref="MovingToJob"/>, which belongs to workers and the tile-work
    /// loop (ADR-0082).
    /// <para>Which room is <see cref="JobRules.RoomFor"/>; the walk is the
    /// hatchery walk exactly — nearest room of that type belonging to this
    /// creature's own keeper, first reachable one wins.</para></summary>
    GoingToJob = 19,

    /// <summary>Standing in the room, doing the job in
    /// <see cref="CreatureState.CurrentJob"/> — one state where DK2 has one per
    /// job (0x35 research, 0x3f the workshop, 0x61 guarding, 0x65 the temple,
    /// 0x6c training, 0x91 the casino, 0x55 sulking in a lair).
    /// <para>Three jobs act here: Praying (ADR-0081, the only source in the game
    /// that drains an anger bucket it did not fill), Train and Research. Not
    /// implemented: guarding, the workshop and the casino — a creature at those
    /// stands in the room, which is still a second it is not idle and not taking
    /// <c>AngerNoWork</c>.</para></summary>
    AtWork = 20,

    /// <summary>Engaged with an enemy — DK2's states 199 and 200, "engaging in battle", which
    /// a creature enters by acquiring a target and never by being told to fight
    /// (docs/research/combat-acquisition.md). What it does in the state — approach, swing,
    /// flee — is <c>spFighting</c> (docs/research/combat-fight-state.md).</summary>
    Fighting = 21,

    /// <summary>DK2's state 203, "fleeing": backing off from its attacker for <see cref="BackOffTimer"/>
    /// ticks, then running (docs/research/combat-fear.md §4).</summary>
    Fleeing = 22,

    /// <summary>DK2's state 6 on the way to 202: running to the withdraw destination — lair, heart,
    /// a room or a nearby tile — and idle on arrival (docs/research/combat-fear.md §5).</summary>
    Withdrawing = 23,

    /// <summary>DK2's state 6 on the way to 251: a Scout running to its nearest room to raise the
    /// alarm; on arrival that room's creatures are sent at the threat (combat-alarm.md §3).</summary>
    RaisingAlarm = 24,

    /// <summary>DK2's state 6 on the way to 254, "reporting danger": a creature sent by the alarm
    /// running to the threat's position, then standing thirty ticks there looking for a fight
    /// (combat-alarm.md §4).</summary>
    Reporting = 25,

    /// <summary>Standing frozen — DK2's state 218, whose handler stands while the word
    /// <see cref="CreatureState.FrozenTicks"/> runs and then goes idle (creature-status-effects.md §2).</summary>
    Frozen = 26,

    /// <summary>Stunned by Lightning or the Reaper Fireball — DK2's state 255, standing for
    /// <c>StunDuration</c> (<see cref="CreatureState.StunTicks"/>) at double damage, then idle.</summary>
    Stunned = 27,

    /// <summary>The victory pause — DK2's state 260 with action 55, one animation instance after a
    /// kill, its length <see cref="Combat.VictoryRules.PauseTicks"/> (combat-approach-and-victory.md §7, Q376).</summary>
    Celebrating = 28,

    /// <summary>Walking to a nearby corpse to celebrate over it — DK2's state 6 resuming in 259, taken
    /// by <c>NeedBodyForFightIdle</c> creatures (combat-approach-and-victory.md §5—§6).</summary>
    GoingToBody = 29,

    /// <summary>A captive strapped to a torture device in its keeper's Torture Chamber: DK2's
    /// states 130 and 131, category 15 (ADR-0193, <see cref="TortureRules"/>). It stays that
    /// keeper's captive, so everything that leaves a prisoner alone leaves it alone too.</summary>
    BeingTortured = 30,

    /// <summary>Freeing an ally from an enemy's torture device: DK2's state 134 and its walk
    /// (ADR-0201, <see cref="RescueRules"/>).</summary>
    Rescuing = 31,

    /// <summary>In a Combat Pit: DK2's states 137 through 141 and 139's walks, category 16
    /// (ADR-0213, <see cref="CombatPitRules"/>). The fight itself is <see cref="Fighting"/>.</summary>
    PitFighting = 32,

    /// <summary>Heeding its keeper's Call to Arms: states 190 to 192 and the walks resuming them
    /// (<see cref="CallToArmsRules"/>).</summary>
    HeedingCallToArms = 33,

    /// <summary>State 75, the hand's preparation (<see cref="HandRules.PreparationState"/>): entered
    /// before the hand's capacity is tested, and inert while it lasts.</summary>
    BeingLifted = 34,

    /// <summary>A chicken: DK2's state 96 (<see cref="ChickenRules.ChickenState"/>), entered by the
    /// Chicken spell's process. It walks to its own keeper's nearest Hatchery or wanders a tile at a
    /// time; the timer <see cref="CreatureState.ChickenTicks"/>, not this state, keeps it out of
    /// fights (keeper-spell-inferno-chicken.md §3).</summary>
    Chicken = 35,

    /// <summary>A Jack In The Box's Jack: DK2's state 273 (<see cref="JackInTheBoxRules.SpringState"/>),
    /// walking to its victim's keeper's heart and wearing out on the way (jack-in-the-box.md).</summary>
    JackInTheBox = 36,

    /// <summary>A reachable original state whose handler remains unbuilt. This boundary
    /// prevents substituting ordinary keeper job selection; it does not simulate that handler.</summary>
    UnbuiltHandler = 37,
    ReaperArriving = 38,

    /// <summary>A Casino jackpot's winner: its celebration (152) and the walk to collect (155–157).</summary>
    CollectingWinnings = 39,

    /// <summary>The slap's reaction: 67 in its keeper's Workshop, 120 in its keeper's Prison, 77
    /// anywhere else (<see cref="SlapRules"/>).</summary>
    Slapped = 40,

    /// <summary>Following the possessed creature: state 246 and its walks (<see cref="PossessionRules.Follow"/>).</summary>
    Following = 41,

    /// <summary>Hidden party arrival before state269 releases it into recovery.</summary>
    Arriving = 42,

    /// <summary>Walking from a threat to state 221, or in it (<see cref="Combat.ThreatFleeRules"/>); off lava in
    /// states 243 and 244 (<see cref="LavaEscapeRules"/>).</summary>
    RunningFromThreat = 43,
    /// <summary>Held in a keeper's hand, state 78.</summary>
    HeldInHand = 44,

    /// <summary>State 247: a worker a possessed creature carries, unseen (<see cref="PossessionCarryRules"/>).</summary>
    PossessionCarried = 45,

    /// <summary>States 248 and 249: thrown by one, and landed.</summary>
    Thrown = 46,

    /// <summary>State 158, the Saturday-night dance (<see cref="SaturdayDanceRules"/>).</summary>
    Dancing = 47,
}

/// <summary>DK2's creature speed mode (<c>+0x3BB</c>): the definition's walk, run or shuffle speed.</summary>
public enum CreatureSpeedMode : byte
{
    Walk = 0,
    Run = 1,
    Shuffle = 2,
}

/// <summary>One creature in the world.</summary>
/// <remarks><para>A class rather than a struct because a creature carries a path, and
/// because creatures are few where tiles are tens of thousands.</para>
/// <para>Stored in a list in spawn order and never sorted: the order creatures
/// are updated in is behaviour, as the work queue's order is (ADR-0010).</para>
/// <para>Only fields some implemented mechanic reads are here, as for
/// <see cref="TileState"/>.</para></remarks>
public sealed partial class CreatureState
{
    /// <summary>The corpse constructor's shared tag; the live creature pool record remains reserved.</summary>
    public NativeThingTag BodyNativeTag;

    /// <summary>Stable identity for the life of the level. Assigned by <see cref="WorldState"/>.</summary>
    public int Id;
    /// <summary>Native thing tag +4 for constructor phase; zero after its creature slot is freed.</summary>
    public ushort NativeSlotTag;

    /// <summary>Index into the CREATURES table — the definition this creature is an instance of.</summary>
    public byte CreatureTypeId;

    /// <summary>DK2's creature <c>+0x36F</c>, written once by the allocator (<c>0x004B79EA</c>): the definition's
    /// <see cref="CreatureDef.BaseTypeId"/>, so a Unique counts as its base type. Follows from
    /// <see cref="CreatureTypeId"/>; not hashed or saved.</summary>
    public byte BaseTypeId;

    // Change a live creature's owner through WorldState.ChangeCreatureOwner so list order follows it.
    public byte OwnerPlayerId;

    /// <summary>Original +0x4ED: index in the executable's 500-entry personal-name pool.</summary>
    public ushort NameIndex = CreatureIdentityRules.UnassignedNameIndex;

    /// <summary>Original +0x4EF: index in the seven-entry blood-group table.</summary>
    public byte BloodGroupIndex;

    /// <summary>The root of this creature's trigger tree, or zero for none.</summary>
    /// <remarks>Copied from the placed THING and walked once per game turn. The binary's
    /// root setter also snapshots the resolved condition record's repeat byte into
    /// <see cref="TriggerRepeat"/> (docs/research/trigger-walkers.md).</remarks>
    public ushort TriggerId;

    /// <summary>The repeat argument snapshotted when <see cref="TriggerId"/> is attached.</summary>
    public byte TriggerRepeat;

    /// <summary>Position within the dungeon in <see cref="Fp32"/> units, where
    /// <see cref="Fp32.One"/> is one tile: the centre of tile (x,y) is
    /// <c>(x * 4096 + 2048, y * 4096 + 2048)</c>. Never negative — the dungeon
    /// starts at the origin.
    /// <para>Sub-tile because travel time is gameplay; fixed point rather than
    /// floating so the same walk arrives on the same tick everywhere
    /// (ADR-0001).</para>
    /// <para>A property so that every write keeps <see cref="TileLink"/> current; each axis write relinks
    /// on its own, so a diagonal crossing takes two link orders (<see cref="WorldState.Relink(CreatureState)"/>).</para></summary>
    public int PosX
    {
        get
        {
            return _posX;
        }

        set
        {
            if (_posX == value)
            {
                return;
            }

            _posX = value;
            LinkWorld?.Relink(this);
        }
    }

    public int PosY
    {
        get
        {
            return _posY;
        }

        set
        {
            if (_posY == value)
            {
                return;
            }

            _posY = value;
            LinkWorld?.Relink(this);
        }
    }

    public int PosZ;

    /// <summary>The persistent vertical vector (+0x10C): gravity adds to it in the physical pass and the
    /// position setter clears it at the floor (<see cref="CreaturePhysicsRules"/>); the imp's creation
    /// fall and a party's arrival spend it by their own rules. PosZ is height above the ordinary floor.</summary>
    public int CreationVelocityZ;

    public bool ArrivalHeightActive;

    /// <summary>The persistent horizontal vector (<c>+0x104</c>, <c>+0x108</c>), a thing's movement that
    /// stays from turn to turn: a closed door adds to it (<c>0x004B1F20</c>), and the physical pass
    /// (<c>0x004B2030</c>, <see cref="CreaturePhysicsRules"/>) moves the creature by a sixteenth of it and
    /// drops <see cref="CreatureDef.AirFriction"/> of it per turn.</summary>
    public int PhysicalVelocityX, PhysicalVelocityY;

    /// <summary>The temporary horizontal vector (<c>+0x110</c>, <c>+0x114</c>), one turn's impulse: the step back
    /// adds to it (<c>0x004B1F60</c>), and the next physical pass sums it with the persistent vector and clears it
    /// (<see cref="CreaturePhysicsRules.AddTemporaryImpulse"/>). Its vertical third is never written for a creature.</summary>
    public int TemporaryVelocityX, TemporaryVelocityY;

    private int _posX, _posY;
    private bool _inHand;
    private int _carriedByCreatureId = -1;

    /// <summary>The world whose tile chain holds this creature, set while it is in that world's list.</summary>
    internal WorldState? LinkWorld;

    /// <summary>The mixed-class tile chain link (<see cref="ThingTileLink"/>); off the map while held,
    /// retained while dragged. Written only by <see cref="WorldState"/> and a snapshot restore.</summary>
    public ThingTileLink TileLink { get; internal set; } = ThingTileLink.None;

    /// <summary>DK2's steering body, which the original embeds in the creature at <c>+0x124</c>
    /// (docs/research/steering-behaviours.md §7.5): velocity, the route window, the stuck history
    /// and the path flags. Its position is re-derived from <see cref="PosX"/> and <see cref="PosY"/>
    /// before every step, as the original does, so it is not hashed; everything else in it is.</summary>
    public readonly Steering.SteeringBody Body = new Steering.SteeringBody();

    /// <summary>Facing, 2048 to a full turn (<see cref="Steering.Bearing"/>). A creature turns to
    /// face its waypoint before it moves (steering-behaviours.md §5.3).</summary>
    public int Heading;
    /// <summary>The previous heading word, native +0x102, retained for animated mesh interpolation.</summary>
    public int PreviousHeading;

    /// <summary>The option word of this creature's last route request
    /// (<see cref="Navigation.MoveOptions"/>): its door bits stay with the creature, as
    /// <c>creature+0x3E6</c> bits 17–19 do, and drive every later re-request and wall probe.</summary>
    public Navigation.MoveOptions RouteOptions;

    /// <summary>State 273's player, <c>+0x2F5</c> (the state's <c>+0xA7</c> word): whose heart the Jack
    /// walks to. Written by process 39; zero on every other creature.</summary>
    public byte HeartTargetPlayerId;

    /// <summary>A Jack's death shot (65) has been made: DK2 makes it in the health routine that kills it.</summary>
    public bool DeathShotFired;

    /// <summary>Gold in this creature's hands: mined into its own hands up to
    /// <see cref="Data.Model.CreatureDef.MaxGoldHeld"/>, carried to a place its
    /// keeper can keep gold, put down there (Q31, CONFIRMED by the owner).
    /// <para>On the creature rather than the player for the same reason gold is
    /// on tiles (ADR-0015); while it is here it is not spendable. Survives
    /// <see cref="ClearJob"/> — an imp whose seam collapsed still holds what it
    /// mined.</para>
    /// <para>Also every creature's purse, <c>creature+0x3FB</c>: half of each wage and the
    /// Casino's winnings land here (<see cref="PurseRules"/>, ADR-0187). Not seeded from
    /// <c>InitialGoldHeld</c>, which DK2's loader copies and nothing reads.</para></summary>
    public int GoldHeld;

    /// <summary>DK2's <c>CasinoBigWinnerGameTickRemaining</c> (<c>+0x3F2</c>, a word). While it
    /// is non-zero the walk-over pick-up takes nothing (ADR-0300). Nothing writes it yet: the
    /// Casino's big win is not built.</summary>
    public ushort CasinoBigWinnerTicks;

    /// <summary>Current health, seeded from the creature record's <c>Hp</c> on spawn and
    /// clamped to <see cref="CreatureHealthRules.MaxHealth"/> — DK2 has no
    /// separate max-health field, the maximum is <c>Hp</c> scaled by the level's
    /// Health percentage.
    /// <para>Reaching zero is not automatically death: see
    /// <see cref="CreatureHealthRules"/> and Q99.</para></summary>
    public int Health;

    /// <summary>DK2's word <c>+0x36</c>: the source of the last health change. The health routine
    /// <c>0x004B2CE0</c> writes its source argument here first, on every call and for every
    /// delta (zero too), before any refusal. Callers pass an owner player id: the attacker's,
    /// the shot's or the caster's for damage, the creature's own for most of its self-changes,
    /// and the slapping or special-picking keeper's for those; a few keep the old value (regen,
    /// level change). The death bookkeeping (<c>0x00487C70</c>) credits this player for the kill
    /// (<see cref="Systems.CreatureHealthSystem.Die"/>). 0 for none: a new creature.</summary>
    public byte HealthSourcePlayerId;

    /// <summary>DK2's <c>+0x3E6</c> bit <c>0x40</c>: a removal that counts nothing. Set, with the
    /// corpse bit <c>0x20</c> cleared, by the Temple entry (<c>0x00472A10</c>) and a creature
    /// trigger action (<c>0x0049AFAC</c>), each followed by the zero-health slot <c>+0x20</c>;
    /// the death bookkeeping then skips the gold spill and, with a credited player, every kill
    /// count (<c>0x004882A9</c>), the killed event (<c>0x00487CCB</c>). Set by creature trigger
    /// action 35's byte 0 (ADR-0744); our Temple sacrifice removes the creature without the death
    /// bookkeeping, so does not set it.</summary>
    public bool DeathUncounted;

    /// <summary>The hunger clock's stamp, DK2's <c>LastAteTime</c> (<c>+0x48</c>): a helping falls
    /// due once the record's <c>HungerRate</c> has passed since it.
    /// <para>Moved to now by each helping the clock adds and by each chicken swallowed, so a
    /// creature part-way through a Bile Demon's five birds is not also accumulating a sixth.
    /// The constructor sets it to the spawn turn staggered by the thing id
    /// (<see cref="NeedRules.SpawnStamp"/>), so a creature arrives fed.</para></summary>
    public long LastAteTick;

    /// <summary>How much hunger this creature has stored up — DK2's own
    /// <c>HungerNeed</c>, by the name its debug dump prints.
    /// <para>An accumulator, not a countdown: every <c>HungerRate</c> seconds
    /// the original adds <c>HungerFill</c> and nothing caps it, a creature is
    /// hungry at <c>HungerFill</c> or more, and each chicken pays off exactly
    /// one (docs/research/eating.md). Going unfed costs no health; the price is
    /// anger (the record's <c>angerNoFood</c>), and no balance variable turns
    /// hunger into damage.</para></summary>
    public int HungerNeed;

    /// <summary>State 93's captured hunger decision, state scratch +0xAB; 94 uses it
    /// after the eating action ends (eating.md §7).</summary>
    public bool FoodOwedAfterMeal;

    /// <summary>The last attempt to go and eat, DK2's <c>LastAttemptedHunger</c> (<c>+0x50</c>).
    /// <para>No new attempt until <see cref="EatingRules.RetryTicks"/> have passed since it
    /// (<c>0x00477DAE</c>; the prison's <c>0x004731F0</c> likewise). A stamp, so the time passes
    /// while the creature is walking or busy. Separate from <see cref="TimerTicks"/>, the shared
    /// idle re-decision, because a creature must be able to wait on both at once.</para></summary>
    public long LastFoodAttemptTick;

    // No LairTileIndex: the bed records whose it is, not the creature, as DK2
    // does (Lair.CreatureId, a u16 at the first offset of the object's union).
    // Ask LairRules.BedTileIndex or LairRules.BedOf; docs/research/objects.md
    // section 7, Q130.

    /// <summary>Native LastSleptTime (+0x54): refreshed on debt reload and each state-83 update.</summary>
    public GameTick LastSleptTick;

    /// <summary>Modern state-84 completion stamp for its completion-turn pose (ADR-0586).</summary>
    public GameTick LastBedExitTick = new GameTick(-1);

    /// <summary>Unpaid sleep need (+0x58), in ticks; only state 83 pays it down.</summary>
    public int SleepDebtTicks;

    /// <summary>Earliest tired-need retry; the native +0x5C last-attempt stamp plus four turns.</summary>
    public GameTick NextSleepTryTick;

    /// <summary>Ticks in this sleep session, for presentation and diagnostics; debt controls waking.</summary>
    public int SleepTicks;

    /// <summary>Ticks spent in the current death state, counting up — two clocks in one
    /// field, because they never run at once (Q99, CONFIRMED by the owner;
    /// <see cref="CreatureDeathRules"/>).
    /// <para>While <see cref="CreatureActivity.Dying"/>, the rescue window
    /// <c>CreatureDyingStateDurationSeconds</c> (60), in which an imp may return
    /// the creature to its bed or, for an enemy, to a prison. While
    /// <see cref="CreatureActivity.Dead"/>, the corpse window
    /// <c>DeadBodyDiesAfterSeconds</c> (also 60). Reset to zero at the
    /// transition, so a corpse gets its own full sixty seconds.</para>
    /// <para>Negative for a creature that arrived collapsed on more health than the window has turns:
    /// DK2's countdown is the health it lies down with (<see cref="CreatureDeathRules.StartWindowAt"/>).</para></summary>
    public int DyingTicks;
    /// <summary>State +0xA7: the pit loser's sinking/rising phase.</summary>
    public PitTransportPhase PitTransportPhase;
    /// <summary>State +0xAB, stamped by 216: transport starts strictly after this turn.</summary>
    public GameTick PitTransportAfter;
    /// <summary>The retained native floor word during raw pit transport position writes.</summary>
    public Fp32 PitTransportFloorHeight;
    public bool IsPitTransporting
    {
        get
        {
            return Dk2StateId == CreatureDeathRules.DyingState
        && PitTransportPhase != PitTransportPhase.None;
        }
    }

    /// <summary>How cross this creature is — six counters, one per grievance, each
    /// running from 0 to <see cref="CreatureAngerRules.Saturation"/> (65533).
    /// <para>The band comes from the largest of the six, never from their sum
    /// (ADR-0081, <see cref="CreatureAnger"/>). The boundaries are the owner's
    /// stopwatch: a lairless Goblin accruing 100 a second turned unhappy at 2:45
    /// and angry at 5:30, which is 32767/2 and 32767 to within a percent (Q106,
    /// CONFIRMED).</para></summary>
    public CreatureAnger Anger;

    /// <summary>The mood band, DK2's <c>+0x3C</c>, the eighth slot of the anger object, which its add
    /// rewrites every time (<c>0x00487030</c>); so does <see cref="CreatureAngerRules.Apply(CreatureDef, CreatureState, AngerBucket, int)"/>.</summary>
    public CreatureMood Mood;

    /// <summary>The job this creature is currently doing, or
    /// <see cref="Data.Model.JobType.None"/> — DK2's own <c>CurrentlyDoingJobId</c> at state
    /// <c>+0x64</c> (creature <c>+0x2B2</c>), written by its job dispatcher the moment a handler
    /// accepts and nowhere else (ADR-0082). Meaningful only while the activity
    /// is <see cref="CreatureActivity.GoingToJob"/> or
    /// <see cref="CreatureActivity.AtWork"/>.</summary>
    public JobType CurrentJob;

    /// <summary>Native state +0x68: retried by idle 89 before the happy chooser, independently of CurrentJob.</summary>
    public JobType ReturnToJob;

    /// <summary>Saved Guard Room, native state +0x6C; room-list identity adapts the native thing tag.</summary>
    public RoomReference ReturnRoom = RoomReference.None;

    /// <summary>DK2's <c>DroppedToDoJobId</c> (<c>creature+0x2BC</c>): the job of the room the hand
    /// last dropped this creature on (<c>0x004E8DA0</c>). Idle's chooser 89 tries it first and
    /// clears it only when it is refused, so a creature dropped in a Workshop keeps going back
    /// to it; the pick-up leaves it alone (ADR-0215).</summary>
    public JobType DroppedToDoJob;

    /// <summary>The tile of the room this creature is walking to for its job, or -1.</summary>
    public int JobTileIndex = -1;

    /// <summary>When this creature last chose a job while <b>content</b>, and the gate on
    /// choosing another: five game seconds
    /// (<see cref="JobRules.ReselectionGateTicks"/>).
    /// <para>Three timestamps, not one, which is the original's own layout —
    /// <c>creature+0xfd</c> happy, <c>+0xf9</c> unhappy, <c>+0x101</c> angry —
    /// so the gate never silences a mood change. Zero means never, so tick zero
    /// reads as never: the same sentinel and one-tick collision as
    /// <see cref="LastAngryChoiceTick"/> (ADR-0061), unreachable because only a
    /// succeeded selection stamps anything.</para></summary>
    public long LastHappyChoiceTick;

    /// <summary>When this creature last chose a job while <b>unhappy</b>. See
    /// <see cref="LastHappyChoiceTick"/> for why there are three.</summary>
    public long LastUnhappyChoiceTick;

    /// <summary>Wages this creature has been credited and has not yet collected.
    /// <para>It accumulates: the original's accrual adds rather than assigns, so
    /// a creature that misses a payday is owed two and an unpayable keeper
    /// builds a compounding debt. Clamped at zero by DK2 and by
    /// <see cref="PaydayRules"/>. Zero for an Imp for ever, by the data rather
    /// than by a rule: the Imp's record carries <c>pay=0</c>.</para></summary>
    public int WageOwed;

    /// <summary>How many times this creature has walked to a treasury this payday and
    /// found the tile it reached empty. At
    /// <see cref="PaydayRules.MaxFailedAttempts"/> it stops trying until the
    /// next payday, which resets this to zero for everybody; the original keeps
    /// the same counter in a byte beside the wage.</summary>
    public int PayAttemptsFailed;

    /// <summary>DK2's <c>GetPaid</c> (<c>creature+0x3E2</c>, a dword read as a flag): a one-shot
    /// ticket that suppresses exactly one payday. The original's clock consumes it whether or
    /// not it was needed — the creature is not credited a wage at all and the field is zeroed
    /// in the same breath. Called <c>SkipNextPayment</c> here until 2026-09-25, after Flame's
    /// map; DK2's own dump gives that name to <see cref="SkipNextPayment"/>.
    /// <para>Set at spawn when fewer than <c>PayDayCutOffTimeSeconds</c> turns remain before the
    /// keeper's payday (<c>0x0048750C</c>, <see cref="PaydayRules.TooCloseToPayday"/>). Whether a
    /// treat (manual §7.6.2.2) sets it too is unread.</para></summary>
    public bool GetPaid;

    /// <summary>DK2's <c>SkipNextPayment</c>, <c>creature+0x3EA</c> bit 5: skip the next
    /// decision to walk to a treasury. Set when dropped gold pays this creature
    /// (<see cref="DropDeliveryRules"/>); the collection decision clears it whatever it decides
    /// (<c>0x0047237F</c>). It never stops a wage being credited (hand-drop-earmark.md §9).</summary>
    public bool SkipNextPayment;

    /// <summary><c>DieInstantly</c>, bit 11 of the creature's second flag dword: this one
    /// skips the collapsed, rescuable window and dies where it stands. Set by trigger action
    /// type 1 from its <c>Flag</c> byte's bit 2, on 22 of the 268 shipped records
    /// (ADR-0138), and by a party member's or placed hero's <c>Flags2</c> bit 2 (ADR-0636). Three
    /// types carry it whatever the flag says (<see cref="CreatureDeathRules.DiesInstantly"/>).</summary>
    public bool DieInstantly;

    /// <summary>Experience level, 1 to <see cref="CreatureLevelRules.MaxLevel"/> (10). A
    /// level multiplies the creature's stats by percentages the shipped data
    /// states outright (<see cref="CreatureLevelRules"/>); CONFIRMED by the
    /// owner, <i>"imps gain speed as they gain more levels"</i> (Q119).
    /// <para>Raised by working and by training; every creature still spawns at
    /// 1. Not implemented: fighting, so nothing here reaches level 5
    /// (ADR-0083).</para></summary>
    public int Level = CreatureLevelRules.FirstLevel;

    /// <summary>Experience banked towards the <b>next</b> level, not a lifetime total —
    /// see <see cref="CreatureLevelRules.Grant"/> (Q127).
    /// <para>A working imp earns 20 a work hit, so its second level costs 150 hits (Q124,
    /// ADR-0386) — see <see cref="CreatureLevelRules.WorkExperiencePerHit"/>.</para></summary>
    public int ExperiencePoints;

    /// <summary>The tick on which this creature last <b>successfully</b> chose an angry
    /// job, or 0 for never — DK2's own
    /// <c>LastGameTickSuccessfullyChoseAngryJob</c>, the only thing its angry
    /// chooser keeps between selections (ADR-0061, Q122).
    /// <para>A gate, not a decision: five game seconds after the last selection
    /// that came to something. A selection that starts nothing does not stamp
    /// this, so a creature that cannot act on its anger re-rolls at every
    /// opportunity — which is how a portal built later becomes an escape route.
    /// 0 means never and tick 0 is a real tick, which costs nothing because the
    /// anger ladder never runs on tick 0.</para></summary>
    public long LastAngryChoiceTick;

    /// <summary>Whether this creature is in a keeper's hand — DK2's <c>StateFlags1.InHand</c>. A
    /// held creature is out of the dungeon: it does not walk, work, sleep or look for a lair, and
    /// every system that would make it act tests <see cref="HandRules.IsHeld"/> beside
    /// <see cref="CreatureDeathRules.IsDown"/>. It does keep getting hungry and minding its mood,
    /// which is how <c>AngerInHand</c> reaches it (ADR-0062).</summary>
    public bool InHand
    {
        get
        {
            return _inHand;
        }

        set
        {
            if (_inHand == value)
            {
                return;
            }

            _inHand = value;
            LinkWorld?.Relink(this);
        }
    }

    /// <summary>The tick this creature was last picked up <b>or put down</b> — DK2's
    /// <c>PickupTick</c>, which its drop handler writes as well as its pick-up handler, so the name
    /// is narrower than the field. Read by the hand's grip on a creature's mood, which waits
    /// <see cref="HandRules.AngerGraceSeconds"/> after the pick-up.</summary>
    public long PickupTick;

    /// <summary>The tick this creature was spawned or last put down: the basis of DK2's
    /// <c>LastDroppedCounter</c>, <see cref="HandRules.LastDroppedCounter"/> (ADR-0278).</summary>
    public long DroppedTick;

    /// <summary>Set by a hand drop and cleared when the creature lands the turn after: DK2's state 76
    /// falls for that turn (hand-drop-landing.md section 2). <see cref="LandingDropperPlayerId"/> is the
    /// keeper whose hand it left, which the landing's room arms compare with the room's owner.</summary>
    public bool LandingPending;
    public byte LandingDropperPlayerId;

    /// <summary>Damage took this creature's health to zero and its collapse has not been run. DK2's
    /// health routine collapses at once (<c>0x004B2FB5</c>); ours at the next
    /// <see cref="Systems.CollapseSystem"/> of the thing pass (ADR-0732).</summary>
    public bool CollapseDue;

    /// <summary>DK2's <c>WasLastDroppedOnARoom</c> (<c>+0x3E6</c> bit 26): the last drop landed on
    /// a room tile (ADR-0202).</summary>
    public bool DroppedOnARoom;

    /// <summary>A dying creature the Saturday-night kick has put in state 158, where DK2's next update finds it and
    /// makes it fall again (<see cref="SaturdayDanceRules.FallAgain"/>). Ours leaves it in 216 or 217.</summary>
    public bool KickedWhileDying;

    /// <summary><c>+0x3E6</c> bit 29: walking off lava, set by state 243 once its walk starts and cleared by
    /// 244 alone (<see cref="LavaEscapeRules"/>).</summary>
    public bool LeavingLava;

    /// <summary>The tick from which pay may be tried again, DK2's <c>+0x60</c> (ADR-0202).</summary>
    public long NextPayTryTick;

    /// <summary>The tick of the last slap that landed, or 0 for never — DK2's
    /// <c>LastSlapTick</c>. A tally, not a cooldown: every slap counts however fast they come
    /// (<see cref="HandRules.KnockBackWindowSeconds"/>).</summary>
    public long LastSlapTick;

    /// <summary>Ticks of raised Efficiency left from a slap, counting down — DK2's
    /// <c>WorkFasterTimer</c>, which its slap handler sets to a hardcoded 100
    /// and its creature update decrements once a tick.
    /// <para>Worth <see cref="EfficiencyRules.BonusPercent"/> while running, and
    /// it does not stack: a second slap rewrites it rather than adding, so an
    /// imp slapped ten times works exactly as fast as one slapped once —
    /// CONFIRMED by the owner (docs/research/tile-work.md).</para></summary>
    public int WorkFasterTicks;

    /// <summary>A one-shot ticket, set when the keeper puts this worker down and spent by
    /// its very next job evaluation — DK2's <c>ImpJobData.JustDropped</c>.
    /// <para>Not the Efficiency bonus: it only skips the idle throttle so a
    /// dropped worker evaluates on the spot, and turns that first evaluation
    /// into the seven-by-seven drop scan
    /// (<c>ImpTaskSystem.TryTakeDroppedJob</c>). The bonus is
    /// <see cref="DroppedTask"/>. The distinction is DK2's: its job chooser
    /// clears this unconditionally on its first run, and the field the
    /// Efficiency arithmetic reads is four bytes further on (ADR-0069).</para></summary>
    public bool JustDropped;

    /// <summary>Stored worker idle flag; remains set through wandering (imp-idle-and-wandering.md).</summary>
    public bool WorkerIdle;

    /// <summary>DK2's <c>+0x4B3</c>: the turn the mana-removal scan chose this creature, 0 for
    /// none. Refuses pickup while set; the countdown reader clears it or zeroes the
    /// creature's health (imp-mana-removal.md, ADR-0277).</summary>
    public uint ManaRemovalStamp;

    /// <summary>Native +0x4B7: the inclusive game turn through which action 30 forces the status flower.</summary>
    public uint StatusFlowerUntilTurn;

    /// <summary>Runtime bit <c>0x20</c> of <c>+0x3E6</c>, cleared: the constructor copies the
    /// definition's <c>GenerateDeadBody</c> flag there; mana-removal selection and Heart-loss hand cleanup clear it, so
    /// the death bookkeeping makes no corpse (<see cref="CreatureDeathRules.LeavesBody"/>).</summary>
    public bool CorpseSuppressed;

    /// <summary>The kind of task this worker was <b>dropped onto and is still doing</b>,
    /// or <see cref="ImpTaskKind.None"/> — DK2's <c>ImpJobData.DroppedTask</c>,
    /// the field <see cref="EfficiencyRules.Percent"/> reads, worth
    /// <see cref="EfficiencyRules.BonusPercent"/> (12.5%, as a slap is, and
    /// stacking with it to 100%).
    /// <para>The condition is the job, not the drop: an imp dropped beside a
    /// keeper-marked tile works at 90%, on an unmarked tile at 80% (CONFIRMED,
    /// owner 2026-09-05, docs/research/tile-work.md). Cleared only where this
    /// kind still matches <see cref="LastTaskKind"/> and no such work remains,
    /// so it survives the walk and finishing the tile.</para></summary>
    public ImpTaskKind DroppedTask;

    /// <summary>The kind of the task this worker most recently took — DK2's
    /// <c>ImpJobData.LastTaskType</c>, written by every one of its
    /// task-accepting routines on the way in.
    /// <para>Here for one reason: it is the guard on <see cref="DroppedTask"/>'s
    /// only clear. A worker that has wandered onto another kind of work keeps
    /// the aimed bonus, because the comparison fails and DK2 falls through.</para></summary>
    public ImpTaskKind LastTaskKind;

    /// <summary>The tile of the task this worker last took, or -1: DK2's task position
    /// (<c>+0x8C</c>/<c>+0x90</c>), which outlives the task. The dig walk measures seams from it
    /// after a mining job (ADR-0282).</summary>
    public int LastTaskTileIndex = -1;

    /// <summary>The id of the body this worker is carrying, or -1 for none. One slot, as
    /// DK2's imp has: a worker holding a body is not offered another, and a
    /// worker holding gold is not offered a body at all
    /// (<see cref="CarryRules.CanCarry"/>).</summary>
    public int CarriedCreatureId = -1;

    /// <summary>The id of the worker carrying this body, or -1 for none — the other end
    /// of <see cref="CarriedCreatureId"/>. Both ends are stored because both are
    /// asked: the carrier needs to know what it holds on arrival, and the body
    /// needs to be seen as held so nobody else crosses the dungeon for it. Kept
    /// in step by <see cref="CarryRules.PickUp"/> and
    /// <see cref="CarryRules.PutDown"/>, the only two writers of either.</summary>
    public int CarriedByCreatureId
    {
        get
        {
            return _carriedByCreatureId;
        }

        set
        {
            if (_carriedByCreatureId == value)
            {
                return;
            }

            _carriedByCreatureId = value;
            LinkWorld?.Relink(this);
        }
    }

    /// <summary>The id of the body this worker is walking towards, or -1 for none.
    /// Separate from <see cref="CarriedCreatureId"/> because the target can go
    /// wrong on its own — the body may rot, be rescued by a nearer imp, or be
    /// picked up by the keeper first — and because naming it at the start keeps
    /// two bodies on one tile distinct.</summary>
    public int TargetBodyId = -1;

    /// <summary>Raw keeper binding at native <c>+0x3CB</c>, or <see cref="PrisonRules.NoPrison"/>.
    /// Prison inmates and pit fighters both use it; an own pit fighter binds to its own keeper.
    /// It survives pickup and is independent of room attachment and actual creature ownership.</summary>
    public int PrisonOwnerPlayerId = PrisonRules.NoPrison;

    /// <summary>Casualty priority per compact player id minus one; initially zero (creature +0x3F7).</summary>
    public ushort RescuePriorityMask;

    /// <summary>The id of the object this worker is carrying, or -1 for none — DK2's
    /// <c>CarryingId</c> at creature offset <c>0x3c3</c>, a separate slot from
    /// <see cref="CarriedCreatureId"/> (DK2's <c>DraggingId</c>, two bytes
    /// along), because the original distinguishes carrying a thing from dragging
    /// a creature.</summary>
    public int CarriedObjectId = -1;

    /// <summary>Creature <c>+0x92</c> bit 2, set by trigger action 20 with the Portal Gem; only the
    /// renderer reads it, for the Gem dust trail (ADR-0495).</summary>
    public bool GemCarrier;

    /// <summary>Training charges paid since the last floating amount (the Training state object's
    /// <c>+0xB4</c>): zeroed on entering Training (<c>0x0047B230</c>), counted on each paid charge, and at
    /// four the trainee floats four charges and the count starts again (<c>0x0047B3D3</c>).</summary>
    public byte TrainingCharges;

    /// <summary>The object this worker is walking towards, or -1 for none.</summary>
    public int TargetObjectId = -1;

    /// <summary>The object definition of the crate this fetch job names, 0 for none: DK2's task+94 word
    /// (<c>00468AC9</c>, <c>00468CBA</c>) keeps the definition, not the instance's id, so the fetch takes
    /// a matching loose replacement when the original instance is gone (Q1577).</summary>
    public byte CrateFetchObjectTypeId;

    /// <summary>What the creature is doing, named by its DK2 state (<see cref="ActivityRules"/>,
    /// ADR-0211). Not stored: the systems move the state, and this follows it.</summary>
    public CreatureActivity Activity
    {
        get
        {
            return ActivityRules.Of(this)
        ?? throw new InvalidOperationException($"Creature {Id} is in state {Dk2StateId}, which names no activity.");
        }
    }

    /// <summary>DK2's own state id, 0–280 (<c>creature-state-table.md</c>), and the
    /// authoritative representation of what a creature is doing (ADR-0135);
    /// <see cref="Activity"/> is derived from it (ADR-0211).
    /// <para><b>1, idle, from the constructor</b> (<c>0x00476B40</c> writes <c>+0x10</c> = 1,
    /// <c>travel-states.md</c> §2.4). A corpse holds none, -1 (ADR-0206).</para></summary>
    public int Dk2StateId = 1;

    /// <summary>DK2's own <c>StateBeforeUtilityState</c> (state object <c>+0x40</c>): the
    /// state this creature was in when it entered a utility state. <c>SetState</c> writes
    /// it and <b>never clears it on the way out</b>, so a stale save is load-bearing.
    /// <b>0, not -1</b>, before the first walk (<c>travel-states.md</c> §3).</summary>
    public int StateBeforeUtilityState;

    /// <summary>DK2's own <c>UtilityNewState</c> (state object <c>+0xDF</c>): the state
    /// control is handed to when the utility state finishes. It is what makes travel
    /// composable — a creature walking somewhere is in one of four <c>en route</c> states
    /// with its errand held here, rather than in a state per errand — and the transition
    /// rule reads <b>this</b>, not the current state, so a creature in transit is judged by
    /// where it is heading (<c>travel-states.md</c>).
    /// <para><b>There is no "none".</b> The constructor writes 0, every arrival writes
    /// <b>1</b>, and the route helper fills it as the walk starts, so the rule may read it
    /// unconditionally (ADR-0175).</para></summary>
    public int UtilityNewState;

    /// <summary>The countdown of the category update hook the creature is under, DK2's state
    /// bytes <c>+0xAB</c>, <c>+0xAC</c>, <c>+0xAF</c>, <c>+0xB0</c> and <c>+0xB3</c>: one per
    /// category, only one live at a time, so one field. Seeded by entering the category and
    /// run by <see cref="CreatureStateMachine.HookFires"/> (Q424, ADR-0192).</summary>
    public int HookCountdown;

    /// <summary>The room place this creature holds, DK2's <c>+0x3B9</c>: claimed by a work
    /// category's enter hook, released by its leave hook (<see cref="RoomCapacityRules"/>).</summary>
    public RoomPlace HeldPlace = RoomPlace.None;

    /// <summary>How long this creature has been tortured, DK2's <c>TorturedDuration</c> at
    /// <c>creature+0x4F6</c>: variable 19 more each time the Torture hook acts, zeroed only by a
    /// conversion, so it carries over from one session on the device to the next (ADR-0193).</summary>
    public int TorturedDuration;

    /// <summary>The tile of the victim a torturer is whipping, DK2's target at the state
    /// object's <c>+0x119</c>/<c>+0x11D</c>, or -1 (ADR-0196).</summary>
    public int TortureTargetTile = -1;

    /// <summary>Action63 parameters: bound thing id (+0x399), unsigned start turn (+0x3A5), and mode3 animation-done latch.</summary>
    public ushort WhipActionTargetTag;
    public GameTick WhipActionStartedTick;
    public bool WhipAnimationDone;
    /// <summary>The art an ended stun, get-up, whip or torture left, which the late chooser now drives
    /// (<see cref="LateArtChooser"/>); cleared by any action's begin and by a cleared clock.</summary>
    public bool LateChooserOwnsArt;

    /// <summary>The tile the contact test last ran on, or -1: DK2 runs <c>0x004E8660</c> on the
    /// turn a creature steps onto a new tile (ADR-0201).</summary>
    public int ContactTileIndex = -1;

    /// <summary>Turns left before 134 acts, or 0 (ADR-0201).</summary>
    public int RescueTurnsLeft;

    /// <summary>State 271's deadline, <c>+0xB7</c> of the state object: a rebel with no reachable Portal joins the
    /// hero side on a turn past it. Read in that state only, and never cleared (<c>rebellion.md</c> §2).</summary>
    public long RebelDeadlineTick;

    /// <summary>The keeper a defected creature was given as its <see cref="JobType.KillPlayer"/>
    /// target, or <see cref="PlayerIds.Unowned"/> for none. DK2 stores it beside the job id
    /// in the remembered-job triple at <c>creature+0x409</c> (<c>rebellion.md</c> §3).</summary>
    public byte RebelAgainstPlayerId;

    /// <summary><c>RebelActive</c>, <c>+0x3E6</c> bit 3 by DK2's own dumper: set by job 16 and the
    /// defection, cleared by state 89 (<c>0x0047792A</c>) and category 26's leave hook (<c>0x004752A0</c>); a rebel attacks its own
    /// keeper's shut door (<c>0x0048A36C</c>, rebellion.md §4, door-blocking.md).</summary>
    public bool RebelActive;

    /// <summary><c>+0x3E6</c> bit 1: set by the portal creator <c>0x004DC9A0</c>, its only writer,
    /// and counted against the portal cap by <c>0x004DBF90</c> (<see cref="PortalRules.CreatureCount"/>).
    /// Kept through a change of owner.</summary>
    public bool CameThroughPortal;

    /// <summary>Where DK2's tile thing chain holds this creature: the tile it was last linked on
    /// (<c>-1</c> off the map) and the order of that link. The position setter <c>0x004B5020</c>
    /// relinks a thing only when it changes tile, at the head of the chain (<c>0x004B4E70</c>), so the
    /// tile trap's first creature (<c>0x00453AC0</c>) is the one with the highest order (traps.md).</summary>
    public int ChainTileIndex = -1;
    public int ChainOrder;

    /// <summary>The tile this creature intends to work on, or -1 for none.</summary>
    public int TargetTileIndex = -1;

    /// <summary>Which kind of work it intends to apply. Meaningless when <see cref="TargetTileIndex"/> is -1.</summary>
    public TileWorkKind TargetWork;

    /// <summary>The selected pool entry is kind 11; its last-kind byte is nevertheless 1.</summary>
    public bool SecretDoorTask;

    /// <summary>The wall's kind-6 task was deleted by the reinforcer that finished it (<c>0x00466629</c>)
    /// while this worker still held its id: states 21 and 22 find it gone at their next check
    /// (<c>0x00508070(+0x8A, 6)</c>) and set 10.</summary>
    public bool WallTaskGone;

    /// <summary>The standing slot a digger or miner holds on its wall, <c>face × 3 + slot</c>
    /// (0–11), or <see cref="MiningSlots.None"/>. DK2's chooser <c>0x00469AF0</c> gives each of a
    /// wall's four faces three slots a third of a tile wide; the miner's overflow lands in its
    /// slot's cell (gold-on-the-floor.md §10).</summary>
    public byte WorkSlot = MiningSlots.None;

    /// <summary>Countdown in ticks. What it counts down to depends on
    /// <see cref="Activity"/>: the next re-evaluation when idle, the next work
    /// application when working.</summary>
    public int TimerTicks;

    /// <summary>The engagement's typed target: creature/door/trap id, or encoded HeartPillarId
    /// for a Heart. Copied into the swing when an attack begins (combat-acquisition.md §7).</summary>
    public int FightTargetId;

    /// <summary>How the engagement attacks — the low nibble of <c>creature+0x529</c>: 0 spell at a
    /// creature, 1 melee at a creature, 2 spell at a thing, 3 spell at an ally, 4 melee at a thing
    /// (<see cref="Combat.CombatRules.AttackMode"/>). The high nibble, the spell slot, is not kept.</summary>
    public Combat.CombatRules.AttackMode AttackType;

    /// <summary>DK2's own <c>AttackRangeSquared</c> (<c>+0x4FE</c>): how close the engagement has to
    /// get, in squared 1/4096 units — melee reach plus half the target's footprint, squared.</summary>
    public int AttackRangeSquared;

    /// <summary>DK2's own <c>FightProcessCounter</c>, the nibble at bits 22–25 of the flag dword:
    /// a creature standing on the tile it stood on last tick looks for a fight only every tenth
    /// tick, an Imp every fourth; one that has moved tile looks at once (§3).</summary>
    public byte FightProcessCounter;

    /// <summary>The tile this creature stood on when the fight process last ran — the position
    /// DK2 compares with the previous frame's to tell a mover from a stander. A made creature starts
    /// on its creation tile (<c>0x004872F0</c>, ADR-0645); -1 is a tile it was never on.</summary>
    public int LastFightScanTileIndex = -1;

    /// <summary>What <see cref="FightTargetId"/> or <see cref="FightTargetTileIndex"/> names
    /// (<see cref="Combat.FightTargetKind"/>): a creature, or an enemy dungeon heart.</summary>
    public Combat.FightTargetKind FightTargetKind;

    /// <summary>For a Heart target, its owner and pillar tile. FightTargetId identifies the
    /// encoded HeartPillarId; -1 and 0 otherwise.</summary>
    public byte FightTargetPlayerId;
    public int FightTargetTileIndex = -1;

    /// <summary>A melee or spell stamp never written: DK2's zero, its turn counter being our tick plus
    /// one, so a swing on tick 0 is not mistaken for none.</summary>
    public const long NeverUsed = -1;

    /// <summary>DK2's own <c>TimeLastUsedMelee</c> (<c>+0x427</c>): the tick the last melee swing
    /// began, which <c>MeleeRecharge</c> is measured from (combat-fight-state.md §4);
    /// <see cref="NeverUsed"/> before the first.</summary>
    public long TimeLastUsedMelee = NeverUsed;

    /// <summary>Ours alone: the low-health delay's moves of <see cref="TimeLastUsedMelee"/> since its last write,
    /// so the modelled swing hold still knows its own stamp (ADR-0757).</summary>
    public int MeleeStampDelay;

    /// <summary>DK2's stored <c>IsAttackable</c> (<c>+0x3EA</c> bit 6), clear on creation (ADR-0757).</summary>
    public bool Attackable;

    /// <summary>A melee swing in progress — DK2's creature action 17 being the current action —
    /// with the tick it began (<c>+0x3A5</c>) and the target it was started at (<c>+0x399</c>),
    /// which the blow lands on whether or not the engagement has moved since.</summary>
    public bool SwingInProgress;
    public long SwingStartTick;
    public Combat.FightTargetKind SwingTargetKind;
    public int SwingTargetId;
    public byte SwingTargetPlayerId;

    /// <summary>Fear taken in this tick from everyone fighting me — DK2's <c>TempFear</c>
    /// (<c>+0x524</c>), a word that wraps. Handed to <see cref="CurrentFear"/> next tick.</summary>
    public ushort TempFear;

    /// <summary>What the last positive threat came from, DK2's <c>ThreatThing</c> (<c>+0x533</c>): the kind
    /// (<see cref="Combat.ThreatSource"/>) and the thing's id; cleared by the flight (ADR-0678).</summary>
    public byte ThreatThingKind;

    /// <summary>See <see cref="ThreatThingKind"/>.</summary>
    public int ThreatThingId;

    /// <summary>Last tick's intake scaled by my distance from my heart — DK2's <c>CurrentFear</c>
    /// (<c>+0x526</c>), measured against the level-scaled <c>Fear</c> stat.</summary>
    public ushort CurrentFear;

    /// <summary>Ticks in a row over the threshold, clamped — DK2's <c>OverThreatCounter</c>
    /// (<c>+0x528</c>); at three the creature flees.</summary>
    public byte OverThreatCounter;

    /// <summary>Ticks of backing off left before the creature runs — DK2's <c>BackOffTimer</c>
    /// (<c>+0x532</c>), set on entering <see cref="CreatureActivity.Fleeing"/>.</summary>
    public byte BackOffTimer;

    /// <summary>Which of the definition's three speeds caps the body (DK2's <c>+0x3BB</c>, written only
    /// by <c>0x004887D0</c>): it holds until the next write, so a step back's shuffle outlasts the step.</summary>
    public CreatureSpeedMode SpeedMode;

    /// <summary>The turn a state handler last set the speed (<c>0x004887D0</c> setting <c>+0x3BF</c>), or
    /// -1. The update's speed modifiers (water at <c>0x0048970B</c>) run before the handler, so that
    /// turn's move is at the unmodified speed; the next update modifies it again (ADR-0737).</summary>
    public long SpeedSetTick = -1;

    /// <summary>Radius-one sight passes left for <see cref="TortureSightPlayerId"/> (DK2's <c>+0x475</c>):
    /// torture reward 11 sets 16 on the victim keeper's first creature on unexplored ground
    /// (<c>0x004F2370</c>); each pass (<c>0x0048CC90</c>) spends one.</summary>
    public byte TortureSightPasses;

    /// <summary>Who those passes explore for (DK2's <c>+0x476</c>, the chamber's keeper).</summary>
    public byte TortureSightPlayerId;

    /// <summary>Ours: the tile of the last pass, so a pass is spent once per tile moved onto, as DK2's
    /// update calls its pass when the creature's tile changes (<c>0x0048A817</c>); -1 when unset.</summary>
    public int TortureSightTileIndex = -1;

    /// <summary>The victim's roll about a wall wheel's axle, 0..0x7FF (DK2's <c>+0x68</c>): state 130's
    /// strap (<c>0x0048439A</c>), 136's re-strap (<c>0x00484F8A</c>) and each turn of 131
    /// (<c>0x00484742</c>) add the wheel's step (<see cref="TortureRules.WheelStep"/>). Zeroed by a
    /// conversion (<c>0x004F28E9</c>), 135's kick (<c>0x004BDF17</c>) and 136 finding no device; a
    /// creature lifted off and dropped back keeps it, as no zero is read on that path.</summary>
    public ushort TortureRoll;

    /// <summary>Action 80's mutable periodic-effect stamp (+0x3A5), set at begin and before each due effect.</summary>
    public GameTick CryptRestActionTick;

    /// <summary>Action 36/37's start stamp and constructor-seeded visual byte (+0x4CD).</summary>
    public GameTick TortureActionStartedTick;
    public byte TortureVisualVariant = NoTortureVisualVariant;

    /// <summary>The <see cref="TortureVisualVariant"/> the constructor (<c>0x004877F9</c>) and the chair's reset store.</summary>
    public const byte NoTortureVisualVariant = byte.MaxValue;

    /// <summary><c>0x004887D0</c> as a state handler calls it: the mode and this turn's mark.</summary>
    public void SetSpeedMode(CreatureSpeedMode mode, long tick)
    {
        SpeedMode = mode;
        ExplicitSpeedRaw = 0;
        SpeedSetTick = tick;
    }

    /// <summary><c>0x004887D0(mode, raw)</c> with a nonzero speed: the mode is stored and the body's speed is set to
    /// <paramref name="raw"/> (in the record's units) instead of the definition's speed for that mode.</summary>
    public void SetSpeed(CreatureSpeedMode mode, int raw, long tick)
    {
        SetSpeedMode(mode, tick);
        ExplicitSpeedRaw = raw;
    }

    /// <summary>Whether the cap is the run speed (<c>0x004887D0(1)</c>); clearing it is the walk
    /// (<c>0x004887D0(0)</c>). A fight's run speed is state 199's, on its entry turn.</summary>
    public bool Running
    {
        get
        {
            return SpeedMode == CreatureSpeedMode.Run;
        }

        set
        {
            SpeedMode = value ? CreatureSpeedMode.Run : CreatureSpeedMode.Walk;
            ExplicitSpeedRaw = 0;
        }
    }

    /// <summary>The tick the current combat activity was entered — DK2's <c>state+0x18</c>;
    /// a withdrawal is refused in the state's first tick.</summary>
    public long CombatStateEnteredTick;

    // State-object +0x18; -1 when a clockless setup transition supplies no turn.
    public long StateEnteredTick = -1;

    /// <summary>The running action's requested art slot (animation object +0xAE); 0 when the standing or
    /// walking clip plays. With the phase, rate and flags below it is the clock that decides
    /// when a mode-3 action may end (<see cref="ActionAnimationClock"/>).</summary>
    public byte ActionArtSlot;

    /// <summary>Animation phase, 1/4096 of the current segment (creature +0xD8).</summary>
    public int ActionAnimationPhase;

    /// <summary>Phase before the last animation advance (creature +0xD4).</summary>
    public int ActionAnimationPreviousPhase;

    /// <summary>Phase advance per turn (creature +0xDC); 0 once a play has completed.</summary>
    public int ActionAnimationRate;

    /// <summary>Animation flags (creature +0xF1).</summary>
    public ActionAnimationFlags ActionAnimationFlags;

    /// <summary>The running action's handler has returned done (creature +0x3AD bit 0): the
    /// runner (<c>0x00496AA0</c>) stops calling it until the next action begins.</summary>
    public bool ActionHandlerDone;

    /// <summary>The running action's play count (creature +0x3AE): a counted action begun with a
    /// count of n starts at n + 1; the runner updates it at cycle flags (<c>0x004969D0</c>, <c>0x00496AA0</c>).</summary>
    public byte ActionCount;

    /// <summary>The counted idle action carried across idle and wander states, or none.</summary>
    public IdleActionId IdleAction;
    /// <summary>Action 45's saved class-2 target and unsigned start turn (0x00498260), independent of its state.</summary>
    public int ReaperChickenActionTargetId;
    public uint ReaperChickenActionStart;
    public ImpTeleportAction TeleportAction;
    public long TeleportActionUntilTick;
    public FpPosition3 TeleportTarget;
    public Systems.CombatPitActionId CombatPitAction;

    public ReinforcementActionState ReinforcementAction;
    public PossessedExcavationState PossessedExcavation;
    public PossessedMeleeState PossessedMelee;
    public ClaimActionState ClaimAction;

    /// <summary>The alarm a Scout carries to its room (DK2's state fields <c>+0xA7</c>, <c>+0xAF</c>,
    /// <c>+0xB1</c>): the threat's position, the strength still wanted there, and the room by its
    /// first tile. Read on arrival by <see cref="Combat.FearRules.RespondToThreat"/>.</summary>
    public int AlarmX;
    public int AlarmY;
    public int AlarmDeficit;
    public int AlarmRoomTile = -1;

    /// <summary>Ticks stood at the threat's position by a creature sent there — DK2's
    /// <c>state+0x7E</c> in state 254; over thirty and it stands down.</summary>
    public int ReportTicks;

    /// <summary>A guard's facing, 0–7 — DK2's <c>state+0xAB</c> in states 97 and 98: the post
    /// slot's facing, then each leg's (<c>guard-room.md</c>).</summary>
    public int GuardFacing;

    /// <summary>The turn after which a patrolling guard looks for a Guard Post — DK2's
    /// <c>state+0xB1</c>.</summary>
    public long GuardDeadlineTick;

    /// <summary>DK2's state deadline (state object <c>+0x7E</c>) as a hero uses it: state 90's
    /// twelve-turn retry and state 176's next stroll. One word, so a hero entering 176 after a
    /// failed job keeps the retry's deadline (hero-party-walk.md).</summary>
    public long StateDeadlineTick;

    /// <summary>When a hero leaves an action point for the next (<c>creature+0x413</c>, state 174).</summary>
    public long WaypointDeadlineTick;

    /// <summary>A hero party's shared pace, the slowest member's walk speed in the record's units,
    /// written once by the spawn (<c>0x004887D0(0, slowest)</c>); 0 for none. Running replaces it
    /// for good, as a fight's speed call does in DK2.</summary>
    public int PartySpeedRaw;

    /// <summary>A speed a handler passed to <c>0x004887D0</c> with a mode other than a party's walk, in the record's
    /// units (the alarm gives each responder the raiser's run speed, DK2-057); 0 for none. It caps the body until the
    /// next speed-mode write, which goes back to the definition's speed.</summary>
    public int ExplicitSpeedRaw;

    /// <summary>The tile the creature was made on (<c>+0x404</c>/<c>+0x406</c>, written only by the
    /// constructor at <c>0x004875DA</c>), -1 for none. A thief escapes to it (state 169).</summary>
    public int OriginTileIndex = -1;

    /// <summary>A tunnelling worker's plan, state 186's controller fields (tunnelling.md §2–§5).</summary>
    public TunnelRecord Tunnel;

    /// <summary>The state object's dword <c>+0xA7</c>, one word that many states use and no state change
    /// clears (<c>0x00476D30</c> writes none of it). 3, 4, 5 and 12 store a stamp when they enter 87 and
    /// test it only for non-zero, so whatever another state left in it makes the next idle turn roll for
    /// an idle action (<c>0x004776C4</c>). The states' own names for it are below; the rest store through
    /// <see cref="StoreStateWord"/> and <see cref="StoreStateWordLow"/>.</summary>
    public int StateWord;

    /// <summary>State 225's steps left (<see cref="StateWord"/>): 10 from Explore's arm, one spent per
    /// step (<c>0x0045A3E0</c>, ADR-0674).</summary>
    public int ExploreStepsLeft
    {
        get { return StateWord; }
        set { StoreStateWord(value); }
    }

    /// <summary>A store of all four bytes of <see cref="StateWord"/>, whose upper two are also the first
    /// two of a room job's target point at <c>+0xA9</c>.</summary>
    public void StoreStateWord(int value)
    {
        StateWord = value;
        OverlayStateScratch(0xA7, sizeof(int), value);
    }

    /// <summary>A store of the word's first byte (sleep, sulk) or first two (a thing's id); the rest stays.</summary>
    public void StoreStateWordLow(int size, int value)
    {
        int mask = (1 << (size * 8)) - 1;
        StateWord = (StateWord & ~mask) | (value & mask);
    }

    /// <summary>A Library or Workshop chooser's store of its target point, whose first two bytes are the
    /// upper half of <see cref="StateWord"/> (<c>0x00475C3E</c>, <c>0x00475C89</c>, <c>0x004703CB</c>,
    /// <c>0x0047041C</c>).</summary>
    public void StoreRoomJobTarget(int x, int y)
    {
        StateTargetX = x;
        StateTargetY = y;
        StateWord = (StateWord & 0xFFFF) | (x << 16);
    }

    /// <summary>When the creature action playing now ends (DK2's running action, <c>0x00496D00</c>);
    /// used by idle actions and the captured knockdown/get-up animation clock.</summary>
    public long ActionUntilTick;
    // Training action block: action id, +0x3A5 stamp, target, spell slot and handler-complete flag.
    public byte TrainingActionId;
    public long TrainingActionStartedTick = -1;
    public int TrainingTargetObjectId = -1;
    public byte TrainingSpellSlot;
    public bool TrainingActionHitDone;
    /// <summary>Original state-flags word +0x3EA bit 20, separate from the combat fleeing state.</summary>
    public bool Fleeing;
    /// <summary>Original state-flags word +0x3E6 bit 27, consumed by recovery state 263.</summary>
    public bool ShouldDelayGetUp;
    /// <summary>Ours: retains the recovery's route pause until a state permits general steering again.</summary>
    public bool TremorRoutePaused;

    /// <summary>DK2's <c>OldFightPos</c> (<c>+0x52A</c>, <c>+0x52C</c>, a tile; 0 for none) and
    /// <c>OldFightTick</c> (<c>+0x52E</c>): where a creature withdrew from a fight, and when
    /// (<see cref="Combat.FightReturnRules"/>).</summary>
    public int OldFightTileX;
    public int OldFightTileY;
    public long OldFightTick;

    /// <summary>The turn state 99 was entered, for its <c>Age</c> test.</summary>
    public long GuardLostTick;

    /// <summary><c>+0x3E6</c> bit 20: heeding its keeper's Call to Arms, set when the flag's
    /// recruit or idle's walk sends it to 190 and cleared by the release, by idle and by the
    /// three states when the call is gone or unreachable (<see cref="CallToArmsRules"/>).</summary>
    public bool HeedingCallToArms;

    /// <summary><c>CombatPitFighter</c>, <c>+0x3E6</c> bit 15: set on a Combat Pit's floor by 138
    /// and by 139's pairing, cleared by the pick-up, 217, idle's refused 138 and the room reset
    /// (<c>combat-pit.md</c> §7).</summary>
    public bool CombatPitFighter;

    /// <summary><c>CasinoGamblingDuration</c>, <c>+0x4F4</c> (a word): Casino acts, one every fifth turn, left until
    /// <see cref="CasinoGamblingFearless"/>. The constructor seeds it from variable 203 and nothing
    /// resets it on entering or leaving, so it counts gambling across visits (<c>leave-hook-bodies.md</c>).</summary>
    public int CasinoGamblingDuration;

    /// <summary><c>CasinoGamblingFearless</c>, <c>+0x3EA</c> bit 13: set by the Casino update when
    /// <see cref="CasinoGamblingDuration"/> runs out; the Casino leave hook turns it into
    /// <see cref="FearlessUntilTick"/>. Nothing else reads it.</summary>
    public bool CasinoGamblingFearless;

    /// <summary><c>FearlessUntil</c>, <c>+0x3D7</c>, in our ticks: before it the fear counter and
    /// the withdraw test treat the creature as fearless (<see cref="Combat.FearRules"/>).</summary>
    public long FearlessUntilTick;

    /// <summary><c>TortureVoluntary</c>, <c>+0x3EA</c> bit 14: set once 127's walk onto a free
    /// device starts (<c>0x00483E65</c>), cleared by the Torture leave hook, which keeps
    /// <see cref="DroppedToDoJob"/> only while it is set. DK2's other readers (Call to Arms,
    /// combat acquisition) do not read it here yet.</summary>
    public bool TortureVoluntary;

    /// <summary><c>HasBeenConverted</c>, <c>+0x3EA</c> bit 4: set by every change of owner (<c>0x0048D1BA</c>) and
    /// never cleared. Its one reader is the Temple's prayer, which earns such a creature's keeper double mana.</summary>
    public bool HasBeenConverted;

    /// <summary><c>Leaving</c>, <c>+0x3E6</c> bit 14: set by state 194's handler (<c>0x00459E03</c>) and cleared only when
    /// a rebel changes sides (<c>0x0047513A</c>), so one picked up on its way out, or that found no way out, keeps
    /// it: no needs, no bed, no fight of its own, not a target, and it wanders on anybody's ground.</summary>
    public bool LeavingDungeon;

    /// <summary><c>+0x4EB</c>: the portal this creature came out of, as the portal's centre tile,
    /// which holds its tally (<see cref="TileState.EntranceCreaturesGenerated"/>), or -1.
    /// <c>Portal_CreateArrival</c> (<c>0x004DC9A0</c>) stamps it on both arms and nothing else
    /// writes it, so a converted creature keeps it; its death lowers that tally
    /// (<see cref="PortalRules.ArrivalDied"/>, Q508). Deviates: DK2 stamps the room's tag, so a
    /// portal destroyed and rebuilt on the same tile is a new room there and the same one here.</summary>
    public int PortalEntranceTile = -1;

    /// <summary><c>+0x3EA</c> bit <c>0x20000</c>: the creature has entered a tile the local player has explored
    /// (<see cref="Systems.SeenOnExploredGroundStep"/>). Set for any creature and kept when it leaves; only
    /// action 42's zero clears it. A marked target is ringed on the minimap only with it (<c>0x0041E422</c>).</summary>
    public bool SeenOnExploredGround;

    /// <summary>The tile <see cref="Systems.MovementDustSystem"/> last saw this creature on, or -1:
    /// bookkeeping for a view request (DK2 compares its stored previous position, <c>+0xF6</c>),
    /// neither saved nor hashed, since a view effect is neither.</summary>
    public int LastDustTile = -1;

    /// <summary>Native byte +0x478: remaining dry-ground bloody footprint requests.</summary>
    public byte BloodFootprintTicks;

    /// <summary>Native byte +0x479: remaining dry-ground wet footprint requests.</summary>
    public byte WaterFootprintTicks;

    /// <summary><c>AttackAbnormalTargets</c>, <c>+0x3E6</c> bit 2, with <see cref="AttackingId"/>:
    /// the forced target 139 hands both fighters (<c>0x0048F390</c>).</summary>
    public bool AttackAbnormalTargets;

    /// <summary><c>AttackingId</c>, <c>+0x3F9</c>: the forced target's id, or
    /// <see cref="Combat.CombatRules.NoTarget"/>. DK2's is any thing's tag; ours names a creature or,
    /// when <see cref="AttackingKind"/> says so, a door (door-blocking.md).</summary>
    public int AttackingId;

    /// <summary>Which id space <see cref="AttackingId"/> is in: <see cref="Combat.FightTargetKind.Creature"/>
    /// or <see cref="Combat.FightTargetKind.Door"/>. Ours: DK2 reads the thing's class from the tag.</summary>
    public Combat.FightTargetKind AttackingKind = Combat.FightTargetKind.Creature;

    /// <summary>The turn the current pit state was entered, for the pit states' <c>Age</c>; the
    /// spectators' 142–144 use it too.</summary>
    public long PitStateEnteredTick;

    /// <summary>State 144's remembered position (state <c>+0xAC</c>, <c>+0xB0</c>): where the
    /// spectator stood when it last looked; moved since, it picks a new spot
    /// (<see cref="CombatPitSpectatorRules"/>).</summary>
    public int SpectatorPosX;
    public int SpectatorPosY;

    /// <summary>The Casino object a gambler plays at or drinks from, creature <c>+0x2FF</c> (state
    /// <c>+0xB1</c>); <see cref="NoCasinoObject"/> for none. The finders skip an object another occupant
    /// names (casino.md §3).</summary>
    public int CasinoObjectId = NoCasinoObject;

    /// <summary>DK2's <c>+0x2FF</c> of 0: no Casino object.</summary>
    public const int NoCasinoObject = -1;

    /// <summary>State <c>+0xAC</c>: 146 and 148 turn to face <see cref="CasinoObjectId"/> before they play.</summary>
    public bool CasinoFacing;

    /// <summary>Where a wait last saw the creature, the state object's scratch (Casino <c>+0xB4</c>/
    /// <c>+0xB8</c>, Library <c>+0xB1</c>/<c>+0xB5</c>); moved, its action ends (147, 149, 151, 56, 57).</summary>
    public int WaitPosX;
    public int WaitPosY;

    /// <summary>A Library or Workshop state's target point, state <c>+0xA9</c>/<c>+0xAD</c> (creature
    /// <c>+0x2F7</c>): the object worked at, or the bare spot; each room's finder skips a point another
    /// holds (library-states.md, workshop-states.md).</summary>
    public int StateTargetX;
    public int StateTargetY;

    /// <summary>State 279's exit goal (<see cref="StateWord"/>), in world Y units.</summary>
    public int HeroPortalExitY
    {
        get { return StateWord; }
        set { StoreStateWord(value); }
    }

    /// <summary>State 85's remaining turns, the first byte of <see cref="StateWord"/> (0x00482F80).</summary>
    public byte SulkCountdownTicks
    {
        get { return (byte)StateWord; }
        set { StoreStateWordLow(sizeof(byte), value); }
    }

    /// <summary>State 85's target heading, native dword <c>+0xA9</c>, sharing the room-job point and
    /// the upper half of <see cref="StateWord"/>.</summary>
    public int SulkTargetHeading
    {
        get { return StateTargetX; }
        set
        {
            StateTargetX = value;
            StateWord = (StateWord & 0xFFFF) | (value << 16);
        }
    }

    /// <summary>The state object's scratch is one block that each state lays out its own way, so a store
    /// another state makes over bytes <c>+0xA9</c>-<c>+0xB0</c> rewrites those bytes of the target point:
    /// state 92's <c>+0xAB</c>/<c>+0xAF</c> (<c>0x004636C5</c>, <c>0x004636D4</c>) and 93's (<c>0x00463831</c>,
    /// <c>0x00463968</c>). <paramref name="offset"/> is the state offset, <paramref name="size"/> 1, 2 or 4 bytes.</summary>
    public void OverlayStateScratch(int offset, int size, int value)
    {
        const int first = 0xA9, last = 0xB0;
        ulong window = (uint)StateTargetX | ((ulong)(uint)StateTargetY << 32);
        for (int i = 0; i < size; i++)
        {
            int at = offset + i;
            if (at < first || at > last)
            {
                continue;
            }

            int shift = (at - first) * 8;
            window = (window & ~(0xFFUL << shift)) | ((ulong)(byte)(value >> (i * 8)) << shift);
        }

        StateTargetX = (int)(uint)window;
        StateTargetY = (int)(uint)(window >> 32);
    }

    /// <summary>How a manufacturer works its machine, state <c>+0xB9</c> (creature <c>+0x307</c>): 1 at
    /// it, 2 at a stand point beside it, 0 for neither (workshop-states.md §3).</summary>
    public byte MachineMode;

    /// <summary>The creature a disturbed researcher watches in 59, state <c>+0xA7</c>; -1 for none.</summary>
    public int WatchedCreatureId = -1;

    /// <summary>The held room's stamp (<see cref="SlabChain.HoldersStamp"/>) when the place was claimed,
    /// or <see cref="SlabChain.KickedMark"/> once a neighbour's change picked it. Ours: DK2 has no such
    /// field; it kicks inside the change (temple-states.md §7–8, ADR-0406).</summary>
    public long HeldPlaceStamp;

    /// <summary>The claim's place in the room's list (<see cref="WorldState.NextPlaceClaim"/>): DK2 links
    /// a claim at the head (room <c>+0x0A</c>), so the highest serial is the head.</summary>
    public long HeldPlaceSerial;

    /// <summary>The drunk timer <c>+0x4CE</c>, turns: 146 sets it, the creature update counts it down;
    /// 146's count of drunk occupants is its one simulation reader (casino.md §4).</summary>
    public int DrunkTicks;

    /// <summary>What is left of the Make Unhappy special, DK2's <c>AngrySpecialTimer</c> (<c>+0x457</c>), in turns;
    /// as it reaches zero the creature forgets every grievance (<see cref="CreatureAngerRules.StepMakeUnhappy"/>).</summary>
    public int MakeUnhappyTicks;

    /// <summary>A jackpot winner's deadline <c>+0x3F2</c>, turns: counted down each turn; at zero the
    /// keeper's creatures are angered (casino.md §10). Zero when the creature has no winnings owed.</summary>
    public int JackpotDeadlineTicks;

    /// <summary>A jackpot winner's winnings still to collect, <c>+0x3F4</c>.</summary>
    public int JackpotWinnings;

    /// <summary>Casino winner slap byte, +0x3F6; see casino-winner-slap.md.</summary>
    public byte CasinoBigWinnerSlappedCount;

    /// <summary>The Graveyard floor slot a corpse lies on, -1 for none: the dead body's room
    /// (<c>+0x132</c>) as <c>Room_AddCorpse</c> (<c>0x004E6490</c>) sets it. Cleared when that room is
    /// freed (<c>Room_RemoveCorpse</c>, <c>0x004E6700</c>), as a sale or a merge frees it.</summary>
    public int GraveyardSlot = -1;

    /// <summary>The dead body's own owner word (<c>+0x28</c>): the neutral player's when it is made
    /// (<c>0x004B0F20</c> links it to that player's list), the room owner's once a Graveyard takes it
    /// (<c>Room_AddCorpse</c> calls its <c>+0x24</c>, <c>0x004B1700</c>). The corpse selections walk only
    /// neutral bodies, and a Graveyard adopts only one not already its owner's (<c>0x004DD750</c>).
    /// Meaningless for the living; the creature's <see cref="OwnerPlayerId"/> is kept for its kind.</summary>
    public PlayerId BodyOwnerPlayerId = PlayerIds.Neutral;

    /// <summary>The dead body's sink state, word <c>+0x134</c> of <c>DeadBody_Update</c> (<c>0x004B12D0</c>): 0 none, 1 sinking, 2 rising.
    /// A body on a Prison or Combat Pit floor slot starts at 1, and the states run in <see cref="CorpseSinkRules"/>.</summary>
    public byte BodySinkState;

    /// <summary>The order bodies were made in, set when the creature becomes a corpse (<see cref="CreatureDeathRules.BecomeCorpse"/>): one
    /// above the highest of the world's bodies. DK2 makes a new body (<c>0x004B0F20</c>) and its linker <c>0x004B4A10</c> puts it at the head of
    /// the body list, which the thing pass walks head first, so the newest body updates first (<see cref="Systems.DeadBodySystem"/>).</summary>
    public int CorpseSequence;

    /// <summary>The turn each of the three spell slots was last cast at — DK2's <c>+0x41B + 4i</c>;
    /// <see cref="NeverUsed"/> means never (DK2's zero), and a cast stamps it when the action starts,
    /// not when the shot leaves (combat-spells.md §4, §6).</summary>
    public readonly long[] SpellStamps = [NeverUsed, NeverUsed, NeverUsed];

    /// <summary>The high nibble of <c>creature+0x529</c>: which slot the engagement's spell nibble
    /// casts from. Meaningless while <see cref="AttackType"/> is a melee nibble.</summary>
    public byte AttackSpellSlot;

    /// <summary>What the current action is: 0 the melee swing (action 17), 1 a spell cast (action
    /// 16) from <see cref="SwingSpellSlot"/>, whose shot leaves <c>ShotDelay</c> ticks after
    /// <see cref="SwingStartTick"/> (combat-spells.md §7), 2 a possessed free-aim cast (action 15).</summary>
    public byte SwingKind;
    public byte SwingSpellSlot;

    /// <summary>Action 15's parameters (<c>0x00496980</c> into the action block): the aimed point
    /// <c>+0x38D</c> (pose plus the unnormalised aim, 1/4096 tiles), the pitch and the range
    /// <c>+0x3A1</c> (0x3000 or 0). The shot flies level, so only the point's X and Y are read
    /// (keeper-spell-possession.md, Possessed actions; Q398).</summary>
    public int SwingPointX;
    public int SwingPointY;
    public int SwingPointZ;
    public int SwingPitch;
    public int SwingRange;

    /// <summary>Where the creature stood at the start of the last movement tick — the previous
    /// position DK2's <c>vtable+0x2C</c> returns, which a shot's aim leads by (shots.md §7).</summary>
    public int LastPosX;
    public int LastPosY;

    /// <summary><see cref="LastPosX"/> and <see cref="LastPosY"/> as they stood before this update's copy
    /// (<see cref="Systems.PreviousPositionStep"/>), for the tile-entry arms DK2 runs ahead of it; null between
    /// updates, so neither saved nor hashed.</summary>
    internal (int X, int Y)? LastPosBeforeCopy;

    /// <summary>The previous position the update's tile-entry flag (<c>0x00488F61</c>) compares against, for a
    /// reader that runs after ours' copy and before the mover (the room attack): last turn's copy, which DK2
    /// reads before this turn's is taken.</summary>
    internal (int X, int Y) TileEntryLastPos
    {
        get
        {
            return LastPosBeforeCopy ?? (LastPosX, LastPosY);
        }
    }

    public int LastPosZ;

    /// <summary>The status words of creature-status-effects.md §1, tick countdowns stepped by
    /// <see cref="Systems.CreatureStatusSystem"/>: armour <c>+0x443</c> (damage halved), invulnerable
    /// <c>+0x445</c> (blows and shots refused), frozen <c>+0x447</c>, invisible <c>+0x44F</c> (not
    /// attackable), the speed effect <c>+0x459</c> with its percent (DK2 stores the pinned speed
    /// itself), poison <c>+0x45D</c>/<c>+0x45F</c>/<c>+0x461</c>, and the stun state's clock.</summary>
    public int ArmourTicks;
    public int InvulnerableTicks;
    public int FrozenTicks;
    public int InvisibleTicks;
    public int SpeedEffectTicks;
    public int SpeedPercent = 100;
    public int PoisonTicks;
    public int PoisonAmount;
    public byte PoisonOwner;
    /// <summary>Original words +0x469 and +0x46B: fire countdown and the burner's player tag.</summary>
    public ushort BurningTicks;
    public ushort BurningOwnerTag;
    public bool IsBurning
    {
        get
        {
            return BurningTicks != 0;
        }
    }

    public int StunTicks;

    /// <summary>DK2's <c>ChickenTimer</c> (<c>+0x44B</c>): set to data1 × ticks-a-second by the Chicken
    /// spell's process 15, stepped down by <see cref="Systems.CreatureStatusSystem"/>, and read by the
    /// fight gate, the fear accumulator and the Combat Pit finder (keeper-spell-inferno-chicken.md §3).</summary>
    public int ChickenTicks;

    /// <summary>Original +0x453 countdown and +0x455 combat-side tag; actual ownership is unchanged.</summary>
    public ushort TurncoatTicks;
    public ushort TurncoatPlayerId;

    /// <summary>Original +0x3E6 bit7, +0x3EA bit3 and NextPossessionInfluenceTick +0x3EE.</summary>
    public bool Possessed;
    public bool InfluencedByPossessed;
    public GameTick NextPossessionInfluenceTick;

    /// <summary>Followers (possession-arms-and-inputs.md §4): +0x482 the possessed creature this one
    /// follows (0 none), +0x47E state 246's route deadline, and on the leader +0x488 its follower
    /// count (signed: a dismissal can take it below zero) and +0x4D0/+0x4D2 its last melee target
    /// and when it was struck, which its followers take as their victim.</summary>
    public int FollowLeaderId;
    public long FollowRouteTick;
    public int FollowerCount;
    public Combat.FightTargetKind PossessedTargetKind;
    public int PossessedTargetId;
    public long PossessedTargetTick;

    /// <summary>The possession inputs (possession-arms-and-inputs.md §5): SneakingAs <c>+0x4A3</c>
    /// (the player disguised as, 0 none), SniperMode <c>+0x3E6</c> bit 31, the possessor's
    /// HypnotisedCreature <c>+0x4A7</c>, and on the hypnotised its old owner <c>+0x4A9</c>, its mark
    /// <c>+0x3EA</c> bit 0, AttackCreatureHits <c>+0x4D9</c> and NHypnotisedAttacks <c>+0x4DB</c>.</summary>
    public ushort SneakingAs;
    public bool SniperMode;
    /// <summary>Native +3E6 bits 11 and 13, toggled by possession actions 30 and 31.</summary>
    public bool PossessionFlightForm;
    public bool PossessionPraying;
    public bool PossessionPrayerAction;
    /// <summary>A worker a possessed creature let go (<c>+0x3E6</c> bit 9), the heading it was thrown along (<c>+0x48D</c>),
    /// what the landing costs beyond its fixed part (<c>+0x48F</c>), its turn each tick (<c>+0x493</c>) and the horizontal
    /// velocity of its last turn (<c>+0x497</c>, <c>+0x49B</c>): <see cref="PossessionCarryRules"/>.</summary>
    public bool PossessionThrown;
    public ushort ThrowHeading;
    public int ThrowDamage;
    public int ThrowSpin;
    public int ThrowLastVelocityX;
    public int ThrowLastVelocityY;
    /// <summary>Native fear-over-time words +463/+465 and source tag +467.</summary>
    public ushort PossessionFearTicks;
    public ushort PossessionFearAmount;
    public CreatureId PossessionFearSource;

    /// <summary>DK2's Creeping, <c>+0x3E6</c> bit 12: set and cleared by the possessor's creep key
    /// (game action 0x22) and cleared on leaving possession. The combat scans and a sneak's watchers
    /// judge a creeping creature at <see cref="DK2.Data.Model.CreatureDef.CreepingDistancePercent"/>
    /// of its squared distance (<see cref="PossessionRules.CreepingDistance"/>).</summary>
    public bool Creeping;
    public int HypnotisedCreatureId;
    public byte HypnosisOwnerPlayerId;
    public bool Hypnotised;
    public ushort AttackCreatureHits;
    public ushort HypnotisedAttacks;

    /// <summary>The tile a possessed worker's claim (action 4, <c>0x004974C0</c>) is striking, -1 for
    /// none: the action strikes every tick while the tile is claimable (possession-arms-and-inputs.md
    /// §3). DK2 keeps it as the running action's begin point <c>+0x38D</c>.</summary>
    public int ClaimActionTile = -1;

    /// <summary>Original ReaperTimer +0x4E9, HornyTick +0x4C9, runtime +0x3EA bits 18/19,
    /// and presentation alpha +0x8F used by the departure lifecycle.</summary>
    public ushort ReaperTicks;
    public uint HornyTick;
    public bool IsOneShotReaper;
    public bool ReaperComplete;
    public byte ReaperAlpha = byte.MaxValue;
    public byte ReaperActionId;
    /// <summary>Original state age +0x26A, a dword; reset by each accepted state change.</summary>
    public uint ReaperStateAgeTicks;

    /// <summary>The dispatcher's SuspendTime <c>+0x44</c>: the turns a Wait job still holds the creature, counted down
    /// before anything of its dispatch runs. Every state change clears it (<c>0x00476F9B</c>; wait-hold.md).</summary>
    public long SuspendTicks;
    public bool ReaperCanAcquireFight = true;
    public bool ReaperIsAttackable = true;
    /// <summary>The draw bit <c>+0xF3</c> bit 0 cleared: the finale hides its Reaper from state 228
    /// until it appears in 230; non-gate party arrival269 uses the same bit.</summary>
    public bool ReaperHidden;

    /// <summary>In state 8, the walk to a fight, which resumes 199; while in it
    /// <see cref="Combat.ApproachRules"/> runs instead of <c>spFighting</c>. <see cref="RouteRefreshCountdown"/>
    /// is the state's <c>+0xF5</c>, <see cref="ChaseTicks"/> the creature's <c>+0x53D</c>, and
    /// <see cref="RetreatingCreature"/> DK2's own name for the target given up (combat-approach-and-victory.md), its
    /// <c>+0x53B</c>, which <see cref="AvoidRetreatersCounter"/> (<c>+0x53E</c>) clears after 60 turns (ADR-0584).</summary>
    public bool Approaching
    {
        get
        {
            return Dk2StateId == Combat.CombatStates.Approaching;
        }
    }

    public int RouteRefreshCountdown;
    public int ChaseTicks;
    public int RetreatingCreature;
    public int AvoidRetreatersCounter;

    /// <summary>The victory pause left to stand, and the corpse a <c>NeedBodyForFightIdle</c> creature walks
    /// to (DK2's <c>state+0xA7</c>).</summary>
    public int CelebrationTicks;
    public int BodyTargetId;

    /// <summary>The hero party this creature was raised in — DK2's <c>PartyId</c> (<c>+0x417</c>),
    /// <see cref="HeroPartyRules.NoParty"/> for none — with its <c>PositionInParty</c> (<c>+0x3E1</c>,
    /// a follower's number from 1, the leader's the follower count), <c>MyLeadersId</c>
    /// (<c>+0x3DF</c>, -1 for none) and <c>WanderRadius</c> (<c>+0x418</c>, 0 in every shipped
    /// member). Written by <see cref="HeroPartyRules"/>, and re-led on a knock-out (ADR-0218).</summary>
    public byte PartyId = HeroPartyRules.NoParty;
    public byte PositionInParty;
    public int LeaderId = -1;
    public byte WanderRadius;

    /// <summary>DK2's creature <c>Flags</c> byte (<c>+0x46F</c>, Q302): bits 0 and 3 the fight bits
    /// (<see cref="CreatureFightFlags"/>, combat reads them: ADR-0615), bit 1 party leader, bit 2
    /// follower, bit 5 frees friends (<see cref="RescueRules"/>), bit 6 unread here, bit 7 arrives collapsed
    /// (<see cref="CreatureDeathRules.ArrivesCollapsedFlag"/>). A party spawn, a placed creature and trigger action 1 write it (ADR-0201); the constructor seeds bits 0 and 3 (ADR-0262).</summary>
    public byte Flags = 9;

    /// <summary>A party member's or placed hero's <c>Flags2</c> bits on the second flag dword: <c>DestroysRooms</c>
    /// (bit 7), <c>IsTool</c> (bit 8), <c>IsMercenary</c> (bit 9); <see cref="DieInstantly"/> is bit 11.
    /// IsTool also permits foreign pickup (hand-of-evil.md §3).</summary>
    public bool DestroysRooms;
    public bool IsTool;
    public bool IsMercenary;

    /// <summary>DK2's standing job triple at <c>+0x409</c>/<c>+0x40D</c>/<c>+0x40F</c>, named
    /// <c>GoodJob</c> by the debug dumper: the job, the player it names and its value, an action
    /// point id for <see cref="JobType.SendToActionPoint"/>. A party member's comes from its record;
    /// a rebel's <see cref="JobType.KillPlayer"/> is still kept in <see cref="CurrentJob"/> and
    /// <see cref="RebelAgainstPlayerId"/> (rebellion.md). Remembered, not performed.</summary>
    public JobType GoodJob;
    public byte GoodJobPlayerId;
    public int GoodJobActionPointId;

    /// <summary>Wall tile held at state +0xD7/+0xDB by wall-attack states 182–185.</summary>
    public TilePos WallAttackTarget;

    /// <summary>The eight melee attackers engaged with this creature, by id, 0 for a free slot —
    /// DK2's <c>+0x514</c> array. An attacker takes the first free slot when it engages and is
    /// struck out when it disengages; a ninth melee attacker cannot engage at all.</summary>
    public readonly int[] EngagedMelee = new int[Combat.CombatRules.Slots];

    /// <summary>The eight ranged attackers engaged with this creature — DK2's <c>+0x504</c>.</summary>
    public readonly int[] EngagedRanged = new int[Combat.CombatRules.Slots];

    /// <summary>Walking somewhere it has not reached: a route of nonzero length with <c>path_finished</c>
    /// clear; a zero-length one, a stop's self-point too, is whole progress (<c>0x004D54F0</c>).</summary>
    public bool HasRoute
    {
        get
        {
            return Body.PathTotalCount != 0 && !Body.PathFinished && Body.PathTotalDist != 0;
        }
    }

    /// <summary>A route was requested and found, arrived or not; retained self-routes count.</summary>
    public bool IsRouted
    {
        get
        {
            return Body.PathTotalCount != 0;
        }
    }

    /// <summary>The tile the loaded route ends on.</summary>
    public TilePos Destination
    {
        get
        {
            return new TilePos((Body.PathTargetPos.X >> 4) / Fp32.One, (Body.PathTargetPos.Y >> 4) / Fp32.One);
        }
    }

    /// <summary>Stops the body where the creature stands, with zero velocity:
    /// <c>Creature_StopMoving</c> (<c>0x0048ECE0</c>) through <c>0x004D1070</c>, which requests a
    /// route to itself and zeroes velocity (<c>0x004D59A0</c>); ours' Imp adapter clears it (stop-self-route.md).</summary>
    public void StopMoving()
    {
        Body.Pos = new Steering.Fixed16Vector(PosX << 4, PosY << 4);
        // Route points make the native 16.8 round trip; the target keeps 16.16 (0x004D5100).
        Steering.RouteWindow.Load(Body, CreatureTypeId != Combat.CombatRules.ImpCreatureTypeId
            ? [new Steering.Fixed16Vector(Body.Pos.X & ~0xFF, Body.Pos.Y & ~0xFF)] : [], Body.Pos, 0);
        Body.Vel = Steering.Fixed16Vector.Zero;
        // 0x0048ECE0 clears +0x3E6 bits 17 and 18 and 0x004D0F60 rewrites them from option word 0.
        RouteOptions = Navigation.MoveOptions.Plain;
    }

    /// <summary>The tile the creature is standing on.</summary>
    public TilePos Tile
    {
        get
        {
            return new TilePos(PosX / Fp32.One, PosY / Fp32.One);
        }
    }

    /// <summary>The tile holding a position, as the binary takes it: an arithmetic shift, so a position just
    /// west or north of the map falls in tile -1 and fails a bounds test rather than rounding into tile 0
    /// (<c>0x004B35C0</c> shifts, then compares unsigned).</summary>
    public static TilePos TileOf(int x, int y)
    {
        return new TilePos(x >> PositionToTileShift, y >> PositionToTileShift);
    }

    /// <summary>log2 of <see cref="Fp32.One"/>: a position has twelve fraction bits below its tile.</summary>
    private const int PositionToTileShift = 12;

    /// <summary>The centre of a tile, in position units.</summary>
    public static int CentreOf(int tile)
    {
        return (tile * Fp32.One) + (Fp32.One / 2);
    }

    /// <summary>Forgets what this creature was doing. Deliberately leaves
    /// <see cref="GoldHeld"/> alone: what is in an imp's hands is not part of
    /// its job.</summary>
    public void ClearJob()
    {
        // DroppedTask survives: DK2 clears it in exactly one place, a later
        // evaluation that finds no more work of the same kind, and giving a job
        // up is not that place (ADR-0069). JustDropped is spent by the drop scan
        // itself, the only thing that reads it. The state is the caller's to move.
        TargetTileIndex = -1;
        TargetWork = default;
        SecretDoorTask = false;
        WallTaskGone = false;
        WorkSlot = MiningSlots.None;
        StopMoving();
    }

    public void HashInto(ref Hash64 hash)
    {
        hash.Add(BodyNativeTag.Value);
        hash.Add(Id);
        hash.Add(NativeSlotTag);
        hash.Add(CreatureTypeId);
        hash.Add(OwnerPlayerId);
        hash.Add(NameIndex);
        hash.Add(BloodGroupIndex);
        hash.Add(TriggerId);
        hash.Add(TriggerRepeat);
        hash.Add(PosX);
        hash.Add(PosY);
        hash.Add(PosZ);
        hash.Add(CreationVelocityZ);
        hash.Add(ArrivalHeightActive);
        hash.Add(PhysicalVelocityX);
        hash.Add(PhysicalVelocityY);
        hash.Add(TemporaryVelocityX);
        hash.Add(TemporaryVelocityY);
        hash.Add(Heading);
        hash.Add(PreviousHeading);
        hash.Add((int)RouteOptions);
        hash.Add(HeartTargetPlayerId);
        hash.Add(DeathShotFired);
        Body.HashInto(ref hash);
        hash.Add(GoldHeld);
        hash.Add(CasinoBigWinnerTicks);
        hash.Add(Health);
        hash.Add(HealthSourcePlayerId);
        hash.Add(DeathUncounted);
        hash.Add(LastAteTick);
        hash.Add(HungerNeed);
        hash.Add(FoodOwedAfterMeal);
        hash.Add(LastFoodAttemptTick);
        hash.Add(LastSleptTick.Value);
        hash.Add(LastBedExitTick.Value);
        hash.Add(SleepDebtTicks);
        hash.Add(NextSleepTryTick.Value);
        hash.Add(SleepTicks);
        hash.Add(DyingTicks);
        hash.Add((byte)PitTransportPhase);
        hash.Add(PitTransportAfter.Value);
        hash.Add(PitTransportFloorHeight.Raw);
        Anger.Hash(ref hash);
        hash.Add(WageOwed);
        hash.Add(PayAttemptsFailed);
        hash.Add(GetPaid);
        hash.Add(SkipNextPayment);
        hash.Add(DieInstantly);
        hash.Add(Level);
        hash.Add(ExperiencePoints);
        hash.Add((int)Mood);
        hash.Add(LastAngryChoiceTick);
        hash.Add(LastHappyChoiceTick);
        hash.Add(LastUnhappyChoiceTick);
        hash.Add((int)CurrentJob);
        hash.Add((int)ReturnToJob);
        hash.Add(ReturnRoom.Position.Value);
        hash.Add(ReturnRoom.Tile.X);
        hash.Add(ReturnRoom.Tile.Y);
        hash.Add((int)DroppedToDoJob);
        hash.Add(JobTileIndex);
        hash.Add(InHand);
        hash.Add(PickupTick);
        hash.Add(LandingPending);
        hash.Add(LandingDropperPlayerId);
        hash.Add(CollapseDue);
        hash.Add(DroppedTick);
        hash.Add(DroppedOnARoom);
        hash.Add(LeavingLava);
        hash.Add(KickedWhileDying);
        hash.Add(NextPayTryTick);
        hash.Add(LastSlapTick);
        hash.Add(WorkFasterTicks);
        hash.Add(JustDropped);
        hash.Add(WorkerIdle);
        hash.Add(ManaRemovalStamp);
        hash.Add(StatusFlowerUntilTurn);
        hash.Add(CorpseSuppressed);
        hash.Add((byte)DroppedTask);
        hash.Add((byte)LastTaskKind);
        hash.Add(LastTaskTileIndex);
        hash.Add(CarriedCreatureId);
        hash.Add(CarriedByCreatureId);
        hash.Add(TargetBodyId);
        hash.Add(PrisonOwnerPlayerId);
        hash.Add(RescuePriorityMask);
        hash.Add(CarriedObjectId);
        hash.Add(TargetObjectId);
        hash.Add(CrateFetchObjectTypeId);
        hash.Add(Dk2StateId);
        hash.Add(StateBeforeUtilityState);
        hash.Add(UtilityNewState);
        hash.Add(HookCountdown);
        hash.Add(HeldPlace.TileIndex);
        hash.Add(HeldPlace.Units);
        hash.Add(TorturedDuration);
        hash.Add(TortureTargetTile);
        hash.Add(WhipActionTargetTag);
        hash.Add(WhipActionStartedTick.Value);
        hash.Add(WhipAnimationDone);
        hash.Add(LateChooserOwnsArt);
        hash.Add(ContactTileIndex);
        hash.Add(RescueTurnsLeft);
        hash.Add(RebelDeadlineTick);
        hash.Add(RebelAgainstPlayerId);
        hash.Add(TargetTileIndex);
        hash.Add((int)TargetWork);
        hash.Add(SecretDoorTask);
        hash.Add(WallTaskGone);
        hash.Add(WorkSlot);
        hash.Add(TimerTicks);
        hash.Add(FightTargetId);
        hash.Add((byte)AttackType);
        hash.Add(AttackRangeSquared);
        hash.Add(FightProcessCounter);
        hash.Add(LastFightScanTileIndex);
        hash.Add((byte)FightTargetKind);
        hash.Add(FightTargetPlayerId);
        hash.Add(FightTargetTileIndex);
        hash.Add(TimeLastUsedMelee);
        hash.Add(MeleeStampDelay);
        hash.Add(SeenOnExploredGround);
        hash.Add(Attackable);
        hash.Add(SwingInProgress);
        hash.Add(SwingStartTick);
        hash.Add((byte)SwingTargetKind);
        hash.Add(SwingTargetId);
        hash.Add(SwingTargetPlayerId);
        hash.Add(TempFear);
        hash.Add(ThreatThingKind);
        hash.Add(ThreatThingId);
        hash.Add(CurrentFear);
        hash.Add(OverThreatCounter);
        hash.Add(BackOffTimer);
        hash.Add((byte)SpeedMode);
        hash.Add(SpeedSetTick);
        hash.Add(TortureSightPasses);
        hash.Add(TortureSightPlayerId);
        hash.Add(TortureSightTileIndex);
        hash.Add(TortureRoll);
        hash.Add(TortureActionStartedTick);
        hash.Add(CryptRestActionTick);
        hash.Add(TortureVisualVariant);
        hash.Add(CombatStateEnteredTick);
        hash.Add(StateEnteredTick);
        hash.Add((byte)IdleAction);
        hash.Add(ReaperChickenActionTargetId);
        hash.Add(ReaperChickenActionStart);
        hash.Add((byte)TeleportAction);
        hash.Add(TeleportActionUntilTick);
        hash.Add(TeleportTarget.X.Raw);
        hash.Add(TeleportTarget.Y.Raw);
        hash.Add(TeleportTarget.Z.Raw);
        hash.Add((byte)CombatPitAction);
        hash.Add(ActionArtSlot);
        hash.Add(ActionAnimationPhase);
        hash.Add(ActionAnimationPreviousPhase);
        hash.Add(ActionAnimationRate);
        hash.Add((byte)ActionAnimationFlags);
        hash.Add(ActionHandlerDone);
        hash.Add(ActionCount);
        hash.Add(ReinforcementAction.Active);
        hash.Add(ReinforcementAction.Target.X);
        hash.Add(ReinforcementAction.Target.Y);
        hash.Add(ReinforcementAction.AnimationComplete);
        hash.Add((byte)PossessedExcavation.Kind);
        hash.Add(PossessedExcavation.Target.X);
        hash.Add(PossessedExcavation.Target.Y);
        hash.Add(PossessedExcavation.AnimationComplete);
        hash.Add(PossessedExcavation.OwnsClip);
        hash.Add(PossessedMelee.Active);
        hash.Add(PossessedMelee.AnimationComplete);
        hash.Add(PossessedMelee.OwnsClip);
        hash.Add((byte)ClaimAction.Kind);
        hash.Add(ClaimAction.Target.X);
        hash.Add(ClaimAction.Target.Y);
        hash.Add(ClaimAction.AnimationComplete);
        hash.Add(ClaimAction.OwnsClip);
        hash.Add(AlarmX);
        hash.Add(AlarmY);
        hash.Add(AlarmDeficit);
        hash.Add(AlarmRoomTile);
        hash.Add(ReportTicks);
        hash.Add(GuardFacing);
        hash.Add(GuardDeadlineTick);
        hash.Add(StateDeadlineTick);
        hash.Add(WaypointDeadlineTick);
        hash.Add(PartySpeedRaw);
        hash.Add(ExplicitSpeedRaw);
        hash.Add(OriginTileIndex);
        hash.Add(Tunnel.StandX);
        hash.Add(Tunnel.StandY);
        hash.Add(Tunnel.DigX);
        hash.Add(Tunnel.DigY);
        hash.Add(Tunnel.TargetX);
        hash.Add(Tunnel.TargetY);
        hash.Add(Tunnel.Phase);
        hash.Add(Tunnel.ExitX);
        hash.Add(Tunnel.ExitY);
        hash.Add(Tunnel.HitX);
        hash.Add(Tunnel.HitY);
        hash.Add(Tunnel.Facing);
        hash.Add(Tunnel.Resume);
        hash.Add(Tunnel.Reach);
        hash.Add(Tunnel.Hand);
        hash.Add(Tunnel.Digging);
        hash.Add(Tunnel.Action);
        hash.Add(StateWord);
        hash.Add(ActionUntilTick);
        hash.Add(TrainingActionId);
        hash.Add(TrainingActionStartedTick);
        hash.Add(TrainingTargetObjectId);
        hash.Add(TrainingSpellSlot);
        hash.Add(TrainingActionHitDone);
        hash.Add(Fleeing ? (byte)1 : (byte)0);
        hash.Add(ShouldDelayGetUp ? (byte)1 : (byte)0);
        hash.Add(TremorRoutePaused ? (byte)1 : (byte)0);
        hash.Add(OldFightTileX);
        hash.Add(OldFightTileY);
        hash.Add(OldFightTick);
        hash.Add(GuardLostTick);
        hash.Add(HeedingCallToArms);
        hash.Add(CombatPitFighter);
        hash.Add(CasinoGamblingDuration);
        hash.Add(CasinoGamblingFearless);
        hash.Add(FearlessUntilTick);
        hash.Add(TortureVoluntary);
        hash.Add(HasBeenConverted);
        hash.Add(LeavingDungeon);
        hash.Add(PortalEntranceTile);
        hash.Add(AttackAbnormalTargets);
        hash.Add(AttackingId);
        hash.Add((byte)AttackingKind);
        hash.Add(RebelActive);
        hash.Add(CameThroughPortal);
        hash.Add(ChainTileIndex);
        hash.Add(ChainOrder);
        TileLink.HashInto(ref hash);
        hash.Add(PitStateEnteredTick);
        hash.Add(SpectatorPosX);
        hash.Add(SpectatorPosY);
        hash.Add(CasinoObjectId);
        hash.Add(CasinoFacing);
        hash.Add(WaitPosX);
        hash.Add(WaitPosY);
        hash.Add(StateTargetX);
        hash.Add(StateTargetY);
        hash.Add(MachineMode);
        hash.Add(WatchedCreatureId);
        hash.Add(HeldPlaceStamp);
        hash.Add(HeldPlaceSerial);
        hash.Add(DrunkTicks);
        hash.Add(MakeUnhappyTicks);
        hash.Add(JackpotDeadlineTicks);
        hash.Add(JackpotWinnings);
        hash.Add(CasinoBigWinnerSlappedCount);
        hash.Add(GraveyardSlot);
        hash.Add((byte)BodyOwnerPlayerId);
        hash.Add(BodySinkState);
        hash.Add(CorpseSequence);
        for (int i = 0; i < SpellStamps.Length; i++)
        {
            hash.Add(SpellStamps[i]);
        }

        hash.Add(AttackSpellSlot);
        hash.Add(SwingKind);
        hash.Add(SwingSpellSlot);
        hash.Add(SwingPointX);
        hash.Add(SwingPointY);
        hash.Add(SwingPointZ);
        hash.Add(SwingPitch);
        hash.Add(SwingRange);
        hash.Add(LastPosX);
        hash.Add(LastPosY);
        hash.Add(LastPosZ);
        hash.Add(BloodFootprintTicks);
        hash.Add(WaterFootprintTicks);
        hash.Add(ArmourTicks);
        hash.Add(InvulnerableTicks);
        hash.Add(FrozenTicks);
        hash.Add(InvisibleTicks);
        hash.Add(SpeedEffectTicks);
        hash.Add(SpeedPercent);
        hash.Add(PoisonTicks);
        hash.Add(PoisonAmount);
        hash.Add(PoisonOwner);
        hash.Add(BurningTicks);
        hash.Add(BurningOwnerTag);
        hash.Add(StunTicks);
        hash.Add(ChickenTicks);
        hash.Add(TurncoatTicks);
        hash.Add(TurncoatPlayerId);
        hash.Add(Possessed);
        hash.Add(InfluencedByPossessed);
        hash.Add(NextPossessionInfluenceTick.Value);
        hash.Add(FollowLeaderId);
        hash.Add(FollowRouteTick);
        hash.Add(FollowerCount);
        hash.Add((byte)PossessedTargetKind);
        hash.Add(PossessedTargetId);
        hash.Add(PossessedTargetTick);
        hash.Add(SneakingAs);
        hash.Add(SniperMode);
        hash.Add(PossessionFlightForm);
        hash.Add(PossessionPraying);
        hash.Add(PossessionPrayerAction);
        hash.Add(PossessionThrown);
        hash.Add(ThrowHeading);
        hash.Add(ThrowDamage);
        hash.Add(ThrowSpin);
        hash.Add(ThrowLastVelocityX);
        hash.Add(ThrowLastVelocityY);
        hash.Add(PossessionFearTicks);
        hash.Add(PossessionFearAmount);
        hash.Add(PossessionFearSource.Value);
        hash.Add(Creeping);
        hash.Add(HypnotisedCreatureId);
        hash.Add(HypnosisOwnerPlayerId);
        hash.Add(Hypnotised);
        hash.Add(AttackCreatureHits);
        hash.Add(HypnotisedAttacks);
        hash.Add(ClaimActionTile);
        hash.Add(ReaperTicks);
        hash.Add(HornyTick);
        hash.Add(IsOneShotReaper);
        hash.Add(ReaperComplete);
        hash.Add(ReaperAlpha);
        hash.Add(ReaperActionId);
        hash.Add(ReaperStateAgeTicks);
        hash.Add(SuspendTicks);
        hash.Add(ReaperCanAcquireFight);
        hash.Add(ReaperIsAttackable);
        hash.Add(ReaperHidden);
        hash.Add(RouteRefreshCountdown);
        hash.Add(ChaseTicks);
        hash.Add(RetreatingCreature);
        hash.Add(AvoidRetreatersCounter);
        hash.Add(CelebrationTicks);
        hash.Add(BodyTargetId);
        hash.Add(PartyId);
        hash.Add(PositionInParty);
        hash.Add(LeaderId);
        hash.Add(WanderRadius);
        hash.Add(Flags);
        hash.Add(DestroysRooms);
        hash.Add(IsTool);
        hash.Add(IsMercenary);
        hash.Add((int)GoodJob);
        hash.Add(GoodJobPlayerId);
        hash.Add(GoodJobActionPointId);
        hash.Add(WallAttackTarget.X);
        hash.Add(WallAttackTarget.Y);
        hash.Add(GemCarrier);
        hash.Add(TrainingCharges);
        for (int i = 0; i < EngagedMelee.Length; i++)
        {
            hash.Add(EngagedMelee[i]);
        }

        for (int i = 0; i < EngagedRanged.Length; i++)
        {
            hash.Add(EngagedRanged[i]);
        }
    }
}
