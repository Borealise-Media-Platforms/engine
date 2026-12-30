// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

/// <summary>How a layout meets the window: <see cref="UIDocument.DesignedFor"/>, <see cref="UIDocument.Fit"/> and <see cref="UIDocument.FingerSize"/>.</summary>
public readonly record struct UIDesign(Vector2 Size, UIFit Fit, float Finger);

/// <summary>
/// Links a layout to the scene that shows it: which object's value a label shows and what a button does. The names are in the layout,
/// the objects in the scene's <see cref="UIDocument"/>, so one layout can serve several scenes.
/// </summary>
public static class UIWiring
{
    /// <summary>
    /// Changes the scene as a part of what was done to the layout since <paramref name="from"/> (<see cref="UILayoutDocument.Steps"/> then): one
    /// step of undo in both, whichever goes back. False when the scene stayed as it was.
    /// </summary>
    public static bool StepOfBoth(EditorSession session, UILayoutDocument layout, int from, string label, Action apply)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(apply);
        var history = session.History;
        history.Commit();
        var before = history.Snapshot;
        apply();
        session.Edited(label);
        var link = new object();
        layout.Join(from, link);
        history.CommitWith(label, () => layout.UndoWith(link), () => layout.RedoWith(link), link);
        return history.Snapshot != before;
    }

    /// <summary>The screen a new layout is made for.</summary>
    public static Vector2 Design { get; } = new(1280f, 720f);

    /// <summary>The object of the scene that shows a layout.</summary>
    public static UIDocument? Find(Scene scene, Guid layout)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return scene.FindObjectsOfType<UIDocument>().FirstOrDefault(d => !d.Layout.IsNone && d.Layout.Guid == layout);
    }

    /// <summary>A list with one of its items before or after another.</summary>
    public static IReadOnlyList<T> Reordered<T>(IReadOnlyList<T> items, int moved, int target, bool after)
    {
        ArgumentNullException.ThrowIfNull(items);
        var order = items.ToList();
        var (item, other) = (order[moved], order[target]);
        order.RemoveAt(moved);
        order.Insert(order.IndexOf(other) + (after ? 1 : 0), item);
        return order;
    }

    /// <summary>How a layout is shown: as its object in the scene says, or as it would when it is put there.</summary>
    public static UIDesign DesignOf(UIDocument? screen) => screen is null ? new UIDesign(Design, UIFit.Whole, 0f) : new UIDesign(screen.DesignedFor, screen.Fit, screen.FingerSize);

    /// <summary>Puts a layout into the scene, on a new object with its name. It fits the window as the screens that are there do.</summary>
    public static UIDocument Place(Scene scene, Guid layout, string name)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var document = scene.CreateGameObject(name).AddComponent<UIDocument>();
        document.Layout = new AssetRef(layout);
        var like = DesignOf(scene.FindObjectsOfType<UIDocument>().FirstOrDefault(d => d != document && !d.Layout.IsNone));
        (document.DesignedFor, document.Fit, document.FingerSize) = (like.Size, like.Fit, like.Finger);
        document.SortOrder = scene.FindObjectsOfType<UIDocument>().Where(d => d != document).Select(d => d.SortOrder + 1).DefaultIfEmpty(0).Max();
        return document;
    }

    /// <summary>What a kind of element can take from an object: the words for it, and its property.</summary>
    public static IReadOnlyList<(string Label, string Property)> Slots(UIElement element)
    {
        List<(string, string)> slots = element switch
        {
            Label or Button => [("Text", "text")],
            ProgressBar or Slider => [("Value", "value"), ("Highest", "maximum")],
            Checkbox => [("On", "checked")],
            _ => [],
        };
        slots.Add(("Visible when", "visible"));
        return slots;
    }

    /// <summary>The values of an object, as links name them; those of the project's scripts and inventories come first.</summary>
    /// <param name="property">The element's property that takes it: only a text can show texts.</param>
    public static IReadOnlyList<string> Values(GameObject from, string property = "text")
    {
        ArgumentNullException.ThrowIfNull(from);
        return [.. Useful(from).SelectMany(c => Given(c).Concat(UILinks.ValuesOf(c.GetType(), property == "text")).Select(v => $"{c.GetType().Name}.{v}"))];
    }

    public static IReadOnlyList<string> Methods(GameObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return [.. Useful(target).SelectMany(c => UILinks.MethodsOf(c.GetType()).Select(m => $"{c.GetType().Name}.{m}"))];
    }

    /// <summary>The objects something can be taken from, those with scripts or an inventory first.</summary>
    public static IReadOnlyList<GameObject> Objects(Scene scene, Func<GameObject, IReadOnlyList<string>> offers)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(offers);
        return [.. scene.GameObjects.Where(o => offers(o).Count > 0).OrderBy(o => Useful(o).Any(IsOfTheGame) ? 0 : 1).ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public static UIValueLink? ValueOf(UIDocument document, string? name)
    {
        ArgumentNullException.ThrowIfNull(document);
        return string.IsNullOrEmpty(name) ? null : document.Values.FirstOrDefault(v => v.Name == name);
    }

    public static UIActionLink? ActionOf(UIDocument document, string? action)
    {
        ArgumentNullException.ThrowIfNull(document);
        return string.IsNullOrEmpty(action) ? null : document.Actions.FirstOrDefault(a => a.Action == action);
    }

    /// <summary>Links a data name to a value of an object, or lets it go (null).</summary>
    public static void SetValue(UIDocument document, string name, GameObject? from, string value)
    {
        ArgumentNullException.ThrowIfNull(document);
        var link = ValueOf(document, name);
        if (from is null)
        {
            document.Values.RemoveAll(v => v.Name == name);
            return;
        }

        if (link is null)
        {
            document.Values.Add(link = new UIValueLink { Name = name });
        }

        (link.From, link.Value) = (from, value);
    }

    /// <summary>The link of an action, made when there is none.</summary>
    public static UIActionLink NeedAction(UIDocument document, string action)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (ActionOf(document, action) is not { } link)
        {
            document.Actions.Add(link = new UIActionLink { Action = action });
        }

        return link;
    }

    /// <summary>
    /// An element that was copied has the action of the first one. Before one of them gets something else to do it takes a name of its
    /// own, with all the link said until now. True when it did.
    /// </summary>
    public static bool OwnAction(UIDocument? document, UIElement root, UIElement element)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(element);
        if (string.IsNullOrEmpty(element.Action) || !root.Descendants().Any(e => e != element && e.Action == element.Action))
        {
            return false;
        }

        var link = document is null ? null : ActionOf(document, element.Action);
        element.Action = FreeName(root, element.Action);
        if (link is not null)
        {
            document!.Actions.Add(new UIActionLink { Action = element.Action, Does = link.Does, Target = link.Target, Method = link.Method, Scene = link.Scene, Theme = link.Theme });
        }

        return true;
    }

    /// <summary>The same for what an element shows: true when its data name is its own now. The caller links it.</summary>
    public static bool OwnValue(UIElement root, UIElement element, string property)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(element);
        if (!element.HasDataBindings || !element.DataBindings.TryGetValue(property, out var name) || !root.Descendants().Any(e => e != element && e.HasDataBindings && e.DataBindings.Values.Contains(name)))
        {
            return false;
        }

        element.DataBindings[property] = FreeName(root, name);
        return true;
    }

    /// <summary>A name for a layout's entry that no other element has: "Player.Health" gives health, then health2.</summary>
    public static string FreeName(UIElement root, string from)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(from);
        var letters = string.Concat(UILinks.Split(from).Member.Where(char.IsLetterOrDigit));
        var name = letters.Length == 0 ? "value" : char.ToLowerInvariant(letters[0]) + letters[1..];
        var used = root.Descendants().Append(root).SelectMany(e => (e.HasDataBindings ? e.DataBindings.Values : []).Append(e.Action ?? "")).ToHashSet(StringComparer.Ordinal);
        var free = name;
        for (var i = 2; used.Contains(free); i++)
        {
            free = $"{name}{i}";
        }

        return free;
    }

    /// <summary>The names an inventory gives: what can be picked up in the scene, or is needed somewhere.</summary>
    private static IEnumerable<string> Given(Component component) => component is not Inventory2D
        ? []
        : component.GameObject.Scene.FindObjectsOfType<Pickup2D>().Select(p => p.Item).Concat(component.GameObject.Scene.FindObjectsOfType<Trigger2D>().Select(t => t.Needs)).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<Component> Useful(GameObject from) => from.Components.Where(c => c is not (Transform or MissingComponent) && !c.IsDestroyed).OrderBy(c => IsOfTheGame(c) ? 0 : 1);

    private static bool IsOfTheGame(Component component) => component is IGivesValues || component.GetType().Assembly.GetName().Name?.StartsWith("Borealise.Engine", StringComparison.Ordinal) != true;
}
