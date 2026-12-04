// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>What a set <c>+0x92</c> bit 0 draws on an Electric Chair (<c>0x005A406D</c>): three link passes over the
/// run of 4000-range mesh points, at the electrified crackle's amplitude.</summary>
public sealed class ChairSparksTests
{
    private static readonly uint[] ChairIds = [4000, 4002, 4004, 4005, 4006, 4007, 4008, 4009];

    /// <summary>The chair's eight points hold 13 pairs that are not id neighbours; each of the three calls at
    /// <c>0x005A4126</c>, <c>0x005A413E</c> and <c>0x005A4156</c> draws the random for every one of them.</summary>
    [Fact]
    public void ARunIsScannedThreeTimesAndItsBoundIsEightTimesTheOuterIndex()
    {
        var random = new AlwaysOne();
        var pairs = new LightningCracklePairs(random);
        var segments = new List<LightningSegment>();

        pairs.ChooseRunsInto(Chair(), ChairSparks.FirstPoint, ChairSparks.EndPoint, ChairSparks.Passes, segments);

        Assert.Equal(39, segments.Count);
        Assert.Equal(39, random.Bounds.Count);
        int[] onePass = [56, 56, 48, 48, 40, 40, 32, 32, 24, 24, 16, 16, 8];
        Assert.Equal([.. onePass, .. onePass, .. onePass], random.Bounds);
    }

    /// <summary>The bucket test takes ids 4000 to 4999 only, and each separated run is scanned on its own.</summary>
    [Fact]
    public void OnlyRunsInTheFourThousandRangeAreScannedEachOnItsOwn()
    {
        var random = new AlwaysOne();
        var pairs = new LightningCracklePairs(random);
        var segments = new List<LightningSegment>();
        LightningControlPoint[] points = [Point(10, 0), Point(1999, 1), Point(3999, 2),
            Point(4000, 3), Point(4010, 4), Point(5000, 5), Point(4500, 6), Point(4600, 7), Point(10001, 8)];

        pairs.ChooseRunsInto(points, 4000, 5000, 1, segments);

        Assert.Equal(new[] { 8, 8 }, random.Bounds);
        Assert.Equal([new LightningSegment(Vector3.UnitX * 3, Vector3.UnitX * 4),
            new LightningSegment(Vector3.UnitX * 6, Vector3.UnitX * 7)], segments);
    }

    /// <summary>The sparks are a bolt pass of their own: the electrified crackle's id test (below 2000) never sees the
    /// chair's points, and the chair pass never sees an electrified creature's.</summary>
    [Fact]
    public void TheChairPassDrawsBoltsAndTheCracklePassDoesNotSeeTheChairsPoints()
    {
        LightningControlPoint[] chair = Chair();
        LightningControlPoint[] creature = [Point(1, 0), Point(8, 1), Point(12, 2), Point(17, 3)];
        int chairBolts = 0, crackleBolts = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var sparks = new LightningDrawList(Effects(), seed);
            var crackle = new LightningDrawList(Effects(), seed);
            var chairOnCrackle = new LightningDrawList(Effects(), seed);
            var creatureOnSparks = new LightningDrawList(Effects(), seed);
            foreach (LightningDrawList list in new[] { sparks, crackle, chairOnCrackle, creatureOnSparks })
            {
                list.BeginFrame(Matrix4x4.Identity, Matrix4x4.Identity);
            }

            for (int frame = 0; frame < 20; frame++)
            {
                sparks.DrawChairSparks(chair);
                chairOnCrackle.DrawCrackle(chair);
                creatureOnSparks.DrawChairSparks(creature);
                crackle.DrawCrackle(creature);
            }

            chairBolts += sparks.Vertices.Count;
            crackleBolts += crackle.Vertices.Count;
            Assert.Empty(chairOnCrackle.Vertices);
            Assert.Empty(creatureOnSparks.Vertices);
        }

