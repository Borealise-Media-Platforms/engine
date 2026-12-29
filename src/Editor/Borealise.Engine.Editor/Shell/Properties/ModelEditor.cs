// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Borealise.Engine.Editor.Panels;

namespace Borealise.Engine.Editor.Shell.Properties;

/// <summary>
/// A model asset's editor under its details in Properties, as the ImGui Inspector had it: Add to scene, the preview
/// (rendered by the engine, <see cref="ModelInspector"/>; drag to orbit, wheel to zoom), import settings
/// (<see cref="ModelSettingsRows"/>), materials, textures, contents and relinking (<see cref="ModelSections"/>), and the
/// last operation's report. Rebuilt when the model reloads (a reimport) or a search finds references.
/// </summary>
internal sealed class ModelEditor : StackPanel
{
    private readonly EditorApp _editor;
    private readonly ModelInspector _inspector;
    private readonly Guid _guid;
    private readonly CapturedImage _preview = new() { Width = 220, Height = 220, HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeAll) };
    private readonly TextBlock _error = new() { Foreground = ShellTheme.Error, FontSize = 12, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel _body = new();
    private readonly List<Action> _refreshes = [];
    private object? _shown;

    public ModelEditor(EditorApp editor, ModelInspector inspector, Guid guid)
    {
        (_editor, _inspector, _guid, Spacing, Margin) = (editor, inspector, guid, 4, new Thickness(0, 6, 0, 0));
        _preview.Dragged += d => _inspector.Orbit(d.X, d.Y);
        _preview.Wheel += _inspector.Zoom;
        var add = new Button { Content = "Add to scene", FontSize = 12, Padding = new Thickness(8, 2), HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += (_, _) => _editor.ShellContext.InstantiateModel(_guid, null);
        Children.AddRange([add, _error, _preview, new TextBlock { Text = "Drag to orbit, wheel to zoom. Lit by a preview key light and fill.", FontSize = 11, Foreground = ShellTheme.Muted }, _body]);
        DetachedFromVisualTree += (_, _) => _inspector.ShellShown = false;
    }

    public void Refresh()
    {
        _inspector.ShellShown = true;
        _inspector.Open(_guid);
        object key = (_inspector.Workflow, _inspector.Model, _inspector.Missing, _inspector.Report.Count, _inspector.Settings.Lods.Count, _inspector.Settings == _inspector.Applied);
        if (!Equals(key, _shown))
        {
            _shown = key;
            Build();
        }

        _error.Text = _inspector.Error ?? "";
        _preview.IsVisible = _inspector.Model is not null;
        if (_inspector.TakeCapture() is { } capture)
        {
            _preview.Show(capture.Pixels, capture.Width, capture.Height);
        }

        foreach (var refresh in _refreshes)
        {
            refresh();
        }
    }

    private void Build()
    {
        _body.Children.Clear();
        _refreshes.Clear();
        if (_inspector.Workflow is not { } workflow)
        {
            return;
        }

        if (_inspector.Model is null)
        {
            _body.Children.Add(Note(_editor.ShellContext.Session.Assets.Get(_guid)?.Status == Borealise.Engine.Assets.AssetImportStatus.Importing
                ? "The model is importing in the background; it can be previewed and extracted when it is done."
                : "The model has not imported yet; fix the errors above, then it can be previewed and extracted."));
        }

        _body.Children.Add(Dialogs.SettingsRows.Section("Import settings"));
        _body.Children.Add(new ModelSettingsRows(_inspector, _refreshes, () => _shown = null).Build());
        if (_inspector.Model is { } model)
        {
            _body.Children.AddRange(new ModelSections(_editor, _inspector, workflow, model, _editor.ShellContext.Session.Assets, _refreshes).Build());
        }

        if (_inspector.Report.Count > 0)
        {
            _body.Children.Add(Dialogs.SettingsRows.Section("Last operation"));
            _body.Children.AddRange(_inspector.Report.Select(line => Note("• " + line)));
        }
    }

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = ShellTheme.Muted, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
}
