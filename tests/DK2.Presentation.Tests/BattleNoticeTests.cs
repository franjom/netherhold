// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The two silent notices beside the battle fly-in: the Trap Alarm Rings (<c>0x0042BFE0</c>) and the Call to Arms
/// tablet (<c>0x0042C1E0</c>), and what starts them.</summary>
public sealed class BattleNoticeTests
{
    private static readonly PlayerId Me = PlayerIds.FirstKeeper;
    private static readonly PlayerId Rival = new PlayerId(4);
    private static readonly HudScreen Screen = new HudScreen(1024, 768);

    [Fact]
    public void TheRingsStandUprightForTwoSecondsThenGlideToTheAlarmButton()
    {
        var notice = new BattleNotice(0);
        Assert.True(notice.StartRings(0, Screen, new Vector2(900, 600)));
        Assert.False(notice.StartRings(0, Screen, new Vector2(900, 600)));
        Assert.Equal((960f, 96f), (notice.Tablet.X, notice.Tablet.Y));      // (2400, 240) of 2560 x 1920
        Frame(notice, 1999);
        Assert.Equal((960f, 96f, 0), (notice.Tablet.X, notice.Tablet.Y, notice.Tablet.Frame));
        // DK2's up is -z; three quarters of a turn about axis 0 bring it to the screen's top.
        var up = Vector3.Transform(-Vector3.UnitZ, notice.Tablet.Turn());
        Assert.Equal(-1f, up.Y, 5);

        int frames = 0;
        for (double now = 2000; notice.Running; now += 33, frames++)
        {
            Frame(notice, now);
        }

        Assert.Equal((900f, 600f, 0f), (notice.Tablet.X, notice.Tablet.Y, notice.Tablet.Scale));
        Assert.InRange(frames, 34, 37);
    }

    [Fact]
    public void TheCallsTabletLeavesAtOnceFromTheFlagsPixelsReadAs640By480OnesOrFromAFixedPoint()
    {
        var small = new BattleNotice(0);
        Assert.True(small.StartCallToArms(5000, new HudScreen(640, 480), new Vector2(300, 400), Vector2.Zero));
        Assert.Equal((300f, 400f), (small.Tablet.X * 480 / 768, small.Tablet.Y * 480 / 768));

        var notice = new BattleNotice(0);
        Assert.True(notice.StartCallToArms(5000, Screen, new Vector2(300, 400), new Vector2(800, 600)));
        Assert.Equal((480f, 640f), (notice.Tablet.X, notice.Tablet.Y));     // x 1024 / 640, x 768 / 480
        Frame(notice, 5000);
        Assert.Equal(480 + 320 / 32f, notice.Tablet.X, 3);

        var hidden = new BattleNotice(0);
        Assert.True(hidden.StartCallToArms(5000, Screen, null, new Vector2(800, 600)));
        Assert.Equal((848f, 96f), (hidden.Tablet.X, hidden.Tablet.Y));      // (2120, 240) of 2560 x 1920
    }

    [Fact]
    public void ANoticeWaitsWhileTheGuiIsHiddenTheViewIsLetterboxedOrTheGameIsPaused()
    {
        var notice = new BattleNotice(0);
        notice.StartCallToArms(0, Screen, null, Vector2.Zero);
        Assert.False(notice.BeginFrame(0, false, false, false, [], new Random(1)));
        Assert.False(notice.BeginFrame(0, true, true, false, [], new Random(1)));
        Assert.False(notice.BeginFrame(0, true, false, true, [], new Random(1)));
        Assert.True(notice.Running);
    }

    [InstallFact]
    public void OnlyTheViewersOwnAlarmFiringStartsTheRings()
    {
        (GameDatabase db, WorldState world) = Level1();
        for (int i = 0; i < 2; i++)
        {
            RoomRules.Place(db, ref world.Tile(20 + i, 10), db.Room(RoomTypeId.Treasury), i == 0 ? Me : Rival);   // pays for the traps
            world.Tile(20 + i, 10).GoldHeld = 1_000_000;
        }

        TrapState mine = Place(world, db, 14, Me), other = Place(world, db, 16, Rival);
        mine.RechargeAt = 50;                                               // rang before the level was entered
        var triggers = new BattleNoticeTriggers(Me);
        triggers.Capture(world, db);
        Assert.False(triggers.AlarmFired);

        other.RechargeAt = 200;
        triggers.Capture(world, db);
        Assert.False(triggers.AlarmFired);
        mine.RechargeAt = 200;
        triggers.Capture(world, db);
        Assert.True(triggers.AlarmFired);
        triggers.Capture(world, db);
        Assert.False(triggers.AlarmFired);
    }

