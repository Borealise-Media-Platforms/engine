// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Shell.Properties;

namespace Borealise.Engine.Editor.Shell.Assets;

/// <summary>
/// A field that names an asset: its picture and its name, which open <see cref="AssetPicker"/>, and a button that shows the file in the
/// Project panel. A file dragged from there onto the field is taken; one of a wrong kind is refused, and the field says what it needs.
/// Delete empties it.
/// </summary>
internal sealed class AssetField : Border, IAssetTarget
{
    private readonly EditorApp _editor;
    private readonly AssetWish _wish;
    private readonly Func<AssetRef> _get;
    private readonly Action<AssetRef> _set;
    private readonly Func<string?>? _lost;
    private readonly Func<int, bool>? _differs;
    private readonly Picture _picture = new() { Width = 20, Height = 20 };
    private readonly TextBlock _name = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _pick;
    private readonly Button _reveal;
    private (AssetRef Value, string Text)? _shown;
    private bool _lit;

    /// <param name="lost">For a field that keeps a path: the path when no asset is there.</param>
    /// <param name="differs">Whether the selected objects have different assets here; what is chosen then goes to all of them.</param>
    public AssetField(EditorApp editor, AssetWish wish, Func<AssetRef> get, Action<AssetRef> set, Func<string?>? lost = null, Func<int, bool>? differs = null)
    {
        (_editor, _wish, _get, _set, _lost, _differs) = (editor, wish, get, set, lost, differs);
        (BorderThickness, BorderBrush, CornerRadius, Background) = (new Thickness(1), ShellTheme.Line, new CornerRadius(3), ShellTheme.ChromeDark);
        var inside = new DockPanel();
        DockPanel.SetDock(_picture, Dock.Left);
        _picture.Margin = new Thickness(0, 0, 6, 0);
        inside.Children.AddRange([_picture, _name]);
        _pick = new Button { Content = inside, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(3, 0), MinHeight = 22 };
        _pick.Click += (_, _) => AssetPicker.Open(_pick, _editor, _wish, _get(), Set);
        _pick.KeyDown += (_, e) =>
        {
            if (e.Key is Avalonia.Input.Key.Delete or Avalonia.Input.Key.Back && _wish.None is not null)
            {
                Set(AssetRef.None);
                e.Handled = true;
            }
        };
        _reveal = ShellTheme.IconButton(Icons.Crosshair, "Show in Project", () => _editor.ShellReveal?.Invoke(_get().Guid), 22);
        DockPanel.SetDock(_reveal, Dock.Right);
        var row = new DockPanel();
        row.Children.AddRange([_reveal, _pick]);
        Child = row;
        _picture.Attach(editor.ShellThumbnails, () => _shown = null);
    }

    /// <summary>A row of Properties with such a field.</summary>
    public static PropertyRow Row(EditorApp editor, string label, AssetWish wish, Func<AssetRef> get, Action<AssetRef> set, Func<string?>? lost = null, Func<int, bool>? differs = null)
    {
        var field = new AssetField(editor, wish, get, set, lost, differs);
        return new PropertyRow(label, field, field.Refresh);
    }

    /// <summary>Such a row for a member that keeps a path in Assets instead of an identity.</summary>
    public static PropertyRow PathRow(EditorApp editor, string label, AssetWish wish, Func<string?> get, Action<string?> set, Func<int, bool>? differs = null)
    {
        var field = OfPath(editor, wish, get, set, differs);
        return new PropertyRow(label, field, field.Refresh);
    }

    public static AssetField OfPath(EditorApp editor, AssetWish wish, Func<string?> get, Action<string?> set, Func<int, bool>? differs = null)
    {
        var assets = editor.ShellContext.Session.Assets;
        Guid? Find() => get() is { Length: > 0 } path && assets.TryGetGuid(path, out var guid) ? guid : null;
        return new AssetField(editor, wish, () => Find() is { } guid ? new AssetRef(guid) : AssetRef.None, v => set(v.IsNone ? null : assets.Get(v.Guid)?.Path), () => Find() is null && get() is { Length: > 0 } path ? path : null, differs);
    }

    private bool Various => _differs?.Invoke(0) == true;

