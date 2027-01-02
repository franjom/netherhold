// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Text;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>
/// The half of the Unity view that can be tested here.
///
/// <para>Everything a renderer could get wrong twice — what counts as a visible
/// change, what order things are pushed in, create versus update versus remove —
/// lives in <see cref="ScenePresenter"/> and is asserted here against a real
/// campaign level. What is left for Unity is six methods with no logic in them,
/// which is the point of pushing the logic down.</para>
/// </summary>
public class ScenePresenterTests
{
    [InstallFact]
    public void StationaryGetUpPushesEachAuthoritativePoseAndDeduplicatesOnlyAnUnchangedPose()
    {
        (GameDatabase db, WorldState world, CreatureState creature) = PressFixture.Goblin();
        creature.IdleAction = IdleActionId.GetUp;
        creature.ActionArtSlot = 27;
        creature.ActionAnimationPreviousPhase = 0;
        creature.ActionAnimationPhase = 357;
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(new WorldView(db, PlayerIds.FirstKeeper), AssetProviderChain.Standard(), target);
        presenter.Present(world);
        float first = target.CreaturePoses[creature.Id].AnimationPose!.Value.Sample(0.5f).Phase;
        target.Clear();

        creature.ActionAnimationPreviousPhase = 357;
        creature.ActionAnimationPhase = 714;
        presenter.Present(world);
        Assert.Equal(1, target.CreatureUpdates);
        Assert.True(target.CreaturePoses[creature.Id].AnimationPose!.Value.Sample(0.5f).Phase > first);
        target.Clear();
        presenter.Present(world);
        Assert.Equal(0, target.CreatureUpdates);

        creature.ActionAnimationFlags = ActionAnimationFlags.Complete;
        presenter.Present(world);
        Assert.Equal(1, target.CreatureUpdates);
    }

    [Fact]
    public void TutorialPulseUsesStrictWallClockIntervalsWithoutCatchup()
    {
        var view = new WorldView(new GameDatabase([], [], [], new GlobalVariables()));
        view.AdvanceTerrainHighlights(new EffectTime(200));
        Assert.False(view.TerrainHighlightPhase);
        view.AdvanceTerrainHighlights(new EffectTime(201));
        Assert.True(view.TerrainHighlightPhase);
        view.AdvanceTerrainHighlights(new EffectTime(1000));
        Assert.False(view.TerrainHighlightPhase);
        view.AdvanceTerrainHighlights(new EffectTime(1200));
        Assert.False(view.TerrainHighlightPhase);
        view.AdvanceTerrainHighlights(new EffectTime(1201));
        Assert.True(view.TerrainHighlightPhase);
    }

