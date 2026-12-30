// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Data.Save;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary><see cref="SessionSaver"/>, <see cref="SessionLoader"/> and <see cref="SessionContext"/>, moved out of Unity's
/// DungeonRunner (Saves, LevelEnd) for both adapters.</summary>
public sealed class SessionSaveLoadTests : IDisposable
{
    private static readonly DateTime SavedAt = new DateTime(2026, 11, 16, 9, 30, 0, DateTimeKind.Utc);
    private readonly string _root = Directory.CreateTempSubdirectory("dk2-session-").FullName;
    private int _profileLoads;

    private string ProfilePath
    {
        get
        {
            return Path.Combine(_root, "campaign-profile.dk2p");
        }
    }

    private string SavesDirectory
    {
        get
        {
            return Path.Combine(_root, "Saves");
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static byte[] Bytes(CampaignProfile profile)
    {
        return CampaignProfileFile.Write(profile);
    }

    private static CampaignLevelData Level(string name = "Level5")
    {
        var terrain = new TerrainDef()
        {
            Name = "test", TerrainId = 2, Flags = TerrainFlags.Solid, StartingHealth = 1, MaxHealth = 1, GoldValue = 0,
            ManaGain = 0, MaxManaGain = 0, Damage = 0, MaxHealthTypeTerrainId = 2, DestroyedTypeTerrainId = 2,
            Depth = new Fp32(0), NameStringId = 0, TooltipStringId = 0,
        };
        var database = new GameDatabase([terrain], [], [], new GlobalVariables());
        var map = new LevelMap(4, 4, [.. Enumerable.Repeat(new MapTile(2, PlayerIds.Unowned, 0, 0), 16)]);
        var level = new LevelDef([])
        {
            Name = name, Description = "", Author = "", Email = "", Information = "", Unknown_1184 = default, Messages = [],
            SoundCategory = "", PreviousRewards = default, NextRewards = default, IntroductionOverrideObjects = default,
            IntroductionOverrideTextIds = [], TerrainPath = "", Unknown_6403 = default, Paths = [], UnknownPathTail = [],
        };
        return new CampaignLevelData(name, database, map, level, [], [], []);
    }

    private CampaignProfileStore Store()
    {
        return new CampaignProfileStore(import: null, () => new DateTime(2026, 11, 16));
    }

    private Action LoadInto(CampaignProfileStore store)
    {
        return () =>
    {
        _profileLoads++;
        store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.CampaignResults);
    };
    }

    private SessionSaver Saver(CampaignProfileStore store)
    {
        return new SessionSaver(store, LoadInto(store), () => SavedAt);
    }

    private SessionLoader Loader(CampaignProfileStore store, CampaignLevelData level, bool terrainImportsSupported = false)
    {
        return new SessionLoader(store, LoadInto(store), _ => level) { TerrainImportsSupported = terrainImportsSupported };
    }

    private SaveSlotsView Saves(string name)
    {
        var saves = new SaveSlotsView(SavesDirectory);
        saves.SetName(name);
        return saves;
    }

    [Fact]
    public void MpdSavesRestoreTheirSimulationAndKeepTheModeAcrossResumeAndRestart()
    {
        CampaignLevelData level = Level("mpd1");
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false, GameSessionMode.MyPetDungeon);
        // 0x0053A010 sets game mode 4 for My Pet Dungeon; its finale, Heart and time-limit rules read the world's mode.
        Assert.Equal(GameMode.MyPetDungeon, simulation.World.GameMode);
        var context = new SessionContext(level.Name, GameSessionMode.MyPetDungeon, FrontEndPage.PetDungeonResults);
        var camera = new SavedCamera(43008, 51200, 4095, 40960, 259, 5);
        string path = Saver(Store()).Save(simulation, default, context, Saves("pet dungeon"), keepers: null, camera);

        GameSessionRequest request = Loader(Store(), level).Load(path);

        Assert.Equal(GameSessionMode.MyPetDungeon, request.Mode);
        Assert.Equal(FrontEndPage.PetDungeonResults, request.ReturnPage);
        Assert.Equal(simulation.StateHash(), request.Resume!.Simulation.StateHash());
        Assert.Equal(camera, request.Resume.Session.Camera);
        Assert.Equal(GameMode.MyPetDungeon, request.Resume.Simulation.World.GameMode);
        Assert.Equal(GameSessionMode.MyPetDungeon, GameSessionRequest.Restart(request).Mode);
        Assert.Equal(GameMode.Campaign, level.CreateSimulation(7, fogOfWarEnabled: false).World.GameMode);
    }

