// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation.Combat;
using DK2.Simulation.Commands;
using DK2.Simulation.Navigation;
using DK2.Simulation.Systems;

namespace DK2.Simulation.Tests;

public sealed class KeeperSpellObjectTests
{
    private const byte Keeper = 3;
    private const byte Rival = 4;
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void ObjectCastStartsCooldownIncludingAtTickZero(int castTick)
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup(Spell() with { CooldownRaw = Fp32.One });
        var boundary = new Boundary();
        var sim = new GameSimulation(db, world, 1, [boundary]);
        var command = InputFrame.Of(Command(target));
        sim.Run(castTick);
        sim.Tick(command);
        Assert.Equal(KeeperSpellRefusal.None, boundary.Refusal);
        sim.Tick(command);
        Assert.Equal(KeeperSpellRefusal.Cooldown, boundary.Refusal);
        sim.Run(1);
        sim.Tick(command);
        Assert.Equal(KeeperSpellRefusal.Cooldown, boundary.Refusal);
        sim.Tick(command);
        Assert.Equal(KeeperSpellRefusal.None, boundary.Refusal);
        Assert.Equal(2, world.Shots.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void OwnChickenIgnoresInterfaceAndAlternateTargetFlags(ushort flags)
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup();
        var command = new CastSpellOnObjectCommand(Keeper, 2, new ObjectId(target.Id), (KeeperSpellCastFlags)flags);
        Assert.Equal(KeeperSpellRefusal.None, Permission(db, world, command));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ThingSelectorsOneToThreeRefuseObjects(byte selector)
    {
        // 0x00517800, 0x00517930 and 0x00517990 all require class 0.
        (GameDatabase db, WorldState world, ObjectState target) = Setup(Spell() with { TargetSelector = selector });
        Assert.Equal(KeeperSpellRefusal.Target, Permission(db, world, Command(target)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(5)]
    public void NonThingSelectorsAreAClosedArmNotDk2Behaviour(byte selector)
    {
        // Not what DK2 does: selector 5 (0x00517F60) accepts anything and selector 4 (0x005179D0) reads its
        // argument as a position. No shipped spell sends either through the object path, so ours refuses.
        (GameDatabase db, WorldState world, ObjectState target) = Setup(Spell() with { TargetSelector = selector });
        Assert.Equal(KeeperSpellRefusal.UnsupportedTargetSelector, Permission(db, world, Command(target)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(0)]
    public void UnsupportedLocationRefusesBeforeTarget(byte location)
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup(Spell() with { LocationSelector = location, TargetSelector = 0 });
        Assert.Equal(KeeperSpellRefusal.UnsupportedLocationSelector, Permission(db, world, Command(target)));
    }

    [Fact]
    public void DefinitionManaSpellEntryCooldownAndObjectAreCheckedInThatOrder()
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup(Spell() with { CooldownRaw = 10 * Fp32.One });
        world.Player(Keeper).Mana = 0;
        world.Player(Keeper).Availabilities.Clear();
        Assert.Equal(KeeperSpellRefusal.MissingDefinition, Permission(db, world, new CastSpellOnObjectCommand(Keeper, 255, ObjectId.None)));
        Assert.Equal(KeeperSpellRefusal.Mana, Permission(db, world, Command(target)));
        world.Player(Keeper).Mana = 12000;
        Assert.Equal(KeeperSpellRefusal.NoSpellEntry, Permission(db, world, Command(target)));
        world.Player(Keeper).Availabilities.Add(new AvailabilityState(AvailabilityKind.Spell, 2, 3) { LastCastTick = 1 });
        world.RemoveObject(target.Id);
        Assert.Equal(KeeperSpellRefusal.Cooldown, Permission(db, world, Command(target)));
        world.Player(Keeper).Mana = 0;
        Assert.Equal(KeeperSpellRefusal.Mana, Permission(db, world, Command(target)));
        world.Player(Keeper).Mana = 12000;
        world.Player(Keeper).Availabilities[0] = world.Player(Keeper).Availabilities[0] with { LastCastTick = 0 };
        Assert.Equal(KeeperSpellRefusal.MissingObject, Permission(db, world, Command(target)));
    }

    [Fact]
    public void CreatureIdDoesNotResolveAsAnObject()
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup();
        world.RemoveObject(target.Id);
        CreatureState creature = world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(3, 3));
        Assert.Equal(KeeperSpellRefusal.MissingObject,
            Permission(db, world, new CastSpellOnObjectCommand(Keeper, 2, new ObjectId(creature.Id))));
    }

    [Theory]
    [InlineData(9, Rival)]
    [InlineData(9, PlayerIds.Neutral)]
    [InlineData(3, Keeper)]
    public void PossessionRequiresAnOwnedChicken(byte type, byte owner)
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup();
        target.ObjectTypeId = type;
        target.OwnerPlayerId = owner;
        Assert.Equal(KeeperSpellRefusal.Target, Permission(db, world, Command(target)));
    }

