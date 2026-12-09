// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The frame loop: requestAnimationFrame while the tab shows, a worker's timer while it is hidden.

import hiddenTicksSource from './hidden-ticks.worker?source';
import { page } from './page';

let running = false;
let hiddenTicks: Worker | null = null;

/** Calls `frame` with the time in ms every animation frame until stopFrames. */
export function startFrames(frame: (now: number) => void): void {
    running = true;
    let last = 0; // a touch's own frame runs at performance.now(), later than the next rAF timestamp: time must not go back
    const frameNow = (now: number) => { if (running) frame(last = Math.max(last, now)); };
    page.frameNow = frameNow;
    const tick = (now: number) => { if (!running) return; frameNow(now); requestAnimationFrame(tick); };
    requestAnimationFrame(tick);
    // A hidden tab gets no requestAnimationFrame, so the game (and its network keep-alives) would stop and game servers
    // drop the player. A worker's timer is not throttled like the page's: it runs frames at 4 Hz while hidden.
    hiddenTicks = new Worker(URL.createObjectURL(new Blob([hiddenTicksSource], { type: 'text/javascript' })));
    hiddenTicks.onmessage = () => { if (document.hidden) frameNow(performance.now()); };
}

export function stopFrames(): void {
    running = false;
    hiddenTicks?.terminate();
    hiddenTicks = null;
}
