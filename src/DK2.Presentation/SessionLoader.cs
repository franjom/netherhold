// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Data.Save;
using DK2.Simulation;
using DK2.Simulation.Systems;

namespace DK2.Presentation;

/// <summary>Reads a saved session and rebuilds its simulation before the running one is released: the level's records
/// come from the adapter's level loader (<see cref="CampaignLevelData.Load"/> over the install), the trigger tree is
/// fresh (<see cref="CampaignSimulationFactory.Triggers"/>) and the world is loaded as DK2 loads a saved game
/// (<see cref="WorldSnapshot.LoadGame"/>, ADR-0241): the snapshot is restored, every room chain comes back row-major, the rooms
/// are listed by their first tile and their furniture is made anew, so a loaded game's state hash differs from the saved run's. The saved progress
/// (<see cref="Restore"/>) is written to the profile file and not adopted: the next session reads it.</summary>
public sealed class SessionLoader
{
    private readonly CampaignProfileStore _profiles;
    private readonly Action _loadProfile;
    private readonly Func<string, CampaignLevelData> _loadLevel;
    public bool TerrainImportsSupported { get; init; }

    /// <summary>Reads a save's computer keepers against its level and restored world; what it throws refuses the save.</summary>
    public Action<CampaignLevelData, WorldState, byte[]>? CheckKeepers { get; init; }

    /// <param name="loadProfile">Loads the profile store, used when it has no file yet.</param>
    /// <param name="loadLevel">A level's records by name; an <see cref="InvalidOperationException"/> (a missing record) refuses the save.</param>
    public SessionLoader(CampaignProfileStore profiles, Action loadProfile, Func<string, CampaignLevelData> loadLevel)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _loadProfile = loadProfile ?? throw new ArgumentNullException(nameof(loadProfile));
        _loadLevel = loadLevel ?? throw new ArgumentNullException(nameof(loadLevel));
    }

    /// <summary>The quick load key: <see cref="Load"/>, then message 69 to <paramref name="viewer"/> in the restored world
    /// (<c>0x0050FCF7</c>), which the load page does not post.</summary>
    public GameSessionRequest QuickLoad(string path, PlayerId viewer)
    {
        GameSessionRequest request = Load(path);
        WorldState world = request.Resume!.Simulation.World;
        world.Messages.Post(world, viewer.Value, PlayerMessageKind.QuickSaveLoaded, 0, 0);
        return request;
    }

    /// <summary>The campaign request that resumes the save at <paramref name="path"/>, carrying the restored simulation
    /// (<see cref="GameSessionRequest.Resume"/>). An adapter joins its tick worker first. Throws
    /// <see cref="SaveIncompatibleException"/> for a save of another mode or return page, or of a level the install lacks, and
    /// <see cref="IOException"/> when the profile store has no file to write the saved profile to; nothing is written then.</summary>
    public GameSessionRequest Load(string path)
    {
        SavedSession session = SavedSessionFile.Load(path);
        var mode = (GameSessionMode)session.Header.GameMode;
        bool supportedMode = mode is GameSessionMode.Campaign or GameSessionMode.MyPetDungeon
            || mode == GameSessionMode.ImportedTerrain && TerrainImportsSupported;
        if (!supportedMode || !Enum.IsDefined(typeof(FrontEndPage), session.Header.ReturnPageId))
        {
            throw new SaveIncompatibleException(SaveIncompatibleReason.Corrupt, "This saved session has an unsupported game mode or return page.");
        }

        string name = session.Header.LevelName;
        CampaignLevelData level;
        try { level = _loadLevel(name); }
        catch (InvalidOperationException)
        {
            throw new SaveIncompatibleException(SaveIncompatibleReason.Corrupt, "The saved level is not available in this installation.");
        }
        TriggerTree? tree = mode is GameSessionMode.Campaign or GameSessionMode.MyPetDungeon
            ? CampaignSimulationFactory.Triggers(level.Level, level.Players, level.Things, level.Triggers) : null;
        GameSimulation simulation = WorldSnapshot.LoadGame(session.Snapshot, level.Database, SimulationSystems.Default(), tree);
        if (session.Keepers is { } keepers && CheckKeepers is { } check)
        {
            try { check(level, simulation.World, keepers); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException)
            {
                throw new SaveIncompatibleException(SaveIncompatibleReason.Corrupt,
                    "The saved computer keepers do not fit this level.", innerException: ex);
            }
        }

        if (_profiles.Path == null)
        {
            _loadProfile();
        }
        // A store left with no file (an adapter's fallback for an unreadable profile) cannot take the saved profile.
        if (_profiles.Path == null)
        {
            throw new IOException("The campaign profile could not be read, so a save cannot be loaded.");
        }

        CampaignProfileFile.Save(_profiles.Path, Restore(_profiles.Profile!, session.Profile, mode == GameSessionMode.Campaign));
        return GameSessionRequest.Resumed(new SessionResume(session, simulation));
    }

    /// <summary>The player's present profile with what DK2 takes from a save (<c>0x0055B980</c>): the level numbers and score blocks 1
    /// to 7, and in the campaign the first 25 map statuses and the secret and special levels. The attempts, evil ratings, ranks,
    /// My Pet Dungeon progress and the transfer creature stay.</summary>
    private static CampaignProfile Restore(CampaignProfile present, CampaignProfile saved, bool campaign)
    {
        const int block = 17, statuses = 25;
        CampaignProfile restored = present with
        {
            LevelNumber = saved.LevelNumber,
            PetDungeonLevelNumber = saved.PetDungeonLevelNumber,
            PlayerStatistics = [.. present.PlayerStatistics.Take(block), .. saved.PlayerStatistics.Skip(block)],
            // 0x00561E00 marks each block it writes.
            PlayerStatisticsValid = [present.PlayerStatisticsValid[0], 1, 1, 1, 1, 1, 1, 1],
        };
        return !campaign ? restored : restored with
        {
            PlayerLevelStatus = [.. saved.PlayerLevelStatus.Take(statuses), .. present.PlayerLevelStatus.Skip(statuses)],
            SecretLevels = saved.SecretLevels,
            SecretLevelsCompleted = saved.SecretLevelsCompleted,
            SpecialLevelsCompleted = saved.SpecialLevelsCompleted,
            SecretLevelNumber = saved.SecretLevelNumber,
        };
    }
}
