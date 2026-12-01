// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using MNVTEngine.Scenes;
using MNVTEngine.Serialization;

namespace MNVTEngine.Discord.Tests;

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
            copy.OnDestroy(); // a copy that woke up connects to a Discord on this machine; let it go
        }
    }
}
