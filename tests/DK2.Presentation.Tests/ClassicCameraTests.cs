// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Buffers.Binary;
using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Kwd;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

public class ClassicCameraTests
{
    private static CameraThing Profile()
    {
        return new CameraThing(new byte[84])
        {
            CameraId = 3,
            Z = 4096,
            Zoom = 40960,
            MinZoom = 16384,
            MaxZoom = 53248,
            Lens = 8192,
            AnglePitch = 220,
            Flags = 0x26,
        };
    }

    [Theory]
    [InlineData(0, 40960, 20f)]
    [InlineData(122880, 40960, 30f)]
    [InlineData(0, 20480, 10f)]
    public void LightVisibilityDistanceIncludesTwiceTheCurrentUnscaledZoom(int authoredDistance, int zoom, float expected)
    {
        var camera = new ClassicCamera(Profile() with { ViewDistance = authoredDistance });
        camera.SetZoom(new Fp32(zoom));
        Assert.Equal(expected, camera.NativeViewDistance);
        Assert.Equal(expected, camera.Pose(Vector3.Zero, new CameraViewport(1280, 1280, 720)).FarClipDistance);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    [InlineData(1024, 1280)]
    public void AReferenceWidthKeepsDk2sDepthAndHorizontalCoverage(int width, int height)
    {
        var framed = new ClassicCamera(Profile()) { ReferenceScreenWidth = 1024 };
        ClassicCameraPose reference = new ClassicCamera(Profile()).Pose(Vector3.Zero, new CameraViewport(1024, 1024, 768));
        ClassicCameraPose pose = framed.Pose(Vector3.Zero, new CameraViewport(width, width, height));

        Assert.Equal(reference.Position.Length(), pose.Position.Length(), 4);
        Assert.Equal(HorizontalHalfAngle(reference, 1024, 768), HorizontalHalfAngle(pose, width, height), 5);
    }

    [Fact]
    public void WithoutAReferenceWidthAWiderScreenSeesMoreAsDk2Does()
    {
        var camera = new ClassicCamera(Profile());
        ClassicCameraPose small = camera.Pose(Vector3.Zero, new CameraViewport(1024, 1024, 768));
        ClassicCameraPose wide = camera.Pose(Vector3.Zero, new CameraViewport(2560, 2560, 1440));

        Assert.True(wide.VerticalFieldOfView > small.VerticalFieldOfView + 30);
        Assert.True(wide.Position.Length() < small.Position.Length());
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    public void LetterboxingCropsTheViewWithoutWideningTheLens(int width, int height)
    {
        var camera = new ClassicCamera(Profile()) { ReferenceScreenWidth = 1600 };
        ClassicCameraPose full = camera.Pose(Vector3.Zero, new CameraViewport(width, width, height));
        int croppedHeight = height * 3 / 4;
        ClassicCameraPose cropped = camera.Pose(Vector3.Zero, new CameraViewport(width, width, croppedHeight));
        Assert.Equal(full.Position, cropped.Position);
        Assert.Equal(HorizontalHalfAngle(full, width, height), HorizontalHalfAngle(cropped, width, croppedHeight), 5);
        Assert.True(cropped.VerticalFieldOfView < full.VerticalFieldOfView);
    }

    [Fact]
    public void TheViewAxisMeetsTheMiddleOfTheViewportAboveThePanel_Inferred()
    {
        var camera = new ClassicCamera(Profile());
        ClassicCameraPose pose = camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200));

        // The viewport ends at 1460 + 0x98 = 1612 of 1920: its middle is 806, 504 rows of 1200,
        // where the owner's captures put it (505).
        Assert.Equal(1f - 1612f / 1920f, pose.ProjectionCentreShift, 5);
        Assert.Equal(504, (int)Math.Round(ClassicCamera.ProjectionCentreFromTop(ClassicCamera.ExpandedPanelTop) * 1200));

        camera.ProjectionCentre = ClassicCamera.ProjectionCentreFromTop(ClassicCamera.CollapsedPanelTop);
        Assert.Equal(0f, camera.Pose(Vector3.Zero, new CameraViewport(1600, 1600, 1200)).ProjectionCentreShift, 5);
    }

    private static double HorizontalHalfAngle(ClassicCameraPose pose, int width, int height)
    {
        return Math.Atan(Math.Tan(pose.VerticalFieldOfView * Math.PI / 360) * width / height);
    }

