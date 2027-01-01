// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;
using Xunit;

namespace DK2.Simulation.Tests;

/// <summary>State 198 (<c>0x0045A200</c>): a Vampire a Graveyard raises rises before it acts (Q1085).</summary>
public sealed class GraveyardRiseTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte CorpseId = 40;
    private const int ClipTurns = 5;

    /// <summary>The whole pipeline, from the body's last turn: effect, state, one play of the clip, then idle.</summary>
    [Fact]
    public void ABodyThatRotsInAGraveyardRaisesAVampireThatRisesFirst()
    {
        (GameDatabase db, WorldState world) = Open(hasClip: true);
        new GameSimulation(db, world, 7, [new AutoFurnitureSystem()]).Tick();   // the tombstones
        CreatureState corpse = world.SpawnCreature(db, CorpseId, Keeper, new TilePos(3, 3));
        CreatureDeathRules.BecomeCorpse(world, db, corpse);
        Assert.True(GraveyardRules.TryLay(world, db, corpse, (3 * world.Width) + 3));
        var sim = new GameSimulation(db, world, 42, SimulationSystems.Default());
        var events = new ListEventSink();
        sim.ObserveWith(events);

        CreatureState? vampire = null;
        for (int i = 0; i < 5000 && vampire is null; i++)
        {
            sim.Tick();
            vampire = world.Creatures.FirstOrDefault(c => c.CreatureTypeId == Dk2TerrainFixture.VampireCreatureId);
        }

        Assert.NotNull(vampire);
        Assert.Equal(GraveyardRules.RisingState, vampire.Dk2StateId);
        Assert.Equal(IdleActionId.None, vampire.IdleAction);
        ViewEffectRequest effect = Assert.Single(events.Events, e => e.EffectRequest?.EffectId == GraveyardRules.RiseEffect).EffectRequest!.Value;
        // On the Graveyard's own floor, which lies below the ordinary one.
        int floor = FloorHeightRules.At(world, db, vampire.PosX, vampire.PosY);
        Assert.InRange(floor, 0xE00, 0xF00);
        Assert.Equal((vampire.PosX, vampire.PosY, floor), (effect.Position.X.Raw, effect.Position.Y.Raw, effect.Position.Z.Raw));
        Assert.Equal(new PlayerId(Keeper), effect.Owner);

        int rising = 0, x = vampire.PosX, y = vampire.PosY;
        for (; rising < 100; rising++)
        {
            sim.Tick();
            if (vampire.Dk2StateId != GraveyardRules.RisingState)
            {
                break;
            }

            Assert.Equal(IdleActionId.First, vampire.IdleAction);
            Assert.Equal((x, y), (vampire.PosX, vampire.PosY));
        }

        Assert.InRange(rising, ClipTurns - 1, ClipTurns + 2);
        Assert.Equal(CreatureStateMachine.Idle, vampire.Dk2StateId);
        Assert.Equal(IdleActionId.None, vampire.IdleAction);
    }

    /// <summary>Action 43 is begun on the first turn alone: later nothing runs and the state ends.
    /// With no clip at all ours refuses the action and ends the state too; DK2 begins it all the same (<c>0x00496700</c>).</summary>
    [Theory]
    [InlineData(false, 1, false)]
    [InlineData(true, 1, true)]
    [InlineData(true, 2, false)]
    public void TheActionBeginsOnTheFirstTurnAlone(bool hasClip, int age, bool holds)
    {
        (GameDatabase db, WorldState world) = Open(hasClip);
        CreatureState vampire = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, new TilePos(4, 4));
        vampire.Dk2StateId = GraveyardRules.RisingState;
        var sim = new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new GraveyardRiseStep())]);
        vampire.StateEnteredTick = sim.CurrentTick.Value - age;

        sim.Tick();

        Assert.Equal(holds ? GraveyardRules.RisingState : CreatureStateMachine.Idle, vampire.Dk2StateId);
        Assert.Equal(holds ? IdleActionId.First : IdleActionId.None, vampire.IdleAction);
    }

    /// <summary>A possessed creature runs no handler (<c>0x0048A026</c>).</summary>
    [Fact]
    public void APossessedVampireStaysInTheState()
    {
        (GameDatabase db, WorldState world) = Open(hasClip: false);
        CreatureState vampire = world.SpawnCreature(db, Dk2TerrainFixture.VampireCreatureId, Keeper, new TilePos(4, 4));
        vampire.Dk2StateId = GraveyardRules.RisingState;
        vampire.Possessed = true;

        new GameSimulation(db, world, 42, [new CreatureUpdateSystem(new GraveyardRiseStep())]).Tick();

        Assert.Equal(GraveyardRules.RisingState, vampire.Dk2StateId);
    }

    private static (GameDatabase, WorldState) Open(bool hasClip)
    {
        var slots = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        var clip = new CreatureAnimationTiming { ResourceType = 6, FrameCount = ClipTurns, FramesPerSecond = 4 };
        slots[20] = hasClip ? clip : default;
        CreatureDef body = Dk2TerrainFixture.Goblin() with { CreatureId = CorpseId, DecomposeValue = 2000 };
        GameDatabase basis = Dk2TerrainFixture.Database(body);
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => c.CreatureId == Dk2TerrainFixture.VampireCreatureId ? c with { ArtSlots = slots } : c),
            basis.Variables, objects: basis.Objects.Values, keeperSpells: basis.KeeperSpells.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper]);
        for (int y = 2; y < 7; y++)
        {
            for (int x = 2; x < 7; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Graveyard), Keeper);
            }
        }

        return (db, world);
    }
}
