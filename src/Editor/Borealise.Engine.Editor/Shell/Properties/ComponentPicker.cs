// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// Add Component: a button that opens a list with a search field, which has the keyboard at once. Enter adds the marked
/// component (the first one found), the arrows move the mark, Escape closes. Its last line makes a new C# component.
/// </summary>
internal sealed class ComponentPicker : Button
{
    private readonly EditorApp _editor;
    private readonly Action<Type> _add;
    private readonly TextBox _search = new() { PlaceholderText = "Search, or name a new script", FontSize = 12, MinHeight = 26 };
    private readonly ListBox _list = new() { MaxHeight = 380, Background = Brushes.Transparent, Padding = new Thickness(0), Focusable = false };
    private readonly TextBlock _problem = new() { FontSize = 12, Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(4, 4, 4, 0) };
    private readonly Flyout _flyout;
    private Guid? _target;
    private IReadOnlyList<ComponentEntry> _entries = []; // only while open: a kept type would keep the scripts of before a reload in memory
    private (Guid Object, string Name)? _waiting;

    /// <param name="add">Adds a component of the type to the selected object.</param>
    public ComponentPicker(EditorApp editor, Action<Type> add)
    {
        (_editor, _add) = (editor, add);
        (Content, FontSize, Margin) = ("Add Component", 12, new Thickness(8));
        (HorizontalAlignment, HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Center);
        var panel = new StackPanel { Width = 320, Spacing = 6 };
        panel.Children.AddRange([_search, _problem, _list]);
        Flyout = _flyout = new Flyout { Content = panel, Placement = PlacementMode.Top, ShowMode = FlyoutShowMode.Standard };
        _flyout.Opened += (_, _) => Open();
        _flyout.Closed += (_, _) =>
        {
            _entries = [];
            _list.Items.Clear();
        };
        _search.TextChanged += (_, _) => Find();
        _search.AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _list.Tapped += (_, _) => Take();
    }

    /// <summary>Fluent's theme for buttons: a subclass would otherwise get none and show nothing.</summary>
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>The object it adds to.</summary>
    public void Offer(GameObject target) => _target = target.Id;

    /// <summary>Adds the script made here to the object it was made for, once it has compiled and there is such a type.</summary>
    public void AddWhenCompiled()
    {
        if (_waiting is not { } waiting || _editor.ShellContext is not { PlayMode.IsPlaying: false }
            || _editor.ShellComponentTypes.Select(t => t.Value).FirstOrDefault(t => t.Name == waiting.Name && ComponentCatalog.GroupOf(t) == ComponentCatalog.OwnGroup) is not { } type)
        {
            return;
        }

        _waiting = null;
        if (_editor.ShellScene?.FindById(waiting.Object) is { } target && target.Components.All(c => c.GetType() != type))
        {
            _editor.ShellEdit("Add Component", () => target.AddComponent(type));
        }
    }

    private void Open()
    {
        var project = _editor.ShellContext.Session.Project;
        var present = _target is { } id && _editor.ShellScene?.FindById(id) is { } target ? target.Components.Select(c => c.GetType()).ToHashSet() : [];
        _entries = ComponentCatalog.List(
            _editor.ShellComponentTypes.Select(t => t.Value).Where(t => !present.Contains(t)),
            () => ScriptFiles(project).Select(File.ReadAllText));
        _search.Text = "";
        Say(null);
        Find();
        _search.Focus();
    }

    private static IEnumerable<string> ScriptFiles(Runtime.GameProject project)
    {
        if (project.Scripts?.Project is not { Length: > 0 } relative || Path.GetDirectoryName(project.ResolveProjectFile(relative)) is not { } folder || !Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));
    }

    private void Find()
    {
        var text = _search.Text?.Trim() ?? "";
        var found = ComponentCatalog.Find(_entries, text);
        _list.Items.Clear();
        var group = "";
        foreach (var entry in found)
        {
            if (text.Length == 0 && entry.Group != group)
            {
                group = entry.Group;
                _list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = group, FontSize = 11, Foreground = ShellTheme.Muted }, IsEnabled = false, Padding = new Thickness(6, 8, 6, 2), MinHeight = 0 });
            }

            _list.Items.Add(Row(entry.Name, entry.About, entry));
        }

        var name = ComponentCatalog.ClassName(text);
        if (name is null || _entries.All(e => e.Type.Name != name))
        {
            _list.Items.Add(Row(name is null ? "New script..." : $"New script {name}", name is null ? "Type its name above first" : "Makes a C# component, opens it and adds it to this object", name));
        }

        Mark(0, 1);
    }

    private static ListBoxItem Row(string title, string about, object? tag)
    {
        var row = new StackPanel();
        row.Children.Add(new TextBlock { Text = title, FontSize = 12 });
        if (about.Length > 0)
        {
            row.Children.Add(new TextBlock { Text = about, FontSize = 11, Foreground = ShellTheme.Muted, TextTrimming = TextTrimming.CharacterEllipsis });
            ToolTip.SetTip(row, about);
        }

        return new ListBoxItem { Content = row, Tag = tag, Padding = new Thickness(10, 4), MinHeight = 0, Focusable = false };
    }

    /// <summary>Marks the first line that can be chosen from <paramref name="index"/> on, going <paramref name="step"/> at a time.</summary>
    private void Mark(int index, int step)
    {
        for (; index >= 0 && index < _list.Items.Count; index += step)
        {
            if (_list.Items[index] is ListBoxItem { IsEnabled: true } item)
            {
                _list.SelectedIndex = index;
                item.BringIntoView();
                return;
            }
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Avalonia.Input.Key.Down:
                Mark(_list.SelectedIndex + 1, 1);
                break;
            case Avalonia.Input.Key.Up:
                Mark(_list.SelectedIndex - 1, -1);
                break;
            case Avalonia.Input.Key.Enter:
                Take();
                break;
            case Avalonia.Input.Key.Escape:
                _flyout.Hide();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Take()
    {
        switch ((_list.SelectedItem as ListBoxItem)?.Tag)
        {
            case ComponentEntry entry:
                _flyout.Hide();
                _add(entry.Type);
                break;
            case string name:
                Create(name);
                break;
        }
    }

    private void Create(string name)
    {
        try
        {
            var file = ScriptTemplates.CreateComponent(_editor.ShellContext.Session.Project, name);
            _waiting = _target is { } target ? (target, name) : null;
            _flyout.Hide();
            _editor.ShellOpenScript?.Invoke(file);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Say(ex.Message);
        }
    }

    private void Say(string? problem) => (_problem.Text, _problem.IsVisible) = (problem, problem is not null);
}
