// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// What the scripts use beyond lib.dom: Safari's prefixed AudioContext, the AudioWorklet scope (worklets are bundled
// from their own files into strings, but type-checked with the rest), and the .NET runtime's memory views.

interface Window {
    webkitAudioContext?: typeof AudioContext;
}

/** A Span or ArraySegment that .NET's [JSImport] passes as JSType.MemoryView: valid only during the call. */
interface MemoryView {
    readonly length: number;
    /** A copy of the bytes, safe to keep after the call. */
    slice(): Uint8Array;
    /** Copies `source` into the .NET memory. */
    set(source: ArrayLike<number>): void;
}

declare abstract class AudioWorkletProcessor {
    readonly port: MessagePort;
    abstract process(inputs: Float32Array[][], outputs: Float32Array[][], parameters: Record<string, Float32Array>): boolean;
}

declare function registerProcessor(name: string, processor: new () => AudioWorkletProcessor): void;

/** A worklet or worker module, bundled on its own: its code as a string (web/bundler.mjs). */
declare module '*?source' {
    const source: string;
    export default source;
}
