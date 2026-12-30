// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;
using Button = Avalonia.Controls.Button;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// What the selected element shows and does, chosen from lists: a value of an object, a scene to go to, a method to call. The layout keeps
/// the names, the open scene's <see cref="UIDocument"/> the objects behind them (<see cref="UIWiring"/>).
/// </summary>
internal sealed class UIWiringView(EditorApp editor, Action edited) : StackPanel
{
    private static readonly (string Text, UIDeed Deed)[] Deeds =
    [
        ("Nothing", UIDeed.Nothing), ("Go to a scene", UIDeed.LoadScene), ("Show", UIDeed.Show), ("Hide", UIDeed.Hide), ("Show or hide", UIDeed.ShowOrHide),
        ("Do something in an object", UIDeed.Call), ("Change the theme", UIDeed.ChangeTheme), ("Quit the game", UIDeed.Quit),
    ];

    private static readonly (string Text, UIFit? Fit)[] Fits = [("All of it", UIFit.Whole), ("By width", UIFit.Width), ("By height", UIFit.Height), ("Whole pixels", UIFit.WholePixels), ("Stays as large as it is", null)];

    private readonly List<PropertyRow> _rows = [];
    private object? _shown;
    private Guid _layout;

    /// <summary>Follows the layout, its selected element and the scene; the rows are made anew only when others are needed.</summary>
    public void Show(UILayoutDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var session = editor.ShellContext.Session;
        var element = document.Selection.Count > 1 ? null : document.Selected; // what one shows and does is its own
        var known = session.Assets.TryGetGuid(Path.GetRelativePath(session.Project.AssetsDirectory, document.FullPath).Replace('\\', '/'), out _layout);
        var screen = known ? Screen : null;
        var playing = editor.ShellContext.PlayMode.IsPlaying;
        object key = (element, screen is not null, playing, known, screen?.DesignedFor.X > 0f, screen is null || element is null ? UIDeed.Nothing : UIWiring.ActionOf(screen, element.Action)?.Does,
            element == document.Root ? string.Join('\n', Screens().Select(s => $"{s.GameObject.Name} {s.GameObject.Id}")) : "", element is null ? "" : string.Join(' ', UIWiring.Slots(element).Where(s => Link(element, s.Property) is not null).Select(s => s.Property)));
        if (!Equals(key, _shown))
        {
            _shown = key;
            Children.Clear();
            _rows.Clear();
            if (element is not null && known)
            {
                Build(document, element, screen, playing);
            }
        }

        _rows.ForEach(r => r.Refresh());
    }

    /// <summary>The screen the layout is made for: its object's, or what it would get when it is put into the scene.</summary>
    public UIDesign Design => UIWiring.DesignOf(Screen);

    /// <summary>Makes everything that is pressed large enough on touch screens; false when no object of the scene shows the layout.</summary>
    public bool FitFingers(UILayoutDocument document)
    {
        if (Screen is null || editor.ShellContext.PlayMode.IsPlaying)
        {
            return false;
        }

        OnScreen(document, document.Steps, s => s.FingerSize = UIChecks.Finger);
        return true;
    }

    private IEnumerable<string> InputNames()
    {
        try
        {
            return editor.ShellContext.Session.Project.LoadInput()?.Actions.Select(a => a.Name) ?? [];
        }
        catch (Serialization.SerializationException ex)
        {
            EditorLog.ActionFailed(editor.ShellContext.Logger, ex, "Read the input actions");
            return [];
        }
    }

    private UIDocument? Screen => UIWiring.Find(editor.ShellContext.Session.Scene, _layout);

