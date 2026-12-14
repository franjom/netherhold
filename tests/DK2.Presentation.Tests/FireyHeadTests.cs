// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public class FireyHeadTests
{
    /// <summary>A host whose drawn clip has two 2000-range points (a creature's head pair) and three 6000-range ones.</summary>
    private sealed class HeadHost : ISceneFrameHost
    {
        public readonly List<(ushort Effect, FpPosition3 Point)> Requests = [];
        public readonly List<(uint First, uint Last)> Collected = [];
        public long Clock;
        public static readonly Vector3[] Head = [new Vector3(1f, 2f, -2f), new Vector3(1.1f, 2.1f, -2f)];
        public static readonly Vector3[] Feet = [new Vector3(1f, 1f, -2f)];

        public void BeginFrame() { }
        public void AdvanceHeartHealth() { }
        public bool PlaceCreature(CreatureId creature, in CreatureView pose, DrawPoint drawn, RenderEuler turn)
        {
            return true;
        }

        public void DrawCreatureClip(CreatureId creature, in CreatureView pose, double seconds) { }
        public void HideCreatureModel(CreatureId creature) { }
        public int FootstepCrossing(CreatureId creature)
        {
            return 0;
        }

        public void RequestFootstep(CreatureId creature, in CreatureView pose, int crossing) { }
        public void DrawBurningRed(CreatureId creature, in CreatureView pose) { }
        public void DrawCrackle(CreatureId creature, in CreatureView pose, GameTick tick) { }
        public bool TryGetControlPoint(CreatureId creature, uint point, out Vector3 render)
        {
            render = default;
            return false;
        }

        public bool TakesGemSparkles
        {
            get
            {
                return true;
            }
        }

        public EffectTime EffectClock()
        {
            return new EffectTime(Clock);
        }

        public void RequestGemSparkle(FpPosition3 point) { }

        public void CollectControlPoints(CreatureId creature, uint first, uint last, List<Vector3> render)
        {
            Collected.Add((first, last));
            render.Clear();
            render.AddRange(first == FireyHead.FirstPoint ? Head : Feet);
        }

        public void RequestMeshPointEffect(ushort effect, FpPosition3 point)
        {
            Requests.Add((effect, point));
        }

        public void DrawObjects(GameTick tick, float fraction) { }
        public void RefreshTorches() { }
    }

    private static CreatureView Burning(bool burning, FireFeetKind feet = FireFeetKind.None)
    {
        return new CreatureView(7, new PlayerId(1), posX: 3 * Fp32.One, posY: 5 * Fp32.One, default, default, 0, height: 0)
        {
            HeadFire = burning,
            FireFeet = feet,
            FloorHeight = 0x1000,
        };
    }

    [Fact]
    public void ABurningCreatureGivesOffEffect262AtEvery2000RangePointLastFirst()
    {
        var host = new HeadHost();
        var frame = new SceneFrame(host);
        frame.Add(new CreatureId(7), Burning(true));
        frame.Draw(new GameTick(1), 0f);

        Assert.Equal([(2000u, 2999u)], host.Collected);
        Assert.Equal(new ushort[] { 262, 262 }, host.Requests.Select(r => r.Effect));
        Assert.Equal(RenderWorld.ToNative(HeadHost.Head[1]), host.Requests[0].Point);
        Assert.Equal(RenderWorld.ToNative(HeadHost.Head[0]), host.Requests[1].Point);
    }

    [Fact]
    public void TheHeadFireComesBeforeTheFeetAsTheBucketWalkReachesThe2000sFirst()
    {
        var host = new HeadHost();
        var frame = new SceneFrame(host);
        frame.Add(new CreatureId(7), Burning(true, FireFeetKind.Steam));
        frame.Draw(new GameTick(1), 0f);

        Assert.Equal(new ushort[] { 262, 262, HornyFireFeet.SteamingFeetEffect }, host.Requests.Select(r => r.Effect));
    }

    [Fact]
    public void TheHeadFireIsPacedByTheQuantumAndStopsWithTheBurning()
    {
        var host = new HeadHost();
        var frame = new SceneFrame(host);
        frame.Add(new CreatureId(7), Burning(true));
        frame.Draw(new GameTick(1), 0f);
        host.Clock = EffectQuantumGate<CreatureId>.QuantumMilliseconds - 1;
        frame.Draw(new GameTick(1), .5f);
        Assert.Equal(2, host.Requests.Count);
        host.Clock = EffectQuantumGate<CreatureId>.QuantumMilliseconds;
        frame.Draw(new GameTick(2), 0f);
        Assert.Equal(4, host.Requests.Count);

        frame.Set(new CreatureId(7), Burning(false));
        host.Clock = 500;
        frame.Draw(new GameTick(3), 0f);
        Assert.Equal(4, host.Requests.Count);
    }

    [Fact]
    public void ACreatureBurnsWhileItsFireTimerRunsAndNotAsACorpseFollowingTheTimerLiveUnderTheInstallLagHypothesis()
    {
        var creature = new CreatureState { BurningTicks = 0 };
        Assert.False(FireyHead.CreatureBurns(creature));
        creature.BurningTicks = 40;
        Assert.True(FireyHead.CreatureBurns(creature));
        CreatureStateMachine.Release(creature);
        Assert.Equal(40, creature.BurningTicks);
        Assert.False(FireyHead.CreatureBurns(creature));
    }

    [Fact]
    public void OnlyTheRollingBoulderOverLavaBurns()
    {
        GameDatabase database = Database();
        MapTile[] tiles = [.. Enumerable.Repeat(new MapTile(DirtPath, 0, 0, 0), 16)];
        var world = WorldState.FromMap(database, new LevelMap(4, 4, tiles), [1, 2], false);
        world.Tile(2, 1).TerrainId = Lava;
        world.Tile(1, 1).TerrainId = Water;
        var boulder = new ObjectState
        {
            ObjectTypeId = BoulderRules.ObjectId,
            ProcessState = BoulderRules.ProcessState,
            PosX = CreatureState.CentreOf(2),
            PosY = CreatureState.CentreOf(1),
        };
        Assert.True(FireyHead.BoulderBurns(world, database, boulder));

        boulder.PosX = CreatureState.CentreOf(1);
        Assert.False(FireyHead.BoulderBurns(world, database, boulder));
        boulder.PosX = CreatureState.CentreOf(0);
        Assert.False(FireyHead.BoulderBurns(world, database, boulder));

        boulder.PosX = CreatureState.CentreOf(2);
        boulder.ProcessState = 0;
        Assert.False(FireyHead.BoulderBurns(world, database, boulder));
        var crate = new ObjectState { ObjectTypeId = 1, ProcessState = BoulderRules.ProcessState, PosX = boulder.PosX, PosY = boulder.PosY };
        Assert.False(FireyHead.BoulderBurns(world, database, crate));
    }

    private const byte DirtPath = 3, Water = 4, Lava = 5;

    private static GameDatabase Database()
    {
        return new GameDatabase(
        [
            Terrain(DirtPath, "Dirt Path", default),
            Terrain(Water, "Water", TerrainFlags.Water),
            Terrain(Lava, "Lava", TerrainFlags.Lava),
        ],
        rooms: [],
        creatures: [],
        variables: new GlobalVariables());
    }

    private static TerrainDef Terrain(byte id, string name, TerrainFlags flags)
    {
        return new TerrainDef()
        {
            Name = name,
            TerrainId = id,
            Flags = flags,
            StartingHealth = 1,
            MaxHealth = 1,
            GoldValue = 0,
            ManaGain = 0,
            MaxManaGain = 0,
            Damage = 0,
            MaxHealthTypeTerrainId = id,
            DestroyedTypeTerrainId = id,
            Depth = new Fp32(0),
            NameStringId = 0,
            TooltipStringId = 0,
        };
    }
}
