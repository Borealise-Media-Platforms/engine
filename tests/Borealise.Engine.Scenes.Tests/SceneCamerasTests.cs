// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Scenes.Tests;

public sealed class SceneCamerasTests
{
    private static readonly Rect LeftHalf = new(0f, 0f, 0.5f, 1f);

    [Fact]
    public void TheMainCamera_FillsTheScreen_AndCamerasUnderItAreNotDrawn()
    {
        var scene = new Scene();
        var (first, second, map, picture) = (Add(scene), Add(scene), Add(scene), Add(scene));
        (map.Viewport, map.Order) = (new Rect(0.75f, 0.75f, 0.25f, 0.25f), 5);
        (picture.Picture, picture.Order) = (new AssetRef(Guid.NewGuid()), 99);
        Assert.Same(first, scene.MainCamera);
        Assert.Equal([first, map], SceneCameras.OnScreen(scene)); // two that fill the screen: one is enough, the first as ever
        Assert.Equal([picture], SceneCameras.OnPictures(scene));

        second.Order = 1;
        Assert.Same(second, scene.MainCamera);
        Assert.Equal([second, map], SceneCameras.OnScreen(scene));

        first.Enabled = second.Enabled = false;
        Assert.Same(map, scene.MainCamera);
        map.Enabled = false;
        Assert.Same(picture, scene.MainCamera); // better than none
        Assert.Empty(SceneCameras.OnScreen(scene));
    }

    [Fact]
    public void ASplitScreen_HasItsLowestCameraAsTheMainOne()
    {
        var scene = new Scene();
        var (right, left) = (Add(scene), Add(scene));
        (right.Viewport, right.Order) = (new Rect(0.5f, 0f, 0.5f, 1f), 1);
        left.Viewport = LeftHalf;
        Assert.Same(left, scene.MainCamera);
        Assert.Equal([left, right], SceneCameras.OnScreen(scene));
    }

    [Fact]
    public void Layers_GoFromAnObjectToThoseUnderIt()
    {
        var scene = new Scene();
        var camera = Add(scene);
        Assert.Null(SceneCameras.Shows(camera)); // nothing to ask about
        var parent = scene.CreateGameObject("parent");
        parent.AddComponent<ViewLayer>().Layer = "Secret";
        var child = scene.CreateGameObject("child");
        child.Transform.SetParent(parent.Transform);
        var plain = scene.CreateGameObject("plain");

        camera.HiddenLayers = ["Secret"];
        var shows = SceneCameras.Shows(camera)!;
        Assert.False(shows(parent) || shows(child));
        Assert.True(shows(plain));

        (camera.HiddenLayers, camera.OnlyLayers) = ([], ["Secret"]);
        shows = SceneCameras.Shows(camera)!;
        Assert.True(shows(parent) && shows(child));
        Assert.False(shows(plain));
    }

    [Fact]
    public void AViewport_StaysOnTheScreen()
    {
        var camera = Add(new Scene());
        camera.Viewport = new Rect(0.75f, -1f, 3f, 0.5f);
        Assert.Equal(new Rect(0.75f, 0f, 0.25f, 0.5f), camera.Viewport);
    }

    [Fact]
    public void ACameraPicture_IsReadBack_AndASizeThatCannotBeIsRefused()
    {
        var picture = CameraPicture.Parse(new CameraPicture { Width = 320, Height = 180, Smooth = false }.ToJson(), "a.brlsview");
        Assert.Equal((320, 180, false), (picture.Width, picture.Height, picture.Smooth));
        Assert.Throws<SerializationException>(() => CameraPicture.Parse("""{ "width": 0 }""", "a.brlsview"));
        Assert.Throws<SerializationException>(() => CameraPicture.Parse("""{ "width": 99999 }""", "a.brlsview"));
        Assert.Throws<SerializationException>(() => CameraPicture.Parse("nonsense", "a.brlsview"));
    }

    private static Camera Add(Scene scene) => scene.CreateGameObject("camera").AddComponent<Camera>();
}