    public void Refresh()
    {
        if (_lit)
        {
            return;
        }

        if (Various)
        {
            if (_shown != (AssetRef.None, PropertyEditors.Various))
            {
                _shown = (AssetRef.None, PropertyEditors.Various);
                (_name.Text, _name.Foreground, _reveal.IsEnabled) = (PropertyEditors.Various, ShellTheme.Text, false);
                _picture.Show(null, null);
                ToolTip.SetTip(_pick, $"The selected objects have different values here\n\nClick to choose {_wish.What} for all of them, or drag one here from Project.");
            }

            return;
        }

        var value = _get();
        var record = value.IsNone ? null : _editor.ShellContext.Session.Assets.Get(value.Guid);
        var lost = record is null ? value.IsNone ? _lost?.Invoke() : _editor.ShellDescribe(value) : null;
        var text = lost is not null ? value.IsNone ? $"Missing: {lost}" : lost
            : record is null ? _wish.None ?? "Choose..." : record.Name + (value.SubAsset is { } part ? " / " + PartName(part) : "");
        if (_shown == (value, text))
        {
            return;
        }

        _shown = (value, text);
        (_name.Text, _name.Foreground) = (text, lost is not null ? ShellTheme.Error : record is null ? ShellTheme.Muted : ShellTheme.Text);
        _picture.Show(record is null ? null : _editor.ShellThumbnails.For(record.Guid), record is null ? null : Panels.ProjectPanel.AssetIcon(record.Type));
        _reveal.IsEnabled = record is not null;
        ToolTip.SetTip(_pick, $"{(record is null ? text : record.Path)}\n\nClick to choose {_wish.What}, or drag one here from Project.{(_wish.None is null ? "" : " Delete empties it.")}");
    }

    public string? Refuses(ProjectEntry file) =>
        file.Guid is { } guid && _editor.ShellContext.Session.Assets.Get(guid) is { } record && _wish.Fits(record) && (!TakesMesh(record) || Meshes(record).Count > 0) ? null : $"Needs {_wish.What}";

    public void Take(ProjectEntry file)
    {
        if (file.Guid is { } guid && _editor.ShellContext.Session.Assets.Get(guid) is { } record)
        {
            Set(TakesMesh(record) ? new AssetRef(guid, Runtime.ModelCache.MeshSubAssetPrefix + Meshes(record)[0]) : new AssetRef(guid));
        }
    }

    public void Light(string? refusal)
    {
        (_lit, _shown) = (true, null);
        BorderBrush = refusal is null ? ShellTheme.Accent : ShellTheme.Error;
        if (refusal is not null)
        {
            (_name.Text, _name.Foreground) = (refusal, ShellTheme.Error);
        }
    }

    public void Unlight()
    {
        (_lit, BorderBrush) = (false, ShellTheme.Line);
        Refresh();
    }

    internal static string PartName(string part) => part.Replace(Runtime.ModelCache.MeshSubAssetPrefix, "", StringComparison.Ordinal);

    private bool TakesMesh(AssetRecord record) => _wish.Meshes && record.Type == Serialization.AssetTypes.Model;

    private IReadOnlyList<string> Meshes(AssetRecord record) => _editor.ShellMeshes(record);

    private void Set(AssetRef value)
    {
        if (Various || value != _get() || _lost?.Invoke() is not null)
        {
            _set(value);
        }

        _shown = null;
        Refresh();
    }

    /// <summary>The small picture, or the icon of the kind.</summary>
    private sealed class Picture : Control
    {
        private Avalonia.Media.Imaging.Bitmap? _picture;
        private FormattedText? _icon;

        /// <param name="ready">Another picture is there: it may be this one.</param>
        public void Attach(Thumbnails thumbnails, Action ready)
        {
            AttachedToVisualTree += (_, _) => thumbnails.Ready += ready;
            DetachedFromVisualTree += (_, _) => thumbnails.Ready -= ready;
        }

        public void Show(Avalonia.Media.Imaging.Bitmap? picture, string? icon)
        {
            _picture = picture;
            _icon = icon is null ? null : new FormattedText(icon, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(ShellTheme.IconFont), 14, ShellTheme.Muted);
            IsVisible = picture is not null || icon is not null;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if (_picture is { } picture)
            {
                TileGrid.Draw(context, picture, new Rect(Bounds.Size));
            }
            else if (_icon is { } icon)
            {
                context.DrawText(icon, new Point((Bounds.Width - icon.Width) / 2, (Bounds.Height - icon.Height) / 2));
            }
        }
    }
}
