// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Borealise.Engine.Assets;
using Borealise.Engine.Editor.Services;
using Borealise.Engine.World2D;

namespace Borealise.Engine.Editor.Shell.Properties.Tools;

/// <summary>
/// A sprite's texture as a sheet: a click on a cell shows only that part of it, and Ctrl+clicks collect frames which become a
/// sprite animation, on the object at once. A texture that was cut in the Sprite Cutter shows its cuts instead of cells.
/// </summary>
internal sealed class SpriteSheetTool : ComponentTool
{
    private readonly EditorApp _editor;
    private readonly SpriteRenderer _sprite;
    private readonly StackPanel _body = new() { Spacing = 4 };
    private readonly List<int> _frames = [];
    private (Guid Texture, DateTime Written, IReadOnlyList<SpriteCut> Cuts) _shown = (default, DateTime.MaxValue, []);
    private IReadOnlyList<SpriteCut> _cuts = [];
    private SheetView? _view;
    private Button? _animate;

    public SpriteSheetTool(EditorApp editor, SpriteRenderer sprite)
    {
        (_editor, _sprite) = (editor, sprite);
        Children.AddRange([Heading("Sprite sheet"), _body]);
    }

    public override void Refresh()
    {
        var assets = _editor.ShellContext.Session.Assets;
        var file = !_sprite.Texture.IsNone && assets.TryGetPath(_sprite.Texture.Guid, out var path) ? Path.Combine(assets.AssetsDirectory, path) : null;
        _cuts = assets.Get(_sprite.Texture.Guid) is { } record ? _editor.ShellCuts(record) : [];
        var shown = (_sprite.Texture.Guid, file is null ? default : File.GetLastWriteTimeUtc(file), _cuts);
        if (shown != _shown)
        {
            _shown = shown;
            Build(file);
        }

        _view?.Mark(_editor.ShellCut(_sprite.Texture)?.Rect ?? _sprite.SourceRect, _frames);
        if (_animate is not null)
        {
            (_animate.IsVisible, _animate.Content) = (_frames.Count > 0, $"Make an animation of {Words.Count(_frames.Count, "frame")}");
        }
    }

    private void Build(string? file)
    {
        _body.Children.Clear();
        _frames.Clear();
        (_view, _animate) = (null, null);
        IsVisible = file is not null;
        if (file is null)
        {
            return;
        }

        Bitmap image;
        try
        {
            using var stream = File.OpenRead(file);
            image = new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _body.Children.Add(Note($"The texture cannot be shown here: {ex.Message}"));
            return;
        }

        var size = image.PixelSize;
        var sheet = _sprite.SourceRect is { Width: >= 1f, Height: >= 1f } cut ? new SpriteSheet(size.Width, size.Height, (int)cut.Width, (int)cut.Height, (int)cut.X % (int)cut.Width == (int)cut.Y % (int)cut.Height ? (int)cut.X % (int)cut.Width : 0) : SpriteSheet.Guess(size.Width, size.Height);
        var view = _view = new SheetView(image) { Sheet = sheet, Cuts = [.. _cuts.Select(c => c.Rect)] };
        view.Clicked += (index, collect) =>
        {
            if (collect)
            {
                _frames.Add(index); // twice is fine: 0 1 2 1
            }
            else if (_cuts.Count > 0)
            {
                Show(_cuts[index]);
            }
            else
            {
                Show(view.Sheet.CellRect(index));
            }
        };
        void Resize(SpriteSheet cells)
        {
            view.Sheet = cells;
            _frames.Clear();
            view.InvalidateVisual();
        }

        var whole = Button("Whole texture", () => Show(default(Mathematics.Rect)));
        var clear = Button("Clear frames", _frames.Clear);
        _animate = Button("", MakeAnimation);
        var row = new WrapPanel();
        row.Children.AddRange([whole, clear, _animate]);
        if (_cuts.Count > 0)
        {
            _body.Children.AddRange([
                Note("Click a cut to show it. Ctrl+click cuts in order to make an animation."),
                view,
                row,
                Button("Edit the cuts", () => _editor.ShellContext.OpenSpriteCutsRequest = (file, _sprite.Texture.SubAsset)),
            ]);
            return;
        }

        _body.Children.AddRange([
            Dialogs.SettingsRows.Number("Cell width", sheet.CellWidth, 1, size.Width, v => Resize(view.Sheet with { CellWidth = (int)v })),
            Dialogs.SettingsRows.Number("Cell height", sheet.CellHeight, 1, size.Height, v => Resize(view.Sheet with { CellHeight = (int)v })),
            Dialogs.SettingsRows.Number("Margin", sheet.Margin, 0, size.Width, v => Resize(view.Sheet with { Margin = (int)v })),
            Dialogs.SettingsRows.Number("Spacing", sheet.Spacing, 0, size.Width, v => Resize(view.Sheet with { Spacing = (int)v })),
            Note("Click a cell to show only it. Ctrl+click cells in order to make an animation."),
            view,
            row,
        ]);
    }

    private void Show(SpriteCut cut) => _editor.ShellEdit("Show Cut", () =>
    {
        foreach (var sprite in _editor.ShellSame(_sprite).OfType<SpriteRenderer>().Where(s => s.Texture.Guid == _sprite.Texture.Guid).ToList())
        {
            sprite.ShowWholeOf(new AssetRef(sprite.Texture.Guid, cut.SubAsset));
        }
    });

