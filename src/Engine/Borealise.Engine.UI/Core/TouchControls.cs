// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.UI;

public enum TouchControlsShow
{
    /// <summary>On phones and tablets (<see cref="Application.TouchScreen"/>).</summary>
    OnTouchScreens,

    /// <summary>Everywhere; the mouse is a finger then, to try them on a computer.</summary>
    Always,
}

/// <summary>
/// A stick and buttons on the screen of a phone. They are a gamepad to the game: one that is played with
/// <c>Input.GetAxis</c> and <c>Input.GetGamepadButtonDown</c> needs nothing else. Turn the component off while a menu is
/// open, so that it does not lie under the menu's buttons.
/// </summary>
[ComponentId("Borealise.Engine.TouchControls")]
public sealed class TouchControls : Component
{
    private const int MouseFinger = int.MinValue;
    private readonly List<Control> _controls = [];
    private readonly Dictionary<int, Control> _held = [];
    private UIContext? _context;
    private Vector2 _laidOut;
    private int _shape;

    [SerializeField]
    public TouchControlsShow Show { get; set; }

    /// <summary>The left stick, in the lower left corner: "Horizontal" and "Vertical".</summary>
    [SerializeField]
    public bool LeftStick { get; set; } = true;

    /// <summary>The right stick, in the lower right corner, for aiming.</summary>
    [SerializeField]
    public bool RightStick { get; set; }

    /// <summary>Buttons on the right; the first is the biggest reach of the thumb.</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public IReadOnlyList<GamepadButton> Buttons { get; set; } = [GamepadButton.A];

    /// <summary>What is written on them; without a text, the button's own name.</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public IReadOnlyList<string> Labels { get; set; } = [];

    /// <summary>1 suits a thumb on most phones.</summary>
    [SerializeField]
    public float Size { get; set; } = 1f;

    [SerializeField]
    public float Opacity { get; set; } = 0.45f;

    /// <summary>Off the camera in a phone's screen, its round corners and the strip for gestures.</summary>
    [SerializeField]
    public bool AvoidsCutouts { get; set; } = true;

    public override void OnEnable() => UISystem.For(GameObject.Scene)?.TouchControls.Add(this);

    public override void OnDisable()
    {
        UISystem.For(GameObject.Scene)?.TouchControls.Remove(this);
        _held.Clear();
        _context?.Dispose();
        _context = null;
    }

    protected override void OnMovedToScene(Scene previous)
    {
        UISystem.For(previous)?.TouchControls.Remove(this);
        _context?.Dispose();
        _context = null;
        if (IsActiveAndEnabled && UISystem.For(GameObject.Scene) is { } system && !system.TouchControls.Contains(this))
        {
            system.TouchControls.Add(this);
        }
    }

    /// <summary>Before the UI and the scripts: reads the fingers. Returns what they hold down; <paramref name="pointer"/> when the finger that is the mouse is on a control.</summary>
    internal GamepadReading Read(UISystem system, InputState input, Vector2 window, ref bool pointer)
    {
        if (!(Show == TouchControlsShow.Always || input.TouchScreen) || window.X <= 0f || window.Y <= 0f)
        {
            _context?.Visible = false;
            _held.Clear();
            return default;
        }

        Build(system, window, AvoidsCutouts ? system.SafeInsets : default);
        IReadOnlyList<Touch> touches = input.Touches;
        if (touches.Count == 0 && Show == TouchControlsShow.Always && (input.IsMouseButtonDown(MouseButton.Left) || input.WasMouseButtonReleased(MouseButton.Left)))
        {
            touches = [new Touch(MouseFinger, input.MousePosition, Vector2.Zero, input.MousePosition, input.WasMouseButtonPressed(MouseButton.Left) ? TouchPhase.Began : input.IsMouseButtonDown(MouseButton.Left) ? TouchPhase.Held : TouchPhase.Ended)];
        }

        foreach (var gone in _held.Keys.Where(id => touches.All(t => t.Id != id)).ToArray())
        {
            _held.Remove(gone);
        }

        var reading = default(GamepadReading);
        foreach (var touch in touches)
        {
            if (touch.Phase == TouchPhase.Began && _controls.Where(c => (touch.Position - c.Center).Magnitude <= c.Radius * 1.35f).MinBy(c => (touch.Position - c.Center).Magnitude / c.Radius) is { } under)
            {
                _held[touch.Id] = under;
            }

            if (!_held.TryGetValue(touch.Id, out var control))
            {
                continue;
            }

            pointer |= touch.Position == input.MousePosition; // the first finger is the mouse too: the game must not take it for a click
            if (touch.Phase == TouchPhase.Ended)
            {
                _held.Remove(touch.Id);
            }
            else if (control.Button is { } button)
            {
                reading = reading with { Buttons = reading.Buttons | GamepadReading.Bit(button) };
            }
            else
            {
                var tilt = Vector2.ClampMagnitude((touch.Position - control.Center) / control.Radius, 1f);
                control.Tilt = tilt;
                tilt = new Vector2(tilt.X, -tilt.Y);
                reading = control.Right ? reading with { RightStick = tilt } : reading with { LeftStick = tilt };
            }
        }

        foreach (var control in _controls)
        {
            control.Draw(_held.ContainsValue(control), Opacity);
        }

        return reading;
    }

