// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Editor.Shell.Properties;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Animator;

/// <summary>The controller's parameters: add one of each type; rename, set the default or delete each.</summary>
internal sealed class AnimatorParameters : StackPanel
{
    private readonly Action _edited;
    private readonly StackPanel _list = new();
    private readonly List<Action> _refreshes = [];
    private AnimatorControllerDocument? _document;
    private string? _shown;

    public AnimatorParameters(Action edited)
    {
        (_edited, Margin, Width) = (edited, new Thickness(6), 240);
        var add = new WrapPanel();
        foreach (var type in Enum.GetValues<AnimatorParameterType>())
        {
            var button = new Button { Content = $"+ {type}", FontSize = 11, Padding = new Thickness(6, 1), Margin = new Thickness(0, 0, 4, 4) };
            button.Click += (_, _) =>
            {
                _document?.AddParameter(type);
                Edit();
            };
            add.Children.Add(button);
        }

        Children.AddRange([new TextBlock { Text = "Parameters", FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) }, add, _list]);
    }

    public void Show(AnimatorControllerDocument document)
    {
        var key = string.Join("|", document.Parameters.Select(p => $"{p.Name}:{p.Type}"));
        if (!ReferenceEquals(document, _document) || key != _shown)
        {
            (_document, _shown) = (document, key);
            Build(document);
        }

        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build(AnimatorControllerDocument document)
    {
        _list.Children.Clear();
        _refreshes.Clear();
        foreach (var parameter in document.Parameters.ToList())
        {
            var name = new TextBox { Text = parameter.Name, FontSize = 12, MinHeight = 22, Padding = new Thickness(4, 1), Width = 100 };
            void Rename()
            {
                if (name.Text is { Length: > 0 } text && text != parameter.Name)
                {
                    document.RenameParameter(parameter, text);
                    Edit();
                }
            }

            name.LostFocus += (_, _) => Rename();
            name.KeyDown += (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Enter)
                {
                    Rename();
                }
            };
            var remove = new Button { Content = Icons.X, FontFamily = ShellTheme.IconFont, FontSize = 11, Padding = new Thickness(4, 1) };
            remove.Click += (_, _) =>
            {
                document.RemoveParameter(parameter);
                Edit();
            };
            var row = new DockPanel { Margin = new Thickness(0, 1) };
            DockPanel.SetDock(name, Dock.Left);
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.AddRange([name, remove, Default(parameter)]);
            _list.Children.Add(row);
        }
    }

    private Control Default(AnimatorGraphParameter parameter)
    {
        if (parameter.Type is AnimatorParameterType.Bool)
        {
            var check = new CheckBox { IsChecked = parameter.Default != 0f, Margin = new Thickness(6, 0), MinHeight = 0 };
            check.IsCheckedChanged += (_, _) =>
            {
                parameter.Default = check.IsChecked == true ? 1f : 0f;
                Edit();
            };
            return check;
        }

        if (parameter.Type is AnimatorParameterType.Float or AnimatorParameterType.Int)
        {
            var integer = parameter.Type == AnimatorParameterType.Int;
            var row = PropertyEditors.Number(integer ? "int" : "float", () => parameter.Default, v =>
            {
                parameter.Default = (float)v;
                Edit();
            }, integer ? 1 : 0.05, integer);
            _refreshes.Add(row.Refresh);
            row.Refresh();
            return row;
        }

        return new TextBlock { Text = parameter.Type.ToString().ToLowerInvariant(), Foreground = ShellTheme.Muted, FontSize = 11, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center };
    }

    private void Edit()
    {
        _edited();
        _shown = null; // names or the list changed: rebuild on the next show
    }
}
