// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Commands;
using DK2.Simulation.Systems;
using DK2.TestSupport;

namespace DK2.Presentation.Tests;

/// <summary>What the minimap draws of battles, the Call to Arms and the dead (<c>0x0041CC50</c>), from the running game.</summary>
public sealed class MinimapSignalTests
{
    private const uint BattleGreen = 0xFF00FF00, CallBlue = 0xFF9696FF;
    private static readonly PlayerId Keeper = new PlayerId(3), Rival = new PlayerId(4);

    private sealed class Rig
    {
        private readonly MinimapPalette _palette = new MinimapPalette(new uint[37]);
        private readonly WorldView _view;
        private readonly MusicWorldObserver _observer = new MusicWorldObserver(Keeper, new MusicDirector());

        public Rig(bool fog = false)
        {
            Database = GameDatabaseLoader.Load(Dk2InstallGate.Path);
            byte floor = Database.Terrain.Values.Single(t => t.Name == "Claimed Path").TerrainId;
            var tiles = new MapTile[16 * 16];
            Array.Fill(tiles, new MapTile(floor, Keeper.Value, 0, 0));
            World = WorldState.FromMap(Database, new LevelMap(16, 16, tiles),
                [PlayerIds.Neutral, PlayerIds.Good, Keeper.Value, Rival.Value], fogOfWarEnabled: fog);
            Simulation = new GameSimulation(Database, World, seed: 1, SimulationSystems.Default());
            _view = new WorldView(Database, Keeper);
        }

        public GameDatabase Database { get; }
        public WorldState World { get; }
        public GameSimulation Simulation { get; }
        public List<MinimapMarker> Markers { get; } = [];
        public IReadOnlyList<FpPosition3> Targets
        {
            get
            {
                return _view.MarkedTargetPoints;
            }
        }
        public IReadOnlyList<BattleViewSnapshot> Battles
        {
            get
            {
                return _observer.Battles;
            }
        }

        public CreatureState Spawn(string name, PlayerId owner, int x, int y)
        {
            return World.SpawnCreature(Database, Database.CreatureByName(name)!.CreatureId, owner, new TilePos(x, y));
        }

        /// <summary>A turn, then the frame's captures in the host's order: battles, minimap.</summary>
        public void Tick(PlayerCommand? command = null)
        {
            Simulation.Tick(command is null ? InputFrame.Empty : InputFrame.Of(command));
            Capture();
        }

        public void Capture()
        {
            _observer.Capture(World, Database, World.CurrentTick);
            _view.CaptureMinimapMarkers(World, _palette, Markers, _observer.Battles);
        }

        public MinimapMarker[] Rings(uint colour)
        {
            return [.. Markers.Where(m => m.Kind == MinimapMarkerKind.Ring && m.ReportingDistanceTiles < 0 && m.ColourArgb == colour)];
        }
    }

    /// <summary>Q2399: a marked creature is ringed in white once it has been seen, wherever it then stands, with a radius of
    /// the turn modulo 10; a marked keeper's Heart while that keeper plays (0x0041E32F-0x0041E54C).</summary>
    [InstallFact]
    public void MarkedCreaturesAndHeartsAreRingedInWhite()
    {
        const uint white = 0xFFFFFFFF;
        var rig = new Rig();
        CreatureState marked = rig.Spawn("Knight", Rival, 8, 8);
        rig.Spawn("Knight", Rival, 9, 9).SeenOnExploredGround = true;
        HeroSlotRules.Mark(rig.World, marked, 1);
        rig.Capture();
        Assert.Empty(rig.Rings(white));

        marked.SeenOnExploredGround = true;
        for (int turn = 0; turn < 12; turn++)
        {
            rig.Tick();
            MinimapMarker ring = Assert.Single(rig.Rings(white));
            Assert.Equal((int)(rig.World.CurrentTick.Value % 10), ring.RadiusRasterPixels);
            Assert.Equal((marked.PosX, marked.PosY), (ring.Position.X.Raw, ring.Position.Y.Raw));
            Assert.Equal(ring.Position, Assert.Single(rig.Targets));
        }

        HeroSlotRules.Mark(rig.World, marked, 0);
        rig.Capture();
        Assert.Empty(rig.Rings(white));

        byte heart = ManaRules.DungeonHeartTerrainId(rig.Database)!.Value;
        for (int i = 0; i < 25; i++)
        {
            ref TileState tile = ref rig.World.Tile(1 + (i % 5), 1 + (i / 5));
            ManaRules.SetTerrain(rig.World, rig.Database, ref tile, heart);
            tile.OwnerPlayerId = Rival.Value;
        }
        HeroSlotRules.MarkKeeper(rig.World, Rival);
        rig.Capture();
        MinimapMarker middle = Assert.Single(rig.Rings(white));
        Assert.Equal((CreatureState.CentreOf(3), CreatureState.CentreOf(3)), (middle.Position.X.Raw, middle.Position.Y.Raw));

        rig.World.Player(Rival).Status = PlayerStatus.Conquered;
        rig.Capture();
        Assert.Empty(rig.Rings(white));
    }

