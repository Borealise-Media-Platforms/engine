// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia.Controls;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Serialization;
using Borealise.Engine.UI;
using Button = Avalonia.Controls.Button;
using EngineColor = Borealise.Engine.Mathematics.Color;
using TextBlock = Avalonia.Controls.TextBlock;
using Thickness = Avalonia.Thickness;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>The looks of all the game's screens: choose one, set every color, the corners and the font. The preview follows at once.</summary>
internal sealed class UIThemeView(EditorApp editor, Func<UIThemeEditing> themes, Action changed, Action<string> fail) : StackPanel
{
    private readonly List<PropertyRow> _rows = [];
    private string? _shown;

    private UIThemeEditing Themes => themes();

    public void Show()
    {
        var key = string.Join('\n', Themes.Names) + Themes.Index;
        if (key != _shown)
        {
            _shown = key;
            Children.Clear();
            _rows.Clear();
            Build();
        }

        _rows.ForEach(r => r.Refresh());
    }

    private void Build()
    {
        Margin = new Thickness(6, 4, 6, 6);
        Children.Add(new TextBlock { Text = "Theme", FontWeight = FontWeight.SemiBold, FontSize = 12, Margin = new Thickness(0, 6, 0, 2) });
        Children.Add(new TextBlock { Text = "Colors and corners of every screen of the game. What an element has in its own Style stays.", FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        if (Themes.Names.Count > 0)
        {
            Row(PropertyEditors.Choice("Shown", Themes.Names, () => Themes.Shown?.Name ?? "", v => Do(t => t.Index = t.Names.ToList().IndexOf(v))));
        }

        var add = new Button { Content = "New", FontSize = 12, Padding = new Thickness(8, 2) };
        add.Click += (_, _) =>
        {
            var menu = new ContextMenu();
            foreach (var ready in UIThemeColors.Ready)
            {
                var item = new MenuItem { Header = ready.Name };
                item.Click += (_, _) => Do(t => t.Add(ready));
                menu.Items.Add(item);
            }

            menu.Open(add);
        };
        var buttons = new WrapPanel { Margin = new Thickness(0, 4), Children = { add } };
        Children.Add(buttons);
        if (Themes.Shown is null)
        {
            return;
        }

        buttons.Children.AddRange([
            Text("Copy", "Another one like this", () => Do(t => t.Add(t.Shown!))),
            Text("Starts with it", "The game begins with this look, until the player chooses another", () => Do(t => t.MakeFirst()), Themes.Index > 0),
            Text("Undo", "Back to before the last change of the themes", () => Do(t => t.Undo())),
            Text("Delete", "Undo brings it back", () => Do(t => t.Remove())),
        ]);
        Row(PropertyEditors.Text("Name", () => Now.Name, v => Set(t => t with { Name = v.Trim() }, $"There is a theme called '{v.Trim()}' already, or the name is empty.")));
        Color("Text", t => t.Text, (t, c) => t with { Text = c }, "Texts and what is written on buttons");
        Color("Faint Text", t => t.Muted, (t, c) => t with { Muted = c }, "What cannot be pressed now, and scroll bars");
        Color("Accent", t => t.Accent, (t, c) => t with { Accent = c }, "The full part of bars, sliders, switches, and the frame of what is chosen");
        Color("Button", t => t.Button, (t, c) => t with { Button = c }, "Buttons and the empty part of bars. Under the pointer they get a little lighter or darker");
        Color("Window", t => t.Window, (t, c) => t with { Window = c }, "Windows, and paler what is behind counters");
        Color("Field", t => t.Field, (t, c) => t with { Field = c }, "Where the player types, and opened lists");
        Color("Border", t => t.Border, (t, c) => t with { Border = c }, "Lines around buttons and fields");
        Color("Shade", t => t.Shade, (t, c) => t with { Shade = c }, "Over the game, behind Pause and Game over");
        Number("Border Width", t => t.BorderWidth, (t, v) => t with { BorderWidth = v }, 0f, 20f, 0.05);
        Number("Rounding", t => t.Rounding, (t, v) => t with { Rounding = v }, 0f, 100f, 0.2);
        Number("Text Size", t => t.TextSize, (t, v) => t with { TextSize = v }, 4f, 200f, 0.2);
        Row(PropertyEditors.Pick("Font", () => [("The engine's", AssetRef.None), .. editor.ShellContext.Session.Assets.Assets.Where(a => a.Type == AssetTypes.Font).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)new AssetRef(a.Guid)))],
            () => Now.Font.IsNone ? "The engine's" : editor.ShellDescribe(Now.Font), v => Set(t => t with { Font = (AssetRef)v! })));
    }

    private UIThemeColors Now => Themes.Shown ?? UIThemeColors.Ready[0];

    private void Color(string label, Func<UIThemeColors, EngineColor> get, Func<UIThemeColors, EngineColor, UIThemeColors> set, string about) =>
        Row(PropertyEditors.Color(label, () => get(Now), c => Set(t => set(t, c))).About(() => about));

    private void Number(string label, Func<UIThemeColors, float> get, Func<UIThemeColors, float, UIThemeColors> set, float from, float to, double step) =>
        Row(PropertyEditors.Number(label, () => get(Now), v => Set(t => set(t, Math.Clamp((float)v, from, to))), step));

    private void Set(Func<UIThemeColors, UIThemeColors> change, string? otherwise = null)
    {
        if (!Themes.Change(change) && otherwise is not null)
        {
            fail(otherwise);
        }

        changed();
    }

    private void Do(Action<UIThemeEditing> action)
    {
        action(Themes);
        changed();
    }

    private void Row(PropertyRow row)
    {
        _rows.Add(row);
        Children.Add(row);
    }

    private static Button Text(string text, string tip, Action click, bool enabled = true)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(4, 0, 0, 0), IsEnabled = enabled };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }
}
