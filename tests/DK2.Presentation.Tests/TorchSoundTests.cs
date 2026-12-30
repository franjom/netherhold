// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Media;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.TestSupport;
using FakeAssets = DK2.Presentation.Tests.ClassicSoundMixerTests.FakeAssets;
using FakeOutput = DK2.Presentation.Tests.ClassicSoundMixerTests.FakeOutput;
using FakeSource = DK2.Presentation.Tests.ClassicSoundMixerTests.FakeSource;

namespace DK2.Presentation.Tests;

/// <summary>The torch heard in a possessed view (Q2219, <c>0x0043BA61</c>-<c>0x0043BC06</c>) and the level's one-shot atmosphere
/// (Q1918, <c>0x00567691</c>), through <see cref="LevelSoundDriver.Update"/>.</summary>
public sealed class TorchSoundTests
{
    private static async Task<(LevelSoundDriver Driver, FakeOutput Output)> Driver(GameDatabase database)
    {
        var torch = new SoundCategory("object_torch");
        FakeAssets assets = new FakeAssets()
            .With(torch, SoundMapBytes.Maps("Global\\Torch", new SoundMapBytes.Group(0xFB, 1, 0x06,
                new SoundMapBytes.Item(20f, [(1, 1, 0)], Volume: 60, Parameter: TorchSound.ParameterId))))
            .With(FrontEndAtmosphere.Request.Category, SoundMapBytes.Maps("Global\\Atmos", new SoundMapBytes.Group(0x2EA, 1, 0x204,
                new SoundMapBytes.Item(20f, [(1, 1, 0)], Volume: 21, DelayMinimum: 8000, DelayMaximum: 8000))));
        var output = new FakeOutput();
        var mixer = new ClassicSoundMixer(output, assets, 0);
        await mixer.Prefetch([torch, FrontEndAtmosphere.Request.Category], 1);
        return (new LevelSoundDriver(mixer, database, PlayerIds.FirstKeeper), output);
    }

    private static FakeSource? Torch(FakeOutput output)
    {
        return output.Effects.SingleOrDefault(e => e.IsPlaying && e.Offset is not null);
    }

