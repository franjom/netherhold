// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Collections.Generic;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>A creature's light this turn: the descriptor, the player whose colour tints it, whether a hand has held
/// the creature, and the creature's point now and a turn ago (position units).</summary>
public readonly record struct CreatureLightView(int Id, KwdLight Light, PlayerId TintOwner, bool HeldBefore,
    int PosX, int PosY, int Height, int PreviousPosX, int PreviousPosY, int PreviousHeight);

public sealed partial class WorldView
{
    private readonly List<CreatureLightView> _creatureLights = [];
    /// <summary>The owner each lit creature had when this view first saw it.</summary>
    private readonly Dictionary<int, PlayerId> _creatureLightOwners = [];
    private WorldState? _creatureLightsWorld;
    private GameTick _creatureLightsTick;

    /// <summary>
    /// The lights creatures carry (Imps, Dwarfs, the Firefly, the Horned Reaper and four more), in spawn order.
    /// DK2 makes the light with the creature (<c>0x0048740F</c>), moves it in each creature update and zeroes its
    /// radius while the creature is held (<c>0x0048A4BA</c>-<c>0x0048A561</c>), and frees it with the creature
    /// (<c>0x004883FD</c>), so a body has none. Nothing tints it again when the owner changes: it keeps the colour it
    /// was made with. Fog is not asked, as for objects' lights.
    /// </summary>
    public IReadOnlyList<CreatureLightView> CreatureLights(WorldState world)
    {
        if (!ReferenceEquals(_creatureLightsWorld, world))
        {
            _creatureLightOwners.Clear();
        }
        else if (_creatureLightsTick == world.CurrentTick)
        {
            return _creatureLights;
        }

        _creatureLightsWorld = world;
        _creatureLightsTick = world.CurrentTick;
        _creatureLights.Clear();
        // Indexed: a foreach over the interface boxes its enumerator.
        for (int i = 0; i < world.Creatures.Count; i++)
        {
            CreatureState creature = world.Creatures[i];
            if (_database.CreatureById(creature.CreatureTypeId).Light is not KwdLight light || !HasLight(light))
            {
                continue;
            }

            if (!_creatureLightOwners.TryGetValue(creature.Id, out PlayerId owner))
            {
                owner = new PlayerId(creature.OwnerPlayerId);
                _creatureLightOwners.Add(creature.Id, owner);
            }

            if (creature.InHand || creature.Activity == CreatureActivity.Dead)
            {
                continue;
            }

            CreaturePlace place = PlaceOf(world, creature);
            _creatureLights.Add(new CreatureLightView(creature.Id, light, owner, creature.PickupTick != 0,
                creature.PosX, creature.PosY, place.Height, place.PreviousX, place.PreviousY, place.PreviousHeight));
        }

        return _creatureLights;
    }
}
