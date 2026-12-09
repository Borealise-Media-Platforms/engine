// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Scenes.Tests;

/// <summary>The shared scene components plus the world modules' components these tests serialize.</summary>
internal static class TestRegistry
{
    public static ComponentRegistry Create() => World3DComponents.Register(World2DComponents.Register(ComponentRegistry.CreateDefault()));
}
