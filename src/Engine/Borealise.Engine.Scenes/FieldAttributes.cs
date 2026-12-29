// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

namespace Borealise.Engine;

/// <summary>
/// Keeps a number between two values in the editor and shows a slider for it: <c>[Range(0, 10)] public float Speed = 3f;</c>. On a list it is
/// about each number in it. The game itself may set any value.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class RangeAttribute(double min, double max) : Attribute
{
    public double Min { get; } = Math.Min(min, max);

    public double Max { get; } = Math.Max(min, max);
}

/// <summary>A heading over a field in the editor's Properties: <c>[Header("Jumping")]</c>.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class HeaderAttribute(string text) : Attribute
{
    public string Text { get; } = text;
}

/// <summary>
/// What the editor says about a field when the mouse rests on its name. Without it that is the field's own <c>/// &lt;summary&gt;</c>, which
/// also shows in the Script Editor.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class TooltipAttribute(string text) : Attribute
{
    public string Text { get; } = text;
}

/// <summary>A text of several lines: the editor gives it a box of this height, over the whole width.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class MultilineAttribute(int lines = 3) : Attribute
{
    public int Lines { get; } = Math.Clamp(lines, 1, 40);
}

/// <summary>An empty space over a field in the editor's Properties, in pixels.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class SpaceAttribute(float height = 10f) : Attribute
{
    public float Height { get; } = Math.Clamp(height, 0f, 400f);
}

/// <summary>
/// The page about a component, opened from its help in the editor: <c>[HelpUrl("https://example.com/fan")] public sealed class Fan : Component</c>.
/// Only http and https addresses count.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class HelpUrlAttribute(string url) : Attribute
{
    public string Url { get; } = url;

    /// <summary>The address, or null when it is none that a browser should be sent to.</summary>
    public Uri? Address => Uri.TryCreate(Url, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) ? address : null;
}

/// <summary>A number that is a collision layer: the editor shows the project's names for it (<see cref="PhysicsLayers"/>): <c>[PhysicsLayer] public int Bullets;</c>.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class PhysicsLayerAttribute : Attribute;

/// <summary>A number that is a layer for drawing: the editor shows the project's names for it (<see cref="SortingLayers"/>).</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class SortingLayerAttribute : Attribute;

/// <summary>
/// The editor shows a field only while another one has this value, or one of these: <c>[ShowWhen(nameof(Explodes), true)] public float Radius;</c>.
/// With several of them all have to be so.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = true)]
public sealed class ShowWhenAttribute(string member, params object[] values) : Attribute
{
    public string Member { get; } = member;

    public IReadOnlyList<object> Values { get; } = values;
}

/// <summary>
/// A component does not work without another one on its object: whoever adds it, in the editor or with AddComponent, adds that one too when it is
/// not there yet. <c>[RequireComponent(typeof(Rigidbody2D))] public sealed class Rocket : Component</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequireComponentAttribute(Type component) : Attribute
{
    public Type Component { get; } = component;
}

/// <summary>
/// The value a member gets from a scene or prefab that does not say it, made before the member was there. For a new setting that is on for new
/// components and would change what old scenes do.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class WhenNotSavedAttribute(object value) : Attribute
{
    public object Value { get; } = value;
}
