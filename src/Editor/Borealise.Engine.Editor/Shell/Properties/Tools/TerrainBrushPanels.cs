// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia.Controls;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Serialization;
using Borealise.Engine.Terrain.Meshes;
using Borealise.Engine.Terrain.Meshing;
using Borealise.Engine.Terrain.Project;
using TerrainTile = Borealise.Engine.Terrain.Elements.Terrain;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>The settings of the height, texture and props brushes (foliage: <see cref="TerrainFoliagePanel"/>).</summary>
internal sealed class TerrainBrushPanels(EditorApp editor, TerrainRows rows, Action rebuild)
{
    private TerrainEditor Editor => rows.Editor;

    public Control? For(TerrainTool tool, TerrainProject project) => tool switch
    {
        TerrainTool.Height => Height(),
        TerrainTool.Texture => Texture(project),
        TerrainTool.Foliage => new TerrainFoliagePanel(rows, rebuild).Build(project),
        TerrainTool.Props => Props(project),
        _ => null,
    };

    private StackPanel Height()
    {
        var panel = new StackPanel();
        panel.Children.AddRange([
            rows.Add(PropertyEditors.Choice("Mode", Enum.GetNames<HeightBrushMode>(), () => Editor.HeightMode.ToString(), v => Editor.HeightMode = Enum.Parse<HeightBrushMode>(v))),
            rows.Setting("Radius", () => Editor.HeightRadius, v => Editor.HeightRadius = v, 0.5, 30, 0.1),
            rows.Setting("Strength", () => Editor.HeightStrength, v => Editor.HeightStrength = v, 0.01, 2, 0.01),
        ]);
        if (Editor.SelectedElement is TerrainTile tile)
        {
            panel.Children.Add(TerrainRows.Button("Clear painted height of the selected tile", () =>
            {
                if (tile.ClearPaintedHeight())
                {
                    tile.Update();
                    rows.Commit("Clear Painted Terrain Height");
                }
            }));
        }

        return panel;
    }

    private StackPanel Texture(TerrainProject project)
    {
        var panel = new StackPanel();
        var shapes = Enum.GetValues<TextureBrushShape>();
        panel.Children.AddRange([
            rows.Setting("Radius", () => Editor.TextureRadius, v => Editor.TextureRadius = v, 0.5, 30, 0.1),
            rows.Setting("Opacity", () => Editor.TextureOpacity, v => Editor.TextureOpacity = v, 0.01, 1, 0.01),
            rows.Setting("Hardness", () => Editor.TextureHardness, v => Editor.TextureHardness = v, 0, 1, 0.01),
            rows.Setting("Spacing", () => Editor.TextureSpacing, v => Editor.TextureSpacing = v, 0.05, 1, 0.01),
            rows.Setting("Rotation", () => Editor.TextureRotation, v => Editor.TextureRotation = v, 0, 360, 1),
            rows.Add(PropertyEditors.Choice("Shape", [.. shapes.Select(TerrainTexturePaint.ShapeName)], () => TerrainTexturePaint.ShapeName(Editor.TextureShape), v => Editor.TextureShape = shapes.First(s => TerrainTexturePaint.ShapeName(s) == v))),
            rows.Add(PropertyEditors.Choice("Painted layer", [.. Enumerable.Range(1, TerrainTexturePaint.LayerCount).Select(n => $"Layer {n}")], () => $"Layer {Editor.TextureLayer + 1}", v => Editor.TextureLayer = int.Parse(v[6..], System.Globalization.CultureInfo.InvariantCulture) - 1)),
            Dialogs.SettingsRows.Section("Layers (of every tile)"),
        ]);
        var tiles = project.World.Terrains.ToList();
        for (var layer = 0; layer < TerrainTexturePaint.LayerCount; layer++)
        {
            var index = layer;
            panel.Children.Add(rows.Texture($"Layer {index + 1}", () => tiles.FirstOrDefault()?.EffectiveLayerTexture(index) ?? "", v => tiles.ForEach(t => t.TextureLayers[index].TexturePath = v), "Set Paint Layer Texture"));
            panel.Children.Add(rows.Number("  Tiling", () => tiles.FirstOrDefault()?.TextureLayers[index].Tiling ?? 8, v => tiles.ForEach(t => t.SetTextureLayerTiling(index, v)), "Set Paint Layer Tiling", 0.1));
        }

        if (Editor.SelectedElement is TerrainTile tile)
        {
            panel.Children.Add(TerrainRows.Button("Clear texture paint of the selected tile", () =>
            {
                tile.ClearTexturePaint();
                tile.Update();
                rows.Commit("Clear Texture Paint");
            }));
        }

        return panel;
    }