    private void Build(UILayoutDocument document, UIElement element, UIDocument? screen, bool playing)
    {
        Margin = new Avalonia.Thickness(6, 4, 6, 0);
        if (playing)
        {
            Children.Add(Note("Stop the game to choose what this shows and does."));
            return;
        }

        if (screen is null)
        {
            Children.Add(Note("Put this layout into the open scene to choose what it shows and what its buttons do."));
            var place = new Button { Content = "Put it into the scene", FontSize = 12, Padding = new Avalonia.Thickness(8, 2), Margin = new Avalonia.Thickness(0, 4) };
            var name = Path.GetFileNameWithoutExtension(document.FullPath);
            place.Click += (_, _) => Edit("Add UI", () => UIWiring.Place(Scene, _layout, name));
            Children.Add(place);
            return;
        }

        if (element == document.Root)
        {
            Heading("Screen");
            Row(PropertyEditors.Choice("Fits", [.. Fits.Select(f => f.Text)], () => Screen is { DesignedFor.X: > 0f } s ? Fits.First(f => f.Fit == s.Fit).Text : Fits[^1].Text, v => OnScreen(document, document.Steps, s =>
            {
                var fit = Fits.First(f => f.Text == v).Fit;
                (s.DesignedFor, s.Fit) = (fit is null ? default : s.DesignedFor.X > 0f ? s.DesignedFor : UIWiring.Design, fit ?? UIFit.Whole);
            })).About(() => "How the layout grows and shrinks with the window. By width or height the other side may not fit: a list there scrolls. Whole pixels is for pixel art: one, two, three times as large."));
            if (screen.DesignedFor.X > 0f)
            {
                Row(PropertyEditors.Vector("Designed For", 2, () => Screen is { } s ? [s.DesignedFor.X, s.DesignedFor.Y] : [0d, 0d], v => OnScreen(document, document.Steps, s => s.DesignedFor = new Mathematics.Vector2((float)Math.Max(1d, v[0]), (float)Math.Max(1d, v[1]))), 1d)
                    .About(() => "The screen it is laid out on here: 1280 by 720, 320 by 180 for pixel art, 720 by 1280 for a phone held upright."));
            }

            Row(PropertyEditors.Number("Finger Size", () => Screen?.FingerSize ?? 0f, v => OnScreen(document, document.Steps, s => s.FingerSize = (float)Math.Clamp(v, 0d, 200d)), 1d)
                .About(() => "On touch screens whatever is pressed is at least this large, in the phone's points: 44 is about a fingertip. 0 leaves it as it is laid out."));
            Row(PropertyEditors.Switch("Starts Hidden", () => Screen?.StartsHidden == true, v => OnScreen(document, document.Steps, s => s.StartsHidden = v)));
            Row(PropertyEditors.Choice("Opens With", [.. Enum.GetNames<Key>().Select(k => k == nameof(Key.Unknown) ? "No key" : k)], () => Screen?.ToggleKey is { } k and not Key.Unknown ? k.ToString() : "No key",
                v => OnScreen(document, document.Steps, s => s.ToggleKey = Enum.TryParse<Key>(v, out var k) ? k : Key.Unknown)));
            Row(PropertyEditors.Switch("Pauses The Game", () => Screen?.PausesGame == true, v => OnScreen(document, document.Steps, s => s.PausesGame = v)));
            Row(PropertyEditors.Pick("Or Action", () => [("No action", ""), .. InputNames().Select(n => (n, (object?)n))], () => Screen?.ToggleAction is { Length: > 0 } action ? action : "No action",
                v => OnScreen(document, document.Steps, s => s.ToggleAction = v as string ?? ""))
                .About(() => "An action of the Input tool, such as Pause: the screen opens with everything it is bound to, a gamepad's Start as well."));
            Row(PropertyEditors.Switch("Gamepad", () => Screen is { } s && (s.TakesGamepad || s.PausesGame), v => OnScreen(document, document.Steps, s => s.TakesGamepad = v))
                .About(() => "Arrows, the D-pad and the stick go over the buttons, A presses and B goes back; the character does not get them. A screen that pauses the game always does it."));
            Row(PropertyEditors.Pick("First Selected", () => [("The first one", ""), .. UIFocusWays.Names(document.Root).Select(n => (n, (object?)n))],
                () => Screen?.FirstSelected is { Length: > 0 } first ? document.Root.Find(first) is null ? $"{first} (missing)" : first : "The first one", v => OnScreen(document, document.Steps, s => s.FirstSelected = v as string ?? ""))
                .About(() => "Where a gamepad starts when the screen opens."));
            Row(PropertyEditors.Switch("Back Hides It", () => Screen?.BackHides == true, v => OnScreen(document, document.Steps, s => s.BackHides = v))
                .About(() => "Escape, B and Android's back close it before anything under it: for settings over a menu."));
            Order();
            return;
        }

        Heading("Shows");
        foreach (var (label, property) in UIWiring.Slots(element))
        {
            Row(PropertyEditors.Pick(label, () => [("Nothing", null), .. UIWiring.Objects(Scene, o => UIWiring.Values(o, property)).Select(o => (o.Name, (object?)o))], () => Link(element, property)?.From is { IsDestroyed: false } from ? from.Name : "Nothing",
                v => SetFrom(document, element, property, v as GameObject), o => UIWiring.Values(o, property).Count > 0 ? o : null));
            if (Link(element, property) is null)
            {
                continue; // its value is asked for once there is an object
            }

            Row(PropertyEditors.Pick("", () => Link(element, property)?.From is { IsDestroyed: false } from ? [.. UIWiring.Values(from, property).Select(v => (v, (object?)v))] : [], () => Link(element, property)?.Value is { Length: > 0 } value ? value : "-",
                v => SetPath(document, element, property, (string)v!)));
        }

        if (element is not UI.Widgets.Button)
        {
            return;
        }

        Heading("When pressed");
        UIActionLink? Deed() => Screen is { } s ? UIWiring.ActionOf(s, element.Action) : null;
        void Do(Action<UIActionLink> change)
        {
            var from = document.Steps;
            if (string.IsNullOrEmpty(element.Action))
            {
                element.Action = UIWiring.FreeName(document.Root, element.Name.Length > 0 ? element.Name : "press");
                edited();
            }

            OnScreen(document, from, s =>
            {
                if (UIWiring.OwnAction(s, document.Root, element))
                {
                    edited();
                }

                change(UIWiring.NeedAction(s, element.Action));
            });
        }

        Row(PropertyEditors.Choice("Does", [.. Deeds.Select(d => d.Text)], () => Deeds.First(d => d.Deed == (Deed()?.Does ?? UIDeed.Nothing)).Text, v => Do(link =>
        {
            link.Does = Deeds.First(d => d.Text == v).Deed;
            if (link.Does == UIDeed.LoadScene && link.Scene.IsNone && editor.ShellContext.Session.ScenePath is { } path && editor.ShellContext.Session.Assets.TryGetGuid(path, out var open))
            {
                link.Scene = new AssetRef(open); // the open scene: start again
            }
        })));
        switch (Deed()?.Does)
        {
            case UIDeed.LoadScene:
                Row(Assets.AssetField.Row(editor, "Scene", Assets.AssetWish.Of(AssetTypes.Scene, none: null), () => Deed()?.Scene ?? AssetRef.None, v => Do(link => link.Scene = v)));
                break;
            case UIDeed.Show or UIDeed.Hide or UIDeed.ShowOrHide:
                Row(PropertyEditors.Pick("What", () => [.. Scene.GameObjects.OrderBy(o => o.GetComponent<UIDocument>() is null ? 1 : 0).ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase).Select(o => (o.Name, (object?)o))],
                    () => editor.ShellDescribe(Deed()?.Target), v => Do(link => link.Target = (GameObject)v!), o => o));
                break;
            case UIDeed.ChangeTheme:
                Row(PropertyEditors.Pick("To", () => [("The next one", ""), .. editor.ShellUIEditor.Themes.Names.Select(n => (n, (object?)n))], () => Deed()?.Theme is { Length: > 0 } name ? name : "The next one", v => Do(link => link.Theme = (string)v!)));
                break;
            case UIDeed.Call:
                Row(PropertyEditors.Pick("Object", () => [.. UIWiring.Objects(Scene, UIWiring.Methods).Select(o => (o.Name, (object?)o))], () => editor.ShellDescribe(Deed()?.Target), v => Do(link =>
                {
                    link.Target = (GameObject)v!;
                    var methods = UIWiring.Methods(link.Target);
                    link.Method = methods.Contains(link.Method) ? link.Method : methods.Count > 0 ? methods[0] : "";
                }), o => UIWiring.Methods(o).Count > 0 ? o : null));
                Row(PropertyEditors.Pick("What", () => Deed()?.Target is { IsDestroyed: false } target ? [.. UIWiring.Methods(target).Select(m => (m, (object?)m))] : [], () => Deed()?.Method is { Length: > 0 } method ? method : "-",
                    v => Do(link => link.Method = (string)v!)));
                break;
        }
    }

    private Scene Scene => editor.ShellContext.Session.Scene;

    private static string? NameOf(UIElement element, string property) => element.HasDataBindings ? element.DataBindings.TryGetValue(property, out var name) ? name : null : null;

    private UIValueLink? Link(UIElement element, string property) => Screen is { } screen ? UIWiring.ValueOf(screen, NameOf(element, property)) : null;

    /// <summary>The scene's screens, the one that is drawn over all others first.</summary>
    private List<UIDocument> Screens() => [.. Scene.FindObjectsOfType<UIDocument>().Reverse().OrderByDescending(d => d.SortOrder)]; // of equal ones the later is on top

    /// <summary>Which screen is over which: rows to drag.</summary>
    private void Order()
    {
        var screens = Screens();
        if (screens.Count < 2)
        {
            return;
        }

        Heading("Order of the screens");
        var rows = new ListBox { FontSize = 12, ItemsSource = screens.Select(s => s == Screen ? $"{s.GameObject.Name} (this one)" : s.GameObject.Name).ToList() };
        rows.Styles.Add(ShellTheme.CompactItems());
        Children.Add(new UITreeDrag(rows, (moved, target, where, now) =>
        {
            if (where == 0 || moved == target || moved < 0 || moved >= screens.Count || target < 0 || target >= screens.Count)
            {
                return false;
            }

            if (now)
            {
                Edit("Order the screens", () =>
                {
                    var order = UIWiring.Reordered(screens, moved, target, after: where > 0);
                    for (var i = 0; i < order.Count; i++)
                    {
                        order[i].SortOrder = order.Count - 1 - i;
                    }
                });
            }

            return true;
        }));
        Children.Add(Note("The first is drawn over the others. Drag to change it."));
    }

    private void SetFrom(UILayoutDocument document, UIElement element, string property, GameObject? from)
    {
        var steps = document.Steps;
        var name = NameOf(element, property);
        if (from is null)
        {
            if (name is not null)
            {
                element.DataBindings.Remove(property);
                edited();
                if (!document.Root.Descendants().Any(e => e.HasDataBindings && e.DataBindings.Values.Contains(name)))
                {
                    OnScreen(document, steps, s => UIWiring.SetValue(s, name, null, ""));
                }
            }

            return;
        }

        var values = UIWiring.Values(from, property);
        var before = Link(element, property)?.Value;
        var value = before is not null && values.Contains(before) ? before : values[0];
        if (name is null)
        {
            element.DataBindings[property] = name = UIWiring.FreeName(document.Root, value);
            edited();
        }
        else if (UIWiring.OwnValue(document.Root, element, property))
        {
            name = NameOf(element, property)!;
            edited();
        }

        OnScreen(document, steps, s => UIWiring.SetValue(s, name, from, value));
    }

    private void SetPath(UILayoutDocument document, UIElement element, string property, string value)
    {
        var steps = document.Steps;
        if (Link(element, property)?.From is { } from)
        {
            if (UIWiring.OwnValue(document.Root, element, property))
            {
                edited();
            }

            var name = NameOf(element, property)!;
            OnScreen(document, steps, s => UIWiring.SetValue(s, name, from, value));
        }
    }

    private void OnScreen(UILayoutDocument document, int from, Action<UIDocument> change) => editor.ShellEditWith(document, from, "Link UI", () =>
    {
        if (Screen is { } screen)
        {
            change(screen);
        }
    });

    private void Edit(string label, Action change) => editor.ShellEdit(label, change);

    private void Row(PropertyRow row)
    {
        _rows.Add(row);
        Children.Add(row);
    }

    private void Heading(string text) => Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 12, Margin = new Avalonia.Thickness(0, 6, 0, 2) });

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left };
}
