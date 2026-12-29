// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI;

/// <summary>
/// Shows a UI layout asset (<c>.brlsui</c>, made in the editor's UI Editor) in its own context while the component is
/// active. Game code binds behaviour by action name (<c>GetComponent&lt;UIDocument&gt;().Context!.OnAction("play", ...)</c>)
/// and data by name (<c>.Data.Set("score", score)</c>, for the layout's <c>bind</c> entries). <see cref="Values"/> and
/// <see cref="Actions"/> do both without code; the UI Editor fills them.
/// Without a UI system in the scene (the editor's edit mode) it shows nothing.
/// </summary>
[ComponentId("Borealise.Engine.UIDocument")]
public sealed class UIDocument : Component, ISwitched
{
    private UIValueFeed? _feed;
    private Scene? _held; // the scene whose time it holds
    private bool? _asked;
    private float _size; // of the player, as the context has it
    private (bool Takes, string First) _steers = (false, "");
    private bool _checked;
    private bool _answered; // the key is down, and another screen took it

    [SerializeField]
    [AssetType(AssetTypes.UILayout)]
    public AssetRef Layout { get; set; }

    /// <summary>Contexts with a higher order draw on top and get input first.</summary>
    [SerializeField]
    public int SortOrder { get; set; }

    /// <summary>Logical pixels to window pixels (UI scale).</summary>
    [SerializeField]
    public float Scale { get; set; } = 1f;

    /// <summary>The screen size it was laid out for, such as 1280 by 720: it shrinks and grows with the window to look the same. (0, 0) keeps its size in pixels.</summary>
    [SerializeField]
    public Vector2 DesignedFor { get; set; }

    /// <summary>What of <see cref="DesignedFor"/> has to fit the window.</summary>
    [SerializeField]
    public UIFit Fit { get; set; }

    /// <summary>
    /// The least size of what is pressed on a touch screen, in the phone's points, however small the design is drawn there: 44 is about a
    /// fingertip. 0 (the default) leaves everything as it was laid out. With a mouse it does nothing.
    /// </summary>
    [SerializeField]
    public float FingerSize { get; set; }

    /// <summary>
    /// How large the player wants the interface, in percent, 80 to 150: one for all the game's screens, and remembered. A slider of a settings
    /// screen linked to it needs no script.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822", Justification = "Layouts are linked to the values of an object's components.")]
    public float InterfaceSize
    {
        get => UISize.Chosen;
        set => UISize.Chosen = value;
    }

    /// <summary>It waits until it is shown: by its key, a button, a trigger or <see cref="Show"/>.</summary>
    [SerializeField]
    public bool StartsHidden { get; set; }

    /// <summary>Shows and hides it, such as Escape for a pause menu. Of several screens with the same key one press turns only one: the one on top of those that show, else the one with the highest <see cref="SortOrder"/>.</summary>
    [SerializeField]
    public Key ToggleKey { get; set; }

    /// <summary>The game stands still while it shows.</summary>
    [SerializeField]
    public bool PausesGame { get; set; }

    /// <summary>
    /// The same as <see cref="ToggleKey"/> with an action of the input map, such as "Pause": then it opens with everything the action is
    /// bound to, a gamepad's Start as well.
    /// </summary>
    [SerializeField]
    public string ToggleAction { get; set; } = "";

    /// <summary>
    /// Arrows, the D-pad and the left stick go over its buttons, A presses and B goes back; the game does not get them meanwhile. A screen
    /// that <see cref="PausesGame"/> does it anyway. For a main menu, not for what shows during play.
    /// </summary>
    [SerializeField]
    public bool TakesGamepad { get; set; }

    /// <summary>The name of the element a gamepad starts at; empty: the first one.</summary>
    [SerializeField]
    public string FirstSelected { get; set; } = "";

    /// <summary>
    /// Escape, a gamepad's B and Android's back hide it, before they do anything in the game or a screen under it: for settings over a menu.
    /// A screen with a <see cref="ToggleKey"/> or a <see cref="ToggleAction"/> goes away with B without it.
    /// </summary>
    [SerializeField]
    public bool BackHides { get; set; }

    /// <summary>Where the layout's data names get their values from.</summary>
    [SerializeField]
    public List<UIValueLink> Values { get; set; } = [];

