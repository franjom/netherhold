// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;

namespace DK2.Presentation;

/// <summary>What <see cref="WorldClickCommands"/> asks of the adapter: the picking, which is camera-bound, and the camera's
/// turn after a query. Each is asked only on the path that needs it.</summary>
public interface IWorldClickHost
{
    /// <summary>Whether the pointer is over the HUD (<see cref="HudPointerMap"/>).</summary>
    bool PointerOverHud();
    /// <summary>The tile under the pointer, null over the HUD or off the map; null always for a host without picking.</summary>
    TilePos? PointerTile();
    /// <summary>The pointer's point on <paramref name="tile"/>, map coordinates, or null where the host cannot pick one.</summary>
    FpPosition2? PointerPosition(TilePos tile);
    /// <summary>What the pointer hovers on <paramref name="tile"/>, a tile the host's <see cref="PointerTile"/> gave.</summary>
    WorldHoverHit Hover(TilePos tile);
    /// <summary>A click queried a creature: the camera's glide stops and it turns to follow it
    /// (<see cref="ClassicCreatureQueryRules.FollowHeading"/>).</summary>
    void FollowQueriedCreature();
}

/// <summary>What a press in
/// the world does while the query tool or a bottom panel choice is held, before the hand's own press is translated.
/// <list type="bullet">
/// <item>The query tool takes the frame: a left press on a creature with nothing queried queries it, and a right press
/// cancels the tool (<see cref="HudToolState.CancelQueryByRightClick"/>).</item>
/// <item>A right press with another tool or a choice held drops the world drag, or with none cancels the tool
/// (<see cref="HudToolState.CancelToolByRightClick"/>).</item>
/// <item>A door, trap or spell choice (not a room; Create Imp only in a Temple pool) takes the frame: a left press on a tile places
/// the door or trap (none without a Workshop, 0x0040849F, 0x00408586) or casts the spell on the hovered creature when it
/// targets a thing, else at the picked point.</item>
/// </list></summary>
public sealed class WorldClickCommands
{
    private readonly HudToolState _tools;
    private readonly PlayerInputTranslator _input;
    private readonly CreatureQueryView _query;
    private readonly BottomPanelView _panel;
    private readonly PlayerId _viewer;
    private readonly IWorldClickHost _host;
    private readonly Func<bool>? _castRefused;

    /// <summary>The Horned Reaper's two spell entries (the panel's talisman), after whose place cast the tool is cancelled.</summary>
    public const byte HornedReaperSpell = 5, OneShotReaperSpell = 14;

