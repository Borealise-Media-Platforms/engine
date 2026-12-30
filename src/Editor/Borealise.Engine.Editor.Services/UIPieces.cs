// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Editor.Services;

/// <summary>Something ready to put into a layout: one widget, a few that belong together, or a whole screen.</summary>
/// <param name="Name">What the palette calls it.</param>
/// <param name="Tip">What it is for, in a sentence.</param>
/// <param name="IsScreen">It fills what it is put into.</param>
/// <param name="Make">Makes a new one, sized and named.</param>
public sealed record UIPiece(string Name, string Tip, bool IsScreen, Func<UIElement> Make);

/// <summary>
/// The UI Editor's palette. Everything here is made of ordinary widgets, so it can be taken apart afterwards. Buttons have an
/// <see cref="UIElement.Action"/> and changing texts and bars a data name already, for a script to use.
/// </summary>
public static class UIPieces
{
    private const string Window = "window", Shade = "shade", Plate = "plate"; // style classes: their colors are the theme's

    public static IReadOnlyList<UIPiece> All { get; } =
    [
        new("Text", "A line of text.", false, () => Text("Text", "Text", 24f)),
        new("Button", "Something to press. Its Action is the name a script listens to.", false, () => Button("Button", "Button", "press")),
        new("Image", "A picture from the project: choose it under Asset.", false, () => Sized(new Image { Name = "Image", AspectOfPicture = true, Aspect = 1f }, 128f, null)),
        new("Bar", "Health, loading, energy: shows a value between a minimum and a maximum.", false, () => Bar("Bar", "health", 260f)),
        new("Counter", "A caption and a number that a script changes: points, coins.", false, () => Counter("Counter", "Points", "points")),
        new("Window", "A panel with a title, for more things under it.", false, () => Box("Window", "Title")),
        new("List", "Things under each other that scroll when there are too many.", false, List),
        new("Grid", "Things side by side in as many columns as fit: levels, items.", false, Grid),
        new("Data list", "One row for each thing of a list in the game: an inventory, results. The first thing in it is how a row looks, the second is shown while there is nothing.", false, DataRows),
        new("Switch", "On or off, for settings.", false, () => new Toggle { Name = "Switch", Text = "Switch" }),
        new("Slider", "A value picked by dragging, for settings.", false, () => Sized(new Slider { Name = "Slider", Minimum = 0f, Maximum = 1f, Value = 0.5f }, 240f, null)),
        new("Text field", "The player types here: a name, a code.", false, () => Sized(new TextField { Name = "Input", Placeholder = "Type here" }, 260f, null)),
        new("Main menu", "The game's title with Play, Settings and Quit.", true, () => Screen("MainMenu", null, Text("Title", "My game", 56f), Button("Play", "Play", "play"), Button("Settings", "Settings", "settings"), Button("Quit", "Quit", "quit"))),
        new("Pause", "Darkens the game and offers to go on.", true, () => Screen("Pause", Shade, Text("Title", "Paused", 44f), Button("Resume", "Resume", "resume"), Button("Restart", "Restart", "restart"), Button("Menu", "Main menu", "menu"))),
        new("Game over", "The result and another try.", true, () => Screen("GameOver", Shade, Text("Title", "Game over", 52f), Counter("Result", "Points", "points"), Button("Restart", "Try again", "restart"), Button("Menu", "Main menu", "menu"))),
        new("Counter and bar", "Points in a corner and health at the top, over the game.", true, Hud),
    ];

    private static Label Text(string name, string text, float size)
    {
        var label = new Label { Name = name, Text = text, Alignment = TextAlign.Center };
        label.Style.FontSize = size;
        return label;
    }

    private static Button Button(string name, string text, string action) => Sized(new Button { Name = name, Text = text, Action = action, Wrap = true, MinHeight = 48f }, 240f, null);

    private static ProgressBar Bar(string name, string data, float width)
    {
        var bar = Sized(new ProgressBar { Name = name, Minimum = 0f, Maximum = 100f, Value = 70f }, width, 20f);
        bar.DataBindings["value"] = data;
        return bar;
    }

