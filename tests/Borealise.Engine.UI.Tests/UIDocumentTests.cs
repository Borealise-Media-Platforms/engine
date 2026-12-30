// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI.Tests;

public sealed class UIDocumentTests
{
    private static readonly AssetRef Layout = new(Guid.Parse("e1000000-0000-4000-8000-000000000001"));

    private static string Menu()
    {
        var menu = new Panel { Name = "Menu" };
        menu.AddChild(new Button { Name = "Play", Text = "Play", Action = "play" });
        return UILayoutSerializer.Save(menu);
    }

    [Fact]
    public void Settings_SurviveSerialization()
    {
        var scene = new Scene();
        var document = scene.CreateGameObject("HUD").AddComponent<UIDocument>();
        (document.Layout, document.SortOrder, document.Scale) = (Layout, 5, 1.5f);
        (document.Fit, document.FingerSize) = (UIFit.WholePixels, 44f);
        (document.TakesGamepad, document.BackHides, document.FirstSelected, document.ToggleAction) = (true, true, "Play", "Pause");
        var serializer = new SceneSerializer(UIComponents.Register(ComponentRegistry.CreateDefault()));
        var copy = serializer.Deserialize(serializer.Serialize(scene)).Scene.Find("HUD")!.GetComponent<UIDocument>()!;
        Assert.Equal((Layout, 5, 1.5f), (copy.Layout, copy.SortOrder, copy.Scale));
        Assert.Equal((UIFit.WholePixels, 44f), (copy.Fit, copy.FingerSize));
        Assert.Equal((true, true, "Play", "Pause"), (copy.TakesGamepad, copy.BackHides, copy.FirstSelected, copy.ToggleAction));
    }

    [Fact]
    public void ThePlayersSize_IsForAllScreens_AndWaitsForASliderToBeLetGo()
    {
        var scene = new Scene();
        UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        var (one, two) = (scene.CreateGameObject("A").AddComponent<UIDocument>(), scene.CreateGameObject("B").AddComponent<UIDocument>());
        (one.Layout, two.Layout, two.Scale) = (Layout, Layout, 2f);
        scene.Start();
        void Frame() => scene.Update(new Core.Timing.FrameTime(0.016f, 0.016f, 0.016f, 0.016f, 1));
        try
        {
            Assert.Contains(nameof(UIDocument.InterfaceSize), UILinks.ValuesOf(typeof(UIDocument), texts: false)); // a slider can be linked to it
            one.InterfaceSize = 125f;
            one.Context!.Pressed = one.Root;
            Frame();
            Assert.Equal((1f, 2.5f), (one.Context.Scale, two.Context!.Scale));
            one.Context.Pressed = null;
            Frame();
            Assert.Equal((1.25f, 125f), (one.Context.Scale, two.InterfaceSize));
            two.InterfaceSize = 900f;
            Assert.Equal(150f, one.InterfaceSize);
        }
        finally
        {
            Save.Remove("ui.size");
            one.Destroy();
            two.Destroy();
        }
    }

