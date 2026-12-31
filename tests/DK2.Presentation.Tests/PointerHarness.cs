// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation.Tests;

/// <summary>
/// A test host that enters at the pointer (Q965): a frame's press goes through <see cref="WorldPointerInput"/> as the Godot
/// adapter's does, and what lies under the pointer is decided by the shared pick (<see cref="WorldPointerPick"/>,
/// <see cref="WorldHoverPicker"/>, <see cref="HoverPickRules"/>) over the things <see cref="WorldView"/> draws. The camera
/// looks straight down at the pointer's map point; each drawn thing is a box standing at its drawn position on the floor,
/// in place of the adapter's meshes. Commands land in <see cref="Pending"/>.
/// </summary>
internal sealed class PointerHarness : IWorldPointerHost, IHudPressHost, IHoverPickScene
{
    private const float EyeHeight = 50f, CreatureHalfWidth = .3f, CreatureHeight = 1f, ObjectHalfWidth = .2f, ObjectHeight = .5f,
        StructureHalfWidth = .45f, StructureHeight = 1f;
    private static readonly Vector3 Down = new Vector3(0, -1, 0);

    private readonly WorldPointerPick _pick;
    private readonly ClassicHudControls _controls = new ClassicHudControls();
    private Vector2 _pointer;

    public PointerHarness(GameDatabase database, WorldState world, PlayerId viewer)
    {
        Database = database;
        World = world;
        Viewer = viewer;
        View = new WorldView(database, viewer);
        _pick = new WorldPointerPick(View);
        Input.RubberBandLimit = PlacementCursor.RubberBandLimit(database);
        Panel = new BottomPanelView(database, viewer, (_, name) => name);
        var pickups = new PickupFlow(View, null);
        var query = new CreatureQueryView(database, _ => "", viewer, new NoNames());
        var presses = new HudPressRouter(_controls, Tools, Input, query, new CreatureOverview(database, viewer, (_, name) => name),
            Panel, pickups, viewer, this);
        Clicks = new WorldClickCommands(Tools, Input, query, Panel, viewer, this, () => CastRefused);
        Pointer = new WorldPointerInput(Input, Tools, presses, Clicks, pickups, View, null, null, null, this);
    }

    public GameDatabase Database { get; }
    public WorldState World { get; }
    public PlayerId Viewer { get; }
    public WorldView View { get; }
    public HudToolState Tools { get; } = new HudToolState();
    public PlayerInputTranslator Input { get; } = new PlayerInputTranslator();
    public BottomPanelView Panel { get; }
    public WorldClickCommands Clicks { get; }
    public WorldPointerInput Pointer { get; }
    public List<PlayerCommand> Pending { get; } = [];
    /// <summary>The HUD clock; each frame adds <see cref="FrameMilliseconds"/>.</summary>
    public long Clock { get; set; } = 1000;
    public const int FrameMilliseconds = 20;
    /// <summary>The camera ray's direction in place of straight down; a level ray meets no tile's top plane.</summary>
    public Vector3? RayDirection { get; set; }
    /// <summary>What the cursor would say of the hovered cast.</summary>
    public bool CastRefused { get; set; }

    /// <summary>Points at map point (<paramref name="x"/>, <paramref name="y"/>) in tiles, x east and y south.</summary>
    public void PointAt(float x, float y)
    {
        _pointer = new Vector2(x, y);
    }

    /// <summary>Points at <paramref name="tile"/>'s centre.</summary>
    public void PointAt(TilePos tile)
    {
        PointAt(tile.X + .5f, tile.Y + .5f);
    }

    /// <summary>Points where a creature, object or decoration is drawn (12.12 fixed point).</summary>
    public void PointAtDrawn(int posX, int posY)
    {
        PointAt(posX / (float)Fp32.One, posY / (float)Fp32.One);
    }

    /// <summary>What the pointer hovers now, as a frame's hover would ask it.</summary>
    public WorldHoverHit Hover()
    {
        return PointerTileAt() is TilePos tile ? ((IWorldClickHost)this).Hover(tile) : default;
    }

    /// <summary>One frame with these button edges: the frame's hover, then its input, as the adapter orders them. Returns the
    /// commands it posted.</summary>
    public List<PlayerCommand> Frame(bool primary = false, bool secondary = false, bool primaryUp = false, bool secondaryUp = false)
    {
        Clock += FrameMilliseconds;
        Hover();
        int before = Pending.Count;
        Pointer.Queue(new WorldPointerFrame(Viewer, true, false, false, new HudPress(primary, secondary), primaryUp, secondaryUp, Clock),
            World, Database, Pending);
        return Pending.GetRange(before, Pending.Count - before);
    }

    /// <summary>A left click: press and release in one frame.</summary>
    public List<PlayerCommand> Click()
    {
        return Frame(primary: true, primaryUp: true);
    }

    /// <summary>A right press.</summary>
    public List<PlayerCommand> RightClick()
    {
        return Frame(secondary: true, secondaryUp: true);
    }

    private TilePos? PointerTileAt()
    {
        var tile = new TilePos((int)MathF.Floor(_pointer.X), (int)MathF.Floor(_pointer.Y));
        return World.Contains(tile) ? tile : null;
    }

    private Vector3 Eye
    {
        get
        {
            return new Vector3(_pointer.X, EyeHeight, -_pointer.Y);
        }
    }

    bool IWorldClickHost.PointerOverHud()
    {
        return false;
    }

    TilePos? IWorldClickHost.PointerTile()
    {
        return PointerTileAt();
    }

