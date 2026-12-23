// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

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
        var serializer = new SceneSerializer(UIComponents.Register(ComponentRegistry.CreateDefault()));
        var copy = serializer.Deserialize(serializer.Serialize(scene)).Scene.Find("HUD")!.GetComponent<UIDocument>()!;
        Assert.Equal((Layout, 5, 1.5f), (copy.Layout, copy.SortOrder, copy.Scale));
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
