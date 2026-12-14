// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;

namespace DK2.AI.Players;

/// <summary>How the campaign player marks rock to dig.</summary>
public enum DigMode
{
    /// <summary>No new marks; standing ones are taken back.</summary>
    Off,

    /// <summary>The frontier, gold seams first, then nearest home (the default).</summary>
    GoldFirst,

    /// <summary>The frontier nearest home, gold or not.</summary>
    Frontier,

    /// <summary>The frontier nearest <see cref="PlayerStrategy.DigTarget"/>.</summary>
    Toward,
}

/// <summary>Which dungeon layout policy the controller uses.</summary>
public enum PlayerLayout
{
    Base,
    Closed,
}

/// <summary>What the campaign player does about visible enemies.</summary>
public enum FightMode
{
    /// <summary>Lift free fighters and drop them at an attack on the dungeon (an enemy within
    /// <see cref="PlayerStrategy.EnemyNearTiles"/> of own ground), the one nearest home first (the default).</summary>
    Engage,

    /// <summary>Answer only an enemy within <see cref="PlayerStrategy.HomeGuardTiles"/> of home;
    /// anything held with no such enemy goes down near home.</summary>
    HoldHome,

    /// <summary>No lifting at all; anything held goes down near home.</summary>
    Off,
}

/// <summary>Which rooms get a square dug out for them when no free square is big enough (Task 3a).</summary>
public enum RoomSites
{
    None,

    /// <summary>Only a room that must be larger than <see cref="PlayerStrategy.RoomSide"/>: a Library sized for its
    /// Warlocks, a Temple. Sites for every room lost Level 4's two diagnosis wins (2026-11-14).</summary>
    Oversized,

    /// <summary>Every room; won Level 3 seed 3 and held Levels 6b and 7 longer on the diagnosis seeds.</summary>
    All,
}

/// <summary>When the frontier may open onto others' ground (campaign bot stage 3 plan, Task 2).</summary>
public enum BreachMode
{
    /// <summary>Never: a wall between the player and another side's open ground, or near where an enemy
    /// was seen, stays standing.</summary>
    Never,

    /// <summary>Only once no other tile is left to mark: develop first, then dig on toward the rest of the map.</summary>
    WhenDeveloped,

    /// <summary>Any frontier tile, nearest first, as before Task 2.</summary>
    Always,
}

/// <summary>
/// The values the campaign player's routines read (campaign bot stage 3 plan, Task 1). Test policy for
/// this controller, not a claim about DK2's own keepers. The defaults are the controller's behaviour
/// before strategies existed; <see cref="CampaignPlayer.Apply"/> changes them during a run.
/// </summary>
public sealed record PlayerStrategy
{
    public PlayerLayout Layout { get; init; }

    /// <summary>The harness's default bound on a decision's advance (<c>--player-interval-ticks</c> takes
    /// 1 to 40); a strategy keeps within it whatever the run's own bound.</summary>
    public const int MaxAdvanceTicks = 40;

    /// <summary>Rooms to keep, in the order they are built.</summary>
    public IReadOnlyList<RoomTypeId> Rooms { get; init; } = [RoomTypeId.Treasury, RoomTypeId.Lair, RoomTypeId.Hatchery];

    /// <summary>R90: the level at least three quarters of the front line must reach (every fighter reaches 2) before the bot
    /// digs toward a highlighted way to the enemy (closed layout); 0 means the Training Room's cap
    /// (<see cref="CampaignPlayerOptions.TrainingMaxLevel"/>) on a level with a Training Room, and no wait on one without;
    /// a value above the cap is clamped to it.</summary>
    public int ReadyLevel { get; init; }

    /// <summary>Closed layout: ticks to wait at the start for the game to highlight a room's spot before siting the first
    /// room elsewhere (Level 1 lights the Lair's once its timer passes 25 seconds, tag-highlight.md); 0 does not wait.</summary>
    public int RoomHintWaitTicks { get; init; }

    /// <summary>A room is built as a square of at least this side; <see cref="KeeperKnowledge"/> and the targets raise it (Task 3a).</summary>
    public int RoomSide { get; init; } = 3;

