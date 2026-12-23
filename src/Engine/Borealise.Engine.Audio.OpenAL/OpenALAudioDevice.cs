// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-23.

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Silk.NET.OpenAL;

namespace Borealise.Engine.Audio.OpenAL;

/// <summary>
/// The OpenAL Soft backend: the engine's <see cref="MixingAudioDevice"/> playing through an <see cref="OpenALAudioOutput"/>
/// (the system's default; <see cref="IAudioDevice.UseOutput"/> picks another of <see cref="OpenALOutputSource"/>), with
/// its microphones (<see cref="OpenALCaptureSource"/>).
/// </summary>
public static class OpenALAudioDevice
{
    /// <exception cref="InvalidOperationException">No output device, or OpenAL Soft could not be loaded.</exception>
    public static IAudioDevice Create(ILogger logger) =>
        new MixingAudioDevice(OpenALAudioOutput.Open(logger)) { Capture = OpenALCaptureSource.TryCreate(logger), Outputs = new OpenALOutputSource(logger) };
}

/// <summary>
/// OpenAL Soft as a plain output: one source fed with the engine's mixed stereo through a queue of buffers, refilled
/// by a render thread. Mixing, effects, panning and attenuation happen in <see cref="MixingAudioDevice"/>.
/// </summary>
public sealed unsafe partial class OpenALAudioOutput : IAudioOutput
{
    private const int Buffers = 4;
    private const int BufferFrames = 512; // 4 x 512 frames: about 43 ms queued at 48 kHz
    private const GetContextInteger Connected = (GetContextInteger)0x313; // ALC_CONNECTED
    private static readonly TimeSpan ReopenInterval = TimeSpan.FromSeconds(1);

    private readonly ALContext _alc;
    private readonly AL _al;
    private readonly ILogger _logger;
    private readonly uint _source;
    private readonly uint[] _buffers;
    private readonly delegate* unmanaged[Cdecl]<Device*, byte*, int*, byte> _reopen; // alcReopenDeviceSOFT; null without it
    private Device* _device;
    private Context* _context;
    private Thread? _thread;
    private volatile bool _running;

    private OpenALAudioOutput(ALContext alc, AL al, Device* device, Context* context, ILogger logger)
    {
        (_alc, _al, _logger) = (alc, al, logger);
        _device = device;
        _context = context;
        Name = alc.GetContextProperty(device, GetContextString.DeviceSpecifier) ?? "OpenAL";
        _reopen = (delegate* unmanaged[Cdecl]<Device*, byte*, int*, byte>)alc.GetProcAddress(device, "alcReopenDeviceSOFT");
        _source = al.GenSource();
        _buffers = al.GenBuffers(Buffers);
        al.SetSourceProperty(_source, SourceBoolean.SourceRelative, true);
    }

    public string Name { get; }

    public int SampleRate => 48000;

    /// <param name="logger">Where the output logs.</param>
    /// <param name="device">A playback device's name (<see cref="OpenALOutputSource.Devices"/>); null or empty is the system's default.</param>
    /// <exception cref="InvalidOperationException">No such output device, or OpenAL Soft could not be loaded.</exception>
    public static OpenALAudioOutput Open(ILogger logger, string? device = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ALContext alc;
        AL al;
        try
        {
            alc = ALContext.GetApi(soft: true);
            al = AL.GetApi(soft: true);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DllNotFoundException or EntryPointNotFoundException)
        {
            throw new InvalidOperationException($"OpenAL Soft (soft_oal.dll) could not be loaded: {ex.Message}", ex);
        }

        var opened = alc.OpenDevice(device ?? "");
        if (opened == null)
        {
            al.Dispose();
            alc.Dispose();
            throw new InvalidOperationException(string.IsNullOrEmpty(device) ? "No audio output device is available." : $"The audio output '{device}' cannot be opened.");
        }

        var context = alc.CreateContext(opened, null);
        if (context == null || !alc.MakeContextCurrent(context))
        {
            alc.CloseDevice(opened);
            al.Dispose();
            alc.Dispose();
            throw new InvalidOperationException("Could not create an OpenAL context.");
        }

        var output = new OpenALAudioOutput(alc, al, opened, context, logger);
        LogOpened(logger, output.Name);
        return output;
    }