    /// <summary>What the layout's buttons do.</summary>
    [SerializeField]
    public List<UIActionLink> Actions { get; set; } = [];

    /// <summary>Whether the screen is up (its object may still be inactive).</summary>
    public bool IsShown { get; private set; }

    /// <summary>The context showing the layout; null before Awake, without a UI system, or after destruction.</summary>
    public UIContext? Context { get; private set; }

    /// <summary>The loaded layout's root element; null when not loaded.</summary>
    public UIElement? Root { get; private set; }

    /// <summary>Values for the layout's <c>bind</c> entries; set them any time (before Start is fine).</summary>
    public UIData Data { get; } = new();

    /// <summary>Loaded in Awake, so other components can bind actions in their Start.</summary>
    public override void Awake()
    {
        if (UISystem.For(GameObject.Scene) is not { } system)
        {
            return;
        }

        IsShown = _asked ?? !StartsHidden; // Show() may be what wakes it
        Context = system.CreateContext();
        Context.Visible = IsShown;
        Context.ActionInvoked += (_, action) => Do(action);
        Context.Back = GoBack;
        Context.SortOrder = SortOrder;
        Context.FitDesign(DesignedFor, Fit);
        FitPlayer(Context);
        Context.Root.Bind(() => system.Services.Themes.Current, (_, colors) =>
        {
            if (colors is not null)
            {
                Context.Theme = UITheme.Of(colors, FontOf(system, colors));
            }
        }, "game theme");
        if (Layout.IsNone)
        {
            Log.Warn($"UIDocument on '{GameObject.Name}' has no layout.");
            return;
        }

        try
        {
            Root = Context.Root.AddChild(system.LoadLayout(Layout));
            Data.Apply(Root);
        }
        catch (Exception ex) when (ex is SerializationException or IOException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Error($"UIDocument on '{GameObject.Name}': layout {Layout} could not be loaded.", ex);
        }
    }

    private Font? FontOf(UISystem system, UIThemeColors colors)
    {
        try
        {
            return colors.Font.IsNone ? null : system.LoadFont(colors.Font);
        }
        catch (Exception ex) when (ex is IOException or KeyNotFoundException or InvalidOperationException or InvalidDataException)
        {
            Log.Error($"The font of the theme '{colors.Name}' could not be loaded.", ex);
            return null;
        }
    }

    public override void Start()
    {
        _feed = new UIValueFeed(this, message => Log.Warn(message));
        _feed.Connect(); // after every Awake
    }

    /// <summary>What the player and the device ask for. A slider that is being dragged does not grow under the finger.</summary>
    private void FitPlayer(UIContext context)
    {
        if (_steers != (TakesGamepad || PausesGame, FirstSelected))
        {
            _steers = (TakesGamepad || PausesGame, FirstSelected); // only a change: code may have set the context's own
            (context.TakesGamepad, context.FirstFocus) = _steers;
        }

        context.FingerSize = Application.TouchScreen ? FingerSize : 0f;
        if (_size != InterfaceSize && context.Pressed is null)
        {
            _size = InterfaceSize;
            context.Scale = Scale * _size / 100f;
        }
    }

    public override void Update()
    {
        if (Context is { } context)
        {
            FitPlayer(context);
        }

        if (!_checked)
        {
            _checked = true; // after every Start, which may add actions
            if (ToggleAction.Length > 0 && Input.Actions is { } actions && actions.Find(ToggleAction) is null)
            {
                Log.Warn($"'{GameObject.Name}' opens with the action '{ToggleAction}', which the game does not have: add it in the Input tool.");
            }
        }

        var isPressed = IsAskedFor;
        if (isPressed && !_answered)
        {
            // the first to see the press decides for all of them
            var screens = GameObject.Scene.FindObjectsOfType<UIDocument>().Where(d => d.IsAskedFor && d.Enabled && d.GameObject.ActiveInHierarchy).Reverse().ToList();
            foreach (var other in screens)
            {
                other._answered = other != this;
            }

            var top = screens.OrderByDescending(d => d.IsShown).ThenByDescending(d => d.Context?.SortOrder ?? d.SortOrder).First();
            top.Switch(!top.IsShown);
            return;
        }

        _answered = false;
    }

    private bool IsAskedFor => (ToggleKey != Key.Unknown && Input.GetKeyDown(ToggleKey)) || (ToggleAction.Length > 0 && Input.Actions?.Find(ToggleAction)?.WasPressed == true);

