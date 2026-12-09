// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Assets.Models;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// A model's import settings with Apply and Revert: scale, what to generate and import, and levels of detail (each
/// keeps a share of the triangles below a screen height, both smaller than the level before).
/// </summary>
internal sealed class ModelSettingsRows(ModelInspector inspector, List<Action> refreshes, Action rebuild)
{
    private ModelImportSettings S
    {
        get => inspector.Settings;
        set => inspector.Settings = value;
    }

    public StackPanel Build()
    {
        var panel = new StackPanel();
        panel.Children.AddRange([
            Row(PropertyEditors.Number("Scale", () => S.Scale, v => S = S with { Scale = (float)Math.Clamp(v, 0.0001, 10000) }, 0.01)),
            Toggle("Generate missing normals", () => S.GenerateMissingNormals, v => S = S with { GenerateMissingNormals = v }),
            Toggle("Generate tangents", () => S.GenerateTangents, v => S = S with { GenerateTangents = v }),
            Toggle("Optimize meshes (FBX)", () => S.OptimizeMeshes, v => S = S with { OptimizeMeshes = v }),
            Toggle("Import materials", () => S.ImportMaterials, v => S = S with { ImportMaterials = v }),
            Toggle("Import skins", () => S.ImportSkins, v => S = S with { ImportSkins = v }),
            Toggle("Import animations", () => S.ImportAnimations, v => S = S with { ImportAnimations = v }),
            Toggle("Import lights", () => S.ImportLights, v => S = S with { ImportLights = v }),
            Toggle("Import cameras", () => S.ImportCameras, v => S = S with { ImportCameras = v }),
            Toggle("Levels of detail (static meshes)", () => S.Lods.Count > 0, v =>
            {
                S = S with { Lods = v ? ModelImportSettings.DefaultLods : [] };
                rebuild();
            }),
        ]);
        for (var i = 0; i < S.Lods.Count; i++)
        {
            var index = i;
            panel.Children.Add(Row(PropertyEditors.Vector($"LOD {index + 1}: triangles %, below screen %", 2, () => [S.Lods[index].Ratio * 100, S.Lods[index].ScreenSize * 100], v => SetLod(index, v[0] / 100, v[1] / 100), 0.5)));
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4) };
        if (S.Lods.Count > 0)
        {
            buttons.Children.Add(Button("+ Level", () => Lods(lods => lods.Add(new ModelLodSetting(lods[^1].Ratio / 2f, lods[^1].ScreenSize / 2f)), lods => lods[^1].Ratio > 0.02f && lods[^1].ScreenSize > 0.02f)));
            buttons.Children.Add(Button("- Level", () => Lods(lods => lods.RemoveAt(lods.Count - 1), lods => lods.Count > 1)));
        }

        var apply = Button("Apply", () =>
        {
            if (inspector.Workflow is { } workflow)
            {
                var settings = S;
                inspector.Act("Apply import settings", () => workflow.ApplySettings(settings));
            }
        });
        var revert = Button("Revert", () =>
        {
            S = inspector.Applied;
            rebuild();
        });
        refreshes.Add(() => apply.IsEnabled = revert.IsEnabled = S.ToJson().ToString() != inspector.Applied.ToJson().ToString());
        buttons.Children.AddRange([apply, revert]);
        panel.Children.Add(buttons);
        return panel;
    }

    /// <summary>A level keeps less than the one before it, at a smaller screen height.</summary>
    private void SetLod(int index, double ratio, double screen)
    {
        var lods = S.Lods.ToList();
        var (maxRatio, maxScreen) = index == 0 ? (0.99, 0.99) : (lods[index - 1].Ratio - 0.01, lods[index - 1].ScreenSize - 0.01);
        lods[index] = new ModelLodSetting((float)Math.Clamp(ratio, 0.01, Math.Max(0.01, maxRatio)), (float)Math.Clamp(screen, 0.01, Math.Max(0.01, maxScreen)));
        S = S with { Lods = lods };
    }

    private void Lods(Action<List<ModelLodSetting>> change, Func<List<ModelLodSetting>, bool> allowed)
    {
        var lods = S.Lods.ToList();
        if (allowed(lods))
        {
            change(lods);
            S = S with { Lods = lods };
            rebuild();
        }
    }

    private PropertyRow Row(PropertyRow row)
    {
        refreshes.Add(row.Refresh);
        row.Refresh();
        return row;
    }

    private PropertyRow Toggle(string label, Func<bool> get, Action<bool> set) => Row(PropertyEditors.Switch(label, get, set));

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2) };
        button.Click += (_, _) => click();
        return button;
    }
}
