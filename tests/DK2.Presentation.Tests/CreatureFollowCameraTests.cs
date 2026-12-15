// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Steering;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The follow arm of <c>Camera_Update</c> (<c>0x0044CAF5</c>–<c>0x0044CD9F</c>) and its viewpoint
/// search <c>0x00452710</c>, on Level 1's map with its floor dug by hand.</summary>
public sealed class CreatureFollowCameraTests
{
    private const byte Keeper = PlayerIds.FirstKeeper;
    private const byte Rock = 2, ClaimedPath = 8;
    private static readonly TimeSpan Frame = ClassicCameraControls.NativeFramePeriod;

    /// <summary>All rock but the rectangle, with an Imp on <paramref name="at"/>.</summary>
    private static (GameDatabase Db, WorldState World, CreatureState Creature, ClassicCamera Camera) Start(
        TilePos at, int x0, int y0, int x1, int y1, ushort yaw = 0)
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [Keeper], fogOfWarEnabled: false);
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                bool floor = x >= x0 && x <= x1 && y >= y0 && y <= y1;
                tile.TerrainId = floor ? ClaimedPath : Rock;
                tile.OwnerPlayerId = Keeper;
            }
        }

        CreatureState creature = world.SpawnCreature(db, db.CreatureByName("Imp")!.CreatureId, Keeper, at);
        var profile = new CameraThing(new byte[84])
        {
            CameraId = 3, Z = 4096, Zoom = 40960, MinZoom = 16384, MaxZoom = 53248, Lens = 8192, AnglePitch = 220, Flags = 0x26,
        };
        return (db, world, creature, new ClassicCamera(profile, new Dk2Angle(yaw)));
    }

    [InstallFact]
    public void TheViewpointIsTheFarthestTileInSightAndTiesGoToTheHighCorner()
    {
        (GameDatabase db, WorldState world, CreatureState creature, ClassicCamera camera) = Start(new TilePos(10, 10), 5, 5, 15, 15);
        var follow = new CreatureFollowCamera();

        follow.Advance(camera, world, db, creature, Frame);

        Assert.Equal((CreatureState.CentreOf(13), CreatureState.CentreOf(13)), follow.Viewpoint);
    }

    [InstallFact]
    public void ItTurnsAnEighthOfTheGapAndAtMost32AFrame()
    {
        // A corridor along x, its only far end three tiles west: the bearing from there to the creature is 0x200.
        (GameDatabase db, WorldState world, CreatureState creature, ClassicCamera camera) = Start(new TilePos(10, 10), 7, 10, 10, 10);
        var follow = new CreatureFollowCamera();

        Assert.True(follow.Advance(camera, world, db, creature, Frame));
        Assert.Equal((CreatureState.CentreOf(7), CreatureState.CentreOf(10)), follow.Viewpoint);
        Assert.Equal(32, camera.Yaw.Value);

        camera.Face(new Dk2Angle(0x200 - 80));
        follow.Advance(camera, world, db, creature, Frame);
        Assert.Equal(0x200 - 70, camera.Yaw.Value);

        camera.Face(new Dk2Angle(0x200 - 7));
        Assert.False(follow.Advance(camera, world, db, creature, Frame));

        // The short way round: 0x700 is 0x300 short of 0x200 across zero.
        camera.Face(new Dk2Angle(0x700));
        follow.Advance(camera, world, db, creature, Frame);
        Assert.Equal(0x720, camera.Yaw.Value);
    }

    [InstallFact]
    public void TheViewpointStaysWhileTheCreatureIsInSightOfItAndMovesWhenItIsHidden()
    {
        (GameDatabase db, WorldState world, CreatureState creature, ClassicCamera camera) = Start(new TilePos(10, 10), 7, 10, 14, 10);
        var follow = new CreatureFollowCamera();
        follow.Advance(camera, world, db, creature, Frame);
        (int X, int Y) first = follow.Viewpoint;
        Assert.Equal((CreatureState.CentreOf(13), CreatureState.CentreOf(10)), first);

        creature.PosX = CreatureState.CentreOf(8);
        follow.Advance(camera, world, db, creature, Frame);
        Assert.Equal(first, follow.Viewpoint); // five tiles away now, still in sight

        world.Tile(11, 10).TerrainId = Rock;
        follow.Advance(camera, world, db, creature, Frame);
        Assert.Equal((CreatureState.CentreOf(10), CreatureState.CentreOf(10)), follow.Viewpoint);
    }

    [InstallFact]
    public void AShutDoorStopsTheSearchButDoesNotHideTheCreatureFromAViewpointItHas()
    {
        // 0x00452710 asks 0x004512F0 with (0, 1), the retention test 0x0044CC2F with (1, 1).
        (GameDatabase db, WorldState world, CreatureState creature, ClassicCamera camera) = Start(new TilePos(10, 10), 9, 10, 14, 10);
        var kept = new CreatureFollowCamera();
        kept.Advance(camera, world, db, creature, Frame);
        (int X, int Y) beyond = (CreatureState.CentreOf(13), CreatureState.CentreOf(10));
        Assert.Equal(beyond, kept.Viewpoint);

        DoorDef plain = db.Doors.Values.First(d => (d.Flags & (DoorFlags.Barricade | DoorFlags.Secret)) == 0);
        ThingProjection.Place(world, db, [new DoorThing(new byte[20])
        {
            X = 12, Y = 10, PlayerId = Keeper, DoorId = plain.DoorId, Unknown_0011 = new byte[3],
        }]);
        Assert.Single(world.Doors, d => d.X == 12 && d.Y == 10);

        kept.Advance(camera, world, db, creature, Frame);
        Assert.Equal(beyond, kept.Viewpoint);
        var fresh = new CreatureFollowCamera();
        fresh.Advance(camera, world, db, creature, Frame);
        Assert.Equal((CreatureState.CentreOf(11), CreatureState.CentreOf(10)), fresh.Viewpoint);
    }

    [InstallFact]
    public void WithNowhereToLookFromItFacesHalfATurnAtOnce()
    {
        (GameDatabase db, WorldState world, CreatureState creature, ClassicCamera camera) = Start(new TilePos(10, 10), 10, 10, 10, 10, yaw: 100);
        var follow = new CreatureFollowCamera();
        follow.Advance(camera, world, db, creature, Frame);
        Assert.Equal((creature.PosX, creature.PosY), follow.Viewpoint);
        Assert.Equal(Bearing.HalfTurn, camera.Yaw.Value);
    }

    [InstallFact]
    public void TheTurnDoesNotDependOnTheHostsFrameRate()
    {
        (GameDatabase db, WorldState world, CreatureState creature, ClassicCamera whole) = Start(new TilePos(10, 10), 7, 10, 10, 10);
        (_, _, _, ClassicCamera split) = Start(new TilePos(10, 10), 7, 10, 10, 10);
        new CreatureFollowCamera().Advance(whole, world, db, creature, Frame * 4);
        var follow = new CreatureFollowCamera();
        for (int i = 0; i < 16; i++)
        {
            follow.Advance(split, world, db, creature, Frame / 4);
        }

        Assert.Equal(whole.Yaw, split.Yaw);
        Assert.Equal(128, whole.Yaw.Value);
    }
}
