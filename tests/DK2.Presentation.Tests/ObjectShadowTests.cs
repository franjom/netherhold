// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Data;
using DK2.Data.Model;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>Q2328: the objects that cast a torch shadow (<c>0x0049B470</c>).</summary>
public sealed class ObjectShadowTests
{
    [InstallFact]
    public void TheBedsTheCallToArmsAndTheGemHolderCastAShadow()
    {
        GameDatabase database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        var view = new WorldView(database);
        byte[] casters = [.. database.Objects.Keys.Where(view.CastsShadow).Order()];
        Assert.Equal([6, 10, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 131, 145], casters);
        Assert.Equal("Call To Arms", database.Objects[10].Name);
        Assert.Equal("Warlock Creature Bed", database.Objects[27].Name);
        Assert.False(view.CastsShadow(255));
    }
}
