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
    // Phone keyboards cover the bottom of the page (Chrome and Safari shrink only the visual viewport): while the field
    // has focus the page takes the part above the keyboard, so the game lays its field out where it can be seen.
    const fit = () => {
        const view = window.visualViewport, body = document.body.style;
        const on = view && document.activeElement === input;
        body.top = on ? view.offsetTop + 'px' : '';
        body.height = on ? view.height + 'px' : '';
    };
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

/** Called from a touch's own event: the phone keyboard follows the text field. */
export function syncKeyboard(): void {
    if (!page.wantsText && page.frameNow) page.frameNow(performance.now());
    if (page.wantsText) page.textInput.focus({ preventScroll: true });
    else page.textInput.blur();
}

export function setTextEntry(on: boolean, name: string, password: boolean): void {
    const input = page.textInput;
    page.wantsText = on;
    input.type = on && password ? 'password' : 'text';
    input.placeholder = on ? name : '';
    input.setAttribute('aria-label', on && name ? name : 'Game text input');
    if (!on) input.blur();
}
