// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Web Audio output (WebAudioOutput.cs). The game mixes on the page's thread; an AudioWorklet asks it for blocks over its
// port and plays them from a queue on the audio thread (output.worklet.ts). Without AudioWorklet (plain http, old
// Safari) a ScriptProcessorNode asks for each block on the page's thread instead.

import outputSource from './output.worklet?source';
import { addWorklet, audioFor, newAudioContext, resumeOnGestures } from './web-audio';

interface Output {
    context: AudioContext;
    node: AudioNode | null;
    stop: () => void;
}

/** Asks the game to mix `frames` stereo frames; it answers with audioPush during the call. */
type Fill = (frames: number) => void;

let audio: Output | null = null;
let block: Float32Array | null = null;

/** What the game pushed for `frames`, or silence when it pushed nothing. */
function render(fill: Fill, frames: number): Float32Array {
    block = null;
    fill(frames);
    return (block as Float32Array | null) ?? new Float32Array(frames * 2);
}

function scriptProcessor(context: AudioContext, fill: Fill): AudioNode {
    const node = context.createScriptProcessor(4096, 1, 2); // an input channel is required by Safari; 4096: see OUTPUT_QUEUE
    node.onaudioprocess = e => {
        const samples = render(fill, e.outputBuffer.length);
        const left = e.outputBuffer.getChannelData(0), right = e.outputBuffer.getChannelData(1);
        for (let i = 0; i < left.length; i++) { left[i] = samples[2 * i]; right[i] = samples[2 * i + 1]; }
    };
    return node;
}

function connect(output: Output, node: AudioNode): void {
    output.node?.disconnect();
    output.node = node;
    node.connect(output.context.destination);
}

/** Opens the speakers; returns their sample rate, 0 without Web Audio. */
export function audioOpen(fill: Fill): number {
    audioFor('playback');
    const context = newAudioContext({ latencyHint: 'interactive' });
    if (!context) return 0;
    const output: Output = { context, node: null, stop: resumeOnGestures(context).stop };
    audio = output;
    void addWorklet(context, outputSource).then(worklet => {
        if (audio !== output) return; // closed meanwhile
        if (!worklet) {
            connect(output, scriptProcessor(context, fill));
            return;
        }

        const node = new AudioWorkletNode(context, 'brls-output', { numberOfInputs: 0, outputChannelCount: [2] });
        node.port.onmessage = (e: MessageEvent<number>) => { const samples = render(fill, e.data); node.port.postMessage(samples, [samples.buffer]); };
        connect(output, node);
    });
    return context.sampleRate;
}

/** The block the game mixed, interleaved stereo floats; called from inside `fill`. */
export function audioPush(view: MemoryView): void { block = new Float32Array(view.slice().buffer); }

/** False until the browser lets the page sound: after the first touch, click or key. */
export function audioRunning(): boolean { return audio?.context.state === 'running'; }

export function audioClose(): void {
    if (!audio) return;
    audio.stop();
    audio.node?.disconnect();
    void audio.context.close();
    audio = null;
}