    public DigMode Dig { get; init; } = DigMode.GoldFirst;

    /// <summary>The tile <see cref="DigMode.Toward"/> digs toward; null for every other mode.</summary>
    public TilePos? DigTarget { get; init; }

    /// <summary>The ordinary dig queue limit; room sites, guard excavation and mining use their separate budgets.</summary>
    public int MaxOutstandingTags { get; init; } = 8;

    /// <summary>A larger ordinary mark budget while a separate gold field has active work. Zero uses the ordinary budget.</summary>
    public int SecondFieldMarkLimit { get; init; }

    /// <summary>Whether the dig plans an approach to a visible gold seam that no own tile borders, cheapest gold for the
    /// digging first, and scouts when none is in safe reach (R81, the owner's general rule, 2026-11-28; Level 6 plan step 18).
    /// On by default on every level.</summary>
    public bool PlanGoldRoutes { get; init; } = true;

    public FightMode Fight { get; init; } = FightMode.Engage;

    /// <summary>Under <see cref="FightMode.HoldHome"/>, how near home (tiles) an enemy must be to be answered.</summary>
    public int HomeGuardTiles { get; init; } = 8;

    /// <summary>Activate offered specials (within the options' allowed types).</summary>
    public bool UseSpecials { get; init; } = true;

    /// <summary>Ticks between ordinary decisions, 1 to <see cref="MaxAdvanceTicks"/>.</summary>
    public int AdvanceTicks { get; init; } = 4;

    /// <summary>Rooms worth taking where the map holds them (rule R66): one in view that another player or nobody owns
    /// is dug toward before the rest of the frontier, held-back ground included, until own floor touches it.</summary>
    public IReadOnlyList<RoomTypeId> TakeRooms { get; init; } = [RoomTypeId.Portal, RoomTypeId.Prison, RoomTypeId.TortureChamber];

    /// <summary>The tile the army goes for (R20): a level's playbook names it (Level 5: the Lord's hall); null attacks
    /// nothing.</summary>
    public TilePos? AttackAt { get; init; }

    /// <summary>The objectives after <see cref="AttackAt"/>, in order: the player moves on to the next once it owns the
    /// current objective's tile (Level 6b: the hero Guard Room that bars the road, then the Lord's castle door).</summary>
    public IReadOnlyList<TilePos> AttackThen { get; init; } = [];

    /// <summary>An enemy creature type to pursue when visible during a follow-up attack.</summary>
    public CreatureTypeId? FollowUpPursuit { get; init; }

    /// <summary>Rack drops permitted before the first follow-up attack lands. Zero means unlimited.</summary>
    public int TortureLimit { get; init; }

    /// <summary>First follow-up wave requirements. Zero reuses the ordinary attack value.</summary>
    public int FollowUpAttackParty { get; init; }
    public int FollowUpAttackLevels { get; init; }

    /// <summary>Sets the minimum strength of the road post at the last take tile before a follow-up attack. Zero disables the post.</summary>
    public int RoadHoldParty { get; init; }

    /// <summary>Fit fighters the first attack waits for (R20); 0 never attacks.</summary>
    public int AttackParty { get; init; } = 10;

    /// <summary>The fit fighters' summed levels the first attack waits for besides their number (R21: trained before
    /// attacking); a level's playbook sets it from the defenders a player knows of (Level 5: the Lord and his entourage).
    /// The approach to the objective waits for half of it, since taking ground beside it can wake its defenders.</summary>
    public int AttackLevels { get; init; }

    /// <summary>Paydays of gold below which an ordinary first attack can waive the training target.
    /// The selected wave still needs enough fighters and strength against the visible defenders.</summary>
    public int AttackPaydays { get; init; } = 3;

    /// <summary>Tiles of rooms to take that a player who knows the level knows of before seeing them (a level's
    /// playbook, R66), dug toward the same way until own floor touches them.</summary>
    public IReadOnlyList<TilePos> TakeAt { get; init; } = [];

    /// <summary>A tile in each gold field the playbook names (plan gold): the gold across the water (R105) goes for the nearest
    /// one not yet reached when no field of known gold is worth the crossing.</summary>
    public IReadOnlyList<TilePos> GoldAt { get; init; } = [];