    public void Start(AudioRenderCallback render)
    {
        ArgumentNullException.ThrowIfNull(render);
        ObjectDisposedException.ThrowIf(_device == null, this);
        _running = true;
        _thread = new Thread(() => Run(render)) { Name = "Audio output", IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        if (_device == null)
        {
            return;
        }

        _running = false;
        _thread?.Join(1000);
        _al.SourceStop(_source);
        _al.DeleteSource(_source);
        _al.DeleteBuffers(_buffers);
        _alc.MakeContextCurrent(null);
        _alc.DestroyContext(_context);
        _alc.CloseDevice(_device);
        _context = null;
        _device = null;
        _al.Dispose();
        _alc.Dispose();
    }

    private void Run(AudioRenderCallback render)
    {
        var mix = new float[BufferFrames * 2];
        var pcm = new short[BufferFrames * 2];
        try
        {
            foreach (var buffer in _buffers)
            {
                Fill(buffer, render, mix, pcm);
            }

            fixed (uint* all = _buffers)
            {
                _al.SourceQueueBuffers(_source, Buffers, all);
            }

            _al.SourcePlay(_source);
            while (_running)
            {
                _al.GetSourceProperty(_source, GetSourceInteger.BuffersProcessed, out var processed);
                if (processed == 0)
                {
                    Thread.Sleep(5); // a buffer lasts 10 ms and four are queued
                    continue;
                }

                for (var i = 0; i < processed; i++)
                {
                    uint buffer;
                    _al.SourceUnqueueBuffers(_source, 1, &buffer);
                    Fill(buffer, render, mix, pcm);
                    _al.SourceQueueBuffers(_source, 1, &buffer);
                }

                _al.GetSourceProperty(_source, GetSourceInteger.SourceState, out var state);
                if ((SourceState)state != SourceState.Playing)
                {
                    // A lost device stops the source and takes every buffer at once: playing on would spin.
                    if (IsConnected())
                    {
                        LogUnderrun(_logger);
                    }
                    else if (!WaitForDevice(render, mix))
                    {
                        return;
                    }

                    _al.SourcePlay(_source); // the queue ran dry (the thread was starved): restart
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A failure in the mixer or the device ends the sound, not the game; it is logged once.
            LogOutputFailed(_logger, ex);
        }
    }

    private bool IsConnected()
    {
        var connected = 1; // an OpenAL that does not know the question leaves it
        _alc.GetContextProperty(_device, Connected, 1, &connected);
        return connected != 0;
    }

    /// <summary>
    /// The device is gone (headphones unplugged): moves to the system's default, trying until there is one. Meanwhile
    /// the mix runs on in real time, unheard, so sounds end when they should. False when the output is closed first.
    /// </summary>
    private bool WaitForDevice(AudioRenderCallback render, float[] mix)
    {
        LogDeviceLost(_logger, Name);
        var clock = Stopwatch.StartNew();
        var nextTry = TimeSpan.Zero;
        long frames = 0;
        while (_running)
        {
            if (clock.Elapsed >= nextTry)
            {
                // It says yes to a device it opened but could not start (another program holds it): lost again at once.
                if (_reopen != null && _reopen(_device, null, null) != 0 && IsConnected())
                {
                    LogDeviceReopened(_logger);
                    return true;
                }

                nextTry = clock.Elapsed + ReopenInterval;
            }

            var due = (long)(clock.Elapsed.TotalSeconds * SampleRate);
            frames = Math.Max(frames, due - SampleRate); // a computer that slept is not owed hours of sound
            for (; frames < due; frames += BufferFrames)
            {
                render(mix);
            }

            Thread.Sleep(5);
        }

        return false;
    }

    private void Fill(uint buffer, AudioRenderCallback render, float[] mix, short[] pcm)
    {
        render(mix);
        for (var i = 0; i < mix.Length; i++)
        {
            pcm[i] = (short)(mix[i] * short.MaxValue);
        }

        fixed (short* samples = pcm)
        {
            _al.BufferData(buffer, BufferFormat.Stereo16, samples, pcm.Length * sizeof(short), SampleRate);
        }
    }

    [LoggerMessage(EventId = 2500, Level = LogLevel.Information, Message = "Audio device opened: {Device}")]
    private static partial void LogOpened(ILogger logger, string device);

    [LoggerMessage(EventId = 2501, Level = LogLevel.Debug, Message = "Audio output underrun: the mixer did not keep up; playback restarted")]
    private static partial void LogUnderrun(ILogger logger);

    [LoggerMessage(EventId = 2502, Level = LogLevel.Error, Message = "Audio output stopped")]
    private static partial void LogOutputFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2505, Level = LogLevel.Warning, Message = "Audio device lost: {Device}; looking for another")]
    private static partial void LogDeviceLost(ILogger logger, string device);

    [LoggerMessage(EventId = 2506, Level = LogLevel.Information, Message = "Audio plays again, on the system's default device")]
    private static partial void LogDeviceReopened(ILogger logger);
}
