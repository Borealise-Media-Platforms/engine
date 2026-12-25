// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Holds the mouse for a view it turns (pointer lock). Browsers allow it only after a click, and Escape ends it: the game gets
// that Escape too, which the browser keeps for itself.

import { keys, push } from './events';
import { page } from './page';

let wanted = false, letGo = false;

export const mouseHeld = (): boolean => document.pointerLockElement === page.canvas;

/** Asks for it when the game wants it. Refused outside a gesture and for a second after an Escape: the next click asks again. */
export function tryHold(): void {
    if (!wanted || mouseHeld()) return;
    const asked = page.canvas.requestPointerLock?.() as Promise<void> | undefined;
    asked?.catch?.(() => {});
}

export function holdMouse(on: boolean): void {
    wanted = on;
    if (on) tryHold();
    else if (mouseHeld()) { letGo = true; document.exitPointerLock(); }
}

export function hookMouse(): void {
    document.addEventListener('pointerlockchange', () => {
        if (mouseHeld()) { if (!wanted) document.exitPointerLock(); return; }
        const escape = keys.get('Escape');
        if (!letGo && wanted && document.hasFocus() && escape !== undefined) push(1, escape, 0, 2, escape, 0);
        letGo = false;
    });
    document.addEventListener('mousemove', e => {
        if (mouseHeld()) push(14, Math.round(e.movementX * 64), Math.round(e.movementY * 64));
    });
}
