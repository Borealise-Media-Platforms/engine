// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Xunit;

namespace Borealise.Engine.Scenes.Tests;

/// <summary>A component brings what it does not work without.</summary>
public sealed class RequireComponentTests
{
    private sealed class Wheels : Component;

    [RequireComponent(typeof(Wheels))]
    private sealed class Motor : Component
    {
        public bool HadWheels { get; private set; }

        public override void Awake() => HadWheels = GetComponent<Wheels>() is not null;
    }

    [RequireComponent(typeof(Motor))]
    private sealed class Car : Component;

    [Fact]
    public void WhatIsMissing_ComesFirst_AndOnlyOnce()
    {
        var scene = new Scene { RethrowScriptExceptions = true };
        scene.Start();
        var car = scene.CreateGameObject("Car");
        car.AddComponent<Car>();
        Assert.Equal([typeof(Transform), typeof(Wheels), typeof(Motor), typeof(Car)], car.Components.Select(c => c.GetType()));
        Assert.True(car.GetComponent<Motor>()!.HadWheels);

        var other = scene.CreateGameObject("Other");
        var own = other.AddComponent<Wheels>();
        other.AddComponent(typeof(Car));
        Assert.Same(own, Assert.Single(other.Components.OfType<Wheels>()));
    }
}
