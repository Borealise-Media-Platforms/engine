// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// Screenshots and tests: the bound target's pixels back to C#.

import { context } from './context';

/** Reads the current target as RGBA8 into `dest`, row 0 = top of the image. */
export function readPixels(dest: MemoryView, w: number, h: number): void {
    const { gl } = context;
    const bottomUp = new Uint8Array(w * h * 4);
    gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, bottomUp);
    const row = w * 4, top = new Uint8Array(w * h * 4);
    for (let y = 0; y < h; y++) top.set(bottomUp.subarray((h - 1 - y) * row, (h - y) * row), y * row);
    dest.set(top);
}
