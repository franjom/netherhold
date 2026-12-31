// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Data.Model;

namespace DK2.Art;

/// <summary>What a key takes from its KMF: the model itself, or its first material texture.</summary>
public enum ArtUse
{
    Model,
    FirstMaterialTexture,
}

/// <summary>
/// Where one catalogue key's original art lives: a KWD art resource and what to take from it,
/// or why there is none. <see cref="Detail"/> says which resource it is, for reports.
/// </summary>
public sealed record ArtEntry(AssetRef Reference, ArtUse Use, Dk2ArtResource? Source, string Detail,
    string? MissingReason = null)
{
    public bool HasSource
    {
        get
        {
            return MissingReason is null;
        }
    }
}

/// <summary>
/// Every key <see cref="AssetCatalogue.ForDatabase"/> lists, in its order, mapped to the original
/// art that answers it. The converter writes these entries out and the install provider reads
/// them in place (ADR-0408), so the mapping exists once.
/// </summary>
public static class ArtSourceMap
{
    private const int CreatureWalk = 0;
    private const int CreatureMelee = 4;
    private const int CreatureDie = 6;
    private const int CreatureHeld = 10;
    private const int CreatureSleeping = 11;
    private const int CreatureTortured = 16;
    private const int CreatureDragging = 18;
    private const int CreatureDraggingFallback = 8;
    private const int CreatureElectricChair = 24;

    /// <summary>Art type 6, an animated mesh: what both electrocute loaders ask for (<c>0x00509DBD</c>, <c>0x00494284</c>).</summary>
    private const byte AnimatedMeshArtType = 6;

    private static int? ElectrocuteFlashVariant(string animation)
    {
        for (int variant = 0; variant < AssetCatalogue.ElectrocuteFlashCount; variant++)
        {
            if (animation == AssetCatalogue.ElectricChairAnimation(variant))
            {
                return variant;
            }
        }

        return null;
    }
    private const int CreatureIdle = 19;
    private const int CreatureManufacturing = 21;
    private const int CreatureWhipping = 31;

    public static IReadOnlyList<ArtEntry> ForDatabase(GameDatabase database, Dk2ArtCatalogue art)
    {
        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        if (art is null)
        {
            throw new ArgumentNullException(nameof(art));
        }

        var entries = new List<ArtEntry>();
        AddTerrain(entries, database, art);
        AddRooms(entries, database, art);
        AddTorches(entries, database);
        AddCreatures(entries, database, art);
        AddObjects(entries, database, art);
        AddStructures(entries, database, art);
        foreach (EffectElementDef element in AssetCatalogue.MeshEffectElements(database))
        {
            entries.Add(Model(AssetRef.ForEffectElement(element.Name),
                new Dk2ArtResource(element.ArtResource.Name, element.ArtResource.Type), "effect element mesh"));
        }

        foreach (ShotDef shot in AssetCatalogue.MeshShots(database))
        {
            KwdArtResource resource = shot.MeshResource;
            ReadOnlySpan<byte> block = resource.Unknown_0044.Span;
            entries.Add(Model(AssetRef.ForShot(shot.Name), new Dk2ArtResource(resource.Name, resource.Type)
            {
                AnimationFlags = (CreatureAnimationFlags)resource.Flags,
                FrameCount = resource.Type == 6 && block.Length >= 2 ? BitConverter.ToUInt16(block.Slice(0, 2)) : (ushort)0,
                FramesPerSecond = resource.Type == 6 && block.Length >= 6 ? BitConverter.ToUInt16(block.Slice(4, 2)) : (ushort)0,
            }, "shot body"));
        }

        IReadOnlyList<AssetRef> expected = AssetCatalogue.ForDatabase(database).ToArray();
        if (entries.Count != expected.Count || !entries.Select(entry => entry.Reference).SequenceEqual(expected))
        {
            throw new InvalidOperationException("Art source order drifted from AssetCatalogue.ForDatabase.");
        }

        return entries;
    }

