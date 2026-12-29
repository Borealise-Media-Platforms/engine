// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Globalization;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

public enum UIProblem
{
    OffScreen,
    CutByParent,
    SmallForFinger,
    CloseTogether,
    Covered,
    TextCut,
    SmallText,
    SizesDisagree,
}

/// <summary>Something in a layout that a player would trip over.</summary>
/// <param name="Screens">On which screens, by their names.</param>
/// <param name="Other">The other one, of two that are in each other's way.</param>
public sealed record UIWarning(UIElement Element, UIProblem Problem, string Text, IReadOnlyList<string> Screens, UIElement? Other = null)
{
    /// <summary>What <see cref="UIChecks.Fix"/> would do, in a few words; null when a person has to decide.</summary>
    public string? Cure { get; init; }
}

/// <summary>Looks a layout over as it is laid out on a screen: what does not fit, cannot be hit or cannot be read.</summary>
public static class UIChecks
{
    /// <summary>About a fingertip, in the points of a phone.</summary>
    public const float Finger = 44f;

    private const float Apart = 8f, Readable = 10f, Slack = 1f;

    /// <param name="context">What the layout was last laid out in.</param>
    /// <param name="screen">The name of that screen.</param>
    /// <param name="touch">It is worked with fingers.</param>
    public static IReadOnlyList<UIWarning> Look(UIElement root, UIContext context, string screen, bool touch)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(context);
        List<UIWarning> found = [];
        List<UIElement> pressed = [];
        void Add(UIElement element, UIProblem problem, string text, UIElement? other = null, string? cure = null)
        {
            if (!element.WithoutWarnings && other is not { WithoutWarnings: true })
            {
                found.Add(new UIWarning(element, problem, text, [screen], other) { Cure = cure });
            }
        }

        var off = UIPlacement.OffScreen(root, context.Size).ToHashSet();
        void Walk(UIElement element, bool scrolls, bool gone)
        {
            foreach (var child in UILayoutDocument.EditableChildren(element).Where(c => c.Visible))
            {
                var (b, inside) = (child.Bounds, element is ScrollView list ? list.ContentBounds : element.ContentBounds);
                var isOff = off.Contains(child);
                if (isOff)
                {
                    Add(child, UIProblem.OffScreen, "reaches out of the screen", cure: UIPlacement.IsFree(child) && Tie(child, context.Size) != child.Anchor ? "Tie it to the nearest edge" : null);
                }
                else if (!gone && element is ScrollView view && (view.Horizontal ? b.Height > inside.Height + Slack : b.X + b.Width > inside.X + inside.Width + Slack))
                {
                    Add(child, UIProblem.CutByParent, view.Horizontal ? "is higher than the list it is in" : "is wider than the list it is in");
                }
                else if (!gone && element.Overflow == Overflow.Clip && element is not ScrollView && !Holds(element.Bounds, b))
                {
                    Add(child, UIProblem.CutByParent, $"is cut off by {Name(element)}");
                }

                if (child.MinWidth > child.MaxWidth || child.MinHeight > child.MaxHeight)
                {
                    Add(child, UIProblem.SizesDisagree, "has a smallest size larger than its largest");
                }

                var inView = !(gone || isOff);
                if (inView && Text(child) is { Length: > 0 })
                {
                    if (child.IsTextCut)
                    {
                        Add(child, UIProblem.TextCut, "has more text than fits");
                    }

                    var size = child.ResolveStyle().FontSize * context.Scale;
                    if (size < Readable)
                    {
                        Add(child, UIProblem.SmallText, string.Create(CultureInfo.InvariantCulture, $"has text only {size:0.#} points high"));
                    }
                }

                if (child.Focusable && child.IsInteractiveInHierarchy && inView)
                {
                    Pressed(child, scrolls || element is ScrollView);
                }

                Walk(child, scrolls || element is ScrollView, !inView);
            }
        }