    /// <summary>The one-based final take index for step-by-step routing. Earlier named takes after the first are owned
    /// in order as route waypoints. Zero uses the ordinary frontier.</summary>
    public int RouteTake { get; init; }

    /// <summary>Rooms the panel offers that are not in <see cref="Rooms"/>, built once each in this
    /// order after every listed room stands and none has outgrown itself (stage 3 plan, Task 2).</summary>
    public IReadOnlyList<RoomTypeId> ExtraRooms { get; init; } =
    [
        RoomTypeId.TrainingRoom, RoomTypeId.Library, RoomTypeId.Workshop, RoomTypeId.Prison, RoomTypeId.Temple,
        RoomTypeId.Graveyard, RoomTypeId.TortureChamber, RoomTypeId.Casino, RoomTypeId.CombatPit,
    ];

    /// <summary>A listed Lair grows while it has fewer tiles than this many per own non-worker creature.</summary>
    public int LairTilesPerCreature { get; init; } = 1;

    /// <summary>A listed Hatchery grows while it has fewer tiles than one per this many own non-workers.</summary>
    public int CreaturesPerHatcheryTile { get; init; } = 2;

    /// <summary>A listed Treasury grows once the player's gold reaches this share (percent) of what its
    /// heart and treasuries hold; only when the options know the per-tile capacities.</summary>
    public int TreasuryFullPercent { get; init; } = 80;

    /// <summary>Rooms the hand keeps working, in order: an idle own non-worker is carried to one
    /// that has fewer creatures on it than its tiles allow (<see cref="TilesPerWorkingCreature"/>).
    /// None by default: carrying fighters to the Training Room lost Level 3 accept seeds 12 and 13
    /// that the player wins without it (stage 3 plan, Task 2), so a level's strategy names it.</summary>
    public IReadOnlyList<RoomTypeId> UseRooms { get; init; } = [];

    /// <summary>A used room wants one creature on it per this many of its tiles.</summary>
    public int TilesPerWorkingCreature { get; init; } = 3;

    /// <summary>At most one creature is carried to a used room per this many ticks.</summary>
    public int UseRoomEveryTicks { get; init; } = 200;

    /// <summary>No creature is carried to a used room while gold is below this.</summary>
    public int UseRoomMinGold { get; init; } = 1000;

    /// <summary>When digging may open onto ground another player owns or near where an enemy was seen.</summary>
    public BreachMode Breach { get; init; } = BreachMode.WhenDeveloped;

    /// <summary>Per room type, the attraction a new room of that type should reach (Task 3a): it is built at the
    /// smallest side whose attraction does, from <see cref="KeeperKnowledge"/>; e.g. a Library for four
    /// Warlocks. Without knowledge of the room, ignored.</summary>
    public IReadOnlyDictionary<RoomTypeId, int> AttractionTargets { get; init; } = new Dictionary<RoomTypeId, int>();

    /// <summary>Per room type, the floor slots a new room should have (Task 3a): a Library holds two research
    /// books per slot and needs a free one for each upgrade, so its target follows the level's research.</summary>
    public IReadOnlyDictionary<RoomTypeId, int> SlotTargets { get; init; } = new Dictionary<RoomTypeId, int>();

    /// <summary>Per listed room type, the tiles it should grow to (Task 3a); e.g. a Hatchery of 25 tiles,
    /// which Bile Demons and Giants need.</summary>
    public IReadOnlyDictionary<RoomTypeId, int> TileTargets { get; init; } = new Dictionary<RoomTypeId, int>();

    /// <summary>Which rooms get a square dug out when none is free (Task 3a).</summary>
    public RoomSites Sites { get; init; } = RoomSites.Oversized;

    /// <summary>The Combat Pit routine (stage 3 plan, Task 4; owner direction): at most this many own creatures
    /// fighting in an owned Combat Pit at once; 0 (the default) leaves the Pit alone. Two pair off; 1 is refused.</summary>
    public int PitFighters { get; init; }