    private StackPanel Props(TerrainProject project)
    {
        var panel = new StackPanel();
        var store = project.Meshes;
        panel.Children.AddRange([
            rows.Setting("Erase radius", () => Editor.PropRadius, v => Editor.PropRadius = v, 0.1, 25, 0.1),
            rows.Setting("Spacing", () => Editor.PropSpacing, v => Editor.PropSpacing = v, 0.1, 20, 0.1),
            rows.Add(PropertyEditors.Switch("Random rotation", () => Editor.PropRandomRotation, v => Editor.PropRandomRotation = v)),
            rows.Add(PropertyEditors.Choice("Painted prop", [.. store.Assets.Select((a, i) => $"{i + 1}. {a.DisplayName}").Prepend("None")], () => Editor.PropAsset >= 0 && Editor.PropAsset < store.Assets.Count ? $"{Editor.PropAsset + 1}. {store.Assets[Editor.PropAsset].DisplayName}" : "None", v =>
            {
                Editor.PropAsset = v == "None" ? -1 : int.Parse(v[..v.IndexOf('.', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture) - 1;
                rebuild();
            })),
        ]);
        if (Editor.PropAsset is var index && index >= 0 && index < store.Assets.Count)
        {
            var asset = store.Assets[index];
            panel.Children.AddRange([
                rows.Number("Base scale", () => store.Assets[index].BaseScale, v => store.UpdateAsset(index, baseScale: v), "Edit Prop Asset", 0.01),
                rows.Add(PropertyEditors.Vector("Pivot offset", 3, () => Offset(store.Assets[index].PositionOffset.ToVector3()), v =>
                {
                    store.UpdateAsset(index, positionOffset: new Vector3((float)v[0], (float)v[1], (float)v[2]));
                    rows.Later("Edit Prop Asset");
                }, 0.01)),
                TerrainRows.Button("Center on ground", () =>
                {
                    if (AssetRef.TryParse(asset.LibraryPath, out var reference) && editor.ShellContext.Resources.GetModelMesh(reference) is { } model)
                    {
                        store.UpdateAsset(index, positionOffset: MeshCalibration.ComputeGroundedCenterOffset(MeshCalibration.MeasureBounds(model.Mesh.Positions), asset.BaseScale));
                        rows.Commit("Edit Prop Asset");
                    }
                }),
                TerrainRows.Button("Remove", () =>
                {
                    store.RemoveAsset(index);
                    Editor.PropAsset = -1;
                    rows.Commit("Edit Prop Asset");
                    rebuild();
                }),
            ]);
        }

        var assets = editor.ShellContext.Session.Assets;
        panel.Children.Add(rows.Add(PropertyEditors.Pick(
            "Add a model",
            () => [.. assets.Assets.Where(a => a.Type == AssetTypes.Model).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)a))],
            () => "Choose...",
            value =>
            {
                var model = (Borealise.Engine.Assets.AssetRecord)value!;
                Editor.PropAsset = store.AddAsset(MeshAssetData.Create(Path.GetFileNameWithoutExtension(model.Path), new AssetRef(model.Guid).ToString()));
                rows.Commit("Add Prop Asset");
                rebuild();
            })));
        return panel;
    }

    private static double[] Offset(Vector3 v) => [v.X, v.Y, v.Z];
}
