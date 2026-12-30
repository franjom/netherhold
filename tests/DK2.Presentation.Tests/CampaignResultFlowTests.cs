// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Campaign;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary><see cref="CampaignResultFlow"/>, moved out of Unity's DungeonRunner (LevelEnd, Finale) for both adapters:
/// the per-frame order (carry, statistics once in verdict order, the HUD's result state, the result once, the camera path
/// gate, the win keys, Space) and the commands it posts.</summary>
public sealed class CampaignResultFlowTests : IDisposable
{
    [Theory]
    [InlineData(true, false, 1u)]
    [InlineData(false, false, 0u)]
    [InlineData(true, true, 0u)]
    public void MpdResultUpdatesOnlyItsUnlockAndLeavesThroughItsNativeResultsPage(bool won, bool custom, uint next)
    {
        var profile = new CampaignProfile
        {
            LevelNumber = 8, TransferCreatureId = 200, TransferCreatureLevel = 4, IsUserPetDungeon = custom,
        };
        var store = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        profile = store.Adopt(profile);
        var request = GameSessionRequest.PetDungeon(new PetDungeonLevelId(1));
        var context = SessionContext.Starting(null, request, null, false);
        var flow = new CampaignResultFlow(context, store, () => _profileLoads++, new ClassicHudControls());
        GameSimulation simulation = Simulation();
        flow.Prepare(simulation, Viewer, false);
        Assert.Equal(1, _profileLoads);
        Assert.Equal(CampaignSlot.None, context.PlayedSlot);
        Assert.Equal(profile.TransferCreatureId, store.Profile!.TransferCreatureId);
        End(simulation, Keeper, won ? PlayerStatus.Won : PlayerStatus.Lost);
        Assert.True(flow.Update(simulation.World, simulation.Database,
            new CampaignResultFrame(Viewer, false, 0, null, true, false), _pending));
        Assert.Equal(next, store.Profile.PetDungeonLevelsCompleted[1]);
        Assert.Equal(profile.LevelNumber, store.Profile.LevelNumber);
        Assert.Equal(profile.TransferCreatureId, store.Profile.TransferCreatureId);
        Assert.Same(profile.PlayerLevelStatus, store.Profile.PlayerLevelStatus);
        CampaignProfile recorded = store.Profile;
        flow.Update(simulation.World, simulation.Database,
            new CampaignResultFrame(Viewer, false, 1, null, false, false), _pending);
        Assert.Same(recorded, store.Profile);
    }

    /// <summary>The win is recorded for the profile's selected level (0x004BE630 writes the played number), and only
    /// when the session is that level: a resumed save of another level, or a number outside 1..7, records nothing.</summary>
    [Theory]
    [InlineData(3, 3, true)]
    [InlineData(5, 3, false)]
    [InlineData(0, 3, false)]
    [InlineData(9, 3, false)]
    public void AnMpdWinIsRecordedOnlyForTheProfilesOwnSelectedLevel(byte selected, byte played, bool recorded)
    {
        var store = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        store.Adopt(new CampaignProfile { PetDungeonLevelNumber = selected });
        var context = SessionContext.Starting(null, GameSessionRequest.PetDungeon(new PetDungeonLevelId(played)), null, false);
        var flow = new CampaignResultFlow(context, store, () => _profileLoads++, new ClassicHudControls());
        GameSimulation simulation = Simulation();
        flow.Prepare(simulation, Viewer, false);
        End(simulation, Keeper, PlayerStatus.Won);

        flow.Update(simulation.World, simulation.Database, new CampaignResultFrame(Viewer, false, 0, null, true, false), _pending);

        Assert.Equal(recorded ? 1u : 0u, store.Profile!.PetDungeonLevelsCompleted[played]);
        Assert.Equal(0u, store.Profile.PetDungeonLevelsCompleted[1]);
    }

