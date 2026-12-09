// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;
using static Borealise.Engine.Graphics.Vulkan.Tests.VulkanHarness;

namespace Borealise.Engine.Graphics.Vulkan.Tests;

/// <summary>
/// Draws without push descriptors (<see cref="VulkanDeviceOptions.PushDescriptors"/> off), the path of Vulkan 1.3 GPUs
/// such as most Android devices: every change of bindings binds a new set from the frame's pool.
/// </summary>
[Collection(nameof(VulkanGroup))]
public class VulkanDescriptorSetTests
{
    private static readonly VulkanDeviceOptions SetsOnly = new() { Validation = true, PushDescriptors = false };

    [Fact]
    public void TexturesSwitchedBetweenDraws_EachDrawSamplesItsOwn()
    {
        Run(device =>
        {
            using var renderer = new Renderer2D(device);
            using var red = device.CreateTexture(1, 1, [255, 0, 0, 255], SamplerState.PointClamp);
            using var green = device.CreateTexture(1, 1, [0, 255, 0, 255], SamplerState.PointClamp);
            var pixels = RenderToTarget(device, renderer, Color.Black, b =>
            {
                b.Draw(red, Vector2.Zero, new Vector2(Size / 2f, Size), Color.White, pivot: Vector2.Zero);
                b.Draw(green, new Vector2(Size / 2f, 0f), new Vector2(Size / 2f, Size), Color.White, pivot: Vector2.Zero);
            });

            AssertColor(Color.Red, Pixel(pixels, Size, 10, 32));
            AssertColor(Color.Green, Pixel(pixels, Size, Size - 10, 32));
        }, SetsOnly);
    }

    [Fact]
    public void MoreSetsThanOnePoolHolds_AllDraw()
    {
        Run(device =>
        {
            using var renderer = new Renderer2D(device);
            using var red = device.CreateTexture(1, 1, [255, 0, 0, 255], SamplerState.PointClamp);
            using var blue = device.CreateTexture(1, 1, [0, 0, 255, 255], SamplerState.PointClamp);
            var pixels = RenderToTarget(device, renderer, Color.Black, b =>
            {
                for (var i = 0; i < 3000; i++) // alternating textures: a set per draw, three pools' worth
                {
                    b.Draw(i % 2 == 0 ? red : blue, Vector2.Zero, new Vector2(Size, Size), Color.White, pivot: Vector2.Zero);
                }
            });

            AssertColor(Color.Blue, Pixel(pixels, Size, 32, 32)); // the last draw wins
        }, SetsOnly);
    }
}
