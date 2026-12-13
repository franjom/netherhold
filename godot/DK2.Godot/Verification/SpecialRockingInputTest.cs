// Copyright (C) 2026 Franjo Misetic
// SPDX-License-Identifier: GPL-3.0-or-later
// See LICENSE in the project root for the full license text.

using Godot;

namespace DK2.GodotAdapter.Verification;

/// <summary>Runs against real Godot event types: native buffered buttons refresh the hand; axes do not.</summary>
public partial class SpecialRockingInputTest : Node
{
    private int _checks;

    public override void _Ready()
    {
        try
        {
            Expect(new InputEventMouseMotion(), false);
            foreach (bool pressed in new[] { false, true })
            {
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed }, true);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = pressed }, true);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.Middle, Pressed = pressed }, true);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.Xbutton1, Pressed = pressed }, true);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.Xbutton2, Pressed = pressed }, false);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = pressed }, false);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = pressed }, false);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.WheelLeft, Pressed = pressed }, false);
                Expect(new InputEventMouseButton { ButtonIndex = MouseButton.WheelRight, Pressed = pressed }, false);
            }
            GD.Print("special rocking input: ", _checks, " checks passed");
            GetTree().Quit();
        }
        catch (InvalidOperationException error)
        {
            GD.PushError(error.Message);
            GetTree().Quit(1);
        }
    }

    private void Expect(InputEvent input, bool expected)
    {
        using (input)
        {
            if (InGameHud.RefreshesSpecialHover(input) != expected)
            {
                throw new InvalidOperationException($"Incorrect special rocking refresh for {input.GetType().Name}: {input}");
            }
            _checks++;
        }
    }
}
