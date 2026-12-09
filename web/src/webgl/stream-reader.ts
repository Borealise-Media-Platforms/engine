// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Reads the command stream: Int32 words, floats as their bits, byte data padded to whole words.

export class StreamReader {
    readonly words: Int32Array;
    private readonly floats: Float32Array;
    private readonly bytes: Uint8Array;
    at = 0;

    constructor(bytes: Uint8Array) {
        this.bytes = bytes;
        this.words = new Int32Array(bytes.buffer, 0, bytes.length >> 2);
        this.floats = new Float32Array(bytes.buffer, 0, bytes.length >> 2);
    }

    get done(): boolean { return this.at >= this.words.length; }

    next(): number { return this.words[this.at++]; }

    nextF(): number { return this.floats[this.at++]; }

    /** `n` bytes, then the stream continues at the next whole word. */
    data(n: number): Uint8Array {
        const d = this.bytes.subarray(this.at * 4, this.at * 4 + n);
        this.at += (n + 3) >> 2;
        return d;
    }
}
