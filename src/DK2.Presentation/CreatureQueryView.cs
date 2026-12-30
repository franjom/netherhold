// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The queried creature, kept between frames, and the details text it shows (<see cref="ClassicCreatureQuery"/>
/// with the creature's own name and blood group). A host sets the target on a query click and clears it on the query's
/// cancels; each <see cref="Capture"/> keeps the target the snapshot keeps, so it drops once the creature is gone or out
/// of every state.</summary>
public sealed class CreatureQueryView
{
    private readonly ClassicCreatureQuery _query;
    private readonly IClassicCreatureNames _names;

    private readonly DetailsMenu _menu;

    /// <param name="menu">Menu 40, shared with the message tabs; without it the query has its own.</param>
    public CreatureQueryView(GameDatabase database, Func<uint, string> resolveString, PlayerId viewingPlayer, IClassicCreatureNames names,
        DetailsMenu? menu = null)
    {
        _menu = menu ?? new DetailsMenu();
        _query = new ClassicCreatureQuery(database, resolveString, viewingPlayer);
        _names = names ?? throw new ArgumentNullException(nameof(names));
    }

    /// <summary>The queried creature, <see cref="CreatureQueryTarget.None"/> while none is.</summary>
    public CreatureQueryTarget Target { get; private set; }

    /// <summary>The last <see cref="Capture"/>'s details, empty before the first.</summary>
    public CreatureQuerySnapshot Snapshot { get; private set; } = CreatureQuerySnapshot.Empty;

    /// <summary>Whether menu 40 shows the query's details.</summary>
    public bool Shown
    {
        get
        {
            return _menu.ShowsQuery;
        }
    }

    public void Query(CreatureQueryTarget target)
    {
        Target = target;
        _menu.ShowQuery();
    }

    /// <summary>The query tool is cancelled, which also closes a message menu 40 shows.</summary>
    public void Clear()
    {
        Target = CreatureQueryTarget.None;
        _menu.CancelQuery();
    }

    /// <summary>The details for the target in <paramref name="world"/>, which become <see cref="Snapshot"/>.</summary>
    public CreatureQuerySnapshot Capture(WorldState world)
    {
        CreatureState? creature = world.CreatureById(Target.Value);
        string name = creature == null ? "" : _names.Name(new CreatureNameIndex(creature.NameIndex));
        string blood = creature == null ? "" : _names.BloodGroup(new CreatureBloodGroupIndex(creature.BloodGroupIndex));
        string? drawn = Snapshot.Target == Target ? Snapshot.Text : null;
        Snapshot = _query.Capture(world, Target, name, blood);
        if (Target != CreatureQueryTarget.None && Snapshot.Target == CreatureQueryTarget.None)
        {
            _menu.QueriedCreatureGone(drawn);
        }

        Target = Snapshot.Target;
        return Snapshot;
    }
}
