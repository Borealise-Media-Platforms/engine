// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Scenes.Tests;

public sealed class HierarchyStyleTests
{
    [Fact]
    public void HierarchyStyle_SurvivesSerialization()
    {
        var scene = new Scene();
        var style = scene.CreateGameObject("Managers").AddComponent<HierarchyStyle>();
        (style.Kind, style.Color, style.Gradient) = (HierarchyStyleKind.Header, new Color(0.2f, 0.5f, 1f), true);

        var serializer = new SceneSerializer(TestRegistry.Create());
        var copy = serializer.Deserialize(serializer.Serialize(scene)).Scene.Find("Managers")!.GetComponent<HierarchyStyle>()!;
        Assert.Equal((HierarchyStyleKind.Header, new Color(0.2f, 0.5f, 1f), true), (copy.Kind, copy.Color, copy.Gradient));
    }
}
