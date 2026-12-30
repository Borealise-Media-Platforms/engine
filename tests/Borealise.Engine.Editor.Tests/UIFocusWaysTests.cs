// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Tests;

public sealed class UIFocusWaysTests
{
    [Fact]
    public void Ways_FollowTheLayout_TheChosenOnes_AndARename()
    {
        using var font = Graphics.Text.Font.LoadDefault();
        using var context = new UIContext(font);
        var root = context.Root.AddChild(new Panel { Name = "Root", Layout = LayoutMode.Column, Width = 200, Height = 300 });
        var (play, options, quit) = (new Button { Name = "Play", Height = 40 }, new Button { Name = "Options", Height = 40 }, new Button { Name = "Quit", Height = 40 });
        foreach (var button in new[] { play, options, quit, new Button { Name = "Hidden", Visible = false } })
        {
            root.AddChild(button);
        }

        context.Update(new InputState().ForUI, new Mathematics.Vector2(800, 600), 1f, 0.016f);
        Assert.Equal(["Play", "Options", "Quit"], UIFocusWays.Names(root));
        Assert.Equal(4, UIFocusWays.All(root).Count);
        Assert.DoesNotContain(UIFocusWays.All(root), w => w.IsChosen);

        var row = root.AddChild(new Panel { Layout = LayoutMode.Row, Height = 40 });
        var slider = row.AddChild(new Slider { Name = "Volume", Width = 80, Height = 20 });
        row.AddChild(new Button { Name = "Side", Width = 80 });
        context.LayoutIfDirty();
        Assert.All(UIFocusWays.All(root).Where(w => w.From == slider), w => Assert.True(w.Direction is Key.Up or Key.Down));
        row.RemoveFromParent();
        context.LayoutIfDirty();

        play.FocusUp = "Quit"; // round
        Assert.Contains(new UIFocusWay(play, quit, Key.Up, true), UIFocusWays.All(root));
        UIFocusWays.Rename(root, quit, "Leave");
        Assert.Equal(("Leave", "Leave"), (quit.Name, play.FocusUp));
        Assert.Contains(new UIFocusWay(play, quit, Key.Up, true), UIFocusWays.All(root));
        Assert.Contains("\"focusUp\": \"Leave\"", UILayoutSerializer.Save(root), StringComparison.Ordinal);
    }
}