    /// <summary>The Imp scouting routine (stage 3 plan, Task 4; owner direction): 1 sends one own Imp at a time to
    /// look at unknown ground from unowned or neutral floor at the edge of what the player knows; 0 (the default) does not.</summary>
    public int Scouts { get; init; }

    /// <summary>Prioritize a visible narrow passage between solid rock.</summary>
    public bool ReadMapHints { get; init; } = true;

    /// <summary>Survey safe frontier tiles that advance toward a named place to take.</summary>
    public bool FrontierScouting { get; init; } = true;

    /// <summary>The Imp creation routine (rule R8; owner direction, 2026-11-15): 1 casts Create Imp when the Imps are
    /// fewer than the work wants and the mana income pays the price back (the default; owner, 2026-11-17: "4 imps are never
    /// an optimal number, at least 10"); 0 never casts it.</summary>
    public int CreateImps { get; init; } = 1;

    /// <summary>The door breaker (R35, R78): 1 possesses a party's strongest fighter at an enemy door the party has not
    /// broken; 0 (the default) leaves the door to the party. Off by default because breaking doors sooner is not always
    /// better: on Level 6a it changed the order the doors fell, and two seeds of three won near tick 19,000 instead of
    /// 10,000 (2026-11-18).</summary>
    public int PossessDoors { get; init; }

    /// <summary>The fewest non-workers this keeper must have before a party goes to break an enemy door (R78); 0 (the
    /// default) never waits. A door on the way to a place the playbook names is the reach routine's, which does not wait
    /// (the owner broke both such doors on Level 6b with his three starting Goblins, at armies of 8 and 12). This player's
    /// tuning, not the owner's: on Level 6b the bot's parties went at the hero outpost doors from tick ~1,500 with 7-8 and
    /// lost them there, while the owner left that outpost alone until about tick 5,000, his army grown from 8 to 17
    /// (2026-11-25, bot runs against the owner's capture).</summary>
    public int DoorArmy { get; init; }

    /// <summary>R8: never more own Imps than this (owner: 15 to 20, so the bot does not spend everything on Imps).</summary>
    public int MaxImps { get; init; } = 16;

    /// <summary>R8: the Imps kept whatever the dig backlog, and the most bought while the Library is still to upgrade
    /// Create Imp (an upgraded cast makes a level 4 Imp, a plain one level 1). Never above <see cref="MaxImps"/>. Ten by the
    /// owner's rule (2026-11-17).</summary>
    public int MinImps { get; init; } = 10;

    /// <summary>R8: mana never spent on an Imp, kept for the spells that attack and defend (Heal 5000, Thunderbolt 6000,
    /// Call To Arms 10000).</summary>
    public int ManaReserve { get; init; } = 15000;

    /// <summary>R8: an Imp is bought only when its price is at most this many seconds of net mana income (orb income
    /// less upkeep). A heuristic: the price climbs 1500 with each Imp, so this sets how many the income carries.</summary>
    public int ImpPriceSeconds { get; init; } = 60;

    /// <summary>How near (tiles) an enemy in sight must be to home (or the Combat Pit) to stop the peaceful routines:
    /// sending creatures to rooms, the Pit, scouting. Further off it is ignored (Level 15a's hero Guards stand in their
    /// Prison nine tiles and more from the Heart all game, Q843).</summary>
    public int EnemyNearTiles { get; init; } = 8;

    /// <summary>The trap routine (defence plan D4): at most this many own traps and trap blueprints on the corridors
    /// attackers take to the Heart, bought only with gold above <see cref="UseRoomMinGold"/>. 0 places none.</summary>
    public int MaxTraps { get; init; } = 8;

    /// <summary>While breaching is held back, no tile within this many tiles of an enemy sighting is marked.</summary>
    public int EnemyClearanceTiles { get; init; } = 3;

    /// <summary>1 keeps the gold budget (economy and assault plan E2, owner R11: "enough for payday and training"); 0 spends
    /// as before the plan.</summary>
    public int GoldBudget { get; init; } = 1;