    [InstallFact]
    public void Level1ScriptHighlightsArePresentedAndClearedWithoutAdvancingSimulation()
    {
        const string level = "Level1";
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, level);
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, level)!,
            Enumerable.Range(0, 8).Select(i => (byte)i));
        ThingProjection.Place(world, db, GameDatabaseLoader.LoadCampaignThings(Dk2InstallGate.Path, level)!
            .OfType<ActionPointThing>().Select(point => point with { TriggerId = 0 }));
        ActionTriggerRecord[] records = [.. GameDatabaseLoader.LoadCampaignTriggers(Dk2InstallGate.Path, level)!.OfType<ActionTriggerRecord>()];
        var view = new WorldView(db, new PlayerId(PlayerIds.FirstKeeper));
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(view, AssetProviderChain.Standard(), target);
        presenter.Present(world); target.Clear();
        view.AdvanceTerrainHighlights(new EffectTime(201)); presenter.Present(world);
        Assert.Equal(0, target.Updates);
        Run(records.Single(r => r.TriggerId == 65456));
        presenter.Present(world);
        Assert.True(view.TileAt(world, 14, 24).RedHighlighted);
        Assert.False(view.TileAt(world, 13, 24).RedHighlighted);
        Assert.Equal(1, target.Updates); target.Clear();
        view.AdvanceTerrainHighlights(new EffectTime(401)); presenter.Present(world);
        Assert.Equal(0, target.Updates);
        view.AdvanceTerrainHighlights(new EffectTime(402)); presenter.Present(world);
        Assert.False(view.TileAt(world, 14, 24).RedHighlighted);
        Assert.Equal(1, target.Updates); target.Clear();
        view.AdvanceTerrainHighlights(new EffectTime(603)); presenter.Present(world);
        Assert.True(view.TileAt(world, 14, 24).RedHighlighted);
        Run(records.First(r => r.Type == 16 && r.Parameters["ActionPointId"] == 4 && r.Parameters["Available"] == 0));
        presenter.Present(world);
        Assert.False(view.TileAt(world, 14, 24).RedHighlighted);

        void Run(ActionTriggerRecord original)
        {
            var action = new ActionTriggerRecord([]) { Type = original.Type, TriggerId = 0xFFFF,
                Body = original.Body, Parameters = original.Parameters };
            new TriggerExecutor(new TriggerTree([action], 0xFFFF), world.Triggers, world, db).Run(1);
        }
    }

    [Fact]
    public void ChangingOnlyTerrainTintPushesTheTileAgain()
    {
        TerrainDef Definition(byte id, byte red)
        {
            return new TerrainDef()
            {
                Name = "Path",
                TerrainId = id,
                Flags = TerrainFlags.AmbientLight,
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
                Lighting = new TerrainLighting(0, 0, 0, red, 0, 0),
            };
        }

        var database = new GameDatabase([Definition(1, 10), Definition(2, 20)], [], [], new GlobalVariables());
        var world = WorldState.FromMap(database, new LevelMap(1, 1, [new MapTile(1, 1, 0, 0)]), [1]);
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(new WorldView(database), AssetProviderChain.Standard(), target);
        presenter.Present(world);
        target.Clear();
        world.Tile(0, 0).TerrainId = 2;
        presenter.Present(world);
        Assert.Equal(1, target.Updates);
        target.Clear();
        presenter.Present(world);
        Assert.Equal(0, target.Updates);
    }

    /// <summary>
    /// A target that writes down what it was asked to do. The transcript is the
    /// artefact: order is part of the contract, so a recorded sequence is
    /// testable rather than impressionistic.
    /// </summary>
    [InstallFact]
    public void AReaperFadingInWhileItStandsStillIsPushedEachTurn()
    {
        // The finale's state 230 raises only the alpha while the Reaper stands; a presenter that ignored it drew him
        // at the first push's alpha 0 until his clip changed (Q907).
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level1");
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!, [1, 3]);
        CreatureState reaper = world.SpawnCreature(db, db.CreatureByName("Horny")!.CreatureId, 3, new TilePos(15, 13));
        reaper.Dk2StateId = FinaleRules.AppearState;
        reaper.ReaperAlpha = 0;
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(new WorldView(db), AssetProviderChain.Standard(), target);
        presenter.Present(world);
        int before = target.CreatureUpdates;

        reaper.ReaperAlpha = 16;
        presenter.Present(world);

        Assert.Equal(before + 1, target.CreatureUpdates);
    }

    private sealed class RecordingTarget : IRenderTarget
    {
        public readonly List<string> Calls = [];
        public int Creates, Updates, CreatureCreates, CreatureUpdates, Removes, Flushes;
        public int ObjectCreates, ObjectUpdates, ObjectRemoves;
        public readonly Dictionary<int, CreatureView> CreaturePoses = [];
        public readonly List<ResolvedAsset> Grounds = [];

        public void CreateTile(int i, in TileView t, in ResolvedAsset g, in ResolvedAsset f)
        {
            Calls.Add($"create-tile {i}");
            Grounds.Add(g);
            Creates++;
        }

        public void UpdateTile(int i, in TileView t, in ResolvedAsset g, in ResolvedAsset f)
        {
            Calls.Add($"update-tile {i}");
            Updates++;
        }

        public void CreateCreature(int id, in CreatureView c, in ResolvedAsset m, in ResolvedAsset a)
        {
            CreaturePoses[id] = c;
            Calls.Add($"create-creature {id} {a.Reference}");
            CreatureCreates++;
        }

        public void UpdateCreature(int id, in CreatureView c, in ResolvedAsset m, in ResolvedAsset a)
        {
            CreaturePoses[id] = c;
            Calls.Add($"update-creature {id} {a.Reference}");
            CreatureUpdates++;
        }

        public void RemoveCreature(int id)
        {
            Calls.Add($"remove-creature {id}");
            Removes++;
        }

        public void CreateObject(int id, in ObjectView o, in ResolvedAsset m)
        {
            Calls.Add($"create-object {id} {m.Reference}");
            ObjectCreates++;
        }

        public void UpdateObject(int id, in ObjectView o, in ResolvedAsset m)
        {
            Calls.Add($"update-object {id} {m.Reference}");
            ObjectUpdates++;
        }

        public void RemoveObject(int id)
        {
            Calls.Add($"remove-object {id}");
            ObjectRemoves++;
        }

        public void CreateStructure(StructureId id, in StructureView s, in ResolvedAsset m)
        {
            Calls.Add($"create-structure {id} {m.Reference}");
        }

        public void UpdateStructure(StructureId id, in StructureView s, in ResolvedAsset m)
        {
            Calls.Add($"update-structure {id} {m.Reference}");
        }

        public void RemoveStructure(StructureId id)
        {
            Calls.Add($"remove-structure {id}");
        }

        public void CreateTorch(int i, in TorchView t, in ResolvedAsset m)
        {
            Calls.Add($"create-torch {i} {m.Reference}");
        }

        public void UpdateTorch(int i, in TorchView t, in ResolvedAsset m)
        {
            Calls.Add($"update-torch {i}");
        }

        public void RemoveTorch(int i)
        {
            Calls.Add($"remove-torch {i}");
        }

        public void Flush()
        {
            Calls.Add("flush");
            Flushes++;
        }

        public void Clear()
        {
            Calls.Clear();
            Creates = Updates = CreatureCreates = CreatureUpdates = Removes = Flushes = 0;
            ObjectCreates = ObjectUpdates = ObjectRemoves = 0;
            Grounds.Clear();
        }
    }

    private sealed record Rig(
        GameDatabase Database,
        GameSimulation Simulation,
        ScenePresenter Presenter,
        RecordingTarget Target);

    private static Rig? BuildRig()
    {
        string dir = Dk2InstallGate.Path;
        if (dir is null)
        {
            return null;
        }

        GameDatabase database = GameDatabaseLoader.Load(dir);
        LevelMap map = GameDatabaseLoader.LoadCampaignMap(dir, "Level1")
            ?? throw new InvalidOperationException("the install has no Level1 map.");

        var simulation = new GameSimulation(
            database, WorldState.FromMap(database, map, [0, 1]), seed: 11);

        var target = new RecordingTarget();
        var presenter = new ScenePresenter(
            new WorldView(database), AssetProviderChain.Standard(), target);

        return new Rig(database, simulation, presenter, target);
    }

    [InstallFact]
    public void HeartDamageAndHealingUpdateOnlyTheHeartVisual()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, "Level8");
        var world = WorldState.FromMap(db,
            GameDatabaseLoader.LoadCampaignMap(install, "Level8")!, [0, 1, 2, 3, 4]);
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(new WorldView(db), AssetProviderChain.Standard(), target);
        var simulation = new GameSimulation(db, world, 7, []);   // the level start furnishes the rooms
        presenter.Present(world);
        target.Clear();
        int maximum = db[VariableTypeId.DungeonHeartObjectHealth];
        world.Player(4).HeartHealth = maximum / 2;
        simulation.Tick();
        presenter.Present(world);
        AssertOnlyTheHeartAndTheTurningWheels(target);
        Assert.Equal(0, target.Updates);
        target.Clear();
        world.Player(4).HeartHealth = maximum;
        simulation.Tick();
        presenter.Present(world);
        AssertOnlyTheHeartAndTheTurningWheels(target);
        Assert.Equal(0, target.Updates);
    }

    /// <summary>The Torture Chamber's four wheels turn every turn; nothing else but the Heart changed.</summary>
    private static void AssertOnlyTheHeartAndTheTurningWheels(RecordingTarget target)
    {
        string[] updates = [.. target.Calls.Where(c => c.StartsWith("update-object ", StringComparison.Ordinal))];
        Assert.Equal(4, updates.Count(c => c.EndsWith("object.torture_wheel.mesh", StringComparison.Ordinal)));
        Assert.EndsWith("object.dungeon_heart.mesh",
            Assert.Single(updates, c => !c.EndsWith("object.torture_wheel.mesh", StringComparison.Ordinal)));
    }

    [InstallFact]
    public void AHeartBecomingRuinedUpdatesEveryFloorTile()
    {
        string install = Dk2InstallGate.Path;
        GameDatabase db = GameDatabaseLoader.LoadForCampaignLevel(install, "Level8");
        var world = WorldState.FromMap(db,
            GameDatabaseLoader.LoadCampaignMap(install, "Level8")!, [0, 1, 2, 3, 4]);
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(new WorldView(db), AssetProviderChain.Standard(), target);
        presenter.Present(world);
        target.Clear();
        // As the heart's frame does: the keeper's flag and the room's own ruin (ADR-0662).
        world.Player(4).HeartRuined = true;
        RoomRules.RuinHearts(world, db, 4);
        presenter.Present(world);
        Assert.Equal(25, target.Updates);
    }

    [InstallFact]
    public void ARepeatedMealRestartsEvenWhenItsMeshAndPositionDoNotChange()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        CreatureState goblin = rig.Simulation.World.SpawnCreature(rig.Database,
            rig.Database.CreatureByName("Goblin")!.CreatureId, 1, new TilePos(2, 2));
        CreatureStateMachine.TrySetState(new StateHookContext(rig.Simulation.World, rig.Database),
            goblin, EatingRules.AfterMealState, currentTick: 3);
        rig.Presenter.Present(rig.Simulation.World);
        rig.Target.Clear();
        goblin.StateEnteredTick = 9;
        rig.Presenter.Present(rig.Simulation.World);
        Assert.Equal(1, rig.Target.CreatureUpdates);
        rig.Target.Clear();
        rig.Presenter.Present(rig.Simulation.World);
        Assert.Equal(0, rig.Target.CreatureUpdates);
    }

    /// <summary>
    /// With a <see cref="TorchLayout"/>, the torches come after the tiles, once each in floor-tile
    /// order; an unchanged world pushes none, and a resync draws them all again (ADR-0391).
    /// </summary>
    [InstallFact]
    public void TorchesArePushedAfterTheTiles_OnceEach_AndAgainAfterAResync()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        var target = new RecordingTarget();
        var presenter = new ScenePresenter(new WorldView(rig.Database), AssetProviderChain.Standard(),
            target, new TorchLayout(rig.Database));

        presenter.Present(rig.Simulation.World);
        var torches = target.Calls.Where(c => c.StartsWith("create-torch", StringComparison.Ordinal)).ToList();
        var floors = torches.Select(c => int.Parse(c.Split(' ')[1])).ToList();
        Assert.NotEmpty(floors);
        Assert.Equal(floors.OrderBy(i => i), floors);
        Assert.True(target.Calls.FindLastIndex(c => c.StartsWith("create-tile", StringComparison.Ordinal))
            < target.Calls.FindIndex(c => c.StartsWith("create-torch", StringComparison.Ordinal)));
        Assert.Equal(floors.Count, presenter.TorchesPushed);

        target.Clear();
        presenter.Present(rig.Simulation.World);
        Assert.Equal(0, presenter.TorchesPushed);

        target.Clear();
        presenter.Resync();
        presenter.Present(rig.Simulation.World);
        Assert.Equal(torches, target.Calls.Where(c => c.StartsWith("create-torch", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The first push creates every tile exactly once, in row order, and every
    /// tile resolves — with no DK2 art installed, so all of it is placeholders.
    /// </summary>
    [InstallFact]
    public void TheFirstPresentCreatesEveryTileOnceInRowOrder()
    {
        if (BuildRig() is not { } rig)
        {
            return; // skipped: no install
        }

        rig.Presenter.Present(rig.Simulation.World);

        int tiles = rig.Simulation.World.TileCount;
        Assert.Equal(tiles, rig.Target.Creates);
        Assert.Equal(0, rig.Target.Updates);
        Assert.Equal(1, rig.Target.Flushes);
        Assert.Equal(tiles, rig.Presenter.TilesPushed);

        // Row order: the tile-create calls are indices 0..n-1 in sequence.
        var createdIndices = rig.Target.Calls
            .Where(c => c.StartsWith("create-tile", StringComparison.Ordinal))
            .Select(c => int.Parse(c.Split(' ')[1]))
            .ToList();

        Assert.Equal(Enumerable.Range(0, tiles), createdIndices);

        // And every one of them got an asset, all of them placeholders.
        Assert.Equal(tiles, rig.Target.Grounds.Count);
        Assert.All(rig.Target.Grounds, g => Assert.True(g.IsPlaceholder));
    }

    /// <summary>The tile pass is skipped while its inputs are what it last saw (ADR-0456); a tile
    /// written between two presents, with no tick, must still be seen.</summary>
    [InstallFact]
    public void ATileWrittenBetweenPresentsIsStillPushed()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        WorldState world = rig.Simulation.World;
        rig.Presenter.Present(world);
        rig.Presenter.Present(world);
        Assert.Equal(0, rig.Presenter.TilesPushed);

        ref TileState tile = ref world.Tile(3, 3);
        byte other = tile.TerrainId;
        for (int i = 0; i < world.TileCount && other == tile.TerrainId; i++)
        {
            other = world.TileAtIndex(i).TerrainId;
        }

        Assert.NotEqual(other, tile.TerrainId);
        tile.TerrainId = other;
        rig.Presenter.Present(world);
        Assert.True(rig.Presenter.TilesPushed >= 1);
        rig.Presenter.Present(world);
        Assert.Equal(0, rig.Presenter.TilesPushed);
    }

    /// <summary>The tag drag's preview is the view's own state, not the world's; the pass must run
    /// when it starts, moves and ends (ADR-0456).</summary>
    [InstallFact]
    public void ATagPreviewIsPushedAsItStartsMovesAndEnds()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        WorldState world = rig.Simulation.World;
        var view = new WorldView(rig.Database);
        var target = new RecordingTarget();
        var presenter = new ScenePresenter(view, AssetProviderChain.Standard(), target);
        presenter.Present(world);
        presenter.Present(world);
        Assert.Equal(0, presenter.TilesPushed);

        // Two taggable tiles, so the preview shows something and so growing it changes something.
        var taggable = new List<TilePos>();
        for (int i = 0; i < world.TileCount && taggable.Count < 2; i++)
        {
            if (rig.Database.TerrainById(world.TileAtIndex(i).TerrainId).IsTaggable)
            {
                taggable.Add(new TilePos(i % world.Width, i / world.Width));
            }
        }

        Assert.Equal(2, taggable.Count);

        view.PreviewTags(taggable[0], taggable[0]);
        presenter.Present(world);
        Assert.True(presenter.TilesPushed >= 1);
        presenter.Present(world);
        Assert.Equal(0, presenter.TilesPushed);

        view.PreviewTags(taggable[0], taggable[1]);
        presenter.Present(world);
        Assert.True(presenter.TilesPushed >= 1);

        view.PreviewTags(null, null);
        presenter.Present(world);
        Assert.True(presenter.TilesPushed >= 1);
        presenter.Present(world);
        Assert.Equal(0, presenter.TilesPushed);
    }

    /// <summary>A door placed between two presents writes no tile, only the door list; the pass
    /// must still see it (ADR-0456). Skips if the level offers no tile a door may go on.</summary>
    [InstallFact]
    public void ADoorPlacedBetweenPresentsIsStillPushed_WhenOneCanBePlaced()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        WorldState world = rig.Simulation.World;
        rig.Presenter.Present(world);
        rig.Presenter.Present(world);
        Assert.Equal(0, rig.Presenter.TilesPushed);

        byte doorId = rig.Database.Doors.Keys.Min();
        bool placed = false;
        for (int i = 0; i < world.TileCount && !placed; i++)
        {
            var at = new TilePos(i % world.Width, i / world.Width);
            placed = BlueprintPlacementRules.PlaceDoor(world, rig.Database, at, 1, doorId) == BlueprintPlacementRules.Verdict.Allowed;
        }
        if (!placed)
        {
            return;
        }

        rig.Presenter.Present(world);
        Assert.True(rig.Presenter.TilesPushed >= 1);
    }

    /// <summary>
    /// <b>The property the whole class exists for.</b> Presenting an unchanged
    /// world pushes nothing at all. A Unity target that rebuilt 3,721 tile
    /// objects per frame would be unusable, and this is what makes sure it never
    /// has to.
    /// </summary>
    [InstallFact]
    public void PresentingAnUnchangedWorldPushesNothing()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        rig.Presenter.Present(rig.Simulation.World);
        rig.Target.Clear();

        rig.Presenter.Present(rig.Simulation.World);

        Assert.Equal(0, rig.Target.Creates);
        Assert.Equal(0, rig.Target.Updates);
        Assert.Equal(0, rig.Target.CreatureCreates);
        Assert.Equal(0, rig.Target.CreatureUpdates);
        Assert.Equal(0, rig.Target.Removes);
        Assert.Equal(0, rig.Presenter.TilesPushed);

        // Flush still happens: a batching target needs to know a frame ended
        // even when nothing in it moved.
        Assert.Equal(1, rig.Target.Flushes);
    }

    /// <summary>
    /// One tile changing pushes one tile — an update, not a create, because the
    /// target already has an object for it.
    /// </summary>
    [InstallFact]
    public void ChangingOneTilePushesExactlyThatTile()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        rig.Presenter.Present(rig.Simulation.World);
        rig.Target.Clear();

        // Mark a diggable tile: visible to a player, so visible to a renderer.
        WorldState world = rig.Simulation.World;
        int marked = -1;
        for (int i = 0; i < world.TileCount && marked < 0; i++)
        {
            if (rig.Database.TerrainById(world.TileAtIndex(i).TerrainId).IsTaggable)
            {
                marked = i;
            }
        }

        Assert.True(marked >= 0, "level 1 has no taggable tile.");
        world.TileAtIndex(marked).SetTaggedBy(1, true);

        rig.Presenter.Present(world);

        Assert.Equal(0, rig.Target.Creates);
        Assert.Equal(1, rig.Target.Updates);
        Assert.Contains($"update-tile {marked}", rig.Target.Calls);
    }

    /// <summary>
    /// A creature appears, then moves, then goes — create, update, remove, in
    /// that order and with nothing spurious in between.
    /// </summary>
    [InstallFact]
    public void ACreatureIsCreatedThenUpdatedThenRemoved()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        WorldState world = rig.Simulation.World;
        rig.Presenter.Present(world);
        rig.Target.Clear();

        CreatureDef imp = rig.Database.CreatureByName("Imp")!;
        TilePos at = FirstWalkable(rig.Database, world);
        CreatureState spawned = world.SpawnCreature(rig.Simulation.Database, imp.CreatureId, 1, at);

        rig.Presenter.Present(world);
        Assert.Equal(1, rig.Target.CreatureCreates);
        Assert.Equal(0, rig.Target.CreatureUpdates);

        // Same state again: nothing.
        rig.Target.Clear();
        rig.Presenter.Present(world);
        Assert.Equal(0, rig.Target.CreatureCreates);
        Assert.Equal(0, rig.Target.CreatureUpdates);

        rig.Target.Clear();
        spawned.PosX += 1;
        rig.Presenter.Present(world);
        Assert.Equal(1, rig.Target.CreatureUpdates);
        Assert.Equal(0, rig.Target.CreatureCreates);

        // Gone: a remove, exactly once.
        rig.Target.Clear();
        Assert.True(world.RemoveCreature(spawned.Id));
        rig.Presenter.Present(world);
        Assert.Equal(1, rig.Target.Removes);
        Assert.Contains($"remove-creature {spawned.Id}", rig.Target.Calls);

        rig.Target.Clear();
        rig.Presenter.Present(world);
        Assert.Equal(0, rig.Target.Removes);
    }

    /// <summary>
    /// Changing the previous floor height must reach the renderer even with an unchanged current pose.
    /// </summary>
    [InstallFact]
    public void ChangingOnlyThePreviousGroundHeightStillPushesTheCreature()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        WorldState world = rig.Simulation.World;
        TilePos before = new TilePos(1, 1), current = new TilePos(2, 1);
        world.Tile(before).TerrainId = rig.Database.WaterTerrain!.TerrainId;
        world.Tile(current).TerrainId = rig.Database.Room(RoomTypeId.Lair).TerrainId;
        CreatureState creature = world.SpawnCreature(rig.Database,
            rig.Database.CreatureByName("Dwarf")!.CreatureId, 1, current);
        creature.LastPosX = CreatureState.CentreOf(before.X);
        creature.LastPosY = CreatureState.CentreOf(before.Y);
        rig.Presenter.Present(world);
        rig.Target.Clear();
        world.Tile(before).TerrainId = rig.Database.Room(RoomTypeId.Lair).TerrainId;
        rig.Presenter.Present(world);
        Assert.Equal(1, rig.Target.CreatureUpdates);
    }

    [InstallFact]
    public void ChangingOnlyTheActivityStillPushesTheCreature()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        WorldState world = rig.Simulation.World;
        CreatureDef imp = rig.Database.CreatureByName("Imp")!;
        CreatureState spawned = world.SpawnCreature(
            rig.Database, imp.CreatureId, 1, FirstWalkable(rig.Database, world));

        rig.Presenter.Present(world);
        rig.Target.Clear();

        spawned.Dk2StateId = 14; // digging: the state names Working (ADR-0211)
        rig.Presenter.Present(world);

        Assert.Equal(1, rig.Target.CreatureUpdates);
        Assert.Contains(
            rig.Target.Calls,
            c => c.Contains("creature.imp.animation.working", StringComparison.Ordinal));
    }

    /// <summary>
    /// <see cref="ScenePresenter.Resync"/> is how a target that threw its scene
    /// away asks to be filled in again.
    /// </summary>
    [InstallFact]
    public void ResyncMakesTheNextPresentRebuildEverything()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        rig.Presenter.Present(rig.Simulation.World);
        rig.Target.Clear();

        rig.Presenter.Resync();
        rig.Presenter.Present(rig.Simulation.World);

        Assert.Equal(rig.Simulation.World.TileCount, rig.Target.Creates);
        Assert.Equal(0, rig.Target.Updates);
    }

    /// <summary>
    /// Presenting a running simulation over many ticks pushes a small fraction
    /// of the world, and — the assertion that matters — <b>never changes it</b>.
    /// The determinism gate pointed at the presentation layer, over a run rather
    /// than a single frame.
    /// </summary>
    [InstallFact]
    public void PresentingEveryTickOfARunChangesNothingAndPushesLittle()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        rig.Presenter.Present(rig.Simulation.World);

        var hashes = new List<ulong>();
        int pushed = 0;

        for (int t = 0; t < 60; t++)
        {
            rig.Simulation.Tick();
            ulong afterTick = rig.Simulation.StateHash();

            rig.Presenter.Present(rig.Simulation.World);
            pushed += rig.Presenter.TilesPushed;

            // Presenting must not have moved the world on.
            Assert.Equal(afterTick, rig.Simulation.StateHash());
            hashes.Add(afterTick);
        }

        Assert.Equal(60, hashes.Count);

        // A dungeon at rest changes a handful of tiles a tick at most. This is a
        // ceiling, not a measurement: the point is that it is nowhere near
        // "every tile, every tick".
        int wholeWorldRedraws = rig.Simulation.World.TileCount * 60;
        Assert.True(
            pushed < wholeWorldRedraws / 10,
            $"pushed {pushed} tile updates over 60 ticks, which is not far off " +
            $"redrawing the whole world every tick ({wholeWorldRedraws}).");
    }

    /// <summary>
    /// A chain with no placeholder can miss, and the presenter must say so
    /// loudly rather than pushing a half-built scene — a missing asset is a
    /// configuration bug, not a missing file, once the placeholder exists.
    /// </summary>
    [InstallFact]
    public void AChainWithoutAPlaceholderFailsLoudly()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        var presenter = new ScenePresenter(
            new WorldView(rig.Database),
            new AssetProviderChain(FileAssetProvider.Converted("no/such/directory")),
            rig.Target);

        Assert.Throws<InvalidOperationException>(() => presenter.Present(rig.Simulation.World));
    }

    [InstallFact]
    public void ThePresenterRefusesNullsAtConstruction()
    {
        if (BuildRig() is not { } rig)
        {
            return;
        }

        var view = new WorldView(rig.Database);
        var chain = AssetProviderChain.Standard();

        Assert.Throws<ArgumentNullException>(() => new ScenePresenter(null!, chain, rig.Target));
        Assert.Throws<ArgumentNullException>(() => new ScenePresenter(view, null!, rig.Target));
        Assert.Throws<ArgumentNullException>(() => new ScenePresenter(view, chain, null!));
    }

    private static TilePos FirstWalkable(GameDatabase database, WorldState world)
    {
        for (int y = 0; y < world.Height; y++)
        {
            for (int x = 0; x < world.Width; x++)
            {
                if (!database.TerrainById(world.Tile(x, y).TerrainId).IsSolid)
                {
                    return new TilePos(x, y);
                }
            }
        }

        throw new InvalidOperationException("the level has no walkable tile.");
    }
    // ---- objects -----------------------------------------------------------

    /// <summary>
    /// An object appears, changes, and goes — the same create/update/remove
    /// lifecycle a creature gets, and the reason the presenter had to learn one:
    /// objects have been in the world since ADR-0054 and nothing drew them.
    /// </summary>
    [InstallFact]
    public void AnObjectIsCreatedThenUpdatedThenRemoved()
    {
        if (BuildRig() is not { } rig)
        {
            return; // skipped: no install
        }

        rig.Presenter.Present(rig.Simulation.World);
        rig.Target.Clear();

        ObjectState pile = FloorGold.Drop(
            rig.Simulation.World, rig.Database, 40, 500)!;

        rig.Presenter.Present(rig.Simulation.World);
        Assert.Equal(1, rig.Target.ObjectCreates);
        Assert.Equal(1, rig.Presenter.ObjectsPushed);
        Assert.Contains(rig.Target.Calls, c => c.StartsWith("create-object", StringComparison.Ordinal));

        // Nothing changed: nothing is pushed. That is the whole point of the diff.
        rig.Target.Clear();
        rig.Presenter.Present(rig.Simulation.World);
        Assert.Equal(0, rig.Target.ObjectCreates);
        Assert.Equal(0, rig.Target.ObjectUpdates);

        // The pile shrinks, so it is pushed again as an update.
        FloorGold.Take(rig.Simulation.World, rig.Database, pile, 200);
        rig.Presenter.Present(rig.Simulation.World);
        Assert.Equal(1, rig.Target.ObjectUpdates);
        Assert.Equal(0, rig.Target.ObjectCreates);

        // Emptied, so destroyed, so removed.
        rig.Target.Clear();
        FloorGold.Take(rig.Simulation.World, rig.Database, pile, 1000);
        rig.Presenter.Present(rig.Simulation.World);
        Assert.Equal(1, rig.Target.ObjectRemoves);
        Assert.Contains(rig.Target.Calls, c => c == $"remove-object {pile.Id}");
    }

    /// <summary>
    /// Objects are pushed before creatures, because a creature stands on an
    /// object. One order, decided in the presenter, so the Unity target and the
    /// text renderer cannot disagree about what occludes what.
    /// </summary>
    [InstallFact]
    public void ObjectsArePushedBeforeCreatures()
    {
        if (BuildRig() is not { } rig)
        {
            return; // skipped: no install
        }

        FloorGold.Drop(rig.Simulation.World, rig.Database, 40, 500);
        rig.Simulation.World.SpawnCreature(
            rig.Database, rig.Database.Creatures.Keys.First(), 1, new TilePos(1, 1));

        rig.Presenter.Present(rig.Simulation.World);

        int objectAt = rig.Target.Calls.FindIndex(
            c => c.StartsWith("create-object", StringComparison.Ordinal));
        int creatureAt = rig.Target.Calls.FindIndex(
            c => c.StartsWith("create-creature", StringComparison.Ordinal));

        Assert.True(objectAt >= 0 && creatureAt >= 0);
        Assert.True(objectAt < creatureAt, "objects should be pushed before creatures");
    }

    /// <summary>
    /// A resync forgets objects too, or a target that threw everything away
    /// would be left with holes where the beds were.
    /// </summary>
    [InstallFact]
    public void AResyncCreatesTheObjectsAgain()
    {
        if (BuildRig() is not { } rig)
        {
            return; // skipped: no install
        }

        FloorGold.Drop(rig.Simulation.World, rig.Database, 40, 500);
        rig.Target.Clear();
        rig.Presenter.Present(rig.Simulation.World);
        int created = rig.Target.ObjectCreates; // the pile and the Heart's decorations

        rig.Target.Clear();
        rig.Presenter.Resync();
        rig.Presenter.Present(rig.Simulation.World);

        Assert.True(created > 1);
        Assert.Equal(created, rig.Target.ObjectCreates);
    }
}