    [Fact]
    public void LevelStartFocusUsesTileCentresAndLiteralHeightIndependentOfProfilePosition()
    {
        Vector3 focus = ClassicCamera.LevelStartFocus(new TilePos(14, 28));
        Assert.Equal(new Vector3(14.5f, 1f, -28.5f), focus);
        var ordinary = new ClassicCamera(Profile(), initialYaw: ClassicCamera.LevelStartYaw);
        var altered = new ClassicCamera(Profile() with { X = 99999, Y = -12345, Z = 45678 },
            initialYaw: ClassicCamera.LevelStartYaw);
        var viewport = new CameraViewport(640, 640, 480);
        Assert.Equal(ordinary.Pose(focus, viewport), altered.Pose(focus, viewport));
    }

    [Theory]
    [InlineData(0, 0, .5f, -.5f)]
    [InlineData(5, 15, 5.5f, -15.5f)]
    [InlineData(75, 9, 75.5f, -9.5f)]
    public void LevelStartFocusConvertsBothAuthoredTileCoordinates(int x, int y, float worldX, float worldZ)
    {
        Assert.Equal(new Vector3(worldX, 1, worldZ), ClassicCamera.LevelStartFocus(new TilePos(x, y)));
    }

    private static PlayerDef Player(byte id, ushort cameraX, ushort cameraY)
    {
        return new PlayerDef()
        {
            PlayerId = id,
            Name = "test",
            StartingGold = 0,
            HasAiFlag = false,
            TriggerId = 0,
            CameraX = cameraX,
            CameraY = cameraY,
            Ai = null!,
        };
    }

    [Fact]
    public void LevelStartFocusIsTheViewersAuthoredCameraTileElseTheMapCentre()
    {
        PlayerDef[] players = [Player(2, 1, 1), Player(3, 14, 28), Player(3, 5, 5)];
        Assert.Equal(new Vector3(14.5f, 1, -28.5f), ClassicCamera.LevelStartFocus(players, new PlayerId(3), 85, 85));
        Assert.Equal(new Vector3(42.5f, 1, -21f), ClassicCamera.LevelStartFocus(players, new PlayerId(4), 85, 42));
        Assert.Equal(new Vector3(42.5f, 1, -21f), ClassicCamera.LevelStartFocus(null, new PlayerId(3), 85, 42));
    }

    [Fact]
    public void LevelStartUsesNativeDiagonalYawWithoutChangingAuthoredPitch()
    {
        CameraThing profile = Profile();
        var camera = new ClassicCamera(profile, initialYaw: ClassicCamera.LevelStartYaw);
        ClassicCameraPose pose = camera.Pose(Vector3.Zero, new CameraViewport(640, 640, 480));
        Assert.Equal(45f, pose.YawDegrees);
        Assert.Equal(51.328125f, pose.PitchDegrees);
        Assert.True(pose.Position.X < 0);
        Assert.True(pose.Position.Z < 0);
        Assert.InRange(Math.Abs(pose.Position.X - pose.Position.Z), 0f, 0.00001f);
        Assert.Equal((ushort)0, profile.AngleYaw);
        camera.Rotate(new Dk2Angle(256));
        Assert.Equal(90f, camera.Pose(Vector3.Zero, new CameraViewport(640, 640, 480)).YawDegrees);
    }

    [InstallFact]
    public void LevelOneNorthernGoldProjectsLeftOfTheHeartAtStartup()
    {
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!;
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Assert.Equal("Gold", database.TerrainById(map[14, 24].TerrainId).Name);
        var focus = new Vector3(14.5f, 1f, -28.5f);
        var gold = new Vector3(14.5f, 1f, -24.5f);
        var camera = new ClassicCamera(Profile(), initialYaw: ClassicCamera.LevelStartYaw);
        ClassicCameraPose pose = camera.Pose(focus, new CameraViewport(640, 640, 480));
        var right = Vector3.Normalize(Vector3.Cross(pose.Up, pose.Forward));
        Assert.True(Vector3.Dot(gold - focus, right) < 0);
        Assert.True(camera.PanDirection(Vector2.UnitX).Z < 0);
    }

    [InstallFact]
    public void LoadsTheShippedOrdinaryProfileDespiteRepeatedGlobalIds()
    {
        CameraThing profile = GameDatabaseLoader.LoadCameraPresets(Dk2InstallGate.Path, "Level8")
            .Single(c => c.CameraId == 3);
        Assert.Equal(40960, profile.Zoom);
        Assert.Equal(16384, profile.MinZoom);
        Assert.Equal(53248, profile.MaxZoom);
        Assert.Equal(8192, profile.Lens);
        Assert.Equal((ushort)220, profile.AnglePitch);
    }