    /// <summary>The gold budget's margin: the gold kept is the coming payday's wage bill plus this percent. Below it the
    /// player grows no room, builds no extra room, buys no trap and trains nobody; growth and extra rooms must also leave
    /// it standing once paid for.</summary>
    public int GoldMarginPercent { get; init; } = 20;

    /// <summary>The Lair grows while fewer than this many beds would be left over for the non-workers (E3, owner R12:
    /// "keep track of available slots in the lair"); its hover shows one bed per tile (<c>LairRules.Capacity</c>). 0 grows
    /// it by <see cref="LairTilesPerCreature"/> as before the plan.</summary>
    public int FreeBeds { get; init; } = 2;

    /// <summary>The Hatchery grows once at least this percent of the non-workers (and two) show the hunger chicken on
    /// their flower (E3, owner R12). 100 never grows it for hunger.</summary>
    public int HungryPercent { get; init; } = 25;

    /// <summary>1 builds a second Lair or Hatchery when an outgrown one cannot grow beside itself (E3, owner R12: "expand
    /// it, create a second one"); 0 as before the plan.</summary>
    public int SecondRooms { get; init; } = 1;

    /// <summary>With no <see cref="UseRooms"/> named, an owned Training Room is used once gold is at least this and
    /// three wage bills (E2: idle gold trains the army; Level 4 ended with 92k unspent). 0 never.</summary>
    public int TrainGold { get; init; } = 30000;

    /// <summary>The trap assault (economy and assault plan A2; owner on Level 4: "drop several creatures near ... form a
    /// party of offensive creatures, not imps, and attack together those sentry traps"): this many fighters, lifted
    /// together and dropped together beside an enemy trap whose reach covers own ground or a dig mark. 0 never; at most
    /// the actions one decision may send (<see cref="CampaignPlayerOptions.MaxActionsPerDecision"/>), or it never goes.</summary>
    public int AssaultParty { get; init; } = 4;

    /// <summary>1 keeps drops, answers and (while other ground is left) dig marks out of enemy traps' reach (A2); 0 ignores
    /// enemy traps, as before the plan.</summary>
    public int AvoidTraps { get; init; } = 1;

    /// <summary>The whole-army push (economy and assault plan A4; owner on Level 4: "drop all my creatures to rush the
    /// lord"): an attack that holds its ground while the army shrinks is no longer answered one fighter at a time; the
    /// player gathers this many fit fighters (or two thirds of its fighters, never fewer than four) and drops them
    /// together. 0 answers every attack one at a time, as before the plan.</summary>
    public int RallyParty { get; init; } = 8;

    /// <summary>Recruiting (Level 5, 2026-11-17: the Portal turned every creature away for a full Workshop and Library while
    /// 50-90k gold lay idle): with a Portal owned, no new non-worker for a while and at least this much gold over the
    /// payday budget (with strategy.gold-budget 0 there is no budget, and only this floor and the paydays the gold must cover stand),
    /// the offered room that caps portal creatures with the fewest tiles is built or grown. 0 never does.</summary>
    public int RecruitGold { get; init; } = 20000;

