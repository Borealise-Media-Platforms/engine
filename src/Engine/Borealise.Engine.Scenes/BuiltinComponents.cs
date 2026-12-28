// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Serialization;

namespace Borealise.Engine;

public enum ToneMappingMode
{
    /// <summary>Colors above 1 clip to white.</summary>
    None,

    /// <summary>The ACES filmic curve: highlights roll off smoothly, the look of most modern games.</summary>
    Aces,
}

public enum CameraProjection
{
    /// <summary>Parallel projection; <see cref="Camera.OrthographicSize"/> is half the visible height. 2D scenes use it.</summary>
    Orthographic,

    /// <summary>Perspective projection with a vertical <see cref="Camera.FieldOfView"/>.</summary>
    Perspective,
}

/// <summary>
/// A camera looking down its local -Z (<see cref="Transform.Forward"/>). The scene renders through its
/// <see cref="Scene.MainCamera"/>; more of them share the screen (<see cref="Viewport"/>, <see cref="Order"/>) or draw into a
/// <see cref="Picture"/>. 2D rendering uses the orthographic size and the XY position and angle; the matrices
/// below (Vulkan depth range 0..1) are for 3D rendering, culling and picking.
/// </summary>
[ComponentId("Borealise.Engine.Camera")]
public sealed class Camera : Component
{
    private float _orthographicSize = 5f;
    private float _fieldOfView = 60f;
    private float _nearClip = 0.1f;
    private float _farClip = 1000f;

    [SerializeField]
    public CameraProjection Projection { get; set; }

