// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-01.

using Avalonia;
using Avalonia.Controls;
using MNVTEngine.World2D;

namespace MNVTEngine.Editor.Shell.Properties.Tools;

/// <summary>
/// What a component offers beyond its members, under its rows in Properties (the ImGui Inspector's tools): the tile
/// palette, blend shapes, a browser surface's state, a mixer's groups. <see cref="Refresh"/> follows the editor's state
/// a few times a second; the tool rebuilds itself when what it lists changed.
/// </summary>
internal abstract class ComponentTool : StackPanel
{
    protected ComponentTool() => (Spacing, Margin) = (4, new Thickness(10, 4, 8, 8));

    /// <summary>The tool for <paramref name="component"/>, or null when it has none here.</summary>
    public static ComponentTool? For(EditorApp editor, Component component) => component switch
    {
        Tilemap tilemap => new TilePaletteTool(editor, tilemap),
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
