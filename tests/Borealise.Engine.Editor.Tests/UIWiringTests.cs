// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Tests;

public sealed class UIWiringTests
{
    private static readonly Guid Layout = Guid.Parse("e1000000-0000-4000-8000-000000000002");

    [Fact]
    public void ALayout_IsPutIntoTheScene_AboveTheOthers_AndFound()
    {
        var scene = new Scene();
        Assert.Null(UIWiring.Find(scene, Layout));
        UIWiring.Place(scene, Guid.NewGuid(), "Other").SortOrder = 4;
        var screen = UIWiring.Place(scene, Layout, "Hud");
        Assert.Same(screen, UIWiring.Find(scene, Layout));
        Assert.Equal(("Hud", 5), (screen.GameObject.Name, screen.SortOrder));
    }

    [Fact]
    public void AnInventory_OffersWhatTheSceneHasToPickUp()
    {
        var scene = new Scene();
        var player = scene.CreateGameObject("Player");
        player.AddComponent<Inventory2D>();
        scene.CreateGameObject("Coin 1").AddComponent<Pickup2D>().Item = "coin";
        scene.CreateGameObject("Coin 2").AddComponent<Pickup2D>().Item = "coin";
        scene.CreateGameObject("Lock").AddComponent<Trigger2D>().Needs = "key";
        Assert.Equal(["Inventory2D.coin", "Inventory2D.key"], UIWiring.Values(player).Where(v => v is "Inventory2D.coin" or "Inventory2D.key").Order());
        Assert.Same(player, UIWiring.Objects(scene, o => UIWiring.Values(o))[0]); // what the game counts comes first
    }

    [Fact]
    public void Links_AreMadeOnce_ChangedInPlace_AndLetGo()
    {
        var scene = new Scene();
        var player = scene.CreateGameObject("Player");
        var screen = UIWiring.Place(scene, Layout, "Hud");
        UIWiring.SetValue(screen, "coin", player, "Inventory2D.coin");
        UIWiring.SetValue(screen, "coin", player, "Inventory2D.key");
        Assert.Equal("Inventory2D.key", Assert.Single(screen.Values).Value);
        UIWiring.SetValue(screen, "coin", null, "");
        Assert.Empty(screen.Values);

        UIWiring.NeedAction(screen, "play").Does = UIDeed.Quit;
        Assert.Same(UIWiring.ActionOf(screen, "play"), UIWiring.NeedAction(screen, "play"));
        Assert.Single(screen.Actions);
        Assert.Null(UIWiring.ActionOf(screen, null));
    }

    [Fact]
    public void ANewName_IsOneNoOtherElementUses()
    {
        var root = new Panel();
        var label = new Label();
        label.DataBindings["text"] = "health";
        root.AddChild(label);
        root.AddChild(new Button { Action = "health2" });
        Assert.Equal("health3", UIWiring.FreeName(root, "Player.Health"));
        Assert.Equal("points", UIWiring.FreeName(root, "Player.Points"));
        Assert.Equal("value", UIWiring.FreeName(root, "Player.-"));
    }
}
