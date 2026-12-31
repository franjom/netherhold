// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;
using DK2.Simulation.Steering;
using DK2.Simulation.Systems;

namespace DK2.Presentation;

/// <summary>A wall-clock timestamp for view effects, in milliseconds.</summary>
public readonly record struct EffectTime(long Milliseconds);

public enum TerrainDebrisStyle { Native, Crumbling }

/// <summary>How high the Dungeon Heart's mana sparkles rise. <see cref="Native"/> is the binary's
/// motion, a climb of about two tiles to the Heart Arches' apex; <see cref="PillarHeight"/> is the
/// owner's adjustment after watching DK2 (2026-10-14): the cloud rises steadily to about the Arch
/// Pillars' top and the flakes drift back down. What lowers DK2's rise is unread (Q594).</summary>
public enum HeartSparkleStyle { Native, PillarHeight }

public sealed partial class RoomConstructionParticles : ISimulationEventSink
{
    private readonly GameDatabase _database;
    private readonly SimRandom _random;
    private readonly List<ConstructionParticle> _particles = [];
    private readonly List<Emitter> _emitters = [];
    private readonly Dictionary<ConstructionParticle, Emitter> _parents = [];
    private readonly Func<RoomConstructionEffect, bool>? _visible;
    private readonly Func<ViewEffectRequest, bool>? _effectVisible;
    private readonly Func<FpPosition3, Fp32> _floorHeight;
    private readonly Func<CreatureId, Fp32?>? _creatureGroundHeight;
    private readonly Func<EffectTime> _clock;
    private readonly HashSet<ushort> _crumblingEffects;
    private readonly HashSet<ushort> _heartManaEffects;
    private readonly bool _pillarHeightHeartSparkles;
    private readonly Func<string, IReadOnlyList<EffectGroupPart>?>? _groupParts;
    private readonly Func<int, uint, EffectAttachment>? _attachment;
    private readonly EffectPointResolver? _placement;
    private readonly Func<ShotId, ShotEffectAttachment>? _shotAttachment;
    private readonly Func<ViewEffectRequest, bool>? _cameraVisible;
    private readonly Func<TilePos, TerrainFlags>? _terrainFlags;
    private readonly Func<TilePos, bool>? _solidTile;
    private readonly PlayerId? _viewer;

    /// <summary>The longest Next chain followed from one request (<c>0x00440350</c> loops until a
    /// zero id; shipped chains are two long). A guard against a data cycle.</summary>
    private const int LongestChain = 8;

    /// <summary>The owner's Heart sparkle (ADR-0474): born <see cref="HeartSparkleOriginRaw"/> above
    /// the Heart's position, inside the Heart mesh's upper half (0.25 tiles; DK2 draws 3200, 0.78),
    /// with <see cref="HeartSparkleRisePerMille"/> thousandths of the binary's vertical speed. Native:
    /// 24 updates at 14336..16384 with friction 393 climb 8237 to peak at 2.79 tiles over the pit
    /// floor, the arches' apex. The Arch Pillars top out about 1.5 tiles over the pit floor (ring
    /// floor plus half a tile, judged from screenshots): a climb of 5120 from 1024, 622/1000 of
    /// the native one. The owner saw DK2's cloud start at the Heart and dissolve at the pillars,
    /// and asked twice for a lower start.</summary>
    private const int HeartSparkleRisePerMille = 622;
    private const int HeartSparkleOriginRaw = 1024;
    private readonly bool _captureAtEdges;
    private readonly Func<ViewEffectRequest, CaptureEdges>? _captureEdges;
    private long _lastUpdateMilliseconds;
    private int _lastEmitterId;
    private readonly Dictionary<PlayerId, EffectTime> _heartRevealReadyAt = [];
    private readonly HashSet<PlayerId> _heartsWaitingForPlugBurst = [];
    private const ushort HeartPlugGroupExplosionEffectId = 215;

    // The 2048-entry trig table is Q16 fixed-point: 65536 per full speed (Trig).
    private const int TrigTableScale = 65536;

    /// <summary>One quarter turn of the 2048-entry trig table: the cos table is the sin table shifted
    /// by this many entries (the native cos table at 0x006C1C88, Q2115).</summary>
    private const int TrigQuarterTurn = 512;

    public RoomConstructionParticles(GameDatabase database, ulong seed, Func<EffectTime> clock,
        Func<RoomConstructionEffect, bool>? visible = null,
        Func<ViewEffectRequest, bool>? effectVisible = null,
        Func<FpPosition3, Fp32>? floorHeight = null,
        TerrainDebrisStyle terrainDebrisStyle = TerrainDebrisStyle.Native,
        CaptureEffectStyle captureEffectStyle = CaptureEffectStyle.Native,
        Func<ViewEffectRequest, CaptureEdges>? captureEdges = null,
        HeartSparkleStyle heartSparkleStyle = HeartSparkleStyle.Native,
        Func<string, IReadOnlyList<EffectGroupPart>?>? groupParts = null,
        Func<int, uint, EffectAttachment>? attachment = null,
        Func<ShotId, ShotEffectAttachment>? shotAttachment = null,
        Func<ViewEffectRequest, bool>? cameraVisible = null,
        Func<TilePos, TerrainFlags>? terrainFlags = null,
        Func<TilePos, bool>? solidTile = null,
        Func<CreatureId, Fp32?>? creatureGroundHeight = null,
        PlayerId? viewer = null,
        EffectPointResolver? placement = null)
    {
        _placement = placement;
        TerrainDebris = terrainDebrisStyle;
        CaptureEffects = captureEffectStyle;
        HeartSparkles = heartSparkleStyle;
        _viewer = viewer;
        _groupParts = groupParts;
        _creatureGroundHeight = creatureGroundHeight;
        _attachment = attachment;
        _shotAttachment = shotAttachment;
        _cameraVisible = cameraVisible;
        _terrainFlags = terrainFlags;
        _solidTile = solidTile;
        _pillarHeightHeartSparkles = heartSparkleStyle == HeartSparkleStyle.PillarHeight;
#pragma warning disable IDE0306 // Preserve the existing HashSet constructor and growth behavior.
        _heartManaEffects = new HashSet<ushort>(database.Rooms.Values.Where(r => r.TypeId == RoomTypeId.DungeonHeart)
            .Select(r => r.CreatedObjectEffectId).Where(id => id != 0));
#pragma warning restore IDE0306
        _database = database;
        _random = new SimRandom(new Dk2Lcg(unchecked((uint)seed)));
        _visible = visible;
        _effectVisible = effectVisible;
        _floorHeight = floorHeight ?? (_ => new Fp32(Fp32.One));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _captureAtEdges = captureEffectStyle == CaptureEffectStyle.Edges;
        _captureEdges = captureEdges;
        _crumblingEffects = terrainDebrisStyle == TerrainDebrisStyle.Crumbling
#pragma warning disable IDE0306 // Preserve the existing HashSet constructor and growth behavior.
            ? new HashSet<ushort>(database.Terrain.Values.Select(t => t.DestroyedEffectId).Where(id => id != 0))
#pragma warning restore IDE0306
            : [];
        _lastUpdateMilliseconds = _clock().Milliseconds;
    }

    public IReadOnlyList<ConstructionParticle> Particles
    {
        get
        {
            return _particles;
        }
    }

    // The styles this model was built with, for the tests of the adapters' choice (EffectDrawList).
    internal TerrainDebrisStyle TerrainDebris { get; }
    internal CaptureEffectStyle CaptureEffects { get; }
    internal HeartSparkleStyle HeartSparkles { get; }

