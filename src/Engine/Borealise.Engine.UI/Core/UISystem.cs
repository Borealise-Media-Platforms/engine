// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.ECS;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.UI;

/// <summary>What the host gives the UI of a scene: the default font, the clipboard, and access to font and texture assets.</summary>
/// <param name="ReadAsset">Bytes of an asset (project folder or content archives); used to load fonts. Must be thread-safe.</param>
/// <param name="LoadTexture">A texture asset as a GPU texture (cached by the host), or null when missing.</param>
/// <param name="CreateTexture">Uploads pixels the game made or downloaded as a GPU texture the caller owns; null where the host has no GPU (tests).</param>
public sealed record UIServices(Font DefaultFont, IClipboard? Clipboard, Func<AssetRef, byte[]>? ReadAsset, Func<AssetRef, Texture2D?>? LoadTexture,
    Func<Image, string, Texture2D>? CreateTexture = null)
{
    /// <summary>A texture asset, or a picture cut out of one; null: only whole textures, through <see cref="LoadTexture"/>.</summary>
    public Func<AssetRef, TexturePart?>? LoadSprite { get; init; }

    /// <summary>The picture with a name, for marks in texts (<see cref="RichText"/>); null: the game has none.</summary>
    public Func<string, AssetRef?>? FindPicture { get; init; }

    /// <summary>The looks of the game's screens; the same for every scene.</summary>
    public UIThemeSet Themes { get; init; } = new();
}

/// <summary>
/// The UI of one scene: its contexts (created with <see cref="UI.CreateContext"/>), input routing in
/// <see cref="UIContext.SortOrder"/> order (a context under the pointer blocks the ones below), keyboard and mouse
/// capture from gameplay (a press that began beside the UI stays gameplay's until it is let go, wherever it moves:
/// a finger steering a player does not lose them on a label), rendering after the scene, and a font cache. The host
/// attaches it when a scene loads and calls <see cref="Update"/> before gameplay updates, so gameplay sees input the UI took as released.
/// </summary>
public sealed class UISystem : GameSystem
{
    private readonly List<UIContext> _contexts = [];
    private readonly List<(UIContext Context, bool Modal, int Order)> _updating = [], _drawing = []; // this frame's order, kept as lists to fill again
    private bool _walking; // the last steered screen showed its focus
    private bool _worldHoldsPointer;
    private bool _controlsHoldPointer;
    private Vector2 _windowSize = Vector2.One; // the last with an area
    private float _framebufferScale = 1f;
    private static readonly GameLog Log = GameLog.For<UISystem>();
    private readonly Dictionary<AssetRef, Task<Font>> _fonts = [];
    private readonly List<Task<Font>> _adoptedFonts = [];
    private readonly List<(Task<Font> Task, Action<Font> Loaded, Action<Exception>? Failed)> _pending = [];

    private UISystem(Scene scene, UIServices services)
    {
        Scene = scene;
        Services = services;
        scene.Unloaded += _ => Dispose();

        // A failing binding is logged instead of thrown out of the frame; the other effects still run.
        Reactivity.ReactiveRuntime.Current.ErrorHandler ??= ex => Log.Error("A UI binding or effect failed.", ex);
    }

    public UIServices Services { get; }

    /// <summary>
    /// A texture of an image the game decoded itself (<see cref="Image.Decode(byte[], string)"/>: a cover or picture it
    /// downloaded), to show with an <c>Image</c> widget. The caller owns it: dispose it once no widget shows it. Game thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The host cannot create textures (no GPU).</exception>
    public Texture2D CreateTexture(Image image, string debugName)
    {
        ArgumentNullException.ThrowIfNull(image);
        return Services.CreateTexture is { } create ? create(image, debugName) : throw new InvalidOperationException("This host cannot create textures.");
    }

    /// <summary>The scene this UI belongs to: game event handlers run in its context.</summary>
    public Scene Scene { get; }

    public IReadOnlyList<UIContext> Contexts => _contexts;

    /// <summary>The on-screen sticks and buttons that are on.</summary>
    internal List<TouchControls> TouchControls { get; } = [];

