// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Runtime.Tests;

public sealed class ExactPixelsTests
{
    [Theory]
    [InlineData(1920, 1080, 5f)]
    [InlineData(1366, 768, 5f)]
    [InlineData(801, 601, 7.3f)]
    [InlineData(320, 180, 20f)] // art larger than the screen: one to one
    public void EveryPixelOfTheArt_IsAsLarge_AndLiesOnTheScreens(int width, int height, float size)
    {
        var camera = new Scene().CreateGameObject("Camera").AddComponent<Camera>();
        (camera.OrthographicSize, camera.PixelsPerUnit, camera.ViewportSize) = (size, 16f, new Vector2(width, height));
        camera.Transform.Position = new Vector3(3.217f, -1.033f, 0f);
        var view = SceneRenderer.CreateView(camera, width, height);

        var each = 1f / 16f / view.UnitsPerPixel;
        Assert.Equal(MathF.Max(1f, MathF.Round(each)), each, 3);
        var corner = (view.Position - view.HalfExtents) / view.UnitsPerPixel;
        Assert.Equal(MathF.Round(corner.X), corner.X, 2);
        Assert.Equal(MathF.Round(corner.Y), corner.Y, 2);
        Assert.True(((Vector2)camera.Transform.Position - view.Position).Magnitude < view.UnitsPerPixel);
        Assert.Equal(view.HalfExtents.Y, camera.HalfExtents.Y, 4); // the mouse is counted the same way
    }

    [Fact]
    public void WithoutIt_TheViewIsAsItWas()
    {
        var camera = new Scene().CreateGameObject("Camera").AddComponent<Camera>();
        camera.Transform.Position = new Vector3(3.217f, -1.033f, 0f);
        var view = SceneRenderer.CreateView(camera, 801, 601);
        Assert.Equal((5f, new Vector2(3.217f, -1.033f)), (view.OrthographicSize, view.Position));
    }
}
