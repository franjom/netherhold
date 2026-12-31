// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>One frame's pointer, as <see cref="HoverCursorResolver.Resolve"/> needs it from the adapter.</summary>
/// <param name="Hit">The world hover, the adapter's pick (<see cref="HoverCursorResolver.FogHit"/> first); null when nothing was
/// picked: input not allowed, the pointer over the HUD or off the map, or no camera.</param>
/// <param name="Allowed">Ordinary input is on, the window focused and the pointer inside it.</param>
/// <param name="OverHud">The pointer is over the HUD (<see cref="HudPointerMap"/>), whether or not input is allowed.</param>
/// <param name="PrimaryHeld">The primary button is down, for the tag cursor's hold.</param>
/// <param name="Gold">The resource strip's gold, which prices the placement cursor.</param>
/// <param name="Milliseconds">The host's wall clock, in milliseconds.</param>
/// <param name="PointerWorld">Where the hand last pointed in the world, for the cursor's positional sounds.</param>
public readonly record struct HoverCursorInput(WorldHoverHit? Hit, bool Allowed, bool OverHud, bool PrimaryHeld, int Gold,
    long Milliseconds, FpPosition2? PointerWorld, bool Remembered = false);

/// <summary>What the pointer shows this frame: the hand's cursor, the placement cursor (cage, tool icon, price), the creature the
/// status flowers stamp as hovered, the hovered creature's sound, and whether the hit takes the Hand's red tint (and the 0x400
/// blend). <see cref="DeviceTint"/> is what is tinted in place of the hit: the Torture Chamber device a held
/// creature would go to (<see cref="HeldCreatureDeviceTint"/>), or the thing Sell would sell (<see cref="PlacementCursor.SaleThing"/>). <see cref="Dangle"/> says the hand's top thing hangs from the pointer
/// (<see cref="HeldCreatureDangle"/>). <see cref="Clip"/> numbers the request the cursor plays
/// (<see cref="HandCursorFeedback.ClipOf"/>). The adapter draws the overlay of <see cref="Placement"/> only while input is allowed.</summary>
public readonly record struct HoverFeedback(HandCursorKind Cursor, PlacementFeedback Placement, CreatureQueryTarget HoveredCreature,
    SoundRequest? HoverSound, bool Tinted, bool TintBlended, WorldHoverHit? DeviceTint = null, bool Dangle = false, int Clip = 0)
{
    /// <summary>How far right of the pointer the hover tooltip clears the hand (<see cref="HandCursor.Reach"/>); 80 with no cursor.</summary>
    public float TooltipReach
    {
        get
        {
            return Cursor == HandCursorKind.Default ? 80 : HandCursor.Reach(Cursor);
        }
    }
}

/// <summary>Resolves cursor feedback after the hover pick: from the
/// pick, the tool state and the hand, the cursor, placement, tint, hover sound and hovered creature. It also holds the cast
/// hand (<see cref="SpellCastCursor"/>) and the spell refusal that gates it (<see cref="CastPosted"/>). Picking, the hover text,
/// drawing and playing sounds stay in the adapter. Presentation only: nothing here reaches the command stream.</summary>
public sealed class HoverCursorResolver
{
    private readonly HudToolState _tools;
    private readonly PlayerInputTranslator _input;
    private readonly ClassicHudControls _controls;
    private readonly BottomPanelView _panel;
    private readonly WorldView _view;
    private readonly HandCursorFeedback _cursor;
    private readonly PlayerId _viewer;
    private readonly SpellCastCursor _spellCast = new SpellCastCursor();