    [Fact]
    public void ShowsItsLayout_InItsOwnContext_WhileActive()
    {
        var scene = new Scene();
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, asset => asset == Layout ? System.Text.Encoding.UTF8.GetBytes(Menu()) : throw new KeyNotFoundException(), null));
        var holder = scene.CreateGameObject("HUD");
        var document = holder.AddComponent<UIDocument>();
        (document.Layout, document.SortOrder) = (Layout, 3);
        scene.Start();

        Assert.NotNull(document.Context);
        Assert.Equal("Menu", document.Root!.Name);
        Assert.Equal(3, document.Context.SortOrder);
        Assert.Contains(document.Context, system.Contexts);
        Assert.NotNull(document.Root.Find<Button>("Play"));

        holder.SetActive(false);
        Assert.False(document.Context.Visible);
        holder.SetActive(true);
        Assert.True(document.Context.Visible);

        document.Destroy();
        scene.Update(new Core.Timing.FrameTime(0.016f, 0.016f, 0.016f, 0.016f, 1)); // destruction happens at the end of the frame
        Assert.Empty(system.Contexts);
    }

    [Fact]
    public void AHiddenScreen_ShownWhileItsObjectIsOff_KnowsThatItShows()
    {
        var scene = new Scene();
        UISystem.Attach(scene, new UIServices(UIHarness.Font, null, asset => asset == Layout ? System.Text.Encoding.UTF8.GetBytes(Menu()) : throw new KeyNotFoundException(), null));
        var holder = scene.CreateGameObject("Shop");
        var document = holder.AddComponent<UIDocument>();
        (document.Layout, document.StartsHidden) = (Layout, true);
        holder.SetActive(false);
        scene.Start();
        document.Show();
        scene.Update(new Core.Timing.FrameTime(0.016f, 0.016f, 0.016f, 0.016f, 1));
        Assert.True(document.IsShown);
        Assert.True(document.Context!.Visible);
        document.Toggle();
        Assert.False(document.Context.Visible);
    }

    private static string Hud()
    {
        var hud = new Panel { Name = "Hud" };
        var label = new Label { Name = "Points" };
        label.DataBindings["text"] = "points";
        var bar = new ProgressBar { Name = "Health", Maximum = 10f };
        bar.DataBindings["value"] = "health";
        hud.AddChild(label);
        hud.AddChild(bar);
        var slider = new Slider { Name = "Set", Maximum = 10f };
        slider.DataBindings["value"] = "health";
        hud.AddChild(slider);
        hud.AddChild(new Button { Name = "Heal", Text = "Heal", Action = "heal" });
        hud.AddChild(new Button { Name = "Pause", Text = "Pause", Action = "pause" });
        return UILayoutSerializer.Save(hud);
    }

    private static Scene Linked(out GameObject hud, out GameObject menu)
    {
        var scene = new Scene();
        var player = scene.CreateGameObject("Player");
        player.AddComponent<Hero>();
        (hud, menu) = (scene.CreateGameObject("HUD"), scene.CreateGameObject("Pause"));
        var document = hud.AddComponent<UIDocument>();
        document.Layout = Layout;
        document.Values.Add(new UIValueLink { Name = "points", From = player, Value = "Hero.gold" });
        document.Values.Add(new UIValueLink { Name = "health", From = player, Value = "Hero.Health" });
        document.Actions.Add(new UIActionLink { Action = "heal", Does = UIDeed.Call, Target = player, Method = "Hero.Heal" });
        document.Actions.Add(new UIActionLink { Action = "pause", Does = UIDeed.ShowOrHide, Target = menu });
        var screen = menu.AddComponent<UIDocument>();
        (screen.Layout, screen.StartsHidden, screen.PausesGame, screen.ToggleKey) = (Layout, true, true, Key.Escape);
        return scene;
    }

    private static void Frame(Scene scene) => scene.Update(new Core.Timing.FrameTime(0.016f, 0.016f, 0.016f, 0.016f, 1));

    [Fact]
    public void Links_ShowValues_AndDoWhatButtonsSay_WithoutCode()
    {
        var serializer = new SceneSerializer(UIComponents.Register(ComponentRegistry.CreateDefault()).Register<Hero>());
        var loaded = serializer.Deserialize(serializer.Serialize(Linked(out _, out _)));
        Assert.Empty(loaded.Diagnostics);
        var scene = loaded.Scene; // as the game loads it: the links point at its own objects
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Hud()), null));
        scene.Input = new InputState();
        scene.Start();
        Frame(scene);

        var hud = scene.Find("HUD")!.GetComponent<UIDocument>()!;
        var hero = scene.Find("Player")!.GetComponent<Hero>()!;
        Assert.Equal("3", hud.Root!.Find<Label>("Points")!.Text);
        Assert.Equal(2.456f, hud.Root!.Find<ProgressBar>("Health")!.Value);
        hero.Gold = 4;
        Frame(scene);
        Assert.Equal("4", hud.Root!.Find<Label>("Points")!.Text);
        hud.Context!.RaiseAction(hud.Root!.Find<Button>("Heal")!, "heal");
        Assert.Equal(10f, hero.Health);
        hud.Root!.Find<Slider>("Set")!.Value = 6f; // dragged by the player: written back
        Assert.Equal(6f, hero.Health);

        var pause = scene.Find("Pause")!.GetComponent<UIDocument>()!;
        Assert.False(pause.Context!.Visible);
        hud.Context!.RaiseAction(hud.Root!.Find<Button>("Pause")!, "pause");
        Assert.True(pause.IsShown && pause.Context!.Visible);
        Assert.Equal(0f, scene.TimeScale);
        scene.Input.BeginFrame();
        scene.Input.SetKey(Key.Escape, true);
        Frame(scene);
        Assert.False(pause.Context!.Visible);
        Assert.Equal(1f, scene.TimeScale);
    }

    /// <summary>A frame as the host has it: the UI first, then the game.</summary>
    private static void Press(Scene scene, UISystem system, Key key)
    {
        foreach (var down in new[] { true, false })
        {
            scene.Input!.SetKey(key, down);
            system.Update(scene.Input, new Vector2(800f, 600f), 1f, 0.016f);
            Frame(scene);
            scene.Input.BeginFrame();
        }
    }

    [Fact]
    public void EscapeClosesAPause_ThatWasLeftWithItsButton()
    {
        var scene = new Scene { Input = new InputState() };
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        var pause = scene.CreateGameObject("Pause");
        var screen = pause.AddComponent<UIDocument>();
        (screen.Layout, screen.StartsHidden, screen.ToggleKey, screen.PausesGame) = (Layout, true, Key.Escape, true);
        screen.Actions.Add(new UIActionLink { Action = "play", Does = UIDeed.Hide, Target = pause });
        scene.Start();
        Frame(scene);
        Press(scene, system, Key.Escape);
        Assert.True(screen.IsShown);
        var at = screen.Root!.Find<Button>("Play")!.Bounds.Center;
        foreach (var down in new[] { true, false })
        {
            scene.Input.SetMousePosition(at);
            scene.Input.SetMouseButton(MouseButton.Left, down);
            system.Update(scene.Input, new Vector2(800f, 600f), 1f, 0.016f);
            Frame(scene);
            scene.Input.BeginFrame();
        }

        Assert.False(screen.IsShown); // Resume
        Press(scene, system, Key.Escape);
        Assert.True(screen.IsShown);
        Press(scene, system, Key.Escape);
        Assert.False(screen.IsShown);
        Assert.Equal(1f, scene.TimeScale);
    }

    [Fact]
    public void AnAction_OpensAPause_AndBackLeavesOneScreenAtATime()
    {
        using var actions = SceneInputActions.Create(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            () => InputActions.InputMap.Parse("""{ "actions": [ { "name": "Pause", "bindings": [ "keyboard/P", "gamepad/Start" ] } ] }""", "test"));
        var scene = new Scene { Input = new InputState(), Actions = actions };
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        var (pause, settings) = (scene.CreateGameObject("Pause").AddComponent<UIDocument>(), scene.CreateGameObject("Settings").AddComponent<UIDocument>());
        (pause.Layout, pause.StartsHidden, pause.PausesGame, pause.ToggleAction) = (Layout, true, true, "Pause");
        (settings.Layout, settings.StartsHidden, settings.PausesGame, settings.BackHides, settings.SortOrder) = (Layout, true, true, true, 1);
        pause.Actions.Add(new UIActionLink { Action = "play", Does = UIDeed.Show, Target = settings.GameObject });
        scene.Start();
        Frame(scene);
        void Push(params GamepadButton[] buttons)
        {
            foreach (var held in new[] { buttons.Aggregate(0u, (all, b) => all | GamepadReading.Bit(b)), 0u })
            {
                scene.Input.SetGamepad(new GamepadReading(default, default, 0f, 0f, held));
                system.Update(scene.Input, new Vector2(800f, 600f), 1f, 0.016f);
                Frame(scene);
                scene.Input.BeginFrame();
            }
        }

        Push(GamepadButton.B);
        Assert.False(pause.IsShown);
        Push(GamepadButton.Start);
        Assert.True(pause.IsShown);
        Push(GamepadButton.A);
        Assert.True(settings.IsShown);
        Push(GamepadButton.B);
        Assert.Equal((true, false), (pause.IsShown, settings.IsShown));
        Assert.Equal("Play", pause.Context!.Focused?.Name);
        Push(GamepadButton.B);
        Assert.False(pause.IsShown);
        Press(scene, system, Key.P);
        Push(GamepadButton.A);
        Press(scene, system, Key.Escape);
        Assert.Equal((true, false), (pause.IsShown, settings.IsShown));
        Press(scene, system, Key.Escape); // no toggle key, and BackHides is off
        Assert.True(pause.IsShown);
        Push(GamepadButton.Start);
        Assert.Equal((false, 1f), (pause.IsShown, scene.TimeScale));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    [InlineData(0, 0)]
    public void OnePress_TurnsOneScreen_TheOneOnTop(int pauseOrder, int settingsOrder)
    {
        var scene = new Scene { Input = new InputState() };
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        UIDocument Screen(string name, int order)
        {
            var screen = scene.CreateGameObject(name).AddComponent<UIDocument>();
            (screen.Layout, screen.StartsHidden, screen.ToggleKey, screen.SortOrder) = (Layout, true, Key.Escape, order);
            return screen;
        }

        var (pause, settings) = (Screen("Pause", pauseOrder), Screen("Settings", settingsOrder));
        scene.Start();
        Frame(scene);
        pause.Show();
        Press(scene, system, Key.Escape);
        Assert.Equal((false, false), (pause.IsShown, settings.IsShown)); // and the settings do not come up instead
        Press(scene, system, Key.Escape);
        var top = pauseOrder > settingsOrder ? pause : settings;
        Assert.Equal((top == pause, top == settings), (pause.IsShown, settings.IsShown));
        pause.Show();
        settings.Show();
        Press(scene, system, Key.Escape);
        Assert.Equal((top != pause, top != settings), (pause.IsShown, settings.IsShown));
        top.GameObject.SetActive(false); // one that is switched off does not stand in the way
        Press(scene, system, Key.Escape);
        Assert.Equal((false, false), (pause.IsShown && pause != top, settings.IsShown && settings != top));
        Press(scene, system, Key.Escape);
        Assert.True(top == pause ? settings.IsShown : pause.IsShown);
    }

    [Fact]
    public void AScreenThatHoldsTheGame_LetsGo_WhenTheLastOneCloses()
    {
        var scene = new Scene();
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        UIDocument Screen(string name)
        {
            var screen = scene.CreateGameObject(name).AddComponent<UIDocument>();
            (screen.Layout, screen.StartsHidden, screen.PausesGame) = (Layout, true, true);
            return screen;
        }

        var (first, second) = (Screen("A"), Screen("B"));
        scene.TimeScale = 0.5f;
        scene.Start();
        first.Show();
        second.Show();
        first.Hide();
        Assert.Equal(0f, scene.TimeScale);
        second.GameObject.SetActive(false);
        Assert.Equal(0.5f, scene.TimeScale);
        second.Show(); // wakes its object too
        Assert.True(second.Context!.Visible);
        Assert.Equal(0f, scene.TimeScale);
    }

    [Theory]
    [InlineData(1280f, 720f, 1f)]
    [InlineData(2560f, 1440f, 2f)]
    [InlineData(960f, 360f, 0.5f)]
    [InlineData(360f, 960f, 0.5f)] // the same phone, upright
    public void ADesign_FitsAScreenOfAnyShape(float width, float height, float scale)
    {
        var context = new UIContext(UIHarness.Font);
        context.FitDesign(new Vector2(1280f, 720f));
        context.Update(new InputState().ForUI, new Vector2(width, height), 1f, 0f);
        Assert.Equal(scale, context.Scale, 3);
        context.FitDesign(Vector2.Zero);
        context.Update(new InputState().ForUI, new Vector2(width, height), 1f, 0f);
        Assert.Equal(1f, context.Scale);
    }

    [Fact]
    public void OnlyWhatALayoutCanUse_IsOfferedToLinkTo()
    {
        Assert.Equal(["Gold", "Health", "Name"], UILinks.ValuesOf(typeof(Hero)));
        Assert.Equal(["Gold", "Health"], UILinks.ValuesOf(typeof(Hero), texts: false));
        Assert.Equal(["Heal"], UILinks.MethodsOf(typeof(Hero)));
        Assert.Contains("Show", UILinks.MethodsOf(typeof(UIDocument)));
        Assert.DoesNotContain("Update", UILinks.MethodsOf(typeof(UIDocument)));
    }

    [Fact]
    public void Themes_SurviveWriting_AndABrokenColorIsNamed()
    {
        var ready = UIThemeColors.Ready.Select(t => t with { Font = Layout }).ToList();
        var read = UIThemeSet.Read(UIThemeSet.Write(ready));
        Assert.Equal(ready.Select(t => (t.Name, t.Text.ToHex(), t.Shade.ToHex(), t.Rounding, t.Font)), read.Select(t => (t.Name, t.Text.ToHex(), t.Shade.ToHex(), t.Rounding, t.Font)));
        Assert.Equal(ready.Count, read.Select(t => t.Name).Distinct().Count());
        Assert.Equal(6f, UIThemeSet.Read("{\"themes\":[{\"name\":\"Mine\"}]}")[0].Rounding);
        Assert.Contains("themes[0].accent", Assert.Throws<Serialization.SerializationException>(() => UIThemeSet.Read("{\"themes\":[{\"accent\":\"pink\"}]}")).Message, StringComparison.Ordinal);
        Assert.Throws<Serialization.SerializationException>(() => UIThemeSet.Read("[1]"));
    }

    [Fact]
    public void AButtonChangesTheTheme_OnEveryScreen()
    {
        var scene = new Scene();
        var themes = new UIThemeSet();
        themes.Load(UIThemeSet.Write(UIThemeColors.Ready));
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null) { Themes = themes });
        var (first, second) = (scene.CreateGameObject("A").AddComponent<UIDocument>(), scene.CreateGameObject("B").AddComponent<UIDocument>());
        first.Layout = second.Layout = Layout;
        first.Actions.Add(new UIActionLink { Action = "play", Does = UIDeed.ChangeTheme, Theme = "Candy" });
        scene.Start();
        Frame(scene);
        Assert.Equal("Dark", second.Context!.Theme.Name);
        themes.Use("Light");
        Frame(scene);
        Assert.Equal("Light", second.Context!.Theme.Name);
        Assert.False(themes.Use("Nothing"));
        first.Context!.RaiseAction(first.Root!.Find<Button>("Play")!, "play");
        Frame(scene);
        Assert.Equal(("Candy", "Candy"), (first.Context!.Theme.Name, second.Context!.Theme.Name));
        themes.Next();
        themes.Next();
        Assert.Equal("Dark", themes.Current!.Name); // round again
    }

    public sealed class Hero : Component, IGivesValues
    {
        public int Gold = 3;

        public float Health { get; set; } = 2.456f;

        public string Name { get; } = "Hero";

        public Vector2 Place { get; set; }

        public void Heal() => Health = 10f;

        public void Hurt(int by) => Health -= by;

        public override void Update()
        {
        }

        public object? Give(string name) => name == "gold" ? Gold : null;
    }

    [Fact]
    public void ContextsAreDrawn_ModalLast_ThenByOrder_ThenAsCreated()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        int[] orders = [0, 10, -10, 0, 100, 10, -11, 0, 5, 10];
        foreach (var order in orders)
        {
            system.CreateContext().SortOrder = order;
        }

        system.Contexts[2].Overlay.AddChild(new Panel { ModalLayer = true });
        system.Contexts[7].Overlay.AddChild(new Panel { ModalLayer = true });
        system.Contexts[1].Overlay.AddChild(new Panel { ModalLayer = true, Visible = false });
        system.Contexts[3].Visible = false;

        List<(UIContext Context, bool Modal, int Order)> drawn = [];
        system.SortForDrawing(drawn);

        Assert.Equal(system.Contexts.Where(c => c.Visible).OrderBy(c => c.Modal).ThenBy(c => c.SortOrder), drawn.Select(d => d.Context));
        Assert.Equal([system.Contexts[2], system.Contexts[7]], drawn.TakeLast(2).Select(d => d.Context));
    }

    [Fact]
    public void EnterInAField_DoesNotPressAButtonFocusedInAnotherContext()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var (hud, menu) = (system.CreateContext(), system.CreateContext());
        var pressed = 0;
        var button = hud.Root.AddChild(new Button { Width = 100, Height = 40 });
        button.Clicked += () => pressed++;
        var field = menu.Root.AddChild(new TextField { Width = 100, Height = 40, Top = 100 });
        var input = new InputState();
        system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);

        button.Focus();
        field.Focus();
        input.BeginFrame();
        input.SetKey(Key.Enter, true);
        system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);

        Assert.Null(hud.Focused);
        Assert.Equal(0, pressed);
    }

    [Fact]
    public void LettersOfTheSameFrame_AreTypedBeforeEnterSendsThem()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var field = system.CreateContext().Root.AddChild(new TextField { Width = 100, Height = 40 });
        var sent = "";
        field.Submitted += text => sent = text;
        var input = new InputState();
        system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);
        field.Focus();
        system.Update(input, new Vector2(800, 600), 1f, 1f / 60f); // the field has the keyboard now

        input.BeginFrame();
        input.AddText('h');
        input.AddText('i');
        input.SetKey(Key.Enter, true);
        system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);

        Assert.Equal("hi", sent);
    }

    [Fact]
    public void Tab_MovesTheFocusInOneContextOnly()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var (hud, sheet) = (system.CreateContext(), system.CreateContext());
        sheet.SortOrder = 40;
        var below = hud.Root.AddChild(new Button { Width = 100, Height = 40 });
        var field = sheet.Root.AddChild(new TextField { Width = 100, Height = 40 });
        var result = sheet.Root.AddChild(new Button { Width = 100, Height = 40, Top = 60 });
        var input = new InputState();
        void Tab()
        {
            input.BeginFrame();
            input.SetKey(Key.Tab, true);
            system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);
            input.SetKey(Key.Tab, false);
        }

        system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);
        field.Focus();
        Tab();
        Assert.Same(result, sheet.Focused);
        Assert.Null(hud.Focused);

        below.Focus(); // the layer that has the focus keeps it, though another lies above
        Tab();
        Assert.Same(below, hud.Focused);
        Assert.Null(sheet.Focused);
    }

    [Fact]
    public void AMinimizedWindow_KeepsTheLastSize()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var context = system.CreateContext();
        system.Update(new InputState(), new Vector2(800, 600), 1f, 1f / 60f);
        var size = context.Size;
        system.Update(new InputState(), Vector2.Zero, 1f, 1f / 60f);
        Assert.Equal(size, context.Size);
    }

    [Fact]
    public void AHiddenSpinner_RepaintsNothing()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var context = system.CreateContext();
        var spinner = context.Root.AddChild(new Spinner());
        bool Repaints()
        {
            system.Update(new InputState(), new Vector2(800, 600), 1f, 1f / 60f);
            context.VisualDirty = false;
            system.Update(new InputState(), new Vector2(800, 600), 1f, 1f / 60f);
            return context.VisualDirty;
        }

        Assert.True(Repaints());
        spinner.Visible = false;
        Assert.False(Repaints());
        spinner.Visible = true;
        Assert.True(Repaints());
    }

    [Fact]
    public void OfContextsWithOneOrder_TheOneDrawnOnTopIsClicked()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var clicked = "";
        foreach (var name in new[] { "under", "top" }) // drawn in the order they were made
        {
            system.CreateContext().Root.AddChild(new Panel { HitTestVisible = true, Width = 200, Height = 100 }).PointerClicked += (_, _) => clicked += name;
        }

        var input = new InputState();
        input.SetMousePosition(new Vector2(50, 50));
        foreach (var down in new[] { true, false })
        {
            input.BeginFrame();
            input.SetMouseButton(MouseButton.Left, down);
            system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);
        }

        Assert.Equal("top", clicked);
    }

    [Fact]
    public void APressBesideTheUI_StaysGameplays_WhereverItMoves()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var clicks = 0;
        var hud = system.CreateContext();
        hud.Root.AddChild(new Panel { HitTestVisible = true, Width = 200, Height = 100 }).PointerClicked += (_, _) => clicks++;
        var input = new InputState();
        void Frame(Vector2 at, bool? down = null)
        {
            input.BeginFrame();
            input.SetMousePosition(at);
            if (down is { } held)
            {
                input.SetMouseButton(MouseButton.Left, held);
            }

            system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);
        }

        var (world, label) = (new Vector2(400, 400), new Vector2(50, 50));
        Frame(world, down: true); // a finger starts steering
        Frame(label);
        Assert.True(input.IsMouseButtonDown(MouseButton.Left));
        Frame(label, down: false);
        Assert.True(input.WasMouseButtonReleased(MouseButton.Left));
        Assert.Equal(0, clicks);

        Frame(label, down: true); // a press on the UI is the UI's again, and stays so off it
        Assert.False(input.IsMouseButtonDown(MouseButton.Left));
        Frame(world);
        Assert.False(input.IsMouseButtonDown(MouseButton.Left));
        Frame(label, down: false);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AnOpenDropdown_TakesClicksFromAContextSortedAboveIt()
    {
        var system = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        var (menu, bar) = (system.CreateContext(), system.CreateContext());
        bar.SortOrder = 10; // a bar over the bottom of the screen, where the open list reaches
        var barClicks = 0;
        bar.Root.AddChild(new Panel { HitTestVisible = true, Width = UIUnit.Percent(100), Height = 300, Anchor = new Vector2(0f, 1f), Pivot = new Vector2(0f, 1f) })
            .PointerClicked += (_, _) => barClicks++;
        var dropdown = menu.Root.AddChild(new Dropdown { Width = 200, Top = 200 });
        dropdown.Options.AddRange(["Spam", "Abuse", "Other"]);
        var input = new InputState();
        void Frame()
        {
            system.Update(input, new Vector2(800, 600), 1f, 1f / 60f);
            input.BeginFrame();
        }

        void Click(Vector2 at)
        {
            input.SetMousePosition(at);
            input.SetMouseButton(MouseButton.Left, true);
            Frame();
            input.SetMouseButton(MouseButton.Left, false);
            Frame();
        }

        Frame();
        dropdown.Open();
        Frame();
        var other = menu.Overlay.Descendants().OfType<Label>().Single(l => l.Text == "Other");
        Assert.True(other.Bounds.Center.Y > 300f); // under the bar
        Assert.True(menu.Modal);

        Click(other.Bounds.Center);

        Assert.Equal(2, dropdown.SelectedIndex);
        Assert.Equal(0, barClicks);
        Assert.False(menu.Modal);
    }

    [Fact]
    public void DontDestroyOnLoad_DocumentKeepsItsContext_InTheNewScenesUI()
    {
        var services = new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null);
        var first = new Scene();
        var old = UISystem.Attach(first, services);
        var document = first.CreateGameObject("HUD").AddComponent<UIDocument>();
        document.Layout = Layout;
        first.Start();
        var context = document.Context!;
        document.GameObject.DontDestroyOnLoad();

        var second = new Scene();
        var current = UISystem.Attach(second, services);
        first.MovePersistentObjectsTo(second);
        first.Unload();
        second.Start();

        Assert.Same(context, document.Context);
        Assert.Equal((0, 1), (old.Contexts.Count, current.Contexts.Count));
        Assert.Same(second, context.Scene);
        Assert.NotNull(document.Root!.Find<Button>("Play"));
    }

    [Fact]
    public void Handlers_RunInTheScenesContext_AndAThrowingHandlerIsLoggedNotFatal()
    {
        var scene = new Scene();
        var loader = new RecordingLoader();
        scene.Loader = loader;
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        var document = scene.CreateGameObject("HUD").AddComponent<UIDocument>();
        document.Layout = Layout;
        scene.Start();
        var ui = document.Context!;
        var input = new InputState();
        void Frame()
        {
            system.Update(input, new Vector2(800, 600), 1f, 0.016f);
            input.BeginFrame();
        }

        Frame();
        ui.OnAction("play", _ => SceneManager.LoadScene("Scenes/Next.brls")); // needs the scene's context
        var play = document.Root!.Find<Button>("Play")!;
        play.Clicked += () => throw new InvalidOperationException("game bug");
        input.SetMousePosition(play.Bounds.Center);
        Frame();
        input.SetMouseButton(MouseButton.Left, true);
        Frame();
        input.SetMouseButton(MouseButton.Left, false);
        Frame(); // the click: the action loads a scene, then the Clicked handler throws

        Assert.Equal(["Scenes/Next.brls"], loader.Requests);
        Assert.Equal(1, scene.ScriptExceptionCount);
        Assert.Equal(("Button", "Clicked", "Play"), (scene.RecentScriptErrors.Single().Component, scene.RecentScriptErrors.Single().Callback, scene.RecentScriptErrors.Single().GameObject));
    }

    [Fact]
    public void After_RunsInTheScenesContext()
    {
        var scene = new Scene();
        var loader = new RecordingLoader();
        scene.Loader = loader;
        var system = UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => System.Text.Encoding.UTF8.GetBytes(Menu()), null));
        var document = scene.CreateGameObject("HUD").AddComponent<UIDocument>();
        document.Layout = Layout;
        scene.Start();
        var input = new InputState();
        system.Update(input, new Vector2(800, 600), 1f, 0.016f);

        document.Root!.After(0.01f, () => SceneManager.LoadScene("Scenes/Next.brls")); // a fade out, then leave
        system.Update(input, new Vector2(800, 600), 1f, 0.016f);

        Assert.Equal(["Scenes/Next.brls"], loader.Requests);
        Assert.Equal(0, scene.ScriptExceptionCount);
    }

    [Fact]
    public void MoveToScene_TakesACodeBuiltContext_IntoTheNextScenesUI_AsItIs()
    {
        var first = new Scene();
        var old = UISystem.Attach(first, new UIServices(UIHarness.Font, null, null, null));
        var context = old.CreateContext();
        var label = context.Root.AddChild(new Label { Text = "Loading" });
        var second = new Scene();
        var next = UISystem.Attach(second, new UIServices(UIHarness.Font, null, null, null));

        Assert.True(context.MoveToScene(second));
        Assert.DoesNotContain(context, old.Contexts);
        Assert.Contains(context, next.Contexts);
        Assert.Same(label, context.Root.Children[0]); // the same elements, not rebuilt
        Assert.True(context.MoveToScene(second)); // already there
        Assert.False(context.MoveToScene(new Scene())); // no UI in that scene
        Assert.Contains(context, next.Contexts);
    }

    private sealed class RecordingLoader : ISceneLoader
    {
        public List<string> Requests { get; } = [];

        public void RequestLoad(string path) => Requests.Add(path);

        public void RequestLoad(AssetRef scene) => Requests.Add(scene.ToString());
    }

    [Fact]
    public void ABrokenLayout_LeavesAnEmptyContext_InsteadOfFailingTheScene()
    {
        var scene = new Scene();
        UISystem.Attach(scene, new UIServices(UIHarness.Font, null, _ => """{ "schemaVersion": 1, "root": { "type": "Spaceship" } }"""u8.ToArray(), null));
        var document = scene.CreateGameObject("HUD").AddComponent<UIDocument>();
        document.Layout = Layout;
        scene.Start();
        Assert.NotNull(document.Context);
        Assert.Null(document.Root);
    }

    [Fact]
    public void CreateTexture_GoesToTheHost_AndSaysSoWhenTheHostHasNoGpu()
    {
        var image = Graphics.Image.Solid(2, 2, Mathematics.Color.White);
        var bare = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null));
        Assert.Throws<InvalidOperationException>(() => bare.CreateTexture(image, "Cover"));

        Graphics.Image? uploaded = null;
        var hosted = UISystem.Attach(new Scene(), new UIServices(UIHarness.Font, null, null, null, (i, name) =>
        {
            uploaded = i;
            throw new NotSupportedException(name); // a real host returns the device's texture
        }));
        Assert.Equal("Cover", Assert.Throws<NotSupportedException>(() => hosted.CreateTexture(image, "Cover")).Message);
        Assert.Same(image, uploaded);
    }
}