    private static void AddTerrain(List<ArtEntry> entries, GameDatabase database, Dk2ArtCatalogue art)
    {
        foreach (TerrainDef terrain in database.Terrain.Values.OrderBy(value => value.TerrainId))
        {
            if (!art.Terrains.TryGetValue(terrain.TerrainId, out IReadOnlyList<Dk2ArtResource>? resources))
            {
                entries.Add(Missing(AssetRef.ForTerrain(terrain.Name, terrain.IsSolid ? AssetKind.Mesh : AssetKind.Texture),
                    NoArtRecord("terrain", terrain.TerrainId)));
            }
            else if (terrain.IsSolid)
            {
                entries.Add(Model(AssetRef.ForTerrain(terrain.Name, AssetKind.Mesh),
                    First(resources[1], resources[0]), "terrain side/complete mesh"));
            }
            else
            {
                entries.Add(Texture(AssetRef.ForTerrain(terrain.Name, AssetKind.Texture),
                    resources[0], "terrain complete mesh's first material texture"));
            }

            if (terrain.Damage != 0)
            {
                entries.Add(Missing(AssetRef.ForTerrain(terrain.Name, AssetKind.Effect),
                    "effect conversion is UNKNOWN; no effect format is emitted"));
            }

            AddTerrainPieces(entries, terrain, resources);
        }
    }

    /// <summary>The terrain loader's arts (<c>0x004F66E0</c>): art 0 the whole floor, art 1 the
    /// face, art 2 the top, art 3 the tagged top; the player quarters are named per set
    /// (floor-and-terrain-pieces.md §5).</summary>
    private static void AddTerrainPieces(List<ArtEntry> entries, TerrainDef terrain,
        IReadOnlyList<Dk2ArtResource>? resources)
    {
        bool wall = (terrain.Flags & TerrainFlags.PlayerColouredWall) != 0;
        foreach (AssetRef reference in AssetCatalogue.ForTerrainPieces(terrain))
        {
            if (resources is null)
            {
                entries.Add(Missing(reference, NoArtRecord("terrain", terrain.TerrainId)));
                continue;
            }
            string variant = reference.Key.Substring(reference.Key.LastIndexOf('.') + 1);
            if (variant.StartsWith("bed", StringComparison.Ordinal))
            {
                string bed = resources[0].IsEmpty ? "" : resources[0].Name + variant.Substring(3);
                entries.Add(Model(reference, new Dk2ArtResource(bed, 0), "liquid bed piece"));
                continue;
            }
            if (variant.StartsWith("hero", StringComparison.Ordinal))
            {
                entries.Add(Model(reference, new Dk2ArtResource("Herowall_LevelDefaultPart" + variant.Substring(4), 0),
                    "hero wall face"));
                continue;
            }
            if (variant.StartsWith("outpost", StringComparison.Ordinal))
            {
                entries.Add(Model(reference, new Dk2ArtResource("hero_outpost_floor" + variant.Substring(7), 0),
                    "hero lair floor quarter"));
                continue;
            }
            if (variant.StartsWith("quarter", StringComparison.Ordinal))
            {
                string name = (wall ? "Claimed Top" : "Claimed Floor") + variant[7] + "_" + variant[8];
                entries.Add(Model(reference, new Dk2ArtResource(name, 0), "claimed quarter"));
                continue;
            }
            if (terrain.TerrainId == AssetCatalogue.ManaVaultTerrainId
                && variant is (AssetCatalogue.TerrainFloor or AssetCatalogue.TerrainClaimedFloor))
            {
                entries.Add(Model(reference, new Dk2ArtResource(
                    variant == AssetCatalogue.TerrainFloor ? "MANA_VAULT" : "MANA_VAULT_CLAIMED", 0), "mana vault floor"));
                continue;
            }
            int art = variant switch
            {
                AssetCatalogue.TerrainFloor => 0,
                AssetCatalogue.TerrainSide => 1,
                AssetCatalogue.TerrainTop => 2,
                AssetCatalogue.TerrainTopTagged => 3,
                _ => throw new InvalidOperationException($"Unknown terrain piece '{reference.Key}'."),
            };
            entries.Add(Model(reference, resources[art], $"terrain art {art}"));
        }
    }

