// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Browsers keep audio suspended until a gesture; iOS also needs the resume from a touch's own event.

const gestures = ['pointerup', 'touchend', 'keydown'];

/** Resumes `context` on every gesture from now on; returns what stops it. */
export function resumeOnGestures(context: AudioContext): { resume: () => void; stop: () => void } {
    const resume = () => { if (context.state !== 'running') void context.resume(); };
    gestures.forEach(type => window.addEventListener(type, resume, { passive: true }));
    return { resume, stop: () => gestures.forEach(type => window.removeEventListener(type, resume)) };
}

/** A new AudioContext, Safari's prefixed one if that is all there is; null without Web Audio. */
export function newAudioContext(options: AudioContextOptions): AudioContext | null {
    const Context = window.AudioContext ?? window.webkitAudioContext;
    if (!Context) return null;
    try { return new Context(options); } catch { return new Context(); } // a sample rate the browser refuses: its own
}

/** Loads a worklet bundled into a string; resolves false when the browser cannot. */
export async function addWorklet(context: AudioContext, source: string): Promise<boolean> {
    if (!context.audioWorklet || typeof AudioWorkletNode === 'undefined') return false; // plain http, old Safari
    const url = URL.createObjectURL(new Blob([source], { type: 'text/javascript' }));
    try {
        await context.audioWorklet.addModule(url);
        return true;
    } catch (error) {
        console.warn('AudioWorklet failed, using ScriptProcessorNode:', error);
        return false;
    } finally {
        URL.revokeObjectURL(url);
    }
}
