// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Numerics;
using DK2.Art;
using DK2.Art.Kmf;
using DK2.Assets;
using DK2.Core;
using DK2.Data.Model;
using DK2.Simulation;

namespace DK2.Presentation;

/// <summary>The creature on top of the hand, drawn hanging from the pointer (<c>0x0040D670</c>, drawn by
/// <c>0x0059B0C0</c>'s animated arm): its picked-up swing, art slot 11, as a screen mesh at the pointer.
/// The mesh is turned about its own Z and then X, scaled with the hand sprite (<see cref="Scale"/>) and looped once a
/// second of wall clock. The hand is drawn over it (HYPOTHESIS): DK2's hand is a save-under software cursor
/// (<c>0x005DC120</c>) drawn by <c>0x005DBB10</c> on events 0 and 2 of <c>0x005DBCD0</c> and restored on 1 and 3, taken to
/// be before and after the present; what raises those events, and so whether the mesh list is flushed first, is not traced. Its triangles are
/// <see cref="ScreenClip"/>'s. It wears the unique skin where the creature
/// does (<c>0x0040D7CF</c>-<c>0x0040D7F5</c>). Not drawn: a held object's art.</summary>
[Dk2Behavior(Confidence.StronglyInferred, "docs/research/hand-cursor-rendering.md")]
public sealed class HeldCreatureDangle
{
    /// <summary>The animation key of art slot 11, the shipped <c>-Swing</c> clips (the Imp's is <c>Imp_Swing(Picked_Up)</c>).</summary>
    public const string Animation = "held_in_hand";

    /// <summary>The turn about X (RenderInfo <c>+0x20</c>) and about Z (<c>+0x22</c>), 2048 to the turn.</summary>
    public const int AngleX = 0x700, AngleZ = 0x100;

    private readonly Dictionary<byte, ScreenClip?> _clips = new Dictionary<byte, ScreenClip?>();

    /// <summary>Screen pixels to the model unit. DK2 stores screen width x 200 / 640 in whole pixels
    /// (<c>0x0040D7B2..0x0040D7CC</c>) and scales the hand sprite by width / 640 across and height / 480 down
    /// (<c>0x0040C710</c>): 200 mesh pixels per hand pixel across, and on a 16:9 screen about 267 per hand pixel down. Ours
    /// scales the hand uniformly by height / 480 and the HUD factor about the pointer (ART_DIRECTION section 13,
    /// <see cref="HandCursorHud"/>), and the creature by 200 per hand pixel: DK2's ratio across, on any screen, and both
    /// ways at 4:3. Width x 200 / 640 against our uniform hand would make the creature a third too big at 16:9. The
    /// integer truncation is dropped.</summary>
    public static float Scale(int screenHeight, float hudFactor)
    {
        return screenHeight * 200f / 480f * hudFactor;
    }

    /// <summary>The swing's place in its loop: the millisecond clock in 4096ths of a second, wrapped to
    /// one second. The shift is 32-bit as DK2's is, so the loop skips once every 2^20 ms.</summary>
    public static float Phase(long milliseconds)
    {
        uint seconds = (unchecked((uint)milliseconds) << 12) / 1000;
        return (seconds & 0xFFF) / 4096f;
    }

    /// <summary>The creature type the hand shows hanging: the last thing picked up, when it is a
    /// creature. Gold and other objects answer null.</summary>
    public static CreatureDef? Held(WorldState world, GameDatabase database, PlayerId player)
    {
        return HeldCreature(world, database, player) is CreatureState creature ? database.CreatureById(creature.CreatureTypeId) : null;
    }

    private static CreatureState? HeldCreature(WorldState world, GameDatabase database, PlayerId player)
    {
        if (world is null)
        {
            throw new ArgumentNullException(nameof(world));
        }

        if (database is null)
        {
            throw new ArgumentNullException(nameof(database));
        }

        List<HandItem> hand = world.Player(player).Hand;
        return hand.Count == 0 || hand[^1].IsObject ? null : world.CreatureById(hand[^1].Id);
    }

    /// <summary>A model point in the renderer's frame to screen pixels and a depth: turned about DK2's Z,
    /// then about X, as row vectors, then scaled by <paramref name="scale"/> pixels to the unit from the pointer. Depth is
    /// in model units.</summary>
    public static Vector3 Project(Vector3 render, float pointerX, float pointerY, float scale)
    {
        Vector3 point = ScreenClip.ToDk2(render);
        float x = point.X, y = point.Y, z = point.Z;
        (float sinZ, float cosZ) = MathF.SinCos(AngleZ * MathF.PI / -1024f);
        (float sinX, float cosX) = MathF.SinCos(AngleX * MathF.PI / -1024f);
        float turnedX = x * cosZ + y * sinZ, turnedY = y * cosZ - x * sinZ;
        return new Vector3(pointerX + turnedX * scale, pointerY + (turnedY * cosX + z * sinX) * scale, z * cosX - turnedY * sinX);
    }

    /// <summary>Adds the held creature's triangles to <paramref name="frame"/>; nothing when the hand's
    /// top is no creature or its swing art is missing. <paramref name="screenHeight"/> and <paramref name="hudFactor"/> are
    /// the hand cursor's (<see cref="Scale"/>).</summary>
    public void Build(InstallArtProvider art, WorldState world, GameDatabase database, PlayerId player, float pointerX,
        float pointerY, int screenHeight, float hudFactor, long milliseconds, HudFrame frame)
    {
        if (art is null)
        {
            throw new ArgumentNullException(nameof(art));
        }

        if (frame is null)
        {
            throw new ArgumentNullException(nameof(frame));
        }

        if (HeldCreature(world, database, player) is not CreatureState creature)
        {
            return;
        }

        CreatureDef definition = database.CreatureById(creature.CreatureTypeId);

        if (!_clips.TryGetValue(definition.CreatureId, out ScreenClip? clip))
        {
            clip = art.TryResolve(AssetRef.ForCreature(definition.Name, AssetKind.Animation, Animation), out ResolvedAsset asset)
                && art.TryLoadModel(asset, out KmfModel model) && model.Animation is { IsComplete: true } ? new ScreenClip(model) : null;
            _clips.Add(definition.CreatureId, clip);
        }

        if (clip == null)
        {
            return;
        }

        clip.Sample(Phase(milliseconds), loop: false);
        float scale = Scale(screenHeight, hudFactor);
        for (int i = 0; i < clip.Positions.Length; i++)
        {
            clip.Positions[i] = Project(clip.Positions[i], pointerX, pointerY, scale);
        }

        clip.Draw(frame, UniqueCreatureSkin.Wears(world, database, creature));
    }
}
