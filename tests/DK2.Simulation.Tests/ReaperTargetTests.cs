// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Navigation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class ReaperTargetTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = Keeper + 1;

    [Fact]
    public void OwnAndAlliedCreaturesAreExcludedAndAnotherReaperCanWin()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        (GameDatabase db, WorldState world) = OpenWorld(basis.CreatureById(Dk2TerrainFixture.BileDemonCreatureId) with { Flags = CreatureFlags.IsHorny });
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnArrived(db, reaper.CreatureTypeId, Keeper, new TilePos(5, 6));
        world.SpawnArrived(db, reaper.CreatureTypeId, PlayerIds.Good, new TilePos(6, 5));
        CreatureState target = world.SpawnArrived(db, reaper.CreatureTypeId, Rival, new TilePos(7, 5));
        world.SetAllied(Keeper, PlayerIds.Good, true);
        Run(db, world, context => Assert.True(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true)));
        Assert.Equal(target.Id, reaper.AttackingId);
        Assert.Equal(FightTargetKind.Creature, reaper.AttackingKind);
    }

    /// <summary>The route query 0x004D0E60 parks its door rules on the Reaper (+0x3E6 bits 17-19) and keeps the
    /// rest of its last route word, whether or not a target is found.</summary>
    [Fact]
    public void TheRouteTestParksItsDoorRulesOnTheReaper()
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        (GameDatabase db, WorldState world) = OpenWorld(basis.CreatureById(Dk2TerrainFixture.BileDemonCreatureId) with { Flags = CreatureFlags.IsHorny });
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnArrived(db, reaper.CreatureTypeId, Rival, new TilePos(7, 5));
        reaper.RouteOptions = MoveOptions.ExactSpot;
        Run(db, world, context => Assert.True(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: false)));
        Assert.Equal(MoveOptions.SnapToSpot | MoveOptions.TightArrival | MoveOptions.PassOwnLockedDoors, reaper.RouteOptions);
    }

    [Theory]
    [InlineData(10, HeartPillar.First)]
    [InlineData(5, HeartPillar.Third)]
    public void PillarsUseUnsignedDefectiveMetricAndReverseConstructionOrder(int reaperY, HeartPillar expected)
    {
        (GameDatabase db, WorldState world) = HeartWorld();
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(12, reaperY));
        Run(db, world, context => Assert.True(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true)));
        HeartPillarTarget target = HeartPillarRules.In(world, Assert.Single(RoomLists.Of(world, db, Rival)))[(int)expected];
        Assert.Equal(FightTargetKind.Heart, reaper.AttackingKind);
        Assert.Equal(HeartPillarId.For(world, target).Value, reaper.AttackingId);
    }

    [Fact]
    public void ForcedPillarIdentitySurvivesSnapshotAndEngagesThatExactPillar()
    {
        (GameDatabase db, WorldState world) = HeartWorld();
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(12, 10));
        Run(db, world, context => Assert.True(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true)));
        int target = reaper.AttackingId;
        var original = new GameSimulation(db, world, 1, []);
        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db);
        CreatureState after = restored.World.CreatureById(reaper.Id)!;
        Assert.Equal(target, after.AttackingId);
        Run(db, restored.World, context =>
        {
            var hearts = new HeartSites();
            hearts.Refresh(context.World, db);
            Assert.True(CombatTargetRules.SelectAVictim(context, new WorldSight(context.Navigation, context.World, db), hearts,
                new RoomCache(), after, db.CreatureById(after.CreatureTypeId), []));
        });
        Assert.Equal(FightTargetKind.Heart, after.FightTargetKind);
        Assert.Equal(target, after.FightTargetId);
        Assert.Equal(Rival, after.FightTargetPlayerId);
        int before = restored.World.Player(Rival).HeartHealth;
        Run(db, restored.World, context =>
        {
            after.SwingTargetKind = after.FightTargetKind;
            after.SwingTargetId = after.FightTargetId;
            after.SwingTargetPlayerId = after.FightTargetPlayerId;
            FightRules.LandBlow(context, after, db.CreatureById(after.CreatureTypeId));
        });
        Assert.True(restored.World.Player(Rival).HeartHealth < before);
    }

    [Fact]
    public void HeartFallbackRequiresTheArgumentAndAnUnruinedHostileHeart()
    {
        (GameDatabase db, WorldState world) = HeartWorld();
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(12, 10));
        Run(db, world, context => Assert.False(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: false)));
        world.Player(Rival).HeartRuined = true;
        Run(db, world, context => Assert.False(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true)));
        world.Player(Rival).HeartRuined = false;
        world.SetAllied(Keeper, Rival, true);
        Run(db, world, context => Assert.False(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true)));
    }

    [Fact]
    public void AReachableCreatureOutranksEveryPillar()
    {
        (GameDatabase db, WorldState world) = HeartWorld();
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(12, 10));
        CreatureState target = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(2, 2));
        Run(db, world, context => Assert.True(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: true)));
        Assert.Equal(FightTargetKind.Creature, reaper.AttackingKind);
        Assert.Equal(target.Id, reaper.AttackingId);
    }

    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(9, false, true, true)]
    [InlineData(0, true, true, true)]
    [InlineData(0, false, false, false)]
    public void AnEnemyMeleeKillEntersChickenChooserUntilOrdinaryAcquisitionIsDue(byte counter, bool moved, bool reacquires, bool diesInstantly)
    {
        CreatureDef definition = Dk2TerrainFixture.Goblin() with { Flags = CreatureFlags.IsHorny };
        (GameDatabase db, WorldState world) = OpenWorld(definition);
        CreatureState reaper = world.SpawnArrived(db, definition.CreatureId, Keeper, new TilePos(5, 5));
        CreatureState victim = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Rival, new TilePos(6, 5));
        CreatureState next = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Rival, new TilePos(5, 5));
        victim.Health = 1;
        victim.DieInstantly = diesInstantly;
        reaper.Dk2StateId = 199;
        reaper.FightTargetKind = reaper.SwingTargetKind = FightTargetKind.Creature;
        reaper.FightTargetId = reaper.SwingTargetId = victim.Id;
        reaper.SwingInProgress = true;
        reaper.SwingStartTick = -100;
        reaper.FightProcessCounter = counter;
        reaper.LastFightScanTileIndex = moved ? -1 : (reaper.Tile.Y * world.Width) + reaper.Tile.X;
        new GameSimulation(db, world, 1, [new CombatSystem()]).Tick();
        Assert.True(victim.Health <= 0);
        if (reacquires)
        {
            Assert.Equal(199, reaper.Dk2StateId);
            Assert.Equal(next.Id, reaper.FightTargetId);
        }
        else if (diesInstantly)
        {
            Assert.Equal(ReaperRules.ChickenChooserState, reaper.Dk2StateId);
        }
        else
        {
            Assert.Equal(199, reaper.Dk2StateId);
        }
        Assert.NotEqual(CreatureActivity.Celebrating, reaper.Activity);
    }

    [Fact]
    public void EqualDistancesKeepTheFirstNativeCreatureListEntry()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState reaper = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        CreatureState newer = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(3, 5));
        Run(db, world, context => Assert.True(ReaperTargetRules.TryForceTarget(context, reaper, includeHeart: false)));
        Assert.Equal(newer.Id, reaper.AttackingId);
    }

    private static (GameDatabase, WorldState) OpenWorld(params CreatureDef[] creatures)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        var db = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values,
            basis.Creatures.Values.Select(c => creatures.FirstOrDefault(replacement => replacement.CreatureId == c.CreatureId)
                ?? (creatures.Length == 0 && c.CreatureId == Dk2TerrainFixture.BileDemonCreatureId ? c with { Flags = c.Flags | CreatureFlags.IsHorny } : c)),
            basis.Variables, objects: basis.Objects.Values);
        var world = WorldState.FromMap(db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                world.Tile(x, y).TerrainId = Dk2TerrainFixture.DirtPath;
            }
        }
        return (db, world);
    }

    private static (GameDatabase, WorldState) HeartWorld()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        for (int y = 3; y <= 7; y++)
        {
            for (int x = 10; x <= 14; x++)
            {
                RoomRules.Place(db, ref world.Tile(x, y), db.Room(RoomTypeId.DungeonHeart), Rival);
            }
        }
        world.Player(Rival).HeartHealth = 1000;
        return (db, world);
    }

    private static void Run(GameDatabase db, WorldState world, Action<SimulationContext> action)
    {
        new GameSimulation(db, world, 1, [new Act(action)]).Tick();
    }

    private sealed class Act : ISimulationSystem
    {
        private readonly Action<SimulationContext> _action;
        public Act(Action<SimulationContext> action) { _action = action; }
        public string Name { get { return "reaper target test"; } }
        public void Execute(SimulationContext context) { _action(context); }
    }
}
