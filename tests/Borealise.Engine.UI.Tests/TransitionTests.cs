// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Reactivity;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

public sealed class TransitionTests
{
    private static (UIHarness Ui, Signal<bool> Shown, Button Panel, List<UIPresence> Seen) Make()
    {
        var ui = new UIHarness();
        var shown = Signal.Create(false);
        var seen = new List<UIPresence>();
        var panel = ui.Context.Root.AddChild(new Button { Text = "Panel", Width = 200, Height = 60 });
        panel.Present(() => shown.Value, UITransition.FadeScale, seen.Add);
        ui.Frame();
        return (ui, shown, panel, seen);
    }

    private static void Run(UIHarness ui, float seconds)
    {
        for (var t = 0f; t < seconds; t += 1f / 60f)
        {
            ui.Frame();
        }
    }

    [Fact]
    public void Closing_PlaysTheExitFirst_TakingNoClicks_ThenHides()
    {
        var (ui, shown, panel, seen) = Make();
        using var _ = ui;
        var clicks = 0;
        panel.Clicked += () => clicks++;
        shown.Value = true;
        Run(ui, 0.3f);
        Assert.Equal([UIPresence.Entering, UIPresence.Shown], seen);

        shown.Value = false;
        ui.Frame();
        Assert.True(panel.Visible); // still on screen while it fades
        ui.Click(panel);
        Assert.Equal(0, clicks);
        Run(ui, 0.3f);
        Assert.False(panel.Visible);
        Assert.Equal(UIPresence.Hidden, seen[^1]);
    }

    [Fact]
    public void ShowingAgainMidExit_TurnsBack_AndTheStaleExitNeverHidesIt()
    {
        var (ui, shown, panel, seen) = Make();
        using var _ = ui;
        shown.Value = true;
        Run(ui, 0.3f);
        shown.Value = false;
        ui.Frame();
        shown.Value = true;
        Run(ui, 0.5f);
        Assert.True(panel.Visible);
        Assert.True(panel.Interactive);
        Assert.Equal(UIPresence.Shown, seen[^1]);
        Assert.DoesNotContain(UIPresence.Hidden, seen);
    }

    [Fact]
    public void ReducedMotion_OnlyFades_AndFinishesQuickly()
    {
        Design.ReducedMotion = true;
        try
        {
            var (ui, shown, panel, seen) = Make();
            using var _ = ui;
            shown.Value = true;
            ui.Frame();
            Assert.Equal(1f, panel.RenderScale); // no pop
            Run(ui, 0.1f);
            Assert.Equal(UIPresence.Shown, seen[^1]);
        }
        finally
        {
            Design.ReducedMotion = false;
        }
    }
}
