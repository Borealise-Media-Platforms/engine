// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.DebugUI.ImGuiBackend;
using Borealise.Engine.Platform;
using ImGuiNET;

namespace Borealise.Engine.Editor.Tests;

[Collection(nameof(ImGuiContextGroup))]
public class ImGuiInputTests
{
    /// <summary>A quick Ctrl+Z on a slow computer: both keys go down and up between two frames.</summary>
    [Fact]
    public void AShortcutTappedWithinOneFrame_IsStillAShortcut()
    {
        var context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        try
        {
            ImGui.GetIO().Fonts.AddFontDefault();
            ImGui.GetIO().Fonts.GetTexDataAsRGBA32(out IntPtr _, out _, out _);
            var input = new InputState();
            var seen = 0;
            for (var frame = 0; frame < 6; frame++)
            {
                input.BeginFrame();
                if (frame == 2)
                {
                    input.SetKey(Key.ControlLeft, true);
                    input.SetKey(Key.Z, true);
                    input.SetKey(Key.Z, false);
                    input.SetKey(Key.ControlLeft, false);
                }

                ImGuiInput.NewFrame(input, 800, 600, 1f, 0.2f);
                ImGui.NewFrame();
                seen += ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Z, false) ? 1 : 0;
                ImGui.EndFrame();
            }

            Assert.Equal(1, seen);
            Assert.False(ImGui.GetIO().KeyCtrl); // and nothing stays held
        }
        finally
        {
            ImGui.DestroyContext(context);
        }
    }

    [Fact]
    public void EveryEngineKey_MapsToAnImGuiKey() => Assert.Empty(ImGuiInput.UnmappedKeys);
}