    private bool GoBack(bool gamepad)
    {
        if (!BackHides && !(gamepad && (ToggleKey != Key.Unknown || ToggleAction.Length > 0)))
        {
            return false;
        }

        Hide();
        return true;
    }

    /// <summary>After the frame's scripts, so the screen shows what they did.</summary>
    public override void LateUpdate()
    {
        if (IsShown)
        {
            _feed?.Read();
        }
    }

    public void Show() => Switch(true);

    public void Hide() => Switch(false);

    public void Toggle() => Switch(!IsShown);

    public void Switch(bool isOn)
    {
        IsShown = isOn;
        _asked = isOn;
        if (isOn && !GameObject.ActiveInHierarchy)
        {
            GameObject.SetActive(true);
        }

        Apply(isOn && GameObject.ActiveInHierarchy);
    }

    public override void OnEnable()
    {
        _answered = false;
        Apply(IsShown);
    }

    public override void OnDisable() => Apply(false);

    private void Apply(bool visible)
    {
        Context?.Visible = visible;
        if (visible && PausesGame)
        {
            _held ??= GameObject.Scene;
            _held.HoldTime(this);
        }
        else if (!visible)
        {
            _held?.ReleaseTime(this);
            _held = null;
        }
    }

    /// <summary>What the links say an action does; code that listens to it by name gets it as well.</summary>
    private void Do(string action)
    {
        foreach (var link in Actions.Where(l => l.Action == action).ToArray())
        {
            if (link.Does is UIDeed.Call or UIDeed.Show or UIDeed.Hide or UIDeed.ShowOrHide && link.Target is not { IsDestroyed: false })
            {
                Log.Warn($"The button '{action}' of '{GameObject.Name}' has no object to act on: choose one in the UI Editor.");
                continue;
            }

            switch (link.Does)
            {
                case UIDeed.Call when UILinks.Method(link.Target!, link.Method) is { } method:
                    method();
                    break;
                case UIDeed.Call:
                    Log.Warn($"The button '{action}' of '{GameObject.Name}' calls '{link.Method}', which '{link.Target!.Name}' does not have.");
                    break;
                case UIDeed.Show or UIDeed.Hide or UIDeed.ShowOrHide:
                    Turn(link.Target!, link.Does);
                    break;
                case UIDeed.LoadScene when link.Scene.IsNone:
                    Log.Warn($"The button '{action}' of '{GameObject.Name}' has no scene to go to: choose one in the UI Editor.");
                    break;
                case UIDeed.LoadScene:
                    SceneManager.LoadScene(link.Scene);
                    break;
                case UIDeed.ChangeTheme when link.Theme.Length == 0:
                    UI.Themes.Next();
                    break;
                case UIDeed.ChangeTheme:
                    if (!UI.Themes.Use(link.Theme))
                    {
                        Log.Warn($"The button '{action}' of '{GameObject.Name}' changes the theme to '{link.Theme}', which the game does not have.");
                    }

                    break;
                case UIDeed.Quit:
                    Application.Quit();
                    break;
            }
        }
    }

    private static void Turn(GameObject target, UIDeed deed)
    {
        if (target.GetComponent<UIDocument>() is { } screen)
        {
            screen.Switch(deed == UIDeed.Show || (deed == UIDeed.ShowOrHide && !(screen.IsShown && target.ActiveInHierarchy)));
        }
        else
        {
            target.SetActive(deed == UIDeed.Show || (deed == UIDeed.ShowOrHide && !target.ActiveSelf));
        }
    }

    /// <summary>Moved by DontDestroyOnLoad: the context joins the new scene's UI (with the fonts it may use).</summary>
    protected override void OnMovedToScene(Scene previous)
    {
        if (Context is null || UISystem.For(previous) is null)
        {
            return;
        }

        if (!Context.MoveToScene(GameObject.Scene))
        {
            Context.Dispose(); // no UI in the new scene
            (Context, Root) = (null, null);
        }
    }

    public override void OnDestroy()
    {
        Context?.Dispose();
        (Context, Root) = (null, null);
    }
}

public static class UIComponents
{
    public static ComponentRegistry Register(ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return registry.Register<UIDocument>().Register<TouchControls>().Register<ConversationBox>().Register<Talk>();
    }
}

