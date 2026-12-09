// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Particles;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A particle system's editor under its component in Properties, as the ImGui Inspector had it: preview controls
/// and statistics, presets, saving to and loading from a <c>.brlsparticle</c> asset, then one expander per module
/// (optional modules with a switch). Edits are recorded as they happen; a preset or a revert rebuilds the modules.
/// </summary>
internal sealed class ParticleSystemTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly ParticleSystem _system;
    private readonly TextBlock _stats = Note("");
    private readonly TextBlock _status = Note("");
    private readonly Button _play;
    private readonly StackPanel _assetButtons = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly StackPanel _modules = new();
    private ParticleFields? _fields;
    private ParticleSystemSettings? _built;
    private bool? _hadAsset;

    public ParticleSystemTool(EditorApp editor, ParticleSystem system)
    {
        (_editor, _system) = (editor, system);
        var preview = Context.ParticlePreview;
        _play = Button("Pause", () =>
        {
            if (preview.IsPaused)
            {
                preview.Play();
            }
            else
            {
                preview.Pause();
            }
        });
        var speed = new Slider { Minimum = 0, Maximum = 4, Value = preview.Speed, Width = 110, VerticalAlignment = VerticalAlignment.Center };
        speed.ValueChanged += (_, e) => preview.Speed = (float)e.NewValue;
        ToolTip.SetTip(speed, "Preview speed (0-4x)");
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        controls.Children.AddRange([_play, Button("Restart", preview.Restart), Button("Stop", preview.Stop), speed]);
        var presets = new ComboBox { ItemsSource = ParticlePresets.Names.ToArray(), PlaceholderText = "Preset...", FontSize = 12, MinWidth = 130 };
        presets.SelectionChanged += (_, _) =>
        {
            if (presets.SelectedItem is string name)
            {
                ApplyPreset(name);
                presets.SelectedIndex = -1;
            }
        };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        tools.Children.AddRange([presets, _assetButtons]);
        Children.AddRange([controls, _stats, tools, _status, _modules]);
    }

    private EditorContext Context => _editor.ShellContext;

    private bool Planar => Context.Session.Project.Profile == Modules.ProjectProfile.TwoD;

    public override void Refresh()
    {
        if (!ReferenceEquals(_built, _system.Settings))
        {
            BuildModules();
        }

        var hasAsset = !_system.Asset.IsNone && Context.Session.Assets.Get(_system.Asset.Guid) is not null;
        if (_hadAsset != hasAsset)
        {
            _hadAsset = hasAsset;
            BuildAssetButtons(hasAsset);
        }

        _play.IsVisible = !Context.PlayMode.IsPlaying;
        _play.Content = Context.ParticlePreview.IsPaused ? "Play" : "Pause";
        var simulation = _system.Simulation;
        _stats.Text = $"Particles {simulation.Particles.Count} / {_system.Main.MaxParticles}   emitted {simulation.TotalEmitted}   cycle {simulation.CycleTime:0.00} s   seed {simulation.Seed}   {simulation.Particles.MemoryBytes / 1024} KB\n"
            + $"Modules: {string.Join(", ", _system.Settings.EnabledModules().DefaultIfEmpty("none"))}";
        _fields?.Refresh();
    }

    private void Changed() => Context.Changed("Edit Particle System");

    private void BuildModules()
    {
        var settings = _built = _system.Settings;
        _fields = new ParticleFields(_editor, Changed, Planar);
        _modules.Children.Clear();
        Module("Main", settings.Main, null, null);
        Module("Emission", settings.Emission, () => settings.Emission.Enabled, v => settings.Emission.Enabled = v);
        Module("Shape", settings.Shape, () => settings.Shape.Enabled, v => settings.Shape.Enabled = v);
        Module("Velocity over Lifetime", settings.VelocityOverLifetime, () => settings.VelocityOverLifetime.Enabled, v => settings.VelocityOverLifetime.Enabled = v);
        Module("Force over Lifetime", settings.ForceOverLifetime, () => settings.ForceOverLifetime.Enabled, v => settings.ForceOverLifetime.Enabled = v);
        Module("Color over Lifetime", settings.ColorOverLifetime, () => settings.ColorOverLifetime.Enabled, v => settings.ColorOverLifetime.Enabled = v);
        Module("Size over Lifetime", settings.SizeOverLifetime, () => settings.SizeOverLifetime.Enabled, v => settings.SizeOverLifetime.Enabled = v);
        Module("Rotation over Lifetime", settings.RotationOverLifetime, () => settings.RotationOverLifetime.Enabled, v => settings.RotationOverLifetime.Enabled = v);
        Module("Texture Sheet Animation", settings.TextureSheetAnimation, () => settings.TextureSheetAnimation.Enabled, v => settings.TextureSheetAnimation.Enabled = v);
        Module("Noise", settings.Noise, () => settings.Noise.Enabled, v => settings.Noise.Enabled = v);
        Module("Collision", settings.Collision, () => settings.Collision.Enabled, v => settings.Collision.Enabled = v);
        Module("Sub Emitters", settings.SubEmitters, () => settings.SubEmitters.Enabled, v => settings.SubEmitters.Enabled = v);
        Module("Renderer", settings.Renderer, null, null);
    }

    /// <summary>A module's expander: its switch in the header (optional modules), its fields built when first opened.</summary>
    private void Module(string title, object module, Func<bool>? enabled, Action<bool>? setEnabled)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (enabled is not null)
        {
            var check = new CheckBox { IsChecked = enabled(), MinHeight = 0, Padding = new Thickness(0) };
            check.IsCheckedChanged += (_, _) =>
            {
                setEnabled!(check.IsChecked == true);
                Changed();
            };
            header.Children.Add(check);
        }

        header.Children.Add(new TextBlock { Text = title, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        var body = new StackPanel();
        var expander = new Expander { Header = header, Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, IsExpanded = title is "Main" or "Emission" or "Shape" };
        void Fill()
        {
            if (body.Children.Count == 0)
            {
                body.Children.AddRange(ParticleFields.Editable(module.GetType()).Select(p => _fields!.Field(module, p)));
            }
        }

        expander.Expanding += (_, _) => Fill();
        if (expander.IsExpanded)
        {
            Fill();
        }

        _modules.Children.Add(expander);
    }

    private void ApplyPreset(string name)
    {
        var preset = ParticlePresets.Create(name, Planar);
        preset.Renderer.Texture = _system.Settings.Renderer.Texture; // keep the chosen texture
        _system.Settings = preset;
        Context.ParticlePreview.Restart();
        Context.Changed($"Particle Preset {name}");
    }

    private void BuildAssetButtons(bool hasAsset)
    {
        _assetButtons.Children.Clear();
        var assets = Context.Session.Assets;
        if (!hasAsset)
        {
            _assetButtons.Children.Add(Button("Save as Asset", () =>
            {
                var path = $"Particles/{_system.GameObject.Name}{ParticleSystemAsset.Extension}";
                for (var i = 1; assets.TryGetGuid(path, out _); i++)
                {
                    path = $"Particles/{_system.GameObject.Name} {i}{ParticleSystemAsset.Extension}";
                }

                _system.Asset = new AssetRef(assets.WriteText(path, ParticleSystemAsset.Serialize(_system.Settings)));
                Context.Changed("Save Particle System");
            }));
            return;
        }

        _assetButtons.Children.Add(Button("Apply to Asset", () => assets.WriteText(assets.Get(_system.Asset.Guid)!.Path, ParticleSystemAsset.Serialize(_system.Settings))));
        _assetButtons.Children.Add(Button("Revert to Asset", () =>
        {
            var record = assets.Get(_system.Asset.Guid)!;
            try
            {
                _system.Settings = ParticleSystemAsset.Parse(System.Text.Encoding.UTF8.GetString(assets.ReadAllBytes(record.Guid)), record.Path);
                _status.Text = "";
                Context.Changed("Revert Particle System");
            }
            catch (SerializationException ex)
            {
                _status.Text = ex.Message;
            }
        }));
    }
}
