// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Runtime.InteropServices;

namespace Borealise.Engine.Graphics.WebGL;

/// <summary>Opcodes of the command stream; brls.js (web/src/webgl) reads each with the words listed.</summary>
internal enum WebGLOp
{
    /// <summary>id, width, height, filter, wrap, mipmaps, byte count, bytes.</summary>
    CreateTexture = 1,

    /// <summary>id, x, y, width, height, byte count, bytes.</summary>
    UpdateTexture = 2,

    /// <summary>id, width, height, byte count, bytes.</summary>
    ReplaceTexture = 3,

    DeleteTexture = 4,

    /// <summary>id, width, height, filter, wrap, depth.</summary>
    CreateRenderTarget = 5,

    /// <summary>id, index (1) or vertex (0), dynamic, capacity in bytes, byte count, bytes.</summary>
    CreateBuffer = 6,

    /// <summary>id, index (1) or vertex (0), byte count, bytes (from offset 0).</summary>
    BufferData = 7,

    DeleteBuffer = 8,
    DeleteProgram = 9,

    /// <summary>render target id, 0: the back buffer.</summary>
    SetTarget = 10,

    /// <summary>x, y, width, height (origin bottom-left).</summary>
    Viewport = 11,

    /// <summary>r, g, b, a.</summary>
    Clear = 12,

    ClearDepth = 13,

    /// <summary>See <see cref="WebGLGraphicsDevice.Draw"/>.</summary>
    Draw = 14,

    /// <summary>width, height of the back buffer (the canvas).</summary>
    Resize = 15,

    /// <summary>source target (-1: the current one, 0: the back buffer), destination target.</summary>
    CopyColor = 16,

    DeleteRenderTarget = 17,
}

/// <summary>
/// The frame's commands as little-endian Int32 words (floats as their bits, bytes padded to whole words), executed
/// by the executor in one call (<see cref="IGlExecutor.Flush"/>): a call into JavaScript per GL call would cost more
/// than the calls themselves.
/// </summary>
internal sealed class WebGLStream
{
    private const int StartWords = 16 * 1024;

    /// <summary>What a busy frame needs (1 MB); more than that was a burst of uploads.</summary>
    internal const int KeptWords = 256 * 1024;

    private int[] _words = new int[StartWords];

    public int Count { get; private set; }

    public Span<byte> Bytes => MemoryMarshal.AsBytes(_words.AsSpan(0, Count));

    internal int Capacity => _words.Length;

    /// <summary>Starts over. An array grown by a burst of textures is let go: it would stay as large for the rest of the game.</summary>
    public void Clear()
    {
        Count = 0;
        if (_words.Length > KeptWords)
        {
            _words = new int[StartWords];
        }
    }

    public void Op(WebGLOp op) => Int((int)op);

    public void Int(int value)
    {
        Reserve(1);
        _words[Count++] = value;
    }

    /// <summary>A word to fill in later with <see cref="Set"/>, such as a count.</summary>
    public int Reserve()
    {
        Int(0);
        return Count - 1;
    }

    public void Set(int word, int value) => _words[word] = value;

    public void Float(float value) => Int(BitConverter.SingleToInt32Bits(value));

    public void Ints(params ReadOnlySpan<int> values)
    {
        Reserve(values.Length);
        values.CopyTo(_words.AsSpan(Count));
        Count += values.Length;
    }

    public void Floats(ReadOnlySpan<float> values) => Ints(MemoryMarshal.Cast<float, int>(values));

    /// <summary>The byte count, then the bytes, padded to a whole word.</summary>
    public void Data(ReadOnlySpan<byte> bytes)
    {
        Int(bytes.Length);
        var words = (bytes.Length + 3) / 4;
        Reserve(words);
        var target = MemoryMarshal.AsBytes(_words.AsSpan(Count, words));
        target.Clear();
        bytes.CopyTo(target);
        Count += words;
    }

    private void Reserve(int words)
    {
        if (Count + words > _words.Length)
        {
            Array.Resize(ref _words, Math.Max(Math.Min(_words.Length * 2, KeptWords), Count + words)); // doubling a burst would only double the garbage
        }
    }
}