    [Fact]
    public void TheWinsZoomTakesItsSecond()
    {
        var camera = new ClassicCamera(Profile());
        camera.ZoomTo(new Fp32(0x5800), 1000, 5000);
        camera.AdvanceZoom(5000);
        Assert.Equal(40960, camera.Zoom.Raw);
        camera.AdvanceZoom(5250);
        Assert.Equal(40960 - 4608, camera.Zoom.Raw);
        camera.DelayZoom(400);
        camera.AdvanceZoom(5900);
        Assert.Equal(40960 - 9216, camera.Zoom.Raw);
        camera.SetZoom(new Fp32(40960));
        camera.AdvanceZoom(6150);
        Assert.Equal(40960 - 9216, camera.Zoom.Raw);
        camera.AdvanceZoom(6400);
        Assert.Equal(0x5800, camera.Zoom.Raw);
        Assert.False(camera.Zooming);
    }

    [Fact]
    public void AZoomWithoutADurationIsAtOnceAndKeptInTheLimits()
    {
        var camera = new ClassicCamera(Profile());
        camera.ZoomTo(new Fp32(1), 0, 5000);
        Assert.Equal(16384, camera.Zoom.Raw);
        Assert.False(camera.Zooming);
    }

    [Theory]
    [InlineData(640, 480, 10, 41.11209)]
    [InlineData(1280, 720, 5, 58.71551)]
    [InlineData(1920, 1080, 3.333333, 80.311998)]
    public void ProjectionUsesNativePixelLensAndScreenWidth(int width, int height, float distance, float fov)
    {
        var camera = new ClassicCamera(Profile());
        ClassicCameraPose pose = camera.Pose(Vector3.Zero,
            new CameraViewport(ScreenWidth: width, Width: width, Height: height));
        Assert.InRange(Vector3.Distance(Vector3.Zero, pose.Position), distance - 0.0001f, distance + 0.0001f);
        Assert.InRange(pose.VerticalFieldOfView, fov - 0.0001f, fov + 0.0001f);
        Assert.Equal(51.328125f, pose.PitchDegrees);
        Assert.True(pose.Position.Y > 0);
        Assert.True(pose.Position.Z < 0);
    }

    [Fact]
    public void PanelsChangeTheFrustumWithoutChangingTheFullScreenZoomScale()
    {
        var camera = new ClassicCamera(Profile());
        ClassicCameraPose full = camera.Pose(Vector3.Zero, new CameraViewport(640, 640, 480));
        ClassicCameraPose panel = camera.Pose(Vector3.Zero, new CameraViewport(640, 480, 360));
        Assert.Equal(full.Position, panel.Position);
        Assert.True(panel.VerticalFieldOfView < full.VerticalFieldOfView);
    }

    [Fact]
    public void WheelStepsAndSaturationUseTheNativeRawBounds()
    {
        var camera = new ClassicCamera(Profile());
        camera.ZoomIn();
        Assert.Equal(new Fp32(38720), camera.Zoom);
        camera.SetZoom(new Fp32(40960));
        camera.ZoomOut();
        Assert.Equal(new Fp32(43200), camera.Zoom);
        for (int i = 0; i < 100; i++)
        {
            camera.ZoomIn();
        }

        Assert.Equal(new Fp32(16384), camera.Zoom);
        for (int i = 0; i < 100; i++)
        {
            camera.ZoomOut();
        }

        Assert.Equal(new Fp32(53247), camera.Zoom);
    }

    [Fact]
    public void LockedRelativeZoomDoesNotChangeTheProfileDistance()
    {
        var camera = new ClassicCamera(Profile() with { Flags = 0x2E });
        camera.ZoomIn();
        camera.ZoomOut();
        Assert.Equal(new Fp32(40960), camera.Zoom);
    }

    [Fact]
    public void QuarterTurnKeepsFocusAndRotatesOffsetAndPanningTogether()
    {
        var camera = new ClassicCamera(Profile());
        var focus = new Vector3(14.5f, 1, -28.5f);
        ClassicCameraPose first = camera.Pose(focus, new CameraViewport(640, 640, 480));
        camera.Rotate(new Dk2Angle(512));
        ClassicCameraPose turned = camera.Pose(focus, new CameraViewport(640, 640, 480));
        Assert.Equal(90f, turned.YawDegrees);
        Assert.InRange(turned.Position.Z, focus.Z - 0.00001f, focus.Z + 0.00001f);
        Assert.True(turned.Position.X < focus.X);
        Assert.InRange(Vector3.Distance(focus, first.Position) - Vector3.Distance(focus, turned.Position), -0.00001f, 0.00001f);
        Assert.InRange(camera.PanDirection(Vector2.UnitY).X, 0.99999f, 1.00001f);
        camera.Rotate(new Dk2Angle(1536));
        Assert.Equal(0f, camera.Pose(focus, new CameraViewport(640, 640, 480)).YawDegrees);
    }

