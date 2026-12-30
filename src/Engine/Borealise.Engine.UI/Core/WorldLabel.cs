// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

/// <summary>
/// A name, a health bar or a hint that stays over its object: a layout (<c>.brlsui</c>) or a plain text, drawn over the scene and under the
/// game's screens. It goes and comes with the object. The main camera shows it.
/// </summary>
[ComponentId("Borealise.Engine.WorldLabel")]
public sealed class WorldLabel : Component
{
    private UIElement? _holder;
    private Label? _plain;
    private UIValueFeed? _feed;

    /// <summary>What it shows; without one, <see cref="Text"/>.</summary>
    [SerializeField]
    [AssetType(AssetTypes.UILayout)]
    public AssetRef Layout { get; set; }

    [SerializeField]
    public string Text { get; set; } = "";

    /// <summary>From the object's position to the middle of the label's lower edge, in world units. The object's rotation does not turn it.</summary>
    [SerializeField]
    public Vector3 Offset { get; set; } = new(0f, 1f, 0f);

    /// <summary>1 is as large as it was laid out.</summary>
    [SerializeField]
    public float Size { get; set; } = 1f;

    /// <summary>
    /// The distance from the camera at which it has its <see cref="Size"/>; farther away it gets smaller, as the object does. For a camera without
    /// perspective (2D) it is the camera's Orthographic Size, so the label follows its zoom. 0 (the default) keeps it one size.
    /// </summary>
    [SerializeField]
    public float FullSizeAt { get; set; }

    /// <summary>At the edge of the screen it stops, while its object goes on. Behind the camera it hides all the same.</summary>
    [SerializeField]
    public bool KeepOnScreen { get; set; }

    /// <summary>Its buttons can be pressed. Without it a click goes through to the game.</summary>
    [SerializeField]
    public bool TakesClicks { get; set; }

    /// <summary>Where the layout's data names get their values from; without an object, from the label's own.</summary>
    [SerializeField]
    public List<UIValueLink> Values { get; set; } = [];

    /// <summary>Values for the layout's <c>bind</c> entries: <c>label.Data.Set("hp", hp)</c> with a signal, or a function that reads one.</summary>
    public UIData Data { get; } = new();

    /// <summary>The loaded layout or the text; null without a UI system (the editor's edit mode).</summary>
    public UIElement? Root { get; private set; }

    /// <summary>A button of it was pressed; told its action's name.</summary>
    public event Action<string>? Pressed;

    public override void Awake() => Build();

    public override void Start()
    {
        foreach (var link in Values)
        {
            link.From ??= GameObject;
        }

        _feed = new UIValueFeed(GameObject.Name, Values, Data, message => Log.Warn(message));
        _feed.Connect();
    }

    /// <summary>After the frame's scripts, so it shows what they did.</summary>
    public override void LateUpdate()
    {
        _feed?.Read();
        if (_plain is not null && _plain.Text != Text)
        {
            _plain.Text = Text;
        }
    }

    public override void OnEnable() => _holder?.Visible = true;

    public override void OnDisable() => _holder?.Visible = false;

    public override void OnDestroy() => Drop(GameObject.Scene);

    protected override void OnMovedToScene(Scene previous)
    {
        Drop(previous);
        Build();
    }

    private void Build()
    {
        if (UISystem.For(GameObject.Scene) is not { } system)
        {
            return;
        }

        _holder = new UIElement { HitTestVisible = false, Visible = IsActiveAndEnabled, Name = GameObject.Name, Translate = UISystem.Nowhere };
        if (Layout.IsNone)
        {
            Root = _plain = V.Text(Text).FontSize(16).Foreground(Color.White).Background(new Color(0f, 0f, 0f, 0.5f)).Padding(8, 3).Radius(4);
        }
        else
        {
            try
            {
                Root = system.LoadLayout(Layout);
                Data.Apply(Root);
            }
            catch (Exception ex) when (ex is SerializationException or IOException or KeyNotFoundException or InvalidOperationException)
            {
                Log.Error($"The label of '{GameObject.Name}': layout {Layout} could not be loaded.", ex);
                return;
            }
        }

        _holder.AddChild(Root);
        system.AddLabel(this, _holder);
    }

    private void Drop(Scene from)
    {
        UISystem.For(from)?.RemoveLabel(this);
        _holder?.RemoveFromParent();
        _holder?.Dispose();
        (_holder, _plain, Root) = (null, null, null);
    }

    internal bool Has(UIElement element)
    {
        for (var at = element; at is not null; at = at.Parent)
        {
            if (at == _holder)
            {
                return true;
            }
        }

        return false;
    }

    internal void Press(string action) => Pressed?.Invoke(action);

    /// <summary>Puts it where the camera shows its object now. Nothing is laid out again: it is only drawn elsewhere.</summary>
    internal void Place(UIContext context, Camera? camera, ScreenInsets insets)
    {
        if (_holder is not { Visible: true } holder)
        {
            return;
        }

        holder.Interactive = TakesClicks;
        var box = holder.Bounds;
        if (camera is null || box.Width <= 0f || context.PointFor(camera, Transform.Position + Offset) is not { } point)
        {
            holder.Translate = UISystem.Nowhere;
            return;
        }

        var scale = MathF.Max(0f, Size);
        if (FullSizeAt > 0f)
        {
            scale *= FullSizeAt / MathF.Max(1e-3f, camera.Projection == CameraProjection.Orthographic ? camera.OrthographicSize : camera.WorldToScreenPoint(Transform.Position + Offset).Z);
        }

        var size = new Vector2(box.Width, box.Height) * scale;
        var corner = new Vector2(point.X - (size.X * 0.5f), point.Y - size.Y);
        if (KeepOnScreen)
        {
            var free = new ScreenInsets(insets.Left / context.Scale, insets.Top / context.Scale, insets.Right / context.Scale, insets.Bottom / context.Scale).Inside(context.Size);
            corner = new Vector2(Within(corner.X, free.X, free.X + free.Width - size.X), Within(corner.Y, free.Y, free.Y + free.Height - size.Y));
        }

        // On whole pixels, or a text would shiver as the camera moves.
        var pixels = context.Scale * context.FramebufferScale;
        corner = new Vector2(MathF.Round(corner.X * pixels) / pixels, MathF.Round(corner.Y * pixels) / pixels);
        (holder.RenderScale, holder.Translate) = (scale, corner + (size * 0.5f) - box.Center);
    }

    private static float Within(float value, float least, float most) => most < least ? (least + most) * 0.5f : Math.Clamp(value, least, most);
}
