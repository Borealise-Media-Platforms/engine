// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-13.

using Borealise.Engine.Assets;
using Borealise.Engine.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace Borealise.Engine.WatchTogether.Rendering.Tests;

public sealed class VideoSurfaceTests : IDisposable
{
    private readonly RecordingDevice _device = new();
    private readonly ResourceCache _resources;
    private readonly VideoSurface _surface;

    public VideoSurfaceTests()
    {
        var root = Path.Combine(Path.GetTempPath(), $"brls-video-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "Assets"));
        var assets = AssetDatabase.OpenForEditing(Path.Combine(root, "Assets"), Path.Combine(root, "Library"));
        _resources = new ResourceCache(assets: assets, device: _device, logger: NullLogger.Instance);
        _surface = new VideoSurface(_device, _resources);
    }

    public void Dispose()
    {
        _surface.Dispose();
        _resources.Dispose();
        _device.Dispose();
    }

    [Fact]
    public void TheFirstFrame_MakesTheTexture_AndTheAssetAlreadyShowsIt()
    {
        _surface.Present(new Frame(width: 2, height: 1, 9, 9, 9, 9, 9, 9, 9, 9));
        _surface.Upload();

        var (texture, pixels) = Assert.Single(_device.Created);
        Assert.Equal(new byte[] { 9, 9, 9, 9, 9, 9, 9, 9 }, pixels);
        Assert.Same(texture, _surface.Texture);
        Assert.Same(texture, _resources.GetTexture(_surface.Asset)); // sprites draw it by asset
        Assert.Empty(_device.Uploads); // the first frame was there when the texture was made
        Assert.Equal((2, 1, 2f, 1L), (_surface.Width, _surface.Height, _surface.AspectRatio, _surface.FramesUploaded));
    }

    [Fact]
    public void TheNextFrame_GoesIntoTheSameTexture()
    {
        _surface.Present(new Frame(width: 1, height: 1, 1, 1, 1, 1));
        _surface.Upload();
        var texture = _surface.Texture;

        _surface.Present(new Frame(width: 1, height: 1, 2, 2, 2, 2));
        _surface.Upload();

        var (uploaded, width, height, pixels) = Assert.Single(_device.Uploads);
        Assert.Equal((texture, 1, 1), (uploaded, width, height));
        Assert.Equal(new byte[] { 2, 2, 2, 2 }, pixels);
        Assert.Same(texture, _resources.GetTexture(_surface.Asset));
        Assert.Equal(2, _surface.FramesUploaded);
    }

    [Fact]
    public void ANewSize_RemakesTheTexture_AndTheAssetFollowsIt()
    {
        _surface.Present(new Frame(width: 1, height: 1, 1, 1, 1, 1));
        _surface.Upload();
        var first = _surface.Texture!;

        _surface.Present(new Frame(width: 2, height: 2, [.. Enumerable.Repeat((byte)7, 16)]));
        _surface.Upload();

        Assert.True(first.IsDisposed);
        Assert.NotSame(first, _surface.Texture);
        Assert.Same(_surface.Texture, _resources.GetTexture(_surface.Asset));
        Assert.Equal((2, 2), (_surface.Width, _surface.Height));
    }

    [Fact]
    public void OnlyTheNewestFrame_IsShown_WhenTheDecoderOutrunsTheUpload()
    {
        _surface.Present(new Frame(width: 1, height: 1, 3, 3, 3, 3));
        _surface.Present(new Frame(width: 1, height: 1, 4, 4, 4, 4));
        _surface.Upload();

        Assert.Equal(1, _surface.FramesDropped);
        Assert.Equal(1, _surface.FramesUploaded);
        Assert.Equal(new byte[] { 4, 4, 4, 4 }, _device.Created[0].Pixels); // the cancelled first frame never reached the GPU
        Assert.Same(_surface.Texture, _resources.GetTexture(_surface.Asset));
    }

    [Fact]
    public void ABrokenFrame_IsIgnored_AndTheNextOneStillShows()
    {
        _surface.Present(new Frame(width: 2, height: 2, 1, 2)); // fewer pixels than it claims
        _surface.Upload();
        Assert.Null(_surface.Texture);

        _surface.Present(new Frame(width: 1, height: 1, 5, 5, 5, 5));
        _surface.Upload();
        Assert.NotNull(_surface.Texture);
    }

    [Fact]
    public void Dispose_UnpublishesTheAsset_AndFreesTheTexture()
    {
        _surface.Present(new Frame(width: 1, height: 1, 1, 1, 1, 1));
        _surface.Upload();
        var texture = _surface.Texture!;

        _surface.Dispose();

        Assert.True(texture.IsDisposed);
        Assert.Null(_surface.Texture);
        Assert.NotSame(texture, _resources.GetTexture(_surface.Asset)); // it draws the missing-texture placeholder again
    }

    private sealed class Frame(int width, int height, params byte[] pixels) : IVideoFrame
    {
        public int Width => width;

        public int Height => height;

        public long TimestampMs => 0;

        public ReadOnlySpan<byte> Pixels => pixels;
    }
}
