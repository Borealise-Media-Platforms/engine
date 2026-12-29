// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Borealise.Engine.Editor.Services;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Editor.Tests;

public sealed class PictureZoomTests
{
    private static readonly Vector2 View = new(640f, 400f), Picture = new(1280f, 720f);

    [Fact]
    public void AllOfItShows_UntilItIsLookedAtNearer()
    {
        var zoom = new PictureZoom();
        Assert.Equal((new Rect(0f, 20f, 640f, 360f), 0.5f), zoom.Place(View, Picture));
        zoom.Pan(new Vector2(50f, 50f), Picture);
        zoom.By(0.5f, Vector2.Zero, View, Picture); // not further away than that
        Assert.True(zoom.IsFit);

        var at = new Vector2(160f, 110f);
        zoom.By(4f, at, View, Picture);
        var (rect, scale) = zoom.Place(View, Picture);
        Assert.Equal(2f, scale);
        Assert.Equal(new Vector2(320f, 180f), new Vector2((at.X - rect.X) / scale, (at.Y - rect.Y) / scale)); // the same is under the mouse
        zoom.Pan(new Vector2(-20f, 10f), Picture);
        Assert.Equal((rect.X - 20f, rect.Y + 10f), (zoom.Place(View, Picture).Rect.X, zoom.Place(View, Picture).Rect.Y));

        zoom.Pan(new Vector2(-1e6f, 0f), Picture); // it cannot be lost
        Assert.Equal(View.X / 2f, zoom.Place(View, Picture).Rect.X + (Picture.X * 2f));
        zoom.By(1000f, at, View, Picture);
        Assert.Equal(PictureZoom.Nearest, zoom.Place(View, Picture).Scale);
        zoom.Fit();
        Assert.Equal(0.5f, zoom.Place(View, Picture).Scale);
    }

    [Fact]
    public void APart_IsShownInTheMiddle_WithRoomAroundIt()
    {
        var zoom = new PictureZoom();
        zoom.Show(new Rect(600f, 300f, 200f, 100f), View, Picture);
        var (rect, scale) = zoom.Place(View, Picture);
        Assert.Equal(2.56f, scale, 0.001f);
        Assert.Equal((320f, 200f), (MathF.Round(rect.X + (700f * scale)), MathF.Round(rect.Y + (350f * scale))));
        zoom.Show(new Rect(0f, 0f, 1280f, 720f), View, Picture);
        Assert.True(zoom.IsFit);
    }
}
