// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Reactivity;

namespace Borealise.Engine.UI;

/// <summary>Where an element is in its <see cref="UITransition"/>.</summary>
public enum UIPresence
{
    Hidden,
    Entering,
    Shown,
    Exiting,
}

/// <summary>Showing and hiding with an exit that plays before the element is hidden.</summary>
public static class UITransitions
{
    /// <summary>
    /// Keeps the element's render visibility in step with <paramref name="shown"/>, through a transition. The wanted
    /// state changes at once (the game's navigation never waits); the element enters, or keeps taking no input while
    /// its exit plays and is hidden only when that ends. Showing again mid-exit turns it back from where it is, and a
    /// stale exit never hides it. Focus inside an exiting element is let go. Use instead of <c>Visible(...)</c>.
    /// </summary>
    public static T Present<T>(this T element, Func<bool> shown, UITransition transition, Action<UIPresence>? changed = null)
        where T : UIElement
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(transition);
        var presence = UIPresence.Hidden;
        var turn = 0;
        element.Visible = false;
        void Set(UIPresence next)
        {
            presence = next;
            changed?.Invoke(next);
        }

        return element.Effect(() =>
        {
            var want = shown();
            Reactive.Untrack(() =>
            {
                if (want == presence is UIPresence.Entering or UIPresence.Shown)
                {
                    return;
                }

                var mine = ++turn;
                if (want)
                {
                    if (presence == UIPresence.Hidden)
                    {
                        (element.Opacity, element.Translate, element.RenderScale) = (0f, transition.Offset, transition.Scale);
                    }

                    (element.Visible, element.Interactive) = (true, true);
                    Set(UIPresence.Entering);
                    var enter = transition.Enter;
                    element.AnimateOpacity(1f, enter).AnimateTranslate(Vector2.Zero, enter).AnimateScale(1f, enter)
                        .After(enter.Duration, () => Finish(mine, UIPresence.Shown));
                    return;
                }

                element.Interactive = false; // closing: no new clicks or focus while it fades
                if (element.Context is { Focused: { } focused } context && UIContext.IsSelfOrAncestor(element, focused))
                {
                    context.SetFocus(null);
                }

                Set(UIPresence.Exiting);
                var exit = transition.Exit;
                element.AnimateOpacity(0f, exit).AnimateTranslate(transition.Offset, exit).AnimateScale(transition.Scale, exit)
                    .After(exit.Duration, () => Finish(mine, UIPresence.Hidden));
            });
        });

        void Finish(int mine, UIPresence end)
        {
            if (mine != turn)
            {
                return; // a newer show or hide took over
            }

            if (end == UIPresence.Hidden)
            {
                element.Visible = false;
            }

            Set(end);
        }
    }
}