    /// <summary>Every problem with this strategy, empty when it may be applied. With the map's size,
    /// a dig target outside it is one.</summary>
    public IReadOnlyList<string> Validate(int? mapWidth = null, int? mapHeight = null)
    {
        var problems = new List<string>();
        if (Layout is not (PlayerLayout.Base or PlayerLayout.Closed)) { problems.Add($"Layout {Layout} is not Base or Closed"); }
        // One fighter has no one to pair with and would be lifted straight out again (the lone-victor rule).
        if (PitFighters is < 0 or 1)
        {
            problems.Add($"PitFighters {PitFighters} is neither 0 nor 2 or more");
        }

        if (Scouts is < 0 or > 1)
        {
            problems.Add($"Scouts {Scouts} is not 0 or 1");
        }

        if (CreateImps is < 0 or > 1)
        {
            problems.Add($"CreateImps {CreateImps} is not 0 or 1");
        }

        if (PossessDoors is < 0 or > 1)
        {
            problems.Add($"PossessDoors {PossessDoors} is not 0 or 1");
        }

        if (DoorArmy < 0)
        {
            problems.Add($"DoorArmy {DoorArmy} is negative");
        }

        if (MaxImps <= 0)
        {
            problems.Add($"MaxImps {MaxImps} is not positive");
        }

        if (MinImps < 0)
        {
            problems.Add($"MinImps {MinImps} is negative");   // above MaxImps, the cap wins
        }

        if (ManaReserve < 0)
        {
            problems.Add($"ManaReserve {ManaReserve} is negative");
        }

        if (MaxTraps < 0)
        {
            problems.Add($"MaxTraps {MaxTraps} is negative");
        }

        if (ImpPriceSeconds <= 0)
        {
            problems.Add($"ImpPriceSeconds {ImpPriceSeconds} is not positive");
        }

        if (Rooms is null)
        {
            problems.Add("Rooms is null");
        }
        else if (Rooms.Distinct().Count() != Rooms.Count)
        {
            problems.Add("Rooms names a room twice");
        }

        if (RoomSide <= 0)
        {
            problems.Add($"RoomSide {RoomSide} is not positive");
        }

        if (MaxOutstandingTags <= 0)
        {
            problems.Add($"MaxOutstandingTags {MaxOutstandingTags} is not positive");
        }

        if (HomeGuardTiles < 0)
        {
            problems.Add($"HomeGuardTiles {HomeGuardTiles} is negative");
        }

        if (AdvanceTicks is < 1 or > MaxAdvanceTicks)
        {
            problems.Add($"AdvanceTicks {AdvanceTicks} is outside 1 to {MaxAdvanceTicks}");
        }

        if (AttackParty < 0)
        {
            problems.Add($"AttackParty {AttackParty} is negative");
        }
        if (RoadHoldParty < 0)
        {
            problems.Add($"RoadHoldParty {RoadHoldParty} is negative");
        }
        if (RouteTake < 0)
        {
            problems.Add($"RouteTake {RouteTake} is negative");
        }

        if (TortureLimit < 0)
        {
            problems.Add($"TortureLimit {TortureLimit} is negative");
        }

        if (AttackLevels < 0)
        {
            problems.Add($"AttackLevels {AttackLevels} is negative");
        }

        if (AttackPaydays < 0)
        {
            problems.Add($"AttackPaydays {AttackPaydays} is negative");
        }

        if (AttackAt is TilePos attack && mapWidth is int attackWidth && mapHeight is int attackHeight
            && (attack.X < 0 || attack.Y < 0 || attack.X >= attackWidth || attack.Y >= attackHeight))
        {
            problems.Add("AttackAt is outside the map");
        }

        if (AttackThen is null)
        {
            problems.Add("AttackThen is null");
        }
        else
        {
            if (AttackThen.Count > 0 && AttackAt is null)
            {
                problems.Add("AttackThen needs an AttackAt to follow");
            }

            if (mapWidth is int thenWidth && mapHeight is int thenHeight
                && AttackThen.Any(t => t.X < 0 || t.Y < 0 || t.X >= thenWidth || t.Y >= thenHeight))
            {
                problems.Add("AttackThen has a tile outside the map");
            }
        }
        if (TakeRooms is null)
        {
            problems.Add("TakeRooms is null");
        }

        if (TakeAt is null)
        {
            problems.Add("TakeAt is null");
        }
        else if (mapWidth is int takeWidth && mapHeight is int takeHeight
                 && TakeAt.Any(t => t.X < 0 || t.Y < 0 || t.X >= takeWidth || t.Y >= takeHeight))
        {
            problems.Add("TakeAt names a tile outside the map");
        }

        if (ExtraRooms is null)
        {
            problems.Add("ExtraRooms is null");
        }
        else if (ExtraRooms.Distinct().Count() != ExtraRooms.Count)
        {
            problems.Add("ExtraRooms names a room twice");
        }

        if (UseRooms is null)
        {
            problems.Add("UseRooms is null");
        }
        else if (UseRooms.Distinct().Count() != UseRooms.Count)
        {
            problems.Add("UseRooms names a room twice");
        }

        if (LairTilesPerCreature < 0)
        {
            problems.Add($"LairTilesPerCreature {LairTilesPerCreature} is negative");
        }

        if (CreaturesPerHatcheryTile <= 0)
        {
            problems.Add($"CreaturesPerHatcheryTile {CreaturesPerHatcheryTile} is not positive");
        }

        if (TreasuryFullPercent is < 1 or > 100)
        {
            problems.Add($"TreasuryFullPercent {TreasuryFullPercent} is outside 1 to 100");
        }

        if (TilesPerWorkingCreature <= 0)
        {
            problems.Add($"TilesPerWorkingCreature {TilesPerWorkingCreature} is not positive");
        }

        if (UseRoomEveryTicks < 0)
        {
            problems.Add($"UseRoomEveryTicks {UseRoomEveryTicks} is negative");
        }

        if (UseRoomMinGold < 0)
        {
            problems.Add($"UseRoomMinGold {UseRoomMinGold} is negative");
        }

        if (EnemyClearanceTiles < 0)
        {
            problems.Add($"EnemyClearanceTiles {EnemyClearanceTiles} is negative");
        }

        if (EnemyNearTiles < 0)
        {
            problems.Add($"EnemyNearTiles {EnemyNearTiles} is negative");
        }

        if (GoldMarginPercent < 0)
        {
            problems.Add($"GoldMarginPercent {GoldMarginPercent} is negative");
        }

        if (GoldBudget is < 0 or > 1)
        {
            problems.Add($"GoldBudget {GoldBudget} is not 0 or 1");
        }

        if (SecondRooms is < 0 or > 1)
        {
            problems.Add($"SecondRooms {SecondRooms} is not 0 or 1");
        }

        if (FreeBeds < 0)
        {
            problems.Add($"FreeBeds {FreeBeds} is negative");
        }

        if (HungryPercent is < 1 or > 100)
        {
            problems.Add($"HungryPercent {HungryPercent} is outside 1 to 100");
        }

        if (TrainGold < 0)
        {
            problems.Add($"TrainGold {TrainGold} is negative");
        }

        if (AssaultParty < 0)
        {
            problems.Add($"AssaultParty {AssaultParty} is negative");
        }

        if (AvoidTraps is < 0 or > 1)
        {
            problems.Add($"AvoidTraps {AvoidTraps} is not 0 or 1");
        }

        if (RallyParty < 0)
        {
            problems.Add($"RallyParty {RallyParty} is negative");
        }

        if (RecruitGold < 0)
        {
            problems.Add($"RecruitGold {RecruitGold} is negative");
        }

        if (AttractionTargets is null)
        {
            problems.Add("AttractionTargets is null");
        }
        else
        {
            foreach (KeyValuePair<RoomTypeId, int> t in AttractionTargets.Where(t => t.Value <= 0))
            {
                problems.Add($"AttractionTargets[{t.Key}] {t.Value} is not positive");
            }
        }

        if (SlotTargets is null)
        {
            problems.Add("SlotTargets is null");
        }
        else
        {
            foreach (KeyValuePair<RoomTypeId, int> t in SlotTargets.Where(t => t.Value <= 0))
            {
                problems.Add($"SlotTargets[{t.Key}] {t.Value} is not positive");
            }
        }

        if (TileTargets is null)
        {
            problems.Add("TileTargets is null");
        }
        else
        {
            foreach (KeyValuePair<RoomTypeId, int> t in TileTargets.Where(t => t.Value <= 0))
            {
                problems.Add($"TileTargets[{t.Key}] {t.Value} is not positive");
            }
        }

        if (Dig == DigMode.Toward && DigTarget is null)
        {
            problems.Add("Dig Toward needs a DigTarget");
        }

        if (Dig != DigMode.Toward && DigTarget is not null)
        {
            problems.Add($"DigTarget is set but Dig is {Dig}");
        }

        if (DigTarget is TilePos target && mapWidth is int width && mapHeight is int height
            && (target.X < 0 || target.Y < 0 || target.X >= width || target.Y >= height))
        {
            problems.Add($"DigTarget ({target.X},{target.Y}) is outside the {width}x{height} map");
        }

        return problems;
    }
}
