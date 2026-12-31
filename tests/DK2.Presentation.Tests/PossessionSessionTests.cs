// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Data.Settings;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Steering;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The possessing client a host drives with its input (possession-client.md, ADR-0805).</summary>
public sealed class PossessionSessionTests
{
    [InstallFact]
    public void ObjectDeathRequestRunsTheSharedDeathMoveAndHoldWithoutABody()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        Assert.False(rig.Session.RequestObjectDeathView(rig.World, rig.Clock));
        rig.Frame(PossessionFlight.BetweenClasses);
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        Assert.True(rig.Session.RequestObjectDeathView(rig.World, rig.Clock));
        Assert.Equal(new HudVisibility(false, false), PossessionHud.OrdinaryVisibility(new HudVisibility(true, true), rig.Session));
        Assert.False(PossessionHighlight.TransitionPointerFeedback(rig.Session, new HudVisibility(true, true)));
        Assert.Equal(0, rig.Session.HiddenCreatureId);
        Assert.Equal(200, rig.Session.Flight.Target.Roll);
        Assert.Equal(400, rig.Session.Flight.Target.Pitch);
        rig.Frame(PossessionSession.DeathMove);
        Assert.True(rig.Session.SettledPossessionCamera);
        rig.Frame(PossessionSession.DeathHold + 1);
        Assert.True(rig.Session.Flight.Active);
        Assert.Equal(new HudVisibility(false, false), PossessionHud.OrdinaryVisibility(new HudVisibility(true, true), rig.Session));
        Assert.False(PossessionHighlight.TransitionPointerFeedback(rig.Session, new HudVisibility(true, true)));
    }

    [InstallFact]
    public void APossessedChickensViewRidesOnTheBirdBetweenItsTurns()
    {
        (Rig rig, ObjectState bird) = Chicken();
        int eye = rig.Database.ObjectById(HatcheryRules.ChickenObjectId)!.Height.Raw;
        Assert.True(eye > 0);

        Assert.True(rig.Frame().Entered);
        Assert.True(rig.Session.Possessing);
        Assert.Equal(0, rig.Session.HiddenObjectId);
        Assert.Equal((bird.PosX, bird.PosY, bird.Heading & 0x7FF, PossessionView.Horizon), (rig.Session.Flight.Target.X,
            rig.Session.Flight.Target.Y, rig.Session.Flight.Target.Yaw, rig.Session.Flight.Target.Pitch));
        Assert.Equal(FloorHeightRules.At(rig.World, rig.Database, bird.PosX, bird.PosY) + eye, rig.Session.Flight.Target.Z);
        rig.Frame(secondary: true);
        Assert.Empty(rig.Commands);
        rig.Session.Follow(Drawn(bird.Id, 0, 0x7F0), 1f);
        Assert.Equal(bird.PosX, rig.Session.View.X);   // the move in has not landed

        Assert.False(rig.Frame(PossessionFlight.BetweenClasses).Entered);
        Assert.Equal((bird.Id, 0), (rig.Session.HiddenObjectId, rig.Session.HiddenCreatureId));
        rig.Session.Follow(Drawn(bird.Id + 1, 0, 0), 1f);
        Assert.Equal(bird.PosX, rig.Session.View.X);
        rig.Session.Follow(Drawn(bird.Id, 0x7F0, 0x10), 0.25f);
        Assert.Equal((0x5400, 0x6400, 0x1100 + eye, 0x7F8),
            (rig.Session.View.X, rig.Session.View.Y, rig.Session.View.Z, rig.Session.View.Yaw));

        // No key, look or pose is the bird's; the right button leaves.
        rig.Frame(pointer: new Vector2(50, 50), held: [GameAction.ScrollUp, GameAction.Fire, GameAction.Melee]);
        Assert.Empty(rig.Commands);
        Assert.Null(rig.Session.TurnPose(Viewer));
        Assert.Equal((0x5400, 0x6400), (rig.Session.View.X, rig.Session.View.Y));
        rig.Frame(allowed: false, secondary: true);
        Assert.Empty(rig.Commands);
        rig.Frame(secondary: true);
        Assert.IsType<LeavePossessionCommand>(Assert.Single(rig.Commands));

        static ObjectView Drawn(int id, int previousHeading, int heading)
        {
            return new ObjectView(id, HatcheryRules.ChickenObjectId, Viewer, default, default, 0, 0x6000, 0x7000, 0x1400, heading, 0x1000,
                previousPosX: new Fp32(0x5000), previousPosY: new Fp32(0x6000), previousHeading: previousHeading,
                previousHeight: 0x1000);
        }
    }

    [InstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChickenLetGoGivesTheCameraBack_AndOneThatIsGoneTheDeathView(bool gone)
    {
        (Rig rig, ObjectState bird) = Chicken();
        rig.Frame();
        rig.Frame(PossessionFlight.BetweenClasses);

        if (gone)
        {
            rig.World.RemoveObject(bird.Id);
        }
        else
        {
            rig.World.Player(Viewer).PossessedObjectId = 0;
        }

        PossessionUpdate update = rig.Frame();
        Assert.True(update.Ended);
        Assert.False(rig.Session.Possessing);
        Assert.Equal(0, rig.Session.HiddenObjectId);
        Assert.True(rig.Session.CameraHeld);
        Assert.Equal(gone, update.OrdinaryFocus is null);
        Assert.Equal(gone, rig.Session.Flight.Target.Roll == 200);
        rig.Frame(PossessionFlight.BetweenClasses);
        Assert.Equal(gone, rig.Session.CameraHeld);
    }

    [InstallFact]
    public void AChickenGoneBeforeTheViewLandsGivesTheCameraBack()
    {
        (Rig rig, ObjectState bird) = Chicken();
        rig.Frame();
        rig.World.RemoveObject(bird.Id);

        Assert.NotNull(rig.Frame().OrdinaryFocus);
        Assert.False(rig.Session.Possessing);
    }

    private static (Rig, ObjectState) Chicken()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        rig.Me.Possessed = false;
        ObjectState bird = rig.World.SpawnObject(rig.Database, HatcheryRules.ChickenObjectId, Viewer, rig.World.TileIndex(rig.Me.Tile));
        bird.Heading = 0x123;
        rig.World.Player(Viewer).PossessedObjectId = bird.Id;
        return (rig, bird);
    }

    [InstallFact]
    public void AReplacementWorldWithTheSameCreatureIdRebindsColourEvents()
    {
        Rig rig = Level1(withOrdinaryCamera: false);
        rig.Frame();
        rig.Frame(256);
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureState previous = rig.Me;
        rig.World = WorldState.CopyOf(rig.World);
        rig.Me = rig.World.CreatureById(previous.Id)!;
        Assert.NotSame(previous, rig.Me);
        Assert.False(rig.Frame().Entered);
        CreatureDef definition = database.CreatureById(rig.Me.CreatureTypeId);
        CreatureHealthRules.Apply(database, definition, rig.Me, -10, 0);
        CreatureHealthRules.Apply(database, definition, rig.Me, 10, 0);
        rig.Frame();
        rig.Frame(125);
        Assert.Equal(65535, rig.Session.Colours.Change.Current[128]);
        rig.Frame(250);
        CreatureHealthRules.Apply(database, definition, previous, -10, 0);
        rig.Frame();
        rig.Frame(125);
        Assert.Equal(32767, rig.Session.Colours.Change.Current[128]);
    }
    [InstallFact]
    public void AHitTruncatedToZeroStillFlashesRed()
    {
        Rig rig = Level1(withOrdinaryCamera: false);
        rig.Frame();
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        int before = rig.Me.Health;
        int landed = DK2.Simulation.Combat.StatusEffectRules.Hurt(rig.World, db,
            db.CreatureById(rig.Me.CreatureTypeId), rig.Me, 1, 0);
        Assert.Equal(0, landed);
        Assert.Equal(before, rig.Me.Health);
        rig.Frame();
        rig.Frame(125);
        Assert.Equal(65535, rig.Session.Colours.Change.Current[128]);
    }

    [InstallFact]
    public void SessionFeedsDamageThawAndLeaveToTheColourDriver()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        rig.Frame(1744);
        Assert.True(rig.Session.Colours.Change.Running);
        rig.Frame(256);
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        CreatureDef definition = database.CreatureById(rig.Me.CreatureTypeId);
        // Both changes happen between presentation frames: net-health polling would miss the flash.
        CreatureHealthRules.Apply(database, definition, rig.Me, -10, 0);
        CreatureHealthRules.Apply(database, definition, rig.Me, 10, 0);
        rig.Frame();
        rig.Frame(125);
        Assert.Equal(65535, rig.Session.Colours.Change.Current[128]);
        rig.Frame(250);
        Assert.Equal(32767, rig.Session.Colours.Change.Current[128]);
        rig.Me.FrozenTicks = 1;
        var simulation = new GameSimulation(database, rig.World, 1,
            [new DK2.Simulation.Systems.CreatureStatusSystem()]);
        simulation.Tick();
        Assert.Equal(0, rig.Me.FrozenTicks);
        // A second freeze before the frame must not erase the thaw notification.
        rig.Me.FrozenTicks = 1;
        rig.Frame();
        Assert.True(rig.Session.Colours.Change.Running);
        rig.Frame(500);
        Assert.False(rig.Session.Colours.Change.Running);
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        rig.Me.Possessed = false;
        rig.Frame();
        Assert.True(rig.Session.Colours.Change.Running);
        rig.Frame(256);
        Assert.False(rig.Session.Colours.Change.Running);
    }
    [InstallFact]
    public void ColourSubscriptionChangesNoHashAndResetStopsObserving()
    {
        Rig rig = Level1(withOrdinaryCamera: false);
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var simulation = new GameSimulation(database, rig.World, 1, []);
        ulong before = simulation.StateHash();
        rig.Frame();
        Assert.Equal(before, simulation.StateHash());
        rig.Session.Reset();
        CreatureHealthRules.Apply(database, database.CreatureById(rig.Me.CreatureTypeId), rig.Me, -1, 0);
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        rig.Frame(3000);
        Assert.NotEqual(65535, rig.Session.Colours.Change.Current[128]);
    }
    private static readonly PlayerId Viewer = new PlayerId(3);
    private static readonly CameraViewport Screen = new CameraViewport(1920, 1920, 1080);

    private sealed class Rig
    {
        public required WorldState World;
        public required CreatureState Me;
        public required PossessionSession Session;
        public required GameDatabase Database;
        public ClassicCamera? Ordinary;
        public Vector3 Focus = new Vector3(4.5f, 1, -4.5f);
        public readonly List<PlayerCommand> Commands = [];
        public readonly List<SoundRequest> Sounds = [];
        public long Clock = 1000;

        public PossessionUpdate Frame(int milliseconds = 20, bool allowed = true, bool primary = false, bool secondary = false,
            Vector2 pointer = default, params GameAction[] held)
        {
            Clock += milliseconds;
            var keys = new GameBindingInput(new GameSettings(), KeyModifiers.None,
                code => held.Any(action => DefaultKeyBindings.Get(action).ScanCode == code), _ => false);
            PossessionUpdate update = Session.Update(World, Viewer,
                new PossessionInput(allowed, Clock, milliseconds, pointer, primary, secondary, keys, 10, false),
                Ordinary, Focus, Commands, Sounds);
            if (update.OrdinaryFocus is Vector3 focus)
            {
                Focus = focus;
            }

            return update;
        }
    }

    /// <param name="levelFlags">The LEVEL flag word in place of Level1's own, which has bit 2 set.</param>
    private static Rig Level1(bool withOrdinaryCamera, ushort? levelFlags = null, string creature = "Goblin", bool fogOfWar = false)
    {
        LevelDef level = GameDatabaseLoader.LoadCampaignLevel(Dk2InstallGate.Path, "Level1")!;
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path).ForLevel(null, level with { Flags = levelFlags ?? level.Flags });
        var world = WorldState.FromMap(db, GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level1")!,
            [1, 3, 4], fogOfWarEnabled: fogOfWar);
        // A plain open tile with plain open ground on all four sides.
        TilePos open = default;
        for (int y = 2; y < world.Height - 2 && open == default; y++)
        {
            for (int x = 2; x < world.Width - 2; x++)
            {
                if (Plain(x, y) && Plain(x - 1, y) && Plain(x + 1, y) && Plain(x, y - 1) && Plain(x, y + 1))
                {
                    open = new TilePos(x, y);
                    break;
                }
            }
        }

        byte type = db.Creatures.Values.First(c => c.Name == creature).CreatureId;
        CreatureState me = world.SpawnCreature(db, type, Viewer, open);
        me.Body.Radius = SteeringMover.CrowdWordOf(db.CreatureById(type).FootprintRadius.Raw);
        WorldSteering.SyncBody(me);
        me.Possessed = true;
        world.Player(Viewer).PossessedCreatureId = me.Id;
        IReadOnlyList<CameraThing> presets = GameDatabaseLoader.LoadCameraPresets(Dk2InstallGate.Path, null);
        return new Rig
        {
            World = world, Me = me, Database = db,
            Session = new PossessionSession(db, presets.FirstOrDefault(c => c.CameraId == PossessionCamera.PresetId)),
            Ordinary = withOrdinaryCamera ? new ClassicCamera(presets.First(c => c.CameraId == 3)) { ReferenceScreenWidth = 1600 } : null,
        };

        bool Plain(int x, int y)
        {
            TerrainDef terrain = db.TerrainById(world.Tile(x, y).TerrainId);
            return !terrain.IsSolid && !terrain.IsWater && !terrain.IsLava && db.RoomByTerrain(world.Tile(x, y).TerrainId) is null;
        }
    }

    /// <summary>The ability keys (0x00405A7F, 0x00405AF3) and Pick Lock (0x00405969), from the key to the world: each
    /// press is read through the player's bindings and its command run by the simulation; hypnosis stops at the command
    /// its next Fire posts (Q1559).</summary>
    private static void Press(Rig rig, params GameAction[] keys)
    {
        rig.Commands.Clear();
        rig.Frame(held: keys);
        new GameSimulation(rig.Database, rig.World, 1, [new DK2.Simulation.Systems.PossessionSystem()])
            .Tick(new InputFrame([.. rig.Commands]));
        rig.Frame();
    }

    [InstallFact]
    public void TheAbilityKeyTurnsAPossessedVampireIntoItsFlightFormAndBack()
    {
        Rig rig = Level1(withOrdinaryCamera: false, creature: "Vampire");
        rig.Frame();

        Press(rig, GameAction.PrimaryAbility);
        Assert.True(rig.Me.PossessionFlightForm);
        Press(rig, GameAction.PrimaryAbility);
        Assert.False(rig.Me.PossessionFlightForm);
    }

    /// <summary>Q1504: the gold of a store under the melee aim is what the highlight names.</summary>
    [InstallFact]
    public void AStoresPileInReachIsHighlighted()
    {
        Rig rig = Level1(withOrdinaryCamera: false);
        int tile = rig.World.TileIndex(rig.Me.Tile);
        rig.World.TileAtIndex(tile).GoldHeld = 200;
        rig.Me.PosX -= (int)(((long)TrapRules.Sine((ushort)rig.Me.Heading) * 1000) >> 16);
        rig.Me.PosY += (int)(((long)TrapRules.Cosine((ushort)rig.Me.Heading) * 1000) >> 16);
        rig.Frame();
        rig.Frame();
        WorldHoverHit? hit = new PossessionHighlight().Capture(rig.World, rig.Database, Viewer, rig.Session);
        Assert.Equal((WorldHoverKind.Object, WorldView.StorePileOn(tile)), (hit!.Value.Kind, hit.Value.EntityId));
    }

    /// <summary>Q2241: the ability key only readies the throw; each Fire then takes the Imp up and throws it.</summary>
    [InstallFact]
    public void TheAbilityKeyReadiesABileDemonsThrow_AndFireTakesUpAnImpAndThrowsIt()
    {
        Rig rig = Level1(withOrdinaryCamera: false, creature: "Bile Demon");
        CreatureState imp = rig.World.SpawnCreature(rig.Database, 1, Viewer, rig.Me.Tile);
        rig.Frame();
        var yaw = new Dk2Angle((ushort)rig.Me.Heading);
        imp.PosX = rig.Me.PosX + (int)(((long)TrapRules.Sine(yaw.Value) * 1500) >> 16);
        imp.PosY = rig.Me.PosY - (int)(((long)TrapRules.Cosine(yaw.Value) * 1500) >> 16);

        Press(rig, GameAction.PrimaryAbility);
        Assert.Equal(0, rig.World.Player(Viewer).PossessionCarriedId);
        Fire();
        Assert.Equal(imp.Id, rig.World.Player(Viewer).PossessionCarriedId);
        rig.Frame(milliseconds: 2000);
        Fire();
        Assert.Equal(0, rig.World.Player(Viewer).PossessionCarriedId);
        Assert.True(imp.PossessionThrown);

        void Fire()
        {
            rig.Commands.Clear();
            rig.Frame(primary: true);
            Assert.Single(rig.Commands.OfType<CarryPossessedCommand>());
            new GameSimulation(rig.Database, rig.World, 1, [new DK2.Simulation.Systems.PossessionSystem()])
                .Tick(new InputFrame([.. rig.Commands]));
            rig.Frame();
        }
    }

    [InstallFact]
    public void TheAbilityKeyStartsAPossessedMonksPrayer()
    {
        Rig rig = Level1(withOrdinaryCamera: false, creature: "Monk");
        rig.Frame();

        Press(rig, GameAction.PrimaryAbility);

        Assert.True(rig.Me.PossessionPraying);
    }

    [InstallFact]
    public void TheAbilityKeyFrightensTheEnemyInFrontOfAPossessedMaiden()
    {
        Rig rig = Level1(withOrdinaryCamera: false, creature: "Maiden Of The Nest");
        byte goblin = rig.Database.Creatures.Values.First(c => c.Name == "Goblin").CreatureId;
        TilePos at = rig.Me.Tile;
        List<CreatureState> enemies = [];
        foreach ((int x, int y) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            enemies.Add(rig.World.SpawnCreature(rig.Database, goblin, new PlayerId(4), new TilePos(at.X + x, at.Y + y)));
        }

        rig.Frame();
        Press(rig, GameAction.PrimaryAbility);

        Assert.Single(enemies, enemy => enemy.PossessionFearTicks > 0);
    }

    [InstallFact]
    public void TheSecondAbilityKeyArmsAPossessedVampiresHypnosisForItsNextFire()
    {
        Rig rig = Level1(withOrdinaryCamera: false, creature: "Vampire");
        rig.Frame();

        rig.Frame(held: [GameAction.SecondaryAbility]);
        rig.Commands.Clear();
        rig.Frame(primary: true);

        Assert.IsType<HypnotiseCommand>(Assert.Single(rig.Commands));
    }

    [InstallFact]
    public void ThePickLockKeyOpensThePrisonThePossessedCreatureStandsIn()
    {
        Rig rig = Level1(withOrdinaryCamera: false);
        for (int y = -1; y <= 1; y++)
        {
            for (int x = -1; x <= 1; x++)
            {
                RoomRules.Place(rig.Database, ref rig.World.Tile(rig.Me.Tile.X + x, rig.Me.Tile.Y + y), rig.Database.Room(RoomTypeId.Prison), 4);
            }
        }

        rig.Frame();
        Press(rig, GameAction.PickLock);

        RoomInstance prison = RoomIndex.RoomAt(rig.World, rig.Database, rig.World.TileIndex(rig.Me.Tile))!;
        Assert.Equal(JailBreakRules.Activated | JailBreakRules.Open | JailBreakRules.Broken, JailBreakRules.DoorOf(rig.World, prison));
    }

    /// <summary>The camera's height stays in its preset's clip box (0x00449B30), 4096 to 8191 in the shipped preset 2: a
    /// flier that looks up and flies forward stops there (Q2341).</summary>
    [InstallFact]
    public void AFlierClimbsNoHigherThanThePresetsClipBox()
    {
        Rig rig = Level1(withOrdinaryCamera: false, creature: "Firefly");
        rig.Frame();
        rig.Frame();
        rig.Frame(pointer: new Vector2(0, -4000));
        Assert.NotEqual(PossessionView.Horizon, rig.Session.View.Pitch);
        int highest = 0, lowest = int.MaxValue;
        for (int i = 0; i < 400; i++)
        {
            rig.Frame(50, held: [i % 80 < 40 ? GameAction.ScrollUp : GameAction.ScrollDown, GameAction.Run]);
            highest = Math.Max(highest, rig.Session.View.Z);
            lowest = Math.Min(lowest, rig.Session.View.Z);
        }

        Assert.Equal(8191, highest);
        Assert.True(lowest >= 4096);
    }

    [InstallFact]
    public void TheMoveInHoldsTheStepThePoseAndTheModelUntilItLands_StronglyInferredFromBinary()
    {
        Rig rig = Level1(withOrdinaryCamera: true);

        PossessionUpdate first = rig.Frame();

        Assert.True(first.Entered);
        Assert.True(rig.Session.CameraHeld);
        Assert.True(PossessionScene.RoofShown(rig.Session));
        Assert.False(rig.Session.SettledPossessionCamera);
        Assert.True(rig.Session.PointerLockWanted);
        Assert.Equal(0, rig.Session.HiddenCreatureId);
        Assert.Null(rig.Session.TurnPose(Viewer));
        Assert.True(rig.Session.TryCamera(rig.Ordinary, Screen, out ClassicCameraPose start));
        Assert.Equal(rig.Ordinary!.Pose(rig.Focus, Screen), start);

        int x = rig.Session.View.X;
        rig.Frame(1000, held: [GameAction.ScrollUp, GameAction.Fire]);
        Assert.Equal(x, rig.Session.View.X);
        Assert.Empty(rig.Commands);

        rig.Frame(1000, held: [GameAction.Fire]);

        Assert.False(rig.Session.Flight.Active);
        Assert.True(rig.Session.SettledPossessionCamera);
        Assert.Equal(12f, rig.Session.PossessionViewDistance);
        Assert.Equal(rig.Me.Id, rig.Session.HiddenCreatureId);
        Assert.IsType<MovePossessedCreatureCommand>(rig.Session.TurnPose(Viewer));
        Assert.True(rig.Session.TryCamera(rig.Ordinary, Screen, out ClassicCameraPose eye));
        Assert.True(Vector3.Distance(PossessionCamera.Pose(rig.Session.View).Position, eye.Position) < 1e-5f);
        Assert.Equal(0f, eye.ProjectionCentreShift);
        // Fire was held through the landing: it is not a press.
        rig.Frame(held: [GameAction.Fire]);
        Assert.Empty(rig.Commands);
    }

    /// <summary>The camera mode turns 2 as the move in lands (0x0044BE7B) and leaves 2 as the move out starts (0x0044B234),
    /// when Space leaves a level played on again (0x00405309, Q1902).</summary>
    [InstallFact]
    public void TheFirstPersonModeLastsFromTheLandingToTheMoveOut()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        Assert.False(rig.Session.FirstPersonMode);
        rig.Frame(3000);
        rig.Frame();
        Assert.True(rig.Session.FirstPersonMode);

        rig.Me.Possessed = false;
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        rig.Frame();
        Assert.True(rig.Session.Flight.Active);
        Assert.False(rig.Session.FirstPersonMode);
    }

    /// <summary>The Hand's light goes with the eye in first person (0x0043B9F3-0x0043BD71): over the camera's point at height
    /// 0x1200, white on explored ground only; before the landing and after the move out starts it is the pick's again.</summary>
    [InstallFact]
    public void TheHandsLightGoesWithTheEyeInFirstPerson()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        Assert.False(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, rig.Session, false, out _));
        rig.Frame(3000);
        rig.Frame();
        rig.World.Tile(rig.Me.Tile).SetExploredBy(Viewer);
        Assert.True(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, rig.Session, false, out ClassicPointLight? light));
        Assert.Equal(new Vector3(rig.Session.View.X / 4096f, 0x1200 / 4096f, -rig.Session.View.Y / 4096f), light!.Value.Position);
        Assert.Equal((511 / 255f, 255 / 128f, 1.75f), (light.Value.Colour.X, light.Value.Intensity, light.Value.Radius));

        Vector3 before = light.Value.Position;
        for (int i = 0; i < 20; i++)
        {
            rig.Frame(held: [GameAction.ScrollUp]);
        }

        Assert.True(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, rig.Session, false, out light));
        Assert.Equal(rig.Session.View.X / 4096f, light!.Value.Position.X);
        Assert.NotEqual(before, light.Value.Position);

        rig.Me.Possessed = false;
        rig.World.Player(Viewer).PossessedCreatureId = 0;
        rig.Frame();
        Assert.False(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, rig.Session, false, out _));
        Assert.False(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, null, false, out _));
    }

    /// <summary>Over ground the viewer has not explored the eye carries no light, and the pick's does not come back (0x0043BF31).</summary>
    [InstallFact]
    public void TheEyesLightIsBlackOverUnexploredGround()
    {
        Rig rig = Level1(withOrdinaryCamera: true, fogOfWar: true);
        rig.Frame();
        rig.Frame(3000);
        rig.Frame();
        Assert.True(rig.Session.FirstPersonMode);
        rig.World.Tile(rig.Me.Tile).SetExploredBy(Viewer);
        Assert.True(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, rig.Session, false, out ClassicPointLight? light));
        Assert.NotNull(light);
        rig.World.Tile(rig.Me.Tile).ClearExploredBy(Viewer);
        Assert.True(HoverCursorResolver.TryFirstPersonLight(rig.World, Viewer, rig.Session, false, out light));
        Assert.Null(light);
    }

    [InstallFact]
    public void WithoutAnOrdinaryCameraTheViewCutsAndTheKeysAct()
    {
        Rig rig = Level1(withOrdinaryCamera: false);

        rig.Frame();

        Assert.Equal(rig.Me.Id, rig.Session.HiddenCreatureId);
        Assert.True(rig.Session.TryCamera(null, Screen, out ClassicCameraPose eye));
        Assert.True(Vector3.Distance(PossessionCamera.Forward(rig.Session.View.Yaw, PossessionView.Horizon), eye.Forward) < 1e-5f);
        Assert.True(Vector3.Distance(Vector3.UnitY, eye.Up) < 1e-5f);

        rig.Frame(held: [GameAction.Fire, GameAction.Run]);
        rig.Frame(held: [GameAction.Fire, GameAction.Run]);
        Assert.IsType<ActPossessedCreatureCommand>(Assert.Single(rig.Commands));

        rig.Commands.Clear();
        rig.Frame(primary: true);
        rig.Frame(secondary: true);
        Assert.Equal([typeof(ActPossessedCreatureCommand), typeof(LeavePossessionCommand)], rig.Commands.Select(c => c.GetType()));

        rig.Commands.Clear();
        rig.Frame(allowed: false, primary: true, secondary: true, held: [GameAction.Sniper]);
        Assert.Empty(rig.Commands);
        Assert.False(rig.Session.PointerLockWanted);
    }

    /// <summary>Hand_HandleSecondary (0x00408FE5-0x00408FF9): the right button's press leaves, and on a level whose flag word
    /// lacks bit 2 (global 0x006F2957 bit 0) it does nothing.</summary>
    [InstallFact]
    public void TheRightPressLeavesOnlyOnALevelWithFlagBitTwo_StronglyInferredFromBinary()
    {
        Assert.NotEqual(0, GameDatabaseLoader.LoadCampaignLevel(Dk2InstallGate.Path, "Level1")!.Flags & PossessionRules.UpkeepLevelFlag);
        Rig rig = Level1(withOrdinaryCamera: false);
        rig.Frame();
        rig.Frame(secondary: true);
        Assert.IsType<LeavePossessionCommand>(Assert.Single(rig.Commands));

        Rig gated = Level1(withOrdinaryCamera: false, levelFlags: 0);
        gated.Frame();
        gated.Frame(secondary: true);
        Assert.Empty(gated.Commands);
    }

    [InstallFact]
    public void CreepIsSentOnceAChangeAndTheLookSkipsTheFrameThePointerIsFirstHeld()
    {
        Rig rig = Level1(withOrdinaryCamera: false);

        rig.Frame(pointer: new Vector2(50, 0));
        int yaw = rig.Session.View.Yaw;
        rig.Frame(pointer: new Vector2(50, 0));
        Assert.NotEqual(yaw, rig.Session.View.Yaw);

        rig.Frame(held: [GameAction.Creep]);
        rig.Frame(held: [GameAction.Creep]);
        Assert.Equal(new SetCreepingCommand(Viewer, true), Assert.Single(rig.Commands));
    }

    /// <summary>Camera mode 11: a possessed creature that dies and leaves its body sends the camera
    /// beside it for 3000 ms with the view running down to nothing, holds 2000 ms, looks straight
    /// down and only then flies back; the body stays out of the picture until that move back.</summary>
    [InstallFact]
    public void ADeathThatLeavesItsBodyPlaysTheDeathViewBeforeFlyingBack_StronglyInferredFromBinary()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        rig.Frame(2000);
        rig.Me.Health = 0;
        rig.World.Player(Viewer).PossessedCreatureId = 0;

        PossessionUpdate ended = rig.Frame();

        Assert.True(ended.Ended);
        Assert.Null(ended.OrdinaryFocus);
        Assert.Equal(new HudVisibility(false, false), PossessionHud.OrdinaryVisibility(new HudVisibility(true, true), rig.Session));
        Assert.False(PossessionHighlight.TransitionPointerFeedback(rig.Session, new HudVisibility(true, true)));
        Assert.True(rig.Session.CameraHeld);
        Assert.True(PossessionScene.RoofShown(rig.Session));
        Assert.False(rig.Session.SettledPossessionCamera);
        Assert.Equal(rig.Me.Id, rig.Session.HiddenCreatureId);
        CameraFlightState target = rig.Session.Flight.Target;
        Assert.Equal(0, target.ViewDistance);
        Assert.InRange(target.Pitch, 0x300, 0x4FF);
        Assert.True(target.Roll is <= 0x7F or >= 0x780);
        Assert.Equal(0x1100, target.Z);
        int eye = rig.Session.Flight.Target.X - rig.Me.PosX, side = rig.Session.Flight.Target.Y - rig.Me.PosY;
        Assert.InRange(Math.Sqrt(((double)eye * eye) + ((double)side * side)), 1, 0x1000);

        rig.Frame(PossessionSession.DeathMove);
        Assert.False(rig.Session.Flight.Active);
        Assert.True(rig.Session.SettledPossessionCamera);
        Assert.Equal(0f, rig.Session.PossessionViewDistance);
        Assert.True(rig.Session.TryCamera(rig.Ordinary, Screen, out ClassicCameraPose dark));
        Assert.Equal(0f, dark.FarClipDistance);
        Assert.Equal(0f, dark.ProjectionCentreShift);

        // The hold: nothing moves, the body stays hidden, the ordinary camera is not asked for yet.
        Assert.Null(rig.Frame(PossessionSession.DeathHold).OrdinaryFocus);
        Assert.Equal(rig.Me.Id, rig.Session.HiddenCreatureId);

        PossessionUpdate back = rig.Frame();
        Assert.NotNull(back.OrdinaryFocus);
        Assert.Equal(new HudVisibility(false, false), PossessionHud.OrdinaryVisibility(new HudVisibility(true, true), rig.Session));
        Assert.False(PossessionHighlight.TransitionPointerFeedback(rig.Session, new HudVisibility(true, true)));
        Assert.False(rig.Session.SettledPossessionCamera);
        Assert.Equal(0, rig.Session.HiddenCreatureId);
        Assert.Equal(0, rig.Session.Flight.State.Pitch);
        Assert.True(rig.Session.CameraHeld);
        Assert.True(PossessionScene.RoofShown(rig.Session));

        rig.Frame(2000);
        Assert.False(rig.Session.CameraHeld);
        Assert.False(PossessionScene.RoofShown(rig.Session));
    }

    [InstallFact]
    public void ADeathDuringTheMoveInFliesStraightBack_StronglyInferredFromBinary()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        rig.Frame(500);
        rig.Me.Health = 0;
        rig.World.Player(Viewer).PossessedCreatureId = 0;

        Assert.NotNull(rig.Frame().OrdinaryFocus);
        Assert.Equal(0, rig.Session.HiddenCreatureId);
    }

    [InstallFact]
    public void AnEndedPossessionFliesBackToTheOrdinaryCameraOverTheEye_StronglyInferredFromBinary()
    {
        Rig rig = Level1(withOrdinaryCamera: true);
        rig.Frame();
        rig.Frame(2000);
        rig.World.Player(Viewer).PossessedCreatureId = 0;

        PossessionUpdate ended = rig.Frame();

        Assert.True(ended.Ended);
        Assert.Equal(new Vector3(rig.Me.PosX / 4096f, 1, -rig.Me.PosY / 4096f), ended.OrdinaryFocus);
        Assert.False(rig.Session.Possessing);
        Assert.False(rig.Session.SettledPossessionCamera);
        Assert.True(rig.Session.CameraHeld);
        Assert.Equal(new HudVisibility(true, false), PossessionHud.OrdinaryVisibility(new HudVisibility(true, true), rig.Session));
        Assert.Equal(new HudVisibility(true, false), PossessionHud.MinimapVisibility(new HudVisibility(true, true), rig.Session));
        Assert.True(PossessionHighlight.TransitionPointerFeedback(rig.Session, new HudVisibility(true, true)));
        var flowers = new StatusFlowers(GameDatabaseLoader.Load(Dk2InstallGate.Path), Viewer);
        Assert.Equal(rig.Me.Id, Assert.Single(flowers.Capture(rig.World, rig.World.CurrentTick, new CreatureQueryTarget(rig.Me.Id))).CreatureId);
        Assert.True(PossessionScene.RoofShown(rig.Session));
        Assert.False(rig.Session.PointerLockWanted);
        Assert.Equal(0, rig.Session.HiddenCreatureId);
        Assert.Null(rig.Session.TurnPose(Viewer));
        Assert.True(rig.Session.TryCamera(rig.Ordinary, Screen, out _));

        rig.Frame(2000);

        Assert.False(rig.Session.CameraHeld);
        Assert.False(PossessionScene.RoofShown(rig.Session));
        Assert.False(rig.Session.TryCamera(rig.Ordinary, Screen, out _));
        Assert.Equal((rig.Me.Heading + 4) & 0x7F8, rig.Ordinary!.State(rig.Focus).Yaw);
    }
}
