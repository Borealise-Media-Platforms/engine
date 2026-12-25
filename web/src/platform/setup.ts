// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Hooks the canvas and the page: keyboard, pointer, wheel and paste events become queued words (events.ts).

import { keys, push } from './events';
import { hookMouse, mouseHeld, tryHold } from './mouse';
import { page } from './page';
import { createTextInput, syncKeyboard } from './text-input';

/** Mouse button as the engine numbers them: left 0, right 1, middle 2; -1 for others. */
const button = (b: number) => b === 0 ? 0 : b === 2 ? 1 : b === 1 ? 2 : -1;

/** Keys the browser keeps: reload, fullscreen, developer tools, and Ctrl/Cmd shortcuts (copy and paste). */
const gameKey = (e: KeyboardEvent) => !e.ctrlKey && !e.metaKey && !['F5', 'F11', 'F12'].includes(e.code);

/** Hooks the canvas named `canvasId`; `keyCodes[i]` is the KeyboardEvent.code of engine key i. False without it. */
export function hookPage(canvasId: string, keyCodes: string[]): boolean {
    const canvas = document.getElementById(canvasId) as HTMLCanvasElement | null;
    if (!canvas) return false;
    page.canvas = canvas;
    page.textInput = createTextInput();
    keyCodes.forEach((code, i) => { if (code) keys.set(code, i); });
    window.addEventListener('keydown', e => {
        const key = keys.get(e.code || e.key); // soft keyboards often leave code empty: Backspace and Enter still match by key
        if (key !== undefined) push(1, key, 0);
        if (e.key.length === 1 && !e.ctrlKey && !e.metaKey) push(3, e.key.codePointAt(0)!, 0);
        if (gameKey(e)) e.preventDefault(); // no page scrolling or focus moves
    });
    window.addEventListener('keyup', e => { const key = keys.get(e.code || e.key); if (key !== undefined) push(2, key, 0); });
    window.addEventListener('blur', () => push(8, 0, 0));
    window.addEventListener('paste', e => { page.pasted = e.clipboardData ? e.clipboardData.getData('text') : null; });
    hookPointer(canvas);
    hookMouse();
    hookBack();
    // Safari on iOS ignores user-scalable=no: its own pinch and double-tap zoom are stopped here.
    ['gesturestart', 'gesturechange', 'dblclick'].forEach(type => document.addEventListener(type, e => e.preventDefault(), { passive: false }));
    canvas.addEventListener('wheel', e => {
        // One notch is 1, as on the desktop; up is positive.
        const scale = e.deltaMode === 1 ? 1 / 3 : e.deltaMode === 2 ? 1 : 1 / 100;
        push(7, Math.round(-e.deltaX * scale * 1000), Math.round(-e.deltaY * scale * 1000));
        e.preventDefault();
    }, { passive: false });
    return true;
}

/**
 * The browser's back button (or the swipe from the edge) is Escape to the game, not the way out of it: one entry of the
 * page's own sits on top of its history to be taken instead. Browsers skip entries made without a gesture, so it is made
 * on one; a second back with no touch in between leaves, so nobody is held.
 */
function hookBack(): void {
    const guard = () => { if ((history.state as { brls?: boolean } | null)?.brls !== true) history.pushState({ brls: true }, ''); };
    ['pointerup', 'touchend', 'keydown'].forEach(type => window.addEventListener(type, guard, { passive: true }));
    window.addEventListener('popstate', () => {
        const escape = keys.get('Escape');
        if (escape !== undefined && (history.state as { brls?: boolean } | null)?.brls !== true) push(1, escape, 0, 2, escape, 0);
    });
}

function hookPointer(canvas: HTMLCanvasElement): void {
    // Positions in CSS pixels, times 64: sub-pixel precision in whole words.
    const at = (e: PointerEvent) => {
        if (mouseHeld()) return; // it has no place then, only movement (mouse.ts)
        const r = canvas.getBoundingClientRect();
        push(6, Math.round((e.clientX - r.left) * 64), Math.round((e.clientY - r.top) * 64));
    };
    // Every finger on its own, by a small number (browsers give any); the first one is the mouse too, below.
    const fingers: number[] = [];
    const finger = (e: PointerEvent, down: boolean) => {
        if (e.pointerType === 'mouse') return;
        let n = fingers.indexOf(e.pointerId);
        if (n < 0) {
            if (e.type !== 'pointerdown') return;
            n = fingers.indexOf(-1);
            if (n < 0) n = fingers.length;
            fingers[n] = e.pointerId;
        }
        const r = canvas.getBoundingClientRect();
        const word = (v: number) => Math.max(0, Math.min(65535, Math.round(v * 8)));
        push(13, n * 2 + (down ? 1 : 0), (word(e.clientX - r.left) << 16) | word(e.clientY - r.top));
        if (!down) fingers[n] = -1;
    };
    canvas.addEventListener('pointerdown', e => {
        finger(e, true);
        if (!mouseHeld()) canvas.setPointerCapture(e.pointerId); // refused while the mouse is held
        if (!e.isPrimary) return;
        if (e.pointerType === 'mouse') tryHold();
        at(e);
        const b = button(e.button);
        if (b >= 0) push(4, b, e.pointerType === 'mouse' ? 0 : 1); // a finger or a pen: the game tells it from a mouse
        canvas.focus();
    });
    const up = (e: PointerEvent) => {
        finger(e, false);
        if (!e.isPrimary) return;
        at(e);
        if (e.type === 'pointerup' && e.pointerType !== 'mouse') syncKeyboard();
        const b = button(e.button);
        if (b >= 0) push(5, b, 0);
    };
    canvas.addEventListener('pointerup', up);
    canvas.addEventListener('pointercancel', up); // a touch the browser took over (a system gesture) is released too
    canvas.addEventListener('pointermove', e => { finger(e, true); if (e.isPrimary) at(e); });
    canvas.addEventListener('touchend', syncKeyboard);
    canvas.addEventListener('mousedown', e => e.preventDefault()); // the mouse event a tap emulates would focus the canvas and close the keyboard; pointerdown focuses it
    canvas.addEventListener('contextmenu', e => e.preventDefault());
}
