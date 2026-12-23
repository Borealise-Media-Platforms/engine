// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// The hidden text field. Phone keyboards open only for a focused input, and only from a touch's own event (Safari
// allows focus() only there). In the accessibility tree it is named after the game's focused field (setTextEntry):
// screen readers and automation (Playwright's getByLabel / getByPlaceholder) reach it. Visually hidden with a real
// size, never display:none.

import { keys, push } from './events';
import { page } from './page';

export function createTextInput(): HTMLInputElement {
    const input = document.createElement('input');
    Object.assign(input, { type: 'text', autocomplete: 'off', autocapitalize: 'off', spellcheck: false });
    input.setAttribute('autocorrect', 'off');
    input.style.cssText = 'position:fixed;left:0;top:0;width:1px;height:1px;opacity:0;border:0;padding:0;font-size:16px;pointer-events:none'; // 16px: Safari zooms smaller fields
    document.body.appendChild(input);
    // Safari still scrolls toward a focused field and keeps the offset after the keyboard closes: half the screen black.
    const unscroll = () => { if (window.scrollX || window.scrollY) window.scrollTo(0, 0); };
    // Phone keyboards cover the bottom of the page (they shrink only the visual viewport). Upright the page takes the part
    // above, so the game lays itself out in it. On its side what is left is too low to lay a game out in (it came out at
    // half its size): there the page keeps its height and moves up until the field shows, as the Android app does.
    const fit = () => {
        const view = window.visualViewport, body = document.body.style;
        const on = view && document.activeElement === input;
        const upright = view !== null && view.height > view.width;
        body.top = on ? view.offsetTop - (upright ? 0 : reveal(page.fieldBottom, window.innerHeight, view.height)) + 'px' : '';
        body.height = on ? (upright ? view.height : window.innerHeight) + 'px' : '';
    };
    page.fitKeyboard = fit;
    const settle = () => { unscroll(); fit(); };
    input.addEventListener('focus', fit);
    input.addEventListener('blur', settle);
    window.visualViewport?.addEventListener('resize', settle);
    window.visualViewport?.addEventListener('scroll', settle);
    // Text that arrives without a usable keydown (Android keyboards send key 229; fill() and paste send none): typed
    // characters as from keydown, a deletion as Backspace. Printable keydowns are prevented, so nothing comes twice.
    const backspace = () => { const k = keys.get('Backspace'); if (k !== undefined) push(1, k, 0, 2, k, 0); };
    const type = (text: string | null) => { for (const ch of text ?? '') push(3, ch.codePointAt(0)!, 0); };
    input.addEventListener('input', e => {
        const event = e as InputEvent;
        if (event.isComposing) return; // compositionend has the result
        if (event.inputType === 'deleteContentBackward') backspace();
        else if (event.inputType.startsWith('insert')) type(event.data ?? input.value);
        input.value = '';
    });
    input.addEventListener('compositionend', e => { type(e.data); input.value = ''; });
    return input;
}

/** How far up a page `height` tall moves so a field ending at `bottom` clears a keyboard that leaves `left` of it. */
export function reveal(bottom: number, height: number, left: number): number {
    return Math.max(0, Math.min(height - left, bottom + 12 - left));
}

/** Called from a touch's own event: the phone keyboard follows the text field. */
export function syncKeyboard(): void {
    if (!page.wantsText && page.frameNow) page.frameNow(performance.now());
    if (page.wantsText) page.textInput.focus({ preventScroll: true });
    else page.textInput.blur();
}

/** `bottom`: where the focused field ends, in CSS pixels from the canvas's top. */
export function setTextEntry(on: boolean, name: string, password: boolean, bottom: number): void {
    const input = page.textInput;
    page.wantsText = on;
    if (on && Math.abs(bottom - page.fieldBottom) > 1) {
        page.fieldBottom = bottom;
        page.fitKeyboard();
    }

    input.type = on && password ? 'password' : 'text';
    input.placeholder = on ? name : '';
    input.setAttribute('aria-label', on && name ? name : 'Game text input');
    if (!on) input.blur();
}