    /// <summary>Vertical field of view in degrees (perspective), between 1 and 179.</summary>
    [SerializeField]
    public float FieldOfView
    {
        get => _fieldOfView;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1f);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 179f);
            _fieldOfView = value;
        }
    }

    /// <summary>Distance to the near clipping plane; must be positive and below <see cref="FarClip"/>.</summary>
    [SerializeField]
    public float NearClip
    {
        get => _nearClip;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _nearClip = value;
        }
    }

    /// <summary>Distance to the far clipping plane.</summary>
    [SerializeField]
    public float FarClip
    {
        get => _farClip;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _farClip = value;
        }
    }

    /// <summary>Half the visible height in world units.</summary>
    [SerializeField]
    public float OrthographicSize
    {
        get => _orthographicSize;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _orthographicSize = value;
        }
    }

    /// <summary>
    /// 2D pixel art: how many pixels of a picture make one unit, and the camera then shows each as a whole number of screen pixels, all
    /// equally large. The view comes as near to <see cref="OrthographicSize"/> as that allows. 0 is off.
    /// </summary>
    [SerializeField]
    public float PixelsPerUnit { get => _pixelsPerUnit; set => _pixelsPerUnit = float.IsFinite(value) ? Math.Max(0f, value) : 0f; }

    private float _pixelsPerUnit;

    /// <summary>Half of the height a picture this high shows: <see cref="OrthographicSize"/>, or what is nearest to it with <see cref="PixelsPerUnit"/>.</summary>
    public float VisibleSize(float pixelsHigh)
    {
        if (_pixelsPerUnit <= 0f || pixelsHigh < 1f || Projection != CameraProjection.Orthographic)
        {
            return _orthographicSize;
        }

        var each = MathF.Max(1f, MathF.Round(pixelsHigh / (2f * _orthographicSize * _pixelsPerUnit))); // screen pixels for one of the art
        return pixelsHigh / (2f * each * _pixelsPerUnit);
    }

    [SerializeField]
    public Color BackgroundColor { get; set; } = new(0.1f, 0.1f, 0.14f);

    /// <summary>With several cameras: higher ones draw over lower ones.</summary>
    [SerializeField]
    public int Order { get; set; }

    /// <summary>
    /// The part of the screen it draws on, from 0 to 1: (0, 0) is the bottom-left corner, a width of 0.5 is half of the screen. Two
    /// halves make a split screen, a small one a map in the corner.
    /// </summary>
    [SerializeField]
    public Rect Viewport
    {
        get => _viewport;
        set
        {
            var min = new Vector2(Math.Clamp(value.X, 0f, 1f), Math.Clamp(value.Y, 0f, 1f));
            _viewport = new Rect(min, new Vector2(Math.Clamp(value.Width, 0f, 1f - min.X), Math.Clamp(value.Height, 0f, 1f - min.Y)));
        }
    }

    /// <summary>Draws over what lower cameras drew, without a background of its own.</summary>
    [SerializeField]
    public bool SeeThrough { get; set; }

    /// <summary>Shows only things on these layers (<see cref="ViewLayer"/>); empty shows all.</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public List<string> OnlyLayers { get => _onlyLayers; set => _onlyLayers = value ?? []; }

    /// <summary>Leaves out things on these layers (<see cref="ViewLayer"/>).</summary>
    [SerializeField]
    [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
    public List<string> HiddenLayers { get => _hiddenLayers; set => _hiddenLayers = value ?? []; }

    /// <summary>Draws into this camera picture (<c>.brlsview</c>) and not on the screen. Sprites, images and materials show it.</summary>
    [SerializeField]
    [AssetType(AssetTypes.CameraPicture)]
    public AssetRef Picture { get; set; }

    /// <summary>How often a <see cref="Picture"/> is drawn anew each second; 0 is every frame. A map does with 10 and costs that much less.</summary>
    [SerializeField]
    public float PicturesPerSecond { get => _picturesPerSecond; set => _picturesPerSecond = Math.Max(0f, value); }

    private Rect _viewport = new(0f, 0f, 1f, 1f);
    private List<string> _onlyLayers = [];
    private List<string> _hiddenLayers = [];
    private float _picturesPerSecond;

    /// <summary>It fills the screen, and nothing shows through.</summary>
    public bool Covers => !SeeThrough && _viewport is { X: 0f, Y: 0f, Width: 1f, Height: 1f };

    /// <summary>3D: how lit colors map to the screen (lit scenes); ACES rolls bright highlights off instead of clipping.</summary>
    [SerializeField]
    public ToneMappingMode ToneMapping { get; set; }

    /// <summary>3D: brightness multiplier before tone mapping (lit scenes); 2 is one stop brighter.</summary>
    [SerializeField]
    public float Exposure { get => _exposure; set => _exposure = Math.Clamp(value, 0.01f, 64f); }

    private float _exposure = 1f;

    /// <summary>Output size in pixels; maintained by the renderer, not persisted.</summary>
    public Vector2 ViewportSize { get; set; } = new(1280f, 720f);

    /// <summary>Where its part of the screen begins, in output pixels from the top-left corner; maintained by the renderer.</summary>
    public Vector2 ViewportOrigin { get; set; }

    /// <summary>Whether a place of the window (<c>Input.MousePosition</c>) is on this camera's part of the screen.</summary>
    public bool Sees(Vector2 screen)
    {
        var at = OnViewport(screen);
        return Picture.IsNone && at.X >= 0f && at.Y >= 0f && at.X < ViewportSize.X && at.Y < ViewportSize.Y;
    }

    private Vector2 OnViewport(Vector2 screen) => (screen * PixelsPerPoint) - ViewportOrigin;

    /// <summary>Output pixels per window pixel (2.6 on a phone): what the cursor's position is multiplied by. Maintained by the renderer.</summary>
    public float PixelsPerPoint { get; set; } = 1f;

    public Vector2 HalfExtents
    {
        get
        {
            var half = VisibleSize(ViewportSize.Y);
            return new(half * ViewportSize.X / ViewportSize.Y, half);
        }
    }

    /// <summary>Width / height of the output.</summary>
    public float Aspect => ViewportSize.Y > 0f ? ViewportSize.X / ViewportSize.Y : 1f;

    /// <summary>Clip-space projection with Vulkan's depth range (near 0, far 1).</summary>
    /// <exception cref="InvalidOperationException"><see cref="NearClip"/> is not below <see cref="FarClip"/>.</exception>
    public Matrix4x4 ProjectionMatrix
    {
        get
        {
            if (_nearClip >= _farClip)
            {
                throw new InvalidOperationException($"Camera '{GameObject.Name}': near clip {_nearClip} must be below far clip {_farClip}.");
            }

            if (Projection == CameraProjection.Perspective)
            {
                return Matrix4x4.PerspectiveZeroToOne(_fieldOfView, Aspect, _nearClip, _farClip);
            }

            var half = HalfExtents;
            return Matrix4x4.OrthoZeroToOne(-half.X, half.X, -half.Y, half.Y, _nearClip, _farClip);
        }
    }

    /// <summary>World to camera space: the inverse of the camera's position and rotation (scale is ignored).</summary>
    public Matrix4x4 ViewMatrix => Matrix4x4.Rotate(Transform.Rotation.Inverse) * Matrix4x4.Translate(-Transform.Position);

    public Matrix4x4 ViewProjectionMatrix => ProjectionMatrix * ViewMatrix;

    /// <summary>The visible volume in world space, for culling.</summary>
    public Frustum CalculateFrustum() => Frustum.FromViewProjection(ViewProjectionMatrix);

    /// <summary>The ray from the camera through a window pixel (origin top-left), starting on the near plane; for picking.</summary>
    public Ray ScreenPointToRay(Vector2 screen)
    {
        screen = OnViewport(screen);
        var inverse = ViewProjectionMatrix.Inverse;
        var ndc = new Vector2(((screen.X / ViewportSize.X) * 2f) - 1f, 1f - ((screen.Y / ViewportSize.Y) * 2f));
        var near = inverse.MultiplyPoint(new Vector3(ndc.X, ndc.Y, 0f));
        var far = inverse.MultiplyPoint(new Vector3(ndc.X, ndc.Y, 1f));
        return new Ray(near, far - near);
    }

    /// <summary>A world point in output pixels (origin top-left; <see cref="PixelsPerPoint"/> to a window pixel); Z is the distance in front of the camera (negative behind it).</summary>
    public Vector3 WorldToScreenPoint(Vector3 world)
    {
        var clip = ViewProjectionMatrix * new Vector4(world.X, world.Y, world.Z, 1f);
        var depth = -ViewMatrix.MultiplyPoint3x4(world).Z;
        var w = MathF.Abs(clip.W) > Mathf.Epsilon ? clip.W : Mathf.Epsilon;
        return new Vector3((((clip.X / w) + 1f) * 0.5f * ViewportSize.X) + ViewportOrigin.X, ((1f - (clip.Y / w)) * 0.5f * ViewportSize.Y) + ViewportOrigin.Y, depth);
    }

    /// <summary>2D: converts window pixels (origin top-left) to world units on the XY plane (orthographic cameras).</summary>
    public Vector2 ScreenToWorld(Vector2 screen)
    {
        screen = OnViewport(screen);
        var half = HalfExtents;
        var offset = new Vector2(((screen.X / ViewportSize.X) - 0.5f) * 2f * half.X, (0.5f - (screen.Y / ViewportSize.Y)) * 2f * half.Y);
        return (Vector2)Transform.Position + Vector2.Rotate(offset, Transform.Rotation2D);
    }
}