    [Fact]
    public void RejectsInvalidProjectionInputs()
    {
        Assert.Throws<ArgumentException>(() => new ClassicCamera(Profile() with { Lens = 0 }));
        Assert.Throws<ArgumentException>(() => new ClassicCamera(Profile() with { MaxZoom = 16384 }));
        var camera = new ClassicCamera(Profile());
        Assert.Throws<ArgumentOutOfRangeException>(() => camera.Pose(Vector3.Zero, new CameraViewport(0, 640, 480)));
    }

    [Fact]
    public void LockedYawAndVisibilityDistanceFollowTheAuthoredInputs()
    {
        var camera = new ClassicCamera(Profile() with { Flags = 0x27, ViewDistance = 30 * Fp32.One });
        camera.Rotate(new Dk2Angle(512));
        ClassicCameraPose pose = camera.Pose(Vector3.Zero, new CameraViewport(640, 640, 480));
        Assert.Equal(0f, pose.YawDegrees);
        Assert.Equal(30f, pose.FarClipDistance);
        Assert.Equal(20f, new ClassicCamera(Profile()).Pose(Vector3.Zero,
            new CameraViewport(640, 640, 480)).FarClipDistance);
    }

    [Fact]
    public void RollRotatesTheScreenUpWithoutMovingAnOverheadCamera()
    {
        var camera = new ClassicCamera(Profile() with { AnglePitch = 0, AngleRoll = 512 });
        ClassicCameraPose pose = camera.Pose(Vector3.Zero, new CameraViewport(640, 640, 480));
        Assert.InRange(Vector3.Distance(new Vector3(0, 10, 0), pose.Position), 0, 0.00001f);
        Assert.InRange(Vector3.Distance(Vector3.UnitX, pose.Up), 0, 0.00001f);
        Assert.InRange(Vector3.Distance(-Vector3.UnitY, pose.Forward), 0, 0.00001f);
    }

    [Fact]
    public void LaterGlobalRowsAndCampaignRowsOverrideWithoutReadingAnUnrelatedLevel()
    {
        string install = Path.Combine(Path.GetTempPath(), "dk2-camera-" + Guid.NewGuid().ToString("N"));
        string editor = Path.Combine(install, "Data", "editor");
        Directory.CreateDirectory(Path.Combine(editor, "maps"));
        try
        {
            KwdWriter.WriteFile(Path.Combine(editor, "GlobalVariables.kwd"),
                [CameraChunk((3, 1), (3, 2), (19, 99))]);
            KwdWriter.WriteFile(Path.Combine(editor, "maps", "ChosenThings.kld"), [CameraChunk((0x103, 3))]);
            File.WriteAllBytes(Path.Combine(editor, "maps", "UnrelatedThings.kld"), [0]);
            Assert.Equal(2, GameDatabaseLoader.LoadCameraPresets(install).Single().Zoom);
            Assert.Equal(3, GameDatabaseLoader.LoadCameraPresets(install, "Chosen").Single().Zoom);
        }
        finally { Directory.Delete(install, recursive: true); }
    }

    private static KwdChunk CameraChunk(params (ushort Id, int Zoom)[] rows)
    {
        byte[] content = new byte[92 * rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            Span<byte> record = content.AsSpan(i * 92, 92);
            BinaryPrimitives.WriteUInt32LittleEndian(record, 205);
            BinaryPrimitives.WriteUInt32LittleEndian(record.Slice(4), 84);
            BinaryPrimitives.WriteInt32LittleEndian(record.Slice(8 + 48), rows[i].Zoom);
            BinaryPrimitives.WriteUInt16LittleEndian(record.Slice(8 + 82), rows[i].Id);
        }
        byte[] header = new byte[28];
        BinaryPrimitives.WriteInt32LittleEndian(header, rows.Length);
        return new KwdChunk
        {
            Type = KwdRecordType.Things, ItemCount = rows.Length, HeaderBlock = header, Content = content,
            ContainerHeader = new KwdContainerHeader(0, 192, (uint)content.Length, content.Length),
        };
    }
}
