// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of MNVTEngine. Last modified 2026-12-03.
//
// What .NET in the browser cannot do itself: ECDSA signature checks (Web Crypto, which needs https or localhost).

const bytes = b64 => Uint8Array.from(atob(b64), c => c.charCodeAt(0));

export async function verify(spki, data, signature) {
    const sig = bytes(signature);
    if (sig.length !== 64) return false;
    const key = await crypto.subtle.importKey('spki', bytes(spki), { name: 'ECDSA', namedCurve: 'P-256' }, false, ['verify']);
    return crypto.subtle.verify({ name: 'ECDSA', hash: 'SHA-256' }, key, sig, bytes(data));
}

// Web Audio output (WebAudioOutput.cs). The game renders on the main thread; an AudioWorklet asks it for blocks over
// its port and plays them from a small queue on the audio thread. Without AudioWorklet (plain http, old Safari) a
// ScriptProcessorNode asks for each block on the main thread instead.
// Frames per request and frames kept queued (~170 ms at 48 kHz). The main thread renders every block between frames,
// world loading and GC pauses, all on one thread: with 43 ms queued, music had a dropout every ~80 ms (measured on a
// recording of app.borealise.com). Sound effects start up to the queue's length late.
const WORKLET_BLOCK = 2048, WORKLET_QUEUE = 8192;
const workletSource = `
class MnvtOutput extends AudioWorkletProcessor {
    constructor() {
        super();
        this.queue = []; this.offset = 0; this.queued = 0; this.asked = 0;
        this.port.onmessage = e => { this.queue.push(e.data); const frames = e.data.length / 2; this.queued += frames; this.asked = Math.max(0, this.asked - frames); };
    }
    process(inputs, outputs) {
        const [left, right] = outputs[0];
        let i = 0;
        while (i < left.length && this.queue.length) {
            const b = this.queue[0];
            for (; i < left.length && this.offset < b.length; i++, this.offset += 2) { left[i] = b[this.offset]; right[i] = b[this.offset + 1]; }
            if (this.offset >= b.length) { this.queue.shift(); this.offset = 0; }
        }
        this.queued -= i;
        left.fill(0, i); right.fill(0, i);
        while (this.queued + this.asked < ${WORKLET_QUEUE}) { this.port.postMessage(${WORKLET_BLOCK}); this.asked += ${WORKLET_BLOCK}; }
        return true;
    }
}
registerProcessor('mnvt-output', MnvtOutput);`;
let audio = null, block = null;

function render(fill, frames) {
    block = null;
    fill(frames);
    return block ?? new Float32Array(frames * 2); // nothing pushed: silence
}

function scriptProcessor(context, fill) {
    const node = context.createScriptProcessor(4096, 1, 2); // an input channel is required by Safari; 4096: see WORKLET_QUEUE
    node.onaudioprocess = e => {
        const samples = render(fill, e.outputBuffer.length);
        const left = e.outputBuffer.getChannelData(0), right = e.outputBuffer.getChannelData(1);
        for (let i = 0; i < left.length; i++) { left[i] = samples[2 * i]; right[i] = samples[2 * i + 1]; }
    };
    return node;
}

function connect(node) {
    audio.node?.disconnect();
    audio.node = node;
    node.connect(audio.context.destination);
}

export function audioOpen(fill) {
    const Context = window.AudioContext || window.webkitAudioContext;
    if (!Context) return 0;
    const context = new Context({ latencyHint: 'interactive' });
    // Browsers keep audio suspended until a gesture; iOS also needs it from a touch's own event.
    const resume = () => { if (context.state !== 'running') context.resume(); };
    const events = ['pointerup', 'touchend', 'keydown'];
    events.forEach(type => window.addEventListener(type, resume, { passive: true }));
    audio = { context, node: null, resume, events };
    if (!context.audioWorklet || typeof AudioWorkletNode === 'undefined') {
        connect(scriptProcessor(context, fill));
        return context.sampleRate;
    }

    const url = URL.createObjectURL(new Blob([workletSource], { type: 'text/javascript' }));
    context.audioWorklet.addModule(url).then(() => {
        if (audio?.context !== context) return; // closed meanwhile
        const node = new AudioWorkletNode(context, 'mnvt-output', { numberOfInputs: 0, outputChannelCount: [2] });
        node.port.onmessage = e => { const samples = render(fill, e.data); node.port.postMessage(samples, [samples.buffer]); };
        connect(node);
    }, error => {
        console.warn('AudioWorklet failed, using ScriptProcessorNode:', error);
        if (audio?.context === context) connect(scriptProcessor(context, fill));
    }).finally(() => URL.revokeObjectURL(url));
    return context.sampleRate;
}

export function audioPush(view) { block = new Float32Array(view.slice().buffer); }

