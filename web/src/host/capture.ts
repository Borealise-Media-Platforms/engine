// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The microphone (WebAudioCapture.cs): its own context at the rate voice chat asks for, recorded by an AudioWorklet
// (capture.worklet.ts) or, without one, a ScriptProcessorNode of the largest size, so a busy page misses fewer of its
// callbacks. Samples wait as 16-bit chunks until read, 2 s at most. getUserMedia asks the player first; until they
// allow it, nothing is recorded.

import captureSource from './capture.worklet?source';
import { addWorklet, audioFor, newAudioContext, resumeOnGestures } from './web-audio';

interface Microphone {
    context: AudioContext;
    chunks: Int16Array[];
    available: number;
    recording: boolean;
    stream: MediaStream | null;
    node: AudioNode | null;
    resume: () => void;
    stop: () => void;
}

let mic: Microphone | null = null;

/** Opens the default microphone; returns the rate it records at, 0 when the browser cannot record. */
export function captureOpen(sampleRate: number): number {
    if (!navigator.mediaDevices?.getUserMedia) return 0;
    const context = newAudioContext({ sampleRate });
    if (!context) return 0;
    const gestures = resumeOnGestures(context);
    const state: Microphone = { context, chunks: [], available: 0, recording: false, stream: null, node: null, ...gestures };
    mic = state;
    void record(state, sampleRate);
    return context.sampleRate;
}

async function record(state: Microphone, sampleRate: number): Promise<void> {
    let stream: MediaStream;
    audioFor('play-and-record');
    try {
        stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, channelCount: 1 } });
    } catch {
        audioFor('playback');
        return; // the player said no (or there is no microphone): voice chat records silence
    }

    if (mic !== state) {
        stream.getTracks().forEach(track => track.stop());
        return;
    }

    state.stream = stream;
    const take = (chunk: Int16Array) => {
        if (!state.recording) return;
        state.chunks.push(chunk);
        state.available += chunk.length;
        while (state.available > sampleRate * 2) state.available -= state.chunks.shift()!.length; // keep 2 s at most
    };

    let node: AudioNode;
    if (await addWorklet(state.context, captureSource)) {
        const worklet = new AudioWorkletNode(state.context, 'brls-capture', { numberOfInputs: 1, numberOfOutputs: 1, channelCount: 1 });
        worklet.port.onmessage = (e: MessageEvent<Int16Array>) => take(e.data);
        node = worklet;
    } else {
        node = scriptRecorder(state.context, take);
    }

    if (mic !== state) return; // closed while the worklet loaded
    state.context.createMediaStreamSource(stream).connect(node);
    node.connect(state.context.destination); // outputs silence; the node only runs when connected
    state.node = node;
    state.resume();
}

function scriptRecorder(context: AudioContext, take: (chunk: Int16Array) => void): AudioNode {
    const node = context.createScriptProcessor(4096, 1, 1);
    node.onaudioprocess = e => {
        const input = e.inputBuffer.getChannelData(0), chunk = new Int16Array(input.length);
        for (let i = 0; i < input.length; i++) chunk[i] = Math.max(-1, Math.min(1, input[i])) * 32767;
        take(chunk);
    };
    return node;
}

export function captureRecord(on: boolean): void {
    if (!mic) return;
    mic.recording = on;
    if (on) mic.resume();
}

export function captureAvailable(): number { return mic ? mic.available : 0; }

/** Moves up to the view's length of samples (16-bit) into it; returns how many. */
export function captureRead(view: MemoryView): number {
    if (!mic) return 0;
    const out = new Int16Array(view.length / 2);
    let n = 0;
    while (n < out.length && mic.chunks.length) {
        const chunk = mic.chunks[0], take = Math.min(chunk.length, out.length - n);
        out.set(chunk.subarray(0, take), n);
        n += take;
        if (take === chunk.length) mic.chunks.shift(); else mic.chunks[0] = chunk.subarray(take);
    }

    mic.available -= n;
    view.set(new Uint8Array(out.buffer, 0, n * 2));
    return n;
}

export function captureClose(): void {
    if (!mic) return;
    mic.stop();
    mic.stream?.getTracks().forEach(track => track.stop());
    mic.node?.disconnect();
    void mic.context.close();
    mic = null;
    audioFor('playback');
}
