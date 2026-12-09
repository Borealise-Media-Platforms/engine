// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The microphone's AudioWorklet, bundled into a string: it records on the audio thread and posts chunks of 16-bit
// samples, which wait in the port while the page's one thread is busy (a frame, a GC pause). A ScriptProcessorNode
// runs on that thread, and every callback it missed was a gap in the player's voice.

import { CAPTURE_CHUNK } from './audio-sizes';

class BrlsCapture extends AudioWorkletProcessor {
    private chunk = new Int16Array(CAPTURE_CHUNK);
    private n = 0;

    process(inputs: Float32Array[][]): boolean {
        const input = inputs[0]?.[0];
        if (input) {
            for (let i = 0; i < input.length; i++) {
                this.chunk[this.n++] = Math.max(-1, Math.min(1, input[i])) * 32767;
                if (this.n === this.chunk.length) {
                    this.port.postMessage(this.chunk, [this.chunk.buffer]);
                    this.chunk = new Int16Array(CAPTURE_CHUNK);
                    this.n = 0;
                }
            }
        }

        return true;
    }
}

registerProcessor('brls-capture', BrlsCapture);
