// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using System.Threading.Tasks;
using DK2.Data.Media;
using DK2.Presentation;
using Godot;

namespace DK2.GodotAdapter.Verification;

/// <summary>Holds and releases the sound output's players against real Godot audio: a held one stays where it is, and one
/// started while held waits (Q2426).</summary>
public partial class SoundPauseTest : Node
{
    public override void _Ready()
    {
        _ = Run();
    }

    private async Task Run()
    {
        try
        {
            AddChild(new Camera3D { Current = true });
            foreach (bool spatial in new[] { false, true })
            {
                await Check(spatial);
            }

            GD.Print("sound pause: all checks passed");
            GetTree().Quit();
        }
        catch (InvalidOperationException error)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    private async Task Check(bool spatial)
    {
        var output = new ClassicSoundOutput { Spatial = spatial };
        AddChild(output);
        var clip = new PcmClip(22050, 1, new short[22050 * 5]);
        ISoundSource source = ((ISoundOutput)output).CreateSource(SoundSourceRole.Effect);
        Node player = output.FindChild("Effect", recursive: true, owned: false);
        await Wait(.1);

        source.Play(clip, loop: false);
        output.SetPaused(true);
        await Wait(.4);
        Expect(source.IsPlaying && Position(player) < .1f, spatial, "started just before the pause runs on");
        output.SetPaused(false);
        await Wait(.3);
        Expect(Position(player) > .1f, spatial, "does not go on after the pause");

        output.SetPaused(true);
        source.Play(clip, loop: false);
        await Wait(.4);
        Expect(source.IsPlaying && Position(player) < .1f, spatial, "started in the pause does not wait");
        output.SetPaused(false);
        await Wait(.3);
        Expect(source.IsPlaying && Position(player) > .1f, spatial, "started in the pause never plays");

        output.SetPaused(true);
        source.Play(clip, loop: false);
        source.Stop();
        output.SetPaused(false);
        await Wait(.1);
        Expect(!source.IsPlaying, spatial, "stopped in the pause plays after it");
        output.QueueFree();
    }

    private static float Position(Node player)
    {
        return player is AudioStreamPlayer3D placed ? placed.GetPlaybackPosition() : ((AudioStreamPlayer)player).GetPlaybackPosition();
    }

    private SignalAwaiter Wait(double seconds)
    {
        return ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    private static void Expect(bool holds, bool spatial, string otherwise)
    {
        if (!holds)
        {
            throw new InvalidOperationException((spatial ? "A placed sound " : "A flat sound ") + otherwise);
        }
    }
}