    [Fact]
    public void TheHeaderIsTheContextsWithTheInjectedClockAndTheTypedName()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfileStore store = Store();
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        SaveSlotsView saves = Saves("my keep");

        string path = Saver(store).Save(simulation, simulation.World.Carry, context, saves);

        Assert.Equal(SavedSessionFile.PathForName(SavesDirectory, "my keep"), path);
        SavedSession saved = SavedSessionFile.Load(path);
        Assert.Equal(new SavedSessionHeader("Level5", (byte)GameSessionMode.Campaign, (ushort)FrontEndPage.CampaignResults,
            SavedAt, "my keep"), saved.Header);
        Assert.Equal(WorldSnapshot.ToBytes(simulation), saved.Snapshot);
        Assert.Equal(Bytes(store.Profile!), Bytes(saved.Profile));
        Assert.Single(saves.Entries);
    }

    [Fact]
    public void AQuickSaveOverwritesTheModesOneFileLoadsAgainAndIsNotListed()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        SessionSaver saver = Saver(Store());
        string first = saver.QuickSave(simulation, default, context, SavesDirectory);
        simulation = level.CreateSimulation(8, fogOfWarEnabled: false);

        string path = saver.QuickSave(simulation, default, context, SavesDirectory);

        Assert.Equal(first, path);
        Assert.Equal(SavedSessionFile.QuickPath(SavesDirectory, (byte)GameSessionMode.Campaign), path);
        Assert.NotEqual(path, SavedSessionFile.QuickPath(SavesDirectory, (byte)GameSessionMode.MyPetDungeon));
        Assert.Empty(SavedSessionFile.List(SavesDirectory));
        Assert.Equal(simulation.StateHash(), Loader(Store(), level).Load(path).Resume!.Simulation.StateHash());
    }

    /// <summary>Message 69 (0x0050FCF7): once, to the player, fifty seconds with a tab and the Mentor's line 57. The load page posts
    /// none, and a refused file throws before any world exists.</summary>
    [Fact]
    public void AQuickLoadPostsItsMessageOnceAndTheLoadPagePostsNone()
    {
        CampaignLevelData level = Level();
        foreach (VariableTypeId id in Enum.GetValues<VariableTypeId>())
        {
            level.Database.Variables.Misc[id] = new MiscVariable(id, 0, 0, 0);
        }

        level.Players.Add(new PlayerDef()
        {
            PlayerId = PlayerIds.FirstKeeper, Name = "test", StartingGold = 0, HasAiFlag = false, TriggerId = 0, CameraX = 1, CameraY = 1, Ai = null!,
        });
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        string path = Saver(Store()).QuickSave(simulation, default, context, SavesDirectory);
        SessionLoader loader = Loader(Store(), level);
        var viewer = new PlayerId(PlayerIds.FirstKeeper);

        PlayerMessage message = Assert.Single(loader.QuickLoad(path, viewer).Resume!.Simulation.World.Messages.Entries);

        Assert.Equal((viewer, PlayerMessageKind.QuickSaveLoaded, 0, 0), (message.PlayerId, message.Kind, message.Data1, message.Data2));
        Assert.Equal((uint)SimulationTiming.TicksFromSeconds(50), message.Timeout);
        Assert.True(message.NeedsTab);
        Assert.Equal(-10056, MessageTabsView.StringReference(message));
        Assert.Empty(loader.Load(path).Resume!.Simulation.World.Messages.Entries);
        Assert.Empty(simulation.World.Messages.Entries);

        File.WriteAllBytes(path, [1, 2, 3, 4]);
        Assert.Throws<SaveIncompatibleException>(() => loader.QuickLoad(path, viewer));
    }

    [Fact]
    public void TheProfileIsLoadedOnlyWhenTheStoreHasNone()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfileStore store = Store();
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.None);
        SessionSaver saver = Saver(store);

        saver.Save(simulation, default, context, Saves("one"));
        saver.Save(simulation, default, context, Saves("two"));

        Assert.Equal(1, _profileLoads);
    }

    [Fact]
    public void ThePlayedSlotsCarryIsWrittenToTheProfileBeforeTheSave()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfileStore store = Store();
        store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        store.Profile = store.Profile! with { LevelNumber = 5 };
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        context.PlaySlotOf(store.Profile);
        var carry = new CampaignCarry { HiddenLandFound = 1, TransferStored = true, TransferCreatureTypeId = 9, TransferCreatureLevel = 4 };

        string path = Saver(store).Save(simulation, carry, context, Saves("carried"));

        CampaignProfile saved = SavedSessionFile.Load(path).Profile;
        Assert.Equal((byte)9, saved.TransferCreatureId);
        Assert.Equal((byte)4, saved.TransferCreatureLevel);
        Assert.Equal(1u, saved.SecretLevels[0]);
        Assert.Equal(carry, context.CarryApplied);
        Assert.Equal(Bytes(saved), File.ReadAllBytes(ProfilePath));
    }

    [Fact]
    public void WithNoPlayedSlotTheCarryIsNotApplied()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfileStore store = Store();
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.None);
        var carry = new CampaignCarry { TransferStored = true, TransferCreatureTypeId = 9, TransferCreatureLevel = 4 };

        string path = Saver(store).Save(simulation, carry, context, Saves("plain"));

        Assert.Equal((byte)0, SavedSessionFile.Load(path).Profile.TransferCreatureId);
        Assert.Equal(default, context.CarryApplied);
    }

    [Fact]
    public void TheCarryIsAppliedOnceAndOnlyItsNewHiddenLandsCount()
    {
        CampaignProfileStore store = Store();
        store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        store.Profile = store.Profile! with { LevelNumber = 8 };
        var context = new SessionContext("Level8", GameSessionMode.Campaign, FrontEndPage.CampaignResults)
        {
            CarryApplied = new CampaignCarry { HiddenLandFound = 1 },
        };

        context.ApplyCarry(store, new CampaignCarry { HiddenLandFound = 1 });
        Assert.Equal(0u, store.Profile.SecretLevels[1]);
        Assert.NotEqual(Bytes(store.Profile), File.ReadAllBytes(ProfilePath));

        context.ApplyCarry(store, new CampaignCarry { HiddenLandFound = 2 });
        Assert.Equal(1u, store.Profile.SecretLevels[1]);
        Assert.Equal(2, context.CarryApplied.HiddenLandFound);
        Assert.Equal(Bytes(store.Profile), File.ReadAllBytes(ProfilePath));
    }

    /// <summary>After a load the restored carry counts as written, so a creature used since the save does not come back with the
    /// next hidden land.</summary>
    [Fact]
    public void ANewHiddenLandDoesNotStoreAnAppliedCreatureAgain()
    {
        CampaignProfileStore store = Store();
        store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        store.Profile = store.Profile! with { LevelNumber = 8 };
        var carry = new CampaignCarry { TransferStored = true, TransferCreatureTypeId = 9, TransferCreatureLevel = 4 };
        var context = new SessionContext("Level8", GameSessionMode.Campaign, FrontEndPage.CampaignResults) { CarryApplied = carry };

        context.ApplyCarry(store, carry with { HiddenLandFound = 1 });
        Assert.Equal((byte)0, store.Profile.TransferCreatureId);

        context.ApplyCarry(store, carry with { HiddenLandFound = 1, TransferCreatureTypeId = 11 });
        Assert.Equal((byte)11, store.Profile.TransferCreatureId);
    }

    [Theory]
    [InlineData("Level5", 5, 5)]
    [InlineData("level5", 5, 5)]
    [InlineData("Level6", 5, 0)]
    public void ThePlayedSlotIsTheProfilesOnlyWhenItNamesThisLevel(string levelName, byte profileLevel, byte slot)
    {
        var context = new SessionContext(levelName, GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        context.PlaySlotOf(new CampaignProfile { LevelNumber = profileLevel });
        Assert.Equal(slot, context.PlayedSlot.Value);
    }

    [Theory]
    [InlineData(GameSessionMode.Campaign, FrontEndPage.CampaignResults, true)]
    [InlineData(GameSessionMode.Campaign, FrontEndPage.None, false)]
    [InlineData(GameSessionMode.FrontEnd, FrontEndPage.CampaignResults, false)]
    public void OnlyACampaignLevelReturningToTheResultsIsLaunchedFromTheFrontEnd(GameSessionMode mode, FrontEndPage page, bool launched)
    {
        Assert.Equal(launched, new SessionContext("Level1", mode, page).LaunchedFromFrontEnd);
    }

    /// <summary>A level with no rooms has no chain to re-chain, so a load of it hashes as the saved world does.</summary>
    [Fact]
    public void ALoadRestoresTheSavedWorldAndResumesItsLevelAndReturnPage()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfileStore store = Store();
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        string path = Saver(store).Save(simulation, default, context, Saves("checkpoint"));

        GameSessionRequest request = Loader(Store(), level).Load(path);

        Assert.Equal(GameSessionMode.Campaign, request.Mode);
        Assert.Equal("Level5", request.LevelName);
        Assert.Equal(FrontEndPage.CampaignResults, request.ReturnPage);
        Assert.NotNull(request.Resume);
        Assert.Equal("checkpoint", request.Resume!.Session.Header.DisplayName);
        Assert.Equal(simulation.StateHash(), request.Resume.Simulation.StateHash());
        Assert.Equal(simulation.World.CurrentTick, request.Resume.Simulation.World.CurrentTick);
    }

    [Fact]
    public void ACheckpointOfImportedTerrainKeepsItsOwnerAndItsRestartGrid()
    {
        CampaignLevelData level = Level();
        var terrain = new LevelMap(level.Map.Width, level.Map.Height,
            [.. level.Map.Tiles.Select(tile => tile with { PlayerId = PlayerIds.Neutral })]);
        GameSimulation simulation = GameSessionStarter.FromDk2Save(level.Database, terrain, 7, fogOfWarEnabled: false);
        simulation.World.LocalPlayerId = PlayerIds.Neutral;
        var context = new SessionContext(level.Name, GameSessionMode.ImportedTerrain, FrontEndPage.None);
        string path = Saver(Store()).Save(simulation, default, context, Saves("terrain"));

        Assert.Throws<SaveIncompatibleException>(() => Loader(Store(), level).Load(path));
        GameSessionRequest request = Loader(Store(), level, terrainImportsSupported: true).Load(path);

        Assert.Equal(GameSessionMode.ImportedTerrain, request.Mode);
        Assert.Equal(PlayerIds.Neutral, request.Resume!.Simulation.World.LocalPlayerId);
        Assert.Equal(simulation.StateHash(), request.Resume.Simulation.StateHash());
        Assert.Equal(terrain.Tiles, GameSessionRequest.Restart(request).ImportedTerrain!.Tiles);
    }

    [Fact]
    public void ALoadWritesTheRestoredProfileToTheProfileFileWithoutAdoptingIt()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfile saved = CampaignProgression.EnsureOpenMap(new CampaignProfile { LevelNumber = 11, PlayerStatisticsValid = [0, 1, 1, 1, 1, 1, 1, 1] });
        string path = SavedSessionFile.PathForName(_root, "theirs");
        SavedSessionFile.Save(path, new SavedSession(new SavedSessionHeader("Level5", (byte)GameSessionMode.Campaign, 0, SavedAt, "theirs"),
            WorldSnapshot.ToBytes(simulation), saved));
        CampaignProfileStore store = Store();
        CampaignProfile live = store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.None);
        _profileLoads = 0;

        Loader(store, level).Load(path);

        Assert.Equal(Bytes(saved), File.ReadAllBytes(ProfilePath));
        Assert.Same(live, store.Profile);
        Assert.Equal(0, _profileLoads);
    }

    /// <summary>Q2424: what a load puts back and what stays the player's own (<c>0x0055B980</c>). Outside the campaign only the
    /// level numbers and the score blocks go back.</summary>
    [Theory]
    [InlineData(GameSessionMode.Campaign, true)]
    [InlineData(GameSessionMode.MyPetDungeon, false)]
    public void ALoadRestoresOnlyTheProgressDk2Restores(GameSessionMode mode, bool campaign)
    {
        CampaignLevelData level = Level(campaign ? "Level5" : "mpd1");
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false, mode);
        CampaignProfile old = Filled(1), present = Filled(100);
        string path = SavedSessionFile.PathForName(_root, "older");
        SavedSessionFile.Save(path, new SavedSession(new SavedSessionHeader(level.Name, (byte)mode, 0, SavedAt, "older"),
            WorldSnapshot.ToBytes(simulation), old));
        CampaignProfileStore store = Store();
        store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.None);
        store.Profile = present;

        Loader(store, level).Load(path);

        CampaignProfile after = CampaignProfileFile.Read(File.ReadAllBytes(ProfilePath));
        CampaignProfile progress = campaign ? old : present;
        Assert.Equal((old.LevelNumber, old.PetDungeonLevelNumber, progress.SecretLevelNumber),
            (after.LevelNumber, after.PetDungeonLevelNumber, after.SecretLevelNumber));
        Assert.Equal(progress.PlayerLevelStatus.Take(25).Concat(present.PlayerLevelStatus.Skip(25)), after.PlayerLevelStatus);
        Assert.Equal(progress.SecretLevels, after.SecretLevels);
        Assert.Equal(progress.SecretLevelsCompleted, after.SecretLevelsCompleted);
        Assert.Equal(progress.SpecialLevelsCompleted, after.SpecialLevelsCompleted);
        Assert.Equal(present.PlayerStatistics.Take(17).Concat(old.PlayerStatistics.Skip(17)), after.PlayerStatistics);
        Assert.Equal([present.PlayerStatisticsValid[0], 1, 1, 1, 1, 1, 1, 1], after.PlayerStatisticsValid);

        Assert.Equal((present.TransferCreatureId, present.TransferCreatureLevel, present.IsUserPetDungeon, present.LastPetDungeonEvilRating),
            (after.TransferCreatureId, after.TransferCreatureLevel, after.IsUserPetDungeon, after.LastPetDungeonEvilRating));
        Assert.Equal(present.TotalEvilRating, after.TotalEvilRating);
        Assert.Equal(present.LevelAttempts, after.LevelAttempts);
        Assert.Equal(present.PetDungeonLevelsCompleted, after.PetDungeonLevelsCompleted);
        Assert.Equal(present.PlayerValues, after.PlayerValues);
        Assert.Same(present, store.Profile);
    }

    /// <summary>A profile whose every value differs from another <paramref name="seed"/>'s.</summary>
    private static CampaignProfile Filled(uint seed)
    {
        uint[] Values(int count)
        {
            return [.. Enumerable.Range(0, count).Select(i => seed + (uint)i)];
        }

        return new CampaignProfile
        {
            LevelNumber = (byte)seed, PetDungeonLevelNumber = (byte)(seed + 1), TransferCreatureId = (byte)(seed + 2),
            TransferCreatureLevel = (byte)(seed + 3), SecretLevelNumber = seed, IsUserPetDungeon = seed == 1,
            LastPetDungeonEvilRating = seed, TotalEvilRating = Values(40), LevelAttempts = Values(40),
            PlayerLevelStatus = [.. Enumerable.Repeat(seed == 1 ? CampaignLevelStatus.Open : CampaignLevelStatus.Won, 40)],
            SecretLevels = Values(16), SecretLevelsCompleted = Values(16), SpecialLevelsCompleted = Values(16),
            PetDungeonLevelsCompleted = Values(7), PlayerStatistics = Values(8 * 17), PlayerStatisticsValid = Values(8), PlayerValues = Values(8),
        };
    }

    [Fact]
    public void ALoadWithNoProfileFileLoadsTheStoreFirst()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        string path = Saver(Store()).Save(simulation, default,
            new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.None), Saves("first"));
        File.Delete(ProfilePath);
        CampaignProfileStore store = Store();
        _profileLoads = 0;

        Loader(store, level).Load(path);

        Assert.Equal(1, _profileLoads);
        Assert.Equal(ProfilePath, store.Path);
        Assert.True(File.Exists(ProfilePath));
    }

    /// <summary>The loader also refuses a game mode other than a campaign's, which <see cref="SavedSessionFile"/> already
    /// refuses to write or read, so only the return page is reachable here.</summary>
    [Fact]
    public void ASaveWithAnUnknownReturnPageIsRefusedAndWritesNothing()
    {
        const byte mode = (byte)GameSessionMode.Campaign;
        const ushort page = 0x7777;
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        string path = SavedSessionFile.PathForName(_root, "odd");
        SavedSessionFile.Save(path, new SavedSession(new SavedSessionHeader("Level5", mode, page, SavedAt, "odd"),
            WorldSnapshot.ToBytes(simulation), new CampaignProfile()));

        Assert.Throws<SaveIncompatibleException>(() => Loader(Store(), level).Load(path));
        Assert.False(File.Exists(ProfilePath));
    }

    [Fact]
    public void ASaveOfALevelTheInstallLacksIsRefusedAndWritesNothing()
    {
        GameSimulation simulation = Level().CreateSimulation(7, fogOfWarEnabled: false);
        string path = Saver(Store()).Save(simulation, default,
            new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.None), Saves("missing"));
        File.Delete(ProfilePath);
        var loader = new SessionLoader(Store(), LoadInto(Store()), _ => throw new InvalidOperationException("no map"));

        SaveIncompatibleException refusal = Assert.Throws<SaveIncompatibleException>(() => loader.Load(path));
        Assert.Equal(SaveIncompatibleReason.Corrupt, refusal.Reason);
        Assert.False(File.Exists(ProfilePath));
    }

    /// <summary>The keepers' part goes through both saves and is read before the profile file is written.</summary>
    [Fact]
    public void ComputerKeepersThatDoNotFitAreRefusedAndNothingIsWritten()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.None);
        string[] paths = [Saver(Store()).Save(simulation, default, context, Saves("keepers"), [1, 2]),
            Saver(Store()).QuickSave(simulation, default, context, SavesDirectory, [1, 2])];
        File.Delete(ProfilePath);
        foreach (string path in paths)
        {
            byte[]? seen = null;
            var loader = new SessionLoader(Store(), LoadInto(Store()), _ => level)
            {
                CheckKeepers = (_, _, keepers) =>
                {
                    seen = keepers;
                    throw new InvalidDataException("odd");
                },
            };

            SaveIncompatibleException refusal = Assert.Throws<SaveIncompatibleException>(() => loader.Load(path));

            Assert.Equal(new byte[] { 1, 2 }, seen);
            Assert.Equal(SaveIncompatibleReason.Corrupt, refusal.Reason);
            Assert.False(File.Exists(ProfilePath));
        }
    }

    /// <summary>An adapter whose profile could not be read keeps an adopted one with no file (Godot's fallback): a load
    /// is refused before anything is written, rather than writing a profile to no path.</summary>
    [Fact]
    public void ALoadOverAProfileWithNoFileIsRefusedAndWritesNothing()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        string path = Saver(Store()).Save(simulation, default,
            new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.None), Saves("unreadable"));
        File.Delete(ProfilePath);
        CampaignProfileStore store = Store();
        var loader = new SessionLoader(store, () => store.Adopt(new CampaignProfile()), _ => level);

        IOException refusal = Assert.Throws<IOException>(() => loader.Load(path));

        Assert.Equal("The campaign profile could not be read, so a save cannot be loaded.", refusal.Message);
        Assert.Null(store.Path);
        Assert.False(File.Exists(ProfilePath));
    }

    /// <summary>The same fallback on a save: the carry still goes into the in-memory profile and the save, and no
    /// profile file is written.</summary>
    [Fact]
    public void ASaveWithACarryOverAProfileWithNoFileKeepsItInMemory()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        CampaignProfileStore store = Store();
        store.Adopt(new CampaignProfile { LevelNumber = 5 });
        var context = new SessionContext("Level5", GameSessionMode.Campaign, FrontEndPage.CampaignResults);
        context.PlaySlotOf(store.Profile!);
        var carry = new CampaignCarry { TransferStored = true, TransferCreatureTypeId = 9, TransferCreatureLevel = 4 };

        string path = Saver(store).Save(simulation, carry, context, Saves("memory"));

        Assert.Equal((byte)9, store.Profile!.TransferCreatureId);
        Assert.Equal((byte)9, SavedSessionFile.Load(path).Profile.TransferCreatureId);
        Assert.Equal(carry, context.CarryApplied);
        Assert.Null(store.Path);
        Assert.False(File.Exists(ProfilePath));
    }

    /// <summary>A save whose snapshot cannot be read is refused by <see cref="WorldSnapshot.LoadGame"/>, before the
    /// saved profile would replace the player's.</summary>
    [Fact]
    public void ASaveWithACorruptSnapshotIsRefusedAndLeavesTheProfileAlone()
    {
        CampaignLevelData level = Level();
        CampaignProfileStore store = Store();
        store.Load(ProfilePath, GameSessionMode.Campaign, FrontEndPage.None);
        byte[] before = File.ReadAllBytes(ProfilePath);
        string path = SavedSessionFile.PathForName(_root, "garbage");
        SavedSessionFile.Save(path, new SavedSession(new SavedSessionHeader("Level5", (byte)GameSessionMode.Campaign, 0, SavedAt, "garbage"),
            [0x47, 0x41, 0x52, 0x42, 0x41, 0x47, 0x45, 0x21, 1, 2, 3, 4, 5, 6, 7, 8], new CampaignProfile { LevelNumber = 20 }));

        Assert.ThrowsAny<IOException>(() => Loader(store, level).Load(path));

        Assert.Equal(before, File.ReadAllBytes(ProfilePath));
    }

    [Fact]
    public void ARestartOfAResumedRequestStartsTheLevelAfresh()
    {
        CampaignLevelData level = Level();
        GameSimulation simulation = level.CreateSimulation(7, fogOfWarEnabled: false);
        var header = new SavedSessionHeader("Level5", (byte)GameSessionMode.Campaign, (ushort)FrontEndPage.CampaignResults, SavedAt, "x");
        var resumed = GameSessionRequest.Resumed(new SessionResume(new SavedSession(header, [1], new CampaignProfile()), simulation));

        var restart = GameSessionRequest.Restart(resumed);

        Assert.Null(restart.Resume);
        Assert.Equal(GameSessionRequest.Campaign("Level5"), restart);
    }

    private const int PrisonX1 = 4, PrisonY1 = 4, PrisonX2 = 8, PrisonY2 = 7;
    private const byte ClaimedPath = 8;

    /// <summary>Level1 a few turns in, with a Prison dragged from its top-left to its bottom-right corner (4..8 by 4..7,
    /// on claimed ground set up in the empty rock; the drag of <c>SlabChainTests</c>), so its slab chain is the build
    /// wave's and its door stands in the east interior column.</summary>
    private static GameSimulation LevelWithADraggedPrison(string install, PlayerId keeper)
    {
        GameSimulation simulation = CampaignLevelData.Load(install, "Level1").CreateSimulation(1, fogOfWarEnabled: true);
        simulation.World.LocalPlayerId = keeper;
        for (int i = 0; i < CampaignLevelData.TicksBeforeFirstFrame + 10; i++)
        {
            simulation.Tick(InputFrame.Empty);
        }

        WorldState world = simulation.World;
        for (int y = PrisonY1; y <= PrisonY2; y++)
        {
            for (int x = PrisonX1; x <= PrisonX2; x++)
            {
                ref TileState tile = ref world.Tile(x, y);
                tile.TerrainId = ClaimedPath;
                tile.OwnerPlayerId = keeper.Value;
            }
        }

        // Twenty tiles of Prison cost 15000 and the keeper starts with none.
        Assert.Equal(16000, GoldStore.Deposit(world, simulation.Database, keeper, 16000));
        world.Player(keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Room, (int)RoomTypeId.Prison, 2));
        simulation.Tick(new InputFrame([BuildRoomCommand.Rect(keeper, RoomTypeId.Prison, PrisonX1, PrisonY1, PrisonX2, PrisonY2)]));
        simulation.Run((PrisonX2 - PrisonX1) + (PrisonY2 - PrisonY1));
        Assert.NotNull(PrisonAt(simulation));
        return simulation;
    }

    private static RoomInstance? PrisonAt(GameSimulation simulation)
    {
        return RoomIndex.RoomAt(simulation.World, simulation.Database, (6 * simulation.World.Width) + 6) is { } room
        && room.Definition.TypeId == RoomTypeId.Prison ? room : null;
    }

    private static TilePos DoorOf(GameSimulation simulation)
    {
        int door = JailBreakRules.DoorTile(simulation.World, PrisonAt(simulation)!);
        return new TilePos(door % simulation.World.Width, door / simulation.World.Width);
    }

    private static TilePos[] ChainOf(GameSimulation simulation)
    {
        return [.. SlabChain.Order(simulation.World, PrisonAt(simulation)!).Select(i => new TilePos(i % simulation.World.Width, i / simulation.World.Width))];
    }

    private SessionLoader InstallLoader(CampaignProfileStore store, string install)
    {
        return new SessionLoader(store, LoadInto(store), name => CampaignLevelData.Load(install, name));
    }

    /// <summary>The owner's DK2 observation (ADR-0241, room-slab-chain.md section 6): a Prison dragged with its door in
    /// the east column, saved and reloaded, has its door in the west column. The load is <see cref="WorldSnapshot.LoadGame"/>,
    /// which re-chains every room row-major; the exact checkpoint (<see cref="WorldSnapshot.FromBytes"/>) would keep the door.</summary>
    [InstallFact]
    public void ALoadReChainsEveryRoomRowMajorSoADraggedPrisonsDoorMovesWest()
    {
        string install = Dk2InstallGate.Path;
        GameSimulation saved = LevelWithADraggedPrison(install, PlayerIds.FirstKeeper);
        Assert.Equal(new TilePos(7, 4), DoorOf(saved));
        Assert.Equal(new TilePos(8, 7), ChainOf(saved)[0]);
        CampaignProfileStore store = Store();
        string path = Saver(store).Save(saved, saved.World.Carry,
            new SessionContext("Level1", GameSessionMode.Campaign, FrontEndPage.None), Saves("chain"));

        GameSimulation loaded = InstallLoader(store, install).Load(path).Resume!.Simulation;

        Assert.Equal(new TilePos(5, 4), DoorOf(loaded));
        TilePos[] chain = ChainOf(loaded);
        Assert.Equal(new TilePos(4, 4), chain[0]);
        Assert.Equal(chain.OrderBy(t => t.Y).ThenBy(t => t.X), chain);
        Assert.All(PrisonAt(loaded)!.TileIndices, tile => Assert.Equal(0, loaded.World.TileAtIndex(tile).SlabOrder));
        Assert.All(PrisonAt(saved)!.TileIndices, tile => Assert.NotEqual(0, saved.World.TileAtIndex(tile).SlabOrder));
        // The slab order is hashed, so the loaded game's hash at the load tick is not the saved run's.
        Assert.NotEqual(saved.StateHash(), loaded.StateHash());
        Assert.Equal(saved.World.CurrentTick, loaded.World.CurrentTick);
    }

    /// <summary>ADR-0241's determinism: a loaded game is <see cref="WorldSnapshot.LoadGame"/> of the saved bytes and
    /// differs from the run that was never saved where a room re-chains (the Prison here), so what holds from the load
    /// point is that two loads of one save hash alike for every turn after it. <see cref="WorldSnapshot.FromBytes"/>
    /// stays the exact checkpoint for replays and the tick worker's copy.</summary>
    [InstallFact]
    public void ALoadedLevelEqualsLoadGameOfTheSavedBytesAndTwoLoadsOfTheSameSaveContinueWithIdenticalHashes()
    {
        string install = Dk2InstallGate.Path;
        PlayerId keeper = PlayerIds.FirstKeeper;
        GameSimulation unsaved = LevelWithADraggedPrison(install, keeper);
        for (int i = 0; i < 300; i++)
        {
            unsaved.Tick(InputFrame.Empty);
        }

        ulong savedHash = unsaved.StateHash();
        CampaignProfileStore store = Store();
        string path = Saver(store).Save(unsaved, unsaved.World.Carry,
            new SessionContext("Level1", GameSessionMode.Campaign, FrontEndPage.None), Saves("determinism"));
        Assert.Equal(savedHash, unsaved.StateHash());
        var records = CampaignLevelData.Load(install, "Level1");
        GameSimulation expected = WorldSnapshot.LoadGame(WorldSnapshot.ToBytes(unsaved), records.Database, SimulationSystems.Default(),
            CampaignSimulationFactory.Triggers(records.Level, records.Players, records.Things, records.Triggers));

        GameSimulation first = InstallLoader(store, install).Load(path).Resume!.Simulation;
        GameSimulation second = InstallLoader(store, install).Load(path).Resume!.Simulation;
        foreach (GameSimulation sim in new[] { expected, first, second })
        {
            sim.World.LocalPlayerId = keeper;
        }

        Assert.Equal(unsaved.World.CurrentTick, first.World.CurrentTick);
        Assert.Equal(expected.StateHash(), first.StateHash());
        Assert.Equal(expected.StateHash(), second.StateHash());
        Assert.NotEqual(savedHash, first.StateHash());
        for (int i = 0; i < 300; i++)
        {
            expected.Tick(InputFrame.Empty);
            first.Tick(InputFrame.Empty);
            second.Tick(InputFrame.Empty);
            Assert.Equal(expected.StateHash(), first.StateHash());
            Assert.Equal(first.StateHash(), second.StateHash());
        }
    }
}
