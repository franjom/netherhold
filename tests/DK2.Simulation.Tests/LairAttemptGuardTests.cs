// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>The lair attempt's own creature tests: <c>0x00491880</c>, no prison owner and not
/// dying (docs/research/functions/00491880.md), then the busy gate <c>0x00477B40</c>. Neither
/// asks about the hand or possession.</summary>
public sealed class LairAttemptGuardTests
{
    [Fact]
    public void AFreeBedlessGoblinMayAttempt()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();

        Assert.True(Attempt(world, db, goblin));
    }

    [Fact]
    public void APrisonerMayNotAttempt()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.PrisonOwnerPlayerId = 4;

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void ADyingCreatureMayNotAttempt()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, CreatureDeathRules.DyingState);
        Assert.True(CreatureDeathRules.IsDying(goblin));

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void ACreatureInTheHandIsNotRefusedByTheAttemptItself()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.InHand = true;

        Assert.True(Attempt(world, db, goblin));
    }

    [Fact]
    public void APossessedCreatureIsNotRefusedByTheAttemptItself()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.Possessed = true;

        Assert.True(Attempt(world, db, goblin));
    }

    [Fact]
    public void ACollapseStillDueCountsAsTheDyingBit()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.Health = 0;
        goblin.CollapseDue = true;
        Assert.False(CreatureDeathRules.IsDying(goblin));

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void TheHeroPortalLairStateIsAGroupOneStateTheBusyGateRefuses()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, PortalRules.HeroPortalLairState);

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void AStunnedCreatureIsBusy()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, 255);
        Assert.True(Combat.StatusEffectRules.IsStunned(goblin));

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void AFollowerIsBusy()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.FollowLeaderId = 99;

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void ARebelIsBusy()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.RebelActive = true;

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void ACreatureInACombatStateIsBusy()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        StatePlacement.Place(goblin, 199);
        Assert.Equal(CreatureStateCategory.Combat, NeedRules.ResolvedCategory(goblin));

        Assert.False(Attempt(world, db, goblin));
    }

    [Fact]
    public void ACreatureHeedingACallToArmsIsBusy()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.HeedingCallToArms = true;

        Assert.False(Attempt(world, db, goblin));
    }

    [Theory]
    [InlineData(99, false)]
    [InlineData(100 - NeedRules.DroppedOnARoomGraceTicks, true)]
    public void ACreatureJustDroppedOnARoomIsBusyForTheGrace(long pickedUp, bool mayAttempt)
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.DroppedOnARoom = true;
        goblin.PickupTick = pickedUp;

        Assert.Equal(mayAttempt, Attempt(world, db, goblin));
    }

    [Fact]
    public void ACasinoBigWinnerIsBusy()
    {
        (WorldState world, GameDatabase db, CreatureState goblin) = Start();
        goblin.CasinoBigWinnerTicks = 10;

        Assert.False(Attempt(world, db, goblin));
    }

    private static bool Attempt(WorldState world, GameDatabase db, CreatureState creature)
    {
        return LairSeeker.CanAttempt(world, db, creature, db.CreatureById(creature.CreatureTypeId), now: 100);
    }

    private static (WorldState, GameDatabase, CreatureState) Start()
    {
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [PlayerIds.Neutral, (byte)3, (byte)4]);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 1; x <= 8; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.ClaimedPath;
                world.Tile(x, y).OwnerPlayerId = 3;
                if (x >= 6)
                {
                    RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.Lair), 3);
                }
            }
        }

        CreatureState goblin = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, 3, new TilePos(2, 2));
        StatePlacement.Place(goblin, CreatureJobSystem.IdleChooserState);
        return (world, db, goblin);
    }
}
