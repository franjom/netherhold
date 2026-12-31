// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.


using DK2.Art;
using DK2.Art.Kmf;
using DK2.Core;
using DK2.Presentation;
using DK2.Simulation;
using Godot;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace DK2.GodotAdapter;

public partial class WorldScene
{
    private readonly ClassicShadowSourceSelector _creatureShadowSources = new ClassicShadowSourceSelector();
    // Apart, so that a creature coming or going does not move the objects' shadows to other receivers, which would redraw them.
    private readonly ShadowReceivers _creatureShadowReceivers = new ShadowReceivers(), _objectShadowReceivers = new ShadowReceivers();
    private NVector2[] _shadowVertices = [];
    private Shader? _creatureShadowShader;
    private QuadMesh? _creatureShadowQuad;
    private bool _creatureShadows;

    internal void SetCreatureShadows(bool enabled)
    {
        if (_creatureShadows == enabled)
        {
            return;
        }

        _creatureShadows = enabled;
        if (!enabled)
        {
            HideUnusedShadows(_creatureShadowReceivers, 0);
            HideUnusedShadows(_objectShadowReceivers, 0);
        }
    }

    /// <summary>The torch shadows of the creatures and of the objects defined to cast them (beds, the Call To Arms:
    /// <see cref="WorldView.CastsShadow"/>), the same quad for both (<c>0x00583CA0</c>, <c>0x00582180</c>).</summary>
    private void DrawModelShadows()
    {
        if (!_creatureShadows || _lightWorld == null || _lightView == null || View == null)
        {
            return;
        }

        int count = 0;
        foreach ((int id, CreatureSlot creature) in _creatures)
        {
            ModelSlot slot = creature.Slot;
            if (!slot.Node.Visible)
            {
                continue;
            }

            FpPosition3 point;
            if (_frontEndPreviewState != null && id == _frontEndPreview.Value)
            {
                CreatureView preview = _frontEndPreviewState.View;
                point = new FpPosition3(new Fp32(preview.PosX), new Fp32(preview.PosY), default);
            }
            else if (_lightWorld.CreatureById(id) is CreatureState state)
            {
                point = new FpPosition3(new Fp32(state.PosX), new Fp32(state.PosY), default);
            }
            else
            {
                continue;
            }

            CastShadows(slot, point, _creatureShadowReceivers, ref count);
        }

        HideUnusedShadows(_creatureShadowReceivers, count);
        count = 0;
        foreach (ModelSlot slot in _objects.Values)
        {
            if (slot.Node.Visible && _lightView.CastsShadow(slot.Pose.ObjectTypeId))
            {
                CastShadows(slot, new FpPosition3(new Fp32(slot.Pose.PosX), new Fp32(slot.Pose.PosY), default),
                    _objectShadowReceivers, ref count);
            }
        }

        HideUnusedShadows(_objectShadowReceivers, count);
    }

    private void CastShadows(ModelSlot slot, FpPosition3 point, ShadowReceivers receivers, ref int count)
    {
        IReadOnlyList<NVector3> vertices = slot.ShadowPositions(out PickBox bounds);
        if (PlacedFrustum.Excludes(bounds))
        {
            return;
        }

        _creatureShadowSources.Begin(bounds.Centre);
        foreach ((int key, NVector3 position) in _shadowTorches)
        {
            _creatureShadowSources.Offer(key, position);
        }

        if (_creatureShadowSources.Count == 0)
        {
            return;
        }

        float ground = _lightView!.GroundHeightAt(_lightWorld!, point).Raw / (float)Fp32.One;
        var caster = new ClassicShadowCaster(bounds.Centre, bounds.Extents.Length(), ground);
        for (int i = 0; i < _creatureShadowSources.Count; i++)
        {
            var source = new ClassicShadowSource(_creatureShadowSources.Source(i), _creatureShadowSources.FadeDistance);
            if (!ClassicMeshShadow.TryProject(caster, source, out ClassicShadowProjection projection))
            {
                continue;
            }

            CreatureShadowReceiver receiver = ShadowReceiverAt(receivers, count++);
            // A still model's silhouette from a still torch is the one already in the texture.
            bool still = slot.Animation == null && !slot.Moving;
            if (!still || !receiver.Holds(slot, caster, projection))
            {
                RasterizeCreatureShadow(receiver.Samples, slot, vertices, caster, projection);
                receiver.Upload(still ? slot : null, caster, projection);
            }

            receiver.Show(projection);
        }
    }