    /// <exception cref="InvalidOperationException">The scene already has a UI system.</exception>
    public static UISystem Attach(Scene scene, UIServices services)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(services);
        if (For(scene) is not null)
        {
            throw new InvalidOperationException("The scene already has a UI system.");
        }

        var system = new UISystem(scene, services);
        scene.Systems.Add(system);
        return system;
    }

    public static UISystem? For(Scene scene) => scene?.Systems.Get<UISystem>();

    private int _drawn;
    private UIContext? _captions;
    private Widgets.Label? _caption;

    /// <summary>Whether the UI looks different from when it was last drawn: something changed, moves, came or went.</summary>
    public bool NeedsDraw => _drawn != _contexts.Count || _contexts.Exists(c => c.NeedsDraw);

    public UIContext CreateContext()
    {
        var context = new UIContext(this, Services.DefaultFont) { Clipboard = Services.Clipboard };
        _contexts.Add(context);
        return context;
    }

    /// <summary>
    /// One element of the whole UI has the keyboard, whichever context it is in: a button left focused in a layer below
    /// would be pressed by the Enter meant for a field above it.
    /// </summary>
    internal void TakeFocusFromOthers(UIContext context)
    {
        foreach (var other in _contexts.ToArray()) // a field that loses focus may open or close a layer
        {
            if (other != context && !other.IsDisposed)
            {
                other.SetFocus(null);
            }
        }
    }

    /// <summary>Loads a font asset on a worker thread (reading and parsing are CPU only); cached per asset.</summary>
    /// <exception cref="InvalidOperationException">The host provides no asset access.</exception>
    public Task<Font> LoadFontAsync(AssetRef font)
    {
        var read = Services.ReadAsset ?? throw new InvalidOperationException("This UI system cannot read assets.");
        if (!_fonts.TryGetValue(font, out var task))
        {
            _fonts[font] = task = Task.Run(() => Font.Load(read(font), font.ToString()));
        }

        return task;
    }

    /// <summary>
    /// Loads a font asset on a worker and calls <paramref name="loaded"/> on the game thread (during <see cref="Update"/>),
    /// where it is safe to change UI elements. Without <paramref name="failed"/>, a failure is logged as an error.
    /// </summary>
    public void LoadFont(AssetRef font, Action<Font> loaded, Action<Exception>? failed = null)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        _pending.Add((LoadFontAsync(font), loaded, failed));
    }

    /// <summary>Loads a UI layout asset (<c>.brlsui</c>) as a new element tree; its fonts load through this system's cache.</summary>
    /// <exception cref="SerializationException">The layout is invalid (with every problem and its path).</exception>
    public UIElement LoadLayout(AssetRef layout)
    {
        var read = Services.ReadAsset ?? throw new InvalidOperationException("This UI system cannot read assets.");
        return UILayoutSerializer.Load(System.Text.Encoding.UTF8.GetString(read(layout)), layout.ToString(), font =>
        {
            try
            {
                return LoadFont(font);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or KeyNotFoundException or ArgumentException or UnauthorizedAccessException)
            {
                return null; // a screen in the default font is better than no screen
            }
        }, d => Log.Warn($"{layout}: {d.Path}: {d.Message}"));
    }

    /// <summary>Loads a font asset now (blocking); prefer <see cref="LoadFont(AssetRef, Action{Font}, Action{Exception})"/> during gameplay.</summary>
    public Font LoadFont(AssetRef font) => LoadFontAsync(font).GetAwaiter().GetResult();

    /// <summary>Updates contexts top to bottom and takes keyboard/mouse from gameplay where the UI uses them.</summary>
    /// <param name="windowSize">Viewport size in window pixels.</param>
    /// <param name="insets">What a phone takes from its edges.</param>
    public void Update(InputState input, Vector2 windowSize, float framebufferScale, float deltaSeconds, ScreenInsets insets = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        SafeInsets = insets;
        CompleteLoads();
        if (windowSize.X > 0f && windowSize.Y > 0f)
        {
            (_windowSize, _framebufferScale) = (windowSize, framebufferScale);
        }

        // A minimized window has no area on Windows: laid out for that, menus would turn into a phone's and lose their place.
        (windowSize, framebufferScale) = (_windowSize, _framebufferScale);
        var view = input.ForUI;
        var pressed = view.WasMouseButtonPressed(MouseButton.Left);
        _worldHoldsPointer &= !pressed && (view.IsMouseButtonDown(MouseButton.Left) || view.WasMouseButtonReleased(MouseButton.Left));
        ReadTouchControls(input, windowSize);
        WriteCaption();
        var blocked = _worldHoldsPointer || _controlsHoldPointer;
        if (_controlsHoldPointer)
        {
            input.CaptureForUI(keyboard: false, mouse: true);
        }

        SortForDrawing(_updating);
        var tabOwner = view.WasKeyPressed(Key.Tab) ? TabOwner() : null;
        var steered = SteeredOne();
        var escapeUsed = false;
        for (var i = _updating.Count - 1; i >= 0; i--) // the last drawn first: of two contexts with one order, the one seen on top gets the click
        {
            var context = _updating[i].Context;
            context.MovesFocusOnTab = tabOwner is null || tabOwner == context;
            (context.IsSteered, context.FollowsWalking, context.MayGoBack) = (context == steered, _walking, !escapeUsed);
            context.Update(view, windowSize, framebufferScale, deltaSeconds, pointerBlocked: blocked, insets);
            blocked |= context.WantsMouse;
            input.CaptureForUI(context.WantsKeyboard, context.WantsMouse);
            if (context.WantsKeyboard && context.Focused is Widgets.TextInputBase field)
            {
                input.DescribeTextEntry(field.Placeholder, field is Widgets.TextField { Password: true },
                    new Rect(field.Bounds.X * context.Scale, field.Bounds.Y * context.Scale, field.Bounds.Width * context.Scale, field.Bounds.Height * context.Scale));
            }

            foreach (var key in context.TakenKeys)
            {
                input.TakeForUI(key);
                escapeUsed |= key == Key.Escape;
            }

            foreach (var button in context.TakenButtons)
            {
                input.TakeForUI(button);
            }

            if (context.TakesStick)
            {
                input.TakeStickForUI();
            }
        }

        _updating.Clear(); // let disposed contexts go
        _walking = steered?.FocusVisible ?? _walking;
        _worldHoldsPointer |= pressed && !blocked && view.IsMouseButtonDown(MouseButton.Left);
    }

    /// <summary>What a <see cref="Cutscene"/> says, at the bottom of the screen above everything.</summary>
    private void WriteCaption()
    {
        var said = Cutscene.CaptionIn(Scene);
        if (_captions is { IsDisposed: true } || (_captions is null && said.Length == 0))
        {
            _captions = null;
            if (said.Length == 0)
            {
                return;
            }
        }

        if (_captions is null)
        {
            _captions = CreateContext().UseDesign();
            _captions.SortOrder = 1000;
            _caption = V.Text("").FontSize(24).Wrap().Alignment(TextAlign.Center).Foreground(Color.White).Background(new Color(0f, 0f, 0f, 0.6f)).Padding(16, 8).Radius(8).MaxWidth(900);
            _caption.Translated = false; // it is already
            _captions.Root.AddChild(V.Column(V.Spacer(), _caption).AlignItems(Align.Center).Padding(24, 40).Fill().HitTest(false));
        }

        _captions.Visible = said.Length > 0;
        _caption!.Text = said;
    }

    /// <summary>Where a label is that has no place on the screen.</summary>
    internal static readonly Vector2 Nowhere = new(-100000f, -100000f);

    private readonly List<WorldLabel> _labels = [];
    private UIContext? _labelLayer;

    /// <summary>What a phone takes from the screen's edges now, in window pixels.</summary>
    internal ScreenInsets SafeInsets { get; private set; }

    /// <summary>All labels are in one context, so that a hundred of them are one layout and one drawing.</summary>
    internal void AddLabel(WorldLabel label, UIElement holder)
    {
        if (_labelLayer is null or { IsDisposed: true })
        {
            _labelLayer = CreateContext();
            _labelLayer.SortOrder = -200; // under the game's screens and the touch controls
            _labelLayer.Root.HitTestVisible = false;
            _labelLayer.ActionInvoked += (element, action) => _labels.Find(l => l.Has(element))?.Press(action);
            FollowTheme(_labelLayer);
        }

        _labels.Add(label);
        _labelLayer.Root.AddChild(holder);
    }

    internal void RemoveLabel(WorldLabel label) => _labels.Remove(label);

    /// <summary>As the last thing before drawing: the camera and the objects are where the frame shows them.</summary>
    internal void PlaceLabels()
    {
        if (_labels.Count == 0 || _labelLayer is not { IsDisposed: false } layer)
        {
            return;
        }

        if (layer.Scale != UISize.Chosen / 100f)
        {
            layer.Scale = UISize.Chosen / 100f; // only a change: setting it lays everything out again
        }

        layer.LayoutIfDirty();
        var camera = Scene.MainCamera;
        foreach (var label in _labels)
        {
            label.Place(layer, camera, SafeInsets);
        }
    }

    /// <summary>Gives a context the look the game's screens have, now and when it changes.</summary>
    internal void FollowTheme(UIContext context) => context.Root.Bind(() => Services.Themes.Current, (_, colors) =>
    {
        if (colors is not null)
        {
            context.Theme = UITheme.Of(colors, FontOf(colors));
        }
    }, "game theme");

    private Font? FontOf(UIThemeColors colors)
    {
        try
        {
            return colors.Font.IsNone ? null : LoadFont(colors.Font);
        }
        catch (Exception ex) when (ex is IOException or KeyNotFoundException or InvalidOperationException or InvalidDataException)
        {
            Log.Error($"The font of the theme '{colors.Name}' could not be loaded.", ex);
            return null;
        }
    }

    private void ReadTouchControls(InputState input, Vector2 window)
    {
        var (reading, pointer) = (default(GamepadReading), false);
        foreach (var controls in TouchControls.ToArray())
        {
            var one = controls.Read(this, input, window, ref pointer);
            reading = new GamepadReading(reading.LeftStick + one.LeftStick, reading.RightStick + one.RightStick, 0f, 0f, reading.Buttons | one.Buttons);
        }

        _controlsHoldPointer = pointer;
        input.SetScreenGamepad(reading);
    }

    /// <summary>The topmost context that lets a gamepad steer it; none under a dialog of one that does not.</summary>
    private UIContext? SteeredOne()
    {
        for (var i = _updating.Count - 1; i >= 0; i--)
        {
            if (_updating[i].Context.TakesGamepad || _updating[i].Modal)
            {
                return _updating[i].Context.TakesGamepad ? _updating[i].Context : null;
            }
        }

        return null;
    }

    /// <summary>
    /// The one context Tab moves the focus in: the modal one, else where the focus is, else the topmost that can take it.
    /// With one focus for all of them, each moving its own would leave it in the layer handled last.
    /// </summary>
    private UIContext? TabOwner()
    {
        UIContext? focused = null, first = null;
        for (var i = _updating.Count - 1; i >= 0; i--)
        {
            var (context, modal, _) = _updating[i];
            if (modal)
            {
                return context;
            }

            focused ??= context.Focused is not null ? context : null;
            first ??= focused is null && context.HasFocusable ? context : null;
        }

        return focused ?? first;
    }

    /// <summary>Draws all visible contexts, bottom to top, into the current target.</summary>
    public void Render(UIRenderer renderer, int framebufferWidth, int framebufferHeight)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        PlaceLabels();
        SortForDrawing(_drawing);
        renderer.BeginFrame();
        foreach (var (context, _, _) in _drawing)
        {
            renderer.Render(context, framebufferWidth, framebufferHeight);
        }

        renderer.EndFrame();
        _drawing.Clear();
        _drawn = _contexts.Count;
        foreach (var context in _contexts)
        {
            context.Drawn();
        }
    }

    /// <summary>
    /// The visible contexts bottom to top: modal ones above the rest, then by <see cref="UIContext.SortOrder"/>, then as
    /// they were created. A snapshot, as handlers may create and dispose contexts while it is walked.
    /// </summary>
    internal void SortForDrawing(List<(UIContext Context, bool Modal, int Order)> into)
    {
        into.Clear();
        foreach (var context in _contexts)
        {
            if (!context.Visible)
            {
                continue;
            }

            var (modal, order) = (context.Modal, context.SortOrder);
            var at = into.Count; // a handful of contexts, mostly in order already
            while (at > 0 && (into[at - 1].Modal == modal ? into[at - 1].Order > order : into[at - 1].Modal))
            {
                at--;
            }

            into.Insert(at, (context, modal, order));
        }
    }

    /// <summary>Totals over all contexts, for diagnostics.</summary>
    public (int Contexts, int Elements, int Visible, int Quads, int DrawCalls, long LayoutPasses, long Rebuilds) Totals() =>
        (_contexts.Count, _contexts.Sum(c => c.Statistics.Elements), _contexts.Sum(c => c.Statistics.VisibleElements), _contexts.Sum(c => c.Statistics.Quads),
         _contexts.Sum(c => c.Statistics.DrawCalls), _contexts.Sum(c => c.Statistics.LayoutPasses), _contexts.Sum(c => c.Statistics.GeometryRebuilds));

    internal void Remove(UIContext context) => _contexts.Remove(context);

    internal void Add(UIContext context) => _contexts.Add(context);

    /// <summary>
    /// Takes over the fonts another scene's UI loaded, before it unloads and disposes them: a context moved here by
    /// DontDestroyOnLoad may still draw with them. Fonts this scene loaded too stay alive until it unloads.
    /// </summary>
    internal void AdoptFonts(UISystem from)
    {
        foreach (var (asset, task) in from._fonts)
        {
            if (!_fonts.TryAdd(asset, task))
            {
                _adoptedFonts.Add(task);
            }
        }

        from._fonts.Clear();
        _adoptedFonts.AddRange(from._adoptedFonts);
        from._adoptedFonts.Clear();
    }

    private void CompleteLoads()
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (task, loaded, failed) = _pending[i];
            if (!task.IsCompleted)
            {
                continue;
            }

            _pending.RemoveAt(i);
            if (task.IsCompletedSuccessfully)
            {
                var font = task.Result;
                Scene.RunGameCode(() => loaded(font), nameof(UISystem), "FontLoaded", font.FamilyName);
            }
            else if (failed is not null)
            {
                var error = task.Exception?.InnerException ?? new OperationCanceledException("Font loading was cancelled.");
                Scene.RunGameCode(() => failed(error), nameof(UISystem), "FontFailed", error.Message);
            }
            else
            {
                Log.Error("A font could not be loaded.", task.Exception?.InnerException);
            }
        }
    }

    private void Dispose()
    {
        foreach (var context in _contexts.ToList())
        {
            context.Dispose();
        }

        foreach (var task in _fonts.Values.Concat(_adoptedFonts).Where(t => t.IsCompletedSuccessfully))
        {
            task.Result.Dispose();
        }

        _adoptedFonts.Clear();

        _fonts.Clear();
    }
}