    [InstallFact]
    public void FreshOfficialMpdWinReturnsToTheRealStationWithItsFirstCreaturePreview()
    {
        var store = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        store.Adopt(new CampaignProfile());
        var session = new FrontEndSession(_ => [new KcsFrame(0, 0, -3,
            new KcsRotation(1, 0, 0, 0, 1, 0, 0, 0, 1), 1, 20000)]);
        session.Update(TimeSpan.Zero);
        session.Update(TimeSpan.Zero);
        Assert.True(session.TryShowPage(FrontEndPage.PetDungeon));
        var mpd = new FrontEndPetDungeonController(session, store,
            id => new CampaignBriefing(CampaignSlot.None, id.LevelName, "", "", []));
        GameSessionRequest? launch = null;
        mpd.LaunchRequested += request => launch = request;
        Assert.True(mpd.Select(new PetDungeonLevelId(1)));
        Assert.True(mpd.Launch());
        var context = SessionContext.Starting(null, launch!, null, false);
        GameSimulation simulation = Simulation();
        var flow = new CampaignResultFlow(context, store, () => { }, new ClassicHudControls());
        flow.Prepare(simulation, Viewer, false);
        End(simulation, Keeper, PlayerStatus.Won);
        Assert.True(flow.Update(simulation.World, simulation.Database,
            new CampaignResultFrame(Viewer, false, 0, null, true, false), _pending));
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, GameSessionRequest.FrontEnd().LevelName);
        var station = FrontEndStation.Open(level, store.Profile!, false, PlayerIds.FirstKeeper, 1);
        Assert.True(station.ApplyReturn(new FrontEndReturnContext(context.Mode, context.ReturnPage,
            FrontEndReturnEvent.FinishedLevel), store.Profile!));
        FrontEndCreaturePreview preview = Assert.IsType<FrontEndCreaturePreview>(station.Preview);
        Assert.Equal(new CreatureTypeId(14), preview.CreatureTypeId);
        Assert.True(session.TryShowPage(FrontEndPage.PetDungeonResults));
        Assert.True(mpd.AcceptResults());
        Assert.Equal(FrontEndPage.PetDungeon, session.Page);
        Assert.False(session.PathPlaying);
    }

    private const byte Keeper = 3, Rival = 4;
    private static readonly PlayerId Viewer = new PlayerId(Keeper);
    private readonly string _root = Directory.CreateTempSubdirectory("dk2-result-").FullName;
    private readonly List<PlayerCommand> _pending = new List<PlayerCommand>();
    private int _profileLoads;

    private string ProfilePath
    {
        get
        {
            return Path.Combine(_root, "campaign-profile.dk2p");
        }
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static GameSimulation Simulation(GameMode mode = GameMode.Campaign)
    {
        var terrain = new TerrainDef()
        {
            Name = "test", TerrainId = 2, Flags = TerrainFlags.Solid, StartingHealth = 1, MaxHealth = 1, GoldValue = 0,
            ManaGain = 0, MaxManaGain = 0, Damage = 0, MaxHealthTypeTerrainId = 2, DestroyedTypeTerrainId = 2,
            Depth = new Fp32(0), NameStringId = 0, TooltipStringId = 0,
        };
        var variables = new GlobalVariables();
        foreach (VariableTypeId id in Enum.GetValues<VariableTypeId>())
        {
            variables.Misc[id] = new MiscVariable(id, 0, 0, 0);
        }

        variables.Misc[VariableTypeId.AverageTime] = new MiscVariable(VariableTypeId.AverageTime, 30, 0, 0);
        variables.Misc[VariableTypeId.LevelRating] = new MiscVariable(VariableTypeId.LevelRating, 4096, 0, 0);
        var database = new GameDatabase([terrain], [], [], variables);
        var map = new LevelMap(4, 4, [.. Enumerable.Repeat(new MapTile(2, PlayerIds.Unowned, 0, 0), 16)]);
        return new GameSimulation(database, WorldState.FromMap(database, map, [PlayerIds.Good, Keeper, Rival], gameMode: mode), 7);
    }

    private sealed record Rig(CampaignResultFlow Flow, SessionContext Context, CampaignProfileStore Store, ClassicHudControls Hud,
        GameSimulation Simulation);

    /// <summary>A flow over a profile file written first; it plays <paramref name="level"/> from <paramref name="page"/>.</summary>
    private Rig Start(CampaignProfile profile, string level = "Level1", FrontEndPage page = FrontEndPage.CampaignResults,
        bool resumed = false, GameSimulation? simulation = null)
    {
        CampaignProfileFile.Save(ProfilePath, profile);
        var store = new CampaignProfileStore(import: null, () => new DateTime(2026, 11, 16));
        var context = new SessionContext(level, GameSessionMode.Campaign, page);
        var hud = new ClassicHudControls();
        var flow = new CampaignResultFlow(context, store, () =>
        {
            _profileLoads++;
            store.Load(ProfilePath, GameSessionMode.Campaign, page);
        }, hud) { LevelTicksPerSecond = 4 };
        simulation ??= Simulation();
        flow.Prepare(simulation, Viewer, resumed);
        return new Rig(flow, context, store, hud, simulation);
    }

    private bool Frame(Rig rig, bool path = false, bool space = false, bool escape = false, double now = 0)
    {
        return rig.Flow.Update(rig.Simulation.World, rig.Simulation.Database,
            new CampaignResultFrame(Viewer, path, now, SpeechPlaying: null, space, escape), _pending);
    }

    private static void End(GameSimulation simulation, byte player, byte status, long tick = 0)
    {
        Assert.True(simulation.World.EndGame(simulation.Database, new PlayerId(player), status));
        simulation.World.Player(new PlayerId(player)).StatusTick = new GameTick(tick);
    }

    private CampaignProfile Saved()
    {
        return CampaignProfileFile.LoadOrCreate(ProfilePath);
    }

    /// <summary>A player who won and carried on leaves with Space at any later time (0x004052FC-0x00405348), but not
    /// in first person (0x00405309) or while typing in a text field (0x00405316) (Q1902).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpaceLeavesALevelPlayedOnAfterWinning(bool fromFrontEnd)
    {
        Rig rig = Start(new CampaignProfile { LevelNumber = 1 }, page: fromFrontEnd ? FrontEndPage.CampaignResults : FrontEndPage.None);
        Assert.Equal(fromFrontEnd, rig.Context.LaunchedFromFrontEnd);
        Assert.False(Frame(rig, space: true));
        End(rig.Simulation, Keeper, PlayerStatus.Won);
        Assert.False(Frame(rig));
        rig.Simulation.Tick(new InputFrame([new ContinueAfterResultCommand(Viewer)]));
        Assert.Equal(PlayerStatus.Playing, rig.Simulation.World.Player(Viewer).Status);

        Assert.False(Frame(rig));
        Assert.False(rig.Flow.Update(rig.Simulation.World, rig.Simulation.Database,
            new CampaignResultFrame(Viewer, false, 0, null, SpacePressed: true, EscapePressed: false, SpaceTaken: true), _pending));
        Assert.True(Frame(rig, space: true));
        Assert.True(Frame(rig, path: true, space: true));
    }

    /// <summary><c>0x0050C643</c>: a campaign level starts with the local keeper's Chicken spell (11) available when the
    /// profile counts exactly four secret levels won (<c>0x00561680</c>), a restored save included; three or five do not.
    /// Five losing it is a suspected DK2 defect (record 0050B5B0), pinned here as DK2 does it.</summary>
    [Theory]
    [InlineData(4, false, true)]
    [InlineData(4, true, true)]
    [InlineData(3, false, false)]
    [InlineData(5, false, false)]   // a suspected DK2 defect (0x0050C65A tests equality), built as read
    public void FourSecretLevelsWonMakeTheChickenSpellAvailableAtLevelStart(int won, bool resumed, bool granted)
    {
        uint[] completed = new uint[16];
        for (int i = 0; i < won; i++)
        {
            completed[i * 2] = 1;
        }

        Rig rig = Start(new CampaignProfile { LevelNumber = 1, SecretLevelsCompleted = completed }, resumed: resumed);

        int? chicken = rig.Simulation.World.Player(Viewer).Availabilities
            .Where(a => a.Kind == AvailabilityKind.Spell && a.TypeId == KeeperSpellRules.Chicken).Select(a => (int?)a.Value).FirstOrDefault();
        Assert.Equal(granted ? 3 : null, chicken);
        Assert.DoesNotContain(rig.Simulation.World.Player(new PlayerId(Rival)).Availabilities, a => a.Kind == AvailabilityKind.Spell);
    }

    [Fact]
    public void ALevelNotStartedFromTheMapHasNoResultAndNeverLoadsTheProfile()
    {
        Rig rig = Start(new CampaignProfile(), page: FrontEndPage.None);
        End(rig.Simulation, Keeper, PlayerStatus.Won);

        Assert.False(Frame(rig, space: true, escape: true));
        Assert.False(rig.Flow.LaunchedFromFrontEnd);
        Assert.False(rig.Flow.ResultRecorded);
        Assert.False(rig.Hud.InputSuppressed);
        Assert.Empty(_pending);
        Assert.Equal(0, _profileLoads);
        Assert.Null(rig.Flow.Prompt(rig.Simulation.World, Viewer, pathPlaying: false));
    }

    [Fact]
    public void AFreshStartClearsTheStoredTransferCreatureBeforeTheFirstTurnAndPlaysTheSlot()
    {
        // Type 200 is not in the database, so nothing arrives; the profile clears whatever happens.
        Rig rig = Start(new CampaignProfile { TransferCreatureId = 200, TransferCreatureLevel = 4 });

        Assert.Equal(1, _profileLoads);
        Assert.Equal(new CampaignSlot(1), rig.Context.PlayedSlot);
        Assert.Equal(0, rig.Store.Profile!.TransferCreatureId);
        Assert.Equal(0, Saved().TransferCreatureLevel);
        Assert.Equal(GameTick.Zero, rig.Simulation.World.CurrentTick);
    }

    /// <summary>The stored creature arrives in <see cref="CampaignResultFlow.Prepare"/>, before any turn, drawing its facing
    /// from the simulation's own stream: the world matches a copy of the level where <see cref="TransferCreatureRules.Arrive"/>
    /// was called directly at the same point.</summary>
    [InstallFact]
    public void AFreshStartBringsTheStoredCreatureInBeforeTheFirstTurnFromTheWorldStream()
    {
        var level = CampaignLevelData.Load(Dk2InstallGate.Path, "Level1");
        GameSimulation expected = level.CreateSimulation(1, fogOfWarEnabled: true);
        GameSimulation actual = level.CreateSimulation(1, fogOfWarEnabled: true);
        byte goblin = (byte)actual.Database.CreatureByName("Goblin")!.CreatureId;
        int before = actual.World.OwnedCreatures(Viewer).Count();

        Rig rig = Start(new CampaignProfile { TransferCreatureId = goblin, TransferCreatureLevel = 3 }, simulation: actual);
        CreatureState arrived = TransferCreatureRules.Arrive(expected, Viewer, goblin, 3)!;

        Assert.NotNull(arrived);
        Assert.Equal(GameTick.Zero, actual.World.CurrentTick);
        Assert.Equal(before + 1, actual.World.OwnedCreatures(Viewer).Count());
        CreatureState came = actual.World.CreatureById(arrived.Id)!;
        Assert.Equal((goblin, arrived.Heading, arrived.PosX, arrived.PosY), ((byte)came.CreatureTypeId, came.Heading, came.PosX, came.PosY));
        Assert.Equal(expected.StateHash(), actual.StateHash());
        Assert.Equal(expected.Rng.NextInt(1 << 20), actual.Rng.NextInt(1 << 20));
        Assert.Equal(0, Saved().TransferCreatureId);
        Assert.Equal(0, rig.Store.Profile!.TransferCreatureLevel);
    }

    [Fact]
    public void ARestoredSaveCountsItsCarryAsWrittenAndKeepsTheTransferCreature()
    {
        GameSimulation simulation = Simulation();
        simulation.World.Carry.HiddenLandFound = 2;
        Rig rig = Start(new CampaignProfile { TransferCreatureId = 200 }, resumed: true, simulation: simulation);

        Assert.Equal(2, rig.Context.CarryApplied.HiddenLandFound);
        Assert.Equal(200, rig.Store.Profile!.TransferCreatureId);
    }

    [Fact]
    public void TheCarryIsWrittenBeforeTheStatistics()
    {
        // Level 5 is a map whose hidden land Locate Hidden Land unlocks (SecretLevels[0]).
        Rig rig = Start(new CampaignProfile { LevelNumber = 5 }, level: "Level5");
        rig.Simulation.World.Carry.HiddenLandFound = 1;
        End(rig.Simulation, Keeper, PlayerStatus.Lost);
        // The first profile write of the frame fails, so the frame stops after whichever step wrote first.
        File.Delete(ProfilePath);
        Directory.CreateDirectory(ProfilePath);

        Assert.ThrowsAny<Exception>(() => Frame(rig));
        Assert.Equal(1u, rig.Store.Profile!.SecretLevels[0]);
        Assert.Equal(0u, rig.Store.Profile.PlayerStatisticsValid[Keeper]);
    }

    [Fact]
    public void EachPlayersStatisticsAreRecordedOnceInVerdictOrder()
    {
        Rig rig = Start(new CampaignProfile());
        // The rival's verdict came first, so the viewer's block is written last and its rating is the map's.
        End(rig.Simulation, Keeper, PlayerStatus.Lost, tick: 9);
        End(rig.Simulation, Rival, PlayerStatus.Won, tick: 5);
        rig.Simulation.World.Player(Viewer).Statistics.LandOwned = 900;
        uint keeperRating = LevelStatisticsRules.Block(rig.Simulation.World.Player(Viewer), 4).TotalEvilRating;
        uint rivalRating = LevelStatisticsRules.Block(rig.Simulation.World.Player(new PlayerId(Rival)), 4).TotalEvilRating;
        Assert.NotEqual(keeperRating, rivalRating);

        Frame(rig);
        Assert.Equal(1u, Saved().PlayerStatisticsValid[Keeper]);
        Assert.Equal(1u, Saved().PlayerStatisticsValid[Rival]);
        Assert.Equal(keeperRating, Saved().TotalEvilRating[0]);

        // A later frame writes neither block again.
        rig.Store.Profile = rig.Store.Profile! with { PlayerStatisticsValid = new uint[8], TotalEvilRating = new uint[40] };
        Frame(rig);
        Assert.Equal(0u, rig.Store.Profile.PlayerStatisticsValid[Keeper]);
        Assert.Equal(0u, rig.Store.Profile.PlayerStatisticsValid[Rival]);
    }

    [Fact]
    public void AVerdictOnTheSameTurnIsRecordedInPlayerOrder()
    {
        Rig rig = Start(new CampaignProfile());
        End(rig.Simulation, Rival, PlayerStatus.Won, tick: 5);
        End(rig.Simulation, Keeper, PlayerStatus.Lost, tick: 5);
        rig.Simulation.World.Player(new PlayerId(Rival)).Statistics.LandOwned = 900;
        uint rivalRating = LevelStatisticsRules.Block(rig.Simulation.World.Player(new PlayerId(Rival)), 4).TotalEvilRating;
        Assert.NotEqual(LevelStatisticsRules.Block(rig.Simulation.World.Player(Viewer), 4).TotalEvilRating, rivalRating);

        Frame(rig);
        Assert.Equal(rivalRating, Saved().TotalEvilRating[0]);
    }

    [Fact]
    public void TheResultIsRecordedOnce()
    {
        Rig rig = Start(new CampaignProfile());
        End(rig.Simulation, Keeper, PlayerStatus.Lost);

        Frame(rig);
        Frame(rig);
        Assert.True(rig.Flow.ResultRecorded);
        Assert.Equal(1u, Saved().LevelAttempts[0]);
    }

    [Fact]
    public void TheCarryIsAppliedBeforeTheResultSoALossDropsAStoredCreature()
    {
        Rig rig = Start(new CampaignProfile());
        rig.Simulation.World.Carry = new CampaignCarry { TransferStored = true, TransferCreatureTypeId = 9, TransferCreatureLevel = 2 };
        End(rig.Simulation, Keeper, PlayerStatus.Lost);

        Frame(rig);
        Assert.Equal(0, Saved().TransferCreatureId);
        Assert.Equal(2, Saved().TransferCreatureLevel);
    }

    [Fact]
    public void TheHudTakesTheResultStateEveryFrame()
    {
        Rig rig = Start(new CampaignProfile());
        Frame(rig);
        Assert.False(rig.Hud.InputSuppressed);
        Assert.True(rig.Hud.GuiVisible);

        End(rig.Simulation, Keeper, PlayerStatus.Won);
        Frame(rig);
        Assert.True(rig.Hud.InputSuppressed);
        Assert.False(rig.Hud.GuiVisible);
    }

    [Fact]
    public void TheHudsResultStateIsToldWhetherACameraPathPlays()
    {
        Rig rig = Start(new CampaignProfile());
        // 0x004039A0 lifts a suppression only off a camera path; the verdict has not landed here.
        rig.Hud.UpdateResult(new HudResultState(HasResult: true));
        Assert.True(rig.Hud.InputSuppressed);

        Frame(rig, path: true);
        Assert.True(rig.Hud.InputSuppressed);
        Frame(rig);
        Assert.False(rig.Hud.InputSuppressed);
    }

    [Fact]
    public void WhileACameraPathPlaysTheResultIsRecordedButNoKeyActs()
    {
        Rig rig = Start(new CampaignProfile());
        End(rig.Simulation, Keeper, PlayerStatus.Won);

        Assert.False(Frame(rig, path: true, space: true));
        Assert.False(Frame(rig, path: true, escape: true));
        Assert.Empty(_pending);
        Assert.True(rig.Flow.ResultRecorded);
        Assert.Equal(CampaignLevelStatus.Won, Saved().PlayerLevelStatus[0]);
        // Interface_DrawOverlay: a won campaign level shows Text.str 1643 while the camera is on a path.
        Assert.Equal("Press SPACE to proceed", rig.Flow.Prompt(rig.Simulation.World, Viewer, pathPlaying: true));
        Assert.Equal("proceed", rig.Flow.Prompt(rig.Simulation.World, Viewer, pathPlaying: true, id => id == 1643 ? "proceed" : null));

        Assert.True(Frame(rig, space: true));
    }

    /// <summary>Interface_DrawOverlay draws the subtitle or the result's line, never both (0x0040404F-0x00404060): with a result
    /// no subtitle shows, a loss and a win carried on with Escape included, except in My Pet Dungeon.</summary>
    [Theory]
    [InlineData(GameMode.Campaign, PlayerStatus.Playing, true)]
    [InlineData(GameMode.Campaign, PlayerStatus.Won, false)]
    [InlineData(GameMode.Campaign, PlayerStatus.Lost, false)]
    [InlineData(GameMode.Skirmish, PlayerStatus.Conquered, false)]
    [InlineData(GameMode.MyPetDungeon, PlayerStatus.Won, true)]
    public void NoSubtitleShowsOnceThePlayerHasAResult(GameMode mode, byte status, bool shows)
    {
        WorldState world = Simulation(mode).World;
        world.Player(Viewer).Status = status;
        Assert.Equal(shows, CampaignResultFlow.ShowsSubtitle(world, Viewer));
    }

    [Fact]
    public void BeforeTheVerdictSpaceDoesNothing()
    {
        Rig rig = Start(new CampaignProfile());
        Assert.False(Frame(rig, space: true, escape: true));
        Assert.False(rig.Flow.ResultRecorded);
        Assert.Empty(_pending);
    }

    [Fact]
    public void EscapeOnAWinRevealsTheMapThenWaitsForTheWinScreenToContinue()
    {
        Rig rig = Start(new CampaignProfile());
        var screen = new WinScreen([], _ => null);
        rig.Flow.WinScreen = screen;
        End(rig.Simulation, Keeper, PlayerStatus.Won);

        Assert.False(Frame(rig, escape: true, now: 100));
        Assert.Equal(new PlayerCommand[] { new RevealMapCommand(Viewer) }, _pending);
        Assert.True(rig.Flow.ContinueRequested);
        // +0x109E set: DK2 draws no line.
        Assert.Null(rig.Flow.Prompt(rig.Simulation.World, Viewer, pathPlaying: false));
        // Space does not leave while the continue is pending.
        Assert.False(Frame(rig, space: true, now: 200));

        // The screen runs (no rewards, so it is done at once) and takes the continue on its 500 ms beat.
        screen.Start(300);
        Assert.False(Frame(rig, now: 300));
        Assert.False(Frame(rig, now: 799));
        Assert.False(Frame(rig, now: 800));
        Assert.Equal(new PlayerCommand[] { new RevealMapCommand(Viewer), new ContinueAfterResultCommand(Viewer) }, _pending);
        Assert.False(rig.Flow.ContinueRequested);
        Assert.False(screen.Started);

        Assert.True(Frame(rig, space: true, now: 900));
    }

    [Fact]
    public void EscapeAfterAFinishedWinScreenContinuesThenRevealsTheMap()
    {
        Rig rig = Start(new CampaignProfile());
        var screen = new WinScreen([], _ => null);
        screen.Start(0);
        rig.Flow.WinScreen = screen;
        End(rig.Simulation, Keeper, PlayerStatus.Won);
        Assert.Equal("Press Space to go to Debriefing Screen or Escape to continue.", Prompt(rig, firstFrame: true));

        // The done arm (0x004055E3): action 134 at 0x00405664, then action 75 at 0x00405697.
        Assert.False(Frame(rig, escape: true, space: true, now: 100));
        Assert.Equal(new PlayerCommand[] { new ContinueAfterResultCommand(Viewer), new RevealMapCommand(Viewer) }, _pending);
        Assert.False(rig.Flow.ContinueRequested);
        Assert.False(screen.Started);
    }

    [Fact]
    public void WithoutAWinScreenEscapeContinuesAtOnceAsWithAFinishedOne()
    {
        Rig rig = Start(new CampaignProfile());
        End(rig.Simulation, Keeper, PlayerStatus.Won);

        Assert.False(Frame(rig, escape: true));
        Assert.Equal(new PlayerCommand[] { new ContinueAfterResultCommand(Viewer), new RevealMapCommand(Viewer) }, _pending);
        Assert.False(rig.Flow.ContinueRequested);
        // Nothing is left pending, so Space still leaves while the verdict stands.
        Assert.True(Frame(rig, space: true));
    }

    /// <summary>Outside the campaign the result arm (0x004055E3) tests no win screen. The adapter always hands the flow one,
    /// which My Pet Dungeon's celebration never starts, so waiting for it left neither key working (Q2370).</summary>
    [Fact]
    public void OnAWonPetDungeonMapEscapeContinuesAtOnceThoughTheWinScreenNeverStarts()
    {
        var store = new CampaignProfileStore(null, () => new DateTime(2026, 11, 30));
        store.Adopt(new CampaignProfile { PetDungeonLevelNumber = 1 });
        var context = SessionContext.Starting(null, GameSessionRequest.PetDungeon(new PetDungeonLevelId(1)), null, false);
        var hud = new ClassicHudControls();
        var flow = new CampaignResultFlow(context, store, () => _profileLoads++, hud) { WinScreen = new WinScreen([], _ => null) };
        GameSimulation simulation = Simulation();
        flow.Prepare(simulation, Viewer, false);
        End(simulation, Keeper, PlayerStatus.Won);
        var rig = new Rig(flow, context, store, hud, simulation);

        Assert.False(Frame(rig, escape: true));
        Assert.Equal(new PlayerCommand[] { new ContinueAfterResultCommand(Viewer), new RevealMapCommand(Viewer) }, _pending);
        Assert.False(flow.ContinueRequested);
        Assert.True(hud.InputSuppressed);

        // The turn that takes the commands puts the keeper back in play, and the next frame gives the input back.
        simulation.Tick(InputFrame.Of([.. _pending]));
        Assert.Equal(PlayerStatus.Playing, simulation.World.Player(Viewer).Status);
        Assert.False(Frame(rig));
        Assert.False(hud.InputSuppressed);
    }

    [Fact]
    public void OnASecretLevelEscapeDoesNothingAndSpaceLeaves()
    {
        var secret = new CampaignSlot(26);
        Rig rig = Start(new CampaignProfile { SecretLevelNumber = 1 }, level: secret.LevelName!);
        Assert.Equal(secret, rig.Context.PlayedSlot);
        End(rig.Simulation, Keeper, PlayerStatus.Won);

        Assert.False(Frame(rig, escape: true));
        Assert.Empty(_pending);
        Assert.Equal("Press SPACE to proceed", Prompt(rig, firstFrame: false));
        Assert.True(Frame(rig, space: true));
    }

    /// <summary>0x00403A52-0x00403AD0: a result other than won leaves by itself, without a key, as soon as no camera
    /// path plays; no line asks for a key.</summary>
    [Theory]
    [InlineData(PlayerStatus.Lost)]
    [InlineData(PlayerStatus.Conquered)]
    public void ALossLeavesWithoutAKeyOnceNoPathPlays(byte status)
    {
        Rig rig = Start(new CampaignProfile());
        End(rig.Simulation, Keeper, status);

        Assert.False(Frame(rig, path: true, escape: true));
        Assert.True(rig.Flow.ResultRecorded);
        Assert.Null(rig.Flow.Prompt(rig.Simulation.World, Viewer, pathPlaying: true));
        Assert.Empty(_pending);
        Assert.True(Frame(rig, escape: true));
        Assert.True(Frame(rig));
        Assert.Null(Prompt(rig, firstFrame: false));
        Assert.Empty(_pending);
    }

    /// <summary>0x00403A5E and 0x004052FC: a player who won and carried on (<c>+0x76</c> bit <c>0x400000</c>) is not sent
    /// away by a later loss; Space leaves.</summary>
    [Fact]
    public void ALossAfterCarryingOnWaitsForSpace()
    {
        Rig rig = Start(new CampaignProfile());
        End(rig.Simulation, Keeper, PlayerStatus.Won);
        rig.Simulation.Tick(InputFrame.Of(new ContinueAfterResultCommand(Viewer)));
        Assert.Equal(PlayerStatus.Playing, rig.Simulation.World.Player(Viewer).Status);
        End(rig.Simulation, Keeper, PlayerStatus.Lost);

        Assert.False(Frame(rig));
        Assert.False(Frame(rig, escape: true));
        Assert.Empty(_pending);
        Assert.True(Frame(rig, space: true));
        // The leave's key test (0x004052FC) stands before the path's skip (0x00405362).
        Assert.True(Frame(rig, path: true, space: true));
    }

    /// <summary>DK2's leave has no test of how the level was started (0x00403A52-0x00403AD0): an imported map or one started
    /// directly leaves too, without a result; a multiplayer game does not (0x00403A9E).</summary>
    [Theory]
    [InlineData(GameMode.Campaign, true)]
    [InlineData(GameMode.Skirmish, true)]
    [InlineData(GameMode.Multiplayer, false)]
    public void ALossOutsideTheFrontEndsLevelsLeavesToo(GameMode mode, bool leaves)
    {
        GameSimulation simulation = Simulation(mode);
        Rig rig = Start(new CampaignProfile(), page: FrontEndPage.None, simulation: simulation);
        Assert.False(Frame(rig));
        End(simulation, Keeper, PlayerStatus.Lost);

        Assert.False(Frame(rig, path: true));
        Assert.Equal(leaves, Frame(rig));
        Assert.False(rig.Flow.ResultRecorded);
        Assert.Equal(0, _profileLoads);
    }

    [Fact]
    public void AMapThatIsNotThePlayedSlotRecordsNothingButStillLeaves()
    {
        Rig rig = Start(new CampaignProfile(), level: "Level2");
        End(rig.Simulation, Keeper, PlayerStatus.Lost);

        Assert.True(Frame(rig, space: true));
        Assert.Equal(CampaignSlot.None, rig.Context.PlayedSlot);
        Assert.True(rig.Flow.ResultRecorded);
        Assert.Equal(0u, Saved().LevelAttempts[0]);
        Assert.Equal(0u, Saved().PlayerStatisticsValid[Keeper]);
    }

    private string? Prompt(Rig rig, bool firstFrame)
    {
        if (firstFrame)
        {
            Frame(rig);
        }

        return rig.Flow.Prompt(rig.Simulation.World, Viewer, pathPlaying: false);
    }
}
