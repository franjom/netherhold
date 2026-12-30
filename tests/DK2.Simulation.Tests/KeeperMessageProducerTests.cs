// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The keeper messages of version 661: their rows, their repeat rules and the code that posts each
/// (computer-keeper-messages.md). Research and the Workshop post theirs in ResearchTreeTests and CrateTests.</summary>
public sealed class KeeperMessageProducerTests
{
    private const byte Keeper = PlayerIds.FirstKeeper, Rival = 4;
    private const int Second = SimulationTiming.TicksPerSecond;
    private static readonly GameDatabase Db = Dk2TerrainFixture.Database();

    private static WorldState World()
    {
        return WorldState.FromMap(Db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
    }

    private static (PlayerMessageKind Kind, byte Player, int Data1, int Data2)[] Posted(WorldState world, params PlayerMessageKind[] kinds)
    {
        return [.. world.Messages.Entries.Where(m => kinds.Contains(m.Kind)).Select(m => (m.Kind, m.PlayerId.Value, m.Data1, m.Data2))];
    }

    // ---- the queue ---------------------------------------------------------------

    [Theory]
    [InlineData(PlayerMessageKind.KingArrived, 1, 20)]
    [InlineData(PlayerMessageKind.SpellResearched, 900, 10)]
    [InlineData(PlayerMessageKind.SpellUpgraded, 13, 20)]
    [InlineData(PlayerMessageKind.ResearchFinished, 0, 30)]
    [InlineData(PlayerMessageKind.ItemManufactured, 52, 30)]
    [InlineData(PlayerMessageKind.RoomCaptured, 287, 20)]
    [InlineData(PlayerMessageKind.RoomLost, 287, 20)]
    [InlineData(PlayerMessageKind.OnlyRoomDestroyed, 1, 20)]
    [InlineData(PlayerMessageKind.RoomDestroyed, 22, 20)]
    [InlineData(PlayerMessageKind.OnlyRoomDestroyed, 287, 20)]
    [InlineData(PlayerMessageKind.RoomDestroyed, 3, 0)]        // no Portal row
    [InlineData(PlayerMessageKind.OnlyRoomDestroyed, 5, 0)]    // the terminator row names a string and lasts 0 seconds
    [InlineData(PlayerMessageKind.PaydayStarted, 0, 50)]
    [InlineData(PlayerMessageKind.SpecialClaimed, 900, 10)]
    [InlineData(PlayerMessageKind.SpecialUsed, 17, 20)]
    [InlineData(PlayerMessageKind.TrainingUnpaid, 1, 20)]
    [InlineData(PlayerMessageKind.TrainingUnpaid, 2, 20)]
    public void EachKindLastsAsItsRowSays(PlayerMessageKind kind, int data1, int seconds)
    {
        WorldState world = World();
        PlayerMessage posted = world.Messages.Post(world, Keeper, kind, data1, 0)!.Value;
        Assert.Equal(((uint)(seconds * Second), true), (posted.Timeout, posted.NeedsTab));
    }

    [Theory]
    [InlineData(PlayerMessageKind.KingArrived, 5)]
    [InlineData(PlayerMessageKind.SpellUpgraded, 14)]
    [InlineData(PlayerMessageKind.ItemManufactured, 45)]
    public void AVariantOffAListWithoutADefaultRowIsDiscarded(PlayerMessageKind kind, int data1)
    {
        WorldState world = World();
        Assert.Null(world.Messages.Post(world, Keeper, kind, data1, 0));
        Assert.Empty(world.Messages.Entries);
    }

    /// <summary>0x004C46DD to 0x004C4720: row bit 0x4000 lets a repeat in; without it an unexpired record of the
    /// kind blocks one, for the same Data1 only when bit 0x8000 is set.</summary>
    [Theory]
    [InlineData(PlayerMessageKind.KingArrived, 1, 2, false, true)]
    [InlineData(PlayerMessageKind.SpellResearched, 1, 2, false, false)]
    [InlineData(PlayerMessageKind.SpellUpgraded, 1, 2, false, true)]
    [InlineData(PlayerMessageKind.ResearchFinished, 0, 0, true, true)]
    [InlineData(PlayerMessageKind.ItemManufactured, 52, 53, false, true)]
    [InlineData(PlayerMessageKind.RoomCaptured, 287, 1, false, true)]
    [InlineData(PlayerMessageKind.RoomLost, 287, 1, true, true)]
    [InlineData(PlayerMessageKind.OnlyRoomDestroyed, 1, 2, false, true)]
    [InlineData(PlayerMessageKind.RoomDestroyed, 1, 2, false, true)]
    [InlineData(PlayerMessageKind.PaydayStarted, 0, 0, false, false)]
    [InlineData(PlayerMessageKind.SpecialClaimed, 1, 2, false, false)]
    [InlineData(PlayerMessageKind.SpecialUsed, 2, 6, true, true)]
    [InlineData(PlayerMessageKind.TrainingUnpaid, 2, 1, false, true)]
    public void ARepeatIsAdmittedAsTheRowsTwoBitsSay(PlayerMessageKind kind, int first, int second, bool same, bool other)
    {
        WorldState world = World();
        world.Messages.Post(world, Keeper, kind, first, 0);
        world.Messages.Post(world, Keeper, kind, first, 0);
        Assert.Equal(same ? 2 : 1, world.Messages.Entries.Count);

        world = World();
        world.Messages.Post(world, Keeper, kind, first, 0);
        world.Messages.Post(world, Keeper, kind, second, 0);
        Assert.Equal(other ? 2 : 1, world.Messages.Entries.Count);
    }

    [Fact]
    public void OnlyTheTwoSpecialMessagesPassWhileNotificationsAreOff()
    {
        WorldState world = World();
        var off = new ActionTriggerRecord(new byte[16])   // trigger action 45
        {
            Body = new byte[8], TriggerId = 0xFFFF, Type = 45, Parameters = new Dictionary<string, long> { ["Available"] = 0 },
        };
        new TriggerExecutor(new TriggerTree([off], 0xFFFF), world.Triggers).Run(1);
        Assert.False(world.Triggers.NotificationsEnabled);
        Assert.NotNull(world.Messages.Post(world, Keeper, PlayerMessageKind.SpecialClaimed, 1, 0));
        Assert.NotNull(world.Messages.Post(world, Keeper, PlayerMessageKind.SpecialUsed, 2, 0));
        Assert.Null(world.Messages.Post(world, Keeper, PlayerMessageKind.PaydayStarted, 0, 0));
        Assert.Null(world.Messages.Post(world, Keeper, PlayerMessageKind.KingArrived, 1, 0));
    }

    /// <summary>Player +0xF56: tested at 0x004C5599, set at 0x004C56C4 by a new record only; it is saved.</summary>
    [Fact]
    public void NoRoomWithGoldIsToldOncePer120Seconds_AlsoAcrossASave()
    {
        WorldState world = World();
        var sim = new GameSimulation(Db, world, 1, []);
        Assert.NotNull(world.Messages.Post(world, Keeper, PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.NoGoldVariant, 0));
        sim.Run((120 * Second) - 1);
        Assert.Empty(world.Messages.Entries);

        GameSimulation loaded = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), Db, []);
        Assert.Equal(sim.StateHash(), loaded.StateHash());
        WorldState after = loaded.World;
        Assert.Null(after.Messages.Post(after, Keeper, PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.NoGoldVariant, 0));
        Assert.NotNull(after.Messages.Post(after, Keeper, PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.DragUnpaidVariant, 0));
        Assert.NotNull(after.Messages.Post(after, Rival, PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.NoGoldVariant, 0));
        loaded.Run(1);
        Assert.NotNull(after.Messages.Post(after, Keeper, PlayerMessageKind.TrainingUnpaid, PlayerMessageQueue.NoGoldVariant, 0));
    }

    // ---- pay day -----------------------------------------------------------------

    [Fact]
    public void PaydayIsToldToItsKeeperEvenWithNobodyToPay()
    {
        WorldState world = World();
        world.Player(Keeper).NextPaydayTick = new GameTick(3);
        var sim = new GameSimulation(Db, world, 1, [new PaydaySystem()]);
        sim.Run(3);
        Assert.Empty(world.Messages.Entries);
        sim.Run(1);
        Assert.Equal([(PlayerMessageKind.PaydayStarted, Keeper, 0, 0)],
            Posted(world, PlayerMessageKind.PaydayStarted));
    }

    /// <summary>State 187 (0x00472390): no room holds gold, or one does and cannot be reached.</summary>
    [Theory]
    [InlineData(0, PlayerMessageKind.TrainingUnpaid)]
    [InlineData(500, PlayerMessageKind.RoomUnreachable)]
    public void AWageThatCannotBeFetchedSaysWhy(int gold, PlayerMessageKind expected)
    {
        WorldState world = World();
        CreatureState goblin = world.SpawnCreature(Db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(2, 2));
        ref TileState vault = ref world.Tile(12, 9);   // in the rock, away from the keeper's room
        vault.TerrainId = Dk2TerrainFixture.TreasuryTerrain;
        vault.OwnerPlayerId = Keeper;
        vault.GoldHeld = gold;
        world.Player(Keeper).NextPaydayTick = new GameTick(1);
        new GameSimulation(Db, world, 1, [new CreatureMovementSystem(), new PaydaySystem()]).Run(20 * Second);
        Assert.True(goblin.WageOwed > 0);
        Assert.Equal([(expected, Keeper, 1, 0)],
            Posted(world, PlayerMessageKind.TrainingUnpaid, PlayerMessageKind.RoomUnreachable).Distinct());
    }

    // ---- a room drag -------------------------------------------------------------

    /// <summary>0x004C7056: the two side differences multiplied must pass 2, so 3x3 speaks, 2x3 and any row do not.</summary>
    [Theory]
    [InlineData(3, 3, 0, true)]
    [InlineData(2, 3, 0, false)]
    [InlineData(1, 3, 0, false)]
    [InlineData(3, 3, 1_000_000, false)]
    public void ADragBeyondTheKeepersMoneySaysSoWhenItIsLarge(int x, int y, int gold, bool told)
    {
        WorldState world = World();
        world.Tile(1, 1).TerrainId = Dk2TerrainFixture.TreasuryTerrain;
        world.Tile(1, 1).GoldHeld = gold;
        var sim = new GameSimulation(Db, world, 1, [new RoomBuildSystem()]);
        sim.Tick(new InputFrame([BuildRoomCommand.Rect(Keeper, RoomTypeId.Prison, 1, 1, x, y)]));
        Assert.Equal(told ? [(PlayerMessageKind.TrainingUnpaid, Keeper, 2, 0)] : [],
            Posted(world, PlayerMessageKind.TrainingUnpaid));
    }

    // ---- a hero on a room --------------------------------------------------------

    /// <summary>0x00497F43: only the blow that ends a room, by a Good creature, and by how many it had.</summary>
    [Fact]
    public void ARoomKnockedDownByAHeroIsTold_AsTheOnlyOneOrOneOfMore()
    {
        WorldState world = World();
        foreach (int x in new[] { 5, 6, 9 })
        {
            RoomRules.Place(Db, ref world.Tile(x, 5), Db.Room(RoomTypeId.Treasury), Keeper);
        }

        PlayerMessageKind[] kinds = [PlayerMessageKind.OnlyRoomDestroyed, PlayerMessageKind.RoomDestroyed];
        Fell(world, new TilePos(5, 5), PlayerIds.Good);
        Assert.Empty(Posted(world, kinds));
        Fell(world, new TilePos(6, 5), PlayerIds.Good);
        Assert.Equal([(PlayerMessageKind.RoomDestroyed, Keeper, 1, (5 << 16) | 6)], Posted(world, kinds));
        Fell(world, new TilePos(9, 5), PlayerIds.Good);
        Assert.Contains((PlayerMessageKind.OnlyRoomDestroyed, Keeper, 1, (5 << 16) | 9), Posted(world, kinds));

        world = World();
        RoomRules.Place(Db, ref world.Tile(5, 5), Db.Room(RoomTypeId.Treasury), Keeper);
        Fell(world, new TilePos(5, 5), Rival);
        Assert.Empty(Posted(world, kinds));
    }

    private static void Fell(WorldState world, TilePos at, PlayerId attacker)
    {
        var sim = new GameSimulation(Db, world, 1, [new TileWorkSystem()]);
        for (int i = 0; i < 100 && Db.RoomByTerrain(world.Tile(at).TerrainId) is not null; i++)
        {
            world.QueueWork(new TileWorkOrder(world.TileIndex(at), TileWorkKind.AttackRoom, attacker));
            sim.Tick(InputFrame.Empty);
        }

        Assert.Null(Db.RoomByTerrain(world.Tile(at).TerrainId));
    }

    // ---- specials ----------------------------------------------------------------

    /// <summary>Every arm of 0x004A3FC0 but the transfer's makes its effect at the box, for the box's owner and with
    /// heading 0, before message 49 to the user (0x004A4065 to 0x004A4FF4).</summary>
    [Theory]
    [InlineData(117, 2, 0xBA)]
    [InlineData(118, 6, 0xBC)]
    [InlineData(119, 7, 0xBD)]
    [InlineData(120, 8, 0xBE)]
    [InlineData(121, 10, 0xBF)]
    [InlineData(122, 11, 0xC0)]
    [InlineData(123, 12, 0xC1)]
    [InlineData(124, 13, 0xC2)]
    [InlineData(125, 14, 0xC3)]
    [InlineData(126, 15, 0xC4)]
    [InlineData(128, 18, 0xC7)]
    [InlineData(129, 17, 0xC6)]
    public void AUsedSpecialShowsItsEffectAndIsToldToItsUser(byte special, int variant, int effect)
    {
        WorldState world = World();
        Assert.True(Db.ObjectById(special)?.IsSpecial);
        ObjectState box = world.SpawnObject(Db, special, PlayerIds.Neutral, world.TileIndex(new TilePos(2, 2)));
        var at = new FpPosition3(new Fp32(box.PosX), new Fp32(box.PosY), new Fp32(box.PosZ));
        ListEventSink sink = Use(world, new ActivateSpecialCommand(Keeper, box.Id));
        Assert.Equal([(PlayerMessageKind.SpecialUsed, Keeper, variant, 0)], Posted(world, PlayerMessageKind.SpecialUsed));
        Assert.Equal(new ViewEffectRequest(new EffectId((ushort)effect), PlayerIds.Neutral, at), Assert.Single(BoxEffects(sink)));
        Assert.Equal(FloorHeightRules.Ordinary, at.Z.Raw);
    }

    /// <summary>0x004A4D80: variant 16, and effect 0xC5 at the target, only for a target that exists and is not the
    /// user's own.</summary>
    [Theory]
    [InlineData(Rival, true)]
    [InlineData(Keeper, false)]
    public void KillCreatureIsShownAndToldOnlyWhenItStrikes(byte owner, bool told)
    {
        WorldState world = World();
        CreatureState target = world.SpawnCreature(Db, Dk2TerrainFixture.GoblinCreatureId, owner, new TilePos(1, 1));
        ObjectState box = world.SpawnObject(Db, 127, PlayerIds.Neutral, world.TileIndex(new TilePos(2, 2)));
        var at = new FpPosition3(new Fp32(target.PosX), new Fp32(target.PosY), new Fp32(target.PosZ + FloorHeightRules.Ordinary));
        ListEventSink sink = Use(world, new ActivateSpecialCommand(Keeper, box.Id, target.Id));
        Assert.Equal(told ? [(PlayerMessageKind.SpecialUsed, Keeper, 16, 0)] : [], Posted(world, PlayerMessageKind.SpecialUsed));
        Assert.Equal(told ? [new ViewEffectRequest(new EffectId(0xC5), PlayerIds.Neutral, at)] : [], BoxEffects(sink));
    }

    /// <summary>Arm 0x8C has neither effect nor message.</summary>
    [Fact]
    public void TheTransferSpecialShowsNothing()
    {
        WorldState world = World();
        ObjectState box = world.SpawnObject(Db, 140, PlayerIds.Neutral, world.TileIndex(new TilePos(2, 2)));
        Assert.Empty(BoxEffects(Use(world, new ActivateSpecialCommand(Keeper, box.Id))));
        Assert.Null(world.ObjectById(box.Id));
        Assert.Empty(Posted(world, PlayerMessageKind.SpecialUsed));
    }

    private static ListEventSink Use(WorldState world, ActivateSpecialCommand command)
    {
        var sim = new GameSimulation(Db, world, 1, [new SpecialSystem()]);
        var sink = new ListEventSink();
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(command));
        return sink;
    }

    private static ViewEffectRequest[] BoxEffects(ListEventSink sink)
    {
        return [.. sink.Events.Where(e => e.EffectRequest is { EffectId.Value: >= 0xBA and <= 0xC7 }).Select(e => e.EffectRequest!.Value)];
    }

    // ---- a tile that changes owner -----------------------------------------------

    /// <summary>0x00450078: claiming the floor under a Special tells the claimer, once per Special while the ten
    /// seconds last; an ordinary object is not told of.</summary>
    [Fact]
    public void ClaimingTheTileUnderASpecialTellsTheClaimer()
    {
        WorldState world = World();
        var at = new TilePos(4, 2);
        ref TileState tile = ref world.Tile(at);
        tile.TerrainId = Dk2TerrainFixture.DirtPath;
        tile.OwnerPlayerId = PlayerIds.Neutral;
        world.SpawnObject(Db, Dk2TerrainFixture.LibraryBookObjectId, PlayerIds.Neutral, world.TileIndex(at));
        ObjectState box = world.SpawnObject(Db, 117, PlayerIds.Neutral, world.TileIndex(at));
        Claim(world, at);
        Assert.Equal([(PlayerMessageKind.SpecialClaimed, Keeper, box.Id, 0)], Posted(world, PlayerMessageKind.SpecialClaimed));
    }

    /// <summary>0x0044FF49 and 0x00450004: a Mana Vault tells the new owner and the old one.</summary>
    [Fact]
    public void AManaVaultThatChangesHandsTellsBothOwners()
    {
        WorldState world = World();
        var at = new TilePos(4, 2);
        ref TileState tile = ref world.Tile(at);
        tile.TerrainId = Dk2TerrainFixture.ClaimedVaultTerrain;
        tile.OwnerPlayerId = Keeper;
        SlabChain.Changed(world, Db, world.TileIndex(at), Dk2TerrainFixture.ManaVaultTerrain, Rival);
        Assert.Equal([(PlayerMessageKind.RoomCaptured, Keeper, 287, 0), (PlayerMessageKind.RoomLost, Rival, 287, 0)],
            Posted(world, PlayerMessageKind.RoomCaptured, PlayerMessageKind.RoomLost));

        // The same owner laying it again is told nothing.
        world = World();
        world.Tile(at).TerrainId = Dk2TerrainFixture.ClaimedVaultTerrain;
        world.Tile(at).OwnerPlayerId = Keeper;
        SlabChain.Changed(world, Db, world.TileIndex(at), Dk2TerrainFixture.ManaVaultTerrain, Keeper);
        Assert.Empty(world.Messages.Entries);
    }

    private static void Claim(WorldState world, TilePos at)
    {
        var sim = new GameSimulation(Db, world, 1, [new TileWorkSystem()]);
        for (int i = 0; i < 100 && world.Tile(at).OwnerPlayerId != Keeper; i++)
        {
            world.QueueWork(new TileWorkOrder(world.TileIndex(at), TileWorkKind.Claim, Keeper));
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(Keeper, world.Tile(at).OwnerPlayerId);
    }
}
