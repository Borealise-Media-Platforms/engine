// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Terrain.Foliage;
using Borealise.Engine.Terrain.Project;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>The foliage brush: its settings, then the world's presets (checked ones are painted), each editable.</summary>
internal sealed class TerrainFoliagePanel(TerrainRows rows, Action rebuild)
{
    public StackPanel Build(TerrainProject project)
    {
        var editor = rows.Editor;
        var panel = new StackPanel();
        panel.Children.AddRange([
            rows.Setting("Radius", () => editor.FoliageRadius, v => editor.FoliageRadius = v, 0.1, 25, 0.1),
            rows.Add(PropertyEditors.Number("Density", () => editor.FoliageDensity, v => editor.FoliageDensity = (int)Math.Clamp(v, 1, 100), 1, integer: true)),
            rows.Setting("Min. spacing", () => editor.FoliageSpacing, v => editor.FoliageSpacing = v, 0, 5, 0.01),
            rows.Setting("Max. height difference", () => editor.FoliageMaxHeightDifference, v => editor.FoliageMaxHeightDifference = v, 0, 10, 0.05),
            Dialogs.SettingsRows.Section("Presets (checked ones are painted)"),
        ]);
        var store = project.Foliage;
        for (var i = 0; i < store.Types.Count; i++)
        {
            var index = i;
            var paint = new CheckBox { IsChecked = editor.FoliageTypes.Contains(index), MinHeight = 0, Padding = new Thickness(0) };
            paint.IsCheckedChanged += (_, _) => _ = paint.IsChecked == true ? editor.FoliageTypes.Add(index) : editor.FoliageTypes.Remove(index);
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            header.Children.AddRange([paint, new TextBlock { Text = $"{store.Types[index].DisplayName} ({store.GetInstances(index).Count})", FontSize = 12, VerticalAlignment = VerticalAlignment.Center }]);
            panel.Children.Add(new Expander { Header = header, Content = Type(store, index), HorizontalAlignment = HorizontalAlignment.Stretch });
        }

        panel.Children.Add(TerrainRows.Button("Add preset", () =>
        {
            editor.FoliageTypes.Add(store.AddType(FoliageTypeData.CreateDefault($"Foliage {store.Types.Count + 1}")));
            rows.Commit("Add Foliage Preset");
            rebuild();
        }));
        return panel;
    }

    private StackPanel Type(FoliageStore store, int index)
    {
        const string Edit = "Edit Foliage Preset";
        FoliageTypeData T() => store.Types[index];
        void Set(Action<FoliageTypeData> change) => store.UpdateType(index, change);
        var panel = new StackPanel();
        panel.Children.AddRange([
            rows.Add(PropertyEditors.Text("Name", () => T().DisplayName, v =>
            {
                if (v.Length > 0)
                {
                    Set(t => t.DisplayName = v);
                    rows.Commit(Edit);
                }
            })),
            rows.Texture("Texture", () => T().TexturePath, v => Set(t => t.TexturePath = v), Edit),
            rows.Number("Min size", () => T().MinSize, v => Set(t => t.MinSize = Math.Max(0.01, v)), Edit, 0.01),
            rows.Number("Max size", () => T().MaxSize, v => Set(t => t.MaxSize = Math.Max(0.01, v)), Edit, 0.01),
            rows.Number("Length factor", () => T().LengthFactor, v => Set(t => t.LengthFactor = Math.Max(0.01, v)), Edit, 0.01),
            Color("Color A", () => T().ColorA, c => Set(t => t.ColorA = c)),
            Color("Color B", () => T().ColorB, c => Set(t => t.ColorB = c)),
            rows.Number("Wind effectiveness", () => T().WindEffectiveness, v => Set(t => t.WindEffectiveness = v), Edit, 0.01),
            rows.Number("Wind height offset", () => T().WindHeightOffset, v => Set(t => t.WindHeightOffset = v), Edit, 0.01),
            rows.Number("Wind base offset", () => T().WindBaseOffset, v => Set(t => t.WindBaseOffset = v), Edit, 0.01),
            rows.Number("Max draw distance", () => T().MaxDrawDistance, v => Set(t => t.MaxDrawDistance = Math.Max(1, v)), Edit, 1),
            rows.Number("Alpha cutoff", () => T().AlphaCutoff, v => Set(t => t.AlphaCutoff = Math.Clamp(v, 0, 1)), Edit, 0.01),
            rows.Switch("Cast shadows", () => T().CastShadows, v => Set(t => t.CastShadows = v), Edit),
        ]);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.AddRange([
            TerrainRows.Button("Duplicate", () =>
            {
                store.DuplicateType(index);
                rows.Commit(Edit);
                rebuild();
            }),
            TerrainRows.Button("Remove", () =>
            {
                store.RemoveType(index);
                rows.Editor.FoliageTypes.Clear();
                rows.Commit(Edit);
                rebuild();
            }),
        ]);
        panel.Children.Add(buttons);
        return panel;
    }

    private PropertyRow Color(string label, Func<FoliageColor> get, Action<FoliageColor> set) =>
        rows.Add(PropertyEditors.Color(label, () => get() is var c ? new Color((float)c.R, (float)c.G, (float)c.B, 1f) : default, c =>
        {
            set(new FoliageColor { R = c.R, G = c.G, B = c.B, A = get().A });
            rows.Commit("Edit Foliage Preset");
        }));
}
