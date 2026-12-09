// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-01.

namespace Borealise.Engine.InputActions;

/// <summary>
/// One input source (keyboard, mouse, a future controller). Each reads its own device from the frame's
/// <see cref="InputState"/> and feeds the controls named by bindings into the frame (<see cref="Process"/>); the
/// <see cref="InputManager"/> combines the sources into actions. Gameplay never reads a processor directly.
/// </summary>
public abstract class InputProcessor : IDisposable
{
    /// <summary>The id from <see cref="InputProcessorAttribute"/> (or given at explicit registration).</summary>
    public string Id { get; internal set; } = "";

    public int Priority { get; internal set; }

    public virtual string DisplayName => Id;

    /// <summary>The game cannot be played without it: it stays enabled, and failing to start is critical.</summary>
    public virtual bool Required => false;

    /// <summary>This platform can have the device at all.</summary>
    public virtual bool Supported => true;

    /// <summary>The device is connected now.</summary>
    public virtual bool Present => true;

    /// <summary>Whether it starts enabled when the configuration says nothing about it.</summary>
    public virtual bool EnabledByDefault => true;

    public bool Enabled { get; internal set; }

    /// <summary>A meaningful input this frame (a press, a move past noise), not merely a connected device.</summary>
    public bool ReceivedInput { get; protected internal set; }

    /// <summary>Whether a binding's control name means something to this source (configuration validation).</summary>
    public abstract bool Accepts(string control);

    /// <summary>Called once after construction; throw to report a failed start.</summary>
    public virtual void Initialize()
    {
    }

    /// <summary>Reads the device and feeds each bound control's value: <c>frame.Feed(binding, value)</c>.</summary>
    protected internal abstract void Process(InputState state, InputFrame frame);

    internal void BeginFrame() => ReceivedInput = false;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}
