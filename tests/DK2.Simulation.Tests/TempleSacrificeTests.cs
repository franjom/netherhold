// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public class TempleSacrificeTests
{
    [Fact]
    public void SpellCommandMatchesARecipeWithoutPayment()
    {
        (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(3, 4, 0, 0, 0, 0, 1, 20, Dk2TerrainFixture.GoblinCreatureId));
        var sim = new GameSimulation(db, world, seed: 42, [new KeeperSpellSystem()]);
        world.Player(Keeper).Mana = 0;
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Spell, 4, 4, LastCastTick: 17, LastCheckedTick: 19));
        AvailabilityState[] clocks = [.. world.Player(Keeper).Availabilities];
        sim.Tick(InputFrame.Of(Offering(Floor)));
        Assert.Single(world.Creatures, c => c.CreatureTypeId == Dk2TerrainFixture.GoblinCreatureId);
        Assert.Equal(0, world.Player(Keeper).Mana);
        Assert.Equal(clocks, world.Player(Keeper).Availabilities);
        Assert.Equal(0, Assert.Single(world.TempleSacrifices).Count);
    }

    [Fact]
    public void SpellCommandWithoutRecipePostsVariantOneToTheRoomOwner()
    {
        (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
        var sim = new GameSimulation(db, world, seed: 42, [new KeeperSpellSystem()]);
        sim.Tick(InputFrame.Of(Offering(Floor)));
        PlayerMessage message = Assert.Single(world.Messages.Entries);
        Assert.Equal(PlayerMessageKind.TempleOffering, message.Kind);
        Assert.Equal((PlayerId)Keeper, message.PlayerId);
        Assert.Equal(1, message.Data1);
        Assert.Equal(1, Assert.Single(world.TempleSacrifices).Count);
    }

    [Fact]
    public void SpellCommandOutsideARoomDoesNothing()
    {
        (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
        var sim = new GameSimulation(db, world, seed: 42, [new KeeperSpellSystem()]);
        sim.Tick(InputFrame.Of(Offering(new TilePos(0, 0))));
        Assert.Empty(world.TempleSacrifices);
        Assert.Empty(world.Messages.Entries);
    }

    private static OfferSpellToTempleCommand Offering(TilePos tile)
    {
        return new OfferSpellToTempleCommand(Keeper, 4,
            new FpPosition2(new Fp32(CreatureState.CentreOf(tile.X)), new Fp32(CreatureState.CentreOf(tile.Y))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpellPacketAcceptsAForeignTempleOrANonTempleRoom(bool nonTemple)
    {
        (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 3; x++)
            {
                ref TileState tile = ref world.TileAtIndex(world.TileIndex(new TilePos(x, y)));
                RoomRules.Place(db, ref tile, db.Room(nonTemple ? RoomTypeId.Treasury : RoomTypeId.Temple), PlayerIds.Neutral);
            }
        }
        db.Variables.Sacrifices.Add(new SacrificeEntry(3, 4, 0, 0, 0, 0, 1, 20, Dk2TerrainFixture.GoblinCreatureId));
        var sim = new GameSimulation(db, world, seed: 42, [new KeeperSpellSystem()]);
        sim.Tick(InputFrame.Of(Offering(Floor)));
        Assert.Equal(PlayerIds.Neutral, Assert.Single(world.Creatures).OwnerPlayerId);
    }
    // 004F179B clears history before allocation; failure004F180C skips reward and speech.
    [Fact]
    public void FullPoolConsumesTheMatchedRecipeWithoutRewardOrSpeech()
    {
        (GameDatabase? db, WorldState? world, GameSimulation _) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(
            TempleSacrificeRules.KeeperSpellIngredient, 4, 0, 0, 0, 0,
            1, 20, Dk2TerrainFixture.GoblinCreatureId));
        for (int i = 0; i < 448; i++)
        {
            world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(1, 1));
        }

        RoomInstance temple = Assert.Single(RoomIndex.Build(world, db), r => r.Definition.TypeId == RoomTypeId.Temple);
        SacrificeResult result = TempleSacrificeRules.OfferKeeperSpell(world, db, new SimRandom(1), temple, 4);
        Assert.True(result.Matched);
        Assert.Equal(0, result.SpeechId);
        Assert.Equal(SacrificeRewardKind.None, result.RewardKind);
        Assert.Equal(-1, result.SpawnedThingId);
        Assert.Equal(0, Assert.Single(world.TempleSacrifices).Count);
        Assert.Equal(448, world.Creatures.Count);
    }

    /// <summary>0x004F1792: every match draws one tile of the slab chain and goes on past the pool, for an object and a
    /// creature alike; an offering that matches nothing draws none (Q1599).</summary>
    [Theory]
    [InlineData(2, Dk2TerrainFixture.TempleHandObjectId)]
    [InlineData(1, Dk2TerrainFixture.GoblinCreatureId)]
    public void ARewardAppearsOnTheTileOneDrawPicksOrTheNextOutsideThePool(byte kind, byte id)
    {
        bool pastThePool = false;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
            RoomInstance temple = Assert.Single(RoomIndex.Build(world, db), r => r.Definition.TypeId == RoomTypeId.Temple);
            int pool = world.TileIndex(Floor);
            for (int i = 0; i < 9; i++)
            {
                world.TileAtIndex(temple.TileIndices[i]).SlabOrder = 9 - i;   // a chain against the index order
            }

            int[] chain = SlabChain.Order(world, temple);
            Assert.Equal(temple.TileIndices.Reverse(), chain);
            var rng = new SimRandom(seed);
            (ulong S0, ulong S1, ulong S2, ulong S3) before = rng.SaveState();

            Assert.False(TempleSacrificeRules.OfferKeeperSpell(world, db, rng, temple, 5).Matched);
            Assert.Equal(before, rng.SaveState());

            db.Variables.Sacrifices.Add(new SacrificeEntry(TempleSacrificeRules.KeeperSpellIngredient, 4, 0, 0, 0, 0, kind, 9, id));
            var peek = new SimRandom(seed);
            int pick = peek.NextInt(9);
            pastThePool |= chain[pick] == pool;
            int expected = chain[pick] == pool ? chain[(pick + 1) % 9] : chain[pick];

            SacrificeResult result = TempleSacrificeRules.OfferKeeperSpell(world, db, rng, temple, 4);

            Assert.Equal(peek.SaveState(), rng.SaveState());
            int at = kind == 2
                ? world.ObjectById(result.SpawnedThingId)!.TileIndex
                : world.TileIndex(world.CreatureById(result.SpawnedThingId)!.Tile);
            Assert.Equal(expected, at);
        }

        Assert.True(pastThePool);
    }

    private const byte Keeper = PlayerIds.FirstKeeper;
    /// <summary>The centre of a 3×3 Temple, its pool: an offering is made only there (temple-states.md §3).</summary>
    private static readonly TilePos Floor = new TilePos(2, 2);

    [Fact]
    public void StronglyInferred_OrderedSuffixMatchClearsTheWholeRoomHistory()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(
            1, Dk2TerrainFixture.GoblinCreatureId,
            1, Dk2TerrainFixture.ImpCreatureId,
            0, 0, 1, 20, Dk2TerrainFixture.VampireCreatureId));

        DropCreature(db, world, sim, Dk2TerrainFixture.BileDemonCreatureId, 2, Floor);
        DropCreature(db, world, sim, Dk2TerrainFixture.GoblinCreatureId, 3, Floor);
        DropCreature(db, world, sim, Dk2TerrainFixture.ImpCreatureId, 4, Floor);

        CreatureState reward = Assert.Single(
            world.Creatures, c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
        Assert.Equal(3, reward.Level);
        Assert.Equal(0, Assert.Single(world.TempleSacrifices).Count);
    }

    [Fact]
    public void StronglyInferred_ReversedOfferingsMissAndRemainRemembered()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(
            1, Dk2TerrainFixture.GoblinCreatureId,
            1, Dk2TerrainFixture.ImpCreatureId,
            0, 0, 1, 20, Dk2TerrainFixture.VampireCreatureId));

        DropCreature(db, world, sim, Dk2TerrainFixture.ImpCreatureId, 1, Floor);
        DropCreature(db, world, sim, Dk2TerrainFixture.GoblinCreatureId, 1, Floor);

        Assert.DoesNotContain(world.Creatures,
            c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
        Assert.Equal(2, Assert.Single(world.TempleSacrifices).Count);
    }

    [Fact]
    public void StronglyInferred_FirstMatchingRecipeInFileOrderWins()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        db.Variables.Sacrifices.Add(OneCreatureRecipe(
            Dk2TerrainFixture.GoblinCreatureId, Dk2TerrainFixture.VampireCreatureId, 25));
        db.Variables.Sacrifices.Add(OneCreatureRecipe(
            Dk2TerrainFixture.GoblinCreatureId, Dk2TerrainFixture.SkeletonCreatureId, 26));

        DropCreature(db, world, sim, Dk2TerrainFixture.GoblinCreatureId, 1, Floor);

        Assert.Contains(world.Creatures,
            c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
        Assert.DoesNotContain(world.Creatures,
            c => c.CreatureTypeId == Dk2TerrainFixture.SkeletonCreatureId);
    }

    [Fact]
    public void StronglyInferred_CreatureRewardAveragesOnlyCreatureIngredientLevels()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(
            1, Dk2TerrainFixture.GoblinCreatureId,
            2, HatcheryRules.ChickenObjectId,
            1, Dk2TerrainFixture.BileDemonCreatureId,
            1, 31, Dk2TerrainFixture.VampireCreatureId));

        DropCreature(db, world, sim, Dk2TerrainFixture.GoblinCreatureId, 3, Floor);
        DropObject(db, world, sim, HatcheryRules.ChickenObjectId, Floor);
        DropCreature(db, world, sim, Dk2TerrainFixture.BileDemonCreatureId, 8, Floor);

        CreatureState reward = Assert.Single(
            world.Creatures, c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
        Assert.Equal(5, reward.Level);
        Assert.Equal(CreatureLevelRules.MaxHealth(
            db, db.CreatureById(Dk2TerrainFixture.VampireCreatureId), 5), reward.Health);
    }

    [Fact]
    public void StronglyInferred_ObjectRewardIsNeutralAndAppearsOutsideThePool()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(
            2, HatcheryRules.ChickenObjectId, 0, 0, 0, 0,
            2, 9, Dk2TerrainFixture.TempleHandObjectId));

        DropObject(db, world, sim, HatcheryRules.ChickenObjectId, Floor);

        ObjectState reward = Assert.Single(
            world.Objects, o => o.ObjectTypeId == Dk2TerrainFixture.TempleHandObjectId);
        Assert.Equal(PlayerIds.Neutral, reward.OwnerPlayerId);
        RoomInstance temple = Assert.Single(RoomIndex.Build(world, db), r => r.Definition.TypeId == RoomTypeId.Temple);
        Assert.Contains(reward.TileIndex, temple.TileIndices);
        Assert.NotEqual(world.TileIndex(Floor), reward.TileIndex);
    }

    [Fact]
    public void StronglyInferred_GoldUsesSpeechSevenAndNeverEntersHistory()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);

        DropObject(db, world, sim, FloorGold.FloorGoldObjectId, Floor);

        Assert.Empty(world.TempleSacrifices);
        Assert.Contains(sink.Events,
            e => e.Kind == "sacrifice_gold" && e.Detail.Contains("speech=7"));

        // The pool keeps nothing of it: the pile lies there (0x0049F64B), and is answered once.
        sim.Run(5);
        ObjectState pile = Assert.Single(world.Objects, o => o.ObjectTypeId == FloorGold.FloorGoldObjectId);
        Assert.Equal((world.TileIndex(Floor), false), (pile.TileIndex, pile.InHand));
        Assert.Single(sink.Events, e => e.Kind == "sacrifice_gold");
    }

    [Fact]
    public void StronglyInferred_SeparateTempleRoomsKeepSeparateHistories()
    {
        var other = new TilePos(6, 2);
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor, other);
        db.Variables.Sacrifices.Add(new SacrificeEntry(
            1, Dk2TerrainFixture.GoblinCreatureId,
            1, Dk2TerrainFixture.ImpCreatureId,
            0, 0, 1, 20, Dk2TerrainFixture.VampireCreatureId));

        DropCreature(db, world, sim, Dk2TerrainFixture.GoblinCreatureId, 1, Floor);
        DropCreature(db, world, sim, Dk2TerrainFixture.ImpCreatureId, 1, other);

        Assert.Equal(2, world.TempleSacrifices.Count);
        Assert.All(world.TempleSacrifices, state => Assert.Equal(1, state.Count));
        Assert.DoesNotContain(world.Creatures,
            c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
    }

    [Fact]
    public void OurAnchorPolicy_ExtensionMergeAndAnchorRemovalAreDeterministic()
    {
        var left = new TilePos(1, 1);
        var right = new TilePos(3, 1);
        (GameDatabase db, WorldState world, _) = Setup(left, right);
        RememberSpell(world, db, left, 4);
        RememberSpell(world, db, right, 7);

        Paint(db, world, new TilePos(1, 2));
        TempleSacrificeRules.Reconcile(world, db);
        Assert.Equal(2, world.TempleSacrifices.Count);

        Paint(db, world, new TilePos(2, 1));
        TempleSacrificeRules.Reconcile(world, db);
        TempleSacrificeState merged = Assert.Single(world.TempleSacrifices);
        Assert.Equal((left.Y * world.Width) + left.X, merged.AnchorTileIndex);

        ref TileState oldAnchor = ref world.Tile(left);
        oldAnchor.TerrainId = Dk2TerrainFixture.ClaimedPath;
        oldAnchor.Health = db.TerrainById(Dk2TerrainFixture.ClaimedPath).StartingHealth;
        TempleSacrificeRules.Reconcile(world, db);
        Assert.Empty(world.TempleSacrifices);
    }

    [Fact]
    public void OurAnchorPolicy_OnSplitOnlyTheComponentRetainingTheAnchorInheritsHistory()
    {
        var anchor = new TilePos(1, 1);
        var bridge = new TilePos(2, 1);
        var separated = new TilePos(3, 1);
        (GameDatabase db, WorldState world, _) = Setup(anchor, bridge, separated);
        RememberSpell(world, db, anchor, 4);

        ref TileState cut = ref world.Tile(bridge);
        cut.TerrainId = Dk2TerrainFixture.ClaimedPath;
        cut.Health = db.TerrainById(Dk2TerrainFixture.ClaimedPath).StartingHealth;
        TempleSacrificeRules.Reconcile(world, db);

        TempleSacrificeState inherited = Assert.Single(world.TempleSacrifices);
        Assert.Equal((anchor.Y * world.Width) + anchor.X, inherited.AnchorTileIndex);
        Assert.Equal(1, inherited.Count);
        Assert.NotNull(RoomIndex.RoomAt(
            world, db, (separated.Y * world.Width) + separated.X));
    }

    [Fact]
    public void StronglyInferred_HistorySurvivesSnapshotAndChangesTheStateHash()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        ulong before = sim.StateHash();
        RememberSpell(world, db, Floor, 9);

        Assert.NotEqual(before, sim.StateHash());
        GameSimulation restored = WorldSnapshot.FromBytes(
            WorldSnapshot.ToBytes(sim), db, [new HandSystem(), new TempleSacrificeSystem()]);

        Assert.Equal(sim.StateHash(), restored.StateHash());
        TempleSacrificeState history = Assert.Single(restored.World.TempleSacrifices);
        Assert.Equal(1, history.Count);
    }

    /// <summary>A 3×3 Temple of the keeper's round each centre.</summary>
    private static (GameDatabase Db, WorldState World, GameSimulation Sim) Pools(params TilePos[] centres)
    {
        return Setup([.. centres.SelectMany(c => Enumerable.Range(0, 9).Select(k => new TilePos(c.X - 1 + (k % 3), c.Y - 1 + (k / 3))))]);
    }

    [Fact]
    public void AnOfferingDroppedOnATemplesRimIsNotMade_OnlyInThePool()
    {
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        db.Variables.Sacrifices.Add(OneCreatureRecipe(Dk2TerrainFixture.GoblinCreatureId, Dk2TerrainFixture.VampireCreatureId, 20));
        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(1, 1));
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, goblin.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(1, 1))));
        sim.Run(4);   // past the landing and the turn a 101 would offer it

        Assert.NotNull(world.CreatureById(goblin.Id));
        Assert.All(world.TempleSacrifices, s => Assert.Equal(0, s.Count));
        Assert.DoesNotContain(world.Creatures, c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
    }

    [Fact]
    public void StronglyInferred_ASacrificedCreatureGivesUpItsBed_WhileAnUnrelatedBedSurvives()
    {
        // 0x00488173-0x0048818B destroys the bed of every freed creature, a sacrifice included (Q1651).
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 12; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Lair), Keeper);
            }
        }

        CreatureState victim = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(12, 2));
        CreatureState bystander = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(13, 2));
        int victimBed = (1 * world.Width) + 12;
        int bystanderBed = (1 * world.Width) + 13;
        LairRules.PlaceBed(world, db, victim, victimBed);
        LairRules.PlaceBed(world, db, bystander, bystanderBed);
        Assert.NotNull(LairRules.BedOf(world, db, victim));
        Assert.NotNull(LairRules.BedOf(world, db, bystander));
        Assert.True(LairRules.BedTaken(world, db, victimBed));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, victim.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        for (int t = 0; t < 4 && world.CreatureById(victim.Id) is not null; t++)
        {
            sim.Tick();
        }

        Assert.Null(world.CreatureById(victim.Id));
        Assert.Null(LairRules.BedOf(world, db, victim));
        Assert.False(LairRules.BedTaken(world, db, victimBed));
        Assert.NotNull(LairRules.BedOf(world, db, bystander));
        Assert.True(LairRules.BedTaken(world, db, bystanderBed));
    }

    [Fact]
    public void StronglyInferred_ASacrificedPortalArrivalLowersItsPortalTallyOnce_UnrelatedTallyStays()
    {
        // 0x00488150-0x00488170 lowers the tally of the portal that stamped the freed creature (Q1652).
        (GameDatabase db, WorldState world, GameSimulation sim) = Pools(Floor);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 5; x <= 7; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Portal), Keeper);
            }
            for (int x = 9; x <= 11; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Portal), PlayerIds.Neutral);
            }
        }

        var hooks = new StateHookContext(world, db);
        CreatureState survivor = PortalRules.CreateScriptedArrival(hooks, Keeper, Dk2TerrainFixture.GoblinCreatureId, 1)!;
        CreatureState victim = PortalRules.CreateScriptedArrival(hooks, Keeper, Dk2TerrainFixture.GoblinCreatureId, 1)!;
        CreatureState bystander = PortalRules.CreateScriptedArrival(hooks, PlayerIds.Neutral, Dk2TerrainFixture.GoblinCreatureId, 1)!;
        int victimTally = PortalRules.EntranceTileIndex(world, RoomIndex.RoomAt(world, db, victim.PortalEntranceTile)!);
        int bystanderTally = PortalRules.EntranceTileIndex(world, RoomIndex.RoomAt(world, db, bystander.PortalEntranceTile)!);
        Assert.Equal(2, world.TileAtIndex(victimTally).EntranceCreaturesGenerated);
        Assert.Equal(1, world.TileAtIndex(bystanderTally).EntranceCreaturesGenerated);

        // 193 refuses the hand (HandRules.HasPickupPermission); run the entrance out and prove the arrival is pickable.
        for (int t = 0; t < 60 && world.CreatureById(victim.Id) is { Dk2StateId: PortalRules.JoiningState }; t++)
        {
            sim.Tick();
        }

        Assert.True(HandRules.HasPickupPermission(world, db, victim, Keeper));

        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, victim.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, Floor)));
        for (int t = 0; t < 4 && world.CreatureById(victim.Id) is not null; t++)
        {
            sim.Tick();
        }

        Assert.Null(world.CreatureById(victim.Id));
        Assert.Equal(1, world.TileAtIndex(victimTally).EntranceCreaturesGenerated);
        Assert.Equal(1, world.TileAtIndex(bystanderTally).EntranceCreaturesGenerated);
        Assert.NotNull(world.CreatureById(survivor.Id));
        Assert.NotNull(world.CreatureById(bystander.Id));
    }

    [Fact]
    public void ARecipeWithNoIngredientsMatchesTheFirstOfferingThatReachesIt()
    {
        // 0x004F168E: with a count of 0 the compare loop is skipped and the match stands.
        (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(3, 9, 0, 0, 0, 0, 1, 20, Dk2TerrainFixture.VampireCreatureId));
        db.Variables.Sacrifices.Add(new SacrificeEntry(0, 0, 0, 0, 0, 0, 1, 21, Dk2TerrainFixture.GoblinCreatureId));
        new GameSimulation(db, world, seed: 42, [new KeeperSpellSystem()]).Tick(InputFrame.Of(Offering(Floor)));

        Assert.Equal(Dk2TerrainFixture.GoblinCreatureId, Assert.Single(world.Creatures).CreatureTypeId);
        Assert.Equal(0, Assert.Single(world.TempleSacrifices).Count);
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(0, 0, 3)]
    public void AnEmptyIngredientSlotIsClosedUp(byte first, byte second, byte third)
    {
        // 0x0051DB30 stores only the slots with a type and counts them.
        (GameDatabase db, WorldState world, GameSimulation _) = Pools(Floor);
        db.Variables.Sacrifices.Add(new SacrificeEntry(first, 0, second, 4, third, 4, 1, 20, Dk2TerrainFixture.GoblinCreatureId));
        new GameSimulation(db, world, seed: 42, [new KeeperSpellSystem()]).Tick(InputFrame.Of(Offering(Floor)));

        Assert.Single(world.Creatures);
    }

    private static SacrificeEntry OneCreatureRecipe(byte input, byte output, byte speech)
    {
        return new SacrificeEntry(1, input, 0, 0, 0, 0, 1, speech, output);
    }

    private static (GameDatabase Db, WorldState World, GameSimulation Sim) Setup(
        params TilePos[] temples)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Neutral, Keeper]);
        foreach (TilePos temple in temples)
        {
            Paint(db, world, temple);
        }

        // The keeper's own creature dropped in the pool lands and is offered by 101 (ADR-0847), so the creature
        // update steps follow the hand.
        return (db, world, new GameSimulation(db, world, seed: 42,
            [new HandSystem(), new TempleSacrificeSystem(), new CreatureStatusSystem(), new ImpTaskSystem(),
             new CreatureMovementSystem(), new CreatureJobSystem(), new ObjectMovementSystem()]));
    }

    private static void Paint(GameDatabase db, WorldState world, TilePos tile)
    {
        ref TileState state = ref world.Tile(tile);
        RoomRules.Place(db, ref state, db.Room(RoomTypeId.Temple), Keeper);
    }

    private static void DropCreature(
        GameDatabase db, WorldState world, GameSimulation sim,
        byte creatureTypeId, int level, TilePos temple)
    {
        CreatureState creature = world.SpawnCreature(db, creatureTypeId, Keeper, new TilePos(2, 2));
        creature.Level = level;
        creature.Health = CreatureLevelRules.MaxHealth(db, db.CreatureById(creatureTypeId), level);
        sim.Tick(InputFrame.Of(new TakeCreatureCommand(Keeper, creature.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, temple)));
        // It lands next turn in 101, which offers it the turn after.
        for (int t = 0; t < 4 && world.CreatureById(creature.Id) is not null; t++)
        {
            sim.Tick();
        }

        Assert.Null(world.CreatureById(creature.Id));
    }

    private static void DropObject(
        GameDatabase db, WorldState world, GameSimulation sim, byte objectTypeId, TilePos temple)
    {
        ObjectState thing = world.SpawnObject(db, objectTypeId, Keeper, (2 * world.Width) + 2);
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, thing.Id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, temple)));
        sim.Run(3);   // the fall, the landing and the Temple's state
    }

    private static void RememberSpell(
        WorldState world, GameDatabase db, TilePos templeTile, byte spellId)
    {
        RoomInstance room = RoomIndex.RoomAt(world, db, world.TileIndex(templeTile))!;
        TempleSacrificeRules.OfferKeeperSpell(world, db, new SimRandom(1), room, spellId);
    }
}