    private static void AddRooms(List<ArtEntry> entries, GameDatabase database, Dk2ArtCatalogue art)
    {
        foreach (RoomDef room in database.Rooms.Values.OrderBy(value => value.RoomId))
        {
            if (!art.Rooms.TryGetValue(room.RoomId, out IReadOnlyList<Dk2ArtResource>? resources))
            {
                string reason = NoArtRecord("room", room.RoomId);
                entries.Add(Missing(AssetRef.ForRoom(room.Name, AssetKind.Texture), reason));
                entries.Add(Missing(AssetRef.ForRoom(room.Name, AssetKind.Mesh), reason));
                for (int piece = 0; piece < AssetCatalogue.RoomPieceCount(room); piece++)
                {
                    entries.Add(Missing(AssetCatalogue.RoomPiece(room.Name, piece), reason));
                }

                for (int piece = 0; piece < AssetCatalogue.DestroyedGatePieceCount(room); piece++)
                {
                    entries.Add(Missing(AssetCatalogue.DestroyedGatePiece(room.Name, piece), reason));
                }

                if (room.Construction is TileConstruction.HeroGateFrontEndTile or TileConstruction.HeroGate)
                {
                    entries.Add(Missing(FrontEndAssets.EntranceCap(room.Name), reason));
                }

                if (room.TypeId == RoomTypeId.DungeonHeart)
                {
                    for (int piece = 0; piece < 6; piece++)
                    {
                        entries.Add(Missing(AssetCatalogue.DestroyedHeartPiece(room.Name, piece), reason));
                    }
                }

                continue;
            }
            Dk2ArtResource complete = resources[2];
            entries.Add(Texture(AssetRef.ForRoom(room.Name, AssetKind.Texture), complete,
                "room complete mesh's first material texture"));
            entries.Add(Model(AssetRef.ForRoom(room.Name, AssetKind.Mesh), complete, "room complete mesh"));
            // The loader names each piece art 2's name plus its number (0x004EACC0).
            for (int piece = 0; piece < AssetCatalogue.RoomPieceCount(room); piece++)
            {
                entries.Add(Model(AssetCatalogue.RoomPiece(room.Name, piece),
                    new Dk2ArtResource(complete.IsEmpty ? "" : complete.Name
                        + (room.Construction is TileConstruction.HeroGateFrontEndTile or TileConstruction.HeroGate ? piece + 1 : piece), 0), "room piece"));
            }

            // 0x004EB535 names a collapsed 2×2 gate's piece "<name>Destroyed<k>", 0x004EB7AB a 3×1's "<name><k>_DESTROYED".
            for (int piece = 0; piece < AssetCatalogue.DestroyedGatePieceCount(room); piece++)
            {
                entries.Add(Model(AssetCatalogue.DestroyedGatePiece(room.Name, piece),
                    new Dk2ArtResource(room.Construction == TileConstruction.HeroGate2By2
                        ? complete.Name + "Destroyed" + piece : complete.Name + piece + "_DESTROYED", 0), "destroyed gate piece"));
            }

            if (room.Construction is TileConstruction.HeroGateFrontEndTile or TileConstruction.HeroGate)
            {
                entries.Add(Model(FrontEndAssets.EntranceCap(room.Name), resources[8], "gate entrance cap"));
            }

            if (room.TypeId == RoomTypeId.DungeonHeart)
            {
                for (int piece = 0; piece < 6; piece++)
                {
                    entries.Add(Model(AssetCatalogue.DestroyedHeartPiece(room.Name, piece),
                        new Dk2ArtResource("Dungeon_Destroyed" + piece, 0), "destroyed heart piece"));
                }
            }
        }
    }

    /// <summary>One mesh per distinct torch art, in the catalogue's order.</summary>
    private static void AddTorches(List<ArtEntry> entries, GameDatabase database)
    {
        foreach (string name in AssetCatalogue.TorchArt(database))
        {
            entries.Add(Model(AssetCatalogue.TorchMesh(name), new Dk2ArtResource(name, 0), "torch mesh"));
        }
    }