/// <summary>
/// The "ui" engine module: registers UI documents, and draws each scene's UI over it in screen space (a screen layer of
/// the host), with the window's clipboard and the project's fonts and textures.
/// </summary>
public sealed class UIModule : IEngineModule, Runtime.IScreenIntegration, IDiagnosticsIntegration
{
    private Func<UIRenderer?> _renderer = () => null; // the host owns the layer and its renderer

    public string Id => "ui";

    public void Register(ComponentRegistry components) => UIComponents.Register(components);

    /// <summary>The renderer of the host's UI layer (glyph atlas inspection); null before the layer exists.</summary>
    public UIRenderer? Renderer => _renderer();

    public Runtime.IScreenLayer CreateScreenLayer(Runtime.ScreenServices services)
    {
        var layer = new UIScreenLayer(services);
        _renderer = () => layer.Renderer;
        return layer;
    }

    public IEnumerable<Diagnostics.IMetricsProvider> CreateMetricsProviders(Func<Scene?> scene) => [new UIMetrics(scene, () => _renderer())];

    private sealed class UIScreenLayer(Runtime.ScreenServices services) : Runtime.IScreenLayer
    {
        private UIThemeSet? _themes;

        public UIRenderer Renderer { get; } = new(services.Renderer.Device, services.Renderer.DefaultMaterial);

        public void SceneLoaded(Scene scene) => UISystem.Attach(scene, new UIServices(services.DefaultFont, new WindowClipboard(services.Window),
            asset => services.Assets.ReadAllBytes(asset.Guid), asset => services.Resources.GetTexture(asset),
            (image, name) => services.Renderer.Device.CreateTexture(image, SamplerState.LinearClamp, name)) { Themes = _themes ??= UIThemeFiles.Load(services.Assets) }); // now the saves are there, with the player's choice

        public void Update(Scene scene, float deltaSeconds)
        {
            if (UISystem.For(scene) is { } ui)
            {
                using var sample = Core.Diagnostics.Profiler.Sample("UI");
                var window = services.Window;
                var framebufferScale = window.WindowWidth > 0 ? (float)window.FramebufferWidth / window.WindowWidth : 1f;
                ui.Update(window.Input, new Mathematics.Vector2(window.WindowWidth, window.WindowHeight), framebufferScale, deltaSeconds);
            }
        }

        public void Render(Scene scene, int framebufferWidth, int framebufferHeight)
        {
            if (UISystem.For(scene) is { } ui)
            {
                using var sample = Core.Diagnostics.Profiler.Sample("UI");
                services.Renderer.Device.SetRenderTarget(null);
                ui.Render(Renderer, framebufferWidth, framebufferHeight);
            }
        }

        public bool NeedsDraw(Scene scene) => UISystem.For(scene) is { NeedsDraw: true };

        public void Dispose() => Renderer.Dispose();
    }

    /// <summary>Game UI of the current scene: element counts, draws, cache behaviour and the glyph atlas.</summary>
    private sealed class UIMetrics(Func<Scene?> scene, Func<UIRenderer?> renderer) : Diagnostics.IMetricsProvider
    {
        public string Name => "UI";

        public void Collect(Diagnostics.MetricsSnapshot metrics)
        {
            if (scene() is not { } current || UISystem.For(current) is not { } ui)
            {
                return;
            }

            var totals = ui.Totals();
            metrics.Set(Diagnostics.Metrics.UIElements, totals.Elements);
            metrics.Set(Diagnostics.Metrics.UIVisibleElements, totals.Visible);
            metrics.Set(Diagnostics.Metrics.UIDrawCalls, totals.DrawCalls);
            metrics.Set(Diagnostics.Metrics.UIQuads, totals.Quads);
            metrics.Set(Diagnostics.Metrics.UILayoutPasses, totals.LayoutPasses);
            metrics.Set(Diagnostics.Metrics.UIGeometryRebuilds, totals.Rebuilds);
            metrics.Set(Diagnostics.Metrics.UITextLayouts, TextBlock.Builds);
            if (renderer() is { } atlas)
            {
                metrics.Set(Diagnostics.Metrics.UIGlyphs, atlas.Atlas.GlyphCount);
                metrics.Set(Diagnostics.Metrics.UIAtlasPages, atlas.Atlas.PageCount);
            }
        }
    }
}
