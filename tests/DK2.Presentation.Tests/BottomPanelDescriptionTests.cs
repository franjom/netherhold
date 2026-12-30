// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.Data.Text;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q2168: the status line over a bottom panel slot is the definition's long description (<c>0x0042D820</c>).</summary>
public sealed class BottomPanelDescriptionTests
{
    [InstallTheory]
    [InlineData(BottomPanelChoiceKind.Room, 2, 2169u, 2199u)]
    [InlineData(BottomPanelChoiceKind.Room, 4, 2171u, 2200u)]
    [InlineData(BottomPanelChoiceKind.Room, 11, 2181u, 2201u)]
    [InlineData(BottomPanelChoiceKind.Spell, 0, 2212u, 0u)]
    [InlineData(BottomPanelChoiceKind.Door, 1, 2295u, 0u)]
    public void ASlotsLineIsItsDefinitionsDescription(BottomPanelChoiceKind kind, byte id, uint description, uint size)
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        if (kind == BottomPanelChoiceKind.Spell)
        {
            id = db.KeeperSpells.Values.Single(s => s.DescriptionStringId == description).KeeperSpellId;
        }

        Dk2StringTable strings = Strings();
        string expected = strings.Resolve(description).Replace("%22", size == 0 ? "" : strings.Resolve(size), StringComparison.Ordinal);
        string line = BottomPanelDescription.Format(db, strings.Resolve, new BottomPanelChoiceKey(kind, id));
        Assert.Equal(expected, line);
        Assert.DoesNotContain("%", line);
    }

    [InstallFact]
    public void AStoredSpecialsLineIsItsObjectsTooltip()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Dk2StringTable strings = Strings();
        ObjectDef special = Enumerable.Range(1, 255).Select(id => db.ObjectById((byte)id)).First(o => o?.TooltipStringId == 1891)!;
        Assert.Equal(strings.Resolve(1891), BottomPanelDescription.Format(db, strings.Resolve,
            new BottomPanelChoiceKey(BottomPanelChoiceKind.Special, special.ObjectId)));
    }

    /// <summary>A trap gives its own mana, the Magic Door that of the trap its record names (<c>0x004A7810</c>).</summary>
    [InstallFact]
    public void ATrapAndTheMagicDoorGiveTheirMana()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Dk2StringTable strings = Strings();
        TrapDef sentry = db.Traps.Values.Single(t => t.DescriptionStringId == 2275);
        DoorDef magic = db.Doors.Values.Single(d => d.DescriptionStringId == 2301);
        AssertMana(strings.Resolve(2275), sentry, BottomPanelDescription.Format(db, strings.Resolve,
            new BottomPanelChoiceKey(BottomPanelChoiceKind.Trap, sentry.TrapId)));
        AssertMana(strings.Resolve(2301), db.Traps[magic.TrapTypeId], BottomPanelDescription.Format(db, strings.Resolve,
            new BottomPanelChoiceKey(BottomPanelChoiceKind.Door, magic.DoorId)));
    }

    /// <summary>Every room, spell, door and trap record with a description leaves no token in its line.</summary>
    [InstallFact]
    public void NoShippedDescriptionKeepsAToken()
    {
        GameDatabase db = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        Dk2StringTable strings = Strings();
        BottomPanelChoiceKey[] keys =
        [
            .. db.Rooms.Values.Select(r => new BottomPanelChoiceKey(BottomPanelChoiceKind.Room, r.RoomId)),
            .. db.KeeperSpells.Values.Select(s => new BottomPanelChoiceKey(BottomPanelChoiceKind.Spell, s.KeeperSpellId)),
            .. db.Doors.Keys.Select(id => new BottomPanelChoiceKey(BottomPanelChoiceKind.Door, id)),
            .. db.Traps.Keys.Select(id => new BottomPanelChoiceKey(BottomPanelChoiceKind.Trap, id)),
        ];
        Assert.All(keys, key => Assert.DoesNotContain("%", BottomPanelDescription.Format(db, strings.Resolve, key)));
    }

    private static void AssertMana(string template, TrapDef trap, string line)
    {
        Assert.Contains("%25", template);
        Assert.Contains("%26", template);
        Assert.Equal(template.Replace("%25", trap.ManaUpkeepPerSecond.ToString(), StringComparison.Ordinal)
            .Replace("%26", trap.ManaCostToFire.ToString(), StringComparison.Ordinal), line);
    }

    private static Dk2StringTable Strings()
    {
        return Dk2StringTable.Open(Path.Combine(Dk2InstallGate.Path, "Data", "Text", "Default", "Text.str"));
    }
}