    private static void AddCreatures(List<ArtEntry> entries, GameDatabase database, Dk2ArtCatalogue art)
    {
        foreach (CreatureDef creature in database.Creatures.Values.OrderBy(value => value.CreatureId))
        {
            if (!art.Creatures.TryGetValue(creature.CreatureId, out IReadOnlyList<Dk2ArtResource>? resources))
            {
                string reason = NoArtRecord("creature", creature.CreatureId);
                entries.Add(Missing(AssetRef.ForCreature(creature.Name, AssetKind.Mesh), reason));
                entries.Add(Missing(AssetRef.ForCreature(creature.Name, AssetKind.Mesh, "dead"), reason));
                foreach (string animation in AssetCatalogue.CreatureAnimations)
                {
                    entries.Add(Missing(AssetRef.ForCreature(creature.Name, AssetKind.Animation, animation), reason));
                }

                foreach (string animation in AssetCatalogue.CreatureActionAnimations)
                {
                    entries.Add(Missing(AssetRef.ForCreature(creature.Name, AssetKind.Animation, animation), reason));
                }

                foreach (int slot in AssetCatalogue.CreaturePreviewSlots)
                {
                    entries.Add(Missing(AssetRef.ForCreature(creature.Name, AssetKind.Animation,
                        AssetCatalogue.CreaturePreviewAnimation(slot)), reason));
                }

                entries.Add(Missing(AssetRef.ForCreature(creature.Name, AssetKind.Animation, "preview_alternate"), reason));

                continue;
            }
            entries.Add(Model(AssetRef.ForCreature(creature.Name, AssetKind.Mesh), resources[CreatureIdle],
                "idle model"));
            Dk2ArtResource dead = art.CreatureCorpses.TryGetValue(creature.CreatureId, out Dk2ArtResource? corpse)
                && corpse.Type != 0 ? corpse : resources[CreatureWalk];
            entries.Add(Model(AssetRef.ForCreature(creature.Name, AssetKind.Mesh, "dead"), dead, "corpse mesh"));
            foreach (string animation in AssetCatalogue.CreatureAnimations)
            {
                entries.Add(Model(AssetRef.ForCreature(creature.Name, AssetKind.Animation, animation),
                    animation == "dead" ? dead : CreatureAnimationSource(creature, resources, animation),
                    "creature visual resource"));
            }

            foreach (string animation in AssetCatalogue.CreatureActionAnimations)
            {
                entries.Add(Model(AssetRef.ForCreature(creature.Name, AssetKind.Animation, animation),
                    animation == "movement_idle"
                        ? art.CreatureStandingPoses.TryGetValue(creature.CreatureId, out Dk2ArtResource? standing)
                            && standing.Type != 0 ? standing : resources[CreatureWalk]
                        : CreatureAnimationSource(creature, resources, animation), "action animation KMF"));
            }

            foreach (int slot in AssetCatalogue.CreaturePreviewSlots)
            {
                Dk2ArtResource? special = slot switch
                {
                    37 => art.CreatureArt37.GetValueOrDefault(creature.CreatureId),
                    38 => art.CreatureArt38.GetValueOrDefault(creature.CreatureId),
                    40 => art.CreatureArt40.GetValueOrDefault(creature.CreatureId),
                    _ => null,
                };
                Dk2ArtResource resource = slot is > 0 and <= 36 && slot <= resources.Count ? resources[slot - 1]
                    : special ?? new Dk2ArtResource("", 0);
                entries.Add(Model(AssetRef.ForCreature(creature.Name, AssetKind.Animation,
                    AssetCatalogue.CreaturePreviewAnimation(slot)), resource, "MPD preview resolved art slot"));
            }

            entries.Add(Model(AssetRef.ForCreature(creature.Name, AssetKind.Animation, "preview_alternate"),
                art.CreatureAlternates.TryGetValue(creature.CreatureId, out Dk2ArtResource? alternate)
                    ? alternate : new Dk2ArtResource("", 0), "MPD preview alternate art"));
        }
    }

