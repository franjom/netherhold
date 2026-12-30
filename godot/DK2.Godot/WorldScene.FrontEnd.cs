// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using DK2.Art;
using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Presentation;
using DK2.Simulation;
using NVector3 = System.Numerics.Vector3;

namespace DK2.GodotAdapter;

/// <summary>Draws the front-end level as the 3D station. Applies the scripted camera and picks campaign map markers from drawn triangles.</summary>
public partial class WorldScene
{
    private CreatureId _frontEndPreview;
    private FrontEndCreaturePreview? _frontEndPreviewState;

    /// <summary>The front end's camera this frame (<see cref="FrontEndSession.Pose"/>), drawn at the next
    /// <see cref="PlaceCamera"/>; null holds the last pose. Read only in a scene opened by <see cref="OpenFrontEnd"/>.</summary>
    public CameraPathPose? FrontEndPose { get; set; }

    /// <summary>Builds the station's world from <paramref name="station"/>'s view, with the front end's art added to the
    /// install's, and a camera the front end's paths place.</summary>
    public void OpenFrontEnd(string install, CampaignLevelData level, FrontEndStation station, PlayerId viewer)
    {
        OpenWorld(install, level, station.Simulation.World, station.View, viewer, FrontEndArt.Entries(level.Database));
        OpenCamera();
    }

    /// <summary>Draws the station's isolated display creature through the ordinary install asset and clip path.</summary>
    public void PresentFrontEndPreview(FrontEndCreaturePreview? preview)
    {
        _frontEndPreviewState = preview;
        if (preview == null || _art == null)
        {
            if (_frontEndPreview != CreatureId.None)
            {
                RemoveCreature(_frontEndPreview.Value);
                _frontEndPreview = CreatureId.None;
            }
            return;
        }

        CreatureView view = preview.View;
        if (!_art.TryResolve(view.Mesh, out ResolvedAsset mesh))
        {
            RemoveCreature(view.Id);
            _frontEndPreview = CreatureId.None;
            return;
        }

        _art.TryResolve(view.Animation, out ResolvedAsset animation);
        _frontEndPreview = new CreatureId(view.Id);
        UpdateCreature(view.Id, view, mesh, animation);
        if (_creatures.TryGetValue(view.Id, out CreatureSlot? creature))
        {
            float scale = (float)preview.Scale.ToDouble();
            creature.Slot.Place(new NVector3(view.PosX / (float)Fp32.One, view.Height / (float)Fp32.One,
                -view.PosY / (float)Fp32.One), MeshOrientation.Mesh(view.MeshYaw, view.Pitch, view.Roll),
                Godot.Vector3.One * scale);
        }
    }

    private readonly List<ViewEffectRequest> _gateEffects = new List<ViewEffectRequest>();

    /// <summary>The Hero Gate's opening effects due by <paramref name="tick"/>; after <see cref="DrawFrame"/>, which opens the
    /// frame's requests.</summary>
    public void StartFrontEndEffects(FrontEndGateEffects gate, GameTick tick)
    {
        _gateEffects.Clear();
        gate.Collect(tick, _gateEffects);
        foreach (ViewEffectRequest request in _gateEffects)
        {
            _effectFrame?.RequestFromScene(request);
        }
    }

    private bool DrawFrontEndPreview(CreatureId creature)
    {
        if (creature != _frontEndPreview || _frontEndPreviewState == null)
        {
            return false;
        }
        DrawCreaturePose(_frontEndPreviewState.Sample(_lightFraction));
        return true;
    }

    /// <summary>The path's place and turn, the front end's 4:3 vertical field of view
    /// (<see cref="CameraPathPose.FrontEndVerticalFieldOfView"/>), the path's view distance as the far plane, no centre shift.</summary>
    private void PlaceFrontEndCamera(CameraViewport viewport)
    {
        if (FrontEndPose is not CameraPathPose path)
        {
            return;
        }

        var pose = new ClassicCameraPose(path.Position, path.Forward, path.Up,
            path.FrontEndVerticalFieldOfView(viewport.Width, viewport.Height), path.ViewDistance, 0, 0);
        PlacePose(pose, viewport, NearPlane);
    }

    /// <summary>The nearest triangle the ray crosses among the drawn objects whose
    /// box it enters, and the slot of that object in <paramref name="slots"/> (<see cref="CampaignSlot.None"/> for an object
    /// that is no map piece or marker, or for nothing). The ray is in the renderers' frame (<see cref="TryPickRay"/>).
    /// Allocation-free.</summary>
    public CampaignSlot PickFrontEndMap(NVector3 origin, NVector3 direction, IReadOnlyDictionary<int, CampaignSlot> slots)
    {
        float nearest = float.PositiveInfinity;
        CampaignSlot result = CampaignSlot.None;
        foreach (KeyValuePair<int, ModelSlot> entry in _objects)
        {
            ModelSlot slot = entry.Value;
            if (!slot.Node.Visible)
            {
                continue;
            }

            slot.Measure(out PickBox bounds, out PickSphere? _);
            if (bounds.RayEntry(origin, direction) == null)
            {
                continue;
            }

            if (slot.NearestTriangle(origin, direction, nearest) is not float distance || distance >= nearest)
            {
                continue;
            }

            nearest = distance;
            result = slots.TryGetValue(entry.Key, out CampaignSlot picked) ? picked : CampaignSlot.None;
        }
        return result;
    }
}
