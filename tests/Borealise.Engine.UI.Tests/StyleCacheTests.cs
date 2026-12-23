// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Mathematics;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

/// <summary>Elements keep their resolved style between passes; every input to it still shows at once.</summary>
[Collection(UICounters.Name)]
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

    [Fact]
    public void AnElementsOwnStyle_ConcernsNobodyElse()
    {
        using var ui = new UIHarness();
        var label = ui.Context.Root.AddChild(new Label { Text = "42 ms" });
        ui.Frame();
        var version = UIStyle.Version;

        label.TextColor = Color.Red;
        Assert.Equal(Color.Red, label.ResolveStyle().Foreground);
        label.Style.Apply(new UIStyle { Opacity = 0.5f });
        Assert.Equal(0.5f, label.ResolveStyle().Opacity);
        label.Style.Apply(null);
        ui.Frame();

        Assert.Equal(version + 1, UIStyle.Version); // only the style made for Apply, which nobody holds, was announced
    }

    [Fact]
    public void AnElementsOwnStyle_PutIntoAThemeOrAState_ReachesTheOthersAgain()
    {
        using var ui = new UIHarness();
        var source = ui.Context.Root.AddChild(new Label { Text = "source" });
        var themed = ui.Context.Root.AddChild(new Label { Text = "themed", StyleClass = "same" });
        var hovered = ui.Context.Root.AddChild(new Button { Text = "Go", Width = 100, Height = 30 });
        source.TextColor = Color.Red;
        ui.Context.Theme[".same"] = source.Style;
        hovered.StateStyles[UIState.Hover] = source.Style;
        ui.Frame();
        ui.Move(hovered.Bounds.Center);
        Assert.Equal(Color.Red, themed.ResolveStyle().Foreground);
        Assert.Equal(Color.Red, hovered.ResolveStyle().Foreground);

        source.TextColor = Color.Blue;
        Assert.Equal(Color.Blue, themed.ResolveStyle().Foreground);
        Assert.Equal(Color.Blue, hovered.ResolveStyle().Foreground);
    }
}
