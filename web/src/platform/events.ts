// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The event queue: three Int32 words an event (WebEvents.cs: kind, then two values), drained once per frame.

import { gamepadWords } from './gamepad';
import { page } from './page';
import { safeInsets } from './window';

const headerWords = 10; // WebEvents.HeaderWords

let queue: number[] = [];

/** Engine key index by KeyboardEvent.code (or .key, for soft keyboards that leave code empty). */
export const keys = new Map<string, number>();

export const push = (...words: number[]) => { queue.push(...words); };

/** Header [count, framebuffer w, h, css w, h, fullscreen, safe left, top, right, bottom], then count events of 3 words; returns the words written. */
export function drain(view: MemoryView): number {
    push(...gamepadWords());
    const { canvas } = page;
    const dpr = window.devicePixelRatio || 1, w = canvas.clientWidth, h = canvas.clientHeight;
    const max = Math.floor((view.length / 4 - headerWords) / 3);
    const count = Math.min(max, queue.length / 3);
    const words = new Int32Array(headerWords + count * 3);
    words.set([count, Math.round(w * dpr), Math.round(h * dpr), w, h, document.fullscreenElement === canvas ? 1 : 0, ...safeInsets(w, h)]);
    words.set(queue.slice(0, count * 3), headerWords);
    queue = queue.slice(count * 3);
    view.set(new Uint8Array(words.buffer));
    return words.length;
}