    /// <summary>A marked keeper's Heart is ringed only once the viewer has explored its middle tile (0x0041E3D7-0x0041E3DF);
    /// the keeper's own sight of it does not count.</summary>
    [InstallFact]
    public void AMarkedHeartTheViewerHasNotExploredIsNotRinged()
    {
        const uint white = 0xFFFFFFFF;
        var rig = new Rig(fog: true);
        byte heart = ManaRules.DungeonHeartTerrainId(rig.Database)!.Value;
        for (int i = 0; i < 25; i++)
        {
            ref TileState tile = ref rig.World.Tile(1 + (i % 5), 1 + (i / 5));
            ManaRules.SetTerrain(rig.World, rig.Database, ref tile, heart);
            tile.OwnerPlayerId = Rival.Value;
            tile.ClearExploredBy(Keeper);
            tile.SetExploredBy(Rival);
        }

        HeroSlotRules.MarkKeeper(rig.World, Rival);
        rig.Capture();
        Assert.Empty(rig.Rings(white));

        rig.World.Tile(3, 3).SetExploredBy(Keeper);
        rig.Capture();
        Assert.Single(rig.Rings(white));
    }

    /// <summary>Q2397: the ring sits on the fight, grows a unit a turn, starts over at 32 and ends with turn 128
    /// (0x0041D8A1, 0x0041D8EA).</summary>
    [InstallFact]
    public void AFightWithTheViewersCreatureIsRingedForItsFirst128Turns()
    {
        var rig = new Rig();
        CreatureState mine = rig.Spawn("Knight", Keeper, 6, 8), theirs = rig.Spawn("Knight", Rival, 8, 8);
        int fought = 0;
        for (int turn = 0; turn < 400 && fought < 135; turn++)
        {
            mine.Health = theirs.Health = 20000;
            rig.Tick();
            BattleViewSnapshot battle = rig.Battles.SingleOrDefault(b => b.MemberCount > 0);
            if (battle.MemberCount == 0)
            {
                Assert.Empty(rig.Rings(BattleGreen));
                Assert.Equal(0, fought);
                continue;
            }

            if (fought < 128)
            {
                MinimapMarker ring = Assert.Single(rig.Rings(BattleGreen));
                Assert.Equal(fought % 32, ring.RadiusRasterPixels);
                Assert.Equal(battle.Centre, new TilePos(ring.Position.X.Raw >> 12, ring.Position.Y.Raw >> 12));
            }
            else
            {
                Assert.Empty(rig.Rings(BattleGreen));
            }

            fought++;
        }

        Assert.Equal(135, fought);
    }

    /// <summary>Q2397: a fight between others is not ringed (0x005055D0).</summary>
    [InstallFact]
    public void AFightBetweenOthersIsNotRinged()
    {
        var rig = new Rig();
        rig.Spawn("Knight", PlayerIds.Good, 6, 8);
        rig.Spawn("Knight", Rival, 8, 8);
        bool fought = false;
        for (int turn = 0; turn < 60; turn++)
        {
            rig.Tick();
            fought |= rig.Battles.Any(b => b.MemberCount > 0);
            Assert.Empty(rig.Rings(BattleGreen));
        }

        Assert.True(fought);
    }