    /// <summary>Raised for each request that passes DK2's creation gates (<c>View_CreateVisibleEffect</c>,
    /// <c>0x00440420</c>: the effect exists, the tile is explored or seen, and the camera test passes or the
    /// effect has flag <c>0x8000</c>), whether or not this model can draw it: where DK2's callers test the
    /// creation result, as the Casino party's pop does.</summary>
    public Action<ViewEffectRequest>? EffectCreated { get; set; }

    public bool ReadsDetail
    {
        get
        {
            return false;
        }
    }

    public void Emit(in SimEvent simEvent)
    {
        if (simEvent.ElectrifiedCreature is CreatureId creature)
        {
            if (!_creatureLightning.TryGetValue(creature, out CreatureLightningVisual? visual))
            {
                _creatureLightning.Add(creature, visual = new CreatureLightningVisual());
            }

            visual.Ignite(simEvent.Tick);
        }
        if (simEvent.EffectRequest is ViewEffectRequest request)
        {
            Request(request);
        }
        else if (simEvent.ConstructionEffect is RoomConstructionEffect construction)
        {
            if ((_visible != null && !_visible(construction))
                || !_database.Effects.TryGetValue(RoomConstructionEffect.DefinitionId, out EffectDef? definition)
                || definition.GenerationType != 4)
            {
                return;
            }

            AdvanceTo(_clock());
            var point = new FpPosition3(new Fp32(CreatureState.CentreOf(construction.Tile.X)),
                new Fp32(CreatureState.CentreOf(construction.Tile.Y) - 128), construction.Height);
            EmitWave(definition, new ViewEffectRequest(new EffectId(RoomConstructionEffect.DefinitionId), construction.Owner, point));
        }
    }

    public void Request(in ViewEffectRequest incoming)
    {
        ViewEffectRequest request = incoming.HeightSpace == EffectHeightSpace.AboveGround
            ? incoming with { Position = incoming.Position with { Z = new Fp32(incoming.Position.Z.Raw
                + (_creatureGroundHeight?.Invoke(incoming.GroundCreatureId) ?? _floorHeight(incoming.GroundAnchor ?? incoming.Position)).Raw) },
                HeightSpace = EffectHeightSpace.Absolute } : incoming;
        if (request.Placement.Kind != EffectPlacementKind.None && !TryPlace(ref request))
        {
            return;
        }

        // 0x00441060 floats an amount for the local viewer only; a null viewer shows every player's.
        if (request.Amount.HasValue && _viewer is PlayerId viewer && request.Owner != viewer)
        {
            return;
        }

        if (!_database.Effects.TryGetValue(request.EffectId.Value, out EffectDef? definition)
            || !AllowsEffect(request, definition))
        {
            return;
        }

        EffectCreated?.Invoke(request);
        if (!SupportsEffect(definition))
        {
            return;
        }

        AdvanceTo(_clock());
        if (request.EffectId.Value == HeartIntroRules.StartLevelEffectId)
        {
            _heartRevealReadyAt[request.Owner] = new EffectTime(
                _clock().Milliseconds + HeartIntroRules.SequenceSeconds * 1000);
            _heartsWaitingForPlugBurst.Add(request.Owner);
        }
        if (HeartPlugBlocksMana(request))
        {
            return;
        }

        AddEmitterChain(definition, request);
    }
    /// <summary>The one-shot placement (<see cref="EffectPlacement"/>): the effect takes the point's x and y and its z, or the floor's
    /// under it, and a heading from its own position to the point, once, as it is requested. False when the point is not found and the
    /// request requires it (DK2 asks nothing then); otherwise a request with no point stays where the simulation put it.</summary>
    private bool TryPlace(ref ViewEffectRequest request)
    {
        EffectPlacement placement = request.Placement;
        if (_placement != null && _placement(in placement, out FpPosition3 point))
        {
            Fp32 z = (placement.Flags & EffectPlacementFlags.FloorUnderPoint) != 0 ? _floorHeight(point) : point.Z;
            Dk2Angle heading = (placement.Flags & EffectPlacementFlags.HeadingFromPosition) == 0 ? request.Heading
                : new Dk2Angle((ushort)(Bearing.Of(point.X.Raw - request.Position.X.Raw, point.Y.Raw - request.Position.Y.Raw) & Bearing.Mask));
            request = request with { Position = new FpPosition3(point.X, point.Y, z), Heading = heading, Placement = default };
            return true;
        }

        if ((placement.Flags & EffectPlacementFlags.RequirePoint) != 0)
        {
            return false;
        }

        request = request with { Placement = default };
        return true;
    }

    /// <summary>Shows local pickup feedback on the click frame, before the next effect-clock step.</summary>
    public void RequestPickupDust(in ViewEffectRequest request)
    {
        if (request.EffectId.Value != MovementDustSystem.FootDustEffectId)
        {
            throw new ArgumentException("Pickup feedback requires dust.", nameof(request));
        }

        int previousId = _lastEmitterId;
        Request(request);
        for (int i = _emitters.Count - 1; i >= 0 && _emitters[i].Id > previousId; i--)
        {
            Emitter emitter = _emitters[i];
            emitter.Age++;
            Generate(emitter);
            emitter.Health--;
        }
    }

    private bool AllowsEffect(ViewEffectRequest request, EffectDef definition)
    {
        return request.Visibility == EffectVisibility.Ungated
        || ((_effectVisible == null || _effectVisible(request))
            && ((definition.Flags & 0x8000) != 0 || _cameraVisible == null || _cameraVisible(request)));
    }

