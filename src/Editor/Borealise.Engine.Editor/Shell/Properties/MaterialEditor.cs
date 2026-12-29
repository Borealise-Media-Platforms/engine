// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Borealise.Engine.Editor.Panels;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.Graphics;
using Borealise.Engine.Graphics.Materials;
using Borealise.Engine.Serialization;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// A material asset's editor under its details in Properties, as the ImGui Inspector had it: the preview sphere
/// (rendered by the engine, <see cref="MaterialInspector"/>), undo and redo, the shader, render settings and the
/// shader's properties (<see cref="MaterialPropertyRows"/>). Edits show in the preview at once and are saved to the
/// file once they settle, so the scene follows without a write on every step of a drag.
/// </summary>
internal sealed class MaterialEditor : StackPanel
{
    private static readonly string[] Shaders = ["Standard", "Unlit", "Sprite (2D)", "Custom shader"];
    private static readonly string[] TriStates = ["Default", "On", "Off"];
    private readonly EditorApp _editor;
    private readonly MaterialInspector _inspector;
    private readonly Guid _guid;
    private readonly CapturedImage _preview = new() { Width = 192, Height = 192, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _effect = new() { Foreground = ShellTheme.Muted, FontSize = 11, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel _body = new();
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly List<Action> _refreshes = [];
    private object? _shown;

    public MaterialEditor(EditorApp editor, MaterialInspector inspector, Guid guid)
    {
        (_editor, _inspector, _guid, Spacing, Margin) = (editor, inspector, guid, 4, new Thickness(0, 6, 0, 0));
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            _inspector.Save();
        };
        var history = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        history.Children.AddRange([
            ShellTheme.IconButton(Icons.Undo2, "Undo", () => Act(d => d.Undo()), 26),
            ShellTheme.IconButton(Icons.Redo2, "Redo", () => Act(d => d.Redo()), 26),
            new TextBlock { Text = "Changes are saved as you edit.", FontSize = 11, Foreground = ShellTheme.Muted, VerticalAlignment = VerticalAlignment.Center },
        ]);
        Children.AddRange([_preview, history, _error, _body, _effect]);
        DetachedFromVisualTree += (_, _) =>
        {
            _inspector.ShellShown = false;
            if (_settle.IsEnabled)
            {
                _settle.Stop();
                _inspector.Save();
            }
        };
    }

    public void Refresh()
    {
        _inspector.ShellShown = true;
        if (_inspector.Document(_guid) is not { } document)
        {
            _error.Text = _inspector.Error ?? "";
            return;
        }

        var definition = document.Definition;
        object key = (document, definition.Builtin, definition.Shader, definition.VertexShader, definition.RenderQueue is null, _inspector.Built,
            string.Join(",", definition.Properties.Keys.Order(StringComparer.Ordinal)));
        if (!Equals(key, _shown))
        {
            _shown = key;
            Build(document);
        }

        _error.Text = _inspector.Error ?? "";
        _preview.IsVisible = MaterialInspector.HasPreview(definition);
        if (_inspector.TakeCapture() is { } capture)
        {
            _preview.Show(capture.Pixels, capture.Width, capture.Height);
        }

        _effect.Text = _inspector.Built is { } m
            ? $"In effect: queue {m.RenderQueue}{(m.IsTransparent ? " (transparent)" : "")}, cull {m.Cull}, depth test {(m.DepthTest ? "on" : "off")}, write {(m.DepthWrite ? "on" : "off")}"
            : "";
        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build(MaterialDocument document)
    {
        _body.Children.Clear();
        _refreshes.Clear();
        var definition = document.Definition;
        var custom = definition.Builtin is null;
        Row(PropertyEditors.Choice("Shader", Shaders, () => definition.Builtin switch
        {
            MaterialDefinition.BuiltinStandard => Shaders[0],
            MaterialDefinition.BuiltinUnlit => Shaders[1],
            MaterialDefinition.BuiltinSprite => Shaders[2],
            _ => Shaders[3],
        }, v => Edit(() =>
        {
            var index = Array.IndexOf(Shaders, v);
            if (index < 3)
            {
                document.SetShader(index switch { 0 => MaterialDefinition.BuiltinStandard, 1 => MaterialDefinition.BuiltinUnlit, _ => MaterialDefinition.BuiltinSprite }, null);
            }
        })));
        if (custom)
        {
            Row(PropertyEditors.Text("Fragment shader", () => Path(definition.Shader), v => Edit(() =>
            {
                if (_inspector.ShaderAt(v) is { } fragment)
                {
                    document.SetShader(null, fragment);
                }
            })));
            Row(PropertyEditors.Text("Vertex shader", () => Path(definition.VertexShader), v => Edit(() => definition.VertexShader = v.Trim().Length == 0 ? null : _inspector.ShaderAt(v))));
        }

        _body.Children.Add(Dialogs.SettingsRows.Section("Render settings"));
        Row(PropertyEditors.Choice("Blend", [.. MaterialDefinition.BlendModes], () => definition.Blend, v => Edit(() => definition.Blend = v)));
        Row(PropertyEditors.Choice("Cull", ["Default", .. MaterialDefinition.CullModes], () => definition.Cull ?? "Default", v => Edit(() => definition.Cull = v == "Default" ? null : v)));
        Row(PropertyEditors.Choice("Depth test", TriStates, () => Tri(definition.DepthTest), v => Edit(() => definition.DepthTest = Tri(v))));
        Row(PropertyEditors.Choice("Depth write", TriStates, () => Tri(definition.DepthWrite), v => Edit(() => definition.DepthWrite = Tri(v))));
        Row(PropertyEditors.Switch("Override render queue", () => definition.RenderQueue is not null, v => Edit(() => definition.RenderQueue = v ? _inspector.Built?.RenderQueue ?? Material.GeometryQueue : null)));
        if (definition.RenderQueue is not null)
        {
            Row(PropertyEditors.Number("Render queue", () => definition.RenderQueue ?? 0, v => Edit(() => definition.RenderQueue = (int)Math.Clamp(v, 0, 5000)), 1, integer: true));
        }

        _body.Children.Add(Dialogs.SettingsRows.Section("Properties"));
        _body.Children.AddRange(new MaterialPropertyRows(_editor, _inspector, document, Edit, _refreshes).Build());
    }

    private void Row(PropertyRow row)
    {
        _refreshes.Add(row.Refresh);
        row.Refresh();
        _body.Children.Add(row);
    }

    private void Edit(Action change)
    {
        change();
        _settle.Stop();
        _settle.Start();
    }

    private void Act(Action<MaterialDocument> change)
    {
        if (_inspector.Document(_guid) is { } document)
        {
            _settle.Stop();
            _inspector.Save();
            change(document);
        }
    }

    private string Path(Guid? guid) => guid is { } g && _inspector.PathOf(g) is { Length: > 0 } path ? path : "";

    private static string Tri(bool? value) => value is null ? "Default" : value.Value ? "On" : "Off";

    private static bool? Tri(string value) => value switch { "On" => true, "Off" => false, _ => null };
}