/// <summary>Game-code entry points to the UI of the running scene.</summary>
public static class UI
{
    /// <summary>Creates a UI context in the current scene. Dispose it (e.g. in <c>OnDestroy</c>) to remove it.</summary>
    /// <exception cref="InvalidOperationException">Outside scene callbacks, or the host attached no UI system.</exception>
    public static UIContext CreateContext() => System.CreateContext();

    /// <summary>Loads a font asset (TTF or OTF) without blocking the frame. Await it only where continuing on a worker thread is fine.</summary>
    public static Task<Font> LoadFontAsync(AssetRef font) => System.LoadFontAsync(font);

    /// <summary>Loads a saved UI layout asset as a new element tree (add it to a context's root); bind behaviour with actions.</summary>
    public static UIElement LoadLayout(AssetRef layout) => System.LoadLayout(layout);

    /// <summary>Loads a font asset on a worker and calls <paramref name="loaded"/> on the game thread: the safe way to apply it to UI.</summary>
    public static void LoadFont(AssetRef font, Action<Font> loaded, Action<Exception>? failed = null) => System.LoadFont(font, loaded, failed);

    /// <summary>The looks of the game's <see cref="UIDocument"/> screens: <c>UI.Themes.Use("Light")</c>.</summary>
    public static UIThemeSet Themes => System.Services.Themes;

    private static UISystem System => UISystem.For(SceneManager.ActiveScene)
        ?? throw new InvalidOperationException("This scene has no UI system; the game host attaches one when the scene loads.");
}