        Assert.True(chairBolts > 0, "the chair's points drew no sparks");
        Assert.True(crackleBolts > 0, "the control crackle drew nothing");
    }

    /// <summary>The pass runs once per drawn frame and the bolts rebuild each time, as the creature crackle's do.</summary>
    [Fact]
    public void ASparkFrameHasBoltsFromTheThreePasses()
    {
        int busiest = 0;
        var draws = new LightningDrawList(Effects(), 7);
        draws.BeginFrame(Matrix4x4.Identity, Matrix4x4.Identity);
        for (int frame = 0; frame < 200; frame++)
        {
            int before = draws.Vertices.Count;
            draws.DrawChairSparks(Chair());
            busiest = Math.Max(busiest, draws.Vertices.Count - before);
        }

        Assert.True(draws.Vertices.Count > 0);
        Assert.True(busiest >= 8, $"no frame drew a bolt ({busiest} vertices)");
    }

    [Theory]
    [InlineData(true, 1u, true)]
    [InlineData(true, 0u, false)]
    [InlineData(true, 2u, false)]
    [InlineData(false, 1u, false)]
    public void SparksShowWhileThePulseHoldsAndTortureDetailsIsOne(bool pulse, uint details, bool shows)
    {
        Assert.Equal(shows, ChairSparks.Shows(pulse, details));
    }

    /// <summary>The view hands the renderer the pulse (<c>TortureChairPulse</c>) and, once it ends, a changed object so
    /// the sparks stop; Torture Details 0 draws the <c>g_</c> art and no sparks.</summary>
    [InstallFact]
    public void TheChairsViewShowsSparksWhileAPulseHoldsAndThePresenterPushesBothEdges()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef wizard = database.Creatures.Values.Single(c => c.Name == "Wizard");
        (GameSimulation simulation, _, _) = ElectricChairRenderingTests.Seat(database, wizard);
        WorldState world = simulation.World;
        ObjectState chair = world.Objects.First(o => o.ObjectTypeId == TortureRules.ElectricChairObjectId);
        var view = new WorldView(database);
        var target = new ChairTarget();
        var presenter = new ScenePresenter(view, AssetProviderChain.Standard(), target);

        presenter.Present(world);
        Assert.False(target.Shows(chair.Id));

        while (!chair.TortureChairPulse)
        {
            simulation.Tick();
            Assert.True(world.CurrentTick.Value < 200, "the chair never pulsed");
        }

        presenter.Present(world);
        Assert.True(target.Shows(chair.Id));
        world.TortureDetails = 0;
        Assert.False(view.Objects(world).Single(o => o.Id == chair.Id).SparksShow);
        world.TortureDetails = WorldState.TortureDetailsOn;
        Assert.True(view.Objects(world).Single(o => o.Id == chair.Id).SparksShow);

        while (chair.TortureChairPulse)
        {
            simulation.Tick();
        }

        presenter.Present(world);
        Assert.False(target.Shows(chair.Id));
    }

    private static LightningControlPoint[] Chair()
    {
        return [.. ChairIds.Select((id, i) => Point(id, i))];
    }

    private static LightningControlPoint Point(uint id, int x)
    {
        return new LightningControlPoint(id, Vector3.UnitX * x);
    }

    private static RoomConstructionParticles Effects()
    {
        return new RoomConstructionParticles(new GameDatabase([], [], [], new GlobalVariables()), 1, () => default);
    }

    private sealed class AlwaysOne : IRandomAlgorithm
    {
        public List<int> Bounds { get; } = [];

        public int NextInt(int exclusiveMax)
        {
            Bounds.Add(exclusiveMax);
            return 1;
        }

        public void HashInto(ref Hash64 hash)
        {
        }
    }

    private sealed class ChairTarget : IRenderTarget
    {
        private readonly Dictionary<int, bool> _sparks = [];

        public bool Shows(int objectId)
        {
            return _sparks[objectId];
        }

        public void CreateObject(int i, in ObjectView o, in ResolvedAsset m) { _sparks[i] = o.SparksShow; }
        public void UpdateObject(int i, in ObjectView o, in ResolvedAsset m) { _sparks[i] = o.SparksShow; }
        public void RemoveObject(int i) { _sparks.Remove(i); }
        public void CreateTile(int i, in TileView t, in ResolvedAsset g, in ResolvedAsset f) { }
        public void UpdateTile(int i, in TileView t, in ResolvedAsset g, in ResolvedAsset f) { }
        public void CreateCreature(int i, in CreatureView c, in ResolvedAsset m, in ResolvedAsset a) { }
        public void UpdateCreature(int i, in CreatureView c, in ResolvedAsset m, in ResolvedAsset a) { }
        public void RemoveCreature(int i) { }
        public void CreateStructure(StructureId id, in StructureView s, in ResolvedAsset m) { }
        public void UpdateStructure(StructureId id, in StructureView s, in ResolvedAsset m) { }
        public void RemoveStructure(StructureId id) { }
        public void CreateTorch(int i, in TorchView t, in ResolvedAsset m) { }
        public void UpdateTorch(int i, in TorchView t, in ResolvedAsset m) { }
        public void RemoveTorch(int i) { }
        public void Flush() { }
    }
}