    private static Panel Counter(string name, string caption, string data)
    {
        var number = Text("Number", "0", 24f);
        number.DataBindings["text"] = data;
        return Filled(new Panel { Name = name, Layout = LayoutMode.Row, Gap = 10f, AlignItems = Align.Center, Justify = Justify.Center }, Plate, 10f, Text("Caption", caption, 18f), number);
    }

    private static Panel Box(string name, string title) =>
        Filled(Sized(new Panel { Name = name, Layout = LayoutMode.Column, Gap = 12f, AlignItems = Align.Stretch }, 360f, 260f), Window, 20f, Text("Title", title, 26f));

    private static ScrollView List()
    {
        var list = Sized(new ScrollView { Name = "List" }, 320f, 220f);
        (list.Content.Layout, list.Content.Gap) = (LayoutMode.Column, 6f);
        for (var i = 1; i <= 3; i++)
        {
            var item = Button($"Item{i}", $"Item {i}", $"item{i}");
            item.Width = UIUnit.Auto; // as wide as the list
            list.Content.AddChild(item);
        }

        return list;
    }

    private static Panel Grid()
    {
        var cells = Enumerable.Range(1, 6).Select(i => (UIElement)Filled(new Panel { Name = $"Cell{i}", Height = UIUnit.Pixels(80f), Layout = LayoutMode.Column, AlignItems = Align.Center, Justify = Justify.Center }, Plate, 8f, Text("Number", $"{i}", 20f))).ToArray();
        var grid = Sized(new Panel { Name = "Grid", Layout = LayoutMode.Grid, GridCell = 100f, Gap = 10f }, 360f, null);
        Array.ForEach(cells, cell => grid.AddChild(cell));
        return grid;
    }

    private static DataList DataRows()
    {
        var list = Sized(new DataList { Name = "DataList", Items = "items" }, 360f, 260f);
        (list.Content.Layout, list.Content.Gap) = (LayoutMode.Column, 6f);
        var (name, count, use) = (Text("Name", "Name", 18f), Text("Count", "1", 18f), Button("Use", "Use", "use"));
        (name.FlexGrow, name.FlexFrom, name.Alignment) = (1f, FlexFrom.Zero, TextAlign.Left);
        (name.DataBindings["text"], count.DataBindings["text"]) = ("name", "count");
        (use.Width, use.MinHeight) = (UIUnit.Pixels(80f), 36f);
        var row = Filled(new Panel { Name = "Row", Layout = LayoutMode.Row, Gap = 10f, AlignItems = Align.Center, Height = UIUnit.Pixels(56f) }, Plate, 8f, name, count, use);
        list.Content.AddChild(row);
        list.Content.AddChild(Text("Empty", "Nothing here yet", 18f));
        return list;
    }

    private static Panel Screen(string name, string? look, params UIElement[] things)
    {
        var screen = new Panel { Name = name, Layout = LayoutMode.Column, Gap = 16f, AlignItems = Align.Center, Justify = Justify.Center };
        screen.StyleClass = look;
        foreach (var thing in things)
        {
            screen.AddChild(thing);
        }

        return screen;
    }

    private static Panel Hud()
    {
        var (counter, bar) = (Counter("Points", "Points", "points"), Bar("Health", "health", 360f));
        (counter.Left, counter.Top) = (UIUnit.Pixels(UIPlacement.EdgeGap), UIUnit.Pixels(UIPlacement.EdgeGap));
        (bar.Anchor, bar.Pivot, bar.Top) = (new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), UIUnit.Pixels(UIPlacement.EdgeGap));
        var hud = new Panel { Name = "Hud", Layout = LayoutMode.Absolute, HitTestVisible = false }; // clicks go to the game
        hud.AddChild(counter);
        hud.AddChild(bar);
        return hud;
    }

    private static Panel Filled(Panel panel, string look, float padding, params UIElement[] things)
    {
        (panel.StyleClass, panel.Style.Padding) = (look, Thickness.All(padding));
        foreach (var thing in things)
        {
            panel.AddChild(thing);
        }

        return panel;
    }

    private static T Sized<T>(T element, float width, float? height)
        where T : UIElement
    {
        element.Width = UIUnit.Pixels(width);
        if (height is { } tall)
        {
            element.Height = UIUnit.Pixels(tall);
        }

        return element;
    }
}
