// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Borealise.Engine.Editor.Panels;
using Point = Avalonia.Point;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Borealise.Engine.Editor.Shell.UIEditor;

/// <summary>
/// The layout on other screens, small, under the preview: what does not fit on one is framed in red. A click edits the layout on that screen.
/// </summary>
internal sealed class UIDevices(Action<int> chosen) : StackPanel
{
    private const double PictureHeight = 128;
    private readonly Dictionary<int, (Control Whole, Picture Picture, TextBlock Name)> _shown = [];

    public void Show(IReadOnlyList<DeviceShot> shots)
    {
        ArgumentNullException.ThrowIfNull(shots);
        (Orientation, Spacing, Margin, HorizontalAlignment) = (Orientation.Horizontal, 10, new Thickness(8, 6), HorizontalAlignment.Center);
        foreach (var gone in _shown.Keys.Except(shots.Select(s => s.Resolution)).ToList())
        {
            Children.Remove(_shown[gone].Whole);
            _shown.Remove(gone);
        }

        foreach (var (shot, index) in shots.Select((s, i) => (s, i)))
        {
            if (!_shown.TryGetValue(shot.Resolution, out var one))
            {
                _shown[shot.Resolution] = one = Make(shot);
                Children.Insert(Math.Min(index, Children.Count), one.Whole);
            }

            one.Picture.Off = shot.Off;
            one.Picture.Show(shot.Pixels, shot.Width, shot.Height);
            one.Name.Text = UIEditorPanel.ResolutionNames[shot.Resolution] + (shot.Off.Count > 0 ? $": {shot.Off.Count} off screen" : "");
            one.Name.Foreground = shot.Off.Count > 0 ? ShellTheme.Error : ShellTheme.Muted;
        }
    }

    private (Control Whole, Picture Picture, TextBlock Name) Make(DeviceShot shot)
    {
        var picture = new Picture { Height = PictureHeight, Width = PictureHeight * shot.Width / shot.Height, HorizontalAlignment = HorizontalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand) };
        var name = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
        var whole = new StackPanel { Children = { picture, name } };
        ToolTip.SetTip(whole, "Click to edit the layout on this screen");
        picture.Clicked += _ => chosen(shot.Resolution);
        return (whole, picture, name);
    }

    private sealed class Picture : CapturedImage
    {
        private static readonly Pen Red = new(ShellTheme.Error, 2);

        public IReadOnlyList<Mathematics.Rect> Off { get; set; } = [];

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var (image, scale) = Fit();
            foreach (var off in Off)
            {
                var box = new Rect(image.X + (off.X * scale), image.Y + (off.Y * scale), off.Width * scale, off.Height * scale).Intersect(image);
                context.DrawRectangle(Red, box.Width > 0 && box.Height > 0 ? box.Deflate(1) : image.Deflate(1)); // wholly outside: the screen itself
            }
        }
    }
}
