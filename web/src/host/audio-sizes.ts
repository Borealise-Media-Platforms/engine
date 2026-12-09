// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// How much sound waits between the game and the speakers. The game renders every block on the page's one thread,
// between frames, world loading and GC pauses: with 43 ms queued, music had a dropout every ~80 ms (measured on a
// recording of app.borealise.com). Sound effects start up to the queue's length late.

/** Frames the worklet asks the game for at a time. */
export const OUTPUT_BLOCK = 2048;

/** Frames the worklet keeps queued (~170 ms at 48 kHz). */
export const OUTPUT_QUEUE = 8192;

/** Frames per microphone chunk the capture worklet posts (~43 ms at 48 kHz). */
export const CAPTURE_CHUNK = 2048;
