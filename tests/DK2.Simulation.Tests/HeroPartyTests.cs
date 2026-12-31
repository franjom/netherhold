// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Simulation.Tests;

/// <summary>Action 14 raising a hero party, against the read of <c>0x00519F90</c> in
/// hero-parties-and-effect-generators.md.</summary>
public class HeroPartyTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Goblin = Dk2TerrainFixture.GoblinCreatureId;
    private const byte Invader = 30;
    private const byte PointId = 3;

    [Fact]
    public void EachOccupiedSlotBecomesAHeroOnTheCornerOfTheActionPointsCentreTile_AndTheActionIsNoLongerPartial()
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 0, members:
        [
            // A level-3 leader at half gold and half health, sent to action point 9 of player 3.
            Member(Goblin, level: 3, gold: 50, health: 50, flags: 0x0B, objective: 23, target: 9, player: 3, trigger: 7, flags2: 0x05),
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0D, objective: 22),
            new GoodCreatureThing(new byte[32]),
        ]);

        TriggerRunResult result = Raise(world, database, partyId: 0, partyType: 0);

        Assert.Empty(result.Partial);
        Assert.Equal(2, world.Creatures.Count);
        CreatureState leader = world.Creatures[0];
        CreatureState follower = world.Creatures[1];
        Assert.All(world.Creatures, c =>
        {
            Assert.Equal(PlayerIds.Good, c.OwnerPlayerId);
            Assert.Equal(new TilePos(7, 5), c.Tile);
            // The tile's corner, not its centre: the handler's point is the tile times 4096.
            Assert.Equal((7 << 12, 5 << 12), (c.PosX, c.PosY));
            Assert.Equal((c.PosX, c.PosY), (c.LastPosX, c.LastPosY));
            Assert.Equal((byte)0, c.PartyId);
        });

        Assert.Equal(3, leader.Level);
        Assert.Equal((byte)0x0B, leader.Flags);
        Assert.Equal(JobType.SendToActionPoint, leader.GoodJob);
        Assert.Equal(9, leader.GoodJobActionPointId);
        Assert.Equal((byte)3, leader.GoodJobPlayerId);
        Assert.Equal((ushort)7, leader.TriggerId);
        Assert.True(leader.DestroysRooms);
        Assert.True(leader.DieInstantly);
        Assert.False(leader.IsTool);
        Assert.False(leader.IsMercenary);

        Assert.Equal(1, follower.Level);
        Assert.Equal(JobType.Wait, follower.GoodJob);
        Assert.Equal(leader.Id, follower.LeaderId);
        Assert.Equal((byte)1, follower.PositionInParty);
        Assert.Equal((byte)1, leader.PositionInParty);
        Assert.Equal(-1, leader.LeaderId);
        Assert.Equal((byte)1, world.HeroParties[0].SpawnCount);
    }

    /// <summary>Q1754: a member of type 21, the King, is told to every player (0x0051A27C); no other member is.</summary>
    [Fact]
    public void TheKingsArrivalIsToldToEveryPlayer()
    {
        const byte kingType = 21;
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 0, members:
        [
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B),
            Member(kingType, level: 1, gold: 0, health: 100, flags: 0x0B),
        ]);

        Raise(world, database, partyId: 0, partyType: 0);

        CreatureState king = Assert.Single(world.Creatures, c => c.CreatureTypeId == kingType);
        Assert.Equal(world.ActivePlayerOrder.Select(p => (PlayerMessageKind.KingArrived, p, 1, king.Id)),
            world.Messages.Entries.Select(m => (m.Kind, m.PlayerId, m.Data1, m.Data2)));
        Assert.Contains(world.Messages.Entries, m => m.PlayerId == Keeper);
    }

    /// <summary>The percentages land on a level-1 creature and the level-ups then carry health up
    /// by the maximum's growth, so a half-health level-3 member does not end at half of level 3's
    /// maximum. Gold is capped by level 1's purse. Whether DK2 really plays it that way is Q427; the
    /// arithmetic here is the handler's, instruction for instruction.</summary>
    [Fact]
    public void HalfHealthAtLevelThree_IsAppliedAtLevelOneThenCarriedUp_TheDoubleApplicationOfQ427()
    {
        (WorldState world, GameDatabase database) = World();
        CreatureDef goblin = database.CreatureById(Goblin);
        Assert.Equal(1500, goblin.Hp);
        Assert.Equal(5000, goblin.MaxGoldHeld);
        Place(world, database, partyId: 0, members: [Member(Goblin, level: 3, gold: 50, health: 50, flags: 0x0B)]);

        Raise(world, database, partyId: 0, partyType: 0);

        CreatureState hero = Assert.Single(world.Creatures);
        // 50 % of level 3's 2250 is 1125 at level 1; ×1875/1500 → 1406; ×2250/1875 → 1686.
        Assert.Equal(1686, hero.Health);
        Assert.Equal(2250, CreatureHealthRules.MaxHealth(database, goblin, hero));
        // 50 % of level 3's 5500 is 2750, under level 1's cap of 5000.
        Assert.Equal(2750, hero.GoldHeld);
    }

    [Fact]
    public void ARandomPartyLeadsWithADwarf_DrawsInvaders_ForcesKillPlayer_AndIsNotRaisedWhileAlive()
    {
        (WorldState world, GameDatabase database) = World(
            Dk2TerrainFixture.Goblin() with { CreatureId = HeroPartyRules.DwarfCreatureId, Name = "Dwarf" },
            Dk2TerrainFixture.Knight() with
            {
                CreatureId = Invader, Name = "Royal Guard",
                Flags = Dk2TerrainFixture.Knight().Flags | CreatureFlags.MpdRandomInvader,
            });
        Place(world, database, partyId: 2, members:
        [
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B, objective: 18, party: 2),
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0D, objective: 18, party: 2),
        ]);
        HeroPartyState party = world.HeroParties[0];
        var rng = new SimRandom(11);

        Assert.True(HeroPartyRules.Spawn(new StateHookContext(world, database), rng, Tree(2, 2), party, PointId, partyType: 2, _ => { }));
        Assert.Equal(HeroPartyRules.DwarfCreatureId, world.Creatures[0].CreatureTypeId);
        Assert.Equal(Invader, world.Creatures[1].CreatureTypeId);
        // No level-ups on the first raising, so the job is forced to KillPlayer.
        Assert.All(world.Creatures, c => Assert.Equal(JobType.KillPlayer, c.GoodJob));
        Assert.All(world.Creatures, c => Assert.Equal(1, c.Level));

        // Alive: the second raising does nothing, not even a count.
        Assert.True(HeroPartyRules.Spawn(new StateHookContext(world, database), rng, Tree(2, 2), party, PointId, partyType: 2, _ => { }));
        Assert.Equal(2, world.Creatures.Count);
        Assert.Equal((byte)1, party.SpawnCount);

        // Dead: the third raising buys one level-up per earlier raising and keeps the record's job.
        world.RemoveCreature(world.Creatures[0].Id);
        world.RemoveCreature(world.Creatures[0].Id);
        Assert.True(HeroPartyRules.Spawn(new StateHookContext(world, database), rng, Tree(2, 2), party, PointId, partyType: 2, _ => { }));
        Assert.Equal(2, world.Creatures.Count);
        Assert.All(world.Creatures, c => Assert.Equal(2, c.Level));
        Assert.All(world.Creatures, c => Assert.Equal(JobType.KillCreatures, c.GoodJob));
        Assert.Equal((byte)2, party.SpawnCount);
    }

    [Fact]
    public void ALevelUpCarriesHealthAcrossAsItsShareOfTheMaximum_AndStopsAtTen()
    {
        (WorldState world, GameDatabase database) = World();
        CreatureDef goblin = database.CreatureById(Goblin);
        CreatureState state = world.SpawnCreature(database, Goblin, Keeper, new TilePos(2, 2));
        state.Health = 750;

        Assert.True(CreatureLevelRules.LevelUp(new StateHookContext(world, database), goblin, state));
        Assert.Equal(2, state.Level);
        Assert.Equal(937, state.Health); // 750/1500 in 12-bit fixed point is exactly 1/2; 1875/2 truncates.

        state.Level = CreatureLevelRules.MaxLevel;
        Assert.False(CreatureLevelRules.LevelUp(new StateHookContext(world, database), goblin, state));
    }

    [Fact]
    public void TheSpawnTileIsTheActionPointsCentre_AndTheOriginWhenNoPointMatches()
    {
        (WorldState world, GameDatabase database) = World();
        Assert.Equal(new TilePos(7, 5), HeroPartyRules.SpawnTile(world, database, PointId, out bool gate));
        Assert.False(gate);
        Assert.Equal(new TilePos(0, 0), HeroPartyRules.SpawnTile(world, database, 200, out _));
    }

    /// <summary>Q1708: before the party's subtree is armed and any member is made, DK2 destroys
    /// every trap and door on the point's tile (0x0051A10B-0x0051A16A, health zeroed through the
    /// thing's <c>+0x20</c> slot, every owner and build state); the world's own door and trap
    /// updates then remove the zero-health things, so they still stand here, dead.</summary>
    [Fact]
    public void TheArrivalZeroesDoorsAndTrapsOnItsOwnTile_BeforeTheSubtreeArmsAndBeforeAnyMemberIsMade()
    {
        (WorldState world, GameDatabase database) = World();
        ThingProjection.Place(world, database,
        [
            // The point's tile: a hero trap and the keeper's door, both with their health.
            new TrapThing(new byte[16]) { X = 7, Y = 5, PlayerId = PlayerIds.Good, TrapId = Dk2TerrainFixture.HeroSentryTrapId, NumberOfShots = 1 },
            new DoorThing(new byte[20]) { X = 7, Y = 5, PlayerId = Keeper, DoorId = 1, Unknown_0011 = new byte[3] },
            // The neighbour tile: a trap the arrival must leave alone.
            new TrapThing(new byte[16]) { X = 8, Y = 5, PlayerId = PlayerIds.Good, TrapId = Dk2TerrainFixture.SentryTrapId, NumberOfShots = 1 },
        ]);
        Place(world, database, partyId: 0, members: [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B)]);

        DoorState arrivalDoor = Assert.Single(world.Doors);
        TrapState arrivalTrap = Assert.Single(world.Traps, t => t.X == 7 && t.Y == 5);
        TrapState neighbourTrap = Assert.Single(world.Traps, t => t.X != 7 || t.Y != 5);
        int neighbourHealth = neighbourTrap.Health;

        // Preconditions: the things really stand where the party arrives, with positive health.
        Assert.Equal(new TilePos(7, 5), HeroPartyRules.SpawnTile(world, database, PointId, out _));
        Assert.True(arrivalDoor.Health > 0);
        Assert.True(arrivalTrap.Health > 0);
        Assert.True(neighbourTrap.Health > 0);
        Assert.Empty(world.Creatures);

        Assert.True(HeroPartyRules.Spawn(
            new StateHookContext(world, database), null, Tree(0, 0), world.HeroParties[0], PointId, partyType: 0, _ =>
        {
            // The controls run before the intended-failing assertion, so the red on the original
            // code is the missing zeroing, not placement or setup.
            Assert.Equal(neighbourHealth, neighbourTrap.Health);
            Assert.Empty(world.Creatures);
            Assert.Equal(0, arrivalTrap.Health);
        }));

        // Zeroed, not removed: the ordinary door and trap updates remove them later.
        Assert.Equal(0, arrivalDoor.Health);
        Assert.Equal(0, arrivalTrap.Health);
        Assert.Equal(neighbourHealth, neighbourTrap.Health);
        CreatureState member = Assert.Single(world.Creatures);
        Assert.Equal(PlayerIds.Good, member.OwnerPlayerId);
    }

    [Fact]
    public void APartyIdWithNoRecordIsAnEmptySlot_NothingHappensAndTheActionSucceeds()
    {
        (WorldState world, GameDatabase database) = World();
        TriggerRunResult result = Raise(world, database, partyId: 5, partyType: 0);
        Assert.Empty(world.Creatures);
        Assert.Empty(result.Partial);
        Assert.Empty(result.Unhandled);
    }

    /// <summary>Condition 64 (<c>0x005187AD</c>): occupied templates minus members still active.
    /// A knocked-out member is missing at once, not after its dying window — as the owner's
    /// Level 2 playback showed, flag 10 turning the tick after the fourth Dwarf went to 216
    /// (ADR-0248).</summary>
    [Fact]
    public void Condition64CountsAKnockedOutMemberAsMissing_BeforeItsBodyIsGone()
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 0, members:
        [
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B),
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0D),
        ]);
        Assert.True(HeroPartyRules.Spawn(
            new StateHookContext(world, database), null, Tree(0, 0), world.HeroParties[0], PointId, partyType: 0, _ => { }));
        var sim = new GameSimulation(database, world, 7,
            [new Systems.CreatureHealthSystem()], PartyCountTree(64, partyId: 0, value: 1));

        sim.Run(SimulationTiming.TicksPerSecond);
        Assert.Equal(0, world.Triggers.Read(10));

        world.Creatures[1].Health = 0;
        sim.Run(SimulationTiming.TicksPerSecond * 2);

        Assert.True(CreatureDeathRules.IsDying(world.Creatures[1]));
        Assert.Equal(1, world.Triggers.Read(10));
    }

    [Theory]
    [InlineData(45)]
    [InlineData(64)]
    public void PermanentConversionRemovesPartyMembershipEvenAfterReturningToGood(byte condition)
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 7, members:
            [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B, party: 7)]);
        Assert.True(HeroPartyRules.Spawn(
            new StateHookContext(world, database), null, Tree(7, 0), world.HeroParties[0], PointId, partyType: 0, _ => { }));
        CreatureState hero = Assert.Single(world.Creatures);
        world.ChangeCreatureOwner(database, hero, PlayerIds.Good);
        Assert.Equal(7, hero.PartyId);

        world.ChangeCreatureOwner(database, hero, Keeper);
        Assert.Equal(HeroPartyRules.NoParty, hero.PartyId);
        world.ChangeCreatureOwner(database, hero, PlayerIds.Good);
        var sim = new GameSimulation(database, world, 7, [], PartyCountTree(condition, partyId: 7, value: 1));
        sim.Tick();
        Assert.Equal(1, world.Triggers.Read(10));
    }

    /// <summary>44 (<c>0x005185EB</c>) has no dying test either: the party has lost the leader only once it is a body (Q1988).</summary>
    [Theory]
    [InlineData(44)]
    [InlineData(45)]
    public void Conditions44And45CountADyingLeaderUntilItLeavesTheList(byte condition)
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 3, members:
            [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B, party: 3)]);
        Assert.True(HeroPartyRules.Spawn(
            new StateHookContext(world, database), null, Tree(3, 0), world.HeroParties[0], PointId, partyType: 0, _ => { }));
        CreatureState leader = Assert.Single(world.Creatures);
        leader.Health = 0;
        var sim = new GameSimulation(database, world, 7, [new Systems.CreatureHealthSystem()],
            PartyCountTree(condition, partyId: 3, value: 1));
        sim.Run(SimulationTiming.TicksPerSecond * 2);
        Assert.True(CreatureDeathRules.IsDying(leader));
        Assert.Equal(0, world.Triggers.Read(10));

        CreatureDeathRules.BecomeCorpse(world, database, leader);
        sim.Tick();
        Assert.Equal(1, world.Triggers.Read(10));
    }

    [Fact]
    public void Condition45SubtractsBothSpawnsFromOneRosterInThePartyTree()
    {
        (WorldState world, GameDatabase database) = World();
        var party = new HeroPartyThing(new byte[555])
        {
            Name = "party", TriggerId = 5, PartyId = 8,
            Members = [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B, party: 8)],
        };
        ThingProjection.Place(world, database, [party]);
        TriggerTree spawn = Tree(partyId: 8, partyType: 0);
        Assert.True(HeroPartyRules.Spawn(
            new StateHookContext(world, database), null, spawn, world.HeroParties[0], PointId, partyType: 0, _ => { }));
        TriggerTree count = PartyCountTree(45, partyId: 8, value: -1, comparison: 3);
        var tree = new TriggerTree(
        [
            .. spawn.Records,
            count.Records[0] with { TriggerId = 5, ChildTriggerId = 0xFFFE },
            count.Records[1] with { TriggerId = 0xFFFE },
        ], 1, parties: [party]);
        var sim = new GameSimulation(database, world, 7, [], tree);
        sim.Tick();
        Assert.Equal(2, world.Creatures.Count);
        Assert.Equal(1, world.Triggers.Read(10));
    }

    [Theory]
    [InlineData(44, 0)]
    [InlineData(45, 1)]
    [InlineData(64, 0)]
    public void Conditions44And64CountAMatchingKeeperCreatureAsPresent(byte condition, int expectedFlag)
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 0, members: [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B)]);
        CreatureState keeperMember = world.SpawnCreature(database, Goblin, Keeper, new TilePos(7, 5));
        keeperMember.PartyId = 0;
        var sim = new GameSimulation(database, world, 7, [], PartyCountTree(condition, partyId: 0, value: 1));

        sim.Tick();

        Assert.Equal(expectedFlag, world.Triggers.Read(10));
    }

    [Theory]
    [InlineData(44)]
    [InlineData(45)]
    [InlineData(64)]
    public void TheMembershipCountWrapsAt256BeforeSubtraction(byte condition)
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 0, members: [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B)]);
        for (int i = 0; i < 256; i++)
        {
            world.SpawnCreature(database, Goblin, PlayerIds.Good, new TilePos(7, 5)).PartyId = 0;
        }

        var sim = new GameSimulation(database, world, 7, [], PartyCountTree(condition, partyId: 0, value: 1, comparison: 3));
        sim.Tick();
        Assert.Equal(1, world.Triggers.Read(10));
    }

    /// <summary>Condition 64 in a creature tree measures the party it names, not the one the
    /// creature belongs to (<c>0x005187AD</c> reads the record's party id): a party-0 member whose
    /// tree asks about party 1 sees party 1's losses only.</summary>
    [Fact]
    public void Condition64InAMembersTreeMeasuresTheNamedParty_NotItsOwn()
    {
        (WorldState world, GameDatabase database) = World();
        Place(world, database, partyId: 0, members:
        [
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B, trigger: 7),
            Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0D),
        ]);
        ThingProjection.Place(world, database,
        [
            new HeroPartyThing(new byte[555])
            {
                Name = "other", TriggerId = 5, PartyId = 1,
                Members = [Member(Goblin, level: 1, gold: 0, health: 100, flags: 0x0B, party: 1)],
            },
        ]);
        foreach (HeroPartyState party in world.HeroParties)
        {
            Assert.True(HeroPartyRules.Spawn(
                new StateHookContext(world, database), null, Tree(0, 0), party, PointId, partyType: 0, _ => { }));
        }

        CreatureState asker = world.Creatures.Single(c => c.TriggerId == 7);
        CreatureState ownMate = world.Creatures.Single(c => c.PartyId == 0 && c.Id != asker.Id);
        CreatureState other = world.Creatures.Single(c => c.PartyId == 1);
        var sim = new GameSimulation(database, world, 7,
            [new Systems.CreatureHealthSystem()], MemberTree(asker: 7, partyId: 1, atLeast: 1));

        ownMate.Health = 0;   // its own party loses a member: not the party the tree names
        sim.Run(SimulationTiming.TicksPerSecond * 2);
        Assert.Equal(0, world.Triggers.Read(10));

        other.Health = 0;
        sim.Run(SimulationTiming.TicksPerSecond * 2);
        Assert.Equal(1, world.Triggers.Read(10));
    }

    /// <summary>A creature tree rooted at <paramref name="asker"/> asking <c>missing members of the
    /// party &gt;= atLeast</c>, setting flag 10.</summary>
    private static TriggerTree MemberTree(ushort asker, byte partyId, int atLeast)
    {
        return new TriggerTree(
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = asker, Type = 64, RepeatCount = 1,
                ChildTriggerId = 0xFFFF, NextTriggerId = 0,
                Parameters = new Dictionary<string, long>
                {
                    ["Comparison"] = 5, ["PartyId"] = partyId, ["Value"] = atLeast,
                },
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 0xFFFF, Type = 7, RepeatCount = 0,
                Parameters = new Dictionary<string, long> { ["FlagId"] = 10, ["Flag"] = 0x0A, ["Value"] = 1 },
            },
        ], 0, playerRoots: []);
    }

    /// <summary>The selected party condition sets flag 10 when its comparison succeeds.</summary>
    private static TriggerTree PartyCountTree(byte condition, byte partyId, int value, byte comparison = 5)
    {
        return new TriggerTree(
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 1, Type = condition, RepeatCount = 1,
                ChildTriggerId = 0xFFFF, NextTriggerId = 0,
                Parameters = new Dictionary<string, long>
                {
                    ["Comparison"] = comparison, ["PartyId"] = partyId, ["Value"] = value,
                },
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 0xFFFF, Type = 7, RepeatCount = 0,
                Parameters = new Dictionary<string, long> { ["FlagId"] = 10, ["Flag"] = 0x0A, ["Value"] = 1 },
            },
        ], 1, playerRoots: []);
    }

    private static (WorldState World, GameDatabase Database) World(params CreatureDef[] extra)
    {
        GameDatabase database = Dk2TerrainFixture.Database(extra);
        var world = WorldState.FromMap(
            database, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        ThingProjection.Place(world, database,
        [
            new ActionPointThing(new byte[56])
            {
                StartX = 6, StartY = 4, EndX = 8, EndY = 6, ActionPointId = PointId, Name = "",
            },
        ]);
        return (world, database);
    }

    private static void Place(WorldState world, GameDatabase database, byte partyId, GoodCreatureThing[] members)
    {
        ThingProjection.Place(world, database,
        [
            new HeroPartyThing(new byte[555])
            {
                Name = "party", TriggerId = 5, PartyId = partyId,
                Members = members,
            },
        ]);
    }

    private static GoodCreatureThing Member(
        byte creature, byte level, ushort gold, int health, byte flags,
        byte objective = 0, int target = 0, byte player = 0, ushort trigger = 0, byte flags2 = 0, byte party = 0)
    {
        return new GoodCreatureThing(new byte[32])
        {
            CreatureId = creature,
            Level = level,
            GoldHeld = gold,
            InitialHealth = health,
            Flags = flags,
            Objective = objective,
            ObjectiveTargetActionPointId = target,
            ObjectiveTargetPlayerId = player,
            TriggerId = trigger,
            Flags2 = flags2,
            PartyId = party,
        };
    }

    private static TriggerRunResult Raise(WorldState world, GameDatabase database, byte partyId, byte partyType)
    {
        return new TriggerExecutor(Tree(partyId, partyType), world.Triggers, world, database, new SimRandom(1)).Run(1);
    }

    private static TriggerTree Tree(byte partyId, byte partyType)
    {
        return new TriggerTree(
        [
            new GenericTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = 1, Type = 34, RepeatCount = 1,
                ChildTriggerId = 0xFFFF, NextTriggerId = 0,
                Parameters = new Dictionary<string, long> { ["Comparison"] = 5, ["Value"] = 0 },
            },
            new ActionTriggerRecord(new byte[16])
            {
                Body = new byte[8], TriggerId = unchecked((ushort)-1), Type = 14, RepeatCount = 0,
                Parameters = new Dictionary<string, long>
                {
                    ["PartyId"] = partyId, ["PartyType"] = partyType, ["ActionPointId"] = PointId,
                },
            },
        ], 1, playerRoots: []);
    }
}
