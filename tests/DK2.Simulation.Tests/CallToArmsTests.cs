// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>Call to Arms against the binary's rules (call-to-arms.md, ADR-0279): the cast, the
/// flag's process, who answers, the three heeding states, relocation, the slap, the mana and the
/// gates other mechanics read.</summary>
public sealed class CallToArmsTests
{
    private const byte Keeper = 3, Rival = 4;
    private static readonly TilePos Flag = new TilePos(8, 8);

    // The fixture's flag definition has no sound category, so the Q1912 tests give it one; the flag's
    // shipped category is not read here and is not claimed.
    private const string FlagSoundCategory = "OBJECT_CALL_TO_ARMS_FLAG";

    [Fact]
    public void AnimatedFlagWaitsForAppearanceAndFadeBeforeItsTransitions()
    {
        (GameDatabase? fixture, WorldState _) = Setup();
        var slots = new CreatureAnimationTiming[9];
        slots[0] = slots[6] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 30, FramesPerSecond = 30 };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: fixture.KeeperSpells.Values,
            objects: fixture.Objects.Values.Select(o => o.ObjectId == 10 ? o with { ArtSlots = slots } : o));
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [0, 1, Keeper, Rival]);
        ObjectState flag = world.SpawnObject(db, 10, Keeper, 168);
        flag.ProcessState = CallToArmsRules.Activating;
        var simulation = new GameSimulation(db, world, 1, [new CallToArmsSystem()]);
        for (int i = 0; i < 4; i++)
        {
            simulation.Tick();
        }

        Assert.Equal(CallToArmsRules.Activating, flag.ProcessState);
        simulation.Tick();
        Assert.Equal(CallToArmsRules.Recalling, flag.ProcessState);
        Assert.Equal(4, flag.AnimationStartedTick);
        flag.ProcessState = CallToArmsRules.Fading;
        simulation.Tick();
        Assert.Equal(CallToArmsRules.Faded, flag.ProcessState);
        Assert.Contains(flag, world.Objects);
        for (int i = 0; i < 4; i++)
        {
            simulation.Tick();
        }

        Assert.DoesNotContain(flag, world.Objects);
    }

    private static (GameDatabase Db, WorldState World) Setup(int mana = 20000, bool rivalStrip = false)
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(20, 20), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = Dk2TerrainFixture.ClaimedPath;
                tile.OwnerPlayerId = rivalStrip && x >= 15 ? Rival : Keeper;
            }
        }

        world.Player(Keeper).Mana = mana;
        world.SetAvailability(Keeper, AvailabilityKind.Spell, CallToArmsRules.SpellId, 3);
        return (db, world);
    }

    private static GameSimulation Sim(GameDatabase db, WorldState world, params ISimulationSystem[] more)
    {
        ISimulationSystem[] core = [new KeeperSpellSystem(), new CreatureMovementSystem(), new ShotSystem(), new CallToArmsSystem()];
        return new GameSimulation(db, world, 1, [.. core, .. more]);
    }

    /// <summary>The DK2 turn of the tick just run.</summary>
    private static uint CallToArmsTurn(WorldState world)
    {
        return (uint)world.CurrentTick.Value;
    }

    private static CastSpellAtPlaceCommand Cast(TilePos at, byte player = Keeper)
    {
        return new CastSpellAtPlaceCommand(player, CallToArmsRules.SpellId, CreatureState.CentreOf(at.X), CreatureState.CentreOf(at.Y));
    }

    private static CreatureState Goblin(WorldState world, GameDatabase db, int x, int y, byte owner = Keeper)
    {
        return world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, owner, new TilePos(x, y));
    }

    private static ObjectState? FlagOf(WorldState world, byte player = Keeper)
    {
        return world.ObjectById(world.Player(player).CallToArms.ObjectId);
    }

    [Fact]
    public void ACastPaysMakesTheFlagRaisesTheCallAndRecruitsTheOwnersNonWorkersOnly()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        CreatureState fighter = Goblin(world, db, 10, 10);
        CreatureState imp = world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(11, 10));
        CreatureState foreign = Goblin(world, db, 12, 12, Rival);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);

        sim.Tick(InputFrame.Of(Cast(Flag)));

        Assert.Equal(10000, world.Player(Keeper).Mana);
        Assert.Equal(10000, world.Player(Keeper).OneShotManaSpent);
        AvailabilityState entry = Assert.Single(world.Player(Keeper).Availabilities, row => row.Kind == AvailabilityKind.Spell && row.TypeId == CallToArmsRules.SpellId);
        Assert.Equal((1L, 1L), (entry.LastCastTick, entry.LastCheckedTick));
        Assert.Empty(world.Shots);
        ObjectState flag = Assert.Single(world.Objects, o => o.ObjectTypeId == CallToArmsRules.ObjectTypeId);
        Assert.Equal((Keeper, 8 * 20 + 8), (flag.OwnerPlayerId, flag.TileIndex));
        CallToArmsState call = world.Player(Keeper).CallToArms;
        Assert.True(call.On);
        Assert.Equal((flag.Id, Flag), (call.ObjectId, call.Tile));
        // Turn 1 plus 10000 / 90 seconds of four turns: the prepaid period (0x004C1A90).
        Assert.Equal(1u + 111 * 4, call.ManaTick);
        Assert.Equal(CallToArmsRules.Recalling, flag.ProcessState);
        Assert.Equal((CallToArmsRules.GoingState, true), (fighter.Dk2StateId, fighter.HeedingCallToArms));
        Assert.Equal(CreatureActivity.HeedingCallToArms, fighter.Activity);
        Assert.False(imp.HeedingCallToArms);
        Assert.False(foreign.HeedingCallToArms);
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_raised");
    }

    /// <summary>The recall runs once a game second, and every third run raises effect 330 at the flag
    /// with its owner (<c>0x0049FCB0</c>, ADR-0771).</summary>
    [Fact]
    public void EveryThirdRecallRaisesTheFlagsEffect()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        ObjectState flag = FlagOf(world)!;
        flag.Heading = 0x123;
        int recalls = 0;
        for (int i = 0; i < 40; i++)
        {
            long deadline = flag.ProcessDeadline;
            bool recalling = flag.ProcessState == CallToArmsRules.Recalling;
            sim.Tick();
            if (recalling && flag.ProcessDeadline != deadline)
            {
                recalls++;
            }
        }

        ViewEffectRequest[] effects = [.. sink.Events
            .Where(e => e.EffectRequest is { } r && r.EffectId == new EffectId(CallToArmsRules.RecallEffectId))
            .Select(e => e.EffectRequest!.Value)];
        Assert.Equal(recalls / 3, effects.Length);
        Assert.True(effects.Length >= 2);
        Assert.All(effects, r => Assert.Equal((new PlayerId(Keeper), flag.PosX, flag.PosY, flag.PosZ, new Dk2Angle(0x123)),
            (r.Owner, r.Position.X.Raw, r.Position.Y.Raw, r.Position.Z.Raw, r.Heading)));
    }

    [Theory]
    [InlineData(0, KeeperSpellRefusal.UnsupportedSpell)]
    [InlineData(1, KeeperSpellRefusal.UnsupportedFlags)]
    [InlineData(2, KeeperSpellRefusal.NoSpellEntry)]
    [InlineData(3, KeeperSpellRefusal.Mana)]
    [InlineData(4, KeeperSpellRefusal.Location)]
    [InlineData(5, KeeperSpellRefusal.None)]
    public void RefusalsFollowThePositionHelperAndLocationFourIgnoresOwnership(int change, KeeperSpellRefusal expected)
    {
        (GameDatabase? db, WorldState? world) = Setup(rivalStrip: true);
        CastSpellAtPlaceCommand cast = Cast(Flag);
        switch (change)
        {
            case 0: cast = cast with { SpellId = 6 }; break;
            case 1: cast = cast with { Flags = 2 }; break;
            case 2: world.Player(Keeper).Availabilities.Clear(); break;
            case 3: world.Player(Keeper).Mana = 9999; break;
            case 4: world.Tile(Flag).TerrainId = Dk2TerrainFixture.Rock; break;
            case 5: cast = Cast(new TilePos(16, 8)); break; // the rival's land
        }
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        int mana = world.Player(Keeper).Mana;
        sim.Tick(InputFrame.Of(cast));
        SimEvent verdict = Assert.Single(sink.Events, e => e.System == "keeper_spells");
        Assert.Contains($"reason={expected}", verdict.Detail);
        if (expected != KeeperSpellRefusal.None)
        {
            Assert.Equal(mana, world.Player(Keeper).Mana);
            Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == CallToArmsRules.ObjectTypeId);
            Assert.False(world.Player(Keeper).CallToArms.On);
        }
        else
        {
            Assert.True(world.Player(Keeper).CallToArms.On);
        }
    }

    [Theory]
    [InlineData(RoomTypeId.Prison, false)]
    [InlineData(RoomTypeId.Prison, true)]
    [InlineData(RoomTypeId.Portal, false)]
    [InlineData(RoomTypeId.Portal, true)]
    public void TargetFourRefusesOnlyTheCastersOwnSpecialRoomInteriors(RoomTypeId kind, bool foreign)
    {
        (GameDatabase? db, WorldState? world) = Setup();
        byte terrain = db.Rooms.Values.Single(r => r.TypeId == kind).TerrainId;
        for (int y = 6; y <= 10; y++)
        {
            for (int x = 6; x <= 10; x++)
            {
                world.Tile(x, y).TerrainId = terrain;
                world.Tile(x, y).OwnerPlayerId = foreign ? Rival : Keeper;
            }
        }

        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        string expected = foreign ? "reason=None" : "reason=Target";
        Assert.Contains(expected, Assert.Single(sink.Events, e => e.System == "keeper_spells").Detail);
    }

    [Fact]
    public void TheHeedingCreatureWalksToTheFlagAndMillsWithinTwoTilesOfIt()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        CreatureState fighter = Goblin(world, db, 14, 14);
        GameSimulation sim = Sim(db, world);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        Assert.Equal(CallToArmsRules.GoingState, fighter.Dk2StateId);
        sim.Tick();
        // 190 routed and handed over to the walk resuming 191.
        Assert.Equal((6, CallToArmsRules.ArrivedState), (fighter.Dk2StateId, fighter.UtilityNewState));
        Assert.Equal(CreatureActivity.HeedingCallToArms, fighter.Activity);

        bool milled = false;
        for (int tick = 0; tick < 400; tick++)
        {
            sim.Tick();
            int resolved = NeedRules.ResolvedStateId(fighter);
            if (resolved == CallToArmsRules.MillingState)
            {
                milled = true;
                Assert.True(Math.Max(Math.Abs(fighter.Tile.X - Flag.X), Math.Abs(fighter.Tile.Y - Flag.Y)) <= 2,
                    $"tick {tick}: at {fighter.Tile}");
            }
            Assert.True(fighter.HeedingCallToArms);
        }
        Assert.True(milled);
        Assert.Equal(CallToArmsRules.Recalling, FlagOf(world)!.ProcessState);
    }

    [Fact]
    public void AnUnreachableFlagIsNotRecruitedForAndIdleReportsMessage84()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        // The flag stands on an island of floor inside rock.
        for (int y = 6; y <= 10; y++)
        {
            for (int x = 6; x <= 10; x++)
            {
                if (x != 8 || y != 8)
                {
                    world.Tile(x, y).TerrainId = Dk2TerrainFixture.Rock;
                }
            }
        }

        CreatureState fighter = Goblin(world, db, 14, 14);
        Dk2TerrainFixture.SetKnownIdentities(world);
        GameSimulation sim = Sim(db, world, new CreatureJobSystem());
        sim.Tick(InputFrame.Of(Cast(Flag)));
        Assert.True(world.Player(Keeper).CallToArms.On);
        Assert.False(fighter.HeedingCallToArms);
        sim.Run(2);
        PlayerMessage message = Assert.Single(world.Messages.Entries, m => m.Kind == PlayerMessageKind.CallToArmsUnreachable);
        Assert.Equal((Keeper, 0, 0, (uint)SimulationTiming.TicksFromSeconds(50)), (message.PlayerId, message.Data1, message.Data2, message.Timeout));
        Assert.False(fighter.HeedingCallToArms);
        // 89 goes on past the message to its chooser and fallback, 3, which wanders in 87 or plays
        // an idle action (ADR-0574, ADR-0228): not walking to the flag.
        Assert.Contains(fighter.Dk2StateId, new[] { CreatureJobSystem.DoingNothingState, ImpStates.Wandering });
        Assert.False(fighter.HeedingCallToArms);
    }

    [Fact]
    public void RecastingElsewhereFadesTheOldFlagMovesTheCallAndKeepsThePrepaidClock()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        CreatureState fighter = Goblin(world, db, 10, 10);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int first = world.Player(Keeper).CallToArms.ObjectId;
        uint prepaid = world.Player(Keeper).CallToArms.ManaTick;
        sim.Run(5);

        var elsewhere = new TilePos(14, 14);
        sim.Tick(InputFrame.Of(Cast(elsewhere)));

        Assert.Equal(0, world.Player(Keeper).Mana);
        CallToArmsState call = world.Player(Keeper).CallToArms;
        Assert.True(call.On);
        Assert.NotEqual(first, call.ObjectId);
        Assert.Equal((elsewhere, prepaid), (call.Tile, call.ManaTick));
        // The old flag fades over the next two ticks (20, then 19) and is gone.
        sim.Run(2);
        Assert.Null(world.ObjectById(first));
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_faded");
        Assert.Single(world.Objects, o => o.ObjectTypeId == CallToArmsRules.ObjectTypeId);
        Assert.True(fighter.HeedingCallToArms);
        for (int tick = 0; tick < 400; tick++)
        {
            sim.Tick();
        }

        Assert.True(Math.Max(Math.Abs(fighter.Tile.X - elsewhere.X), Math.Abs(fighter.Tile.Y - elsewhere.Y)) <= 2, $"at {fighter.Tile}");
    }

    [Fact]
    public void RecastingWhileTheFlagIsInTheHandSpendsTheManaAndTheNewFlagRemovesItself()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, new HandSystem());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int first = world.Player(Keeper).CallToArms.ObjectId;
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, first)));
        Assert.True(world.ObjectById(first)!.InHand);

        sim.Tick(InputFrame.Of(Cast(new TilePos(14, 14))));

        Assert.Equal(0, world.Player(Keeper).Mana);
        // 0x004ADEB7 finds no flag standing, so a second one is made and its activation removes it (0x004BDDD9).
        Assert.Equal(2, sink.Events.Count(e => e.Kind == "shot_object_created"));
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_refused");
        Assert.Equal((first, Flag), (world.Player(Keeper).CallToArms.ObjectId, world.Player(Keeper).CallToArms.Tile));
        Assert.Single(world.Objects, o => o.ObjectTypeId == CallToArmsRules.ObjectTypeId);
    }

    /// <summary>The interface is told of a cast's flag only when none stands (<c>0x004ADEB7</c>-<c>0x004ADF0A</c>): the first
    /// cast and one beside a flag in the hand, not one that moves a standing flag.</summary>
    [Fact]
    public void TheViewHearsOfACastOnlyWhileNoFlagStands()
    {
        (GameDatabase? db, WorldState? world) = Setup(mana: 40000);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, new HandSystem());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag) with { X = 8 * 4096 + 100, Y = 8 * 4096 + 4000 }));
        ScriptedViewRequest raised = Assert.Single(Raised());
        Assert.Equal((new PlayerId(Keeper), 8 * 4096 + 100, 8 * 4096 + 4000), (raised.Player, raised.Value, raised.Value2));

        sim.Tick(InputFrame.Of(Cast(new TilePos(14, 14))));
        Assert.Single(Raised());

        sim.Run(3);
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, world.Player(Keeper).CallToArms.ObjectId)));
        sim.Tick(InputFrame.Of(Cast(Flag)));
        Assert.Equal(2, Raised().Length);

        ScriptedViewRequest[] Raised()
        {
            return [.. sink.Events.Where(e => e.ScriptedView is { Kind: ScriptedViewKind.CallToArmsRaised }).Select(e => e.ScriptedView!.Value)];
        }
    }

    /// <summary>The flag stands where the cast was aimed, not on its tile's centre (<c>0x004ADE1D</c>-<c>0x004ADF45</c>).</summary>
    [Fact]
    public void TheFlagStandsAtTheCastsExactPoint()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        GameSimulation sim = Sim(db, world);
        sim.Tick(InputFrame.Of(Cast(Flag) with { X = 8 * 4096 + 100, Y = 8 * 4096 + 4000 }));
        ObjectState flag = FlagOf(world)!;
        Assert.Equal((8 * 4096 + 100, 8 * 4096 + 4000, 8 * 20 + 8), (flag.PosX, flag.PosY, flag.TileIndex));
        Assert.Equal(Flag, world.Player(Keeper).CallToArms.Tile);
    }

    /// <summary>From a real cast on the default systems: with the purse empty the spell's recharge stands still
    /// (<c>0x004BB5C1</c>), and it goes on once the price is there again.</summary>
    [Fact]
    public void ACastSpellDoesNotRechargeOnAnEmptyPurse()
    {
        (GameDatabase? fixture, WorldState _) = Setup();
        KeeperSpellDef spell = fixture.KeeperSpellById(CallToArmsRules.SpellId)! with { CooldownRaw = 60 * Fp32.One };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: fixture.KeeperSpells.Values.Select(s => s.Name == spell.Name ? spell : s),
            objects: fixture.Objects.Values, shots: fixture.Shots.Values);
        (GameDatabase _, WorldState? world) = Setup();
        var sim = new GameSimulation(db, world, 1, SimulationSystems.Default());
        sim.Tick(InputFrame.Of(Cast(Flag)));
        Assert.NotNull(FlagOf(world));
        Run(20, 0);
        long left = Left();
        Assert.InRange(left, 1, KeeperSpellRules.CooldownTicks(spell.CooldownRaw));
        Run(20, 0);
        Assert.Equal(left, Left());
        Run(20, spell.ManaCost * 2);
        Assert.Equal(left - 20, Left());

        void Run(int ticks, int mana)
        {
            for (int i = 0; i < ticks; i++)
            {
                world.Player(Keeper).Mana = mana;
                sim.Tick();
            }
        }

        long Left()
        {
            return KeeperSpellRules.CooldownRemaining(
                world.Player(Keeper).Availabilities.Single(a => a.TypeId == CallToArmsRules.SpellId), spell, world.CurrentTick);
        }
    }

    /// <summary>A flag in the hand costs nothing and is never taken down for want of mana (<c>0x004C00B4</c>).</summary>
    [Fact]
    public void AFlagInTheHandCostsNothingAndOutlastsAnEmptyPurse()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, new HandSystem(), new ManaSystem());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int id = world.Player(Keeper).CallToArms.ObjectId;
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, id)));
        Assert.True(world.ObjectById(id)!.InHand);
        ref PlayerState player = ref world.Player(Keeper);
        player.CallToArms = player.CallToArms with { ManaTick = 1 };
        Assert.Equal(0, CallToArmsRules.UpkeepPerSecond(world, db, player, 100));
        for (int i = 0; i < 12; i++)
        {
            world.Player(Keeper).Mana = -100_000;
            sim.Tick();
        }

        Assert.DoesNotContain(sink.Events, e => e.Kind == "call_to_arms_unaffordable");
        Assert.True(world.Player(Keeper).CallToArms.On);
        Assert.NotEqual(CallToArmsRules.Releasing, world.ObjectById(id)!.ProcessState);
    }

    /// <summary>A flag still playing its removal is charged (<c>0x004C0090</c> asks no state), and a second it cannot be
    /// paid for neither restarts the animation nor ends the payment early (<c>0x004C16D8</c>).</summary>
    [Fact]
    public void AReleasingFlagIsStillChargedAndIsNotSentAwayTwice()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        GameSimulation sim = Sim(db, world);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        ObjectState flag = FlagOf(world)!;
        flag.ProcessState = CallToArmsRules.Releasing;
        flag.AnimationStartedTick = -7;
        ref PlayerState player = ref world.Player(Keeper);
        player.CallToArms = player.CallToArms with { ManaTick = 1 };
        player.Mana = 0;
        Assert.Equal(90, CallToArmsRules.UpkeepPerSecond(world, db, player, 100));

        var probe = new AfterPaymentProbe();
        new GameSimulation(db, world, 1, [probe]).Run(8);
        Assert.False(probe.EndedEarly);
        Assert.Equal(-7, flag.AnimationStartedTick);
    }

    private sealed class AfterPaymentProbe : ISimulationSystem
    {
        public bool EndedEarly;

        public string Name
        {
            get
            {
                return "probe";
            }
        }

        public void Execute(SimulationContext context)
        {
            EndedEarly |= CallToArmsRules.AfterPayment(context, Name, ref context.World.Player(Keeper));
        }
    }

    /// <summary>A flag the hand puts down calls again from its new tile: on open ground from state 13 (<c>0x0049F373</c>), on
    /// a room with an object state through that state, 0 and the start state 12 (<c>0x0049F09D</c>, <c>0x0049EED0</c>).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFlagPutDownElsewhereCallsFromThere(bool onATreasury)
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var to = new TilePos(14, 13);
        if (onATreasury)
        {
            world.Tile(to).TerrainId = Dk2TerrainFixture.TreasuryTerrain;
        }

        GameSimulation sim = Sim(db, world, new HandSystem(), new ObjectMovementSystem());
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int id = world.Player(Keeper).CallToArms.ObjectId;
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, to)));
        ObjectState flag = world.ObjectById(id)!;
        Assert.False(flag.InHand);
        Assert.Equal(ObjectLandingRules.FallingState, flag.ProcessState);
        sim.Run(2);
        Assert.Equal(onATreasury ? (byte)5 : CallToArmsRules.Activated, flag.ProcessState);
        CreatureState late = Goblin(world, db, 10, 10);

        sim.Run(10);

        Assert.Equal(CallToArmsRules.Recalling, flag.ProcessState);
        Assert.Equal((id, to), (world.Player(Keeper).CallToArms.ObjectId, world.Player(Keeper).CallToArms.Tile));
        Assert.True(late.HeedingCallToArms);
    }

    /// <summary>The cancel is refused while the flag is held and until it lands (held mark <c>+0x146</c> bit 0x10: set
    /// <c>0x004C0D11</c>, tested <c>0x0049C6F5</c>, cleared <c>0x0049EFB7</c>); the call goes on from where it is put down.</summary>
    [Fact]
    public void AHeldFlagCannotBeCancelledUntilItLands()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        var to = new TilePos(14, 13);
        GameSimulation sim = Sim(db, world, new HandSystem(), new ObjectMovementSystem());
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int id = world.Player(Keeper).CallToArms.ObjectId;
        ObjectState flag = world.ObjectById(id)!;
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, id)));
        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));
        Assert.True(flag.InHand);
        Assert.False(flag.ProcessEnding);
        Assert.Equal(ObjectLandingRules.HeldState, flag.ProcessState);

        sim.Tick(InputFrame.Of(new DropCommand(Keeper, to)));
        Assert.Equal(ObjectLandingRules.FallingState, flag.ProcessState);
        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));
        Assert.False(flag.ProcessEnding);

        sim.Run(10);
        Assert.Equal(CallToArmsRules.Recalling, flag.ProcessState);
        Assert.True(world.Player(Keeper).CallToArms.On);
        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));
        Assert.True(flag.ProcessEnding);
    }

    /// <summary>A flag put down in an ally's Temple: the pool takes it and answers the Temple's keeper (<c>0x0049F600</c>, no owner
    /// asked); on the rim, and on the other rooms with an object state, it calls on.</summary>
    [Theory]
    [InlineData(Dk2TerrainFixture.TempleTerrain, 14, true)]
    [InlineData(Dk2TerrainFixture.TempleTerrain, 13, false)]
    [InlineData(Dk2TerrainFixture.PrisonTerrain, 14, false)]
    [InlineData(Dk2TerrainFixture.HatcheryTerrain, 14, false)]
    public void AnAllysPoolTakesTheFlagAndNoOtherRoomDoes(byte terrain, int x, bool taken)
    {
        (GameDatabase? db, WorldState? world) = Setup();
        for (int ty = 13; ty < 16; ty++)
        {
            for (int tx = 13; tx < 16; tx++)
            {
                ref TileState tile = ref world.Tile(tx, ty);
                tile.TerrainId = terrain;
                tile.OwnerPlayerId = Rival;
            }
        }

        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, new HandSystem(), new ObjectMovementSystem());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new SetAllianceCommand(Keeper, Rival, true), new SetAllianceCommand(Rival, Keeper, true)));
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int id = world.Player(Keeper).CallToArms.ObjectId;
        sim.Tick(InputFrame.Of(new PickUpObjectCommand(Keeper, id)));
        sim.Tick(InputFrame.Of(new DropCommand(Keeper, new TilePos(x, 14))));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "drop_refused");

        sim.Run(10);

        Assert.Equal(taken, world.ObjectById(id) is null);
        Assert.Equal(taken, sink.Events.Any(e => e.Kind == "sacrifice_failed" && e.Detail.Contains($"player={Rival} offered=object:10 ")));
    }

    [Fact]
    public void ASlapTakesTheFlagDownAndReleasesTheCreaturesToIdle()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        CreatureState fighter = Goblin(world, db, 10, 10);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));
        Assert.Contains(sink.Events, e => e.Kind == "refused" && e.Detail.Contains("remove_call_to_arms"));

        sim.Tick(InputFrame.Of(Cast(Flag)));
        sim.Run(3);
        Assert.True(fighter.HeedingCallToArms);
        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));

        CallToArmsState call = world.Player(Keeper).CallToArms;
        Assert.False(call.On);
        Assert.Equal(0u, call.ManaTick);
        Assert.DoesNotContain(world.Objects, o => o.ObjectTypeId == CallToArmsRules.ObjectTypeId);
        Assert.False(fighter.HeedingCallToArms);
        Assert.Equal(CreatureStateMachine.Idle, fighter.Dk2StateId);
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_removed");
    }

    /// <summary>Cancelling the call (0x005142E0) sets state 15 and +0x14F and installs the release art,
    /// without a real slap's side effects (Q1912): no count, no sound, no push, no heading change.</summary>
    [Fact]
    public void AnAcceptedCancelReleasesTheFlagWithoutASlapsSideEffects()
    {
        (GameDatabase? fixture, WorldState? world) = Setup();
        // The shipped "slapped away" art: 46 frames at 30 a second, so the release outlives the cancel's tick.
        var slots = new CreatureAnimationTiming[9];
        slots[7] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 46, FramesPerSecond = 30 };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: fixture.KeeperSpells.Values,
            objects: fixture.Objects.Values.Select(o => o.ObjectId == 10 ? o with { ArtSlots = slots, SoundCategory = FlagSoundCategory } : o),
            shots: fixture.Shots.Values);
        CreatureState fighter = Goblin(world, db, 10, 10);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));

        ObjectState flag = FlagOf(world)!;
        Assert.Equal((Keeper, CallToArmsRules.ObjectTypeId), (flag.OwnerPlayerId, flag.ObjectTypeId));
        Assert.Equal(CallToArmsRules.Recalling, flag.ProcessState);
        Assert.False(flag.ProcessEnding);
        Assert.False(flag.InHand);
        Assert.Equal((true, flag.Id), (world.Player(Keeper).CallToArms.On, world.Player(Keeper).CallToArms.ObjectId));
        Assert.Equal(FlagSoundCategory, db.ObjectById(CallToArmsRules.ObjectTypeId)!.SoundCategory);
        Assert.Equal(0, world.Player(Keeper).SlapCount);
        flag.Heading = 0x123;
        for (int i = 0; i < 40 && !fighter.HeedingCallToArms; i++)
        {
            sim.Tick();
        }

        Assert.True(fighter.HeedingCallToArms);
        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));

        Assert.Equal(CallToArmsRules.Releasing, flag.ProcessState);
        Assert.True(flag.ProcessEnding);
        Assert.Contains(flag, world.Objects);
        Assert.True(world.Player(Keeper).CallToArms.On);
        Assert.True(fighter.HeedingCallToArms);
        Assert.Equal(0, world.Player(Keeper).SlapCount);
        Assert.Equal((0, 0, 0x123), (flag.PhysicalVelocityX, flag.PhysicalVelocityY, flag.Heading));
        Assert.DoesNotContain(sink.Events, e => e.ThingSound is { Event: ThingSoundEvent.ObjectSlapped });
        Assert.DoesNotContain(sink.Events, e => e.Kind == "call_to_arms_removed");
        // The release animation, not the cancel, ends the call: nothing about the flag changes while it runs.
        int hold = AnimationTimingRules.FirstCycleHoldTicks(slots[7]);
        Assert.True(hold > 1);
        for (int i = 1; i < hold; i++)
        {
            sim.Tick();
            Assert.Equal(CallToArmsRules.Releasing, world.ObjectById(flag.Id)?.ProcessState);
            Assert.Equal((0, 0, 0x123), (flag.PhysicalVelocityX, flag.PhysicalVelocityY, flag.Heading));
            Assert.Equal(0, world.Player(Keeper).SlapCount);
            Assert.True(world.Player(Keeper).CallToArms.On);
            Assert.True(fighter.HeedingCallToArms);
        }

        sim.Tick();
        Assert.Null(world.ObjectById(flag.Id));
        Assert.False(world.Player(Keeper).CallToArms.On);
        Assert.False(fighter.HeedingCallToArms);
        Assert.Equal(CreatureStateMachine.Idle, fighter.Dk2StateId);
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_removed");
    }

    /// <summary>A cancel DK2 refuses (0x0049C6A0's states, plus ours' extra falling state 1) changes nothing:
    /// no count, no sound, no push, no heading, no state (Q1912).</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    public void ARefusedCancelChangesNothing(byte process)
    {
        (GameDatabase? fixture, WorldState? world) = Setup();
        var slots = new CreatureAnimationTiming[9];
        slots[7] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 46, FramesPerSecond = 30 };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: fixture.KeeperSpells.Values,
            objects: fixture.Objects.Values.Select(o => o.ObjectId == 10 ? o with { ArtSlots = slots, SoundCategory = FlagSoundCategory } : o),
            shots: fixture.Shots.Values);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world);
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        ObjectState flag = FlagOf(world)!;
        Assert.Equal(FlagSoundCategory, db.ObjectById(CallToArmsRules.ObjectTypeId)!.SoundCategory);
        flag.ProcessState = process;
        flag.Heading = 0x123;

        sim.Tick(InputFrame.Of(new RemoveCallToArmsCommand(Keeper)));

        Assert.Contains(sink.Events, e => e.Kind == "refused" && e.Detail.Contains("remove_call_to_arms"));
        Assert.DoesNotContain(sink.Events, e => e.Kind == "call_to_arms_slapped");
        Assert.DoesNotContain(sink.Events, e => e.ThingSound is { Event: ThingSoundEvent.ObjectSlapped });
        Assert.Equal(0, world.Player(Keeper).SlapCount);
        Assert.Equal(process, flag.ProcessState);
        Assert.Contains(flag, world.Objects);
        Assert.True(world.Player(Keeper).CallToArms.On);
        Assert.Equal((0, 0, 0x123), (flag.PhysicalVelocityX, flag.PhysicalVelocityY, flag.Heading));
        if (process == 1)
        {
            // State 1's own handler is a no-op, so the cancel must not have marked the ending either.
            Assert.False(flag.ProcessEnding);
        }
    }

    /// <summary>The hand's slap keeps its side effects (0x0049C2A0): the count, the sound, the push and the
    /// heading are the real slap's, not the cancel's (Q1912).</summary>
    [Fact]
    public void ARealSlapThroughTheHandStillCountsPushesAndSounds()
    {
        (GameDatabase? fixture, WorldState? world) = Setup();
        var slots = new CreatureAnimationTiming[9];
        slots[7] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 46, FramesPerSecond = 30 };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: fixture.KeeperSpells.Values,
            objects: fixture.Objects.Values.Select(o => o.ObjectId == 10 ? o with { ArtSlots = slots, SoundCategory = FlagSoundCategory } : o),
            shots: fixture.Shots.Values);
        CreatureState fighter = Goblin(world, db, 10, 10);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, new HandSystem());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        ObjectState flag = FlagOf(world)!;
        Assert.Equal(CallToArmsRules.Recalling, flag.ProcessState);
        Assert.Equal(FlagSoundCategory, db.ObjectById(CallToArmsRules.ObjectTypeId)!.SoundCategory);
        Assert.Equal(0, world.Player(Keeper).SlapCount);
        flag.Heading = 0x123;

        sim.Tick(InputFrame.Of(new SlapObjectCommand(Keeper, new ObjectId(flag.Id), new Dk2Angle(512))));

        Assert.Equal(CallToArmsRules.Releasing, flag.ProcessState);
        Assert.True(flag.ProcessEnding);
        Assert.Contains(flag, world.Objects);
        Assert.True(world.Player(Keeper).CallToArms.On);
        Assert.Equal(1, world.Player(Keeper).SlapCount);
        Assert.Equal((16384, 0), (flag.PhysicalVelocityX, flag.PhysicalVelocityY));
        Assert.Equal(1536, flag.Heading);
        SimEvent slapSound = Assert.Single(sink.Events, e => e.ThingSound is { Event: ThingSoundEvent.ObjectSlapped });
        Assert.Equal((new SoundSourceId(SoundSourceKind.Object, flag.Id), FlagSoundCategory),
            (slapSound.ThingSound!.Value.Source, slapSound.ThingSound!.Value.Category));
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_slapped");
        int hold = AnimationTimingRules.FirstCycleHoldTicks(slots[7]);
        Assert.True(hold > 1);
        for (int i = 1; i < hold; i++)
        {
            sim.Tick();
            Assert.Equal(CallToArmsRules.Releasing, world.ObjectById(flag.Id)?.ProcessState);
        }

        sim.Tick();
        Assert.Null(world.ObjectById(flag.Id));
        Assert.False(world.Player(Keeper).CallToArms.On);
        Assert.False(fighter.HeedingCallToArms);
    }

    [Fact]
    public void UpkeepStartsAfterThePrepaidTurnsAndTheUpgradeCutsItToSeventyPercent()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        GameSimulation sim = Sim(db, world);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        int keeper = Enumerable.Range(0, world.PlayerCount).Single(i => world.PlayerAtIndex(i).PlayerId == Keeper);
        Assert.Equal(0, ManaRules.UpkeepPerSecondByPlayerIndex(world, db)[keeper]);
        sim.Run(443);
        Assert.Equal(0, ManaRules.UpkeepPerSecondByPlayerIndex(world, db)[keeper]);
        sim.Tick();
        Assert.Equal(90, ManaRules.UpkeepPerSecondByPlayerIndex(world, db)[keeper]);
        world.SetUpgraded(Keeper, AvailabilityKind.Spell, CallToArmsRules.SpellId, true);
        Assert.Equal(63, ManaRules.UpkeepPerSecondByPlayerIndex(world, db)[keeper]);
        world.RemoveObject(world.Player(Keeper).CallToArms.ObjectId);
        Assert.Equal(0, ManaRules.UpkeepPerSecondByPlayerIndex(world, db)[keeper]);
    }

    [Fact]
    public void AnUpkeepTheManaCannotCoverReleasesTheFlagAndEndsTheCall()
    {
        (GameDatabase? fixture, WorldState? world) = Setup();
        // The shipped "slapped away" art: 46 frames at 30 a second.
        var slots = new CreatureAnimationTiming[9];
        slots[7] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 46, FramesPerSecond = 30 };
        var db = new GameDatabase(fixture.Terrain.Values, fixture.Rooms.Values, fixture.Creatures.Values,
            fixture.Variables, keeperSpells: fixture.KeeperSpells.Values,
            objects: fixture.Objects.Values.Select(o => o.ObjectId == 10 ? o with { ArtSlots = slots } : o), shots: fixture.Shots.Values);
        CreatureState fighter = Goblin(world, db, 10, 10);
        var sink = new ListEventSink();
        GameSimulation sim = Sim(db, world, new ManaSystem());
        sim.ObserveWith(sink);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        for (int i = 0; i < 40 && !fighter.HeedingCallToArms; i++)
        {
            sim.Tick();
        }

        Assert.True(fighter.HeedingCallToArms);
        // Little land, so the second's income cannot cover the 90 the flag now costs.
        for (int y = 1; y < 19; y++)
        {
            for (int x = 1; x < 19; x++)
            {
                if (Math.Max(Math.Abs(x - 10), Math.Abs(y - 10)) > 1)
                {
                    world.Tile(x, y).OwnerPlayerId = Rival;
                }
            }
        }

        ref PlayerState player = ref world.Player(Keeper);
        player.CallToArms = player.CallToArms with { ManaTick = 1 };
        player.Mana = 0;
        int flag = player.CallToArms.ObjectId;

        for (int i = 0; i < 4 && sink.Events.All(e => e.Kind != "call_to_arms_unaffordable"); i++)
        {
            sim.Tick();
        }

        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_unaffordable");
        // That payment is not stamped (0x004C1735), so the next turn pays again.
        uint asked = CallToArmsTurn(world);
        Assert.True(world.Player(Keeper).LastManaPayment < asked);
        // State 15 waits for the art, and the call stays on until it ends (0x0049FD94).
        int hold = AnimationTimingRules.FirstCycleHoldTicks(slots[7]);
        Assert.True(hold > 1);
        for (int i = 1; i < hold; i++)
        {
            sim.Tick();
            Assert.Equal(asked + 1 + (((uint)i - 1) / 4 * 4), world.Player(Keeper).LastManaPayment);
            Assert.Equal(CallToArmsRules.Releasing, world.ObjectById(flag)?.ProcessState);
            Assert.True(world.Player(Keeper).CallToArms.On);
            Assert.True(fighter.HeedingCallToArms);
        }

        sim.Tick();
        Assert.Null(world.ObjectById(flag));
        Assert.False(world.Player(Keeper).CallToArms.On);
        Assert.False(fighter.HeedingCallToArms);
        Assert.Contains(sink.Events, e => e.Kind == "call_to_arms_removed");
        int keeper = Enumerable.Range(0, world.PlayerCount).Single(i => world.PlayerAtIndex(i).PlayerId == Keeper);
        Assert.Equal(0, ManaRules.UpkeepPerSecondByPlayerIndex(world, db)[keeper]);
        // A new cast starts a fresh call.
        world.Player(Keeper).Mana = 10000;
        sim.Tick(InputFrame.Of(Cast(new TilePos(12, 12))));
        Assert.NotEqual(flag, world.Player(Keeper).CallToArms.ObjectId);
        Assert.Equal(new TilePos(12, 12), world.Player(Keeper).CallToArms.Tile);
    }

    /// <summary>A Horned Reaper whose state word <c>+0x2F5</c> holds anything neither looks for a fight, forced or not
    /// (<c>0x0045A887</c>), nor answers a call (<c>0x004BDE93</c>); another creature does both.</summary>
    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, false)]
    [InlineData(false, 1, true)]
    public void AReaperWithItsStateWordSetNeitherFightsNorAnswers(bool reaper, int word, bool willing)
    {
        CreatureDef definition = Dk2TerrainFixture.Goblin() with
        {
            Name = "Reaper", CreatureId = 50, Flags = Dk2TerrainFixture.Goblin().Flags | (reaper ? CreatureFlags.IsHorny : 0),
        };
        (_, WorldState world) = Setup();
        GameDatabase db = Dk2TerrainFixture.Database(definition);
        CreatureState creature = world.SpawnCreature(db, 50, Keeper, new TilePos(9, 9));
        creature.ReaperCanAcquireFight = true;
        creature.StateWord = word;
        Assert.Equal(willing, CombatRules.MayLookForAFight(world, db, creature, force: false));
        Assert.Equal(willing, CombatRules.MayLookForAFight(world, db, creature, force: true));

        Sim(db, world).Tick(InputFrame.Of(Cast(Flag)));

        Assert.Equal(willing, creature.HeedingCallToArms);
    }

    [Fact]
    public void TheCallGatesJobsNeedsTheFightRadiusAndTheDropLanding()
    {
        (GameDatabase? db, WorldState? world) = Setup();
        CreatureState near = Goblin(world, db, 9, 9);
        CreatureState far = Goblin(world, db, 16, 16);
        GameSimulation sim = Sim(db, world);
        sim.Tick(InputFrame.Of(Cast(Flag)));
        Assert.True(CallToArmsRules.IsUnderCallToArms(world, near));
        Assert.True(NeedRules.IsBusy(world, near, sim.World.CurrentTick.Value));
        Assert.True(CombatRules.MayLookForAFight(world, db, near, force: false));
        Assert.False(CombatRules.MayLookForAFight(world, db, far, force: false));
        Assert.True(CombatRules.MayLookForAFight(world, db, far, force: true));
        // Exactly five tiles away passes; a hair farther refuses.
        far.PosX = CreatureState.CentreOf(13); far.PosY = CreatureState.CentreOf(8);
        Assert.True(CombatRules.MayLookForAFight(world, db, far, force: false));
        far.PosX += 1;
        Assert.False(CombatRules.MayLookForAFight(world, db, far, force: false));
        Assert.True(CallToArmsRules.IsUnderCallToArms(world, far));
    }

    [Fact]
    public void TwoKeepersKeepIndependentCallsAndASaveContinuesThem()
    {
        (GameDatabase? db, WorldState? world) = Setup(rivalStrip: true);
        world.Player(Rival).Mana = 20000;
        world.SetAvailability(Rival, AvailabilityKind.Spell, CallToArmsRules.SpellId, 3);
        CreatureState ours = Goblin(world, db, 10, 10);
        CreatureState theirs = Goblin(world, db, 16, 10, Rival);
        GameSimulation sim = Sim(db, world, new ManaSystem());
        sim.Tick(new InputFrame([Cast(Flag), Cast(new TilePos(17, 3), Rival)]));

        Assert.Equal((Flag, new TilePos(17, 3)), (world.Player(Keeper).CallToArms.Tile, world.Player(Rival).CallToArms.Tile));
        Assert.NotEqual(world.Player(Keeper).CallToArms.ObjectId, world.Player(Rival).CallToArms.ObjectId);
        Assert.True(ours.HeedingCallToArms && theirs.HeedingCallToArms);
        sim.Run(3);

        GameSimulation copy = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), db,
            [new KeeperSpellSystem(), new CreatureMovementSystem(), new ShotSystem(), new CallToArmsSystem(), new ManaSystem()]);
        Assert.Equal(sim.StateHash(), copy.StateHash());
        Assert.Equal(world.Player(Keeper).CallToArms, copy.World.Player(Keeper).CallToArms);
        ObjectState flag = copy.World.ObjectById(copy.World.Player(Keeper).CallToArms.ObjectId)!;
        Assert.Equal((CallToArmsRules.Recalling, FlagOf(world)!.ProcessDeadline), (flag.ProcessState, flag.ProcessDeadline));
        Assert.True(copy.World.CreatureById(ours.Id)!.HeedingCallToArms);
        for (int i = 0; i < 40; i++) { sim.Tick(); copy.Tick(); }
        Assert.Equal(sim.StateHash(), copy.StateHash());

        copy.World.CreatureById(ours.Id)!.HeedingCallToArms = false;
        Assert.NotEqual(sim.StateHash(), copy.StateHash());
    }
}
