// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The page as the game's window: title, fullscreen, size, touch screen, clipboard and leaving for another page.

import { page } from './page';

export function setTitle(title: string): void { document.title = title; }

export function setFullscreen(on: boolean): void {
    const { canvas } = page;
    if (on && document.fullscreenElement !== canvas) canvas.requestFullscreen?.().catch(() => {}); // refused outside a user gesture
    if (!on && document.fullscreenElement) void document.exitFullscreen();
}

export function setSize(w: number, h: number): void {
    page.canvas.style.width = w + 'px';
    page.canvas.style.height = h + 'px';
}

/** The first scene runs: the page's start screen (index.html) goes, once a frame of the game is behind it. */
export function started(): void {
    requestAnimationFrame(() => requestAnimationFrame(() => {
        const status = document.getElementById('brls-status')!;
        status.classList.add('leaving');
        setTimeout(() => { status.hidden = true; status.classList.remove('leaving'); }, 250);
    }));
}

/** A phone or a tablet: the game shows its touch controls. */
export function touchScreen(): boolean { return matchMedia('(pointer: coarse)').matches; }

/** The last text pasted into the page (the browser lets a page read the clipboard only from a paste). */
export function clipboard(): string | null { return page.pasted; }

/** Opens `url` in a new tab so the game keeps running; in this tab when the browser blocks that (C# checked it is http or https). */
export function openUrl(url: string): void {
    const tab = window.open(url, '_blank');
    if (tab) tab.opener = null;
    else location.assign(url);
}

export function setClipboard(text: string): void {
    page.pasted = text;
    navigator.clipboard?.writeText(text).catch(() => {});
}
