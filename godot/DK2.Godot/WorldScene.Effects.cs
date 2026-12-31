// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Art.Kmf;
using DK2.Art.Textures;
using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Pathfinding;
using DK2.Presentation;
using DK2.Simulation;
using Godot;
using NVector3 = System.Numerics.Vector3;

namespace DK2.GodotAdapter;

/// <summary>Draws the shared CPU particle model and feeds it world requests, idle effects and local pickup dust.</summary>
public partial class WorldScene : ISimulationEventSink
{
    private EffectDrawList? _effects;
    private IEffectSpriteProvider? _effectSprites;
    private ISimulationEventSink? _effectDownstream, _effectSink;
    private TerrainEffectQueue? _terrainEffectQueue;
    private GameSimulation? _effectSimulation;
    // Replay queued terrain effects, then process loose gems, scene requests and the model.
    private EffectFrame? _effectFrame;
    private PlayerId _effectViewer;
    private readonly Dictionary<AssetRef, EffectSpriteBatch?> _effectBatches = new Dictionary<AssetRef, EffectSpriteBatch?>();
    private readonly EffectQuadBuffer _effectQuad = new EffectQuadBuffer();
    private readonly Dictionary<string, IReadOnlyList<EffectGroupPart>?> _groupParts = new Dictionary<string, IReadOnlyList<EffectGroupPart>?>();
    // A mesh particle's models by asset and group part entry, each with its own pool of drawn models.
    private readonly Dictionary<(AssetRef Key, string Entry), EffectMesh?> _effectMeshes = new Dictionary<(AssetRef Key, string Entry), EffectMesh?>();
    private readonly List<EffectMesh> _effectMeshList = new List<EffectMesh>();
    private static readonly Shader?[] SpriteShaders = new Shader?[3];
    private Rid _effectQuadMesh;

    /// <summary>Observe the real shot/effect requests before the first turn; camera entry itself emits nothing. Returns the
    /// view's sink for this scene's effects and prior observers. The host wraps it with <see cref="HandCursorEventSink"/>.</summary>
    public ISimulationEventSink OpenEffects(GameSimulation simulation, WorldView view, PlayerId viewer, ulong seed)
    {
        _effectSimulation = simulation;
        _effectThread = System.Environment.CurrentManagedThreadId;
        _effectDownstream = simulation.Events;
        _effectViewer = viewer;
        WorldState world = simulation.World;
        GameDatabase database = simulation.Database;
        _effects = new EffectDrawList(database, seed,
            clock: () => new EffectTime(_frameMilliseconds),
            visible: request => WorldEffectVisibility.Construction(world, view, request),
            effectVisible: request => WorldEffectVisibility.Effect(world, view, simulation.Navigation, viewer, request),
            floorHeight: point => view.GroundHeightAt(world, point),
            captureEdges: request => CaptureEffectLayout.Boundary(world, database, request),
            groupParts: GroupParts,
            // A mesh point the effect asks for (the stun's head, 5000; the finale's held gem, 8000) as last drawn
            // (CreatureHeadTable, 0x00434E80), else the creature's prior body point; the dazed stars sat at the floor
            // and effect 258 at the Reaper's feet while this ignored the point (Q907).
            attachment: (id, point) => point != 0 && world.CreatureById(id) is CreatureState tied && !CreatureDeathRules.IsCorpse(tied)
                && _frame.Heads.Attachment(new CreatureId(id), point) is { Point: not null } drawn
                ? drawn
                : EffectAttachment.AtPreviousBody(world.CreatureById(id),
                    world.CreatureById(id) is CreatureState creature ? view.CreatureEffectGround(world, creature) : default),
            shotAttachment: id => ShotEffectAttachment.Resolve(world, simulation.Navigation, id, _lightFraction),
            cameraVisible: EffectInPlacedCamera,
            terrainFlags: tile => world.Contains(tile) ? database.Terrain[world.Tile(tile).TerrainId].Flags : 0,
            solidTile: tile => !world.Contains(tile) || NavBytes.IsSolid(simulation.Navigation.NavByte(tile.X, tile.Y)),
            shotVisible: shot => WorldEffectVisibility.Shot(world, view, shot),
            creatureGroundHeight: id => world.CreatureById(id.Value) is CreatureState creature
                ? view.CreatureEffectGround(world, creature) : null,
            viewer: viewer,
            placement: ResolveEffectPoint);
        // Show dust for the local pickup immediately and skip the matching simulation event.
        RoomConstructionParticles model = _effects.Model;
        OpenLightning(model, view, unchecked((uint)seed));
        view.LocalPickups.DustRequested += request => model.RequestPickupDust(request);
        _terrainEffectQueue = new TerrainEffectQueue(world, database, simulation.Navigation,
            new LocalPickupEffectSink(view.LocalPickups, model));
        _effectSink = _terrainEffectQueue;
        _effectFrame = new EffectFrame(_effects, new LevelGemIdleEffects(database));
        return new VisibilityEventSink(view, world, viewer, this);
    }

