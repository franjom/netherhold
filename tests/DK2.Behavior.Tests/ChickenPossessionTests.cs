// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Behavior.Tests;

/// <summary>A keeper possesses its own Chicken (Q537, Q1878).</summary>
public sealed class ChickenPossessionTests
{
    private static readonly PlayerId Keeper = new PlayerId(3);
    private const byte Possession = 2;

    [InstallFact]
    public void TheShippedSpellPossessesTheBird_WhichGoesItsOwnWay_AndCostsNoUpkeep()
    {
        (GameSimulation sim, ObjectState bird) = Level1();
        ref PlayerState player = ref sim.World.Player(Keeper);
        int cost = sim.Database.KeeperSpellById(Possession)!.ManaCost;
        int spent = player.OneShotManaSpent;

        sim.Tick(InputFrame.Of(new CastSpellOnObjectCommand(Keeper, Possession, new ObjectId(bird.Id))));
        Assert.Equal(bird.Id, player.PossessedObjectId);
        Assert.True(player.Possesses);
        Assert.Equal(0, player.PossessedCreatureId);
        Assert.Equal(cost, player.OneShotManaSpent - spent);
        Assert.Equal(0, PossessionRules.UpkeepPerSecond(sim.World, sim.Database, player));

        (int x, int y) = (bird.PosX, bird.PosY);
        sim.Run(60);
        Assert.Equal(bird.Id, sim.World.Player(Keeper).PossessedObjectId);
        Assert.NotEqual((x, y), (bird.PosX, bird.PosY));
    }

    [InstallFact]
    public void LettingTheBirdGoStartsItsProcessAgain()
    {
        (GameSimulation sim, ObjectState bird) = Level1();
        sim.World.Player(Keeper).PossessedObjectId = bird.Id;
        bird.ProcessState = 8;
        bird.ProcessAgeTicks = 5;

        new GameSimulation(sim.Database, sim.World, 1, [new PossessionSystem()]).Tick(InputFrame.Of(new LeavePossessionCommand(Keeper)));

        Assert.False(sim.World.Player(Keeper).Possesses);
        Assert.Equal((0, 0), (bird.ProcessState, bird.ProcessAgeTicks));
    }

    [InstallFact]
    public void ABirdThatGoesEndsThePossession_AndAnotherObjectDoesNot()
    {
        (GameSimulation sim, ObjectState bird) = Level1();
        ObjectState other = sim.World.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId, Keeper, bird.TileIndex);
        sim.World.Player(Keeper).PossessedObjectId = bird.Id;

        sim.World.RemoveObject(other.Id);
        Assert.True(sim.World.Player(Keeper).Possesses);
        sim.World.RemoveObject(bird.Id);
        Assert.False(sim.World.Player(Keeper).Possesses);
    }

    [InstallFact]
    public void AKeeperPossessesOneThingAtATime()
    {
        (GameSimulation sim, ObjectState bird) = Level1();
        WorldState world = sim.World;
        ObjectState other = world.SpawnObject(sim.Database, HatcheryRules.ChickenObjectId, Keeper, bird.TileIndex);
        CreatureState goblin = world.SpawnCreature(sim.Database, 1, Keeper, new TilePos(bird.TileIndex % world.Width, bird.TileIndex / world.Width));

        sim.Tick(InputFrame.Of(new CastSpellOnObjectCommand(Keeper, Possession, new ObjectId(bird.Id))));
        world.Player(Keeper).Mana = 100_000;
        sim.Tick(InputFrame.Of(new CastSpellOnObjectCommand(Keeper, Possession, new ObjectId(other.Id))));
        Assert.Equal(bird.Id, world.Player(Keeper).PossessedObjectId);
        sim.Tick(InputFrame.Of(new CastSpellOnCreatureCommand(Keeper, Possession, goblin.Id)));
        Assert.Equal((bird.Id, 0), (world.Player(Keeper).PossessedObjectId, world.Player(Keeper).PossessedCreatureId));
        Assert.False(goblin.Possessed);
    }

    [InstallFact]
    public void ThePossessedBirdIsHashedAndSurvivesASave()
    {
        (GameSimulation sim, ObjectState bird) = Level1();
        ulong before = sim.StateHash();
        sim.World.Player(Keeper).PossessedObjectId = bird.Id;
        Assert.NotEqual(before, sim.StateHash());

        WorldState loaded = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(sim), sim.Database, []).World;
        Assert.Equal(bird.Id, loaded.Player(Keeper).PossessedObjectId);
    }

    private static (GameSimulation, ObjectState) Level1()
    {
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level1");
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [1, 2, 3]);
        world.SetAvailability(Keeper, AvailabilityKind.Spell, Possession, 3);
        world.Player(Keeper).Mana = 100_000;
        int tile = -1;
        for (int i = 0; i < world.TileCount && tile < 0; i++)
        {
            TerrainDef terrain = database.TerrainById(world.TileAtIndex(i).TerrainId);
            if (world.TileAtIndex(i).OwnerPlayerId == Keeper.Value && !terrain.IsSolid && database.RoomByTerrain(terrain.TerrainId) is null)
            {
                tile = i;
            }
        }

        ObjectState bird = world.SpawnObject(database, HatcheryRules.ChickenObjectId, Keeper, tile);
        var sim = new GameSimulation(database, world, 1, SimulationSystems.Default());
        sim.Run(8);
        world.Player(Keeper).Mana = 100_000;
        return (sim, bird);
    }
}
