// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Runtime;
using Borealise.Engine.Terrain.Project;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A WorldTerrain's tools under its component in Properties, as the ImGui Inspector had them: undo and redo, the tool
/// palette, the active brush's settings, the selected element or cut point, world settings and history. Editing
/// follows the selection (<see cref="Panels.TerrainPanel.Update"/>). The panels are rebuilt when what they list
/// changes (tool, selection, presets); values follow on every refresh.
/// </summary>
internal sealed class TerrainComponentTool : ComponentTool
{
    private static readonly (TerrainTool Tool, string Icon, string Label)[] Palette =
    [
        (TerrainTool.Select, Icons.MousePointerClick, "Select and move nodes (Ctrl+drag moves an element, Shift+drag moves vertically)"),
        (TerrainTool.Road, Icons.Waypoints, "Road (drag; Ctrl curves, Shift snaps 45°)"),
        (TerrainTool.Intersection, Icons.Plus, "Intersection"),
        (TerrainTool.Tile, Icons.Grid3x3, "Terrain tile"),
        (TerrainTool.Polygon, Icons.Shapes, "Terrain polygon (click points, Enter finishes)"),
        (TerrainTool.River, Icons.Wind, "River"),
        (TerrainTool.CutSpline, Icons.Spline, "Terrain cut spline"),
        (TerrainTool.CutPoint, Icons.Crosshair, "Terrain cut point"),
        (TerrainTool.Fence, Icons.Hammer, "Fence"),
        (TerrainTool.Stairs, Icons.Pyramid, "Stairs"),
        (TerrainTool.Height, Icons.Mountain, "Height brush (Ctrl inverts)"),
        (TerrainTool.Texture, Icons.Paintbrush, "Texture brush"),
        (TerrainTool.Foliage, Icons.Sparkles, "Foliage brush (Ctrl erases)"),
        (TerrainTool.Props, Icons.Box, "Props brush (Ctrl erases)"),
    ];

    private readonly EditorApp _editor;
    private readonly WorldTerrain _terrain;
    private readonly TerrainRows _rows;
    private readonly ListBox _history = new() { MaxHeight = 200, FontSize = 12 };
    private readonly List<(ToggleButton Button, TerrainTool Tool)> _tools = [];
    private object? _built;
    private (int Count, int Index) _historyShown = (-1, -1);
    private bool _jumping;

    public TerrainComponentTool(EditorApp editor, WorldTerrain terrain)
    {
        (_editor, _terrain, _rows) = (editor, terrain, new TerrainRows(editor));
        _history.SelectionChanged += (_, _) =>
        {
            if (!_jumping && _history.SelectedIndex >= 0 && Editor.History is { } history)
            {
                history.JumpTo(_history.SelectedIndex);
            }
        };
    }

    private TerrainEditor Editor => _rows.Editor;

    public override void Refresh()
    {
        var context = _editor.ShellContext;
        var editing = !context.PlayMode.IsPlaying && Editor.IsEditing(_terrain);
        var project = editing ? Editor.Project : null;
        object key = (context.PlayMode.IsPlaying, _terrain.Project.IsNone, _terrain.LoadError, editing, Editor.Tool, Editor.SelectedElement, Editor.SelectedNode,
            project?.Foliage.Types.Count, project?.Meshes.Assets.Count, Editor.PropAsset, Editor.Clipboard.CanPastePropertiesOnto(Editor.SelectedElement!));
        if (!Equals(key, _built))
        {
            _built = key;
            Build();
        }

        foreach (var (button, tool) in _tools)
        {
            button.Show(Editor.Tool == tool);
        }

        _rows.Refresh();
        ShowHistory();
    }