    /// <param name="cursor">The hand cursor's transient states, shared with <see cref="PickupFlow"/> and the host's presses.</param>
    public HoverCursorResolver(HudToolState tools, PlayerInputTranslator input, ClassicHudControls controls, BottomPanelView panel,
        WorldView view, HandCursorFeedback cursor, PlayerId viewer)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _controls = controls ?? throw new ArgumentNullException(nameof(controls));
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _cursor = cursor ?? throw new ArgumentNullException(nameof(cursor));
        _viewer = viewer;
    }

    /// <summary>The last <see cref="Resolve"/>'s placement had No Go (before the held-icon gate), so a cast click plays no cast hand.</summary>
    public bool SpellRefused { get; private set; }

    /// <summary>The hover of an unexplored tile, under fog: the bare tile, which the adapter returns without picking; else null.</summary>
    public static WorldHoverHit? FogHit(WorldState world, PlayerId viewer, TilePos tile)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        return world.FogOfWarEnabled && !world.Tile(tile).IsExploredBy(viewer) ? new WorldHoverHit(WorldHoverKind.Tile, tile) : null;
    }

    /// <summary>Whether the objects-only key counts for the pick: no menu is modal and ordinary input is on. The pick takes
    /// objects only while this holds and the key is held with exact modifiers, which the adapter reads only then.</summary>
    public static bool ObjectsOnlyKeyCounts(HudVisibility visibility, bool modal)
    {
        return !modal && visibility.AllowOrdinaryInput;
    }

    /// <summary>The Hand's light follows the pick (0x0043B220, <see cref="ClassicPointLight.FromHand"/>).
    /// Over a thing it sits at the thing's position: the pick's output x and y are unread, and only
    /// that fits the owner's SHOT0126, where both of the Heart's stairs turn white. A door or trap
    /// takes the tile's centre. False for a tile or a vanished thing: the adapter then takes the
    /// pointer's hit on the tile's top plane (TileHeights), or the tile's centre when that misses.</summary>
    public static bool TryHandLightPoint(WorldState world, in WorldHoverHit hit, out Vector2 point)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (hit.Kind == WorldHoverKind.Creature && world.CreatureById(hit.EntityId) is CreatureState creature)
        {
            point = new Vector2(creature.PosX / (float)Fp32.One, creature.PosY / (float)Fp32.One);
        }
        else if (hit.Kind == WorldHoverKind.Object && world.ObjectById(hit.EntityId) is ObjectState thing)
        {
            point = new Vector2(thing.PosX / (float)Fp32.One, thing.PosY / (float)Fp32.One);
        }
        // A store pile stands for DK2's Gold Pile 1, a real thing there: its point, the tile centre
        // (WorldView.StorePiles places it with no offset).
        else if (hit.Kind == WorldHoverKind.Object && WorldView.IsStorePile(hit.EntityId))
        {
            int pile = WorldView.DecorationTileIndex(hit.EntityId);
            point = new Vector2(pile % world.Width + .5f, pile / world.Width + .5f);
        }
        else if (hit.Kind == WorldHoverKind.Door || hit.Kind == WorldHoverKind.Trap)
        {
            point = new Vector2(hit.Tile.X + .5f, hit.Tile.Y + .5f);
        }
        else { point = default; return false; }
        return true;
    }

    /// <summary>The Hand's light at <paramref name="point"/> (map x, y) for the hover <paramref name="hit"/>: raised over anything
    /// but a tile, black over an unexplored tile. First person has its own arm (<see cref="TryFirstPersonLight"/>); the
    /// player gates are not modelled.</summary>
    public static ClassicPointLight? HandLight(WorldState world, PlayerId viewer, in WorldHoverHit hit, Vector2 point,
        bool cheapLighting)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        bool explored = !world.FogOfWarEnabled || world.Tile(hit.Tile).IsExploredBy(viewer);
        return ClassicPointLight.FromHand(point.X, point.Y, hit.Kind != WorldHoverKind.Tile, explored, world.Width, world.Height,
            cheapLighting);
    }

    /// <summary>The Hand's light goes with the eye while the camera is in first person
    /// (<see cref="ClassicPointLight.FromFirstPerson"/>); false in any other view, where it follows the pick.</summary>
    public static bool TryFirstPersonLight(WorldState world, PlayerId viewer, PossessionSession? possession, bool cheapLighting,
        out ClassicPointLight? light)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        light = null;
        if (possession is not { FirstPersonMode: true })
        {
            return false;
        }

        float x = possession.View.X / (float)Fp32.One, y = possession.View.Y / (float)Fp32.One;
        var tile = new TilePos((int)MathF.Floor(x), (int)MathF.Floor(y));
        bool explored = !world.FogOfWarEnabled || (world.Contains(tile) && world.Tile(tile).IsExploredBy(viewer));
        light = ClassicPointLight.FromFirstPerson(x, y, explored, world.Width, world.Height, cheapLighting);
        return true;
    }

    /// <summary>A world click posted <paramref name="command"/>: a cast plays the cast hand unless the hover refused it. DK2's
    /// click runs the cursor's own permission tests and posts only a permitted cast; ours posts it and only skips the hand.</summary>
    public void CastPosted(PlayerCommand command, long milliseconds)
    {
        if (!SpellRefused && HudToolState.CastSpellId(command) is byte cast)
        {
            _spellCast.Play(cast, milliseconds);
        }
    }

    /// <summary>This frame's feedback. Advances the hand's transients (<see cref="HandCursorFeedback.Resolve"/> or
    /// <see cref="HandCursorFeedback.Advance"/>), whose sounds the host then plays or clears, and the cast hand.</summary>
    public HoverFeedback Resolve(WorldState world, GameDatabase database, INavByteGrid navigation, in HoverCursorInput frame)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        // A tag drag is tool mode 1, the hand's or begun with a room chosen (0x004080FE): it draws nothing held (0x0040CFA8).
        bool tagging = _input.ExcavationPreviewTagged != null;
        PlayerToolMode active = tagging ? PlayerToolMode.Hand : _tools.ActiveTool;
        // The ordinary Hand (mode 0) asks the hand of what it points at. A special waiting for its target, DK2's mode 5
        // with no arm of its own, counts as it here (ADR-0852). A door, a trap, Sell and Query clear that channel
        // and ask the point each frame, whatever is hovered or held (0x0040B3FB, 0x0040B52B, 0x0040B64E, 0x0040BB8C).
        bool plainHand = tagging || _tools.CageTool == HoverCageTool.Hand;
        bool digs = false;
        HandCursorKind cursor = HandCursorKind.Point;
        PlacementFeedback placement = PlacementFeedback.None;
        CreatureQueryTarget hovered = CreatureQueryTarget.None;
        SoundRequest? sound = null;
        bool tinted = false, blended = false, bar = false;
        WorldHoverHit? device = null;
        // The held thing hangs from the pointer in the ordinary Hand mode, off the GUI (0x0040CBB2..0x0040CBCA).
        bool dangle = !tagging && frame.Allowed && !frame.OverHud && plainHand && _tools.PanelChoice is null && !_controls.OptionsVisible;
        if (frame.Allowed && !frame.OverHud && frame.Hit is WorldHoverHit hit)
        {
            TilePos tile = hit.Tile;
            // Hand_UpdateHoverTarget (0x0040C290) asks the hovered own creature's sound on each refresh of a qualifying turn;
            // a creature the hover memory put back (0x0040C600) asks none.
            sound = frame.Remembered ? null : CreatureHoverSound.For(world, database, hit, _viewer);
            // What may be lifted, whether or not the hand has room (0x0040C1E0 asks no capacity).
            bool pickup = false;
            // The flower's hover stamp reads the same hover id as the tint, in any tool (0x0043B7F1).
            if (hit.Kind == WorldHoverKind.Creature)
            {
                hovered = new CreatureQueryTarget(hit.EntityId);
            }

            if (hit.Kind == WorldHoverKind.Creature && world.CreatureById(hit.EntityId) is CreatureState creature)
            {
                pickup = HandRules.HasPickupPermission(world, database, creature, _viewer);
            }
            else if (hit.Kind == WorldHoverKind.Object && world.ObjectById(hit.EntityId) is ObjectState obj)
            {
                pickup = database.ObjectById(obj.ObjectTypeId) is { IsSpecial: true } special
                    ? SpecialHover.CanUse(world, special, obj, _viewer)
                    : HandRules.ObjectMayBeLifted(database, obj)
                        && HandRules.MayReachObject(world, database, obj, _viewer);
            }
            else if (hit.Kind == WorldHoverKind.Object && WorldView.IsStorePile(hit.EntityId))
            {
                // A Treasury or Heart pile, lifted whole from its own tile (gold-hover-and-sparkle.md §4).
                TilePos pileTile = world.TilePosition(WorldView.DecorationTileIndex(hit.EntityId));
                pickup = HandRules.MayReachStoreGold(world, pileTile, _viewer)
                    && HandRules.StoreGoldMayBeLifted(world, database, pileTile);
            }
            // A Prison's Door Bar is used, not lifted: the finger, and over a held thing too (owner, DK2, 2026-12-16).
            bar = hit.Kind == WorldHoverKind.Object && WorldView.HoverDecorationType(hit.EntityId) == WorldView.PrisonDoorBarObjectId
                && HoverTint.Applies(world, database, hit, _viewer);
            bool dig = HandCursor.ShowsDig(world, database, tile, _viewer);
            digs = hit.Kind == WorldHoverKind.Tile && dig;
            if (plainHand)
            {
                cursor = HandCursor.ForHover(hit.Kind == WorldHoverKind.Tile, dig, pickup);
            }
            else if (active == PlayerToolMode.BuildRoom && digs)
            {
                // The room arm asks the pickaxe as the Hand does (0x0040B24B-0x0040B266).
                cursor = HandCursorKind.Dig;
            }
            // The hover id is tinted: own pickable creatures, own pickable or slappable objects and loose gold on own
            // land, own doors and traps. 0x0040C290 sets it in every tool mode (0x0040C076). The room, door and trap arms
            // leave it; Sell, below, puts a door or trap on the tile in its place.
            if (HoverTint.Applies(world, database, hit, _viewer))
            {
                tinted = true;
                blended = HoverTint.CoversBlended(world, hit);
            }
            // In room mode a diggable tile keeps the pickaxe and draws no icon (0x0040B210).
            if (!(active == PlayerToolMode.BuildRoom && dig))
            {
                placement = _tools.Placement(world, database, navigation, _viewer, tile, hit, frame.Gold, _input, _panel);
            }
            // Mode 8: a permitted spell that targets a thing publishes a creature to the same red hover pass and nothing for
            // anything else (0x0040BA44); a refused one and a place spell leave the hover id.
            if (_tools.SpellArmed(_input) && placement.Valid
                && database.KeeperSpellById(placement.SpellId) is { } spell
                && KeeperSpellRules.TargetsAThing(spell.TargetSelector))
            {
                tinted = hit.Kind == WorldHoverKind.Creature;
                blended &= tinted;
            }
            // The arms test the dig tag on a tile hover target (+0x1084 == 1, +0x1088 bit 0).
            placement = HoverCaged(placement, world, database, tile, digs);
            placement = HeldIcons(placement, world, database, tile, digs);
            // Not over something the hand may pick up (0x0040C1E0), nor over a dig tile, which hides the icons too.
            dangle &= !pickup && !bar && !digs;
            // The held-creature arm of 0x0040AE80 replaces the hover id with a Torture Chamber's free
            // device. It runs in the ordinary Hand mode only (table 0x0040BD10, index 0) and is not
            // reached over a dig-taggable tile with nothing to pick up (0x0040AEDE).
            if (plainHand && !tagging && !digs)
            {
                device = HeldCreatureDeviceTint.For(world, database, _viewer, tile);
                blended &= device is null;
            }
            else if (active == PlayerToolMode.SellRoom && _input.DragFrom(PlayerToolMode.SellRoom) is null
                && PlacementCursor.SaleThing(world, tile, _viewer) is WorldHoverHit sold)
            {
                device = sold;
                blended = HoverTint.CoversBlended(world, sold);
            }
        }
        else if (frame.Allowed && !frame.OverHud && _input.Targeting is SpecialTargeting waiting)
        {
            // Pointing at nothing, a waiting special still shows its icon: 0x0040CCF7 asks no hover target.
            placement = PlacementCursor.Targeting(waiting);
        }

        if (frame.Allowed && frame.OverHud)
        {
            // Over the HUD DK2 shows the small pointing finger, state 2, which 0x0040BCB6 and
            // 0x0040BEFE set while interface +0x12B2 (pointer over the GUI) is set, in every tool
            // mode: 0x0040BBE0 requests it before its tool switch (HYPOTHESIS; its producer at
            // 0x00403D1C..0x00403D69 is partly read; owner-observed in play).
            cursor = HandCursorKind.SmallPoint;
            // Over the GUI 0x0040BBE0 sets No Go for the room, sell, door, trap and spell tools, and
            // 0x0040CAE0 for every tool that draws an icon, Query included (0x0040CDD9..0x0040CDE1).
            PlacementFeedback over = _tools.Placement(world, database, navigation, _viewer, null, default, frame.Gold, _input, _panel);
            if (over.Icon != PlacementIcon.None)
            {
                placement = new PlacementFeedback(null, false, over.Price, over.Icon, true, over.Affordable, over.SpellId);
            }
        }
        // A keeper spell's tool (mode 8) clears the contextual channel and requests state 12, the
        // pointing finger, every frame until the spell is cancelled (0x0040B7F0); over the GUI
        // 0x0040BBE0 asks SmallPoint instead and never runs the spell arm.
        bool spellArmed = _tools.SpellArmed(_input);
        if (!spellArmed)
        {
            _spellCast.Cancel();
        }
        else if (!frame.OverHud)
        {
            cursor = _spellCast.Showing(frame.Milliseconds) ? HandCursorKind.SpellCast : HandCursorKind.SpellPoint;
        }

        SpellRefused = placement.NoGo;
        bool holding = _view.LocalPickups.HasVisibleItems(world, _viewer);
        if ((!holding || tagging) && placement.Icon == PlacementIcon.Held)
        {
            placement = PlacementFeedback.None;
            device = null;
        }

        // A thing picked up but not yet in the simulation's hand shows its icons too, but over a dig tile (0x0040AED7) and
        // over the GUI (0x0040CB9A) none are drawn.
        if (holding && !tagging && !digs && !(frame.Allowed && frame.OverHud) && placement.Icon == PlacementIcon.None && plainHand)
        {
            placement = new PlacementFeedback(placement.Cage, placement.Valid, placement.Price,
                PlacementIcon.Held, placement.NoGo, placement.Affordable);
        }

        if (plainHand && !_controls.Modal)
        {
            cursor = _cursor.Resolve(cursor, holding && !bar, _view.LocalPickups.HoldingGold(world, _viewer), frame.PrimaryHeld,
                frame.Milliseconds, frame.PointerWorld);
        }
        else
        {
            _cursor.Advance(frame.Milliseconds, frame.PointerWorld);
        }

        return new HoverFeedback(cursor, placement, hovered, sound, tinted, blended, device, dangle && holding,
            cursor == HandCursorKind.SpellCast ? _spellCast.Clip : _cursor.ClipOf(cursor));
    }

    /// <summary>With no rectangle, the one-tile hover cage, most likely the Hand light's own (+0x33E,
    /// 0x0043B220; placement-cursor.md §2a), shown per tool as 0x004096B0 decides and hidden on a
    /// border tile, while Options is closed and nothing is possessed (0x0043B220 tests +0x76 bit
    /// 0x80000 and +0x19A). The full map is taken to be one of the view modes 1/2/10 that clear it
    /// (unread). Colour: <see cref="PlacementCursor.HoverCageBlue"/>. A full hand off a dig tile shows
    /// the drop cage instead (0x0040AE80).</summary>
    private PlacementFeedback HoverCaged(in PlacementFeedback feedback, WorldState world, GameDatabase database, TilePos at, bool dig)
    {
        if (feedback.Cage is not null || _controls.Modal || world.Player(_viewer).PossessedCreatureId != 0
            || (_input.ExcavationPreviewTagged != null ? HoverCageTool.Hand : _tools.CageTool) is not HoverCageTool tool)
        {
            return feedback;
        }

        // Mode 1 fills the drag's rectangle over any tile (0x0040B160), as a room drag does; its cage stays blue.
        if (_input.ExcavationPreviewTagged != null && _input.DragFrom(PlayerToolMode.Hand) is TilePos from)
        {
            return new PlacementFeedback(PlacementCursor.TagRectangle(from, at, PlacementCursor.RubberBandLimit(database)), true, 0,
                PlacementIcon.None, false, true);
        }

        // A special waiting for its target (mode 5) cages over a dig tile only, as a spell does (table 0x0040C158).
        if (_input.Targeting != null && tool == HoverCageTool.Hand)
        {
            tool = HoverCageTool.SpellOrQuery;
        }

        bool holds = world.Player(_viewer).Hand.Count != 0;
        if (!PlacementCursor.HoverCageShows(tool, dig, holds))
        {
            return feedback;
        }

        if (tool == HoverCageTool.Hand && !dig)
        {
            return PlacementCursor.HandDrop(world, database, _viewer, at);
        }

        return new PlacementFeedback(PlacementCursor.HoverCage(at, world.Width, world.Height),
            PlacementCursor.HoverCageBlue(tool, dig, feedback.Valid), feedback.Price, feedback.Icon, feedback.NoGo, feedback.Affordable,
            feedback.SpellId);
    }

    /// <summary>The Hand's held-item icons (0x0040CAE0 mode 0, 0x0040CFE0), gated apart from the cage:
    /// 0x0040CAE0 returns at once while Options is open (+0x2722; owner-confirmed 2026-10-23) or bit
    /// 0x01 is set (0x004039A0 sets it once the player has a result, Status +0x19A), and draws the
    /// icons only with bit 0x08 (not over a dig-taggable tile with nothing to pick up) off the GUI.
    /// Its caller 0x00403FB0 calls it every frame; neither tests possession or the full map, so
    /// neither hides the icons here. A special waiting for its target (mode 5, 0x0040CCF7) keeps its own icon.</summary>
    private PlacementFeedback HeldIcons(in PlacementFeedback feedback, WorldState world, GameDatabase database, TilePos at, bool dig)
    {
        if (feedback.Icon == PlacementIcon.Held || dig || _input.ExcavationPreviewTagged != null || _controls.OptionsVisible || _tools.ActiveTool != PlayerToolMode.Hand
            || _tools.QueryTool || _input.Targeting != null || _tools.PanelChoice is not null || world.Player(_viewer).Hand.Count == 0)
        {
            return feedback;
        }

        PlacementFeedback held = PlacementCursor.HandDrop(world, database, _viewer, at);
        return new PlacementFeedback(feedback.Cage, feedback.Valid, 0, PlacementIcon.Held, held.NoGo, true, 0, held.Dispose);
    }
}
