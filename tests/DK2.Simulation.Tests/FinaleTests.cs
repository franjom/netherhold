// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The campaign win (campaign-win-sequence.md): dispatch, the Reaper finale 228-234, the
/// celebration and the continuation.</summary>
public sealed class FinaleTests
{
    private const byte Keeper = 3;

    private static (GameSimulation Sim, ObjectState Gem, ListEventSink Events) Setup(bool withGem = true, GameMode mode = GameMode.Campaign,
        IEnumerable<DoorDef>? doors = null)
    {
        (GameDatabase basis, _, _) = SummonHornyTests.Setup();
        var gemDefinition = new ObjectDef
        {
            Name = "Portal Gem", ObjectId = TriggerExecutor.PortalGemObjectId, Flags = ObjectFlags.CanBePickedUp,
            Hp = 1, ManaValue = 0, PickUpPriority = 0, NameStringId = 0, TooltipStringId = 0,
            RoomCapacity = 0, StartState = 0, Width = new Fp32(1024), Height = new Fp32(512),
            Mass = new Fp32(4), Speed = new Fp32(0),
        };
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values, basis.Variables,
            basis.KeeperSpells.Values, objects: basis.Objects.Values.Append(gemDefinition), doors: doors, shots: basis.Shots.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [PlayerIds.Good, PlayerIds.Neutral, Keeper], gameMode: mode);
        RoomDef heart = db.Room(RoomTypeId.DungeonHeart);
        for (int y = 3; y < 8; y++)
        {
            for (int x = 3; x < 8; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), heart, Keeper);
            }
        }

        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
            {
                if (world.Tile(x, y).TerrainId != heart.TerrainId)
                {
                    world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                    world.Tile(x, y).OwnerPlayerId = Keeper;
                }
                world.Tile(x, y).SetExploredBy(Keeper);
            }
        }

        ObjectState gem = withGem
            ? world.SpawnObject(db, TriggerExecutor.PortalGemObjectId, PlayerIds.Good, 12 * world.Width + 12)
            : null!;
        if (withGem)
        {
            (gem.PosX, gem.PosY) = (CreatureState.CentreOf(12), CreatureState.CentreOf(12));
        }

        var sim = new GameSimulation(db, world, 11, SimulationSystems.Default());
        var events = new ListEventSink();
        sim.ObserveWith(events);
        return (sim, gem, events);
    }

    private static CreatureState Reaper(GameSimulation sim)
    {
        return sim.World.Creatures.Single(c => sim.Database.CreatureById(c.CreatureTypeId).Flags.HasFlag(CreatureFlags.IsHorny));
    }

    private static void Win(GameSimulation sim)
    {
        Assert.True(sim.World.EndGame(sim.Database, new PlayerId(Keeper), PlayerStatus.Won));
    }

    [Fact]
    public void ACampaignWinMakesAHiddenReaperAtALandingFiveTilesFromTheGem()
    {
        (GameSimulation sim, ObjectState gem, ListEventSink events) = Setup();
        Win(sim);

        ref PlayerState player = ref sim.World.Player(Keeper);
        CreatureState reaper = Reaper(sim);
        Assert.Equal(FinaleRules.VanishState, reaper.Dk2StateId);
        Assert.True(reaper.ReaperHidden);
        Assert.Equal(1, reaper.Level);
        Assert.Equal(FinaleRules.SequenceStarted | FinaleRules.ReaperCreated, player.Finale.Flags);
        Assert.Equal((12, 12, gem.Id), (player.Finale.GemTileX, player.Finale.GemTileY, player.Finale.GemObjectId));
        int dx = (player.Finale.PointX >> 12) - 12, dy = (player.Finale.PointY >> 12) - 12;
        Assert.True(dx * dx + dy * dy >= 25, $"landing {player.Finale.PointX:X} {player.Finale.PointY:X}");
        Assert.Equal(0x800, player.Finale.PointX & 0xFFF);
        Assert.Equal((player.Finale.PointX, player.Finale.PointY), (reaper.PosX, reaper.PosY));
        Assert.Contains(events.Events, e => e.ScriptedView is { Kind: ScriptedViewKind.CameraZoom, Value: 0x5800, Value2: 1000 });
        Assert.Contains(events.Events, e => e.ScriptedView is { Kind: ScriptedViewKind.Letterbox, Flag: true });
    }

    [Fact]
    public void TheReaperAppearsWalksToTheGemTakesItAndOpensTheWinScreen()
    {
        (GameSimulation sim, ObjectState gem, ListEventSink events) = Setup();
        Win(sim);
        CreatureState reaper = Reaper(sim);
        var seen = new List<int>();
        for (int t = 0; t < 600 && !events.Events.Any(e => e.ScriptedView?.Kind == ScriptedViewKind.WinScreen); t++)
        {
            sim.Tick(InputFrame.Empty);
            if (seen.Count == 0 || seen[^1] != reaper.Dk2StateId)
            {
                seen.Add(reaper.Dk2StateId);
            }
        }

        Assert.Equal(new[] { 228, 229, 230, 231, 232, 234, 233 }, seen);
        Assert.Null(sim.World.ObjectById(gem.Id));
        Assert.False(reaper.ReaperHidden);
        Assert.Equal(byte.MaxValue, reaper.ReaperAlpha);
        Assert.Equal(new TilePos(12, 12), reaper.Tile);
        // 0x004746CC looks the held gem's point 8000 up once and leaves the effect there (0x00509580 gets no creature id), asking nothing
        // without it (0x004746D4).
        ViewEffectRequest beam = Assert.Single(events.Events, e => e.EffectRequest?.EffectId == new EffectId(258)).EffectRequest!.Value;
        Assert.Equal(EffectPlacement.OnCreature(reaper.Id, 8000, EffectPlacementFlags.RequirePoint), beam.Placement);
        Assert.Equal((0, 0u), (beam.AttachedCreatureId, beam.AttachPoint));
        Assert.Contains(events.Events, e => e.ScriptedView is { Kind: ScriptedViewKind.CameraFollow, Value: 0 });
        long pickup = sim.World.Player(Keeper).Finale.PickupTick;
        Assert.Equal(pickup + 13 * 4 + 2, events.Events.First(e => e.ScriptedView?.Kind == ScriptedViewKind.WinScreen).Tick.Value);

        sim.Tick(InputFrame.Empty);
        Assert.Equal(FinaleRules.PickUpGemState, reaper.Dk2StateId);
        Assert.Single(events.Events, e => e.ScriptedView?.Kind == ScriptedViewKind.WinScreen);
    }

    [Fact]
    public void TheReaperTakesAGemItsDeadCarrierDropped()
    {
        // Level 1's chain: action 20 makes the gem at its carrier's point (0x0049AD7D), the carry never
        // moves it (0x0048B350), and death's drop sets it on the carrier's tile centre (0x0048B3A0).
        // A gem left without a position named the map corner, and the Reaper stayed in 232.
        (GameSimulation sim, _, ListEventSink events) = Setup(withGem: false);
        WorldState world = sim.World;
        CreatureState carrier = world.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.Good, new TilePos(12, 12));
        carrier.PosX += 0x123;
        carrier.PosY -= 0x234;
        TriggerExecutor.GivePortalGem(world, sim.Database, carrier);
        ObjectState gem = world.ObjectById(carrier.CarriedObjectId)!;
        Assert.Equal((carrier.PosX, carrier.PosY, carrier.PosZ), (gem.PosX, gem.PosY, gem.PosZ));

        carrier.PosX = CreatureState.CentreOf(14) + 0x345;
        carrier.PosY = CreatureState.CentreOf(11) - 0x456;
        carrier.Health = 0;
        for (int t = 0; t < 2000 && gem.CarriedByCreatureId >= 0; t++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(-1, gem.CarriedByCreatureId);
        Assert.Equal((CreatureState.CentreOf(14), CreatureState.CentreOf(11), 0), (gem.PosX, gem.PosY, gem.PosZ));

        Win(sim);
        ref PlayerState player = ref world.Player(Keeper);
        Assert.Equal((14, 11, gem.Id), (player.Finale.GemTileX, player.Finale.GemTileY, player.Finale.GemObjectId));
        CreatureState reaper = Reaper(sim);
        for (int t = 0; t < 600 && player.Finale.PickupTick == 0; t++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.NotEqual(0, player.Finale.PickupTick);
        Assert.Equal(new TilePos(14, 11), reaper.Tile);
        Assert.Null(world.ObjectById(gem.Id));
        Assert.Contains(events.Events, e => e.Kind == "gem_taken");
    }

    [Fact]
    public void WithNoGemTheWinOnlyRaisesTheLetterbox()
    {
        (GameSimulation sim, _, ListEventSink events) = Setup(withGem: false);
        Win(sim);
        Assert.DoesNotContain(sim.World.Creatures, c => sim.Database.CreatureById(c.CreatureTypeId).Flags.HasFlag(CreatureFlags.IsHorny));
        Assert.Equal(0u, sim.World.Player(Keeper).Finale.Flags);
        Assert.Single(events.Events, e => e.ScriptedView is not null);
        Assert.Contains(events.Events, e => e.ScriptedView is { Kind: ScriptedViewKind.Letterbox, Flag: true });
    }

    [Fact]
    public void AWinForAnotherThanTheLocalPlayerOrALossRunsNothing()
    {
        (GameSimulation sim, _, _) = Setup();
        sim.World.LocalPlayerId = new PlayerId(PlayerIds.Good);
        Win(sim);
        Assert.Equal(0u, sim.World.Player(Keeper).Finale.Flags);
        Assert.Empty(sim.World.Creatures);

        (GameSimulation lost, _, _) = Setup();
        Assert.True(lost.World.EndGame(lost.Database, new PlayerId(Keeper), PlayerStatus.Lost));
        Assert.Equal(0u, lost.World.Player(Keeper).Finale.Flags);
        Assert.Empty(lost.World.Creatures);
    }

    /// <summary>0x004C0120 kicks to state 1 only a creature that is no Reaper, not in the hand and
    /// held by no prison or pit (+0x3CB); a possessed one is kicked too.</summary>
    [Fact]
    public void ContinuingKicksFreeCreaturesButNotPrisonersOrTheHand()
    {
        (GameSimulation sim, _, _) = Setup();
        var keeper = new PlayerId(Keeper);
        CreatureState free = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, keeper, new TilePos(14, 14));
        CreatureState prisoner = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, keeper, new TilePos(15, 14));
        CreatureState possessed = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, keeper, new TilePos(16, 14));
        Win(sim);
        foreach (CreatureState c in new[] { free, prisoner, possessed })
        {
            c.Dk2StateId = FinaleRules.CelebrateState;
        }

        prisoner.PrisonOwnerPlayerId = PlayerIds.Good;
        sim.World.Player(Keeper).PossessedCreatureId = possessed.Id;
        // The kick lands before the turn's systems, which may move a kicked creature on from 1.
        sim.Tick(InputFrame.Of(new ContinueAfterResultCommand(keeper)));
        Assert.NotEqual(FinaleRules.CelebrateState, free.Dk2StateId);
        Assert.NotEqual(FinaleRules.CelebrateState, possessed.Dk2StateId);
        Assert.Equal(FinaleRules.CelebrateState, prisoner.Dk2StateId);
    }

    [Fact]
    public void APossessingKeepersFireworksWaitFourteenTurnsAndOnlyTheLocalPlayerRevealsTheMap()
    {
        (GameSimulation sim, _, _) = Setup(mode: GameMode.MyPetDungeon);
        sim.World.Player(Keeper).PossessedCreatureId = 99;
        long won = sim.World.CurrentTick.Value;
        Win(sim);
        Assert.Equal(won + 14, sim.World.Player(Keeper).Finale.FireworksTick);

        FinaleRules.RevealMap(sim.World, new PlayerId(PlayerIds.Good));
        Assert.False(sim.World.Tile(0, 0).IsExploredBy(new PlayerId(PlayerIds.Good)));
    }

    [Fact]
    public void APetDungeonWinCelebratesWithFireworksSixTurnsOn()
    {
        (GameSimulation sim, _, ListEventSink events) = Setup(mode: GameMode.MyPetDungeon);
        CreatureState goblin = sim.World.SpawnCreature(sim.Database, Dk2TerrainFixture.GoblinCreatureId, new PlayerId(Keeper), new TilePos(14, 14));
        long won = sim.World.CurrentTick.Value;
        Win(sim);

        Assert.Equal(FinaleRules.CelebrateState, goblin.Dk2StateId);
        Assert.Equal(FinaleRules.SequenceStarted, sim.World.Player(Keeper).Finale.Flags);
        Assert.Equal(won + 6, sim.World.Player(Keeper).Finale.FireworksTick);
        Assert.Contains(events.Events, e => e.ScriptedView?.Kind == ScriptedViewKind.HideGui);
        for (int t = 0; t < 8; t++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Single(events.Events, e => e.EffectRequest?.EffectId == new EffectId(320));
        Assert.Equal(0, sim.World.Player(Keeper).Finale.FireworksTick);
    }

    /// <summary>The win keys' done arm posts action 134 before action 75 (0x00405664, 0x00405697); the two touch disjoint
    /// state, so the turn they land on hashes the same in either order, and so do the turns after it.</summary>
    [Fact]
    public void TheContinueAndTheRevealCommuteWithinTheirTurn()
    {
        var keeper = new PlayerId(Keeper);
        (GameSimulation first, _, _) = Setup();
        (GameSimulation second, _, _) = Setup();
        Win(first);
        Win(second);
        first.Tick(InputFrame.Of(new ContinueAfterResultCommand(keeper), new RevealMapCommand(keeper)));
        second.Tick(InputFrame.Of(new RevealMapCommand(keeper), new ContinueAfterResultCommand(keeper)));
        Assert.Equal(first.StateHash(), second.StateHash());
        for (int t = 0; t < 20; t++)
        {
            first.Tick(InputFrame.Empty);
            second.Tick(InputFrame.Empty);
        }
        Assert.Equal(first.StateHash(), second.StateHash());
    }

    [Fact]
    public void ContinuingReopensPlaySendsTheReaperAwayAndRevealsTheMap()
    {
        (GameSimulation sim, _, ListEventSink events) = Setup();
        Win(sim);
        CreatureState reaper = Reaper(sim);
        sim.Tick(InputFrame.Of(new ContinueAfterResultCommand(new PlayerId(Keeper)), new RevealMapCommand(new PlayerId(Keeper))));

        ref PlayerState player = ref sim.World.Player(Keeper);
        Assert.Equal(PlayerStatus.Playing, player.Status);
        Assert.Equal(FinaleRules.ResultContinued | FinaleRules.Continued,
            player.Finale.Flags & (FinaleRules.ResultContinued | FinaleRules.Continued | FinaleRules.ContinuedFromConquered));
        Assert.Equal(ReaperRules.DepartingState, reaper.Dk2StateId);
        Assert.Contains(events.Events, e => e.ScriptedView is { Kind: ScriptedViewKind.Letterbox, Value: 2, Flag: false });
        Assert.True(sim.World.Tile(0, 0).IsExploredBy(new PlayerId(Keeper)));
    }

    [Fact]
    public void TheFinaleFieldsAreHashedAndSaved()
    {
        (GameSimulation sim, _, _) = Setup();
        Win(sim);
        for (int t = 0; t < 3; t++)
        {
            sim.Tick(InputFrame.Empty);
        }

        ulong before = sim.StateHash();
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, SimulationSystems.Default());
        Assert.Equal(sim.World.Player(Keeper).Finale, restored.World.Player(Keeper).Finale);
        Assert.Equal(before, restored.StateHash());

        sim.World.Player(Keeper).Finale.PickupStage ^= 1;
        Assert.NotEqual(before, sim.StateHash());
        sim.World.Player(Keeper).Finale.PickupStage ^= 1;
        Reaper(sim).ReaperHidden ^= true;
        Assert.NotEqual(before, sim.StateHash());
        Reaper(sim).ReaperHidden ^= true;
        sim.World.Player(Keeper).Finale.CameraGlideEndTick++;
        Assert.NotEqual(before, sim.StateHash());
        sim.World.Player(Keeper).Finale.CameraGlideEndTick--;
        sim.World.LocalPlayerId = new PlayerId(PlayerIds.Good);
        Assert.NotEqual(before, sim.StateHash());
    }

    /// <summary>The finale Reaper requests <c>0x32D</c> in state 230 on its first update, without a handle, after it is
    /// placed at the landing (<c>0x00474295</c>), and <c>0x32E</c> in state 233 on its first update, with its handle
    /// (<c>0x00474644</c>).</summary>
    [Fact]
    public void TheFinaleReaperRequests32dAtItsEntranceWithoutAVoiceAnd32eAsItTakesTheGemWithIt()
    {
        (GameSimulation sim, ObjectState gem, ListEventSink events) = Setup();
        Win(sim);
        CreatureState reaper = Reaper(sim);
        var where = new Dictionary<long, FpPosition3>();
        var states = new Dictionary<long, int>();
        for (int t = 0; t < 600 && !events.Events.Any(e => e.ScriptedView?.Kind == ScriptedViewKind.WinScreen); t++)
        {
            long tick = sim.World.CurrentTick.Value;
            sim.Tick(InputFrame.Empty);
            where[tick] = new FpPosition3(new Fp32(reaper.PosX), new Fp32(reaper.PosY), new Fp32(reaper.PosZ));
            states[tick] = reaper.Dk2StateId;
        }

        SimEvent[] heard = [.. events.Events.Where(e => e.ThingSound.HasValue)];
        SimEvent entrance = Assert.Single(heard, e => e.ThingSound!.Value.Event == ThingSoundEvent.ReaperArrived);
        Assert.Equal((ushort)0x32D, (ushort)ThingSoundEvent.ReaperArrived);
        Assert.Equal("CREATURE_GOBLIN", entrance.ThingSound!.Value.Category);
        Assert.False(entrance.ThingSound!.Value.Voiced);   // handle 0
        Assert.Equal(where[entrance.Tick.Value], entrance.ThingSound!.Value.Position);

        SimEvent taken = Assert.Single(heard, e => e.ThingSound!.Value.Event == ThingSoundEvent.ReaperTookGem);
        Assert.Equal((ushort)0x32E, (ushort)ThingSoundEvent.ReaperTookGem);
        Assert.Equal(SoundSourceId.Of(new CreatureId(reaper.Id)), taken.ThingSound!.Value.Source);
        Assert.True(taken.ThingSound!.Value.Voiced);
        Assert.Equal(where[taken.Tick.Value], taken.ThingSound!.Value.Position);
        Assert.Equal(new TilePos(12, 12), new TilePos((int)(taken.ThingSound!.Value.Position.X.Raw >> 12),
            (int)(taken.ThingSound!.Value.Position.Y.Raw >> 12)));
        Assert.True(entrance.Tick.Value < taken.Tick.Value);
        Assert.Null(sim.World.ObjectById(gem.Id));   // the gem went in the same update
    }

    /// <summary>State 234 (<c>0x00474F80</c>) on its own tile and the four beside it unlocks the Reaper keeper's locked door
    /// through <c>Door_SetLockMode(0)</c> (<c>0x00475040</c>), which asks <c>0xEA</c> with the door's handle.</summary>
    [Fact]
    public void TheFinaleReaperUnlockingItsKeepersDoorOnItsWayAsksEaInTheDoorsCategory()
    {
        IEnumerable<DoorDef> doors = Dk2TerrainFixture.Doors().Select(d => d with { SoundCategory = "DOOR_WOOD" });
        (GameSimulation sim, _, ListEventSink events) = Setup(doors: doors);
        var gate = new TilePos(14, 11);   // beside the Reaper's walk along row 12, from column 17 to the gem at 12
        foreach (int x in new[] { 13, 15 })
        {
            sim.World.Tile(x, 11).TerrainId = Dk2TerrainFixture.Rock;   // the walls a door needs
        }

        ThingProjection.Place(sim.World, sim.Database, [new DoorThing(new byte[20]) { X = gate.X, Y = gate.Y, PlayerId = Keeper, Flags = 1, DoorId = 1, Unknown_0011 = new byte[3] }]);
        DoorState door = sim.World.Doors.Single();
        Assert.Equal(3, door.LockMode);
        Win(sim);

        for (int t = 0; t < 600 && !events.Events.Any(e => e.ScriptedView?.Kind == ScriptedViewKind.WinScreen); t++)
        {
            sim.Tick(InputFrame.Empty);
        }

        Assert.Equal(0, door.LockMode);
        ThingSoundRequest sound = Assert.Single(events.Events.Where(e => e.ThingSound.HasValue && e.ThingSound!.Value.Event == ThingSoundEvent.DoorUnlocked)
            .Select(e => e.ThingSound!.Value));
        Assert.Equal((ushort)0xEA, (ushort)sound.Event);
        Assert.Equal("DOOR_WOOD", sound.Category);
        Assert.Equal(new SoundSourceId(SoundSourceKind.Door, door.Id), sound.Source);
        Assert.Equal(new FpPosition3(new Fp32(CreatureState.CentreOf(gate.X)), new Fp32(CreatureState.CentreOf(gate.Y)), new Fp32(0x1000)), sound.Position);
        Assert.True(sound.Voiced);
    }
}
