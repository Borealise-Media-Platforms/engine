// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia.Controls;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.World2D;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>A polygon collider's corners: dragged in the Scene view, or taken from the picture of the same object.</summary>
internal sealed class PolygonTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly PolygonCollider2D _polygon;
    private readonly Button _edit;
    private readonly Button _picture;
    private readonly TextBlock _note = Note("");
    private string? _problem;

    public PolygonTool(EditorApp editor, PolygonCollider2D polygon)
    {
        (_editor, _polygon) = (editor, polygon);
        _edit = Button("", () => _editor.ShellSceneView.EditsColliders = !_editor.ShellSceneView.EditsColliders);
        _picture = Button("From picture", TakePicture);
        var row = new WrapPanel();
        row.Children.AddRange([_edit, _picture]);
        Children.AddRange([row, _note]);
    }

    private SpriteRenderer? Sprite => _polygon.GameObject.GetComponent<SpriteRenderer>() is { Texture.IsNone: false } sprite ? sprite : null;

    public override void Refresh()
    {
        var edits = _editor.ShellSceneView.EditsColliders;
        (_edit.Content, _picture.IsVisible) = (edits ? "Done" : "Edit points", Sprite is not null);
        _note.Text = _problem ?? (!PolygonShapes2D.IsSimple(_polygon.Points) ? "Edges cross (red in the Scene view): the line around all points is solid."
            : edits ? "Drag a point. Click an edge to add one, Alt+click a point to remove it." : "");
        _note.IsVisible = _note.Text.Length > 0;
    }

    private void TakePicture()
    {
        _problem = null;
        if (Sprite is not { } sprite || !_editor.ShellContext.Session.Assets.TryGetPath(sprite.Texture.Guid, out var path))
        {
            _problem = "The picture is not in the project.";
            return;
        }

        try
        {
            var image = Graphics.Image.Decode(File.ReadAllBytes(Path.Combine(_editor.ShellContext.Session.Assets.AssetsDirectory, path)), path);
            Mathematics.Rect? part = sprite.SourceRect is { Width: >= 1f, Height: >= 1f } inside ? inside : null;
            if (_editor.ShellCut(sprite.Texture) is { Rect: var cut })
            {
                part = part is { } within ? new Mathematics.Rect(cut.X + within.X, cut.Y + within.Y, within.Width, within.Height) : cut;
            }

            var (width, height, pixels) = AssetPreview.Small(image, part);
            var outline = PictureOutline.Of(width, height, pixels);
            if (outline.Count == 0)
            {
                _problem = "Nothing can be seen in the picture.";
                return;
            }

            _editor.ShellEdit("Collider From Picture", () => PolygonPoints.Take(_polygon, sprite, outline));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            _problem = $"The picture cannot be read: {ex.Message}";
        }
    }
}