    private void RasterizeCreatureShadow(Span<byte> coverage, ModelSlot slot, IReadOnlyList<NVector3> vertices,
        in ClassicShadowCaster caster, in ClassicShadowProjection projection)
    {
        coverage.Clear();
        if (vertices.Count > _shadowVertices.Length)
        {
            Array.Resize(ref _shadowVertices, vertices.Count);
        }

        const float half = ClassicMeshShadow.TextureSize / 2f;
        float scale = half / caster.Radius;
        NVector3 cross = projection.CrossAxis * scale;
        NVector3 along = (projection.AlongAxis * MathF.Cos(projection.AngleRadians)
            + NVector3.UnitY * MathF.Sin(projection.AngleRadians)) * scale;
        for (int i = 0; i < vertices.Count; i++)
        {
            NVector3 relative = slot.ToRender(vertices[i]) - caster.Centre;
            _shadowVertices[i] = new NVector2(half + NVector3.Dot(relative, cross), half - NVector3.Dot(relative, along));
        }

        RenderMesh mesh = slot.ShadowMesh;
        for (int surface = 0; surface < mesh.Triangles.Count; surface++)
        {
            if (mesh.Blends[surface] != KmfBlend.Opaque)
            {
                continue;
            }

            int[] triangles = mesh.Triangles[surface];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                ClassicShadowCoverage.AddTriangle(coverage, _shadowVertices[triangles[i]], _shadowVertices[triangles[i + 1]],
                    _shadowVertices[triangles[i + 2]]);
            }
        }
        ClassicShadowCoverage.Resolve(coverage);
    }

    private CreatureShadowReceiver ShadowReceiverAt(ShadowReceivers receivers, int index)
    {
        if (index < receivers.All.Count)
        {
            return receivers.All[index];
        }

        _creatureShadowShader ??= GD.Load<Shader>("res://Shaders/CreatureShadow.gdshader");
        _creatureShadowQuad ??= new QuadMesh { Size = Vector2.One };
        var receiver = new CreatureShadowReceiver(_creatureShadowShader, _creatureShadowQuad);
        receivers.All.Add(receiver);
        AddChild(receiver.Node);
        return receiver;
    }

    private static void HideUnusedShadows(ShadowReceivers receivers, int count)
    {
        for (int i = count; i < receivers.Shown; i++)
        {
            receivers.All[i].Node.Hide();
        }

        receivers.Shown = count;
    }

    private void FreeCreatureShadows()
    {
        _creatureShadowReceivers.Free();
        _objectShadowReceivers.Free();
        _creatureShadowQuad?.Dispose();
        _creatureShadowShader?.Dispose();
    }

    private sealed class ShadowReceivers
    {
        public readonly List<CreatureShadowReceiver> All = new List<CreatureShadowReceiver>();
        public int Shown;

        public void Free()
        {
            foreach (CreatureShadowReceiver receiver in All)
            {
                receiver.Dispose();
            }

            All.Clear();
            Shown = 0;
        }
    }

    private sealed class CreatureShadowReceiver : IDisposable
    {
        private const int Size = ClassicMeshShadow.TextureSize;
        private const float GroundBias = .005f;
        private static readonly StringName SilhouetteParameter = "silhouette";
        private static readonly StringName StrengthParameter = "strength";

        private readonly Image _image;
        private readonly ImageTexture _texture;
        private readonly ShaderMaterial _material;
        public readonly byte[] Samples = new byte[Size * Size];
        public MeshInstance3D Node { get; }

        public CreatureShadowReceiver(Shader shader, QuadMesh quad)
        {
            _image = Image.CreateFromData(Size, Size, false, Image.Format.R8, Samples);
            _texture = ImageTexture.CreateFromImage(_image);
            _material = new ShaderMaterial { Shader = shader, RenderPriority = -10 };
            _material.SetShaderParameter(SilhouetteParameter, _texture);
            Node = new MeshInstance3D { Mesh = quad, MaterialOverride = _material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        }

        private ModelSlot? _slot;
        private RenderMesh? _model;
        private ClassicShadowCaster _caster;
        private ClassicShadowProjection _projection;

        public bool Holds(ModelSlot slot, in ClassicShadowCaster caster, in ClassicShadowProjection projection)
        {
            return ReferenceEquals(_slot, slot) && ReferenceEquals(_model, slot.ShadowMesh) && _caster == caster && _projection == projection;
        }

        /// <summary>Takes the samples just drawn; <paramref name="slot"/> null when the next frame must draw them again.</summary>
        public void Upload(ModelSlot? slot, in ClassicShadowCaster caster, in ClassicShadowProjection projection)
        {
            _slot = slot;
            _model = slot?.ShadowMesh;
            _caster = caster;
            _projection = projection;
            _image.SetData(Size, Size, false, Image.Format.R8, Samples);
            _texture.Update(_image);
        }

        public void Show(in ClassicShadowProjection projection)
        {
            Vector3 x = ToGodot(RightHandedFrame.Point(projection.CrossAxis * (2 * projection.HalfWidth)));
            Vector3 y = ToGodot(RightHandedFrame.Point(projection.AlongAxis * (2 * projection.HalfLength)));
            Node.Transform = new Transform3D(new Basis(x, y, Vector3.Up), ToGodot(RightHandedFrame.Point(projection.Centre)) + Vector3.Up * GroundBias);
            Node.SetInstanceShaderParameter(StrengthParameter, projection.Strength);
            Node.Show();
        }

        public void Dispose()
        {
            Node.QueueFree();
            _material.Dispose();
            _texture.Dispose();
            _image.Dispose();
        }
    }
}
