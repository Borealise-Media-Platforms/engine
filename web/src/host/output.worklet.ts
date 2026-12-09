// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The speakers' AudioWorklet, bundled into a string: it asks the page for blocks over its port and plays them from a
// queue on the audio thread, so a busy page delays the sound instead of cutting it.

import { OUTPUT_BLOCK, OUTPUT_QUEUE } from './audio-sizes';

class MnvtOutput extends AudioWorkletProcessor {
    private queue: Float32Array[] = [];
    private offset = 0;
    private queued = 0;
    private asked = 0;

    constructor() {
        super();
        this.port.onmessage = (e: MessageEvent<Float32Array>) => {
            this.queue.push(e.data);
            const frames = e.data.length / 2;
            this.queued += frames;
            this.asked = Math.max(0, this.asked - frames);
        };
    }

    process(_inputs: Float32Array[][], outputs: Float32Array[][]): boolean {
        const [left, right] = outputs[0];
        let i = 0;
        while (i < left.length && this.queue.length) {
            const b = this.queue[0];
            for (; i < left.length && this.offset < b.length; i++, this.offset += 2) { left[i] = b[this.offset]; right[i] = b[this.offset + 1]; }
            if (this.offset >= b.length) { this.queue.shift(); this.offset = 0; }
        }

        this.queued -= i;
        left.fill(0, i);
        right.fill(0, i);
        while (this.queued + this.asked < OUTPUT_QUEUE) { this.port.postMessage(OUTPUT_BLOCK); this.asked += OUTPUT_BLOCK; }
        return true;
    }
}

registerProcessor('mnvt-output', MnvtOutput);
