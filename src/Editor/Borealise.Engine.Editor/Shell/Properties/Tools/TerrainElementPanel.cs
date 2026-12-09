// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Terrain.Elements;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// The selected road, tile or other world element: its generated properties, textures and UVs per group, delete,
/// copy and properties copy/paste, and element presets. A cut point shows only its properties.
/// </summary>
internal sealed class TerrainElementPanel(TerrainRows rows, Action rebuild)
{
    public StackPanel Properties(PropertyDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var panel = new StackPanel();
        panel.Children.Add(Dialogs.SettingsRows.Section(definition.Title));
        foreach (var section in definition.Sections)
        {
            var body = new StackPanel();
            body.Children.AddRange(section.Properties.Select(Property).OfType<Control>());
            panel.Children.Add(new Expander { Header = section.Label, Content = body, IsExpanded = true, HorizontalAlignment = HorizontalAlignment.Stretch });
        }

        return panel;
    }

    public StackPanel Element(WorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var editor = rows.Editor;
        var panel = Properties(element.GetProperties());
        panel.Children.Add(new Expander { Header = "Textures and UVs", Content = Textures(element), HorizontalAlignment = HorizontalAlignment.Stretch });
        var actions = new WrapPanel();
        actions.Children.AddRange([
            TerrainRows.Button("Delete", editor.DeleteSelection),
            TerrainRows.Button("Copy", editor.Copy),
            TerrainRows.Button("Copy properties", () =>
            {
                editor.Clipboard.CopyProperties(element);
                rebuild();
            }),
        ]);
        if (editor.Clipboard.CanPastePropertiesOnto(element))
        {
            actions.Children.Add(TerrainRows.Button("Paste properties", () =>
            {
                editor.Clipboard.PastePropertiesOnto(element);
                rows.Commit("Paste Properties");
            }));
        }

        panel.Children.Add(actions);
        panel.Children.Add(new Expander { Header = "Presets", Content = Presets(element), HorizontalAlignment = HorizontalAlignment.Stretch });
        return panel;
    }

    private Control? Property(PropertyItem property) => property switch
    {
        NumberProperty number => rows.Number(number.Label, number.Get, v => number.Set(Math.Clamp(v, number.Min ?? double.MinValue, number.Max is { } max && max > (number.Min ?? double.MinValue) ? max : double.MaxValue)), $"Edit {number.Label}", number.Min is { } a && number.Max is { } b && b > a ? (b - a) / 200 : 0.05),
        BooleanProperty boolean => rows.Switch(boolean.Label, boolean.Get, boolean.Set, $"Edit {boolean.Label}"),
        SelectProperty select => rows.Add(PropertyEditors.Choice(select.Label, [.. select.Options.Select(o => o.Label)], () => select.Options.FirstOrDefault(o => o.Value == select.Get())?.Label ?? "", v =>
        {
            select.Set(select.Options.First(o => o.Label == v).Value);
            rows.Commit($"Edit {select.Label}");
        })),
        Vector3Property vector => rows.Add(PropertyEditors.Vector(vector.Label, 3, () => vector.Get() is var v ? [v.X, v.Y, v.Z] : [], v =>
        {
            vector.Set(new Vector3((float)v[0], (float)v[1], (float)v[2]));
            rows.Later($"Edit {vector.Label}");
        }, 0.05)),
        ButtonProperty button => TerrainRows.Button(button.Label, () =>
        {
            button.OnClick();
            rows.Commit(button.Label);
        }),
        _ => null,
    };

    private StackPanel Textures(WorldElement element)
    {
        var panel = new StackPanel();
        var uvGroups = element.GetUVGroups();
        foreach (var group in element.GetGroupNames())
        {
            panel.Children.Add(rows.Texture(group, () => element.GetGroupTextureReferences().GetValueOrDefault(group) ?? "", v => element.SetGroupTextureReference(group, v), "Set Texture"));
            if (element.GetGroupTextureReferences().GetValueOrDefault(group) is { Length: > 0 })
            {
                panel.Children.Add(TerrainRows.Button($"Clear {group}", () =>
                {
                    element.ClearGroupTextureReference(group);
                    rows.Commit("Clear Texture");
                    rebuild();
                }));
            }

            panel.Children.Add(rows.Number("  Rotation", () => element.TextureRotations.GetValueOrDefault(group), v => element.SetTextureRotation(group, v), "Rotate Texture", 1));
            if (uvGroups.Contains(group))
            {
                panel.Children.Add(rows.Add(PropertyEditors.Vector("  Offset / scale", 4, () => element.GetUVTransform(group) is var uv ? [uv.OffsetX, uv.OffsetY, uv.ScaleX, uv.ScaleY] : [], v =>
                {
                    element.SetUVTransform(group, new UVTransform { OffsetX = v[0], OffsetY = v[1], ScaleX = v[2], ScaleY = v[3] });
                    rows.Later("Edit UVs");
                }, 0.01)));
            }
        }

        return panel;
    }

    private StackPanel Presets(WorldElement element)
    {
        var presets = rows.Editor.Presets;
        var panel = new StackPanel();
        var name = new TextBox { PlaceholderText = "Preset name", FontSize = 12, MinWidth = 160 };
        var save = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        save.Children.AddRange([name, TerrainRows.Button("Save preset", () =>
        {
            presets.SavePreset(name.Text ?? "", element);
            rebuild();
        })]);
        panel.Children.Add(save);
        foreach (var preset in presets.GetPresets().Where(p => p.ElementType == element.GetType().Name))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.AddRange([
                TerrainRows.Button("Apply", () =>
                {
                    if (presets.ApplyPreset(preset.Id, element))
                    {
                        rows.Commit("Apply Preset");
                    }
                }),
                TerrainRows.Button(presets.IsDefault(preset) ? "Default" : "Make default", () =>
                {
                    presets.SetDefault(preset.Id);
                    rebuild();
                }),
                TerrainRows.Button("Delete", () =>
                {
                    presets.DeletePreset(preset.Id);
                    rebuild();
                }),
                new TextBlock { Text = preset.Name, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) },
            ]);
            panel.Children.Add(row);
        }

        return panel;
    }
}
