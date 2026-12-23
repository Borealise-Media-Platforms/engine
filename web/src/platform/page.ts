// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// What the modules share: the canvas, the hidden text field, the game's frame callback and the last paste.

export interface Page {
    canvas: HTMLCanvasElement;
    textInput: HTMLInputElement;
    /** The game's focused field takes text: a touch opens the phone keyboard. */
    wantsText: boolean;
    /** Where the focused field ends, in CSS pixels from the canvas's top. */
    fieldBottom: number;
    /** Fits the page to the phone keyboard again: another field, or the same one moved. */
    fitKeyboard: () => void;
    /** Runs one frame now (a touch's own event); null before start. */
    frameNow: ((now: number) => void) | null;
    /** The last text pasted into the page, for the game's clipboard. */
    pasted: string | null;
}

/** Filled by hookPage before anything else runs. */
export const page = { wantsText: false, fieldBottom: 0, frameNow: null, pasted: null } as unknown as Page;
