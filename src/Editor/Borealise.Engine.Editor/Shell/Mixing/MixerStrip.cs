// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Audio;
using Borealise.Engine.DebugUI.Panels;

namespace Borealise.Engine.Editor.Shell.Mixing;

/// <summary>A channel of the mixer: a group (with the group it feeds) or Master (out).</summary>
internal sealed record MixerChannel(string Name, string? Parent, Func<float> Volume, Action<float> SetVolume, Func<bool> Muted, Action<bool> SetMuted, List<AudioEffectSettings> Effects);

/// <summary>
/// One channel strip, as the ImGui mixer has it: the name on its colour, where it goes, the insert effects and "+ FX",
/// the mute button, the fader's dB and the peak hold (red after clipping, click to reset), then the fader (double-click
/// for 0 dB) beside the stereo meter.
/// </summary>
internal sealed class MixerStrip : DockPanel
{
    public const double StripWidth = 104;
    private readonly MixerChannel _channel;
    private readonly ToggleButton _mute = new() { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, FontSize = 12, Focusable = false };
    private readonly TextBlock _db = new() { FontSize = 11, FontFamily = ShellTheme.CodeFont, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _hold = new() { FontSize = 11, FontFamily = ShellTheme.CodeFont, Padding = new Thickness(4, 1), Focusable = false };
    private readonly Slider _fader = new() { Orientation = Orientation.Vertical, Minimum = LevelMeter.MinDb, Maximum = LevelMeter.MaxDb, Width = 30 };
    private readonly LevelMeter _meter = new() { Width = 44, Margin = new Thickness(4, 8, 0, 8) };
    private bool _showing;

    public MixerStrip(MixerChannel channel, Action edited, Action rebuilt, Func<IAudioDevice?> device)
    {
        _channel = channel;
        Width = StripWidth;
        Margin = new Thickness(0, 0, 6, 0);
        var top = new StackPanel { Spacing = 3 };
        top.Children.Add(new Border
        {
            Background = new SolidColorBrush(channel.Parent is null ? Color.FromRgb(217, 217, 224) : Hue(channel.Name)),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(4, 2),
            Child = new TextBlock { Text = channel.Name, Foreground = new SolidColorBrush(Color.FromRgb(20, 20, 26)), FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
        });
        top.Children.Add(new TextBlock { Text = channel.Parent is null ? "out" : "> " + channel.Parent, Foreground = ShellTheme.Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
        for (var i = 0; i < channel.Effects.Count; i++)
        {
            top.Children.Add(new EffectSlot(channel.Effects, i, StripWidth, edited, rebuilt));
        }

        var add = new Button { Content = "+ FX", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new Thickness(2), Focusable = false };
        var list = new StackPanel();
        foreach (var definition in AudioEffects.All)
        {
            var item = new Button { Content = definition.DisplayName, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, FontSize = 12 };
            item.Click += (_, _) =>
            {
                channel.Effects.Add(definition.CreateSettings());
                rebuilt();
            };
            list.Children.Add(item);
        }

        add.Flyout = new Flyout { Content = list };
        _mute.Click += (_, _) =>
        {
            channel.SetMuted(!channel.Muted());
            edited();
        };
        ToolTip.SetTip(_mute, "Click to mute or hear this channel");
        _hold.Click += (_, _) => device()?.ResetMeter(channel.Name);
        var readouts = new DockPanel();
        SetDock(_db, Avalonia.Controls.Dock.Left);
        _hold.HorizontalAlignment = HorizontalAlignment.Right;
        readouts.Children.AddRange([_db, _hold]);
        top.Children.AddRange([add, _mute, readouts]);
        SetDock(top, Avalonia.Controls.Dock.Top);
        _fader.ValueChanged += (_, e) =>
        {
            if (!_showing)
            {
                channel.SetVolume(e.NewValue <= LevelMeter.MinDb + 0.01 ? 0f : MathF.Pow(10f, (float)e.NewValue / 20f));
                edited();
            }
        };
        _fader.DoubleTapped += (_, _) =>
        {
            channel.SetVolume(1f); // 0 dB
            edited();
        };
        ToolTip.SetTip(_fader, "Fader: drag for dB, double-click for 0 dB");
        var bottom = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        SetDock(_fader, Avalonia.Controls.Dock.Left);
        bottom.Children.AddRange([_fader, _meter]);
        Children.AddRange([top, bottom]);
    }

    /// <summary>The colour of a group's header: a hue from its name, like a DAW's track colours.</summary>
    public static Color Hue(string name) => new HsvColor(1, (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(name) % 360, 0.45, 0.95).ToRgb();

    /// <summary>Shows the current volume, mute and meter (<paramref name="seconds"/> since the last time, for the fall).</summary>
    public void Show(IAudioDevice? device, float seconds)
    {
        var db = AudioMixerView.ToDb(_channel.Volume());
        _showing = true;
        _fader.Value = Math.Clamp(float.IsNegativeInfinity(db) ? LevelMeter.MinDb : db, LevelMeter.MinDb, LevelMeter.MaxDb);
        _showing = false;
        _db.Text = AudioMixerView.FormatDb(db);
        var muted = _channel.Muted();
        _mute.Content = muted ? "Muted" : "On";
        _mute.IsChecked = !muted;
        var meter = device is not null && device.TryGetMeter(_channel.Name, out var reading) ? reading : (AudioMeter?)null;
        _hold.Content = meter is { } m ? AudioMixerView.FormatDb(AudioMixerView.ToDb(m.HoldPeak)) : "-inf";
        _hold.Background = meter?.Clipped == true ? ShellTheme.Error : null;
        _meter.Update(meter, seconds);
    }
}
