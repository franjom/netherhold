// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The controlled player's possessing client (schema 13): turns, keys, the fly-in hold, selection and Fire over
/// the real <see cref="PossessionSession"/>, on the shipped data.</summary>
public sealed class PlayerPossessionDriverTests
{
    private static readonly PlayerId Viewer = new PlayerId(3);

    private sealed class Rig
    {
        public required GameDatabase Database;
        public required WorldState World;
        public required CreatureState Me;
        public required PlayerPossessionDriver Driver;
        public readonly List<PlayerCommand> Sent = [];

        public void Turns(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Driver.Tick(World, Sent);
            }
        }

        /// <summary>The creature stands where the view last posted it, as the simulation's pose would leave it.</summary>
        public void Pose()
        {
            Me.PosX = Driver.Session.View.X;
            Me.PosY = Driver.Session.View.Y;
        }
    }

    /// <summary>An open map with <paramref name="creature"/> possessed at (10, 10); with <paramref name="landed"/> the
    /// driver's fly-in is already over.</summary>
    private static Rig Open(byte? creature = null, bool landed = true)
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        const int size = 24;
        var tiles = new MapTile[size * size];
        for (int i = 0; i < tiles.Length; i++)
        {
            int x = i % size, y = i / size;
            tiles[i] = x is 0 or size - 1 || y is 0 or size - 1 ? new MapTile(1, 0, 0, 0) : new MapTile(8, Viewer.Value, 0, 0);
        }
        var world = WorldState.FromMap(db, new LevelMap(size, size, tiles), [1, 2, Viewer.Value, 4], fogOfWarEnabled: false);
        byte type = creature ?? db.Creatures.Values.Single(c => c.Name == "Goblin").CreatureId;
        CreatureState me = world.SpawnCreature(db, type, Viewer, new TilePos(10, 10));
        me.Body.Radius = SteeringMover.CrowdWordOf(db.CreatureById(type).FootprintRadius.Raw);
        WorldSteering.SyncBody(me);
        me.Possessed = true;
        world.Player(Viewer).PossessedCreatureId = me.Id;
        var rig = new Rig { Database = db, World = world, Me = me, Driver = new PlayerPossessionDriver(db, Viewer) };
        if (landed)
        {
            rig.Turns(9);
            rig.Sent.Clear();
        }
        return rig;
    }

    [InstallFact]
    public void TheFlyInHoldsTheStepAndThePoseForEightTurns()
    {
        Rig rig = Open(landed: false);
        rig.Turns(1);
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(15, 10)));
        PossessionView view = rig.Driver.Session.View;
        int x = view.X, yaw = view.Yaw;
        for (int turn = 1; turn < 8; turn++)
        {
            rig.Turns(1);
            Assert.False(rig.Driver.Settled);
            Assert.Equal((x, yaw), (view.X, view.Yaw));
        }
        Assert.Empty(rig.Sent);

        rig.Turns(1);

        Assert.True(rig.Driver.Settled);
        Assert.IsType<MovePossessedCreatureCommand>(Assert.Single(rig.Sent));
    }

    [InstallFact]
    public void ASteerTurnsTowardTheTileAndWalksUsingTheClientsStep()
    {
        Rig rig = Open();
        PossessionView view = rig.Driver.Session.View;
        int x = view.X, y = view.Y;
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(10, 4)));   // north: yaw 0

        rig.Turns(1);

        Assert.InRange(view.Yaw, 0, 8);
        Assert.InRange(view.X - x, -64, 64);
        // A turn moves a creature at most one tile (a clamp of the step); a goblin's walk is a fraction of it.
        Assert.InRange(y - view.Y, 1, 4096);
        MovePossessedCreatureCommand pose = Assert.Single(rig.Sent.OfType<MovePossessedCreatureCommand>());
        Assert.Equal(view.Y, pose.Pose.Position.Y.Raw);
        Assert.Equal(view.Yaw, pose.Pose.Heading.Value);

        // East: a quarter turn in one turn.
        rig.Pose();
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(20, view.Y >> 12), Run: true));
        rig.Turns(1);
        Assert.InRange(view.Yaw, 0x200 - 8, 0x200 + 8);
    }

    [InstallFact]
    public void ARunCoversMoreGroundThanAWalk()
    {
        int Travelled(bool run)
        {
            Rig rig = Open();
            int y = rig.Driver.Session.View.Y;
            rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(10, 3), run));
            rig.Turns(2);
            return y - rig.Driver.Session.View.Y;
        }
        Assert.True(Travelled(run: true) > Travelled(run: false));
    }

    [InstallFact]
    public void ASteerStopsWhenTheViewStandsOnTheTileAndAStopHoldsNoKeys()
    {
        Rig rig = Open();
        var goal = new TilePos(10, 9);
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, goal, Run: true));
        for (int i = 0; i < 6 && rig.Driver.Steering is not null; i++)
        {
            rig.Turns(1);
            rig.Pose();
        }
        Assert.Null(rig.Driver.Steering);
        Assert.Equal(goal, new TilePos(rig.Driver.Session.View.X >> 12, rig.Driver.Session.View.Y >> 12));

        rig.Pose();
        int y = rig.Driver.Session.View.Y;
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(10, 2)));
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Stop));
        rig.Turns(2);
        Assert.Equal(y, rig.Driver.Session.View.Y);
    }

    [InstallFact]
    public void AnAttackFacesTheTileSelectsTheAttackAndSendsOneFire()
    {
        Rig rig = Open();
        PossessionView view = rig.Driver.Session.View;
        // The target lies east and a little south of the creature.
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Attack, new TilePos(12, 11), Melee: true));

        rig.Turns(1);

        ActPossessedCreatureCommand fire = Assert.Single(rig.Sent.OfType<ActPossessedCreatureCommand>());
        Assert.True(fire.Melee);
        int want = Bearing.Of(CreatureState.CentreOf(12) - view.X, CreatureState.CentreOf(11) - view.Y);
        Assert.InRange(Math.Abs(((fire.Aim.Yaw.Value - want + 1024) & 0x7FF) - 1024), 0, 48);
        Assert.IsType<MovePossessedCreatureCommand>(rig.Sent[0]);   // the pose leads the turn's commands
        // Fired once: a held attack is not repeated.
        rig.Sent.Clear();
        rig.Turns(2);
        Assert.Empty(rig.Sent.OfType<ActPossessedCreatureCommand>());
    }

    [InstallFact]
    public void ASpellAttackSelectsItsSlotAndMeleeSelectsItBack()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef caster = db.Creatures.Values.First(c => c.Spells.Count > 0 && c.Spells[0].CreatureSpellId != 0 && c.Spells[0].LevelAvailable <= 1);
        Rig rig = Open(caster.CreatureId);

        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Attack, new TilePos(14, 10), Melee: false, Slot: 0));
        rig.Turns(2);

        Assert.False(rig.Driver.MeleeSelected);
        Assert.Equal(0, rig.Driver.SelectedSlot);
        ActPossessedCreatureCommand fire = Assert.Single(rig.Sent.OfType<ActPossessedCreatureCommand>());
        Assert.False(fire.Melee);
        Assert.Equal(0, fire.Slot.Value);
        Assert.InRange(fire.Aim.Yaw.Value, 0x200 - 48, 0x200 + 48);

        rig.Sent.Clear();
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Attack, new TilePos(14, 10), Melee: true));
        rig.Turns(2);
        Assert.True(rig.Driver.MeleeSelected);
        Assert.True(Assert.Single(rig.Sent.OfType<ActPossessedCreatureCommand>()).Melee);
    }

    [InstallFact]
    public void AnAttackReplacesAHeldSteerSoThePoseKeepsTheStrikeFacing()
    {
        Rig rig = Open();
        PossessionView view = rig.Driver.Session.View;
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(20, 10)));
        rig.Turns(1);
        rig.Pose();
        rig.Sent.Clear();

        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Attack, new TilePos(view.X >> 12, 4)));   // north, a quarter turn off
        rig.Turns(1);

        Assert.Null(rig.Driver.Steering);
        ActPossessedCreatureCommand fire = Assert.Single(rig.Sent.OfType<ActPossessedCreatureCommand>());
        MovePossessedCreatureCommand pose = Assert.Single(rig.Sent.OfType<MovePossessedCreatureCommand>());
        Assert.InRange(Math.Abs(((pose.Pose.Heading.Value - fire.Aim.Yaw.Value + 1024) & 0x7FF) - 1024), 0, 8);
        Assert.InRange(fire.Aim.Yaw.Value, 0, 48);
    }

    [InstallFact]
    public void AStopAlsoDropsAPendingAttack()
    {
        Rig rig = Open();
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Attack, new TilePos(10, 3)));
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Stop));
        rig.Turns(2);
        Assert.Empty(rig.Sent.OfType<ActPossessedCreatureCommand>());
    }

    [InstallFact]
    public void WhenThePossessionEndsTheHeldOrdersAndTheClientAreDropped()
    {
        Rig rig = Open();
        rig.Driver.Accept(new PossessionOrder(PossessionOrderKind.Steer, new TilePos(15, 10)));
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        rig.Me.Possessed = false;
        rig.Sent.Clear();

        rig.Turns(2);

        Assert.Empty(rig.Sent);
        Assert.False(rig.Driver.Settled);
        Assert.Null(rig.Driver.Steering);
    }
}
