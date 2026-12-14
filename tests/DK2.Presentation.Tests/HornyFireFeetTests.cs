// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

public class HornyFireFeetTests
{
    /// <summary>A host whose drawn clip has three 6000-range points: two on the ordinary floor, one lifted.</summary>
    private sealed class FeetHost : ISceneFrameHost
    {
        public readonly List<(ushort Effect, FpPosition3 Point)> Requests = [];
        public long Clock;
        public static readonly Vector3[] Points = [new Vector3(1f, 1f, -2f), new Vector3(2f, 1.005f, -2f), new Vector3(3f, 1.4f, -2f)];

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
            Assert.Equal((6000u, 6999u), (first, last));
            render.Clear();
            render.AddRange(Points);
        }

        public void RequestMeshPointEffect(ushort effect, FpPosition3 point)
        {
            Requests.Add((effect, point));
        }

        public void DrawObjects(GameTick tick, float fraction) { }
        public void RefreshTorches() { }
    }

    private static CreatureView Reaper(FireFeetKind kind)
    {
        return new CreatureView(7, new PlayerId(1), posX: 3 * Fp32.One, posY: 5 * Fp32.One, default, default, 0, height: 0)
        {
            FireFeet = kind,
            FloorHeight = 0x1000,
        };
    }

    [Fact]
    public void OnDryGroundThePointsOnTheFloorLeaveAFireStepThenEveryPointBurnsLastFirst()
    {
        var host = new FeetHost();
        var frame = new SceneFrame(host);
        frame.Add(new CreatureId(7), Reaper(FireFeetKind.Fire));
        frame.Draw(new GameTick(1), 0f);

        Assert.Equal(new ushort[] { 292, 292, 268, 268, 268 }, host.Requests.Select(r => r.Effect));
        Assert.Equal(RenderWorld.ToNative(FeetHost.Points[0]), host.Requests[0].Point);
        Assert.Equal(RenderWorld.ToNative(FeetHost.Points[1]), host.Requests[1].Point);
        Assert.Equal(RenderWorld.ToNative(FeetHost.Points[2]), host.Requests[2].Point);
    }

    [Fact]
    public void OnWaterEveryPointSteamsAndNoneLeavesAStep()
    {
        var host = new FeetHost();
        var frame = new SceneFrame(host);
        frame.Add(new CreatureId(7), Reaper(FireFeetKind.Steam));
        frame.Draw(new GameTick(1), 0f);

        Assert.Equal(new ushort[] { 282, 282, 282 }, host.Requests.Select(r => r.Effect));
    }

    [Fact]
    public void TheFeetBurnOncePerFiftyMillisecondQuantumAndNotAtAllWithoutTheMark()
    {
        var host = new FeetHost();
        var frame = new SceneFrame(host);
        frame.Add(new CreatureId(7), Reaper(FireFeetKind.Fire));
        frame.Draw(new GameTick(1), 0f);
        host.Clock = 40;
        frame.Draw(new GameTick(1), .5f);
        Assert.Equal(5, host.Requests.Count);
        host.Clock = 50;
        frame.Draw(new GameTick(2), 0f);
        Assert.Equal(10, host.Requests.Count);

        frame.Set(new CreatureId(7), Reaper(FireFeetKind.None));
        host.Clock = 200;
        frame.Draw(new GameTick(3), 0f);
        Assert.Equal(10, host.Requests.Count);
    }
}
