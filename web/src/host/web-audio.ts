// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Browsers keep audio suspended until a gesture; iOS also needs the resume from a touch's own event. A phone call, a
// locked screen or another app interrupts it (Safari's "interrupted" state), and it is up to the page to go on after.

const gestures = ['pointerup', 'touchend', 'keydown'];

/** How long after the page is back its sound is looked at: Safari can say "running" while the clock stands. */
const REVIVE_MS = 700;

/** Resumes `context` on every gesture from now on, and when the page is back in front; returns what stops it. */
export function resumeOnGestures(context: AudioContext): { resume: () => void; stop: () => void } {
    const resume = () => { if (context.state !== 'running') context.resume().catch(() => {}); }; // refused: the next gesture asks again
    let unlocked = false; // before the first gesture a browser only refuses, and says so in the console
    const gesture = () => { unlocked = true; resume(); };
    const back = () => {
        if (document.hidden || !unlocked) return;
        resume();
        const before = context.currentTime;
        setTimeout(() => {
            if (document.hidden || context.state !== 'running' || context.currentTime !== before) return;
            context.suspend().then(() => context.resume()).catch(() => {});
        }, REVIVE_MS);
    };
    gestures.forEach(type => window.addEventListener(type, gesture, { passive: true }));
    document.addEventListener('visibilitychange', back);
    window.addEventListener('pageshow', back);
    return {
        resume,
        stop: () => {
            gestures.forEach(type => window.removeEventListener(type, gesture));
            document.removeEventListener('visibilitychange', back);
            window.removeEventListener('pageshow', back);
        },
    };
}

/**
 * Tells Safari what the page's sound is for: as "playback" the iPhone's silent switch no longer mutes the music, which
 * is what a player of a music game takes for a broken game. The microphone needs "play-and-record" while it is open.
 */
export function audioFor(type: 'playback' | 'play-and-record'): void {
    const session = (navigator as { audioSession?: { type: string } }).audioSession;
    if (session) try { session.type = type; } catch { /* a type this Safari does not know: it keeps its own */ }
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
