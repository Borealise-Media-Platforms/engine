// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Platform;
using EngineMouse = Borealise.Engine.MouseButton;

namespace Borealise.Engine.Editor.Shell;

/// <summary>
/// The engine's view inside the shell: a native child window the Vulkan device presents to. The child takes no input
/// of its own (disabled on Windows; on X11 it selects no events, so they reach the shell's window): the shell's pointer
/// and key events go to the engine through <see cref="HostedWindow.Post"/>, in the view's coordinates.
/// </summary>
internal sealed partial class EngineView : NativeControlHost, Avalonia.Rendering.ICustomHitTest
{
    private const double ClickReach = 4; // a hand on the mouse is never quite still

    private (Avalonia.Input.MouseButton Button, Avalonia.Point At, int Count)? _click;

    public EngineView() => Focusable = true;

    /// <summary>
    /// The whole view takes the pointer: the host draws nothing of its own, so Avalonia would otherwise see through it.
    /// Only its own area: Avalonia asks a custom hit test instead of checking the bounds.
    /// </summary>
    public bool HitTest(Avalonia.Point point) => new Avalonia.Rect(Bounds.Size).Contains(point);

    /// <summary>The native window exists: the engine starts on it.</summary>
    public event Action<nint>? NativeCreated;

    /// <summary>The native window is about to go: the engine must release its surface now.</summary>
    public event Action? NativeDestroying;

    /// <summary>A right click without a drag, at a place in the view's coordinates.</summary>
    public event Action<Vector2>? MenuAsked;

    /// <summary>The second click of a double-click, without a drag.</summary>
    public event Action<Vector2>? DoubleClicked;

    /// <summary>The engine reading this view's input; set once it runs.</summary>
    public HostedWindow? Engine { get; set; }

    /// <summary>The clipboard text the engine will read; the shell refreshes it before a paste.</summary>
    public Func<Task<string?>>? ReadClipboard { get; set; }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        var handle = base.CreateNativeControlCore(parent);
        if (OperatingSystem.IsWindows())
        {
            // The child and Avalonia's holder window around it are disabled, so their mouse messages go to the shell's window.
            _ = EnableWindow(handle.Handle, false);
            if (parent.Handle != TopLevel.GetTopLevel(this)?.TryGetPlatformHandle()?.Handle)
            {
                _ = EnableWindow(parent.Handle, false);
            }
        }

        NativeCreated?.Invoke(handle.Handle);
        return handle;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        NativeDestroying?.Invoke();
        base.DestroyNativeControlCore(control);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateSize();
    }

    /// <summary>Tells the engine the view's size: in mouse coordinates and in pixels.</summary>
    public void UpdateSize()
    {
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1d;
        Engine?.Resize((int)Bounds.Width, (int)Bounds.Height, (int)Math.Round(Bounds.Width * scale), (int)Math.Round(Bounds.Height * scale));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_click is { } click && Avalonia.Point.Distance(click.At, e.GetPosition(this)) > ClickReach)
        {
            _click = null;
        }

        MoveTo(e);
    }

    /// <summary>Whether the pointer is over the view (during a drag captured by a shell panel).</summary>
    public bool IsUnder(PointerEventArgs e) => IsEffectivelyVisible && new Avalonia.Rect(Bounds.Size).Contains(e.GetPosition(this));

    /// <summary>A shell panel's drag over the view: the pointer's place and the left button, as if pressed here.</summary>
    public void DragTo(PointerEventArgs e, bool down)
    {
        MoveTo(e);
        Engine?.Post(input => input.SetMouseButton(EngineMouse.Left, down));
    }

    /// <summary>The pointer's place in the view, sent with every event: a click needs no move before it.</summary>
    private void MoveTo(PointerEventArgs e)
    {
        var at = e.GetPosition(this);
        Engine?.Post(input => input.SetMousePosition(new Vector2((float)at.X, (float)at.Y)));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        e.Pointer.Capture(this); // a drag that leaves the view still reaches the engine
        MoveTo(e);
        // Seen here and not by the engine, which looks once a frame and could miss a quick click or take it for a drag.
        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        _click = (kind.GetMouseButton(), e.GetPosition(this), e.ClickCount);
        Button(kind, true);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        MoveTo(e);
        Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind, false);
        e.Pointer.Capture(null);
        e.Handled = true;
        if (_click is { } click && click.Button == e.InitialPressMouseButton)
        {
            var at = new Vector2((float)click.At.X, (float)click.At.Y);
            if (click.Button == Avalonia.Input.MouseButton.Right)
            {
                MenuAsked?.Invoke(at);
            }
            else if (click is { Button: Avalonia.Input.MouseButton.Left, Count: 2 })
            {
                DoubleClicked?.Invoke(at);
            }
        }

        _click = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var delta = e.Delta;
        Engine?.Post(input => input.AddScroll(new Vector2((float)delta.X, (float)delta.Y)));
        e.Handled = true;
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Only Tab, arrows and Alt are kept from moving the shell's focus: a handled key down makes Avalonia drop its
        // WM_CHAR, so the game's text fields would get no text.
        e.Handled = e.Key is Avalonia.Input.Key.Tab or Avalonia.Input.Key.Up or Avalonia.Input.Key.Down or Avalonia.Input.Key.Left
            or Avalonia.Input.Key.Right or Avalonia.Input.Key.LeftAlt or Avalonia.Input.Key.RightAlt or Avalonia.Input.Key.F10;
        var key = ShellKeys.ToEngine(e.PhysicalKey);
        if (key == Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Control) && ReadClipboard is { } read && Engine is { } engine)
        {
            engine.HostClipboard = await read().ConfigureAwait(true); // the paste reads it synchronously
        }

        Engine?.Post(input => input.SetKey(key, true));
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        e.Handled = true;
        var key = ShellKeys.ToEngine(e.PhysicalKey);
        Engine?.Post(input => input.SetKey(key, false));
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Text is { Length: > 0 } text)
        {
            Engine?.Post(input =>
            {
                foreach (var c in text)
                {
                    input.AddText(c);
                }
            });
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        Engine?.Post(input => input.ReleaseAll()); // key-ups that go elsewhere would leave keys held
    }

    private void Button(PointerUpdateKind kind, bool down)
    {
        EngineMouse? button = kind switch
        {
            PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => EngineMouse.Left,
            PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => EngineMouse.Right,
            PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => EngineMouse.Middle,
            _ => null,
        };
        if (button is { } b)
        {
            Engine?.Post(input => input.SetMouseButton(b, down));
        }
    }

    [LibraryImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnableWindow(nint window, [MarshalAs(UnmanagedType.Bool)] bool enable);
}