    [InstallFact]
    public async Task TheNearestTorchBurnsLouderTheCloserAPossessedCreatureStandsAndIsSilentInTheOrdinaryView()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [0, 1]);
        var torches = new TorchLayout(database);
        torches.Update(world);
        TorchView torch = Enumerable.Range(0, world.TileCount).Select(torches.At).First(t => t is not null)!.Value;
        (LevelSoundDriver driver, FakeOutput output) = await Driver(database);

        driver.Update(world, null, 33, null, torches);
        Assert.Null(Torch(output));

        driver.Update(world, null, 66, new FpPosition3(new Fp32(torch.PosX), new Fp32(torch.PosY), default), torches);
        FakeSource source = Torch(output)!;
        Assert.Equal(60 / 127f, source.Volume, 5);
        Assert.Equal(0f, source.Offset!.Value.Length(), 5);

        // A tile away: 75 of 100, on the same voice, which stays beside the listener where it was placed.
        (int dx, int dy) = FreeSide(world, torches, torch);
        driver.Update(world, null, 99, At(torch, dx * 4096, dy * 4096), torches);
        Assert.Same(source, Torch(output));
        Assert.Equal(45 / 127f, source.Volume, 5);
        driver.Update(world, null, 110, At(torch, dx * 4096, dy * 4096), torches);
        Assert.Equal(0f, source.Offset!.Value.Length(), 5);

        driver.Update(world, null, 132, null, torches);
        Assert.Null(Torch(output));

        // Started off the torch, it is placed by the camera's exact point, not its tile's centre.
        driver.Update(world, null, 165, At(torch, dx * 1024, dy * 1024), torches);
        Assert.Equal(.25f, Torch(output)!.Offset!.Value.Length(), 3);
    }

    private static FpPosition3 At(in TorchView torch, int dx, int dy)
    {
        return new FpPosition3(new Fp32(torch.PosX + dx), new Fp32(torch.PosY + dy), default);
    }

    /// <summary>A direction whose point one tile from the torch has that torch as its nearest.</summary>
    private static (int Dx, int Dy) FreeSide(WorldState world, TorchLayout torches, TorchView torch)
    {
        return new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(d => TorchSound.Nearest(world, torches,
            At(torch, d.Item1 * 4096, d.Item2 * 4096), out TorchView near, out _) && near.Equals(torch));
    }

    [InstallFact]
    public void TheNearestTorchIsTheOneBruteForceFindsInTheNineTiles()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [0, 1]);
        var torches = new TorchLayout(database);
        torches.Update(world);
        TorchView[] all = [.. Enumerable.Range(0, world.TileCount).Select(torches.At).OfType<TorchView>()];
        int ties = 0, none = 0, found = 0;
        for (int index = 0; index < world.TileCount; index++)
        {
            int tileX = index % world.Width, tileY = index / world.Width;
            int focusX = (tileX * 4096) + 2048, focusY = (tileY * 4096) + 2048;
            // Columns first, so among equally near torches the smallest X tile, then the smallest Y tile, wins.
            (long Distance, TorchView Torch)[] near = [.. all
                .Where(t => Math.Abs((t.FloorTileIndex % world.Width) - tileX) <= 1 && Math.Abs((t.FloorTileIndex / world.Width) - tileY) <= 1)
                .Select(t => (Distance: ((long)(t.PosX - focusX) * (t.PosX - focusX) >> 12) + ((long)(t.PosY - focusY) * (t.PosY - focusY) >> 12), Torch: t))
                .OrderBy(t => t.Distance).ThenBy(t => t.Torch.FloorTileIndex % world.Width).ThenBy(t => t.Torch.FloorTileIndex)];
            bool any = TorchSound.Nearest(world, torches, new FpPosition3(new Fp32(focusX), new Fp32(focusY), default), out TorchView torch, out byte parameter);
            Assert.Equal(near.Length > 0, any);
            if (!any)
            {
                none++;
                continue;
            }

            found++;
            ties += near.Length > 1 && near[0].Distance == near[1].Distance ? 1 : 0;
            Assert.Equal(near[0].Torch, torch);
            Assert.Equal(unchecked((byte)(100 - (near[0].Distance * 100 >> 14))), parameter);
        }

        Assert.True(found > 0 && none > 0 && ties > 0, $"found {found}, none {none}, ties {ties}");
    }

    /// <summary>100 less 25 a square tile, in whole numbers; past two tiles the byte wraps (0x0043BBAA-0x0043BBC2).</summary>
    [Theory]
    [InlineData(0f, 100)]
    [InlineData(1f, 75)]
    [InlineData(4f, 0)]
    [InlineData(4.5f, 244)]
    public void TheParameterFallsWithTheSquareOfTheDistance(float squareTiles, byte expected)
    {
        Assert.Equal(expected, TorchSound.ParameterAt((uint)(squareTiles * 4096)));
    }

    [InstallFact]
    public async Task ALevelPlaysTheOneShotAtmosphereWithTheMusicSwitchOffAndOnlyOnceAtATime()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var world = WorldState.FromMap(database, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [0, 1]);
        (LevelSoundDriver driver, FakeOutput output) = await Driver(database);
        driver.Mixer.SetVolumes(master: 100, speech: 100, music: 100, effects: 100, speechOn: true, musicOn: false, effectsOn: true);
        driver.Update(world, null, 33);
        FakeSource atmosphere = Assert.Single(output.Effects, e => e.IsPlaying);
        Assert.Equal(21 / 127f, atmosphere.Volume, 5);
        driver.Update(world, null, 66);
        Assert.Equal(1, atmosphere.Plays);
        Assert.Single(output.Effects);
    }
}
