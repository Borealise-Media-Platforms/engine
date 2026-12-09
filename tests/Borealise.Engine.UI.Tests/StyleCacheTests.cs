// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

/// <summary>Elements keep their resolved style between passes; every input to it still shows at once.</summary>
public sealed class StyleCacheTests
{
    [Fact]
    public void AResolvedStyle_FollowsTheElementTheThemeItsClassAndItsState()
    {
        using var ui = new UIHarness();
        var button = ui.Context.Root.AddChild(new Button { Text = "Go", Width = 100, Height = 30 });
        ui.Frame();
        var before = button.ResolveStyle();
        Assert.Equal(before, button.ResolveStyle()); // nothing changed: the same values

        button.Style.Background = Color.Red;
        Assert.Equal(Color.Red, button.ResolveStyle().Background);

        ui.Context.Theme[".warn"].Foreground = Color.Yellow;
        button.StyleClass = "warn";
        Assert.Equal(Color.Yellow, button.ResolveStyle().Foreground);

        ui.Context.Theme[".warn"].Foreground = Color.Blue; // a theme selector changed later
        Assert.Equal(Color.Blue, button.ResolveStyle().Foreground);

        button.StateStyles[UIState.Hover] = new UIStyle { Background = Color.Green };
        ui.Move(new Vector2(50, 15));
        Assert.Equal(Color.Green, button.ResolveStyle().Background);
    }
}