    /// <summary>Q2398: from the cast to its cancel the call's tile pulses 0, 2, 4, 6, 8 with the turn (0x0041DE91-0x0041E019).</summary>
    [InstallFact]
    public void TheCallToArmsPulsesOnItsTileWhileItIsOn()
    {
        var rig = new Rig();
        rig.World.Player(Keeper).Mana = 100000;
        rig.World.SetAvailability(Keeper, AvailabilityKind.Spell, CallToArmsRules.SpellId, 3);
        rig.Tick();
        Assert.Empty(rig.Rings(CallBlue));
        rig.Tick(new CastSpellAtPlaceCommand(Keeper, CallToArmsRules.SpellId, CreatureState.CentreOf(9), CreatureState.CentreOf(5)));
        for (int turn = 0; turn < 7; turn++)
        {
            Assert.True(rig.World.Player(Keeper).CallToArms.On);
            MinimapMarker ring = Assert.Single(rig.Rings(CallBlue));
            Assert.Equal((CreatureState.CentreOf(9), CreatureState.CentreOf(5)), (ring.Position.X.Raw, ring.Position.Y.Raw));
            Assert.Equal((int)(rig.World.CurrentTick.Value % 5) * 2, ring.RadiusRasterPixels);
            rig.Tick();
        }

        rig.World.Player(Keeper).CallToArms = rig.World.Player(Keeper).CallToArms with { On = false };
        rig.Capture();
        Assert.Empty(rig.Rings(CallBlue));
    }

    /// <summary>Q2400: a dying creature keeps its dot; its body has none (0x00488468 takes it off the list 0x0041D462 walks).</summary>
    [InstallTheory]
    [InlineData(3)]
    [InlineData(4)]
    public void ADeadBodyHasNoDot(byte owner)
    {
        var rig = new Rig();
        CreatureState creature = rig.Spawn("Knight", new PlayerId(owner), 6, 8);
        rig.Tick();
        Assert.Single(rig.Markers, m => m.Kind == MinimapMarkerKind.Creature);
        creature.Health = 0;
        bool dying = false;
        for (int turn = 0; turn < 400 && !CreatureDeathRules.IsCorpse(creature); turn++)
        {
            Assert.Single(rig.Markers, m => m.Kind == MinimapMarkerKind.Creature);
            rig.Tick();
            dying |= CreatureDeathRules.IsDying(creature);
        }

        Assert.True(dying);
        Assert.True(CreatureDeathRules.IsCorpse(creature));
        Assert.Contains(creature, rig.World.Creatures);
        Assert.DoesNotContain(rig.Markers, m => m.Kind == MinimapMarkerKind.Creature);
    }

    /// <summary>The death bookkeeping frees the dead creature's first slot when its body is made (0x00488396-0x004883CC), not when the
    /// body goes: it keeps ring and icon while dying and its slot is free for the next mark. A second slot stays taken, and shows nothing:
    /// the freed creature's kind is 9, not 0 (0x004B4B47, 0x0041E41E, 0x0041F7F1).</summary>
    [InstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMarkedCreaturesBodyHasNoRingIconOrFirstSlot(bool markedTwice)
    {
        const uint white = 0xFFFFFFFF;
        var rig = new Rig();
        CreatureState creature = rig.Spawn("Knight", Rival, 6, 8), next = rig.Spawn("Knight", Rival, 9, 9);
        HeroSlotRules.Mark(rig.World, creature, 1);
        if (markedTwice)
        {
            HeroSlotRules.Mark(rig.World, creature, 2);
        }

        creature.SeenOnExploredGround = true;
        rig.Tick();
        creature.Health = 0;
        bool dying = false;
        for (int turn = 0; turn < 400 && !CreatureDeathRules.IsCorpse(creature); turn++)
        {
            Assert.NotEmpty(rig.Rings(white));
            Assert.NotEmpty(rig.Targets);
            Assert.Equal(creature.Id, rig.World.HeroSlots[0].CreatureId);
            rig.Tick();
            dying |= CreatureDeathRules.IsDying(creature);
        }

        Assert.True(dying);
        Assert.True(CreatureDeathRules.IsCorpse(creature));
        Assert.Contains(creature, rig.World.Creatures);
        Assert.Empty(rig.Rings(white));
        Assert.Empty(rig.Targets);
        Assert.True(rig.World.HeroSlots[0].IsFree);
        HeroSlot second = markedTwice ? HeroSlot.OfCreature(creature.Id, 2) : default;
        Assert.Equal(second, rig.World.HeroSlots[1]);

        HeroSlotRules.Mark(rig.World, next, 1);
        Assert.Equal(HeroSlot.OfCreature(next.Id, 1), rig.World.HeroSlots[0]);
        Assert.True(rig.World.RemoveCreature(creature.Id));
        Assert.Equal(second, rig.World.HeroSlots[1]);
    }
}
