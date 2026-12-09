// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A mixer's groups: a row each with its name, its parent and a remove button, and "+ Group". Master's settings are the
/// members above; the console (faders, effects, meters) is the Mixer tab.
/// </summary>
internal sealed class MixerGroupsTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly AudioMixer _mixer;
    private readonly StackPanel _groups = new() { Spacing = 2 };
    private string _shown = "";

    public MixerGroupsTool(EditorApp editor, AudioMixer mixer)
    {
        (_editor, _mixer) = (editor, mixer);
        Children.AddRange([
            Heading("Groups"), _groups,
            Button("+ Group", () => _editor.ShellEdit("Add Mixer Group", () => _mixer.Groups.Add(new AudioMixerGroup { Name = NewName(_mixer) }))),
            Note("AudioSource.Group picks the group; each group runs its effects and fader, then feeds its parent, up to Master. The Mixer tab shows the console."),
        ]);
    }

    /// <summary>"Group n" with the first n not taken.</summary>
    public static string NewName(AudioMixer mixer)
    {
        ArgumentNullException.ThrowIfNull(mixer);
        var index = 1;
        while (mixer.Find($"Group {index}") is not null)
        {
            index++;
        }

        return $"Group {index}";
    }

    public override void Refresh()
    {
        var shown = string.Join("|", _mixer.Groups.Select(g => g.Name + ">" + g.Parent));
        if (shown != _shown && !_groups.Children.OfType<Panel>().SelectMany(p => p.Children).Any(c => c.IsKeyboardFocusWithin))
        {
            _shown = shown;
            Build();
        }
    }

    private void Build()
    {
        _groups.Children.Clear();
        foreach (var group in _mixer.Groups.ToList())
        {
            var name = new TextBox { Text = group.Name, Width = 120, FontSize = 12, MinHeight = 0 };
            void Rename()
            {
                var value = name.Text?.Trim() ?? "";
                if (value.Length > 0 && value != group.Name && value != AudioMixer.MasterGroup && _mixer.Find(value) is null)
                {
                    _editor.ShellEdit("Rename Mixer Group", () => group.Name = value);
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
            var parents = _mixer.Groups.Where(g => g != group).Select(g => g.Name).Prepend(AudioMixer.MasterGroup).ToList();
            var parent = new ComboBox { ItemsSource = parents, SelectedItem = group.Parent.Length == 0 ? AudioMixer.MasterGroup : group.Parent, Width = 120, FontSize = 12 };
            parent.SelectionChanged += (_, _) =>
            {
                var value = parent.SelectedItem as string == AudioMixer.MasterGroup ? "" : parent.SelectedItem as string ?? "";
                if (value != group.Parent)
                {
                    _editor.ShellEdit("Edit Mixer", () => group.Parent = value);
                }
            };
            var remove = new Button { Content = new TextBlock { Text = Icons.X, FontFamily = ShellTheme.IconFont, FontSize = 11 }, Padding = new Thickness(4, 2) };
            remove.Click += (_, _) => _editor.ShellEdit("Remove Mixer Group", () => _mixer.Groups.Remove(group));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            row.Children.AddRange([name, parent, remove]);
            _groups.Children.Add(row);
        }
    }
}
