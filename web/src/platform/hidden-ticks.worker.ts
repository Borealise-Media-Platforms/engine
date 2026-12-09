// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine.
//
// A worker that ticks four times a second: a hidden tab still runs frames from its messages (frames.ts).

setInterval(() => postMessage(0), 250);
