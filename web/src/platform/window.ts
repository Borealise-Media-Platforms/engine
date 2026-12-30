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

let insets = [0, 0, 0, 0], insetsFor = '';

/** What a phone's camera and corners take from the page (left, top, right, bottom), asked again when the page changed its size or was turned. */
export function safeInsets(width: number, height: number): number[] {
    const now = `${width} ${height} ${screen.orientation?.angle ?? 0}`; // turned by half a circle only the angle differs
    if (now !== insetsFor) {
        insetsFor = now;
        const probe = document.createElement('div');
        probe.style.cssText = 'position:fixed;visibility:hidden;padding:env(safe-area-inset-top) env(safe-area-inset-right) env(safe-area-inset-bottom) env(safe-area-inset-left)';
        document.body.appendChild(probe);
        const style = getComputedStyle(probe);
        insets = [style.paddingLeft, style.paddingTop, style.paddingRight, style.paddingBottom].map(side => Math.ceil(parseFloat(side) || 0));
        probe.remove();
    }
    return insets;
}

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
    if (navigator.clipboard) navigator.clipboard.writeText(text).catch(() => copyByHand(text));
    else copyByHand(text);
}

/** The old way, for the browsers inside other apps that have no clipboard or refuse it: a selected field and "copy". */
function copyByHand(text: string): void {
    const field = document.createElement('textarea');
    const focused = document.activeElement as HTMLElement | null;
    field.value = text;
    field.readOnly = true; // no keyboard
    field.style.cssText = 'position:fixed;left:0;top:0;opacity:0;font-size:16px';
    document.body.appendChild(field);
    field.select();
    document.execCommand('copy');
    field.remove();
    focused?.focus({ preventScroll: true });
}
