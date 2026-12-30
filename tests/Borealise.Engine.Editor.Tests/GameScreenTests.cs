// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Tests;

public sealed class GameScreenTests
{
    private static GameScreen Named(string name) => GameScreen.All.Single(s => s.Name == name);

    [Fact]
    public void Free_FillsTheView()
    {
        var frame = GameScreen.Free.Fit(1000, 500, 2f);
        Assert.Equal((1000, 500, new Vector2(500f, 250f)), (frame.Width, frame.Height, frame.Window));
        Assert.True(frame.IsExact);
        Assert.Equal(new Vector2(10f, 20f), frame.ToGame(new Vector2(20f, 40f)));
    }

    [Fact]
    public void ARatio_IsAsLargeAsFits_InTheMiddle()
    {
        var frame = Named("16:9").Fit(1000, 900);
        Assert.Equal((1000, 562), (frame.Width, frame.Height));
        Assert.Equal(new Rect(0f, 169f, 1000f, 562f), frame.Place);
        Assert.Equal(Vector2.Zero, frame.ToGame(new Vector2(0f, 169f)));
    }

    [Fact]
    public void AResolution_IsDrawnWithItsOwnPixels_AndTheMouseFollows()
    {
        var frame = Named("1920 x 1080").Fit(960, 600);
        Assert.Equal((1920, 1080, new Vector2(1920f, 1080f)), (frame.Width, frame.Height, frame.Window));
        Assert.Equal(new Rect(0f, 30f, 960f, 540f), frame.Place);
        Assert.False(frame.IsExact);
        Assert.Equal(new Vector2(960f, 540f), frame.ToGame(new Vector2(480f, 300f)));
        Assert.Equal(640f, GameScreen.Own(320, 180).Fit(700, 500).Place.Width); // larger only by whole pixels
    }

    [Fact]
    public void APhone_HasItsSizeInPoints_AndIsAsSharpAsTheViewAllows()
    {
        var frame = Named("Phone upright").Fit(1600, 915 * 2);
        Assert.Equal((824, 1830, 2f), (frame.Width, frame.Height, frame.PixelsPerPoint));
        Assert.Equal(new Vector2(412f, 915f), frame.Window);
        Assert.True(frame.IsExact);
    }

    [Fact]
    public void Turned_IsTheOtherWayRound()
    {
        Assert.Equal(40f, Named("Phone with a camera in it, upright").Turned.Insets.Left); // the camera turns with the phone
        Assert.Equal("Phone on its side", Named("Phone upright").Turned.Name);
        Assert.Equal("9:16", Named("16:9").Turned.Name);
        Assert.Equal("9:21", Named("21:9").Turned.Name);
        Assert.Equal((600, 800), (GameScreen.Own(800, 600).Turned.Width, GameScreen.Own(800, 600).Turned.Height));
        Assert.Same(GameScreen.Free, GameScreen.Free.Turned);
        Assert.Equal((GameScreen.Least, GameScreen.Most), (GameScreen.Own(-5, 0).Width, GameScreen.Own(1, 99999).Height));
    }
}
