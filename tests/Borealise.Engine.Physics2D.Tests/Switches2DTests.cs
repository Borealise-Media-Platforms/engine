// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Xunit;

namespace Borealise.Engine.Physics2D.Tests;

/// <summary>Doors, buttons and things to pick up, run as in a game.</summary>
public sealed class Switches2DTests
{
    private const float Step = 1f / 60f;
    private readonly Scene _scene = new() { RethrowScriptExceptions = true };
    private long _frame;

    private void Run(float seconds)
    {
        for (var i = 0; i < seconds * 60; i++)
        {
            _frame++;
            _scene.FixedUpdate(Step);
            _scene.Update(new FrameTime(Step, Step, _frame * Step, _frame * Step, _frame));
        }
    }

    private GameObject At(string name, float x, float y = 0f)
    {
        var made = _scene.CreateGameObject(name);
        made.Transform.Position = new Vector3(x, y, 0f);
        return made;
    }

    private GameObject Hero(float x)
    {
        var hero = At("Hero", x);
        hero.AddComponent<Rigidbody2D>().GravityScale = 0f;
        hero.AddComponent<BoxCollider2D>();
        return hero;
    }

    private T Plate<T>(string name, float x)
        where T : Component, new()
    {
        var plate = At(name, x);
        plate.AddComponent<BoxCollider2D>().IsTrigger = true;
        return plate.AddComponent<T>();
    }

    private static void Put(GameObject who, float x) => who.Transform.Position = new Vector3(x, 0f, 0f);

    [Fact]
    public void ADoor_LetsThroughWhenOpen_WithTheCollidersOfItsParts()
    {
        var door = At("Door", 3f).AddComponent<Door2D>();
        var panel = At("Panel", 3f);
        panel.AddComponent<BoxCollider2D>();
        panel.Transform.SetParent(door.Transform);
        door.Slide = new Vector2(0f, 4f);
        _scene.Start();
        Run(0.1f);
        Assert.NotNull(PhysicsWorld2D.For(_scene).Raycast(Vector2.Zero, Vector2.UnitX, 6f));

        door.Open();
        Run(0.2f);
        Assert.InRange(door.Transform.Position.Y, 0.5f, 3.5f); // on its way
        Run(0.5f);
        Assert.Equal(4f, door.Transform.Position.Y, 3);
        Assert.Null(PhysicsWorld2D.For(_scene).Raycast(Vector2.Zero, Vector2.UnitX, 6f));

        door.Toggle();
        Run(0.6f);
        Assert.Equal(0f, door.Transform.Position.Y, 3);
        Assert.NotNull(PhysicsWorld2D.For(_scene).Raycast(Vector2.Zero, Vector2.UnitX, 6f));
    }

    [Fact]
    public void ADoor_ClosesByItself_AndTurns()
    {
        var door = At("Door", 0f).AddComponent<Door2D>();
        (door.Slide, door.Turn, door.StartsOpen, door.CloseAfter) = (Vector2.Zero, 90f, true, 0.5f);
        _scene.Start();
        Run(0.2f);
        Assert.Equal(90f, door.Transform.Rotation2D, 2);
        Run(1.2f);
        Assert.False(door.IsOpen);
        Assert.Equal(0f, door.Transform.Rotation2D, 2);
    }

    [Theory]
    [InlineData(TriggerMode2D.WhileInside, true, false, true)]
    [InlineData(TriggerMode2D.StaysOn, true, true, true)]
    [InlineData(TriggerMode2D.Toggles, true, true, false)]
    public void AButton_SwitchesItsTargets(TriggerMode2D mode, bool inside, bool left, bool again)
    {
        var (hero, door, lamp) = (Hero(-5f), At("Door", 9f, 9f).AddComponent<Door2D>(), At("Lamp", 9f));
        lamp.SetActive(false);
        var button = Plate<Trigger2D>("Button", 0f);
        (button.Mode, button.Targets) = (mode, [door.GameObject, lamp]);
        _scene.Start();
        Run(0.1f);
        Assert.False(door.IsOpen);
        foreach (var (x, on) in new[] { (0f, inside), (-5f, left), (0f, again) })
        {
            Put(hero, x);
            Run(0.1f);
            Assert.Equal(on, door.IsOpen);
            Assert.Equal(on, lamp.ActiveSelf);
        }
    }

    [Fact]
    public void WhoIsDestroyedOnAPlate_LeavesIt()
    {
        var (hero, button) = (Hero(0f), Plate<Trigger2D>("Button", 0f));
        _scene.Start();
        Run(0.1f);
        Assert.True(button.IsOn);
        hero.Destroy();
        Run(0.1f);
        Assert.False(button.IsOn);
    }

    [Fact]
    public void AKey_IsPickedUpOnce_AndOpensOnce()
    {
        var (hero, crate) = (Hero(-5f), Hero(0f));
        var bag = hero.AddComponent<Inventory2D>();
        var key = Plate<Pickup2D>("Key", 0f);
        key.Item = "key";
        var door = Plate<Trigger2D>("Door", 5f);
        door.GameObject.AddComponent<Door2D>();
        (door.Needs, door.UsesItUp, door.Mode) = ("Key", true, TriggerMode2D.StaysOn);
        _scene.Start();
        Run(0.1f);
        Assert.False(key.GameObject.IsDestroyed); // a crate has no inventory
        crate.Destroy();
        Put(hero, 5f);
        Run(0.1f);
        Assert.False(door.IsOn);
        Put(hero, 0f);
        Run(0.1f);
        Assert.True(key.GameObject.IsDestroyed);
        Assert.Equal(1, bag.Count("key"));
        Put(hero, 5f);
        Run(0.1f);
        Assert.True(door.IsOn && door.GetComponent<Door2D>()!.IsOpen);
        Assert.Equal(0, bag.Count("key"));
    }
}
