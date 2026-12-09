// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

namespace Borealise.Engine.Audio;

/// <summary>
/// Converts interleaved 16-bit audio from one sample rate to another as it streams (cubic Hermite interpolation:
/// clean enough for music between the common rates, cheap enough for a server). Feed it blocks of any size in order;
/// it keeps the few frames it needs across blocks. Equal rates pass through. One stream, one thread.
/// </summary>
public sealed class AudioResampler
{
    private readonly int _channels;
    private readonly double _step; // input frames per output frame
    private readonly short[] _history; // the last 3 input frames, interleaved
    private double _position; // of the next output frame, in input frames after the history's first
    private bool _primed;

    public AudioResampler(int channels, int fromRate, int toRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(fromRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(toRate, 1);
        (_channels, FromRate, ToRate) = (channels, fromRate, toRate);
        _step = fromRate / (double)toRate;
        _history = new short[3 * channels];
    }

    public int FromRate { get; }

    public int ToRate { get; }

    /// <summary>The output for <paramref name="interleaved"/> (whole frames), appended to <paramref name="output"/>.</summary>
    public void Process(ReadOnlySpan<short> interleaved, List<short> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (interleaved.Length % _channels != 0)
        {
            throw new ArgumentException("Whole frames only: a multiple of the channel count.", nameof(interleaved));
        }

        if (FromRate == ToRate)
        {
            output.AddRange(interleaved);
            return;
        }

        if (interleaved.IsEmpty)
        {
            return;
        }

        var input = new short[_history.Length + interleaved.Length];
        if (!_primed)
        {
            // Before the first frame, repeat it: the output starts on the input's first sample.
            for (var c = 0; c < _channels; c++)
            {
                _history[c] = _history[_channels + c] = _history[(2 * _channels) + c] = interleaved[c];
            }

            (_position, _primed) = (3, true); // the first real frame, after the 3 repeated
        }

        _history.CopyTo(input, 0);
        interleaved.CopyTo(input.AsSpan(_history.Length));
        var frames = input.Length / _channels;
        while (_position + 2 < frames) // needs the frame before and the two after the position
        {
            var i = (int)_position;
            var t = (float)(_position - i);
            for (var c = 0; c < _channels; c++)
            {
                float p0 = input[((i - 1) * _channels) + c], p1 = input[(i * _channels) + c];
                float p2 = input[((i + 1) * _channels) + c], p3 = input[((i + 2) * _channels) + c];
                var value = p1 + (0.5f * t * (p2 - p0 + (t * ((2f * p0) - (5f * p1) + (4f * p2) - p3 + (t * ((3f * (p1 - p2)) + p3 - p0))))));
                output.Add((short)Math.Clamp(MathF.Round(value), short.MinValue, short.MaxValue));
            }

            _position += _step;
        }

        // Keep the last 3 frames; the position moves with them.
        input.AsSpan(input.Length - _history.Length).CopyTo(_history);
        _position -= frames - 3;
    }
}