    TilePos? IWorldPointerHost.DragTile()
    {
        return PointerTileAt();
    }

    WorldHoverHit IWorldClickHost.Hover(TilePos tile)
    {
        Vector3 direction = RayDirection ?? Down;
        var input = new WorldPointerPickInput(tile, new HoverPickRay(Eye, direction, direction), false, null,
            HandHoverMemory.ToolRemembers(Tools, Input), Clock);
        return _pick.Resolve(World, Database, Viewer, input, this);
    }

    void IWorldClickHost.FollowQueriedCreature()
    {
    }

    bool IWorldPointerHost.MinimapPress(in HudPress press)
    {
        return false;
    }

    /// <summary>The pointer's point on the tile's map coordinates, as the adapter's
    /// <see cref="IWorldClickHost.PointerPosition"/> would give it, or null off the tile.</summary>
    public FpPosition2? PointerPosition(TilePos tile)
    {
        var at = new FpPosition2(new Fp32((int)MathF.Floor(_pointer.X * Fp32.One)), new Fp32((int)MathF.Floor(_pointer.Y * Fp32.One)));
        return at.Tile == tile ? at : null;
    }

    Dk2Angle IWorldPointerHost.ViewHeading()
    {
        return new Dk2Angle(0);
    }

    // The adapter's WorldScene.PickHoverEntity over boxes at the drawn positions.
    WorldHoverHit IHoverPickScene.PickHoverEntity(WorldHoverPicker picker, Vector3 origin, Vector3 direction)
    {
        foreach (CreatureView creature in View.Creatures(World))
        {
            Offer(picker, new WorldHoverHit(WorldHoverKind.Creature, creature.Tile, creature.Id), creature.PosX, creature.PosY,
                CreatureHalfWidth, CreatureHeight, origin, direction);
        }

        foreach (ObjectView thing in View.Objects(World).Concat(View.Decorations(World)))
        {
            if (WorldHoverPicker.OffersObject(thing.Id, thing.ObjectTypeId))
            {
                Offer(picker, new WorldHoverHit(WorldHoverKind.Object, thing.Tile, thing.Id), thing.PosX, thing.PosY,
                    ObjectHalfWidth, ObjectHeight, origin, direction);
            }
        }

        foreach (StructureView structure in View.Structures(World))
        {
            Offer(picker, WorldHoverPicker.StructureHit(structure.Id, structure.Tile), structure.PosX, structure.PosY,
                StructureHalfWidth, StructureHeight, origin, direction);
        }

        if (picker.TryRenderedResult(out WorldHoverHit rendered))
        {
            return rendered;
        }

        foreach (CreatureView creature in View.Creatures(World))
        {
            if (picker.SweepsCreature(creature.Tile))
            {
                picker.AddSweepCreature(creature.Id, creature.Tile, Floor(creature.PosX, creature.PosY));
            }
        }

        foreach (ObjectView thing in View.Objects(World).Concat(View.Decorations(World)))
        {
            if (picker.SweepsObject(thing.Id, thing.ObjectTypeId, thing.Tile))
            {
                picker.AddSweepObject(thing.Id, thing.Tile, Floor(thing.PosX, thing.PosY));
            }
        }

        return picker.SweepResult();
    }

    private static Vector3 Floor(int posX, int posY)
    {
        return new Vector3(posX / (float)Fp32.One, TileHeights.Open, -posY / (float)Fp32.One);
    }

    private static void Offer(WorldHoverPicker picker, WorldHoverHit candidate, int posX, int posY, float halfWidth, float height,
        Vector3 origin, Vector3 direction)
    {
        Vector3 foot = Floor(posX, posY);
        var bounds = new PickBox(new Vector3(foot.X - halfWidth, foot.Y, foot.Z - halfWidth),
            new Vector3(foot.X + halfWidth, foot.Y + height, foot.Z + halfWidth));
        if (picker.TryAdmit(candidate, bounds, null, out HoverPickProbe probe))
        {
            // The pointer over the box is over its mesh: the box's entry stands in for the nearest triangle.
            picker.Offer(candidate, probe, bounds.RayEntry(origin, direction));
        }
    }

    void IHudPressHost.ApplyHudAction(ClassicHudAction action)
    {
        _controls.Apply(action);
    }

    void IHudPressHost.GoToFullMapTile()
    {
    }

    void IHudPressHost.PollGameOptionsKeyboard()
    {
    }

    ClassicOptionsAction IHudPressHost.OptionsActionAtPointer()
    {
        return ClassicOptionsAction.None;
    }

    void IHudPressHost.RefreshSaves()
    {
    }

    void IHudPressHost.StartSession(ClassicSessionAction session)
    {
    }

    bool IHudPressHost.TryPressOverview(in HudPress press, out CreatureOverviewRequest request)
    {
        request = default;
        return false;
    }

    void IHudPressHost.FocusCreature(FpPosition3 position)
    {
    }

    ClassicHudAction IHudPressHost.PressMinimap(in HudPress press)
    {
        return ClassicHudAction.None;
    }

    bool IHudPressHost.OverQueryTick()
    {
        return false;
    }

    KeeperResourceKind IHudPressHost.ResourceAtPointer()
    {
        return KeeperResourceKind.None;
    }

    private sealed class NoNames : IClassicCreatureNames
    {
        public string Name(CreatureNameIndex index)
        {
            return "";
        }

        public string BloodGroup(CreatureBloodGroupIndex index)
        {
            return "";
        }
    }
}
