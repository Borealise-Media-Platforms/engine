// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-04.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.Extensions.Logging;
using Borealise.Engine.Audio;

namespace Borealise.Engine.WebHost;

/// <summary>
/// The browser's speakers: an AudioWorklet asks for each block over its port and the mixer renders it on the page's one
/// thread, so there are no locking questions; the worklet plays from a ~170 ms queue on the audio thread. Where there is
/// no AudioWorklet (plain http, old Safari) a <c>ScriptProcessorNode</c> asks instead. The context starts suspended and
/// resumes on the first touch, click or key press.
/// </summary>
internal sealed partial class WebAudioOutput : IAudioOutput
{
    private float[] _block = [];
    private AudioRenderCallback? _render;

    public string Name => "Web Audio";

    public int SampleRate { get; private set; }

    /// <exception cref="InvalidOperationException">The browser has no Web Audio; the game runs silently.</exception>
    public static IAudioDevice CreateDevice(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        return new MixingAudioDevice(new WebAudioOutput()) { Capture = WebAudioCapture.Source };
    }

    private WebAudioOutput()
    {
        SampleRate = Open(Fill);
        if (SampleRate <= 0)
        {
            throw new InvalidOperationException("This browser has no Web Audio.");
        }
    }

    public void Start(AudioRenderCallback render) => _render = render;

    public void Dispose()
    {
        _render = null;
        Close();
    }

    private void Fill(int frames)
    {
        if (_render is null)
        {
            return; // stays silent until the mixer starts
        }

        if (_block.Length != frames * 2)
        {
            _block = new float[frames * 2];
        }

        _block.AsSpan().Clear();
        _render(_block);
        Push(MemoryMarshal.AsBytes(_block.AsSpan()));
    }

    /// <summary>Creates the context; returns its sample rate (0: no Web Audio). <paramref name="fill"/> is called per block.</summary>
    [JSImport("host.audioOpen", "mnvt-host")]
    private static partial int Open([JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> fill);

    /// <summary>The block being filled: interleaved stereo float samples, valid for this call only.</summary>
    [JSImport("host.audioPush", "mnvt-host")]
    private static partial void Push([JSMarshalAs<JSType.MemoryView>] Span<byte> samples);

    [JSImport("host.audioClose", "mnvt-host")]
    private static partial void Close();
}