    [InstallFact]
    public void ACallRaisedWhileNoFlagStandsStartsTheTabletAndAMovedOneDoesNot()
    {
        (GameDatabase db, WorldState world) = Level1();
        var triggers = new BattleNoticeTriggers(Me);
        triggers.Capture(world, db);
        ObjectState first = Raise(world, db);
        triggers.Capture(world, db);
        Assert.Equal(first.Id, triggers.RaisedFlag);
        triggers.Capture(world, db);
        Assert.Equal(0, triggers.RaisedFlag);

        Raise(world, db);                                                   // cast again while the first stands
        triggers.Capture(world, db);
        Assert.Equal(0, triggers.RaisedFlag);

        world.Player(Me).CallToArms = default;
        triggers.Capture(world, db);
        ObjectState last = Raise(world, db);
        triggers.Capture(world, db);
        Assert.Equal(last.Id, triggers.RaisedFlag);
    }

    [InstallFact]
    public void AFlagThatStandsWhenTheLevelOpensStartsNoTablet()
    {
        (GameDatabase db, WorldState world) = Level1();
        Raise(world, db);
        var triggers = new BattleNoticeTriggers(Me);
        triggers.Capture(world, db);
        Assert.Equal(0, triggers.RaisedFlag);
        triggers.Capture(world, db);
        Assert.Equal(0, triggers.RaisedFlag);
    }

    [InstallFact]
    public void TheRingsMeshStandsAtTheNoticeAnEighthOfATabletsSizeWithItsHeadUp()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        using var art = InstallArtProvider.Open(Dk2InstallGate.Path, db);
        Assert.True(art.TryResolveEntry(AlarmRings.MeshName, out ResolvedAsset asset));
        Assert.True(art.TryLoadModel(asset, out KmfModel model));
        var notice = new BattleNotice(0);
        notice.StartRings(0, Screen, Vector2.Zero);
        var frame = new HudFrame();
        new AlarmRings(model).Draw(notice.Tablet, 0, 768, frame);
        HudVertex[] vertices = [.. frame.Draws.ToArray().SelectMany(d => frame.Vertices(d).ToArray())];
        Assert.NotEmpty(vertices);
        // The trap is 0.71 units high: 0.71 x 0.15 x 4096 / 8 = 55 pixels, all above its foot at y 96.
        Assert.InRange(vertices.Min(v => v.Y), 96 - 56, 96 - 53);
        Assert.InRange(vertices.Max(v => v.Y), 94, 96);
        Assert.InRange(vertices.Min(v => v.X), 930, 960);

        // 16 frames at 60 a second to the loop.
        float[] first = Xs(0);
        Assert.NotEqual(first, Xs(133));
        Assert.All(first.Zip(Xs(800.1), (a, b) => a - b), gap => Assert.InRange(gap, -0.5f, 0.5f));

        float[] Xs(double now)
        {
            var at = new HudFrame();
            var rings = new AlarmRings(model);
            rings.Draw(notice.Tablet, 0, 768, new HudFrame());
            rings.Draw(notice.Tablet, now, 768, at);
            return [.. at.Draws.ToArray().SelectMany(d => at.Vertices(d).ToArray()).Select(v => v.X).Order()];   // the draw order follows depth
        }
    }

    private static void Frame(BattleNotice notice, double now)
    {
        Assert.True(notice.BeginFrame(now, true, false, false, [], new Random(1)));
        notice.EndFrame(now);
    }

    private static ObjectState Raise(WorldState world, GameDatabase db)
    {
        ObjectState flag = world.SpawnObject(db, CallToArmsRules.ObjectTypeId, Me, world.TileIndex(new TilePos(12, 14)));
        flag.ProcessState = CallToArmsRules.Activated;
        world.Player(Me).CallToArms = new CallToArmsState { On = true, ObjectId = flag.Id, X = 12, Y = 14 };
        return flag;
    }

    private static (GameDatabase, WorldState) Level1()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [Me.Value, Rival.Value], fogOfWarEnabled: false);
        return (db, world);
    }

    private static TrapState Place(WorldState world, GameDatabase db, int x, PlayerId owner)
    {
        byte path = db.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId;
        world.Tile(x, 10).TerrainId = path;
        world.Tile(x, 10).OwnerPlayerId = owner.Value;
        byte alarm = db.Traps.Values.Single(t => t.Name == "Alarm Trap").TrapId;
        Assert.Equal(BlueprintPlacementRules.Verdict.Allowed, BlueprintPlacementRules.PlaceTrap(world, db, new TilePos(x, 10), owner, alarm));
        return world.TrapAt(x, 10, owner)!;
    }
}
