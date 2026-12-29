// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Core.Timing;

namespace Borealise.Engine.Scenes.Tests;

/// <summary>Presses asked for in FixedUpdate, and a game several things hold still at once.</summary>
public sealed class StepsAndTimeTests
{
    private sealed class Jumper : Component
    {
        public int Jumps { get; private set; }

        public override void FixedUpdate() => Jumps += Input.GetKeyDown(Key.Space) ? 1 : 0;
    }

    [Fact]
    public void AShortPress_IsSeenByOneStep_WhateverTheFramesDo()
    {
        var (input, scene) = (new InputState(), new Scene());
        scene.Input = input;
        var jumper = scene.CreateGameObject("Hero").AddComponent<Jumper>();
        scene.Start();
        void Frame(int steps, bool press = false)
        {
            input.BeginFrame();
            if (press)
            {
                input.SetKey(Key.Space, true);
                input.SetKey(Key.Space, false);
            }

            for (var i = 0; i < steps; i++)
            {
                scene.FixedUpdate(0.02f);
            }

            scene.Update(new FrameTime(0.01f, 0.01f, 0f, 0f, 1));
        }

        Frame(0, press: true); // a fast screen: no step in this frame
        Frame(0);
        Assert.Equal(0, jumper.Jumps);
        Frame(1);
        Frame(1);
        Assert.Equal(1, jumper.Jumps);
        Frame(3, press: true); // a slow one: several
        Assert.Equal(2, jumper.Jumps);

        scene.TimeScale = 0f;
        Frame(0, press: true); // a choice in the pause menu
        scene.TimeScale = 1f;
        Frame(1);
        Assert.Equal(2, jumper.Jumps);
        input.BeginFrame();
        input.SetKey(Key.Space, true);
        input.CaptureForUI(keyboard: true, mouse: false); // typed into a field
        scene.Update(new FrameTime(0.01f, 0.01f, 0f, 0f, 1));
        Frame(1);
        Assert.Equal(2, jumper.Jumps);
    }

    [Fact]
    public void TimeGoesOn_WhenTheLastOneLetsGo_InAnyOrder()
    {
        var (scene, talk, menu) = (new Scene { TimeScale = 0.5f }, new object(), new object());
        scene.HoldTime(talk);
        scene.HoldTime(menu);
        scene.HoldTime(menu);
        scene.ReleaseTime(talk);
        Assert.Equal(0f, scene.TimeScale);
        scene.ReleaseTime(menu);
        Assert.Equal(0.5f, scene.TimeScale);
        scene.ReleaseTime(menu);
        Assert.Equal(0.5f, scene.TimeScale);
    }

    [Fact]
    public void ASpeedSetWhileTheGameIsHeld_ComesWhenItGoesOn()
    {
        var (scene, menu, talk) = (new Scene(), new object(), new object());
        scene.HoldTime(menu);
        scene.TimeScale = 1f; // a script that ends its slow motion
        Assert.Equal(0f, scene.TimeScale);
        scene.HoldTime(talk);
        scene.TimeScale = 0.5f;
        scene.ReleaseTime(menu);
        Assert.Equal(0f, scene.TimeScale);
        scene.ReleaseTime(talk);
        Assert.Equal(0.5f, scene.TimeScale);
        scene.TimeScale = 2f;
        Assert.Equal(2f, scene.TimeScale);
    }
}
