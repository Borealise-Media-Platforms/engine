// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Services;

public enum GameScreenKind
{
    /// <summary>The game fills the view.</summary>
    Free,

    /// <summary>As large as fits, in this proportion.</summary>
    Ratio,

    /// <summary>Drawn with exactly these pixels, and then made to fit.</summary>
    Pixels,

    /// <summary>The size a game's window has on a phone or a tablet, in its density-independent points; drawn as sharp as the view allows.</summary>
    Device,
}

/// <summary>A screen the Game view can show the game on.</summary>
public sealed record GameScreen(string Name, GameScreenKind Kind, int Width = 0, int Height = 0)
{
    public const int Least = 16, Most = 7680;

    /// <summary>What the camera, the round corners and the strip for gestures take from its edges.</summary>
    public ScreenInsets Insets { get; init; }

    public static GameScreen Free { get; } = new("Free size", GameScreenKind.Free);

    /// <summary>The ones offered; the phones and the tablet have the sizes the UI Editor shows layouts on.</summary>
    public static IReadOnlyList<GameScreen> All { get; } =
    [
        Free,
        new("16:9", GameScreenKind.Ratio, 16, 9),
        new("16:10", GameScreenKind.Ratio, 16, 10),
        new("21:9", GameScreenKind.Ratio, 21, 9),
        new("4:3", GameScreenKind.Ratio, 4, 3),
        new("9:16", GameScreenKind.Ratio, 9, 16),
        new("1280 x 720", GameScreenKind.Pixels, 1280, 720),
        new("1920 x 1080", GameScreenKind.Pixels, 1920, 1080),
        new("2560 x 1440", GameScreenKind.Pixels, 2560, 1440),
        new("Phone upright", GameScreenKind.Device, 412, 915),
        new("Phone on its side", GameScreenKind.Device, 915, 412),
        new("Phone with a camera in it, upright", GameScreenKind.Device, 411, 914) { Insets = new ScreenInsets(10, 40, 10, 24) },
        new("Phone with a camera in it, on its side", GameScreenKind.Device, 914, 411) { Insets = new ScreenInsets(40, 10, 10, 24) },
        new("Small phone upright", GameScreenKind.Device, 360, 640),
        new("Small phone on its side", GameScreenKind.Device, 640, 360),
        new("Tablet", GameScreenKind.Device, 1024, 768),
        new("Tablet upright", GameScreenKind.Device, 768, 1024),
    ];

    /// <summary>A size of the user's own.</summary>
    public static GameScreen Own(int width, int height) =>
        new("Own size", GameScreenKind.Pixels, Math.Clamp(width, Least, Most), Math.Clamp(height, Least, Most));

    /// <summary>The same screen turned by a quarter; itself when that makes no difference.</summary>
    public GameScreen Turned => Width == Height ? this : All.FirstOrDefault(s => s.Kind == Kind && (s.Width, s.Height) == (Height, Width)) ?? this with { Name = Kind == GameScreenKind.Ratio ? $"{Height}:{Width}" : "Own size", Width = Height, Height = Width };

    /// <summary>How the game is drawn into a view of this many pixels.</summary>
    /// <param name="viewScale">Pixels of the view to a unit of the desktop: a game window here would have as many.</param>
    public GameFrame Fit(int viewWidth, int viewHeight, float viewScale = 1f)
    {
        (viewWidth, viewHeight) = (Math.Max(1, viewWidth), Math.Max(1, viewHeight));
        if (Kind == GameScreenKind.Free || Width <= 0 || Height <= 0)
        {
            return new GameFrame(viewWidth, viewHeight, viewScale, new Rect(0, 0, viewWidth, viewHeight));
        }

        var scale = MathF.Min((float)viewWidth / Width, (float)viewHeight / Height);
        if (Kind == GameScreenKind.Pixels && scale > 1f)
        {
            scale = MathF.Floor(scale); // whole pixels: larger ones of uneven size would look like a fault of the game
        }

        var (width, height) = (Math.Max(1, (int)MathF.Round(Width * scale)), Math.Max(1, (int)MathF.Round(Height * scale)));
        var place = new Rect((viewWidth - width) / 2, (viewHeight - height) / 2, width, height);
        return Kind switch
        {
            GameScreenKind.Pixels => new GameFrame(Width, Height, 1f, place),
            GameScreenKind.Device => new GameFrame(width, height, (float)width / Width, place),
            _ => new GameFrame(width, height, viewScale, place),
        };
    }
}

/// <summary>The game's picture in the view.</summary>
/// <param name="Width">Pixels the game is drawn with.</param>
/// <param name="PixelsPerPoint">Of those, how many one unit of the game's window has.</param>
/// <param name="Place">Where the picture is, in the view's pixels.</param>
public readonly record struct GameFrame(int Width, int Height, float PixelsPerPoint, Rect Place)
{
    /// <summary>The size of the game's window, as scripts and the UI see it.</summary>
    public Vector2 Window => new(Width / PixelsPerPoint, Height / PixelsPerPoint);

    /// <summary>The picture is drawn as it is, pixel by pixel.</summary>
    public bool IsExact => Place.Width >= Width && Place.Width % Width == 0;

    /// <summary>A place in the view as one in the game's window.</summary>
    public Vector2 ToGame(Vector2 view) => new((view.X - Place.X) / Place.Width * Window.X, (view.Y - Place.Y) / Place.Height * Window.Y);
}