    private void Build(UISystem system, Vector2 window, ScreenInsets insets)
    {
        var shape = HashCode.Combine(insets, LeftStick, RightStick, Size, string.Join(',', Buttons), string.Join('\n', Labels));
        if (_context is { IsDisposed: false } && window == _laidOut && shape == _shape)
        {
            _context.Visible = true;
            return;
        }

        (_laidOut, _shape) = (window, shape);
        _context?.Dispose();
        _context = system.CreateContext();
        _context.SortOrder = -100; // under the game's own screens
        _held.Clear();
        _controls.Clear();
        var unit = Math.Clamp(MathF.Min(window.X, window.Y) * 0.1f, 28f, 56f) * MathF.Max(0.25f, Size);
        var (edge, floor) = (unit * 0.6f, window.Y - MathF.Max(unit * 0.6f, insets.Bottom));
        if (LeftStick)
        {
            _controls.Add(new Control { Center = new Vector2(MathF.Max(edge, insets.Left) + (unit * 1.7f), floor - (unit * 1.7f)), Radius = unit * 1.7f });
        }

        var corner = new Vector2(window.X - MathF.Max(edge, insets.Right), floor);
        if (RightStick)
        {
            _controls.Add(new Control { Center = corner - new Vector2(unit * 1.7f, unit * 1.7f), Radius = unit * 1.7f, Right = true });
        }

        for (var i = 0; i < Buttons.Count; i++)
        {
            // Over a right stick in a row; else the first in the corner and the others around it, where the thumb turns.
            var center = RightStick
                ? corner - new Vector2(unit + (i * unit * 2.3f), (unit * 3.4f) + (unit * 1.4f))
                : i == 0 ? corner - new Vector2(unit * 1.2f, unit * 1.2f)
                : corner - new Vector2(unit * 1.2f, unit * 1.2f) + (Around(i - 1) * unit * 2.5f);
            _controls.Add(new Control { Center = center, Radius = unit, Button = Buttons[i], Label = i < Labels.Count && Labels[i].Length > 0 ? Labels[i] : Buttons[i].ToString() });
        }

        _context.Root.AddChild(V.Stack([.. _controls.Select(c => c.Element())]).Fill().HitTest(false));
    }

    private static Vector2 Around(int index) => (index % 3) switch
    {
        0 => new Vector2(-1f, 0f),
        1 => new Vector2(0f, -1f),
        _ => new Vector2(-0.98f, -0.98f),
    };

    private sealed class Control
    {
        private UIElement _base = null!, _knob = null!;

        public Vector2 Center { get; init; }

        public float Radius { get; init; }

        public GamepadButton? Button { get; init; }

        public bool Right { get; init; }

        public string Label { get; init; } = "";

        public Vector2 Tilt { get; set; }

        public UIElement Element()
        {
            var knob = Radius * (Button is null ? 0.9f : 0f);
            _knob = new UIElement().Size(knob, knob).Radius(knob * 0.5f).Background(Color.White).HitTest(false);
            _base = Button is null
                ? V.Stack(_knob)
                : V.Column(V.Text(Label).FontSize(Math.Clamp(Radius * (Label.Length < 3 ? 0.9f : 0.42f), 10f, 40f)).Foreground(Color.White).HitTest(false)).AlignItems(Align.Center).Justify(Justify.Center);
            return _base.Size(Radius * 2f, Radius * 2f).Radius(Radius).Border(Color.White, 2f).HitTest(false).Anchor(Vector2.Zero, Vector2.Zero, Center.X - Radius, Center.Y - Radius);
        }

        public void Draw(bool held, float opacity)
        {
            _base.Background(new Color(1f, 1f, 1f, held ? 0.45f : 0.15f)).Opacity(Math.Clamp(held ? opacity + 0.25f : opacity, 0f, 1f));
            if (Button is null)
            {
                Tilt = held ? Tilt : Vector2.Zero;
                var at = new Vector2(Radius, Radius) + (Tilt * Radius * 0.55f) - new Vector2(Radius * 0.45f, Radius * 0.45f);
                _knob.Anchor(Vector2.Zero, Vector2.Zero, at.X, at.Y);
            }
        }
    }
}