    /// <param name="castRefused">The cursor's verdict on the hovered cast (<see cref="HoverCursorResolver.SpellRefused"/>), standing in
    /// for the test DK2's click asks before it posts (world slot <c>+0x254</c> with the spell and flags | 2, <c>0x00408BAD</c>).
    /// Not the same test: the cursor's (<c>0x0040B7F0</c>) adds a map bound and a Temple-interior shortcut (Q957). Null takes
    /// every cast as permitted.</param>
    public WorldClickCommands(HudToolState tools, PlayerInputTranslator input, CreatureQueryView query, BottomPanelView panel,
        PlayerId viewer, IWorldClickHost host, Func<bool>? castRefused = null)
    {
        _castRefused = castRefused;
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _query = query ?? throw new ArgumentNullException(nameof(query));
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        _viewer = viewer;
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    /// <summary>Applies this frame's <paramref name="press"/>; true when the frame is taken, so the hand's press is not
    /// translated. Commands are added to <paramref name="output"/>.</summary>
    public bool Queue(in HudPress press, GameDatabase database, List<PlayerCommand> output)
    {
        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        if (output is null)
        {
            throw new ArgumentNullException(nameof(output));
        }

        if (_tools.QueryTool)
        {
            if (_query.Target == CreatureQueryTarget.None && press.Primary && !_host.PointerOverHud()
                && _host.PointerTile() is TilePos queryTile)
            {
                WorldHoverHit hit = _host.Hover(queryTile);
                if (hit.Kind == WorldHoverKind.Creature)
                {
                    _query.Query(new CreatureQueryTarget(hit.EntityId));
                    _host.FollowQueriedCreature();
                }
            }
            if (press.Secondary)
            {
                _tools.CancelQueryByRightClick(_query);
            }

            return true;
        }
        if (press.Secondary && (_tools.Tool != DungeonToolMode.Hand || _tools.PanelChoice != null))
        {
            // A room's or a sale's own drag is cancelled first and keeps its tool (0x004094FD, 0x00409526); a tag drag begun with a
            // room chosen is tool mode 1, and its cancel gives the hand back (0x00409591).
            bool keepsTool = _input.Dragging(_tools.ActiveTool) && _input.ExcavationPreviewTagged == null;
            _input.CancelPointerGesture();
            if (!keepsTool)
            {
                _tools.CancelToolByRightClick(_panel);
            }

            return true;
        }
        if (_tools.PanelChoice is not BottomPanelChoiceKey choice || choice.Kind == BottomPanelChoiceKind.Room
            || choice.Kind == BottomPanelChoiceKind.Spell && choice.Value == 4
                && !CreateImpOfferingPoint(database))
        {
            return false;
        }

        if (!press.Primary || _host.PointerOverHud())
        {
            return true;
        }

        if (_host.PointerTile() is not TilePos tile)
        {
            return true;
        }
        // Without a Workshop DK2's hand places no door or trap (0x0040849F, 0x00408586).
        if (_panel.Choice(choice)?.NeedsWorkshop == true)
        {
            return true;
        }

        if (choice.Kind == BottomPanelChoiceKind.Door)
        {
            output.Add(new PlaceDoorCommand(_viewer, tile, choice.Value));
        }
        else if (choice.Kind == BottomPanelChoiceKind.Trap)
        {
            output.Add(new PlaceTrapCommand(_viewer, tile, choice.Value));
        }
        else
        {
            KeeperSpellDef? spell = database.KeeperSpellById(choice.Value);
            if (spell == null)
            {
                return true;
            }

            WorldHoverHit hit = KeeperSpellRules.TargetsAThing(spell.TargetSelector) ? _host.Hover(tile) : default;
            if ((!KeeperSpellRules.TargetsAThing(spell.TargetSelector) || hit.Kind == WorldHoverKind.Tile)
                && _panel.CapturedWorld is { } world
                && TempleSacrificeRules.IsOfferingPoint(world, database, tile))
            {
                // The offering posts the pointer's picked point (0x00408B39); a click the host cannot pick a
                // point for is not one, so the frame is taken but nothing is posted.
                if (world.Player(_viewer).Mana >= KeeperSpellRules.ManaCost(world, database, _viewer, spell)
                    && _host.PointerPosition(tile) is FpPosition2 at)
                {
                    output.Add(new OfferSpellToTempleCommand(_viewer, choice.Value, at));
                }
                return true;
            }
            if (KeeperSpellRules.TargetsAThing(spell.TargetSelector))
            {
                if (hit.Kind == WorldHoverKind.Creature)
                {
                    output.Add(new CastSpellOnCreatureCommand(_viewer, choice.Value, hit.EntityId));
                }
                else if (hit.Kind == WorldHoverKind.Object)
                {
                    output.Add(new CastSpellOnObjectCommand(_viewer, choice.Value, new ObjectId(hit.EntityId)));
                }
            }
            else
            {
                // The click refuses what the cast itself would not (0x00408B97-0x00408BB5).
                if (_panel.CapturedWorld is { } seen && !KeeperSpellRules.ExploredForPointer(seen, _viewer, spell, tile))
                {
                    return true;
                }

                // The exact point under the pointer (0x00408BBB-0x00408BE6); the centre when the ray leaves the tile's plane.
                FpPosition2 point = _host.PointerPosition(tile) ?? new FpPosition2(
                    new Fp32(CreatureState.CentreOf(tile.X)), new Fp32(CreatureState.CentreOf(tile.Y)));
                output.Add(new CastSpellAtPlaceCommand(_viewer, choice.Value, point.X.Raw, point.Y.Raw));
                // A permitted place cast of the Reaper cancels the tool (Hand_Click 0x00408C3E-0x00408C52, 0x004094C0).
                // Ours posts a refused cast too, which the simulation drops, and asks the cursor's verdict, not slot +0x254.
                if (choice.Value is HornedReaperSpell or OneShotReaperSpell && _castRefused?.Invoke() != true)
                {
                    _tools.CancelSelectedTool(_panel);
                }
            }
        }
        return true;
    }

    private bool CreateImpOfferingPoint(GameDatabase database)
    {
        return _panel.CapturedWorld is { } world && _host.PointerTile() is TilePos tile
            && TempleSacrificeRules.IsOfferingPoint(world, database, tile);
    }
}