    private readonly List<NVector3> _placementPoints = new List<NVector3>();
    // The thread that opened the effects: Godot ticks the simulation synchronously on it (InGameHud), which is what lets the object
    // resolver read _objects unlocked.
    private int _effectThread;

    /// <summary>The point of a one-shot placement (<see cref="EffectPlacement"/>) as last drawn, which the effect model asks as a request is made
    /// (world slot <c>+0x10C</c>, <c>0x0059D380</c>): a creature's from <see cref="CreatureHeadTable"/> (the clip as last drawn), an object's the
    /// first of its drawn model's points with that id (the playing clip's, else the static mesh's) moved by its drawn placement. The tick that
    /// asks runs on the main thread here (asserted in debug), so the object table is read directly; nothing allocates once the scratch list has grown.</summary>
    private bool ResolveEffectPoint(in EffectPlacement placement, out FpPosition3 point)
    {
        point = default;
        System.Diagnostics.Debug.Assert(System.Environment.CurrentManagedThreadId == _effectThread,
            "ResolveEffectPoint reads the object table unlocked: the tick that asks must run on the thread that opened the effects.");
        switch (placement.Kind)
        {
            case EffectPlacementKind.CreaturePoint:
                if (_frame.Heads.Attachment(new CreatureId(placement.ThingId), placement.Point).Point is FpPosition3 head)
                {
                    point = head;
                    return true;
                }

                return false;
            case EffectPlacementKind.ObjectPoint:
                if (!_objects.TryGetValue(placement.ThingId, out ModelSlot? slot))
                {
                    return false;
                }

                slot.CollectDrawnPoints(placement.Point, placement.Point, _placementPoints);
                if (_placementPoints.Count == 0)
                {
                    return false;
                }

                point = RenderWorld.ToNative(slot.ToRender(_placementPoints[0]));
                return true;
            default:
                return false;
        }
    }

    /// <summary>The level's sound (plan step 4): the Heart's beat and the creatures' steps the frame lets through, and the
    /// effects the model creates, such as a Casino party's pop. Set after
    /// <see cref="OpenEffects"/>.</summary>
    public LevelSoundDriver? Sound
    {
        get
        {
            return _sound;
        }

        set
        {
            _sound = value;
            if (_effects != null)
            {
                _effects.Model.EffectCreated = value == null ? null : value.EffectCreated;
            }
        }
    }
    private LevelSoundDriver? _sound;

