// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Textures;
using DK2.Assets;
using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Combat;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>The ribbons behind a swing, a cast and a hastened creature (<see cref="PointTrails"/>, <c>0x005A3AA0</c>,
/// <c>0x005A14E0</c>) and the marks that ask for them (<see cref="CreatureTrailMarks"/>).</summary>
public class PointTrailTests
{
    private static readonly CreatureId Id = new CreatureId(7);
    private static readonly int Period = (int)ClassicCameraControls.NativeFramePeriod.TotalMilliseconds;

    // Two sword points and two body points at a frame's own x.
    private static LightningControlPoint[] Points(float x)
    {
        return [new LightningControlPoint(0, new Vector3(x, 0, 0)), new LightningControlPoint(1, new Vector3(x, 1, 0)), new LightningControlPoint(1000, new Vector3(x, 2, 0)), new LightningControlPoint(1001, new Vector3(x, 3, 0))];
    }

    private static IReadOnlyList<TrailCell> Run(PointTrails trails, int frames, TrailMarks marks, int from = 0)
    {
        for (int i = from; i < from + frames; i++)
        {
            trails.BeginFrame(i * Period);
            if (trails.Wants(Id, 1, marks))
            {
                trails.Draw(Id, Points(i));
            }
        }

        return trails.Cells;
    }

    [Fact]
    public void ASwingDrawsItsSwordPointsLastSixRowsFadingToNothing()
    {
        IReadOnlyList<TrailCell> cells = Run(new PointTrails(), 9, TrailMarks.Attack);

        Assert.Equal(PointTrails.Rows - 1, cells.Count);
        for (int row = 0; row < cells.Count; row++)
        {
            float x = 8 - row;
            Assert.Equal(new Vector3(x, 0, 0), cells[row].A);
            Assert.Equal(new Vector3(x, 1, 0), cells[row].B);
            Assert.Equal(new Vector3(x - 1, 1, 0), cells[row].OlderB);
            Assert.Equal(new Vector3(x - 1, 0, 0), cells[row].OlderA);
            Near(new Vector3(.5f, 0, .35f) * (.5f * (6 - row) / 6), cells[row].Colour);
            Near(new Vector3(.5f, 0, .35f) * (.5f * (5 - row) / 6), cells[row].OlderColour);
        }
    }

    [Fact]
    public void AHasteDrawsTheBodyPointsAndASwingWithItBoth()
    {
        IReadOnlyList<TrailCell> cells = Run(new PointTrails(), 2, TrailMarks.SpeedBlur);
        TrailCell cell = Assert.Single(cells);
        Assert.Equal(new Vector3(1, 2, 0), cell.A);
        Near(new Vector3(0, .175f, .175f), cell.Colour);
        // The age counts the rows there are, two so far.
        Near(new Vector3(0, .0875f, .0875f), cell.OlderColour);

        Assert.Equal(2, Run(new PointTrails(), 2, TrailMarks.SpeedBlur | TrailMarks.Attack).Count);
    }

    [Fact]
    public void AnUnmarkedCreatureHasNoneAndAnotherMarkOnlyKeepsTheRows()
    {
        Assert.Empty(Run(new PointTrails(), 4, TrailMarks.None));

        var trails = new PointTrails();
        Assert.Empty(Run(trails, 4, TrailMarks.Kept));
        // The next clip is a swing: the rows it already has draw at once.
        trails.BeginFrame(4 * Period);
        Assert.True(trails.Wants(Id, 2, TrailMarks.Attack));
        trails.Draw(Id, Points(4));
        Assert.Equal(4, trails.Cells.Count);
    }

    [Fact]
    public void TheMarksAreTakenAsAClipIsInstalled()
    {
        var trails = new PointTrails();
        Run(trails, 3, TrailMarks.Attack);
        trails.BeginFrame(3 * Period);
        Assert.True(trails.Wants(Id, 1, TrailMarks.None));
        trails.BeginFrame(4 * Period);
        Assert.False(trails.Wants(Id, 2, TrailMarks.None));

        // Nor does a creature drawn without marks take one before its next clip.
        Assert.False(trails.Wants(Id, 2, TrailMarks.SpeedBlur));
        Assert.True(trails.Wants(Id, 3, TrailMarks.SpeedBlur));
        var other = new CreatureId(8);
        Assert.False(trails.Wants(other, 1, TrailMarks.None));
        Assert.False(trails.Wants(other, 1, TrailMarks.SpeedBlur));
        Assert.True(trails.Wants(other, 2, TrailMarks.SpeedBlur));
    }

    [Fact]
    public void ACreatureLeftOutOfAFrameStartsAfresh()
    {
        var trails = new PointTrails();
        Run(trails, 5, TrailMarks.Attack);
        trails.BeginFrame(5 * Period);
        Assert.Empty(Run(trails, 1, TrailMarks.Attack, from: 6));
        Assert.Single(Run(trails, 1, TrailMarks.Attack, from: 7));

        trails.Forget(Id);
        Assert.Empty(Run(trails, 1, TrailMarks.Attack, from: 8));
    }

    [Fact]
    public void ARunLeftOutOfAFrameStartsAfreshWhileTheOthersGoOn()
    {
        const TrailMarks both = TrailMarks.Attack | TrailMarks.SpeedBlur;
        var trails = new PointTrails();
        Assert.Equal(6, Run(trails, 4, both).Count);
        trails.BeginFrame(4 * Period);
        Assert.True(trails.Wants(Id, 1, both));
        trails.Draw(Id, Points(4)[..2]);
        Assert.Equal(4, trails.Cells.Count);
        // The body points are back: the sword's five cells, and none of the body's yet.
        Assert.All(Run(trails, 1, both, from: 5), cell => Assert.Equal(0, cell.A.Y));
        Assert.Equal(5, trails.Cells.Count);
    }

    [Fact]
    public void AFastPictureKeepsTheRowsAtTheNativePaceAndTheNewestAtThePoints()
    {
        var trails = new PointTrails();
        // Four drawn frames to a native one.
        for (int i = 0; i < 41; i++)
        {
            trails.BeginFrame(i * Period / 4);
            Assert.True(trails.Wants(Id, 1, TrailMarks.Attack));
            trails.Draw(Id, Points(i));
        }

        Assert.Equal(5, trails.Cells.Count);
        Assert.Equal(40, trails.Cells[0].A.X);
        Assert.Equal(39, trails.Cells[0].OlderA.X);
        Assert.Equal(35, trails.Cells[1].OlderA.X);
    }

    [Fact]
    public void OnlyPointsWithConsecutiveIdsShareARibbonAndOneAloneDrawsNone()
    {
        var trails = new PointTrails();
        for (int i = 0; i < 2; i++)
        {
            trails.BeginFrame(i * Period);
            Assert.True(trails.Wants(Id, 1, TrailMarks.Attack | TrailMarks.SpeedBlur));
            trails.Draw(Id, [new LightningControlPoint(0, new Vector3(i, 0, 0)), new LightningControlPoint(1, new Vector3(i, 1, 0)), new LightningControlPoint(2, new Vector3(i, 2, 0)),
                new LightningControlPoint(5, new Vector3(i, 5, 0)), new LightningControlPoint(8, new Vector3(i, 8, 0)), new LightningControlPoint(9, new Vector3(i, 9, 0)),
                new LightningControlPoint(5000, new Vector3(i, 50, 0)), new LightningControlPoint(5001, new Vector3(i, 51, 0))]);
        }

        Assert.Equal([0f, 1f, 8f], trails.Cells.Select(cell => cell.A.Y));
    }

    [Fact]
    public void ADrawnFrameAllocatesNothing()
    {
        var trails = new PointTrails();
        Run(trails, 10, TrailMarks.Attack | TrailMarks.SpeedBlur);
        LightningControlPoint[] points = Points(3);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 10; i < 30; i++)
        {
            trails.BeginFrame(i * Period);
            if (trails.Wants(Id, i / 5, TrailMarks.Attack | TrailMarks.SpeedBlur))
            {
                trails.Draw(Id, points);
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static void Near(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-5f, $"{expected} {actual}");
    }

    private static (GameDatabase Database, WorldState World, CreatureState Creature) Spawn(string name)
    {
        GameDatabase database = GameDatabaseLoader.LoadForCampaignLevel(Dk2InstallGate.Path, "Level2");
        var world = WorldState.FromMap(database,
            GameDatabaseLoader.LoadCampaignMap(Dk2InstallGate.Path, "Level2")!, [PlayerIds.Good, (byte)3]);
        return (database, world, world.SpawnCreature(database, database.CreatureByName(name)!.CreatureId, PlayerIds.Good, new TilePos(15, 13)));
    }

    private static TrailMarks MarksOf(GameDatabase database, WorldState world, CreatureState creature)
    {
        return new WorldView(database).Creatures(world).Single(c => c.Id == creature.Id).Trails;
    }

    [InstallFact]
    public void ASwingAndACastMarkTheirClipsAndStandingDoesNot()
    {
        (GameDatabase database, WorldState world, CreatureState knight) = Spawn("Knight");
        Assert.Equal(TrailMarks.None, MarksOf(database, world, knight));
        knight.SwingInProgress = true;
        knight.SwingKind = SpellRules.MeleeSwing;
        Assert.Equal(TrailMarks.Attack, MarksOf(database, world, knight));

        (database, world, CreatureState wizard) = Spawn("Wizard");
        wizard.SwingInProgress = true;
        wizard.SwingKind = SpellRules.SpellCast;
        Assert.Equal(TrailMarks.Attack, MarksOf(database, world, wizard));
    }

    /// <summary>A burning creature keeps its rows without a ribbon, and a body has no marks at all, whatever it was doing.</summary>
    [InstallFact]
    public void BurningOnlyKeepsTheRowsAndABodyHasNoMarks()
    {
        (GameDatabase database, WorldState world, CreatureState knight) = Spawn("Knight");
        var marks = new CreatureTrailMarks(database);
        CreatureDef definition = database.CreatureById(knight.CreatureTypeId);
        Assert.Equal(TrailMarks.None, marks.Of(knight, definition, melee: false, cast: false, world.CurrentTick));
        knight.BurningTicks = 10;
        Assert.Equal(TrailMarks.Kept, marks.Of(knight, definition, melee: false, cast: false, world.CurrentTick));
        Assert.Equal(TrailMarks.Kept | TrailMarks.Attack, marks.Of(knight, definition, melee: true, cast: false, world.CurrentTick));

        knight.Dk2StateId = CreatureStateMachine.NoState;
        Assert.True(CreatureDeathRules.IsCorpse(knight));
        Assert.Equal(TrailMarks.None, marks.Of(knight, definition, melee: true, cast: false, world.CurrentTick));
    }

    [InstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATunnellerAndAHeroAtARoomSwingWithRibbons(bool tunnels)
    {
        (GameDatabase database, WorldState world, CreatureState dwarf) = Spawn("Dwarf");
        dwarf.Dk2StateId = tunnels ? TunnelRules.TunnellingState : RoomAttackRules.AttackingRoomState;
        dwarf.ActionArtSlot = 5;
        dwarf.ActionAnimationPhase = 1024;
        var view = new WorldView(database);
        CreatureView standing = view.Creatures(world).Single(c => c.Id == dwarf.Id);
        Assert.Equal(TrailMarks.None, standing.Trails & TrailMarks.Attack);

        dwarf.Tunnel.Digging = tunnels;
        dwarf.ClaimAction = tunnels ? default : new ClaimActionState { Kind = ClaimActionKind.AttackRoom, OwnsClip = true };
        CreatureView swinging = view.Creatures(world).Single(c => c.Id == dwarf.Id);
        Assert.Equal(TrailMarks.Attack, swinging.Trails & TrailMarks.Attack);
        Assert.Equal(AssetRef.ForCreature("Dwarf", AssetKind.Animation, AssetCatalogue.CreaturePreviewAnimation(5)), swinging.Animation);
        Assert.Equal(1024, swinging.AnimationPose!.Value.Phase);
        Assert.False(swinging.AnimationLoops);
    }

    [InstallFact]
    public void ASpeedShotBlursForItsSecondsTakenAsTurnsAndASlapNever()
    {
        (GameDatabase database, WorldState world, CreatureState knight) = Spawn("Knight");
        CreatureSpellDef shot = database.CreatureSpells.Values.First(s => (s.Flags & PossessionRules.SpeedSpellFlag) == 0
            && s.ShotData1 is > 100 and < 1000 && database.Shots.TryGetValue(s.ShotTypeId, out ShotDef? def) && def.ProcessType == ShotRules.SpeedProcess);
        int seconds = (int)shot.ShotData2, turns = seconds * SimulationTiming.OriginalTicksPerGameSecond;
        knight.SpeedPercent = (int)shot.ShotData1;
        foreach ((int left, bool blurs) in new[] { (turns, true), (turns - seconds + 1, true), (turns - seconds, false), (0, false) })
        {
            knight.SpeedEffectTicks = left;
            Assert.Equal(blurs ? TrailMarks.SpeedBlur : TrailMarks.None, MarksOf(database, world, knight));
        }

        knight.SpeedEffectTicks = turns;
        knight.SpeedPercent = 50;
        Assert.Equal(TrailMarks.None, MarksOf(database, world, knight));

        // The slap's own length is running, now as far down as a shot's would be.
        knight.SpeedPercent = SlapRules.SpeedPercent;
        knight.LastSlapTick = world.CurrentTick.Value - ((SlapRules.SpeedSeconds * SimulationTiming.OriginalTicksPerGameSecond) - turns);
        Assert.Equal(TrailMarks.None, MarksOf(database, world, knight));
    }

    [InstallFact]
    public void ASelfCastSpeedSpellBlursForItsPercentInTurns()
    {
        GameDatabase any = GameDatabaseLoader.Load(Dk2InstallGate.Path);
        (CreatureDef caster, int slot, CreatureSpellDef spell) = any.Creatures.Values
            .SelectMany(d => Enumerable.Range(0, SpellRules.Slots).Select(i => (d, i, SpellRules.SpellOf(any, d, i))))
            .Where(c => c.Item3 is { } s && (s.Flags & PossessionRules.SpeedSpellFlag) != 0)
            .Select(c => (c.d, c.i, c.Item3!)).First();
        (GameDatabase database, WorldState world, CreatureState creature) = Spawn(caster.Name);
        int percent = (int)spell.ShotData1;
        Assert.True(percent > 100);
        foreach ((int since, bool blurs) in new[] { (0, true), (percent - 1, true), (percent, false) })
        {
            creature.SpellStamps[slot] = world.CurrentTick.Value - since;
            Assert.Equal(blurs, (MarksOf(database, world, creature) & TrailMarks.SpeedBlur) != 0);
        }
    }

    [InstallFact]
    public void TheRibbonsTextureIsWhiteThroughout()
    {
        // The word DK2's trail draw takes (sink +0x96) is loaded as "White" (0x00598544), so ours draws no texture.
        using var textures = EngineTextureArchive.OpenInstall(Dk2InstallGate.Path);
        Assert.All(textures.Decode("White").Pixels, value => Assert.Equal(byte.MaxValue, value));
    }

    [Fact]
    public void ThePresentersChangeTestSeesTheMarks()
    {
        var pose = new CreatureView(7, new PlayerId(1), posX: 3 * Fp32.One, posY: 5 * Fp32.One, default, default, 0, height: 0);
        var plain = new ScenePresenter.CreatureVisual(pose);
        var marked = new ScenePresenter.CreatureVisual(pose with { Trails = TrailMarks.Attack });
        Assert.False(plain.Equals(marked));
        Assert.NotEqual(plain.GetHashCode(), marked.GetHashCode());
    }
}
