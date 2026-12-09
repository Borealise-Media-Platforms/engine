// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Assets.Models;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// A model's materials (imported or remapped to a project material; Extract and Reset), its textures (Extract), what
/// it contains, and relinking references to meshes renamed in the source. Every change goes through the workflow,
/// which writes the model's meta and reimports it.
/// </summary>
internal sealed class ModelSections(ModelInspector inspector, ModelWorkflow workflow, ModelData model, Borealise.Engine.Assets.AssetDatabase assets, List<Action> refreshes)
{
    public IEnumerable<Control> Build() =>
    [
        Section($"Materials ({model.Materials.Count})", true, Materials()),
        Section($"Textures ({model.Textures.Count})", false, Textures()),
        Section($"Meshes ({model.Meshes.Count}), skins ({model.Skins.Count}), animations ({model.Animations.Count}), lights ({model.Lights.Count}), cameras ({model.Cameras.Count})", false, Contents()),
        Section($"Relink meshes ({model.MeshAliases.Count} alias(es))", false, Relink()),
    ];

    private IEnumerable<Control> Materials()
    {
        foreach (var material in model.Materials)
        {
            var row = PropertyEditors.Pick(
                material.Name,
                () => [("Imported (no remap)", null), .. assets.Assets.Where(a => a.Type == AssetTypes.Material).OrderBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Select(a => (a.Path, (object?)a.Guid))],
                () => material.Override is { } o ? assets.TryGetPath(o, out var path) ? path : $"missing ({o})" : "Imported",
                value => inspector.Act($"Remap {material.Name}", () => workflow.RemapMaterial(material.Name, value as Guid?)));
            ToolTip.SetTip(row, $"From {material.SourceModel}. Pick a project material to use instead.");
            refreshes.Add(row.Refresh);
            row.Refresh();
            yield return row;
        }

        var reset = Button("Reset remaps", () => inspector.Act("Reset material remaps", workflow.ResetMaterialRemaps));
        reset.IsEnabled = !model.Materials.TrueForAll(m => m.Override is null);
        yield return Buttons(Button("Extract Materials", () => inspector.Act("Extract materials", () => inspector.SetReport(workflow.ExtractMaterials(workflow.DefaultFolder("Materials"), workflow.DefaultFolder("Textures"))))), reset);
        yield return Note($"Extracted materials go to {workflow.DefaultFolder("Materials")}/; existing files are reused, never overwritten.");
    }

    private IEnumerable<Control> Textures()
    {
        foreach (var texture in model.Textures)
        {
            var missing = texture.ProjectAsset is null && texture.Embedded is null;
            var state = texture.ProjectAsset is { } guid ? assets.TryGetPath(guid, out var path) ? path : $"missing ({guid})"
                : texture.Embedded is not null ? "embedded in the model" : $"not found: {texture.SourcePath}";
            yield return new TextBlock { Text = $"{texture.Name}: {state}", FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = missing ? ShellTheme.Warning : ShellTheme.Text };
        }

        var extract = Button("Extract Textures", () => inspector.Act("Extract textures", () => inspector.SetReport(workflow.ExtractTextures(workflow.DefaultFolder("Textures")))));
        extract.IsEnabled = !model.Textures.TrueForAll(t => t.ProjectAsset is not null);
        yield return extract;
        yield return Note("Writes embedded textures, and textures found outside Assets/, into the project.");
    }

    private IEnumerable<Control> Contents() =>
    [
        .. model.Meshes.Select(mesh => Note($"mesh/{mesh.Name}: {mesh.VertexCount} vertices, {mesh.TriangleCount} triangles, {mesh.SubMeshCount} submesh(es){(mesh.Lods.Count == 0 ? "" : ", LODs " + string.Join(" / ", mesh.Lods.Select(l => l.Mesh.TriangleCount)) + " triangles")}{(mesh.Joints is null ? "" : ", skinned")}")),
        .. model.Skins.Select(skin => Note($"skin {skin.Name}: {skin.Joints.Count} joints")),
        .. model.Animations.Select(animation => Note($"animation {animation.Name}: {animation.Duration:0.##} s, {animation.Channels.Count} channels")),
        .. model.Lights.Select(light => Note($"light {light.Name}: {light.Type}, intensity {light.Intensity:0.###} on {model.Nodes[light.Node].Name}")),
        .. model.Cameras.Select(camera => Note($"camera {camera.Name}: {(camera.Orthographic ? $"orthographic, size {camera.OrthographicSize:0.##}" : $"perspective, {camera.FieldOfView:0.#} degrees")} on {model.Nodes[camera.Node].Name}")),
    ];

    private IEnumerable<Control> Relink()
    {
        yield return Note("A mesh renamed in the source file breaks the scene references to its old name; they draw nothing. Find them and point the old name at a current mesh.");
        var find = Button("Find missing references", inspector.FindMissing);
        ToolTip.SetTip(find, "Scans the saved scenes and prefabs of the project; save open scenes first.");
        yield return find;
        if (inspector.Missing is { Count: 0 })
        {
            yield return Note("Every saved reference to this model's meshes resolves.");
        }

        foreach (var reference in inspector.Missing ?? [])
        {
            var row = PropertyEditors.Pick(
                $"mesh/{reference.Mesh}",
                () => [.. model.Meshes.Select(m => ($"mesh/{m.Name}", (object?)m.Name))],
                () => "Point at...",
                value => inspector.Act($"Relink {reference.Mesh}", () =>
                {
                    inspector.SetReport(workflow.Relink(reference.Mesh, (string)value!));
                    inspector.FindMissing();
                }));
            ToolTip.SetTip(row, $"Used by {string.Join(", ", reference.UsedBy)}");
            refreshes.Add(row.Refresh);
            row.Refresh();
            yield return row;
        }

        foreach (var (alias, current) in model.MeshAliases)
        {
            yield return Buttons(Note($"mesh/{alias} -> mesh/{current}"), Button("Remove", () => inspector.Act($"Remove the mesh alias {alias}", () => inspector.SetReport(workflow.Relink(alias, null)))));
        }
    }

    private static Expander Section(string title, bool open, IEnumerable<Control> content)
    {
        var body = new StackPanel { Spacing = 2 };
        body.Children.AddRange(content);
        return new Expander { Header = title, Content = body, IsExpanded = open, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 0) };
    }

    private static StackPanel Buttons(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        row.Children.AddRange(controls);
        return row;
    }

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2) };
        button.Click += (_, _) => click();
        return button;
    }
}