    /// <summary>Test a one-tile sphere at <paramref name="point"/> in the view's space against the
    /// placed camera's frustum; everything counts before the camera is placed.</summary>
    private bool PointInPlacedCamera(System.Numerics.Vector3 point)
    {
        if (View == null)
        {
            return true;
        }

        ViewFrustum frustum = PlacedFrustum;
        for (int i = 0; i < 6; i++)
        {
            if (System.Numerics.Plane.DotCoordinate(frustum[i], point) < -1f)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Run the initial effect update before the first frame.</summary>
    public void StartEffects()
    {
        _effects?.Model.UpdateNow();
    }

    public bool ReadsDetail
    {
        get
        {
            return _effectDownstream is { ReadsDetail: true } || _effectSink is { ReadsDetail: true };
        }
    }

    public void Emit(in SimEvent simEvent)
    {
        _effectDownstream?.Emit(simEvent);
        _effectSink?.Emit(simEvent);
    }

    /// <summary>The members of a KMF group an effect flings (art type 8), with their offsets (<see cref="EffectGroupParts.Of"/>),
    /// read once; null when the install has no such group.</summary>
    private IReadOnlyList<EffectGroupPart>? GroupParts(string groupName)
    {
        if (_groupParts.TryGetValue(groupName, out IReadOnlyList<EffectGroupPart>? parts))
        {
            return parts;
        }

        parts = _art != null && _art.TryLoadGroup(groupName, out KmfGroup group) ? EffectGroupParts.Of(group) : null;
        _groupParts.Add(groupName, parts);
        return parts;
    }

    private bool EffectInPlacedCamera(ViewEffectRequest request)
    {
        if (View == null)
        {
            return true;
        }

        NVector3 point = RenderWorld.Ground(request.Position.X.Raw / 4096f,
            request.Position.Y.Raw / 4096f, request.Position.Z.Raw / 4096f);
        ViewFrustum frustum = PlacedFrustum;
        // Use the same one-tile sphere for the camera test.
        for (int i = 0; i < 6; i++)
        {
            if (System.Numerics.Plane.DotCoordinate(frustum[i], point) < -1f)
            {
                if (PreviewPose is not ClassicCameraPose preview)
                {
                    return false;
                }

                var second = ViewFrustum.FromPose(preview, PreviewViewport.Width / (float)PreviewViewport.Height, .05f);
                for (int j = 0; j < 6; j++)
                {
                    if (System.Numerics.Plane.DotCoordinate(second[j], point) < -1f)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        return true;
    }

    /// <summary>A Heart's beat let through: its mana effect (its sound is <see cref="Sound"/>'s).</summary>
    private void RequestHeartEffect(in ViewEffectRequest request)
    {
        _effectFrame?.RequestFromScene(request);
    }

    /// <summary>Step 1 of the frame's effect requests (<see cref="EffectFrame"/>), after the present and before the scene
    /// frame: replay queued terrain effects, then the loose gems' idle effects for the turns crossed.</summary>
    private void PresentEffects()
    {
        if (_effectSimulation != null)
        {
            _terrainEffectQueue?.Replay();
            _effectFrame?.AfterPresent(_effectSimulation.World);
        }
    }

    /// <summary>Step 3 of the frame's effect requests (<see cref="EffectFrame"/>): the shots' bodies, then the updates due,
    /// whose lights the frame's lighting takes.</summary>
    private void AdvanceEffects()
    {
        if (_effectFrame == null || _effectSimulation == null)
        {
            return;
        }

        _worldLights?.UpdateEffects(_effectFrame.Advance(_effectSimulation.World.Shots, _lightFraction), _torchFlags.IsCheapTorch());
    }

    /// <summary>The frame's particles: each sprite an item of its sheet's batch at its quad's centre, each mesh a pooled
    /// model; a particle on a tile the possession view hides is not drawn.</summary>
    private void DrawEffects()
    {
        if (!_previewPass)
        {
            foreach (EffectMesh mesh in _effectMeshList)
            {
                mesh.Used = 0;
            }
        }

        if (_effects != null && _art != null && _camera != null)
        {
            _effectSprites ??= new InstallEffectSpriteProvider(_effectSimulation!.Database, _art.LoadTexture);
            _effects.TileLights ??= _worldLights!.TryGetVisibleTable;
            _effects.Flicker ??= _worldLights!.Flicker;
            // The draw list is in RenderWorld's left-handed frame; reflect only at the upload boundary.
            System.Numerics.Vector3 right = RightHandedFrame.Point(new NVector3(_camera.GlobalBasis.X.X, _camera.GlobalBasis.X.Y, _camera.GlobalBasis.X.Z));
            System.Numerics.Vector3 up = RightHandedFrame.Point(new NVector3(_camera.GlobalBasis.Y.X, _camera.GlobalBasis.Y.Y, _camera.GlobalBasis.Y.Z));
            if (_previewPass && PreviewPose is ClassicCameraPose preview)
            {
                right = NVector3.Normalize(NVector3.Cross(preview.Up, preview.Forward));
                up = NVector3.Cross(preview.Forward, right);
            }
            float fraction = _effects.Fraction;
            EffectParticleStream particles = _effects.Particles;
            for (int i = 0; i < particles.Count; i++)
            {
                ConstructionParticle particle = particles[i];
                if (!PossessionTileVisible(new TilePos(particle.XRaw >> 12, particle.YRaw >> 12)))
                {
                    continue;
                }

                AssetRef key = _effects.GroupKey(particle);
                EffectGroupKind kind = EffectDrawList.Classify(particle.Definition, particle.MeshEntry);
                if (kind != EffectGroupKind.Sprite)
                {
                    if (!_previewPass)
                    {
                        DrawEffectMesh(particle, key, kind, fraction);
                    }

                    continue;
                }
                if (!_effectBatches.TryGetValue(key, out EffectSpriteBatch? batch))
                {
                    long loading = GC.GetAllocatedBytesForCurrentThread();
                    batch = EffectSpriteBatch.Create(this, _effectSprites, key, particle.Definition);
                    _effectBatches.Add(key, batch);
                    _itemGrowthBytes += GC.GetAllocatedBytesForCurrentThread() - loading;
                }
                if (batch == null)
                {
                    continue;
                }

                _effectQuad.Clear();
                if (batch.Shape.IsFlat)
                {
                    _effects.AddFlatQuad(_effectQuad, particle, fraction, batch.Frames);
                }
                else
                {
                    NVector3 at = EffectDrawList.Position(particle, fraction);
                    EffectBillboard billboard = _effects.Billboard(particle, at, batch.Shape, right, up);
                    EffectDrawList.AddBillboardQuad(_effectQuad, particle, billboard, right, up, batch.Frames);
                }
                batch.Add(this, particle, _effectQuad);
            }
        }
        // Only the models shown last frame and not this one are hidden.
        if (!_previewPass)
        {
            foreach (EffectMesh mesh in _effectMeshList)
        {
            for (int i = mesh.Used; i < mesh.Shown; i++)
                {
                    mesh.Slots[i].Node.Visible = false;
                }

                mesh.Shown = mesh.Used;
        }
        }
    }

    /// <summary>Draw the model at the particle's point, turn and
    /// scale, its surfaces lit by the element's tint more (<see cref="ObjectMaterialLook.InstanceTinted"/>; an additive one is
    /// at full white and takes none).</summary>
    private void DrawEffectMesh(ConstructionParticle particle, AssetRef key, EffectGroupKind kind, float fraction)
    {
        string entry = particle.MeshEntry ?? "";
        long loading = GC.GetAllocatedBytesForCurrentThread();
        if (!_effectMeshes.TryGetValue((key, entry), out EffectMesh? mesh))
        {
            mesh = EffectMesh.Load(this, particle, key, kind);
            _effectMeshes.Add((key, entry), mesh);
            if (mesh != null)
            {
                _effectMeshList.Add(mesh);
            }
        }
        if (mesh == null)
        {
            return;
        }

        ModelMesh? shown = mesh.Frame(this, mesh.Frames == null ? 0
            : EffectDrawList.MeshFrame(particle, mesh.Frames.Length, mesh.FramesPerSecond));
        if (shown == null)
        {
            return;
        }
        // A mesh keeps its own models, so a model changes its looks only with a type-6 model's frame.
        if (mesh.Used == mesh.Slots.Count)
        {
            var made = new ModelSlot(this, shown, "Effect" + mesh.Slots.Count, SlotKind.Effect);
            made.ApplyLooks();
            mesh.Slots.Add(made);
        }
        // Loading a model, building a frame or growing the pool is charged as growth (the exit report's split).
        _itemGrowthBytes += GC.GetAllocatedBytesForCurrentThread() - loading;
        ModelSlot slot = mesh.Slots[mesh.Used++];
        slot.Show(shown, shown.Mesh);
        slot.SetEffectLook(EffectDrawList.ModelLook(particle));
        float size = EffectDrawList.Size(particle);
        slot.Place(EffectDrawList.Position(particle, fraction), MeshOrientation.Particle(particle, fraction), new Vector3(size, size, size));
        if (mesh.Used > mesh.Shown)
        {
            slot.Node.Visible = true;
        }
    }

    // SceneFrame's step 8 draws the gem carrier's sparkle (0x0043A8E0) for the viewer.
    bool ISceneFrameHost.TakesGemSparkles
    {
        get
        {
            return _effects != null;
        }
    }

    void ISceneFrameHost.RequestGemSparkle(FpPosition3 point)
    {
        _effectFrame?.RequestFromScene(new ViewEffectRequest(new EffectId(CreatureView.GemDustSparkle.EffectId), _effectViewer, point));
    }

    // SceneFrame's step 9: the Reaper's burning feet (HornyFireFeet), as the sparkle is requested.
    void ISceneFrameHost.RequestMeshPointEffect(ushort effect, FpPosition3 point)
    {
        _effectFrame?.RequestFromScene(new ViewEffectRequest(new EffectId(effect), _effectViewer, point));
    }

    private void FreeEffects()
    {
        GD.Print("DK2.Godot effects: ", _effectBatches.Count, " sprite sheets, ", _effectMeshes.Count, " meshes, ",
            _effectFrames.Count, " model frames built, ", PooledEffectModels(), " pooled models");
        // The draws first: they hold the sheets' materials and the quad.
        FreeItems();
        FreeLightning();
        FreeTrails();
        FreeFlowers();
        foreach (EffectSpriteBatch? batch in _effectBatches.Values)
        {
            batch?.Free();
        }

        _effectBatches.Clear();
        foreach (EffectMesh mesh in _effectMeshList)
        {
            foreach (ModelSlot slot in mesh.Slots)
            {
                slot.Free();
            }
        }

        _effectMeshList.Clear();
        _effectMeshes.Clear();
        _effectFrames.Clear();
        _groupParts.Clear();
        if (_effectQuadMesh.IsValid)
        {
            RenderingServer.FreeRid(_effectQuadMesh);
        }

        _effectQuadMesh = default;
    }

    private int PooledEffectModels()
    {
        int count = 0;
        foreach (EffectMesh mesh in _effectMeshList)
        {
            count += mesh.Slots.Count;
        }

        return count;
    }

    /// <summary>A mesh particle's models: the element's model or group part, or each frame of a type-6 one, built on first
    /// use, with its authored rate, and the drawn models this frame takes in turn.</summary>
    private sealed class EffectMesh
    {
        public readonly List<ModelSlot> Slots = new List<ModelSlot>();
        public int Used, Shown;
        private readonly KmfModel? _animated;
        private readonly string _entry = "";
        private readonly ModelMesh? _still;
        public ModelMesh?[]? Frames { get; }
        public int FramesPerSecond { get; }

        private EffectMesh(ModelMesh still, int framesPerSecond) { _still = still; FramesPerSecond = framesPerSecond; }

        private EffectMesh(KmfModel animated, string entry, int frameCount, int framesPerSecond)
        {
            _animated = animated;
            _entry = entry;
            Frames = new ModelMesh?[frameCount];
            FramesPerSecond = framesPerSecond;
        }

        public static EffectMesh? Load(WorldScene scene, ConstructionParticle particle, AssetRef key, EffectGroupKind kind)
        {
            InstallArtProvider? art = scene._art;
            if (art == null)
            {
                return null;
            }

            int rate = EffectDrawList.AuthoredFramesPerSecond(particle.Definition);
            if (kind == EffectGroupKind.AnimatedMesh)
            {
                if (!art.TryResolve(key, out ResolvedAsset asset) || !art.TryLoadModel(asset, out KmfModel model)
                    || model.Animation is not { IsComplete: true } animation || animation.Frames.Count == 0)
                {
                    return null;
                }

                return new EffectMesh(model, asset.InstallEntry ?? "", animation.Frames.Count, rate);
            }
            ResolvedAsset still;
            bool found = particle.MeshEntry != null ? art.TryResolveEntry(particle.MeshEntry, out still) : art.TryResolve(key, out still);
            return found && scene.Model(still, lastFrame: false) is ModelMesh mesh ? new EffectMesh(mesh, rate) : null;
        }

        /// <summary>The model at <paramref name="frame"/>, built the first time it is drawn.</summary>
        public ModelMesh? Frame(WorldScene scene, int frame)
        {
            if (Frames == null)
            {
                return _still;
            }

            frame = Math.Clamp(frame, 0, Frames.Length - 1);
            return Frames[frame] ??= scene.EffectFrame(_animated!, _entry, frame);
        }
    }

    private readonly Dictionary<(string Entry, int Frame), ModelMesh> _effectFrames = new Dictionary<(string Entry, int Frame), ModelMesh>();

    /// <summary>Cache the mesh for a type-6 model's frame by entry.</summary>
    private ModelMesh EffectFrame(KmfModel model, string entry, int frame)
    {
        if (!_effectFrames.TryGetValue((entry, frame), out ModelMesh? built))
        {
            _effectFrames.Add((entry, frame), built = new ModelMesh(model, RenderMesh.FromModel(model, frame)));
        }

        return built;
    }

    /// <summary>One sprite sheet's batch: its frames side by side in one texture, its shape and its
    /// blend (<see cref="EffectDrawList.Blend"/>: ONE, ONE; SRCALPHA, INVSRCALPHA; or ONE, ZERO), drawn as blended items.</summary>
    private sealed class EffectSpriteBatch
    {
        private readonly Dictionary<EffectSpriteBlend, (ShaderMaterial Material, ItemBatch Items)> _batches = new Dictionary<EffectSpriteBlend, (ShaderMaterial, ItemBatch)>();
        private readonly ImageTexture _texture;
        private readonly EffectSpriteBlend _blend;
        public EffectSpriteShape Shape { get; }
        public int Frames { get; }

        private EffectSpriteBatch(WorldScene scene, ImageTexture texture, EffectSpriteResource sprite,
            EffectElementDef definition, int frames)
        {
            _texture = texture;
            Shape = EffectSpriteShape.Of(definition, sprite);
            Frames = frames;
            _blend = sprite.Blend;
            Items(scene, _blend);
        }

        private ItemBatch Items(WorldScene scene, EffectSpriteBlend requested)
        {
            if (_batches.TryGetValue(requested, out (ShaderMaterial Material, ItemBatch Items) cached))
            {
                return cached.Items;
            }
            int blend = requested == EffectSpriteBlend.Additive ? 0 : requested == EffectSpriteBlend.Alpha ? 1 : 2;
            SpriteShaders[blend] ??= GD.Load<Shader>(blend == 0 ? "res://Shaders/EffectSpriteAdd.gdshader"
                : blend == 1 ? "res://Shaders/EffectSpriteMix.gdshader" : "res://Shaders/EffectSpriteOpaque.gdshader");
            var material = new ShaderMaterial { Shader = SpriteShaders[blend] };
            material.SetShaderParameter("frame_texture", _texture);
            ItemBatch items = scene.CreateItemBatch(scene.EffectQuadMesh(), material.GetRid(),
                blend == 0 ? BlendedItemBlend.Additive : BlendedItemBlend.Ordered);
            _batches.Add(requested, (material, items));
            return items;
        }

        public static EffectSpriteBatch? Create(WorldScene scene, IEffectSpriteProvider provider, AssetRef key, EffectElementDef definition)
        {
            if (!provider.TryResolve(key, out ResolvedAsset asset) || !provider.TryGetSprite(asset, out EffectSpriteResource sprite)
                || !provider.TryLoadFrame(asset, 0, out RgbaImage? first))
            {
                return null;
            }

            int frames = sprite.StoredFrameCount, width = first.Width, height = first.Height;
            byte[] atlas = new byte[width * frames * height * 4];
            for (int frame = 0; frame < frames; frame++)
            {
                if (!provider.TryLoadFrame(asset, frame, out RgbaImage? image) || image.Width != width || image.Height != height)
                {
                    throw new InvalidOperationException("Effect sprite frames must have equal dimensions.");
                }

                for (int row = 0; row < height; row++)
                {
                    Buffer.BlockCopy(image.Pixels, row * width * 4, atlas, (row * width * frames + frame * width) * 4, width * 4);
                }
            }
            using var pixels = Image.CreateFromData(width * frames, height, false, Image.Format.Rgba8, atlas);
            return new EffectSpriteBatch(scene, ImageTexture.CreateFromImage(pixels), sprite, definition, frames);
        }

        /// <summary>One quad of <see cref="EffectQuadBuffer"/> (corners 0, 1 and 3 span it) as an instance at its centre.</summary>
        public void Add(WorldScene scene, ConstructionParticle particle, EffectQuadBuffer quad)
        {
            ReadOnlySpan<NVector3> vertices = quad.Vertices;
            Vector3 origin = ToGodot(RightHandedFrame.Point(vertices[0]));
            Vector3 x = ToGodot(RightHandedFrame.Point(vertices[1])) - origin;
            Vector3 y = ToGodot(RightHandedFrame.Point(vertices[3])) - origin;
            if (x.LengthSquared() <= 0 || y.LengthSquared() <= 0)
            {
                return;
            }

            EffectColour tint = quad.Colours[0];
            ItemBatch items = Items(scene, EffectDrawList.SpriteBlend(particle, _blend));
            scene.AddItem(items, origin + (x + y) * 0.5f, 0.5f * Mathf.Sqrt(x.LengthSquared() + y.LengthSquared()), new Transform3D(new Basis(x, y, x.Cross(y).Normalized()), origin),
                new Color(tint.Red / 255f, tint.Green / 255f, tint.Blue / 255f, tint.Alpha / 255f),
                new Color(quad.Uvs[0].X, quad.Uvs[1].X, quad.Uvs[0].Y, quad.Uvs[3].Y));
        }

        public void Free()
        {
            foreach ((ShaderMaterial Material, ItemBatch Items) batch in _batches.Values)
            {
                batch.Material.Dispose();
            }
            _texture.Dispose();
        }
    }

    /// <summary>The unit quad every effect sprite instance stretches, its corner at the origin (UV v up).</summary>
    private Rid EffectQuadMesh()
    {
        if (_effectQuadMesh.IsValid)
        {
            return _effectQuadMesh;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { Vector3.Zero, Vector3.Right, Vector3.Right + Vector3.Up, Vector3.Up };
        arrays[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 2, 3 };
        _effectQuadMesh = RenderingServer.MeshCreate();
        RenderingServer.MeshAddSurfaceFromArrays(_effectQuadMesh, RenderingServer.PrimitiveType.Triangles, arrays);
        return _effectQuadMesh;
    }
}
