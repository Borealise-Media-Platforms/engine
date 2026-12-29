// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using Avalonia;
using Avalonia.Controls;
using Borealise.Engine.World2D;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// What a component offers beyond its members, under its rows in Properties (the ImGui Inspector's tools): the tile
/// palette, blend shapes, a browser surface's state, a mixer's groups. <see cref="Refresh"/> follows the editor's state
/// a few times a second; the tool rebuilds itself when what it lists changed.
/// </summary>
internal abstract class ComponentTool : StackPanel
{
    protected ComponentTool() => (Spacing, Margin) = (4, new Thickness(10, 4, 8, 8));

    /// <summary>The tools for <paramref name="component"/>: its built-in one, then the project's extension sections.</summary>
    public static IEnumerable<ComponentTool> For(EditorApp editor, Component component)
    {
        ArgumentNullException.ThrowIfNull(editor);
        if (BuiltIn(editor, component) is { } tool)
        {
            yield return tool;
        }

        if (editor.ShellExtensions.HasInspector(component))
        {
            yield return new ExtensionInspectorTool(editor.ShellExtensions, component);
        }
    }

    private static ComponentTool? BuiltIn(EditorApp editor, Component component) => component switch
    {
        SpriteRenderer sprite => new SpriteSheetTool(editor, sprite),
        SpriteAnimator or AnimatorStates => new AnimationTool(editor, component),
        Tilemap tilemap => new TilePaletteTool(editor, tilemap),
        PolygonCollider2D polygon => new PolygonTool(editor, polygon),
        MeshRenderer renderer => new BlendShapesTool(editor, renderer),
        Browser.BrowserSurface surface => new BrowserSurfaceTool(editor, surface),
        AudioMixer mixer => new MixerGroupsTool(editor, mixer),
        ParticleSystem particles => new ParticleSystemTool(editor, particles),
        WorldTerrain terrain => new TerrainComponentTool(editor, terrain),
        _ => null,
    };

    public abstract void Refresh();

    protected static TextBlock Note(string text) =>
        new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap };

    protected static TextBlock Heading(string text) =>
        new() { Text = text, FontSize = 12, FontWeight = Avalonia.Media.FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) };

    protected static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2) };
        button.Click += (_, _) => click();
        return button;
    }
}