    private static void AddObjects(List<ArtEntry> entries, GameDatabase database, Dk2ArtCatalogue art)
    {
        foreach (ObjectDef value in database.Objects.Values.OrderBy(value => value.ObjectId))
        {
            if (!art.Objects.TryGetValue(value.ObjectId, out IReadOnlyList<Dk2ArtResource>? resources))
            {
                entries.Add(Missing(AssetRef.ForObject(value.Name, AssetKind.Mesh), NoArtRecord("object", value.ObjectId)));
            }
            else
            {
                entries.Add(Model(AssetRef.ForObject(value.Name, AssetKind.Mesh), resources[0], "object mesh"));
            }
        }
        foreach (ObjectDef value in database.Objects.Values.OrderBy(value => value.ObjectId))
        {
            foreach (int slot in AssetCatalogue.ObjectArtSlots(value.ObjectId))
            {
                AssetRef reference = AssetCatalogue.ObjectArt(value.Name, slot);
                entries.Add(art.Objects.TryGetValue(value.ObjectId, out IReadOnlyList<Dk2ArtResource>? resources)
                    ? Model(reference, resources[slot], "object art " + slot)
                    : Missing(reference, NoArtRecord("object", value.ObjectId)));
            }
        }
    }

    private static void AddStructures(List<ArtEntry> entries, GameDatabase database, Dk2ArtCatalogue art)
    {
        foreach (DoorDef door in database.Doors.Values.OrderBy(value => value.DoorId))
        {
            foreach (bool open in new[] { false, true })
            {
                var reference = AssetRef.ForDoor(door.Name, open);
                if (!art.Doors.TryGetValue(door.DoorId, out IReadOnlyList<Dk2ArtResource>? resources))
                {
                    entries.Add(Missing(reference, NoArtRecord("door", door.DoorId)));
                }
                else
                {
                    entries.Add(Model(reference, ((door.Flags & DoorFlags.Barricade) == DoorFlags.Barricade)
                        ? resources[0] : resources[open ? 4 : 5], open ? "door opening" : "door closing"));
                }
            }
            var lockReference = AssetRef.ForDoorLock(door.Name);
            entries.Add(art.DoorLocks.TryGetValue(door.DoorId, out Dk2ArtResource? lockResource)
                ? Model(lockReference, lockResource, "door lock object")
                : Missing(lockReference, "No lock object art for this door."));
        }
        foreach (TrapDef trap in database.Traps.Values.OrderBy(value => value.TrapId))
        {
            var reference = AssetRef.ForTrap(trap.Name);
            entries.Add(art.Traps.TryGetValue(trap.TrapId, out IReadOnlyList<Dk2ArtResource>? resources)
                ? Model(reference, resources[0], "trap model") : Missing(reference, NoArtRecord("trap", trap.TrapId)));
            var firing = AssetRef.ForTrapFiring(trap.Name);
            entries.Add(resources != null
                ? Model(firing, resources[4], "trap firing") : Missing(firing, NoArtRecord("trap", trap.TrapId)));
        }
    }