export function audioClose() {
    if (!audio) return;
    audio.events.forEach(type => window.removeEventListener(type, audio.resume));
    audio.node?.disconnect();
    audio.context.close();
    audio = null;
}

export function storageKeys(prefix) {
    const keys = [];
    for (let i = 0; i < localStorage.length; i++) { const key = localStorage.key(i); if (key.startsWith(prefix)) keys.push(key); }
    return keys;
}

export function storageGet(key) { return localStorage.getItem(key) ?? ''; }

export function storageSet(key, value) {
    try { localStorage.setItem(key, value); return true; } catch { return false; }
}

export function storageRemove(key) { localStorage.removeItem(key); }

// Microphone (WebAudioCapture.cs): its own context at the rate voice chat asks for; samples wait as 16-bit chunks until
// read. getUserMedia asks the player first; until they allow it, nothing is recorded. An AudioWorklet records on the
// audio thread and posts ~43 ms chunks, which wait in the port while the page's one thread is busy (a frame, a GC
// pause); a ScriptProcessorNode runs on that thread, and every callback it missed was a gap in the player's voice.
let mic = null;
const CAPTURE_CHUNK = 2048;
const captureSource = `
class MnvtCapture extends AudioWorkletProcessor {
    constructor() { super(); this.chunk = new Int16Array(${CAPTURE_CHUNK}); this.n = 0; }
    process(inputs) {
        const input = inputs[0] && inputs[0][0];
        if (input) {
            for (let i = 0; i < input.length; i++) {
                this.chunk[this.n++] = Math.max(-1, Math.min(1, input[i])) * 32767;
                if (this.n === this.chunk.length) { this.port.postMessage(this.chunk, [this.chunk.buffer]); this.chunk = new Int16Array(${CAPTURE_CHUNK}); this.n = 0; }
            }
        }
        return true;
    }
}
registerProcessor('mnvt-capture', MnvtCapture);`;

export function captureOpen(sampleRate) {
    const Context = window.AudioContext || window.webkitAudioContext;
    if (!Context || !navigator.mediaDevices?.getUserMedia) return 0;
    let context;
    try { context = new Context({ sampleRate }); } catch { context = new Context(); }
    const state = { context, chunks: [], available: 0, recording: false, stream: null, node: null };
    const resume = () => { if (context.state !== 'running') context.resume(); };
    ['pointerup', 'touchend', 'keydown'].forEach(type => window.addEventListener(type, resume));
    state.resume = resume;
    navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, channelCount: 1 } }).then(stream => {
        if (mic !== state) { stream.getTracks().forEach(t => t.stop()); return; }
        state.stream = stream;
        const source = context.createMediaStreamSource(stream);
        const take = chunk => {
            if (!state.recording) return;
            state.chunks.push(chunk);
            state.available += chunk.length;
            while (state.available > sampleRate * 2) state.available -= state.chunks.shift().length; // keep 2 s at most
        };
        const fallback = () => {
            const node = context.createScriptProcessor(4096, 1, 1); // the largest: fewer callbacks for a busy page to miss
            node.onaudioprocess = e => {
                const input = e.inputBuffer.getChannelData(0), chunk = new Int16Array(input.length);
                for (let i = 0; i < input.length; i++) chunk[i] = Math.max(-1, Math.min(1, input[i])) * 32767;
                take(chunk);
            };
            return node;
        };
        const connect = node => {
            if (mic !== state) return;
            source.connect(node);
            node.connect(context.destination); // outputs silence; the node only runs when connected
            state.node = node;
            resume();
        };
        if (!context.audioWorklet || typeof AudioWorkletNode === 'undefined') { connect(fallback()); return; }
        const url = URL.createObjectURL(new Blob([captureSource], { type: 'text/javascript' }));
        context.audioWorklet.addModule(url).then(() => {
            URL.revokeObjectURL(url);
            const node = new AudioWorkletNode(context, 'mnvt-capture', { numberOfInputs: 1, numberOfOutputs: 1, channelCount: 1 });
            node.port.onmessage = e => take(e.data);
            connect(node);
        }, error => {
            URL.revokeObjectURL(url);
            console.warn('AudioWorklet failed for the microphone, using ScriptProcessorNode:', error);
            connect(fallback());
        });
    }, () => { state.denied = true; });
    mic = state;
    return context.sampleRate;
}

export function captureRecord(on) { if (mic) { mic.recording = on; if (on) mic.resume(); } }

export function captureAvailable() { return mic ? mic.available : 0; }

export function captureRead(view) {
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

export function captureClose() {
    if (!mic) return;
    ['pointerup', 'touchend', 'keydown'].forEach(type => window.removeEventListener(type, mic.resume));
    mic.stream?.getTracks().forEach(t => t.stop());
    mic.node?.disconnect();
    mic.context.close();
    mic = null;
}
