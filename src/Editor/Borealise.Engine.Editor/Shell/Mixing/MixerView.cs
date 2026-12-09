// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Audio;
using Borealise.Engine.Editor.Shell.Docking;

namespace Borealise.Engine.Editor.Shell.Mixing;

/// <summary>
/// The scene's AudioMixer as a mixing console, as the ImGui Mixer had it: a strip per group and one for Master. Meters
/// run in Play mode, every frame while the tab is shown; edits in edit mode are undoable scene changes. The strips are
/// rebuilt when the mixer's groups or effects change, and otherwise only show the current values.
/// </summary>
internal sealed class MixerView : ShellPanel
{
    private readonly EditorApp _editor;
    private readonly StackPanel _strips = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
    private readonly TextBlock _note = new() { FontSize = 12, Foreground = ShellTheme.Muted, Margin = new Thickness(8, 6), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private AudioMixer? _mixer;
    private string _layout = "";
    private double _last;

    public MixerView(EditorApp editor)
    {
        _editor = editor;
        Background = ShellTheme.Chrome;
        SetDock(_note, Avalonia.Controls.Dock.Top);
        Children.AddRange([_note, new ScrollViewer { Content = _strips, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto }]);
    }

    public override string Title => "Mixer";

    public override string Icon => Icons.AudioLines;

    public override void Show()
    {
        var scene = _editor.ShellContext.PlayMode.ActiveScene;
        var mixer = scene.FindObjectsOfType<AudioMixer>().FirstOrDefault(m => m.IsActiveAndEnabled);
        _note.Text = mixer is null ? "The scene has no AudioMixer. Add one (Add Component > AudioMixer) to get groups, effects and meters."
            : Device() is null ? "Meters run in Play mode." : "";
        _note.IsVisible = _note.Text.Length > 0;
        if (!ReferenceEquals(mixer, _mixer) || (mixer is not null && Layout(mixer) != _layout))
        {
            _mixer = mixer;
            Rebuild();
        }
    }

    public override void Frame()
    {
        var now = _clock.Elapsed.TotalSeconds;
        var device = Device();
        foreach (var strip in _strips.Children.OfType<MixerStrip>())
        {
            strip.Show(device, (float)(now - _last));
        }

        _last = now;
    }

    /// <summary>What the strips are built from: each group's name, parent and effect types, and Master's effects.</summary>
    public static string Layout(AudioMixer mixer)
    {
        ArgumentNullException.ThrowIfNull(mixer);
        return string.Join('|', [.. mixer.Groups.Select(g => $"{g.Name}>{g.Parent}:{string.Join(',', g.Effects.Select(e => e.Type))}"), string.Join(',', mixer.MasterEffects.Select(e => e.Type))]);
    }

    private IAudioDevice? Device() => AudioSystem.For(_editor.ShellContext.PlayMode.ActiveScene)?.Device;

    private void Rebuild()
    {
        _strips.Children.Clear();
        if (_mixer is not { } mixer)
        {
            _layout = "";
            return;
        }

        _layout = Layout(mixer);
        foreach (var group in mixer.Groups)
        {
            Add(new MixerChannel(group.Name, group.Parent.Length == 0 ? AudioMixer.MasterGroup : group.Parent, () => group.Volume, v => group.Volume = v, () => group.Muted, m => group.Muted = m, group.Effects));
        }

        Add(new MixerChannel(AudioMixer.MasterGroup, null, () => mixer.MasterVolume, v => mixer.MasterVolume = v, () => mixer.MasterMuted, m => mixer.MasterMuted = m, mixer.MasterEffects));
    }

    private void Add(MixerChannel channel) =>
        _strips.Children.Add(new MixerStrip(channel, Edited, () =>
        {
            Edited();
            Rebuild();
        }, Device));

    private void Edited()
    {
        if (!_editor.ShellContext.PlayMode.IsPlaying)
        {
            _editor.ShellContext.Changed("Edit Mixer"); // in Play mode the change lasts for the run only
        }
    }
}