    private bool HeartPlugBlocksMana(ViewEffectRequest request)
    {
        if (!_heartManaEffects.Contains(request.EffectId.Value))
        {
            return false;
        }

        if (_heartRevealReadyAt.TryGetValue(request.Owner, out EffectTime readyAt)
            && (_clock().Milliseconds < readyAt.Milliseconds
                || _heartsWaitingForPlugBurst.Contains(request.Owner)))
        {
            return true;
        }
        // The opening uses its own clock: wait for the intact/cracked lid (heart-intro.md section 2),
        // including its last child, rather than letting a simulation turn expose mana through it.
        foreach (Emitter emitter in _emitters)
        {
            if (emitter.Request.Owner == request.Owner && (emitter.Definition.Flags & 0x40) == 0
                && (emitter.Definition.GenerateIds.Contains((ushort)406)
                    || emitter.Definition.GenerateIds.Contains((ushort)403)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>An effect instance and, created with it, its Next effects (<c>0x00440350</c> loops
    /// over <c>NextEffectId</c> at the same position, owner and heading), each with its group parts.
    /// Only the first id passed the visibility test; the rest never are.</summary>
    private void AddEmitterChain(EffectDef definition, ViewEffectRequest request)
    {
        EffectDef? next = definition;
        for (int link = 0; next != null && link < LongestChain; link++)
        {
            if (SupportsEffect(next))
            {
                AddEmitter(next, request, first: link == 0);
            }

            next = next.NextEffectId != 0 && _database.Effects.TryGetValue(next.NextEffectId, out EffectDef? chained)
                ? chained : null;
        }
    }

    private void AddEmitter(EffectDef definition, ViewEffectRequest request, bool first)
    {
        if (definition.EffectId == HeartPlugGroupExplosionEffectId)
        {
            _heartsWaitingForPlugBurst.Remove(request.Owner);
        }
        // Only the instance the caller was handed is tied to a thing (0x004810E0 writes its +0x133).
        Emitter emitter = CreateEmitter(definition, first
            ? request with { EffectId = new EffectId(definition.EffectId) }
            : request with { EffectId = new EffectId(definition.EffectId), AttachedCreatureId = 0, AttachPoint = 0,
                AttachedShotId = ShotId.None, CarriedVelocity = null, LaunchVelocity = null, RemoveWithShot = false });
        _emitters.Add(emitter);
        SpawnDirectSprite(emitter);
        SpawnGroupParts(emitter);
    }

    /// <summary>The parts of an effect with a group art (type 8; <c>0x004347E0</c>): one element of
    /// the first generated id per member, at the instance's position plus the member's offset, the
    /// instance's heading plus a half turn, spinning by the effect's spin range, linked as children.</summary>
    private void SpawnGroupParts(Emitter emitter)
    {
        EffectDef effect = emitter.Definition;
        if (effect.ArtResource.Type != 8 || _groupParts == null || effect.GenerateIds.Count == 0
            || effect.GenerateIds[0] == 0
            || !_database.EffectElements.TryGetValue(effect.GenerateIds[0], out EffectElementDef? element))
        {
            return;
        }

        IReadOnlyList<EffectGroupPart>? parts = _groupParts(effect.ArtResource.Name);
        if (parts == null)
        {
            return;
        }

        foreach (EffectGroupPart part in parts)
        {
            FpPosition3 at = emitter.Request.Position;
            ViewEffectRequest request = emitter.Request with
            {
                Position = new FpPosition3(new Fp32(at.X.Raw + part.OffsetXRaw), new Fp32(at.Y.Raw + part.OffsetYRaw),
                    new Fp32(at.Z.Raw + part.OffsetHeightRaw)),
            };
            ConstructionParticle? particle = EmitElement(element, effect, request, null, emitter, atExactPoint: true);
            if (particle == null)
            {
                continue;
            }

            particle.HeadingRaw = particle.PreviousHeadingRaw = (particle.HeadingRaw + 0x400) & 2047;
            particle.MeshEntry = part.MeshEntry;
        }
    }

    private Emitter CreateEmitter(EffectDef definition, ViewEffectRequest request)
    {
        FpPosition3 point = request.Position;
        int floor = _floorHeight(point).Raw;
        if (point.Z.Raw < floor)
        {
            point = point with { Z = new Fp32(floor) };
        }

        int health = DrawInclusive(definition.MinHp, definition.MaxHp);
        int speed = DrawInclusive(definition.MinSpeedXy, definition.MaxSpeedXy);
        var emitter = new Emitter(++_lastEmitterId, definition, request with { Position = point },
            health,
            // Launch components: DK2 floors the signed speed-times-trig quotient toward minus
            // infinity and negates the vertical one only after that flooring (0x0043497B-0x004349AA,
            // Q2115): X takes the sin table, Y the cos table.
            velocityX: LaunchComponent(speed, Trig(request.Heading.Raw)) + (request.LaunchVelocity?.X.Raw ?? 0),
            velocityY: -LaunchComponent(speed, Trig(request.Heading.Raw + TrigQuarterTurn)) + (request.LaunchVelocity?.Y.Raw ?? 0),
            velocityZ: DrawInclusive(definition.MinSpeedYz, definition.MaxSpeedYz) + (request.LaunchVelocity?.Z.Raw ?? 0));
        // 0x004347E0: a light whose descriptor has flag 1 (the loader 0x004358C0 sets it for any
        // RGB) is created at intensity 0x80, its colour starting at the base (0x0043A1E0), and given
        // the FadeDuration ramp of the first of definition flags 0x800, 0x1000, 0x2000 it carries.
        KwdLight light = definition.Light;
        emitter.HasLight = (light.Flags & 1) != 0 || (light.Red | light.Green | light.Blue) != 0;
        int fade = definition.FadeDuration;
        if (emitter.HasLight)
        {
            if ((definition.Flags & 0x800) != 0)
            {
                if (fade != 0)
                {
                    (emitter.Ramp, emitter.RampSteps, emitter.RampCounter) = (LightRamp.In, fade, 0);
                }
            }
            else if ((definition.Flags & 0x1000) != 0)
            {
                if (fade != 0)
                {
                    (emitter.Ramp, emitter.RampSteps, emitter.RampCounter) = (LightRamp.Out, fade, fade);
                }
            }
            else if ((definition.Flags & 0x2000) != 0 && fade > 1)
            {
                (emitter.Ramp, emitter.RampSteps, emitter.RampCounter) = (LightRamp.InThenOut, fade >> 1, 0);
            }
        }
        emitter.RampShown = emitter.RampSteps;
        return emitter;
    }

    private void EmitWave(EffectDef effect, ViewEffectRequest request, CaptureEdges? captureBoundary = null,
        Emitter? parent = null)
    {
        CaptureEdges? edges = _captureAtEdges
            && effect.EffectId == CaptureEffectLayout.RoomEffectId
            ? captureBoundary ?? _captureEdges?.Invoke(request) ?? CaptureEdges.All : null;
        if (edges == CaptureEdges.None)
        {
            return;
        }
        // 0x004386F0: the randomness test draws value + 1 every update even when the value is zero
        // (0x00438856), so a nonzero value lets a wave through one update in (value + 1) and the
        // stream advances either way.
        if (_random.NextInt(effect.GenerateRandomness + 1) != 0)
        {
            return;
        }

        int lastSlot = effect.GenerateIds.Count - 1;
        while (lastSlot >= 0 && effect.GenerateIds[lastSlot] == 0)
        {
            lastSlot--;
        }

        if (lastSlot < 0)
        {
            return;
        }

        void EmitSlot(int slot)
        {
            if ((effect.Flags & 0x40) != 0)
            {
                // Flag 0x40: the generated ids are effects, created as top-level instances at the
                // element origin draw, not linked to this one (0x004386F0 through vtable +0x94, which
                // forwards to the gated 0x00440420, Q2119). The child request carries the generated
                // id and point; the heading is the def+0x43 (DirectionalSpread) draw, the parent's
                // added with flag 0x400. A child is refused off the map, on solid ground, out of
                // camera unless flag 0x8000, or unexplored.
                if (_database.Effects.TryGetValue(effect.GenerateIds[slot], out EffectDef? generated))
                {
                    FpPosition3 at = DrawOrigin(effect, request.Position);
                    ViewEffectRequest child = request with
                    {
                        EffectId = new EffectId(generated.EffectId),
                        Position = at,
                        Heading = new Dk2Angle((ushort)((DrawAngularOffset(effect.DirectionalSpread * 8).Value
                            + ((effect.Flags & 0x400) != 0 ? request.Heading.Value : 0)) & 2047)),
                        AttachedCreatureId = 0,
                        AttachPoint = 0,
                        AttachedShotId = ShotId.None,
                        CarriedVelocity = null,
                        RemoveWithShot = false,
                        Visibility = EffectVisibility.Gated,
                    };
                    if (!AllowsEffect(child, generated))
                    {
                        return;
                    }
                    int start = _emitters.Count;
                    AddEmitterChain(generated, child);
                    if ((effect.Flags & 0x100) != 0 && _emitters.Count > start)
                    {
                        AddInheritedVelocity(_emitters[start], parent, request);
                    }
                }
                return;
            }
            if (_database.EffectElements.TryGetValue(effect.GenerateIds[slot], out EffectElementDef? element))
            {
                EmitElement(element, effect, request, edges, parent, inheritVelocity: (effect.Flags & 0x100) != 0);
            }
        }
        for (int pass = 0; pass < effect.ElementsPerTurn; pass++)
        {
            if ((effect.Flags & 0x400) != 0)
            {
                EmitSlot(_random.NextInt(lastSlot + 1));
            }
            else
            {
                for (int slot = lastSlot; slot >= 0; slot--)
                {
                    EmitSlot(slot);
                }
            }
        }
    }

    private static int OriginHeight(ushort raw)
    {
        return unchecked((short)raw) * 16;
    }

    /// <summary>The type-4 origin draw (<c>0x00435660</c>): a point within the effect's origin ring,
    /// raised by its height range, about <paramref name="around"/>.</summary>
    private FpPosition3 DrawOrigin(EffectDef effect, FpPosition3 around)
    {
        // 0x00435660: the origin draws the angle before the radius, then the height.
        double angle = _random.NextInt(2048) * Math.PI / 1024;
        int radius = DrawExclusive(effect.InnerOriginRange * 23, effect.OuterOriginRange * 23);
        return new FpPosition3(new Fp32(around.X.Raw + (int)(Math.Sin(angle) * radius)),
            new Fp32(around.Y.Raw - (int)(Math.Cos(angle) * radius)),
            new Fp32(around.Z.Raw + DrawExclusive(OriginHeight(effect.LowerHeightLimit), OriginHeight(effect.UpperHeightLimit))));
    }

    /// <param name="atExactPoint">A group part (0x004352E0 given a ready position): no origin ring,
    /// height or orientation draw, as for a replacement.</param>
    private ConstructionParticle? EmitElement(EffectElementDef element, EffectDef effect, ViewEffectRequest request, CaptureEdges? edges,
        Emitter? parent = null, ConstructionParticle? replaced = null, bool atExactPoint = false,
        bool exactOrigin = false, bool inheritVelocity = false)
    {
        bool drawn = replaced == null && !atExactPoint && !exactOrigin;
        // 0x00435660: the origin draws the angle before the radius, then the height.
        double angle = drawn ? _random.NextInt(2048) * Math.PI / 1024 : 0;
        int radius = drawn ? DrawExclusive(effect.InnerOriginRange * 23, effect.OuterOriginRange * 23) : 0;
        int x = request.Position.X.Raw + (int)(Math.Sin(angle) * radius);
        int y = request.Position.Y.Raw - (int)(Math.Cos(angle) * radius);
        int height = request.Position.Z.Raw + (drawn
            ? DrawExclusive(OriginHeight(effect.LowerHeightLimit), OriginHeight(effect.UpperHeightLimit)) : 0);
        int heading = ((!drawn || (effect.Flags & 0x400) == 0 ? request.Heading.Value : 0) + (drawn
            ? DrawAngularOffset(effect.OrientationRange * 8).Value : 0)) & 2047;
        int speed = DrawInclusive(element.MinSpeedXy, element.MaxSpeedXy);
        int velocityHeading = _random.NextInt(2048);
        if (effect.DirectionalSpread != 0)
        {
            velocityHeading = (heading + _random.NextInt(effect.DirectionalSpread * 8)
                - effect.DirectionalSpread * 4) & 2047;
        }

        int frames = element.ArtResource.Unknown_0044.Length >= 10
            ? BitConverter.ToUInt16(element.ArtResource.Unknown_0044.ToArray(), 8) : 0;
        int phase = (element.ArtResource.Flags & 0x24) == 0x24 && frames > 0
            ? _random.NextInt(frames) * (4096 / frames) : 0;
        int health = DrawInclusive(element.MinHp, element.MaxHp);
        int scale = DrawExclusive(element.MinScale, element.MaxScale);
        int scaleTarget = (short)(((long)scale * element.ScaleRatio) >> 12);
        int scaleIncrement = health > 0 ? (short)((scaleTarget - scale) / health) : 0;
        // 0x00435F20 (0x00436311): art type 1 is white; art flag 2 takes the owner's palette colour, otherwise the
        // element's RGB. Flag 0x80 is the play-once texture phase, not a colour bit.
        (byte red, byte green, byte blue) = element.ArtResource.Type == 1 ? ((byte)255, (byte)255, (byte)255)
            : (element.ArtResource.Flags & 0x2) != 0
            ? KeeperColour(request.Owner) : (element.Red, element.Green, element.Blue);
        var particle = new ConstructionParticle
        {
            Definition = element, XRaw = x, YRaw = y, HeightRaw = height,
            PreviousXRaw = x, PreviousYRaw = y, PreviousHeightRaw = height,
            // Launch components: the signed speed-times-trig quotient floors toward minus infinity, and the
            // vertical one is negated only after that flooring (0x0043610E-0x00436143, Q2118).
            VelocityX = LaunchComponent(speed, Trig(velocityHeading)),
            VelocityY = -LaunchComponent(speed, Trig(velocityHeading + 512)),
            VelocityZ = DrawInclusive(element.MinSpeedYz, element.MaxSpeedYz),
            Health = health, InitialHealth = health,
            AlphaFadeThreshold = health - health * element.FadePercentage / 100,
            InitialScale = scale, ScaleTarget = scaleTarget, ScaleIncrement = scaleIncrement,
            InitialPhase = phase, FrameDuration = (element.ArtResource.Flags & 4) != 0 ? frames : 0,
            Red = red, Green = green, Blue = blue,
            TakesLight = SpriteLighting.IsLit(element.ArtResource.Type),
            HeadingRaw = heading, PreviousHeadingRaw = heading,
        };
        if ((element.Flags & 0x40) != 0)
        {
            particle.HeadingRaw = particle.PreviousHeadingRaw = FlightHeading(particle.VelocityX, particle.VelocityY);
        }

        if (inheritVelocity)
        {
            FpPosition3 carried = request.CarriedVelocity ?? default;
            particle.VelocityX += carried.X.Raw + (parent?.VelocityX ?? 0);
            particle.VelocityY += carried.Y.Raw + (parent?.VelocityY ?? 0);
            particle.VelocityZ += carried.Z.Raw + (parent?.VelocityZ ?? 0);
        }
        if (replaced == null && _pillarHeightHeartSparkles && _heartManaEffects.Contains(effect.EffectId))
        {
            // Owner-requested presentation adjustment (ADR-0474, Q594); native motion remains the default.
            particle.VelocityZ = particle.VelocityZ * HeartSparkleRisePerMille / 1000;
            particle.HeightRaw = particle.PreviousHeightRaw = request.Position.Z.Raw + HeartSparkleOriginRaw;
        }
        if ((element.Flags & 16) != 0)
        {
            particle.SwayPhaseRaw = _random.NextInt(2048);
            particle.SecondSwayPhaseRaw = _random.NextInt(2048);
            particle.FallPhaseRaw = _random.NextInt(2048);
        }
        if (replaced == null && element.ArtResource.Type == 5 && _crumblingEffects.Contains(effect.EffectId))
        {
            // Owner-requested presentation adjustment; native motion remains the default (ADR-0449).
            particle.XRaw = request.Position.X.Raw + DrawExclusive(-1638, 1639);
            particle.YRaw = request.Position.Y.Raw + DrawExclusive(-1638, 1639);
            particle.HeightRaw = request.Position.Z.Raw + DrawExclusive(3072, 4097);
            particle.PreviousXRaw = particle.XRaw;
            particle.PreviousYRaw = particle.YRaw;
            particle.PreviousHeightRaw = particle.HeightRaw;
            particle.VelocityX = DrawExclusive(-1024, 1025);
            particle.VelocityY = DrawExclusive(-1024, 1025);
            particle.VelocityZ = -Math.Max(2048, Math.Abs(particle.VelocityZ));
            particle.InitialScale = particle.InitialScale * 2 / 3;
            particle.ScaleTarget = particle.ScaleTarget * 2 / 3;
            particle.ScaleIncrement = health > 0 ? (particle.ScaleTarget - particle.InitialScale) / health : 0;
        }
        if (edges.HasValue)
        {
            int count = 0;
            for (int bit = 1; bit <= 8; bit <<= 1)
            {
                if (((int)edges.Value & bit) != 0)
                {
                    count++;
                }
            }

            int selected = _random.NextInt(count);
            CaptureEdges edge = CaptureEdges.None;
            for (int bit = 1; bit <= 8; bit <<= 1)
            {
                if (((int)edges.Value & bit) != 0 && selected-- == 0) { edge = (CaptureEdges)bit; break; }
            }

            int along = DrawExclusive(-1984, 1985);
            particle.XRaw = request.Position.X.Raw + (edge == CaptureEdges.West ? -1984
                : edge == CaptureEdges.East ? 1984 : along);
            particle.YRaw = request.Position.Y.Raw + (edge == CaptureEdges.North ? -1984
                : edge == CaptureEdges.South ? 1984 : along);
            particle.PreviousXRaw = particle.XRaw;
            particle.PreviousYRaw = particle.YRaw;
            particle.VelocityX = particle.VelocityY = 0;
            particle.InitialScale = particle.InitialScale * 4 / 5;
            particle.ScaleTarget = particle.ScaleTarget * 4 / 5;
            particle.ScaleIncrement = health > 0 ? (particle.ScaleTarget - particle.InitialScale) / health : 0;
            particle.Red = (byte)(particle.Red * 4 / 5);
            particle.Green = (byte)(particle.Green * 4 / 5);
            particle.Blue = (byte)(particle.Blue * 4 / 5);
        }
        if (atExactPoint)
        {
            // A group part's size is its member record's, which the loader sets to 0x1000
            // (0x004358C0), not the element's scale range (396's is 0..0).
            particle.InitialScale = particle.ScaleTarget = Fp32.One;
            particle.ScaleIncrement = 0;
        }
        // 0x00435FDA positions against the floor before authored launch velocity and HP are
        // installed, for every element the allocator (0x004352E0) sends through this initializer,
        // group part included; the launch velocity is reinstalled afterwards (Q620).
        (int xLaunch, int yLaunch, int zLaunch) = (particle.VelocityX, particle.VelocityY, particle.VelocityZ);
        ApplyFloorContact(particle, initializing: true);
        (particle.VelocityX, particle.VelocityY, particle.VelocityZ) = (xLaunch, yLaunch, zLaunch);
        int spinRange = effect.SpriteSpinRateRange * 8;
        particle.HeadingSpinRaw = replaced?.HeadingSpinRaw ?? DrawAngularOffset(spinRange).Value;
        particle.PitchSpinRaw = replaced?.PitchSpinRaw ?? DrawAngularOffset(spinRange).Value;
        particle.RollSpinRaw = replaced?.RollSpinRaw ?? DrawAngularOffset(spinRange).Value;
        particle.PreviousHeightRaw = particle.HeightRaw;
        _particles.Add(particle);
        if (parent != null) { _parents.Add(particle, parent); parent.ChildCount++; }
        return particle;
    }

    public float Advance()
    {
        return AdvanceTo(_clock());
    }

    /// <summary>Runs one 50 ms update now, as if the last ran 50 ms earlier: a request that must
    /// show in the next frame (the Heart's plug lid before the first) gets its first wave at once.
    /// The clock is unmoved, so the next update is due when it was.</summary>
    public void UpdateNow()
    {
        _lastUpdateMilliseconds -= 50;
        AdvanceTo(new EffectTime(_lastUpdateMilliseconds + 51));
    }

    public float AdvanceTo(EffectTime now)
    {
        long elapsedMilliseconds = now.Milliseconds - _lastUpdateMilliseconds;
        if (elapsedMilliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(now));
        }

        if (elapsedMilliseconds <= 50)
        {
            return elapsedMilliseconds / 50f;
        }

        int elapsedUpdates = checked((int)(elapsedMilliseconds / 50));
        _lastUpdateMilliseconds += elapsedUpdates * 50L;
        FollowAttachments();
        int existingEmitters = _emitters.Count;
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            ConstructionParticle particle = _particles[i];
            particle.Health -= elapsedUpdates;
            SpawnElementNext(particle);
            particle.VisualUpdates++;
            particle.PreviousXRaw = particle.XRaw;
            particle.PreviousYRaw = particle.YRaw;
            particle.PreviousHeightRaw = particle.HeightRaw;
            particle.PreviousHeadingRaw = particle.HeadingRaw;
            particle.PreviousPitchRaw = particle.PitchRaw;
            particle.PreviousRollRaw = particle.RollRaw;
            particle.HeadingRaw = (particle.HeadingRaw + particle.HeadingSpinRaw) & 2047;
            particle.PitchRaw = (particle.PitchRaw + particle.PitchSpinRaw) & 2047;
            particle.RollRaw = (particle.RollRaw + particle.RollSpinRaw) & 2047;
            ApplyParentMotion(particle);
            int drag = 4096 - particle.Definition.AirFriction;
            particle.VelocityZ -= particle.Definition.Mass;
            particle.VelocityX = (int)((long)particle.VelocityX * drag / 4096);
            particle.VelocityY = (int)((long)particle.VelocityY * drag / 4096);
            particle.VelocityZ = (int)((long)particle.VelocityZ * drag / 4096);
            particle.XRaw += particle.VelocityX >> 4;
            particle.YRaw += particle.VelocityY >> 4;
            particle.HeightRaw += particle.VelocityZ >> 4;
            ApplyFallingSway(particle);
            if (!ApplyWallContact(particle) || !ApplyFloorContact(particle) || particle.Health <= 0)
            { RemoveParticle(i, particle); continue; }
            particle.UpdateFade();
        }
        for (int i = existingEmitters - 1; i >= 0; i--)
        {
            Emitter emitter = _emitters[i];
            emitter.Age += elapsedUpdates;
            int drag = 4096 - emitter.Definition.AirFriction;
            emitter.VelocityZ -= emitter.Definition.Mass;
            emitter.VelocityX = (int)((long)emitter.VelocityX * drag / 4096);
            emitter.VelocityY = (int)((long)emitter.VelocityY * drag / 4096);
            emitter.VelocityZ = (int)((long)emitter.VelocityZ * drag / 4096);
            FpPosition3 old = emitter.Request.Position;
            var point = new FpPosition3(new Fp32(old.X.Raw + (emitter.VelocityX >> 4)),
                new Fp32(old.Y.Raw + (emitter.VelocityY >> 4)), new Fp32(old.Z.Raw + (emitter.VelocityZ >> 4)));
            point = ApplyEmitterContact(emitter, old, point);
            emitter.Request = emitter.Request with { Position = point };
            if (emitter.Health > 0)
            {
                if (_captureAtEdges && !emitter.CaptureBoundary.HasValue
                    && emitter.Definition.EffectId == CaptureEffectLayout.RoomEffectId)
                {
                    emitter.CaptureBoundary = _captureEdges?.Invoke(emitter.Request) ?? CaptureEdges.All;
                }

                Generate(emitter);
            }
            if (emitter.Request.AttachedShotId == ShotId.None)
            {
                emitter.Health -= elapsedUpdates;
            }
        }
        foreach (ConstructionParticle particle in _particles)
        {
            if (particle.IsEmitterArt && _parents.TryGetValue(particle, out Emitter? parent))
            {
                particle.XRaw = parent.Request.Position.X.Raw;
                particle.YRaw = parent.Request.Position.Y.Raw;
                particle.HeightRaw = parent.Request.Position.Z.Raw;
            }
        }
        // The view update (0x0043BFE0) updates every effect, then every light (0x0043A2E0), then
        // removes the spent effects, whose lights go with them (0x004354F0, slot +0xA8 0x00439A20).
        // An effect created by a removal is first lit as created and stepped on the next update.
        foreach (Emitter emitter in _emitters)
        {
            if (emitter.HasLight)
            {
                for (int update = 0; update < elapsedUpdates; update++)
                {
                    StepLightRamp(emitter);
                }
            }
        }

        for (int i = _emitters.Count - 1; i >= 0; i--)
        {
            Emitter emitter = _emitters[i];
            if (emitter.Health <= 0 && emitter.ChildCount == 0)
            {
                // Removed only once its HP is gone and its last element has died (0x0043C041); the
                // removal creates the death effect where the instance now is (0x004354F0).
                _emitters.RemoveAt(i);
                if (emitter.Definition.DeathEffectId != 0
                    && _database.Effects.TryGetValue(emitter.Definition.DeathEffectId, out EffectDef? death))
                {
                    ViewEffectRequest request = emitter.Request with
                    {
                        EffectId = new EffectId(death.EffectId), AttachedShotId = ShotId.None,
                        AttachedCreatureId = 0, AttachPoint = 0, Visibility = EffectVisibility.Gated,
                        CarriedVelocity = null, SecondPoint = emitter.Request.Position, RemoveWithShot = false,
                    };
                    if (AllowsEffect(request, death))
                    {
                        AddEmitterChain(death, request);
                    }
                }
            }
        }
        return (now.Milliseconds - _lastUpdateMilliseconds) / 50f;
    }

    /// <summary>The attachment arm at the head of the effect update (<c>0x00434E80</c>): an effect tied
    /// to a creature takes the creature's point, and every element it has made moves by the same
    /// step. With the creature gone the tie is dropped (its slot is dead: <c>+0x133</c> and
    /// <c>+0x135</c> cleared); with the point not found this update, nothing moves.</summary>
    private void FollowAttachments()
    {
        FollowShotAttachments();
        if (_attachment == null)
        {
            return;
        }

        Dictionary<Emitter, (int X, int Y, int Z)>? moved = null;
        foreach (Emitter emitter in _emitters)
        {
            ViewEffectRequest request = emitter.Request;
            if (request.AttachedCreatureId == 0)
            {
                continue;
            }

            EffectAttachment found = _attachment(request.AttachedCreatureId, request.AttachPoint);
            if (!found.CreatureExists)
            {
                emitter.Request = request with { AttachedCreatureId = 0, AttachPoint = 0 };
                continue;
            }
            if (found.Point is not FpPosition3 point)
            {
                continue;
            }

            (int X, int Y, int Z) step = (point.X.Raw - request.Position.X.Raw, point.Y.Raw - request.Position.Y.Raw,
                point.Z.Raw - request.Position.Z.Raw);
            emitter.Request = request with { Position = point };
            if (step != default)
            {
                (moved ??= [])[emitter] = step;
            }
        }
        if (moved == null)
        {
            return;
        }

        foreach (ConstructionParticle particle in _particles)
        {
            if (!_parents.TryGetValue(particle, out Emitter? parent) || !moved.TryGetValue(parent, out (int X, int Y, int Z) step))
            {
                continue;
            }

            particle.XRaw += step.X;
            particle.YRaw += step.Y;
            particle.HeightRaw += step.Z;
        }
    }

    private bool ApplyFloorContact(ConstructionParticle particle, bool initializing = false)
    {
        int floor = _floorHeight(new FpPosition3(new Fp32(particle.XRaw), new Fp32(particle.YRaw), new Fp32(particle.HeightRaw))).Raw;
        if (particle.HeightRaw >= floor)
        {
            return true;
        }

        SpawnContactElement(particle, floorContact: true);
        if ((particle.Definition.Flags & 1) != 0 && !initializing)
        {
            return false;
        }

        particle.HeadingSpinRaw = particle.PitchSpinRaw = particle.RollSpinRaw = 0;
        if ((particle.Definition.Flags & 16) != 0)
        {
            particle.HeightRaw = floor;
            particle.VelocityX = particle.VelocityY = particle.VelocityZ = 0;
            return true;
        }
        int elasticity = unchecked((ushort)particle.Definition.Elasticity);
        particle.HeightRaw = floor + (int)((long)(floor - particle.HeightRaw) * elasticity / 65536);
        particle.VelocityX = (int)((long)particle.VelocityX * elasticity / 65536);
        particle.VelocityY = (int)((long)particle.VelocityY * elasticity / 65536);
        int bounce = -(int)((long)particle.VelocityZ * elasticity / 65536);
        particle.VelocityZ = bounce < 8192 ? (int)((long)bounce * bounce >> 13)
            : bounce < 131072 ? (int)((long)bounce * 247 >> 8) : bounce;
        return true;
    }

    private void RemoveParticle(int index, ConstructionParticle particle)
    {
        _parents.TryGetValue(particle, out Emitter? parent);
        if (parent != null
            && _database.EffectElements.TryGetValue(particle.Definition.DeathElementId, out EffectElementDef? death))
        {
            var point = new FpPosition3(new Fp32(particle.XRaw), new Fp32(particle.YRaw), new Fp32(particle.HeightRaw));
            EmitElement(death, parent.Definition,
                parent.Request with { Position = point, Heading = new Dk2Angle((ushort)particle.HeadingRaw) },
                null, parent, particle);
        }
        _particles.RemoveAt(index);
        if (_parents.Remove(particle) && parent != null)
        {
            parent.ChildCount--;
        }
    }

    private void ApplyParentMotion(ConstructionParticle particle)
    {
        if (!_parents.TryGetValue(particle, out Emitter? parent))
        {
            return;
        }

        if (_captureAtEdges && parent.CaptureBoundary.HasValue)
        {
            return;
        }

        int dx = particle.XRaw - parent.Request.Position.X.Raw;
        int dy = particle.YRaw - parent.Request.Position.Y.Raw;
        int whirlpool = unchecked((short)parent.Definition.WhirlpoolRate);
        if (whirlpool > 127)
        {
            whirlpool -= 256;
        }

        int circular = unchecked((short)parent.Definition.CircularPathRate);
        if (circular > 127)
        {
            circular -= 256;
        }

        int angle = whirlpool == 0 ? 0
            : (whirlpool * 16 << 7) / ((dx >> 5) * (dx >> 5) + 128 + (dy >> 5) * (dy >> 5));
        (int x, int y) first = RotateRelative((dx, dy),
            new Dk2Angle((ushort)(Math.Max(-1024, Math.Min(1023, angle)) & 2047)));
        (int x, int y) second = RotateRelative((dx, dy),
            new Dk2Angle((ushort)(Math.Max(-1024, Math.Min(1023, circular)) & 2047)));
        particle.XRaw += first.x - dx + second.x - dx;
        particle.YRaw += first.y - dy + second.y - dy;
    }

    private static (int X, int Y) RotateRelative((int X, int Y) offset, Dk2Angle heading)
    {
        int sin = Trig(heading.Raw), cos = Trig(heading.Raw + 512);
        return ((int)(((long)sin * offset.Y + (long)cos * offset.X) >> 16),
            (int)(((long)cos * offset.Y - (long)sin * offset.X) >> 16));
    }

    private void ApplyFallingSway(ConstructionParticle particle)
    {
        if ((particle.Definition.Flags & 16) == 0)
        {
            return;
        }

        int floor = _floorHeight(new FpPosition3(new Fp32(particle.PreviousXRaw), new Fp32(particle.PreviousYRaw),
            new Fp32(particle.PreviousHeightRaw))).Raw;
        if (particle.PreviousHeightRaw > floor)
        {
            particle.XRaw += (Trig(particle.SwayPhaseRaw) >> 6) >> 4;
            particle.YRaw += (Trig((particle.SecondSwayPhaseRaw & 1023) * 2) >> 6) >> 4;
            int sin = Trig(particle.FallPhaseRaw);
            // The square wraps in 32 bits, as DK2's does (0x004478BD), so the thing sinks (Q2246).
            particle.HeightRaw += -32 + (((unchecked(sin * sin) >> 16) << 6) >> 16)
                - ((Trig(particle.FallPhaseRaw + 512) << 5) >> 16);
        }
        particle.SwayPhaseRaw = (particle.SwayPhaseRaw + 32) & 2047;
        particle.SecondSwayPhaseRaw = (particle.SecondSwayPhaseRaw + 32) & 2047;
        particle.FallPhaseRaw = (particle.FallPhaseRaw + 64) & 2047;
    }

    private static int Trig(int heading)
    {
        return (int)(Math.Sin((heading & 2047) * Math.PI / 1024) * 65536);
    }

    /// <summary>The launch component (0x0043610E-0x00436143): DK2 multiplies the launch speed by the
    /// signed Q16 trig-table entry and floors the quotient toward minus infinity, so a negative
    /// component rounds away from zero. Callers negate the vertical component only after this
    /// flooring (Q2118).</summary>
    private static int LaunchComponent(int speed, int tableEntry)
    {
        long raw = (long)speed * tableEntry;
        long quotient = raw / TrigTableScale;
        if (raw % TrigTableScale < 0)
        {
            quotient--;
        }
        return (int)quotient;
    }

    private static (byte Red, byte Green, byte Blue) KeeperColour(PlayerId owner)
    {
        // Player tags currently equal Numbers (Q271); the native palette uses Number.
        (byte Red, byte Green, byte Blue) colour = ClassicKeeperPalette.Colour(owner);
        return ((byte)Math.Max(48, (int)colour.Red), (byte)Math.Max(48, (int)colour.Green),
            (byte)Math.Max(48, (int)colour.Blue));
    }

    private sealed class Emitter
    {
        public Emitter(int id, EffectDef definition, ViewEffectRequest request, int health,
                int velocityX, int velocityY, int velocityZ)
        {
            Id = id;
            Definition = definition;
            Request = request;
            Health = health;
            VelocityX = velocityX;
            VelocityY = velocityY;
            VelocityZ = velocityZ;
            RampSteps = 1;
            RampShown = 1;
        }

        public readonly int Id;
        public readonly EffectDef Definition;
        public ViewEffectRequest Request;
        public CaptureEdges? CaptureBoundary;
        public int Health;
        public int ChildCount;
        public int Age;
        public int VelocityX, VelocityY, VelocityZ;
        /// <summary>The instance's light (<c>+0x12B</c>) and its fade ramp: the mode (light
        /// <c>+0x134</c> bits 0x100 in, 0x200 out, 0x400 in then out), the steps (<c>+0x138</c>), the
        /// counter (<c>+0x13A</c>) and the step its colour was last scaled by (<c>+0x111</c>).</summary>
        public bool HasLight;
        public LightRamp Ramp;
        public int RampSteps, RampCounter, RampShown;
    }

    private enum LightRamp { Steady, In, Out, InThenOut }

    /// <summary>The colour ramp of <c>0x0043A2E0</c>, once per update: the colour is the base
    /// × counter / steps, then the counter moves; a rise that reaches the top holds (in) or turns
    /// to a fall (in then out), and a fall that reaches 0 holds there.</summary>
    private static void StepLightRamp(Emitter emitter)
    {
        switch (emitter.Ramp)
        {
            case LightRamp.In:
            case LightRamp.InThenOut:
                emitter.RampShown = emitter.RampCounter;
                if (emitter.RampCounter == emitter.RampSteps)
                {
                    emitter.Ramp = emitter.Ramp == LightRamp.In ? LightRamp.Steady : LightRamp.Out;
                }
                else
                {
                    emitter.RampCounter++;
                }

                break;
            case LightRamp.Out:
                emitter.RampShown = emitter.RampCounter;
                if (emitter.RampCounter != 0)
                {
                    emitter.RampCounter--;
                }
                else
                {
                    emitter.Ramp = LightRamp.Steady;
                }

                break;
        }
    }

    /// <summary>The light of every effect instance that has one, this update.</summary>
    public void CollectLights(List<EffectLightView> lights)
    {
        if (lights == null)
        {
            throw new ArgumentNullException(nameof(lights));
        }

        lights.Clear();
        foreach (Emitter emitter in _emitters)
        {
            if (!emitter.HasLight)
            {
                continue;
            }

            FpPosition3 at = emitter.Request.Position;
            lights.Add(new EffectLightView(emitter.Id, emitter.Definition.Light, emitter.Request.Owner,
                at.X.Raw, at.Y.Raw, at.Z.Raw, emitter.RampShown, emitter.RampSteps));
        }
    }

    private int DrawExclusive(int minimum, int maximum)
    {
        return maximum <= minimum
        ? minimum : minimum + _random.NextInt(maximum - minimum);
    }

    private Dk2Angle DrawAngularOffset(int count)
    {
        return count <= 0
        ? default : new Dk2Angle((ushort)((_random.NextInt(count) - count / 2) & 2047));
    }

    private int DrawInclusive(int minimum, int maximum)
    {
        return maximum <= minimum
        ? minimum : _random.NextInt(minimum, maximum);
    }
}

/// <summary>Finds the point of a one-shot placement as last drawn, in native position units (<see cref="EffectPlacement"/>); false
/// when its thing is not drawn or its model has no such point.</summary>
public delegate bool EffectPointResolver(in EffectPlacement placement, out FpPosition3 point);

/// <summary>What the view knows of an effect's tied creature this update: whether it still exists,
/// and its tagged point in native position units when found.</summary>
public readonly record struct EffectAttachment(bool CreatureExists, FpPosition3? Point)
{
    public static EffectAttachment Gone
    {
        get
        {
            return default;
        }
    }

    public static EffectAttachment At(FpPosition3 point)
    {
        return new EffectAttachment(true, point);
    }

    public static EffectAttachment NotFound
    {
        get
        {
            return new EffectAttachment(true, null);
        }
    }

    public static EffectAttachment AtPreviousBody(CreatureState? creature, Fp32 groundHeight)
    {
        return creature == null || CreatureDeathRules.IsCorpse(creature) ? Gone
            : At(new FpPosition3(new Fp32(creature.LastPosX), new Fp32(creature.LastPosY),
                // A height the simulation owns is already on its floor (Q795): ordinary floor plus it.
                new Fp32((CreaturePhysicsRules.OwnsHeight(creature) ? FloorHeightRules.Ordinary : groundHeight.Raw)
                    + creature.LastPosZ)));
    }
}

/// <summary>An effect instance's light this update: its descriptor, the instance's owner and point
/// (position units), and the ramp's step of its steps (equal when steady).</summary>
public readonly record struct EffectLightView(int Id, KwdLight Light, PlayerId Owner,
    float PosX, float PosY, float Height, int RampStep, int RampSteps);

/// <summary>A member of an effect's group art: the mesh entry it draws and its offset from the
/// instance, in position units (4096 a tile; height up).</summary>
public readonly record struct EffectGroupPart(string MeshEntry, int OffsetXRaw, int OffsetYRaw, int OffsetHeightRaw);

public sealed class ConstructionParticle
{
    public required EffectElementDef Definition { get; init; }
    /// <summary>A parent effect's own sprite key; empty for generated elements.</summary>
    public AssetRef SpriteAsset { get; internal set; }
    internal bool IsEmitterArt;

    /// <summary>The mesh entry a group part draws instead of its definition's art (null for every
    /// other particle): the renderer keys its mesh groups by it.</summary>
    public string? MeshEntry { get; internal set; }
    public int XRaw { get; internal set; }
    public int YRaw { get; internal set; }
    public int HeightRaw { get; internal set; }
    public int VelocityX { get; internal set; }
    public int VelocityY { get; internal set; }
    public int VelocityZ { get; internal set; }
    public int Health { get; internal set; }
    public int InitialHealth { get; internal set; }
    public int VisualUpdates { get; internal set; }
    public int InitialScale { get; internal set; }
    public int ScaleTarget { get; internal set; }
    public int ScaleIncrement { get; internal set; }
    public int InitialPhase { get; internal set; }
    public int FrameDuration { get; internal set; }
    public int PreviousXRaw { get; internal set; }
    public int PreviousYRaw { get; internal set; }
    public int PreviousHeightRaw { get; internal set; }
    // Native view angles and increments wrap at 2048 units per turn.
    public int HeadingRaw { get; internal set; }
    public int PitchRaw { get; internal set; }
    public int RollRaw { get; internal set; }
    public int PreviousHeadingRaw { get; internal set; }
    public int PreviousPitchRaw { get; internal set; }
    public int PreviousRollRaw { get; internal set; }
    public int HeadingSpinRaw { get; internal set; }
    public int PitchSpinRaw { get; internal set; }
    public int RollSpinRaw { get; internal set; }
    internal int SwayPhaseRaw;
    internal int SecondSwayPhaseRaw;
    internal int FallPhaseRaw;
    /// <summary>A sideways offset of the drawn sprite in camera space, in 1/4096 tile, positive to the
    /// viewer's right (element <c>+0x7D</c>, written by generation type 14 <c>0x00439480</c>); 0 for
    /// every element but a floating amount's digits.</summary>
    public int ScreenOffsetXRaw { get; internal set; }
    /// <summary>Whether the sprite's colour is its tint plus the radial term of its tile's lights
    /// (<c>0x0057F3D0</c> through <c>0x0057C080</c>), clamped at 255 a channel: art types 1 and 2
    /// (<see cref="SpriteLighting.IsLit"/>). Additive sprites (type 3) draw at their tint alone (Q609, ADR-0665).</summary>
    public bool TakesLight { get; internal set; }
    public byte Red { get; internal set; }
    public byte Green { get; internal set; }
    public byte Blue { get; internal set; }
    public byte Alpha { get; internal set; } = byte.MaxValue;
    internal int AlphaFadeThreshold { get; set; }

    /// <summary>The fade's render-item flag (0x00436566): only art types 2, 3 and 5 switch
    /// to source-alpha blending; other types still receive the stored alpha.</summary>
    public bool AlphaBlendOverride
    {
        get
        {
            return Alpha < byte.MaxValue && Definition.ArtResource.Type is AlphaSpriteArtType or AdditiveSpriteArtType or StaticMeshArtType;
        }
    }

    private const byte AlphaSpriteArtType = 2, AdditiveSpriteArtType = 3, StaticMeshArtType = 5;
    private const uint FadeFlag = 8;

    /// <summary>0x00436430: definition flag 8 gates both fades; RGB darkens separately from
    /// the alpha ramp below the lifetime threshold installed by 0x00435F20.</summary>
    internal void UpdateFade()
    {
        if ((Definition.Flags & FadeFlag) == 0 || Health <= 0)
        {
            return;
        }
        if (Math.Max(Red, Math.Max(Green, Blue)) >= Health)
        {
            Red = (byte)(Red * (Health - 1) / Health);
            Green = (byte)(Green * (Health - 1) / Health);
            Blue = (byte)(Blue * (Health - 1) / Health);
        }
        if (AlphaFadeThreshold > 0 && Health < AlphaFadeThreshold)
        {
            Alpha = (byte)(Health * byte.MaxValue / AlphaFadeThreshold);
        }
    }
    public int PhaseRaw
    {
        get
        {
            if (TexturePhaseRawOverride.HasValue)
            {
                return TexturePhaseRawOverride.Value;
            }

            if ((Definition.ArtResource.Flags & 4) == 0 || FrameDuration <= 0)
            {
                return 0;
            }

            int phase = InitialPhase + VisualUpdates * (4096 / FrameDuration);
            return (Definition.ArtResource.Flags & 0x80) != 0 ? Math.Min(4096, phase) : phase & 4095;
        }
    }
    internal int? TexturePhaseRawOverride;
    public int? MeshPhaseRaw { get; internal set; }
    public float RemainingSpriteLifetimeFraction
    {
        get
        {
            return 1f - Math.Min(PhaseRaw, 4095) / 4096f;
        }
    }

    public int ScaleRaw
    {
        get
        {
            return _parentScaleStep != 0 ? ParentScale()
                : (Definition.Flags & 6) == 0 ? InitialScale
                : ScaleIncrement >= 0 ? Math.Min(ScaleTarget, InitialScale + ScaleIncrement * VisualUpdates)
                : Math.Max(ScaleTarget, InitialScale + ScaleIncrement * VisualUpdates);
        }
    }

    private int _parentScaleStep, _parentScaleSteps;
    private bool _parentScaleReturns;

    internal void SetParentScaleRamp(int step, int steps, bool returns)
    {
        (_parentScaleStep, _parentScaleSteps, _parentScaleReturns) = (step, steps, returns);
    }

    /// <summary>A parent sprite's size after <see cref="VisualUpdates"/> steps of <c>0x004B3B40</c>:
    /// it moves by the step and stops on the target; a rise with the return bit (render info
    /// <c>+0x4C</c> 0x40) then falls to 0 at the target over the same number of steps.</summary>
    private int ParentScale()
    {
        int distance = ScaleTarget - InitialScale;
        int reach = distance / _parentScaleStep;
        if (reach * _parentScaleStep != distance)
        {
            reach++;
        }

        if (VisualUpdates < reach)
        {
            return InitialScale + _parentScaleStep * VisualUpdates;
        }

        int fall = _parentScaleReturns && _parentScaleStep > 0 ? ScaleTarget / _parentScaleSteps : 0;
        return Math.Max(0, ScaleTarget - fall * (VisualUpdates - reach));
    }
}
