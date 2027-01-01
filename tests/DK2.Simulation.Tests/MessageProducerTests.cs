// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Who hears of what: the message types DK2 posts from the Portal, the Prison, the Graveyard, a rebel, a
/// refused door or trap and a fallen Heart, each driven through the system that posts it.</summary>
public sealed class MessageProducerTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;
    private const byte GoblinId = Dk2TerrainFixture.GoblinCreatureId;

    private static List<PlayerMessage> Heard(WorldState world, byte player, PlayerMessageKind kind)
    {
        return [.. world.Messages.Entries.Where(m => m.PlayerId == player && m.Kind == kind)];
    }

    private static void Paint(GameDatabase db, WorldState world, RoomTypeId type, int x0, int y0, int size)
    {
        for (int y = y0; y < y0 + size; y++)
        {
            for (int x = x0; x < x0 + size; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(type), Keeper);
            }
        }
    }

    private static WorldState FullPortals(int portals, bool lair, out GameDatabase db)
    {
        var level = new GlobalVariables();
        level.CreaturePool.Add(new CreaturePoolEntry(GoblinId, 99, Keeper));
        level.Availabilities.Add(new AvailabilityEntry(2, Keeper, GoblinId, 3));
        db = Dk2TerrainFixture.Database().ForLevel(level);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        for (int i = 0; i < portals; i++)
        {
            Paint(db, world, RoomTypeId.Portal, 2 + (i * 5), 5, 3);
        }

        if (lair)
        {
            Paint(db, world, RoomTypeId.Lair, 12, 11, 6);
        }

        for (int i = 0; i < PortalRules.CreatureCapacity(db, portals); i++)
        {
            world.SpawnCreature(db, GoblinId, Keeper, new TilePos(2, 15)).CameThroughPortal = true;
        }

        new GameSimulation(db, world, seed: 99, [new PortalSystem()]).Run(200 * SimulationTiming.TicksPerSecond);
        return world;
    }

    /// <summary>0x004DC41B-0x004DC46F: 15 below two Portals, 16 from two; one record for the 420 seconds.</summary>
    [Theory]
    [InlineData(1, PlayerMessageKind.PortalAtCreatureLimit, PlayerMessageKind.PortalsAtCreatureLimit)]
    [InlineData(2, PlayerMessageKind.PortalsAtCreatureLimit, PlayerMessageKind.PortalAtCreatureLimit)]
    public void AFullKeeperHearsThatItsPortalsAreAtTheLimit(int portals, PlayerMessageKind heard, PlayerMessageKind other)
    {
        WorldState world = FullPortals(portals, lair: true, out GameDatabase db);

        Assert.Equal(PortalRules.CreatureCapacity(db, portals), world.Creatures.Count);
        Assert.Single(Heard(world, Keeper, heard));
        Assert.Empty(Heard(world, Keeper, other));
        Assert.Empty(Heard(world, Rival, heard));
    }

    [Fact]
    public void AFullKeeperWithoutFreeLairSpaceHearsNothing()
    {
        WorldState world = FullPortals(1, lair: false, out _);

        Assert.Empty(Heard(world, Keeper, PlayerMessageKind.PortalAtCreatureLimit));
    }

    /// <summary>0x00475156.</summary>
    [Fact]
    public void TheKeeperARebelLeavesHearsOfIt()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        CreatureState vampire = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, new TilePos(2, 2));
        vampire.Anger.Lair = CreatureAngerRules.Ceiling + 1;

        new GameSimulation(db, world, seed: 42, [new CreatureAngerSystem(), new CreatureNeedsSystem(jobs: new CreatureJobSystem())])
            .Run(SimulationTiming.TicksPerSecond + RebellionRules.DefectDelayTicks);

        Assert.NotEqual(Keeper, vampire.OwnerPlayerId);
        Assert.Equal(vampire.Id, Assert.Single(Heard(world, Keeper, PlayerMessageKind.CreatureRebelled)).Data1);
    }

    private static (GameDatabase, WorldState) PrisonWorld()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        WorldState world = Dk2TerrainFixture.Sellable(
            WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]));
        Paint(db, world, RoomTypeId.Prison, 4, 3, 3);
        return (db, world);
    }

    private static CreatureState Jail(GameDatabase db, WorldState world)
    {
        CreatureState captive = world.SpawnCreature(db, GoblinId, Rival, new TilePos(5, 4));
        Assert.True(PrisonRules.Imprison(new StateHookContext(world, db), captive, Keeper, (4 * world.Width) + 5));
        return captive;
    }

    /// <summary>0x004731A6-0x004731D5: its own keeper hears, from the fifth turn on, unless allied with the jailer.</summary>
    [Theory]
    [InlineData(4, false, 1)]
    [InlineData(3, false, 0)]
    [InlineData(4, true, 0)]
    public void ACaptivesOwnKeeperHearsOfIt(int turnsBefore, bool allied, int expected)
    {
        (GameDatabase db, WorldState world) = PrisonWorld();
        if (allied)
        {
            world.SetAllied(Keeper, Rival, allied: true);
        }

        new GameSimulation(db, world, seed: 1, []).Run(turnsBefore);
        CreatureState captive = Jail(db, world);
        Assert.Empty(Heard(world, Rival, PlayerMessageKind.CreatureImprisoned));
        new GameSimulation(db, world, seed: 1, [new PrisonerSystem()]).Tick();   // 114's own turn

        List<PlayerMessage> heard = Heard(world, Rival, PlayerMessageKind.CreatureImprisoned);
        Assert.Equal(expected, heard.Count);
        Assert.All(heard, m => Assert.Equal(captive.Id, m.Data1));
        Assert.Empty(Heard(world, Keeper, PlayerMessageKind.CreatureImprisoned));
    }

    /// <summary>0x004736F0-0x00473711.</summary>
    [Fact]
    public void ThePrisonsKeeperHearsOfAHungryCaptiveWithNoFood()
    {
        (GameDatabase db, WorldState world) = PrisonWorld();
        CreatureState captive = Jail(db, world);
        captive.HungerNeed = 10_000;

        new GameSimulation(db, world, seed: 42, [new PrisonerSystem()]).Run(20 * SimulationTiming.TicksPerSecond);

        List<PlayerMessage> heard = Heard(world, Keeper, PlayerMessageKind.PrisonerHungry);
        Assert.NotEmpty(heard);
        Assert.All(heard, m => Assert.Equal(captive.Id, m.Data1));
        Assert.Empty(Heard(world, Rival, PlayerMessageKind.PrisonerHungry));
    }

    /// <summary>0x004DD99E.</summary>
    [Fact]
    public void AGraveyardsKeeperHearsOfTheVampireItRaised()
    {
        const byte corpseId = 61;
        GameDatabase db = Dk2TerrainFixture.Database(
            Dk2TerrainFixture.Goblin() with { Name = "Corpse", CreatureId = corpseId, DecomposeValue = 1000 });
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        Paint(db, world, RoomTypeId.Graveyard, 2, 2, 3);
        RoomInstance room = RoomIndex.RoomAt(world, db, (2 * world.Width) + 2)!;
        GraveyardBurialResult result = default;

        new GameSimulation(db, world, 7, [new Probe(context => result = GraveyardRules.Bury(context, room, db.CreatureById(corpseId), 1))])
            .Tick(InputFrame.Empty);

        Assert.True(result.SpawnedCreatureId > 0);
        Assert.Equal(result.SpawnedCreatureId, Assert.Single(Heard(world, Keeper, PlayerMessageKind.GraveyardRaised)).Data1);
    }

    /// <summary>0x004C365F, 0x004C3A01: a variant with no line of its own has no lifetime either (0x004C4881), so each
    /// refusal posts anew and its record is gone at the next sweep.</summary>
    [Fact]
    public void EveryDoorOrTrapBeyondTheKeepersMoneyPostsAMessage()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper, Rival]);
        for (int x = 1; x <= 8; x++)
        {
            world.Tile(x, 4).TerrainId = Dk2TerrainFixture.ClaimedPath;
            world.Tile(x, 4).OwnerPlayerId = Keeper;
        }

        byte trap = db.Traps.Keys.First(id => db.Traps[id].GoldCost > 0);
        var sim = new GameSimulation(db, world, seed: 1, [new BlueprintSystem()]);
        sim.Tick(InputFrame.Of(
            new PlaceTrapCommand(Keeper, new TilePos(3, 4), trap), new PlaceTrapCommand(Keeper, new TilePos(3, 4), trap)));

        List<PlayerMessage> heard = Heard(world, Keeper, PlayerMessageKind.TrainingUnpaid);
        Assert.Equal(2, heard.Count);
        Assert.All(heard, m => Assert.Equal(PlayerMessageQueue.BlueprintUnpaidVariant, m.Data1));

        sim.Tick();
        Assert.Empty(Heard(world, Keeper, PlayerMessageKind.TrainingUnpaid));

        world.Tile(1, 4).GoldHeld = 100_000;
        sim.Tick(InputFrame.Of(new PlaceTrapCommand(Keeper, new TilePos(3, 4), trap)));
        Assert.Empty(Heard(world, Keeper, PlayerMessageKind.TrainingUnpaid));
        Assert.Single(world.Traps);
    }

    /// <summary>0x004DA5D5-0x004DA65E: only skirmish and multiplayer, one drawn line, to everybody but the fallen.</summary>
    [Theory]
    [InlineData(GameMode.Skirmish, 1)]
    [InlineData(GameMode.Multiplayer, 1)]
    [InlineData(GameMode.Campaign, 0)]
    public void TheOthersHearOfAFallenHeart(GameMode mode, int expected)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival], gameMode: mode);
        RoomRules.Place(db, ref world.Tile(5, 5), db.Room(RoomTypeId.DungeonHeart), Keeper);
        var fallen = new PlayerId(Keeper);
        world.DamageHeart(fallen, world.Player(fallen).HeartHealth, new PlayerId(Rival));

        new GameSimulation(db, world, 1, [new HeartDestructionSystem()]).Tick();

        List<PlayerMessage> heard = Heard(world, Rival, PlayerMessageKind.RivalHeartFell);
        Assert.Equal(expected, heard.Count);
        Assert.All(heard, m => Assert.True(m.Data1 is >= 1 and <= 4 && m.Data2 == Keeper));
        Assert.Empty(Heard(world, Keeper, PlayerMessageKind.RivalHeartFell));
    }

    /// <summary>0x004DCC99-0x004DCCC8: an ordinary arrival of any type finds ten of creature type 4.</summary>
    [Theory]
    [InlineData(10, 1)]
    [InlineData(9, 0)]
    [InlineData(11, 0)]
    public void AnArrivalFindingTenDarkMistressesIsRemarkedOn(int mistresses, int expected)
    {
        var level = new GlobalVariables();
        level.CreaturePool.Add(new CreaturePoolEntry(GoblinId, 1, Keeper));
        GameDatabase db = Dk2TerrainFixture.Database().ForLevel(level);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [(byte)0, PlayerIds.Neutral, Keeper]);
        Paint(db, world, RoomTypeId.Portal, 2, 5, 3);
        Paint(db, world, RoomTypeId.Lair, 12, 11, 6);
        for (int i = 0; i < mistresses; i++)
        {
            world.SpawnCreature(db, Dk2TerrainFixture.MistressCreatureId, Keeper, new TilePos(2, 15));
        }

        new GameSimulation(db, world, seed: 99, [new PortalSystem()]).Run(30 * SimulationTiming.TicksPerSecond);

        Assert.Equal(mistresses + 1, world.Creatures.Count);
        Assert.Equal(expected, Heard(world, Keeper, PlayerMessageKind.MentorRemark).Count(m => m.Data1 == 10));
    }

    /// <summary>0x004AD9BC-0x004AD9E9: the cast that makes twenty Imps.</summary>
    [Theory]
    [InlineData(19, 1)]
    [InlineData(18, 0)]
    [InlineData(20, 0)]
    public void TheTwentiethImpIsRemarkedOn(int before, int expected)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Neutral, PlayerIds.Good, Keeper]);
        ref TileState heart = ref world.Tile(2, 2);
        heart.TerrainId = Dk2TerrainFixture.DungeonHeartTerrain;
        heart.OwnerPlayerId = Keeper;
        heart.Health = db.TerrainById(heart.TerrainId).StartingHealth;
        world.Player(Keeper).Mana = 10_000_000;
        world.SetAvailability(Keeper, AvailabilityKind.Spell, Dk2TerrainFixture.CreateImpSpellId, 3);
        for (int i = 0; i < before; i++)
        {
            world.SpawnCreature(db, CombatRules.ImpCreatureTypeId, Keeper, new TilePos(3, 3));
        }

        new GameSimulation(db, world, 5, Dk2TerrainFixture.DefaultSystems()).Tick(InputFrame.Of(
            new CreateImpCommand(Keeper, new FpPosition2(new Fp32(2 * Fp32.One + 681), new Fp32(3 * Fp32.One + 1337)))));

        Assert.Equal(before + 1, ImpSupplyRules.ImpCount(world, new PlayerId(Keeper)));
        Assert.Equal(expected, Heard(world, Keeper, PlayerMessageKind.MentorRemark).Count(m => m.Data1 == 27));
    }

    private sealed class Probe : ISimulationSystem
    {
        private readonly Action<SimulationContext> _run;

        public Probe(Action<SimulationContext> run)
        {
            _run = run;
        }

        public string Name
        {
            get
            {
                return "Probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            _run(context);
        }
    }
}
