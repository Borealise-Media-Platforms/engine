// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

namespace Borealise.Engine.Scenes.Tests;

public sealed class FindActiveTests
{
    [Fact]
    public void TheMainCamera_IsTheFirstActiveOne_InTheOrderObjectsWereCreated()
    {
        var scene = new Scene();
        Assert.Null(scene.MainCamera);
        var objects = Enumerable.Range(0, 4).Select(i => scene.CreateGameObject($"object {i}")).ToList();
        var cameras = Enumerable.Reverse(objects).Select(o => o.AddComponent<Camera>()).Reverse().ToList(); // attached the other way round
        Assert.Same(cameras[0], scene.MainCamera);

        cameras[0].Enabled = false;
        Assert.Same(cameras[1], scene.MainCamera);
        objects[1].SetActive(false);
        Assert.Same(cameras[2], scene.MainCamera);
        objects[2].Destroy();
        Assert.Same(cameras[3], scene.MainCamera); // the only one left on

        objects[1].SetActive(true);
        cameras[0].Enabled = true;
        Assert.Same(cameras[0], scene.MainCamera);
        cameras[0].Destroy();
        Assert.Same(cameras[1], scene.MainCamera);
    }

    [Fact]
    public void ABaseType_FindsWhatDerivesFromIt()
    {
        var scene = new Scene();
        scene.CreateGameObject("off").AddComponent<Special>().Enabled = false;
        var special = scene.CreateGameObject("on").AddComponent<Special>();
        scene.CreateGameObject("later").AddComponent<Plain>();
        Assert.Same(special, scene.FindActive<Plain>());
        Assert.Equal(3, scene.FindObjectsOfType<Plain>().Count());
        Assert.Same(special, scene.FindObjectsOfType<ISpecial>().Last());
    }

    private interface ISpecial;

    private class Plain : Component;

    private sealed class Special : Plain, ISpecial;
}
