// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Borealise.Engine.Core.Timing;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI.Widgets;
using Xunit;

namespace Borealise.Engine.UI.Tests;

/// <summary>Talking on the screen, and the screen in another language.</summary>
[Collection(UICounters.Name)] // changes the language of the whole process, which lays out every UI anew
public sealed class ConversationBoxTests : IDisposable
{
    private readonly Scene _scene = new() { RethrowScriptExceptions = true };
    private readonly UISystem _system;
    private readonly InputState _input = new();
    private long _frame;

    public ConversationBoxTests()
    {
        _scene.Input = _input;
        _system = UISystem.Attach(_scene, new UIServices(UIHarness.Font, null, _ => throw new KeyNotFoundException(), null));
    }

    public void Dispose()
    {
        Story.Begin();
        Language.Load([]);
    }

    private void Frame(Key? press = null, float seconds = 0.02f)
    {
        _input.BeginFrame();
        if (press is { } key)
        {
            _input.SetKey(key, true);
        }

        _system.Update(_input, new Vector2(1000, 600), 1f, seconds);
        _scene.Update(new FrameTime(seconds * _scene.TimeScale, seconds, _frame * seconds, _frame * seconds, _frame++));
        if (press is { } held)
        {
            _input.SetKey(held, false);
        }
    }

    private List<string> Shown() => [.. _system.Contexts.Where(c => c.Visible).SelectMany(c => Under(c.Root)).Select(e => e is Label l ? l.Text : e is Button b ? b.Text : "").Where(t => t.Length > 0)];

    private static IEnumerable<UIElement> Under(UIElement element) => element.Visible ? element.Children.SelectMany(Under).Prepend(element) : [];

    private sealed class Texts(string text) : ITextAssetReader
    {
        public string ReadText(AssetRef asset, string assetType) => text;
    }

    [Fact]
    public void SomebodyNear_TalksAtAPress_AndTheGameWaits()
    {
        _scene.TextAssets = new Texts("Elder: Good day to you.\n* Who are you? -> who\n* Bye. -> end\n== who\nset asked\nElder: Old.");
        var hero = _scene.CreateGameObject("Hero");
        var (near, far) = (_scene.CreateGameObject("Elder").AddComponent<Talk>(), _scene.CreateGameObject("Sign").AddComponent<Talk>());
        (near.Who, far.Who) = (hero, hero);
        near.Conversation = far.Conversation = new AssetRef(Guid.NewGuid());
        near.Transform.Position = new Vector3(1f, 0f, 0f);
        far.Transform.Position = new Vector3(1.2f, 0f, 0f);
        _scene.Start();
        Frame();
        Assert.True(near.IsNear);
        Assert.False(far.IsNear);
        Assert.Empty(Shown());

        Frame(Key.Space);
        Frame(seconds: 0.1f);
        Assert.Equal(0f, _scene.TimeScale);
        Assert.Equal(["Elder", "Good", "Go on"], Shown().Select(t => t.Trim()[..Math.Min(5, t.Trim().Length)].Trim()).Select(t => t.StartsWith("Good", StringComparison.Ordinal) ? "Good" : t));
        Frame(Key.Space); // the whole text at once
        Frame();
        Assert.Equal(["Elder", "Good day to you.", "> Who are you?", "Bye."], Shown());
        Frame(Key.Down);
        Frame(Key.Up);
        Frame(Key.Enter);
        Frame(seconds: 1f);
        Assert.Equal(["Elder", "Old.", "Go on"], Shown());
        Frame(Key.E);
        Assert.Equal((1f, 1), (_scene.TimeScale, Story.Get("asked")));
        Assert.Empty(Shown());
        Frame();
        Assert.Empty(Shown()); // the last press did not begin it again
    }

    [Fact]
    public void AnotherLanguage_IsOnTheScreenAtOnce_ExceptForWhatPlayersWrite()
    {
        Language.Device = "en";
        Language.Load([("Texts.csv", "en,pl\nPlay,Zagraj teraz\n")]);
        _scene.Start();
        var context = _system.CreateContext();
        var (title, name) = (new Label { Text = "Play" }, new Label { Text = "Play", Translated = false });
        context.Root.AddChild(V.Row(title, name));
        Frame();
        var width = title.Bounds.Width;
        Assert.Equal(width, name.Bounds.Width);
        context.Drawn();
        context.VisualDirty = false; // as after a frame
        Assert.False(context.NeedsDraw);
        Language.Current = "pl";
        Assert.True(context.NeedsDraw);
        Frame();
        Assert.True(title.Bounds.Width > width * 1.5f);
        Assert.Equal(width, name.Bounds.Width);
    }

    [Fact]
    public void ACutscene_WritesWhatIsSaid()
    {
        var scene = _scene.CreateGameObject("Opening").AddComponent<Cutscene>();
        scene.Steps = [new CutsceneStep { Action = CutsceneAction.Say, Seconds = 0.5f, Text = "Long ago" }];
        _scene.Start();
        Frame();
        Frame();
        Assert.Equal(["Long ago"], Shown());
        Frame(seconds: 0.6f);
        Frame();
        Assert.Empty(Shown());
    }

    [Fact]
    public void AMenuOpenedWhileSomebodyTalks_AndClosedAfterIt_LetsTheGameGoOn()
    {
        var menu = _scene.CreateGameObject("Pause").AddComponent<UIDocument>();
        (menu.StartsHidden, menu.PausesGame) = (true, true);
        _scene.TextAssets = new Texts("Elder: Hm.");
        var hero = _scene.CreateGameObject("Hero");
        var elder = _scene.CreateGameObject("Elder").AddComponent<Talk>();
        (elder.Who, elder.Conversation) = (hero, new AssetRef(Guid.NewGuid()));
        _scene.Start();
        Frame();
        Frame(Key.Space);
        Frame(seconds: 1f);
        Assert.Equal(0f, _scene.TimeScale);
        menu.Show();
        Frame(Key.E); // the conversation ends under the menu
        Assert.Empty(Shown());
        Assert.Equal(0f, _scene.TimeScale);
        menu.Hide();
        Assert.Equal(1f, _scene.TimeScale);
    }
}
