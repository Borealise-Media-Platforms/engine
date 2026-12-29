// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Microsoft.Extensions.Logging;
using Borealise.Engine.Graphics;
using Borealise.Engine.Mathematics;

namespace Borealise.Engine.Runtime;

/// <summary>
/// Draws a scene through a view: clears, then runs the passes of the project's modules (<see cref="IScenePass"/>: 2D
/// sprites, 3D meshes, terrain, ...) in order. With no passes, a view is just cleared to its background.
/// </summary>
public sealed partial class SceneRenderer(Renderer2D renderer, ResourceCache resources, ILogger logger, IEnumerable<IScenePass>? passes = null) : IDisposable
{
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly IReadOnlyList<IScenePass> _passes = [.. (passes ?? []).OrderBy(p => p.Order)];
    private readonly Dictionary<string, int> _statistics = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Name, int Width, int Height), Kept> _buffers = [];
    private readonly List<IScenePass> _effects = [];
    private long _renders;
    private Material? _lay;
    private bool _warnedNoCamera;
    private SceneViewOptions _options = SceneViewOptions.Default;

    /// <summary>The passes, in drawing order.</summary>
    public IReadOnlyList<IScenePass> Passes => _passes;

    /// <summary>Statistics of the last <see cref="RenderView"/> (<see cref="RenderStatistics"/>); a pass that is not there reports nothing.</summary>
    public IReadOnlyDictionary<string, int> Statistics => _statistics;

    /// <summary>Sprite batch flushes (draw calls) of the last <see cref="RenderView"/>.</summary>
    public int BatchesDrawn { get; private set; }

    /// <summary>
    /// Renders the scene's cameras into <paramref name="target"/> (or the back buffer): first those that draw a
    /// <see cref="Camera.Picture"/>, then those on the screen, the lowest first.
    /// </summary>
    public void Render(Scene scene, int width, int height, RenderTarget2D? target = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _statistics.Clear();
        RenderPictures(scene);
        var cameras = SceneCameras.OnScreen(scene);
        if (cameras.Count == 0)
        {
            renderer.Device.SetRenderTarget(target);
            renderer.Device.Clear(Color.Black);
            if (!_warnedNoCamera)
            {
                LogNoCamera(logger, scene.Name);
                _warnedNoCamera = true;
            }

            return;
        }

        if (!cameras[0].Covers)
        {
            renderer.Device.SetRenderTarget(target);
            renderer.Device.Clear(Color.Black); // between the parts of a split screen
        }

        foreach (var camera in cameras)
        {
            if (camera.Covers)
            {
                (camera.ViewportSize, camera.ViewportOrigin) = (new Vector2(width, height), Vector2.Zero);
                Render(scene, camera, width, height, target);
                continue;
            }

            // Drawn beside the screen and laid on it: lights and effects of this view then stop at its edges by themselves.
            var part = Part(camera.Viewport, width, height);
            if (part.Width < 1f || part.Height < 1f)
            {
                continue;
            }

            (camera.ViewportSize, camera.ViewportOrigin) = (part.Size, new Vector2(part.X, height - part.Y - part.Height));
            var buffer = Buffer("Camera.View", (int)part.Width, (int)part.Height, depth: true);
            Render(scene, camera, buffer.Width, buffer.Height, buffer);
            Lay(buffer, part, width, height, target);
        }
    }

    /// <summary>What one camera sees, over the whole of <paramref name="target"/>: a preview. Nothing about the camera changes.</summary>
    public void RenderCamera(Scene scene, Camera camera, RenderTarget2D target)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(target);
        var size = camera.ViewportSize;
        camera.ViewportSize = new Vector2(target.Width, target.Height);
        Render(scene, camera, target.Width, target.Height, target);
        camera.ViewportSize = size;
    }

    /// <summary>The pixels of a camera's part of the screen, from the bottom-left corner. Neighbours share an edge: no line of background between them.</summary>
    internal static Rect Part(Rect viewport, int width, int height)
    {
        float Edge(float at, int size) => MathF.Round(Math.Clamp(at, 0f, 1f) * size);
        return Rect.FromMinMax(new Vector2(Edge(viewport.X, width), Edge(viewport.Y, height)), new Vector2(Edge(viewport.X + viewport.Width, width), Edge(viewport.Y + viewport.Height, height)));
    }

    private void Render(Scene scene, Camera camera, int width, int height, RenderTarget2D? target)
    {
        var options = SceneCameras.Shows(camera) is { } shows ? SceneViewOptions.Default with { IsVisible = shows } : null;
        RenderView(scene, CreateView(camera, width, height), camera.SeeThrough ? Color.Clear : camera.BackgroundColor, target, camera, options, keepStatistics: true);
    }

    /// <summary>Draws a finished picture over the target, whose pixels it already mixed its colours with.</summary>
    private void Lay(RenderTarget2D picture, Rect part, int width, int height, RenderTarget2D? target)
    {
        _lay ??= renderer.CreateSpriteMaterial(BlendMode.Premultiplied, "Camera/Lay");
        var screen = new Camera2D(width, height) { Position = new Vector2(width * 0.5f, height * 0.5f) };
        screen.UsePixelUnits();
        renderer.Begin(screen, SpriteSortMode.Deferred, _lay, target).Draw(picture, part.Center, part.Size, Color.White);
        renderer.End();
    }

    public static Camera2D CreateView(Camera camera, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var view = new Camera2D(width, height)
        {
            Position = (Vector2)camera.Transform.Position,
            Rotation = camera.Transform.Rotation2D,
            OrthographicSize = camera.VisibleSize(height),
        };
        if (camera.PixelsPerUnit > 0f && view.Rotation == 0f)
        {
            // The view's corner on a whole screen pixel: between two of them the art's pixels would shimmer as it moves.
            var (half, pixel) = (view.HalfExtents, view.UnitsPerPixel);
            var corner = (view.Position - half) / pixel;
            view.Position = (new Vector2(MathF.Round(corner.X), MathF.Round(corner.Y)) * pixel) + half;
        }

        return view;
    }

    /// <summary>
    /// Renders the scene through an arbitrary 2D view (e.g. the editor's scene camera) and, for 3D passes,
    /// <paramref name="camera3D"/>: the passes draw in their order (3D meshes first, sprites on top).
    /// </summary>
    /// <param name="options">Scene view toggles; null renders as games do.</param>
    public void RenderView(Scene scene, Camera2D view, Color background, RenderTarget2D? target = null, Camera? camera3D = null, SceneViewOptions? options = null) =>
        RenderView(scene, view, background, target, camera3D, options, keepStatistics: false);

    private void RenderView(Scene scene, Camera2D view, Color background, RenderTarget2D? target, Camera? camera3D, SceneViewOptions? options, bool keepStatistics)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(view);
        _options = options ?? SceneViewOptions.Default;
        if (!keepStatistics)
        {
            _statistics.Clear();
        }

        _renders++;
        resources.SetTime(_options.AnimatedMaterials ? (float)_clock.Elapsed.TotalSeconds : 0f);
        var drawCalls = renderer.Batch.DrawCallCount;
        _effects.Clear();
        if (_options.PostProcessing)
        {
            _effects.AddRange(_passes.Where(p => p.WantsPostProcess(scene, camera3D)));
        }

        var (width, height) = (target?.Width ?? renderer.Device.BackBufferWidth, target?.Height ?? renderer.Device.BackBufferHeight);
        var drawTarget = _effects.Count == 0 ? target : PostBuffer(0, width, height);
        var batch = renderer.Begin(view, SpriteSortMode.BackToFront, target: drawTarget);
        renderer.Device.Clear(background);
        var context = new ScenePassContext(scene, view, camera3D, drawTarget, batch, _options, _statistics);
        foreach (var pass in _passes)
        {
            pass.Draw(context);
        }

        List<int>? cuts = null;
        foreach (var pass in _passes)
        {
            if (pass.SliceAt(context) is { Count: > 0 } wanted)
            {
                (cuts ??= []).AddRange(wanted);
            }
        }

        if (cuts is null)
        {
            renderer.End();
            Composite(context);
        }
        else
        {
            DrawSlices(context, [.. cuts.Distinct().Order()], width, height);
        }

        for (var i = 0; i < _effects.Count; i++)
        {
            var source = PostBuffer(i % 2, width, height);
            _effects[i].PostProcess(context, source, i == _effects.Count - 1 ? target : PostBuffer((i + 1) % 2, width, height));
        }

        foreach (var (name, value) in _statistics)
        {
            Core.Diagnostics.Profiler.Count(name, value);
        }

        BatchesDrawn = renderer.Batch.DrawCallCount - drawCalls;
        Core.Diagnostics.Profiler.Count("Draw calls", BatchesDrawn);
    }

    private void Composite(ScenePassContext context)
    {
        foreach (var pass in _passes)
        {
            pass.Composite(context);
        }
    }

    /// <summary>
    /// Ends the view's batch in slices. The lowest one is drawn where the view is, the others beside it on nothing, so that what a pass
    /// does to a slice does not touch those under it.
    /// </summary>
    private void DrawSlices(ScenePassContext context, List<int> cuts, int width, int height)
    {
        var target = context.Target;
        var filled = false;
        context.Batch.End(
            cuts,
            (slice, sprites) =>
            {
                filled = slice == 0 || sprites > 0;
                context.LowestOrder = slice == 0 ? int.MinValue : cuts[slice - 1];
                context.HighestOrder = slice == cuts.Count ? int.MaxValue : cuts[slice] - 1;
                if (slice > 0 && filled)
                {
                    context.Target = Buffer("Slice", width, height, depth: false);
                    renderer.Device.SetRenderTarget(context.Target);
                    renderer.Device.Clear(Color.Clear);
                }
            },
            slice =>
            {
                if (!filled)
                {
                    return;
                }

                Composite(context);
                if (slice > 0)
                {
                    Lay((RenderTarget2D)context.Target!, new Rect(0f, 0f, width, height), width, height, target);
                }
            });
        (context.Target, context.LowestOrder, context.HighestOrder) = (target, int.MinValue, int.MaxValue);
    }

    /// <summary>One of the two offscreen buffers post-processing draws into and reads from, at the view's size.</summary>
    private RenderTarget2D PostBuffer(int slot, int width, int height) => Buffer(slot == 0 ? "PostProcess.Buffer0" : "PostProcess.Buffer1", width, height, depth: false);

    /// <summary>An offscreen buffer of a size, kept while views ask for it.</summary>
    private RenderTarget2D Buffer(string name, int width, int height, bool depth)
    {
        if (!_buffers.TryGetValue((name, width, height), out var kept))
        {
            foreach (var (old, buffer) in _buffers.Where(b => b.Value.Asked < _renders - 60).ToList())
            {
                buffer.Target.Dispose(); // views were resized, or a camera is gone
                _buffers.Remove(old);
            }

            kept = new Kept(renderer.Device.CreateRenderTarget(width, height, SamplerState.PointClamp, name, depth));
            _buffers[(name, width, height)] = kept;
        }

        kept.Asked = _renders;
        return kept.Target;
    }

    private sealed class Kept(RenderTarget2D target)
    {
        public RenderTarget2D Target { get; } = target;

        public long Asked { get; set; }
    }

    public void Dispose()
    {
        foreach (var buffer in _buffers.Values)
        {
            buffer.Target.Dispose();
        }

        _buffers.Clear();
        DisposePictures();
        foreach (var pass in _passes)
        {
            pass.Dispose();
        }

    }

    [LoggerMessage(EventId = 3001, Level = LogLevel.Warning, Message = "Scene '{Scene}' has no active Camera; nothing is rendered")]
    private static partial void LogNoCamera(ILogger logger, string scene);
}