        void Pressed(UIElement element, bool scrolls)
        {
            var b = element.Bounds;
            var (width, height) = (b.Width * context.Scale, b.Height * context.Scale);
            if (touch && MathF.Min(width, height) < Finger - 0.5f)
            {
                Add(element, UIProblem.SmallForFinger, string.Create(CultureInfo.InvariantCulture, $"is small for a finger: {width:0} by {height:0} points, {Finger:0} is good"), cure: "Large enough for a finger on every touch screen");
            }

            if (scrolls)
            {
                return; // where it is changes
            }

            if (context.HitTest(b.Center) is { } hit && hit != element && !Within(hit, element) && !Within(element, hit) && hit.Context == context)
            {
                Add(element, UIProblem.Covered, $"has {Name(hit)} over it, which takes the clicks", hit);
            }
            else if (touch && pressed.Find(o => Distance(o.Bounds, b) * context.Scale is >= 0f and < Apart - 0.5f) is { } near)
            {
                Add(element, UIProblem.CloseTogether, $"is very close to {Name(near)} for a finger", near);
            }

            pressed.Add(element);
        }

        Walk(root, scrolls: false, gone: false);
        return found;
    }

    /// <summary>The warnings of several screens, what is the same on several as one, in the order of the layout.</summary>
    public static IReadOnlyList<UIWarning> Together(IEnumerable<UIWarning> all, int most = 50)
    {
        ArgumentNullException.ThrowIfNull(all);
        return [.. all.GroupBy(w => (w.Element, w.Problem, w.Other)).Select(g => g.First() with { Screens = [.. g.SelectMany(w => w.Screens).Distinct()], Cure = g.Select(w => w.Cure).FirstOrDefault(c => c is not null) }).Take(most)];
    }

    /// <summary>Does what <see cref="UIWarning.Cure"/> says to the layout. The size for fingers is the screen's (<see cref="UIDocument.FingerSize"/>): the caller sets it.</summary>
    /// <returns>Whether the layout was changed.</returns>
    public static bool Fix(UIWarning warning, Vector2 size)
    {
        ArgumentNullException.ThrowIfNull(warning);
        if (warning is not { Problem: UIProblem.OffScreen, Cure: not null })
        {
            return false;
        }

        UIPlacement.SetAnchor(warning.Element, Tie(warning.Element, size), keepPlace: true);
        return true;
    }

    /// <summary>What an element is called in a sentence: its name, or its kind.</summary>
    public static string Name(UIElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Name.Length > 0 ? element.Name : element.GetType().Name;
    }

    /// <summary>The corner, side or middle of the screen an element is closest to.</summary>
    private static Vector2 Tie(UIElement element, Vector2 size)
    {
        static float Near(float before, float after) => MathF.Abs(before - after) < MathF.Max(8f, 0.05f * (before + after)) ? 0.5f : before < after ? 0f : 1f;
        var (b, area) = (element.Bounds, element.Parent?.ContentBounds ?? new Rect(0f, 0f, size.X, size.Y));
        return new Vector2(Near(b.X - area.X, area.X + area.Width - b.X - b.Width), Near(b.Y - area.Y, area.Y + area.Height - b.Y - b.Height));
    }

    private static string? Text(UIElement element) => UILayoutSerializer.TextPropertyOf(element.GetType())?.GetValue(element) as string;

    private static bool Holds(Rect outer, Rect r) => r.X >= outer.X - Slack && r.Y >= outer.Y - Slack && r.X + r.Width <= outer.X + outer.Width + Slack && r.Y + r.Height <= outer.Y + outer.Height + Slack;

    private static bool Within(UIElement element, UIElement other)
    {
        for (var e = element.Parent; e is not null; e = e.Parent)
        {
            if (e == other)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The room between two rectangles along the axis on which they are further apart; less than 0 when they overlap.</summary>
    private static float Distance(Rect a, Rect b) =>
        MathF.Max(MathF.Max(b.X - a.X - a.Width, a.X - b.X - b.Width), MathF.Max(b.Y - a.Y - a.Height, a.Y - b.Y - b.Height));
}
