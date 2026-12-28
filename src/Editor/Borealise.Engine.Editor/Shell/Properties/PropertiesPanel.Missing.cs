// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Scenes;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>What Properties show for a component whose script is gone: why, and the ways out. Its values stay in the scene all the while.</summary>
internal sealed partial class PropertiesPanel
{
    private const int MostAlternatives = 12;

    private readonly List<(MissingComponent Component, StackPanel Card)> _missing = [];
    private (ScriptState State, object Messages) _missingFor;

    private StackPanel MissingCard(MissingComponent missing)
    {
        var card = new StackPanel { Spacing = 6, Margin = new Thickness(10, 6) };
        _missing.Add((missing, card));
        Explain(missing, card);
        return card;
    }

    /// <summary>The reason changes when the scripts compile or stop to.</summary>
    private void RefreshMissing()
    {
        var now = (_editor.ShellScripts.State, (object)_editor.ShellScripts.Diagnostics);
        if (_missing.Count > 0 && now != _missingFor)
        {
            foreach (var (component, card) in _missing)
            {
                Explain(component, card);
            }
        }

        _missingFor = now;
    }

    private void Explain(MissingComponent missing, StackPanel card)
    {
        var (scripts, project) = (_editor.ShellScripts, _editor.ShellContext.Session.Project);
        var reason = MissingScripts.Explain(missing.TypeId, scripts.State, scripts.Diagnostics, ScriptSources.Classes(project));
        var name = MissingScripts.NameOf(missing.TypeId);
        card.Children.Clear();
        card.Children.Add(new TextBlock { Text = reason.Text, FontSize = 12, Foreground = ShellTheme.Warning, TextWrapping = TextWrapping.Wrap });
        card.Children.Add(new TextBlock { Text = $"Its {missing.Data.Count} values are kept in the scene.", FontSize = 12, Foreground = ShellTheme.Muted, TextWrapping = TextWrapping.Wrap });
        var buttons = new WrapPanel();
        var playing = _editor.ShellContext.PlayMode.IsPlaying;
        if (reason.File is { } file)
        {
            Add($"Open {Path.GetFileName(file)}", "Shows it in the Script Editor", (_, _) => _editor.EditScript(file, Math.Max(1, reason.Line)));
        }

        if (scripts.State != ScriptState.Compiling)
        {
            Add("Use another script", "Puts another script here and everywhere else in the scene where this one is missing. The values with the same names are kept.", (sender, _) => ShellMenu.Open((Control)sender!, [.. _editor.ShellInsteadOf(missing).Take(MostAlternatives).Select(t => new MenuEntry(InspectableMember.Nicify(t.Name), Action: () => _editor.ShellUseInstead(missing.TypeId, t)))], run => run()), !playing);
        }

        if (reason.CanCreate && project.Scripts?.Project is not null)
        {
            Add("Create it", $"Makes a script {name} with a field for each kept value. The component comes back when it has compiled.", (_, _) =>
            {
                try
                {
                    _editor.EditScript(ScriptTemplates.CreateComponent(project, name, missing.TypeId, MissingScripts.Fields(missing.Data)), 1);
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
                {
                    card.Children.Add(new TextBlock { Text = ex.Message, FontSize = 12, Foreground = ShellTheme.Error, TextWrapping = TextWrapping.Wrap });
                }
            });
        }

        Add("Remove", "Takes it off this object, with its values", (_, _) => _editor.ShellEdit("Remove Component", missing.Destroy));
        card.Children.Add(buttons);

        void Add(string text, string tip, EventHandler<Avalonia.Interactivity.RoutedEventArgs> run, bool enabled = true)
        {
            var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 4, 4), IsEnabled = enabled };
            ToolTip.SetTip(button, tip);
            button.Click += run;
            buttons.Children.Add(button);
        }
    }
}