    [Theory]
    [InlineData(false, 21, 17, 19)]
    [InlineData(true, 21, 23, 29)]
    public void CastCreatesSelectedObjectShotPaysAndStampsBothClocks_UpgradedPinsDk2070NormalShotWithBonusData(bool upgraded, byte shotId, int data1, int data2)
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup();
        world.SetUpgraded(Keeper, AvailabilityKind.Spell, 2, upgraded);
        target.PosX = CreatureState.CentreOf(3) + 71;
        target.PosY = CreatureState.CentreOf(4) - 13;
        target.PosZ = 173;
        var boundary = new Boundary();
        var simulation = new GameSimulation(db, world, 1, [boundary]);
        simulation.Run(7);
        simulation.Tick(InputFrame.Of(Command(target)));
        Assert.Equal(0, boundary.Result);
        Assert.Equal(KeeperSpellRefusal.None, boundary.Permission);
        Assert.Equal(KeeperSpellRefusal.None, boundary.Refusal);
        ShotState shot = Assert.Single(world.Shots);
        Assert.Equal((shotId, data1, data2), (shot.ShotTypeId, shot.Data1, shot.Data2));
        Assert.Equal((FightTargetKind.Object, target.Id, Keeper), (shot.TargetKind, shot.TargetId, shot.TargetPlayerId));
        Assert.Equal((target.PosX, target.PosY), (shot.PosX, shot.PosY));
        Assert.Equal(target.PosZ, shot.PosZ);
        Assert.Equal(target.PosZ, shot.ViewHeight.Raw);
        Assert.True(shot.ForcedCollision);
        Assert.Equal(9000, world.Player(Keeper).Mana);
        Assert.Equal(3000, world.Player(Keeper).OneShotManaSpent);
        AvailabilityState entry = Assert.Single(world.Player(Keeper).Availabilities);
        Assert.Equal((8L, 8L), (entry.LastCastTick, entry.LastCheckedTick));
    }

    [Fact]
    public void RefusedCastLeavesShotManaAndClocksUntouched()
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup();
        target.OwnerPlayerId = Rival;
        var boundary = new Boundary();
        var simulation = new GameSimulation(db, world, 1, [boundary]);
        simulation.Run(7);
        simulation.Tick(InputFrame.Of(Command(target)));
        Assert.Equal(KeeperSpellRefusal.Target, boundary.Refusal);
        Assert.Empty(world.Shots);
        Assert.Equal(12000, world.Player(Keeper).Mana);
        Assert.Equal(0, world.Player(Keeper).OneShotManaSpent);
        AvailabilityState entry = Assert.Single(world.Player(Keeper).Availabilities);
        Assert.Equal((0L, 0L), (entry.LastCastTick, entry.LastCheckedTick));
    }

    [Fact]
    public void TheSpellSystemTakesAnAdmittedObjectCast_AndItsShotStrikesTheObject()
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup(process: PossessionRules.ProcessType);
        var simulation = new GameSimulation(db, world, 1, [new KeeperSpellSystem(), new ShotSystem()]);
        simulation.Run(7);

        simulation.Tick(InputFrame.Of(Command(target)));

        Assert.Empty(world.Shots);
        Assert.Equal(9000, world.Player(Keeper).Mana);
        Assert.Equal(3000, world.Player(Keeper).OneShotManaSpent);
        Assert.NotEqual(0L, Assert.Single(world.Player(Keeper).Availabilities).LastCastTick);
        Assert.Equal(target.Id, world.Player(Keeper).PossessedObjectId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnObjectOffTheMapWhenTheShotArrivesIsMissed(bool carried)
    {
        // 0x004ABDAE: layer 2, in a hand or carried.
        (GameDatabase db, WorldState world, ObjectState target) = Setup(process: PossessionRules.ProcessType);
        var simulation = new GameSimulation(db, world, 1, [new Boundary(), new Lift(target, carried), new ShotSystem()]);
        simulation.Run(7);

        simulation.Tick(InputFrame.Of(Command(target)));

        Assert.Equal(9000, world.Player(Keeper).Mana);
        Assert.Equal(0, world.Player(Keeper).PossessedObjectId);
        Assert.False(Assert.Single(world.Shots).ForcedCollision);
    }

    private sealed class Lift : ISimulationSystem
    {
        private readonly ObjectState _thing;
        private readonly bool _carried;

        public Lift(ObjectState thing, bool carried)
        {
            _thing = thing;
            _carried = carried;
        }

        public string Name
        {
            get
            {
                return "lift";
            }
        }

        public void Execute(SimulationContext context)
        {
            if (context.World.Shots.Count == 0)
            {
                return;
            }

            _thing.InHand = !_carried;
            _thing.CarriedByCreatureId = _carried ? 1 : -1;
        }
    }

    [Fact]
    public void UnreachableOnShippedData_CreateImpProcessUsesRosterScaledManaBeforeCooldown()
    {
        KeeperSpellDef spell = Spell() with { KeeperSpellId = 4, Name = "Create Imp", ManaCost = 1500, ShotData1 = Dk2TerrainFixture.ImpCreatureId, CooldownRaw = 10 * Fp32.One };
        (GameDatabase db, WorldState world, ObjectState target) = Setup(spell, process: 1);
        for (int i = 0; i < 6; i++)
        {
            world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(3, 3));
        }
        int cost = ImpSupplyRules.CreateImpCost(world, db, Keeper);
        Assert.True(cost > spell.ManaCost);
        world.Player(Keeper).Mana = cost - 1;
        world.Player(Keeper).Availabilities[0] = world.Player(Keeper).Availabilities[0] with { LastCastTick = 1 };
        var command = new CastSpellOnObjectCommand(Keeper, 4, new ObjectId(target.Id));
        Assert.Equal(KeeperSpellRefusal.Mana, Permission(db, world, command));
        world.Player(Keeper).Mana = cost;
        Assert.Equal(KeeperSpellRefusal.Cooldown, Permission(db, world, command));
        world.Player(Keeper).Availabilities[0] = world.Player(Keeper).Availabilities[0] with { LastCastTick = 0 };
        var boundary = new Boundary();
        new GameSimulation(db, world, 1, [boundary]).Tick(InputFrame.Of(command));
        Assert.Equal(KeeperSpellRefusal.None, boundary.Refusal);
        Assert.Single(world.Shots);
        Assert.Equal(0, world.Player(Keeper).Mana);
        Assert.Equal(cost, world.Player(Keeper).OneShotManaSpent);
    }

    [Fact]
    public void UnreachableOnShippedData_CreateImpPriceCountsOnlyOwnedCreaturesOfTheShotDataLowByteType()
    {
        KeeperSpellDef spell = Spell() with
        {
            KeeperSpellId = 4, Name = "Create Imp", ManaCost = 1500,
            ShotData1 = 0x12340000 | Dk2TerrainFixture.GoblinCreatureId
        };
        (GameDatabase db, WorldState world, ObjectState target) = Setup(spell, process: 1);
        var command = new CastSpellOnObjectCommand(Keeper, 4, new ObjectId(target.Id));
        for (int i = 0; i < 6; i++)
        {
            world.SpawnCreature(db, Dk2TerrainFixture.ImpCreatureId, Keeper, new TilePos(3, 3));
            world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Rival, new TilePos(3, 3));
        }
        world.Player(Keeper).Mana = 1499;
        Assert.Equal(KeeperSpellRefusal.Mana, Permission(db, world, command));
        world.Player(Keeper).Mana = 1500;
        Assert.Equal(KeeperSpellRefusal.None, Permission(db, world, command));

        for (int i = 0; i < 6; i++)
        {
            world.SpawnCreature(db, Dk2TerrainFixture.GoblinCreatureId, Keeper, new TilePos(3, 3));
        }
        world.Player(Keeper).Mana = 4499;
        Assert.Equal(KeeperSpellRefusal.Mana, Permission(db, world, command));
        world.Player(Keeper).Mana = 4500;
        Assert.Equal(KeeperSpellRefusal.None, Permission(db, world, command));
    }

    [Fact]
    public void PermissionDoesNotAllocateAfterWarmup()
    {
        (GameDatabase db, WorldState world, ObjectState target) = Setup();
        var navigation = new WorldSteering(db, world);
        CastSpellOnObjectCommand command = Command(target);
        for (int i = 0; i < 1000; i++)
        {
            KeeperSpellRules.CanCastOnObject(world, db, navigation, new GameTick(7), command);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        KeeperSpellRefusal result = KeeperSpellRefusal.MissingObject;
        for (int i = 0; i < 1000; i++)
        {
            result = KeeperSpellRules.CanCastOnObject(world, db, navigation, new GameTick(7), command);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(KeeperSpellRefusal.None, result);
        Assert.Equal(0, allocated);
    }

    private static CastSpellOnObjectCommand Command(ObjectState target)
    {
        return new CastSpellOnObjectCommand(Keeper, 2, new ObjectId(target.Id));
    }

    private static KeeperSpellRefusal Permission(GameDatabase database, WorldState world, CastSpellOnObjectCommand command)
    {
        return KeeperSpellRules.CanCastOnObject(world, database, new WorldSteering(database, world), new GameTick(7), command);
    }

    private sealed class Boundary : ISimulationSystem
    {
        public string Name
        {
            get
            {
                return "object_spell_probe";
            }
        }
        public int Result = -1;
        public KeeperSpellRefusal Permission;
        public KeeperSpellRefusal Refusal;

        public void Execute(SimulationContext context)
        {
            foreach (CastSpellOnObjectCommand command in context.Input.All.OfType<CastSpellOnObjectCommand>())
            {
                Permission = KeeperSpellRules.CanCastOnObject(context, command);
                Result = KeeperSpellRules.CastOnObject(context, command, out Refusal);
            }
        }
    }

    private static KeeperSpellDef Spell()
    {
        return new KeeperSpellDef
        {
            Name = "Possession", KeeperSpellId = 2, ManaCost = 3000, ManaUpkeepPerSecond = 0,
            ShotTypeId = 21, ShotData1 = 17, ShotData2 = 19,
            BonusShotTypeId = 71, BonusShotData1 = 23, BonusShotData2 = 29,
            LocationSelector = 5, TargetSelector = 6
        };
    }

    private static ShotDef Shot(byte id, byte process)
    {
        return new ShotDef(new byte[239])
        {
            Name = "Object cast", ShotId = id,
            MeshResource = new KwdArtResource("", 0, default, 0, 0, 0, 0),
            Light = new KwdLight(0, 0, 0, 0, 0, 0, 0, 0, 0), SoundCategory = "",
            Speed = 2048, Radius = 819, Health = 8, ProcessType = process,
            Flags = process == PossessionRules.ProcessType ? ShotRules.DiesOnThing : 0,
            ShotProcessFlags = process == PossessionRules.ProcessType ? ShotRules.HitThingEvent : 0
        };
    }

    private static (GameDatabase, WorldState, ObjectState) Setup(KeeperSpellDef? spell = null, byte process = 23)
    {
        GameDatabase basis = Dk2TerrainFixture.Database();
        KeeperSpellDef definition = spell ?? Spell();
        var database = new GameDatabase(basis.Terrain.Values, basis.Rooms.Values, basis.Creatures.Values,
            basis.Variables, [definition], objects: basis.Objects.Values, shots: [Shot(21, process), Shot(71, process)]);
        var world = WorldState.FromMap(database, Dk2TerrainFixture.Map(12, 12), [PlayerIds.Good, PlayerIds.Neutral, Keeper, Rival]);
        world.Player(Keeper).Mana = 12000;
        world.SetAvailability(Keeper, AvailabilityKind.Spell, definition.KeeperSpellId, 3);
        ObjectState target = world.SpawnObject(database, 9, Keeper, 4 * world.Width + 3);
        return (database, world, target);
    }
}
