// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-04.

using Borealise.Engine.DebugUI.ImGuiBackend;

namespace Borealise.Engine.Editor.Tests;

public class ImGuiInputTests
{
    [Fact]
    public void EveryEngineKey_MapsToAnImGuiKey() => Assert.Empty(ImGuiInput.UnmappedKeys);
}
