// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

/// <summary>How a Blocker finds its enemy — docs/research/combat-acquisition.md, ADR-0163. Only
/// the acquisition is built: a creature that engages stands and holds its target, and nothing
/// swings yet (Q8). The fixture's Bile Demon and Knight run the Blocker arm; its Goblin is a
/// Blitzer, whose arm is not built, so it never acquires and serves as the target.</summary>
public class CombatAcquisitionTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rival = PlayerIds.FirstKeeper + 1;

    [Fact]
    public void ABlockerEngagesTheNearestHostileItCanSee()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        CreatureState near = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(5, 8));

        Combat(db, world).Run(1);

        Assert.Equal(CreatureActivity.Fighting, demon.Activity);
        Assert.Equal(near.Id, demon.FightTargetId);
        Assert.Equal(CombatRules.AttackMode.MeleeAtCreature, demon.AttackType);
        Assert.Equal(
            CombatRules.MeleeReachSquared(db.CreatureById(demon.CreatureTypeId), db.CreatureById(near.CreatureTypeId)),
            demon.AttackRangeSquared);
        Assert.Equal(demon.Id, near.EngagedMelee[0]);
        // The Goblin's own arm, Blitzer, sees no Support to dive at and takes the nearest too.
        Assert.Equal(demon.Id, near.FightTargetId);
    }

    /// <summary>The arms walk each player's creature list, newest first (0x0045B1C4..0x0045B3E9): of two
    /// enemies as near, the one made last is met first and kept. Level 5, turn 1876: Dwarf 435 took Imp 439.</summary>
    [Fact]
    public void OfTwoEnemiesAsNearTheOneFirstInItsOwnersListIsTaken()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState older = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        CreatureState newer = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(3, 5));
        // Made last, the Demon updates first and picks before either Goblin engages it.
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        Assert.True(older.Id < newer.Id);

        Combat(db, world).Run(1);

        Assert.Equal(newer.Id, demon.FightTargetId);
    }

    /// <summary>Players are met in list order, the last activated first (<c>0x004C2460</c> prepends): here
    /// Rival, then the hero side, so a Rival's creature as near wins over an older hero.</summary>
    [Fact]
    public void OfTwoEnemiesAsNearTheOneWhoseOwnerIsFirstInThePlayerListIsTaken()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState hero = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, PlayerIds.Good, new TilePos(7, 5));
        CreatureState rival = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(3, 5));
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        Assert.True(hero.Id < rival.Id);

        Combat(db, world).Run(1);

        Assert.Equal(rival.Id, demon.FightTargetId);
    }

    private static GameDatabase WithIdler(bool reaper)
    {
        var art = new CreatureAnimationTiming[CreatureDef.ArtSlotCount];
        art[20] = art[31] = new CreatureAnimationTiming { ResourceType = 6, FrameCount = 30, FramesPerSecond = 30 };
        CreatureDef goblin = Dk2TerrainFixture.Goblin();
        return Dk2TerrainFixture.Database(goblin with
        {
            Name = "Idler", CreatureId = 54, Flags = goblin.Flags | (reaper ? CreatureFlags.IsHorny : 0), ArtSlots = art,
        });
    }

    /// <summary>A keeper's Horned Reaper goes from 1 to 238 (<c>0x00477626</c>) and idles in 238 to 240, which leave its
    /// state word alone; the idle body that stamps it (<c>0x004776C0</c>) is not on its way. So it always fights.</summary>
    [Fact]
    public void AKeepersIdleReaperKeepsItsStateWordEmptyAndFights()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            (GameDatabase db, WorldState world) = OpenWorld(WithIdler(true));
            CreatureState reaper = world.SpawnArrived(db, 54, Keeper, new TilePos(2, 2));
            world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(8, 8)).FrozenTicks = 10000;
            var sim = new GameSimulation(db, world, seed, Dk2TerrainFixture.DefaultSystems());
            for (int i = 0; i < 400 && !CombatRules.InCombat(reaper); i++)
            {
                sim.Run(1);
                Assert.Equal(0, reaper.StateWord);
                Assert.DoesNotContain(reaper.Dk2StateId, new[] { 3, 5, 87, 89 });
            }

            Assert.True(CombatRules.InCombat(reaper));
        }
    }

    /// <summary>And from 1, where a fight leaves it, it goes to 238, never to the job chooser.</summary>
    [Theory]
    [InlineData(true, 238)]
    [InlineData(false, 89)]
    public void FromIdleAKeepersReaperGoesToItsOwnIdleState(bool isReaper, int state)
    {
        (GameDatabase db, WorldState world) = OpenWorld(WithIdler(isReaper));
        CreatureState idler = world.SpawnArrived(db, 54, Keeper, new TilePos(5, 5));
        new GameSimulation(db, world, 1, [new CreatureJobSystem()]).Run(1);
        Assert.Equal(state, idler.Dk2StateId);
    }

    /// <summary>A neutral Horned Reaper idles in 5 like any neutral (<c>0x004775D3</c>, before the Reaper's own arm): its
    /// wander stamps its state word (<c>0x0047782F</c>), and while it is set DK2's gate refuses it (<c>0x0045A887</c>),
    /// forced or not. Another kind passes all along. No shipped map places a Reaper.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyANeutralReaperIsRefusedAFightWhileItWanders(bool isReaper)
    {
        (GameDatabase db, WorldState world) = OpenWorld(WithIdler(isReaper));
        CreatureState idler = world.SpawnArrived(db, 54, PlayerIds.Neutral, new TilePos(5, 5));
        var sim = new GameSimulation(db, world, 1, Dk2TerrainFixture.DefaultSystems());
        int stamped = 0;
        for (int i = 0; i < 20; i++)
        {
            sim.Run(1);
            stamped += idler.StateWord != 0 ? 1 : 0;
            bool may = !isReaper || idler.StateWord == 0;
            Assert.Equal(may, CombatRules.MayLookForAFight(world, db, idler, force: false));
            Assert.Equal(may, CombatRules.MayLookForAFight(world, db, idler, force: true));
        }

        Assert.True(stamped > 10);
    }

    /// <summary>An idle action in 5 clears the word (<c>0x00477720</c>, <c>0x004777A6</c>), and the gate opens again.</summary>
    [Fact]
    public void AnIdleActionOpensTheGateToANeutralReaperAgain()
    {
        int opened = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            (GameDatabase db, WorldState world) = OpenWorld(WithIdler(true));
            CreatureState idler = world.SpawnArrived(db, 54, PlayerIds.Neutral, new TilePos(5, 5));
            StatePlacement.Place(idler, 5);
            idler.StateWord = 133;
            Assert.False(CombatRules.MayLookForAFight(world, db, idler, force: false));
            new GameSimulation(db, world, seed, [new CreatureJobSystem()]).Run(1);
            bool began = idler.IdleAction != IdleActionId.None;
            Assert.Equal(began, idler.StateWord == 0);
            Assert.Equal(began, CombatRules.MayLookForAFight(world, db, idler, force: false));
            opened += began ? 1 : 0;
        }

        Assert.InRange(opened, 1, 11);
    }

    [Fact]
    public void AlliesAndOwnCreaturesAreNotEnemies()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(6, 5));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        world.SetAllied(Keeper, Rival, true);

        Combat(db, world).Run(1);

        Assert.Equal(CreatureActivity.Idle, demon.Activity);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
    }

    [Fact]
    public void ANeutralCreatureNeverLooksForAFight_ButAHeroDoes()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState neutral = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, PlayerIds.Neutral, new TilePos(5, 5));
        CreatureState knight = world.SpawnArrived(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(10, 5));
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 5));

        Combat(db, world).Run(1);

        Assert.Equal(CreatureActivity.Idle, neutral.Activity);
        Assert.Equal(CreatureActivity.Fighting, knight.Activity);
        Assert.Equal(goblin.Id, knight.FightTargetId);
    }

    [Fact]
    public void AWallBlocksSight_ButAWalkWithinHearingStillEngages()
    {
        // An L of three floor tiles: the diagonal line of sight brushes the rock at the corner,
        // and the walk round it is well under four tiles.
        GameDatabase db = Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        foreach ((int x, int y) in new[] { (5, 5), (5, 4), (6, 4) })
        {
            world.Tile(new TilePos(x, y)).TerrainId = Dk2TerrainFixture.DirtPath;
        }

        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(6, 4));

        Combat(db, world).Run(1);

        Assert.Equal(goblin.Id, demon.FightTargetId);
    }

    [Fact]
    public void AWallBlocksSight_AndALongWayRoundIsOutOfHearing()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        for (int y = 1; y <= 9; y++)
        {
            world.Tile(new TilePos(6, y)).TerrainId = Dk2TerrainFixture.Rock;
        }

        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));

        Combat(db, world).Run(1);

        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        Assert.Equal(CreatureActivity.Idle, demon.Activity);
    }

    [Fact]
    public void TheOppositeAlignmentReadsAnEighthNearer()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState knight = world.SpawnArrived(db, Dk2TerrainFixture.KnightCreatureId, PlayerIds.Good, new TilePos(5, 5));
        // An evil Goblin three tiles off scores 7/8 of 9 tiles² = 7.875; a good Knight 2.9 tiles off
        // scores 8.41 undiscounted, so the farther Goblin wins.
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(8, 5));
        CreatureState rival = world.SpawnArrived(db, Dk2TerrainFixture.KnightCreatureId, Rival, new TilePos(5, 8));
        rival.PosY = knight.PosY + (int)(2.9 * Fp32.One);

        Combat(db, world).Run(1);

        Assert.Equal(goblin.Id, knight.FightTargetId);
    }

    [Fact]
    public void AStandingCreatureLooksEveryTenthTick_AndAtOnceAfterChangingTile()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        GameSimulation sim = Combat(db, world);
        sim.Run(1);
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));

        sim.Run(9);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        sim.Run(1);
        Assert.NotEqual(CombatRules.NoTarget, demon.FightTargetId);

        CreatureState mover = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(10, 8));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(12, 8));
        sim.Run(1);
        Assert.NotEqual(CombatRules.NoTarget, mover.FightTargetId);
    }

    /// <summary>The constructor copies the creation position into <c>+0xF6</c> (<c>0x004872F0</c>), so a
    /// made creature has not changed tile on its first update: it looks once its phase, its tag mod 10,
    /// counted up first, reaches ten — on the first tick only for phase 9. DK2's M7Q362 heroes took
    /// none of their Sentries before turn 7, then took them on turns 7, 8 and 9 (ADR-0645).</summary>
    [Theory]
    [InlineData(0, 10)]
    [InlineData(5, 5)]
    [InlineData(9, 1)]
    public void AMadeCreatureHoldsItsCreationTile_SoItsFirstLookWaitsForItsPhase(int phase, int firstLook)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = world.SpawnCreature(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        demon.FightProcessCounter = (byte)phase;
        GameSimulation sim = Combat(db, world);

        sim.Run(firstLook - 1);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        sim.Run(1);
        Assert.NotEqual(CombatRules.NoTarget, demon.FightTargetId);
    }

    [Fact]
    public void ANinthMeleeAttackerCannotEngage()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        var demons = new List<CreatureState>();
        for (int i = 0; i < 9; i++)
        {
            demons.Add(world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(4 + (i % 3), 3 + (i / 3))));
        }

        Combat(db, world).Run(1);

        Assert.All(demons.Skip(1), d => Assert.Equal(goblin.Id, d.FightTargetId));
        Assert.Equal(CombatRules.NoTarget, demons[0].FightTargetId);
        Assert.Equal(CreatureActivity.Idle, demons[0].Activity);
        Assert.Equal(demons.Skip(1).Reverse().Select(d => d.Id), goblin.EngagedMelee);
        Assert.True(CombatRules.IsAttackable(goblin), "eight melee slots taken still leaves the ranged eight");
    }

    [Fact]
    public void WhenAnApproachedTargetIsGone_ResumeTheFightThenIdle()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        CreatureState goblin = world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        GameSimulation sim = Combat(db, world);
        sim.Run(1);
        Assert.Equal(goblin.Id, demon.FightTargetId);

        Assert.Equal(8, demon.Dk2StateId);
        world.RemoveCreature(goblin.Id);
        sim.Run(1);
        // 0x00470E66 resumes 199; its no-target branch runs on the next turn.
        Assert.Equal(199, demon.Dk2StateId);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        sim.Run(1);

        Assert.Equal(CreatureActivity.Idle, demon.Activity);
        Assert.Equal(CombatRules.NoTarget, demon.FightTargetId);
        Assert.Equal(0, demon.AttackRangeSquared);
    }

    [Fact]
    public void AnEngagementSurvivesASnapshot()
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        CreatureState demon = world.SpawnArrived(db, Dk2TerrainFixture.BileDemonCreatureId, Keeper, new TilePos(5, 5));
        world.SpawnArrived(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(7, 5));
        GameSimulation original = Combat(db, world);
        original.Run(1);

        GameSimulation restored = WorldSnapshot.FromBytes(WorldSnapshot.ToBytes(original), db);

        CreatureState after = restored.World.CreatureById(demon.Id)!;
        Assert.Equal(demon.FightTargetId, after.FightTargetId);
        Assert.Equal(demon.AttackRangeSquared, after.AttackRangeSquared);
        Assert.Equal(demon.LastFightScanTileIndex, after.LastFightScanTileIndex);
        Assert.Equal(original.StateHash(), restored.StateHash());
    }

    [Fact]
    public void TheLineWalkAsksEveryTileEnteredAndNeverTheFirst()
    {
        var grid = new BitGrid(8, 8);
        Assert.True(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(5), Centre(1)));

        grid.Block(3, 1);
        Assert.False(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(5), Centre(1)));
        Assert.False(LineOfSight.Clear(grid, Centre(5), Centre(1), Centre(1), Centre(1)));

        // The tile the walk starts in is never asked.
        grid.Clear();
        grid.Block(1, 1);
        Assert.True(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(5), Centre(1)));
    }

    [Fact]
    public void AtACornerEitherNeighbourBlocks_AndOnlyThenIsTheDiagonalAsked()
    {
        var grid = new BitGrid(8, 8);
        // Centre to centre along the diagonal crosses every tile corner exactly.
        Assert.True(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(3), Centre(3)));

        grid.Block(2, 1);
        Assert.False(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(3), Centre(3)));

        grid.Clear();
        grid.Block(1, 2);
        Assert.False(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(3), Centre(3)));

        grid.Clear();
        grid.Block(2, 2);
        Assert.False(LineOfSight.Clear(grid, Centre(1), Centre(1), Centre(3), Centre(3)));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(6, false)]
    public void AClosedDoorBlocksSightAndABarricadeDoesNot(byte doorId, bool blocks)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ThingProjection.Place(world, db,
            [new DoorThing(new byte[20]) { X = 6, Y = 5, PlayerId = Rival, Flags = 0, DoorId = doorId, Unknown_0011 = new byte[3] }]);
        var navigation = new Navigation.WorldSteering(db, world);
        navigation.Refresh();
        var sight = new WorldSight(navigation, world, db);

        Assert.Equal(blocks, sight.Blocks(6, 5));
        Assert.Equal(!blocks, LineOfSight.Clear(sight, Centre(5), Centre(5), Centre(7), Centre(5)));
        Assert.True(sight.Blocks(0, 0), "the impenetrable border is solid");
    }

    /// <summary>0x004528E0 reads the navigation byte's door nibble before the thing chain, and an
    /// open door or a blueprint leaves floor there: neither stops sight (door-blocking.md section 4).</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AnOpenDoorAndABlueprintDoNotBlockSight(bool open, bool blueprint)
    {
        (GameDatabase db, WorldState world) = OpenWorld();
        ThingProjection.Place(world, db,
            [new DoorThing(new byte[20]) { X = 6, Y = 5, PlayerId = Rival, Flags = 0, DoorId = 1, Unknown_0011 = new byte[3] }]);
        world.Doors[0].UnderConstruction = blueprint;
        var navigation = new Navigation.WorldSteering(db, world);
        navigation.Refresh();
        var sight = new WorldSight(navigation, world, db);
        Assert.True(sight.Blocks(6, 5) == !blueprint);

        world.Doors[0].Open = open;
        navigation.Refresh();
        Assert.False(sight.Blocks(6, 5));
        Assert.True(sight.DoorOn(6, 5), "the reach test still finds the door thing");
        Assert.True(LineOfSight.Clear(sight, Centre(5), Centre(5), Centre(7), Centre(5)));

        world.Doors[0].Open = false;
        world.Doors[0].UnderConstruction = false;
        Assert.True(sight.Blocks(6, 5), "closing it is seen at once, with no change of the door list");
    }

    // ------------------------------------------------------------------ helpers

    private static int Centre(int tile)
    {
        return CreatureState.CentreOf(tile);
    }

    /// <summary>The fixture map with its rock dug out into one open floor, five players.</summary>
    private static (GameDatabase, WorldState) OpenWorld(GameDatabase? database = null)
    {
        GameDatabase db = database ?? Dk2TerrainFixture.Database();
        var world = WorldState.FromMap(
            db, Dk2TerrainFixture.Map(), [(byte)0, PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        for (int y = 1; y < world.Height - 1; y++)
        {
            for (int x = 1; x < world.Width - 1; x++)
            {
                ref TileState tile = ref world.Tile(new TilePos(x, y));
                if (tile.TerrainId == Dk2TerrainFixture.Rock || tile.TerrainId == Dk2TerrainFixture.Gold
                    || tile.TerrainId == Dk2TerrainFixture.Gems)
                {
                    tile.TerrainId = Dk2TerrainFixture.DirtPath;
                }
            }
        }
        return (db, world);
    }

    private static GameSimulation Combat(GameDatabase db, WorldState world)
    {
        return new GameSimulation(db, world, 1, [new CombatSystem()]);
    }

    private sealed class BitGrid : ISightBlocker
    {
        private readonly bool[,] _blocked;
        public BitGrid(int width, int height)
        {
            _blocked = new bool[width, height];
        }

        public void Block(int x, int y)
        {
            _blocked[x, y] = true;
        }

        public void Clear()
        {
            Array.Clear(_blocked);
        }

        public bool Blocks(int x, int y)
        {
            return _blocked[x, y];
        }
    }
}