    /// <summary>The sprite keeps its height and takes the cell's proportions.</summary>
    private void Show(Mathematics.Rect cell) => _editor.ShellEdit("Cut Sprite", () =>
    {
        var texture = _view!.Sheet;
        var (width, height) = cell.Width > 0f ? (cell.Width, cell.Height) : (texture.Width, texture.Height);
        foreach (var sprite in _editor.ShellSame(_sprite).OfType<SpriteRenderer>().Where(s => s.Texture == _sprite.Texture).ToList())
        {
            (sprite.Texture, sprite.SourceRect) = (new AssetRef(sprite.Texture.Guid), cell);
            sprite.Size = new Mathematics.Vector2(sprite.Size.Y * width / height, sprite.Size.Y);
        }
    });

    private void MakeAnimation()
    {
        var (sheet, frames) = (_view!.Sheet, _frames.ToArray());
        if (_cuts.Count > 0)
        {
            if (SpriteSheet.Of(sheet.Width, sheet.Height, [.. frames.Select(f => _cuts[f].Rect)]) is not var (grid, cells))
            {
                EditorLog.Warning(_editor.ShellContext.Logger, "An animation needs cuts of one size that stand in a grid.");
                return;
            }

            (sheet, frames) = (grid, cells);
        }

        _frames.Clear();
        _editor.Shell(() =>
        {
            var context = _editor.ShellContext;
            var clip = new Panels.ProjectActions(context).CreateAnimation("Animations", _sprite.GameObject.Name, sheet.ClipJson(_sprite.Texture.Guid, frames));
            if (clip is { } guid)
            {
                var animator = _sprite.GameObject.GetComponent<SpriteAnimator>() ?? _sprite.GameObject.AddComponent<SpriteAnimator>();
                animator.Clip = new AssetRef(guid);
                (_sprite.Texture, _sprite.SourceRect) = (new AssetRef(_sprite.Texture.Guid), sheet.CellRect(frames[0]));
                context.Changed("Make Animation");
            }
        });
    }

    /// <summary>The texture with its cells drawn over it.</summary>
    private sealed class SheetView : Control
    {
        private static readonly Pen Line = new(new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), 1);
        private static readonly Pen Cut = new(ShellTheme.Accent, 2);
        private static readonly IBrush Taken = new SolidColorBrush(Color.FromArgb(0x60, 0x20, 0x90, 0xFF));
        private static readonly IBrush Back = new SolidColorBrush(Color.FromRgb(0x30, 0x32, 0x36));
        private readonly Bitmap _image;
        private Mathematics.Rect _cut;
        private int[] _frames = [];

        public SheetView(Bitmap image)
        {
            _image = image;
            Cursor = new Cursor(StandardCursorType.Hand);
            RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        }

        public event Action<int, bool>? Clicked;

        public SpriteSheet Sheet { get; set; }

        /// <summary>The places to choose from instead of the sheet's cells; empty: the cells.</summary>
        public IReadOnlyList<Mathematics.Rect> Cuts { get; init; } = [];

        private double Scale => Bounds.Width / _image.PixelSize.Width;

        public void Mark(Mathematics.Rect cut, IReadOnlyList<int> frames)
        {
            if (cut != _cut || !frames.SequenceEqual(_frames))
            {
                (_cut, _frames) = (cut, [.. frames]);
                InvalidateVisual();
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var size = _image.PixelSize;
            var room = double.IsFinite(availableSize.Width) ? availableSize.Width : 300;
            var scale = Math.Min(Math.Min(room / size.Width, 420d / size.Height), 4d);
            return new Size(size.Width * scale, size.Height * scale);
        }

        protected override Size ArrangeOverride(Size finalSize) => DesiredSize; // not stretched: the cells keep their shape

        public override void Render(DrawingContext context)
        {
            var (scale, size) = (Scale, _image.PixelSize);
            var all = new Rect(0, 0, size.Width * scale, size.Height * scale);
            context.FillRectangle(Back, all);
            context.DrawImage(_image, new Rect(0, 0, size.Width, size.Height), all);
            if (Cuts.Count > 0 || (Sheet.CellWidth * scale >= 4 && Sheet.CellHeight * scale >= 4)) // else it would be all lines
            {
                for (var i = 0; i < (Cuts.Count > 0 ? Cuts.Count : Sheet.Columns * Sheet.Rows); i++)
                {
                    context.DrawRectangle(Line, Scaled(Place(i), scale));
                }
            }

            foreach (var (frame, order) in _frames.Select((f, i) => (f, i + 1)))
            {
                var cell = Scaled(Place(frame), scale);
                context.FillRectangle(Taken, cell, 0);
                context.DrawText(new FormattedText(order.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, Brushes.White), cell.TopLeft + new Point(2, 0));
            }

            if (_cut.Width > 0f)
            {
                context.DrawRectangle(Cut, Scaled(_cut, scale));
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var at = e.GetPosition(this) / Scale;
            if (IndexAt(new Mathematics.Vector2((float)at.X, (float)at.Y)) is { } cell)
            {
                Clicked?.Invoke(cell, e.KeyModifiers.HasFlag(KeyModifiers.Control));
            }

            e.Handled = true;
        }

        private Mathematics.Rect Place(int index) => Cuts.Count > 0 ? Cuts[index] : Sheet.CellRect(index);

        /// <summary>What is at a point of the texture; of cuts that lie over each other the smallest.</summary>
        private int? IndexAt(Mathematics.Vector2 at) => Cuts.Count == 0 ? Sheet.CellAt(at.X, at.Y)
            : Enumerable.Range(0, Cuts.Count).Where(i => Cuts[i].Contains(at)).OrderBy(i => Cuts[i].Width * Cuts[i].Height).Select(i => (int?)i).FirstOrDefault();

        private static Rect Scaled(Mathematics.Rect r, double scale) => new(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale);
    }
}