    private void Build()
    {
        Children.Clear();
        _rows.Clear();
        _tools.Clear();
        _historyShown = (-1, -1);
        Children.Add(Heading("Terrain tools"));
        if (_editor.ShellContext.PlayMode.IsPlaying)
        {
            Children.Add(Note("Stop Play Mode to edit the terrain."));
            return;
        }

        if (_terrain.Project.IsNone)
        {
            Children.Add(Note("This WorldTerrain has no world asset yet."));
            Children.Add(Button("Create world asset", () => _editor.ShellContext.TerrainTools?.CreateWorld(_terrain)));
            return;
        }

        if (_terrain.LoadError is { } error)
        {
            Children.Add(new TextBlock { Text = error, Foreground = ShellTheme.Error, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 12 });
            return;
        }

        if (!Editor.IsEditing(_terrain) || Editor.Project is not { } project)
        {
            Children.Add(Note("Opening the world..."));
            return;
        }

        var palette = new WrapPanel();
        palette.Children.Add(ShellTheme.IconButton(Icons.Undo2, "Undo (Ctrl+Z)", () => _ = Editor.History!.CanUndo && Editor.Undo(), 28));
        palette.Children.Add(ShellTheme.IconButton(Icons.Redo2, "Redo (Ctrl+Y)", () => _ = Editor.History!.CanRedo && Editor.Redo(), 28));
        foreach (var (tool, icon, label) in Palette)
        {
            var button = ShellTheme.Toggle(icon, label, () => Editor.Tool = tool, 28);
            _tools.Add((button, tool));
            palette.Children.Add(button);
        }

        Children.AddRange([Note(Path.GetFileName(Editor.FilePath) ?? ""), palette, Note(Palette.First(t => t.Tool == Editor.Tool).Label)]);
        void Rebuild() => _built = null;
        if (new TerrainBrushPanels(_editor, _rows, Rebuild).For(Editor.Tool, project) is { } brush)
        {
            Children.Add(brush);
        }

        var element = new TerrainElementPanel(_rows, Rebuild);
        if (Editor.SelectedNode is { } node && project.World.CutPoints.GetProperties(node) is { } cutPoint)
        {
            Children.Add(element.Properties(cutPoint));
        }
        else if (Editor.SelectedElement is { } selected)
        {
            Children.Add(element.Element(selected));
        }

        Children.Add(new Expander { Header = "World settings", Content = Settings(project), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch });
        Children.Add(new Expander { Header = "History", Content = _history, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch });
    }

    private StackPanel Settings(TerrainProject project)
    {
        var settings = project.Settings;
        var panel = new StackPanel();
        panel.Children.Add(_rows.Add(PropertyEditors.Number("LOD preview", () => Editor.Target!.LodLevel, v =>
        {
            Editor.Target!.LodLevel = (int)Math.Clamp(v, 0, 3);
            project.World.Update();
            Editor.Target.MarkChanged();
        }, 1, integer: true)));
        for (var i = 0; i < 3; i++)
        {
            var index = i;
            panel.Children.Add(_rows.Number($"LOD {index}→{index + 1} distance", () => settings.LodDistances[index], v => settings.SetLodDistance(index, v), "LOD Distance", 1));
        }

        panel.Children.AddRange([
            _rows.Add(PropertyEditors.Text("Sky color", () => settings.SkyColor, v =>
            {
                settings.SkyColor = v;
                _rows.Commit("Sky Color");
            })),
            _rows.Switch("Enhanced visuals", () => settings.EnhancedVisuals, v => settings.EnhancedVisuals = v, "Enhanced Visuals"),
            _rows.Switch("Day/night cycle", () => settings.DayNightCycle, v => settings.DayNightCycle = v, "Day/Night Cycle"),
            _rows.Number("Hour", () => settings.Hour, v => settings.Hour = Math.Clamp(v, 0, 24), "Time of Day", 0.1),
            Note("These settings travel with the world; the scene's lights stay the scene's."),
        ]);
        return panel;
    }

    private void ShowHistory()
    {
        if (Editor.History is not { } history || (history.Labels.Count, history.Index) == _historyShown)
        {
            return;
        }

        _historyShown = (history.Labels.Count, history.Index);
        _jumping = true;
        _history.ItemsSource = history.Labels.Select((label, i) => $"{i + 1}. {label}").ToArray();
        _history.SelectedIndex = history.Index;
        _jumping = false;
    }
}
