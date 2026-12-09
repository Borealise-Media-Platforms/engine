// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Discord.Tests;

public sealed class DiscordPresenceTests
{
    [Fact]
    public void TheApplicationId_SurvivesSerialization()
    {
        var scene = new Scene();
        var presence = scene.CreateGameObject("Discord").AddComponent<DiscordPresence>();
        presence.ApplicationId = "1234567890";
        var registry = ComponentRegistry.CreateDefault();
        new DiscordModule().Register(registry);
        var serializer = new SceneSerializer(registry);

        var copy = serializer.Deserialize(serializer.Serialize(scene)).Scene.Find("Discord")!.GetComponent<DiscordPresence>()!;
        try
        {
            Assert.Equal("1234567890", copy.ApplicationId);
        }
        finally
        {
            copy.OnDestroy();
        }
    }
}