    private static Dk2ArtResource CreatureAnimationSource(
        CreatureDef creature, IReadOnlyList<Dk2ArtResource> resources, string animation)
    {
        return animation switch
        {
            "idle" => resources[CreatureIdle],
            "entrance" => resources[29],
            "fighting" => resources[CreatureMelee],
            "casting" => resources[5].Type != 0 ? resources[5] : resources[CreatureMelee],
            "landing" => resources[23].Type != 0 ? resources[23] : resources[3],
            // Slot 32 (catalogue 31), which the chooser 0x0048BE50 installs for a worker in state 214: the Imp's imp-jump(iw).
            "creation_jump" => resources.Count > 31 && resources[31].Type != 0 ? resources[31] : resources[CreatureIdle],
            "stunned" => resources[23].Type != 0 ? resources[23] : resources[3],
            // Art slot 4, the -Recoil(hff) clip action 19 plays for a slap (0x0046F1F0); Horny and Jack have none.
            "slapped" => resources[3].Type != 0 ? resources[3] : resources[CreatureWalk],
            "getting_up" => resources[26].Type != 0 ? resources[26] : resources[0],
            "whipping" => resources[CreatureWhipping].Type != 0 ? resources[CreatureWhipping] : resources[CreatureWalk],
            "running" => resources[1].Type != 0 ? resources[1] : resources[CreatureWalk],
            "eating" => resources[12].Type != 0 ? resources[12] : resources[7],
            "claiming" when creature.Name.Equals("Imp", StringComparison.OrdinalIgnoreCase) => resources[12],
            "reinforcing" when creature.Name.Equals("Imp", StringComparison.OrdinalIgnoreCase) => resources[11],
            "claiming" or "reinforcing" => new Dk2ArtResource("", 0),
            "sleeping" when creature.Name.Equals("Imp", StringComparison.OrdinalIgnoreCase)
                => new Dk2ArtResource("", 0), // That shipped slot is Imp_Claim1(Land), not sleep.
            "sleeping" => resources[CreatureSleeping],
            "dying" => resources[CreatureDie],
            "carrying_body" => resources[CreatureDragging].Type != 0 ? resources[CreatureDragging] : resources[CreatureDraggingFallback],
            "being_tortured" => resources[CreatureTortured],
            // Art slot 11, the -Swing clips: what the hand shows hanging (0x0040D670). A missing slot
            // resolves to slot 0 (0x00494880) and draws nothing, so no other clip stands in.
            "held_in_hand" => resources[CreatureHeld].Type != 0 ? resources[CreatureHeld] : new Dk2ArtResource("", 0),
            // Art 25, or art 9 for a creature without it, as 0x00494880 resolves it (the chooser's chair arm, 0x0048C124).
            "electrocuted" => resources[CreatureElectricChair].Type != 0 ? resources[CreatureElectricChair] : resources[8],
            // The pulse: the creature's own art where its record names one (0x00494284), else the world's by variant.
            _ when ElectrocuteFlashVariant(animation) is int variant => creature.TortureChairAlternateArtName.Length != 0
                ? new Dk2ArtResource(creature.TortureChairAlternateArtName, AnimatedMeshArtType)
                : new Dk2ArtResource($"Electrocute{variant + 1}", AnimatedMeshArtType),
            "working" when creature.Name.Equals("Imp", StringComparison.OrdinalIgnoreCase)
                => resources[CreatureMelee], // The Imp's slot is named Imp_Dig in shipped data.
                                             // Action 32's art 22; a creature without it plays the melee swing, as 0x00494880 falls back (the Troll's hammer).
            "working" => resources[CreatureManufacturing].Type != 0 ? resources[CreatureManufacturing] : resources[CreatureMelee],
            _ => resources[CreatureWalk],
        };
    }

    private static ArtEntry Model(AssetRef reference, Dk2ArtResource source, string detail)
    {
        return source.IsEmpty
            ? Missing(reference, $"KWD has no {detail} resource")
            : new ArtEntry(reference, ArtUse.Model, source, detail);
    }

    private static ArtEntry Texture(AssetRef reference, Dk2ArtResource source, string detail)
    {
        return source.IsEmpty
            ? Missing(reference, $"KWD has no {detail} resource")
            : new ArtEntry(reference, ArtUse.FirstMaterialTexture, source, detail);
    }

    private static ArtEntry Missing(AssetRef reference, string reason)
    {
        return new ArtEntry(reference, reference.Kind == AssetKind.Texture ? ArtUse.FirstMaterialTexture : ArtUse.Model, null,
            "", reason);
    }

    private static string NoArtRecord(string category, byte id)
    {
        return $"KWD has no {category} art record for id {id}";
    }

    private static Dk2ArtResource First(params Dk2ArtResource[] resources)
    {
        return resources.FirstOrDefault(resource => !resource.IsEmpty) ?? resources[0];
    }
}
